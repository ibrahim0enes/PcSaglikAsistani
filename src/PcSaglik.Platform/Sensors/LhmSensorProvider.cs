using System.Management;
using LibreHardwareMonitor.Hardware;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Models;
using PcSaglik.Platform.SystemIntegration;
using PcSaglik.Core.Localization;

namespace PcSaglik.Platform.Sensors;

/// <summary>
/// LibreHardwareMonitor ile sıcaklık ve fan sensörleri.
///
/// - Yönetici izni yokken yalnızca GPU grubu açılır (GPU sıcaklığı sürücü API'leri üzerinden izinsiz okunabilir).
/// - Yönetici modunda CPU ve anakart grupları da açılır. CPU sıcaklığı için LibreHardwareMonitor'ın kullandığı
///   imzalı PawnIO sürücüsünün sistemde kurulu olması gerekir; kurulu değilse ACPI termal bölgesi yedek olarak denenir.
/// - Hiçbir hata uygulamayı çökertmez: sensör okunamazsa değer null ve açıklayıcı bir neden döner.
/// </summary>
public sealed class LhmSensorProvider : ISensorProvider
{
    private readonly ILogger _log;
    private readonly bool _elevated = Elevation.IsElevated;
    private Computer? _computer;
    private bool _failed;
    private bool _pawnIoInstalled;
    private DateTime _lastAcpiRead = DateTime.MinValue;
    private double? _acpiTemp;

    public LhmSensorProvider(ILogger<LhmSensorProvider> log) => _log = log;

    private void EnsureOpen()
    {
        if (_computer is not null || _failed) return;
        try
        {
            try { _pawnIoInstalled = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled; }
            catch (Exception ex) { _log.LogDebug(ex, "PawnIO durumu sorgulanamadı"); }

            _computer = new Computer
            {
                IsGpuEnabled = true,
                IsCpuEnabled = _elevated,
                IsMotherboardEnabled = _elevated,
            };
            _computer.Open();
            _log.LogInformation("Sensörler açıldı. Yönetici: {Elevated}, PawnIO: {PawnIo}, donanım: {Hw}",
                _elevated, _pawnIoInstalled, string.Join(", ", _computer.Hardware.Select(h => $"{h.HardwareType}:{h.Name}")));
        }
        catch (Exception ex)
        {
            _failed = true;
            _log.LogError(ex, "Donanım sensörleri açılamadı; sensör değerleri 'veri yok' olarak gösterilecek");
            try { _computer?.Close(); } catch { /* yoksay */ }
            _computer = null;
        }
    }

    public SensorReadings Read()
    {
        EnsureOpen();
        double? cpuTemp = null, gpuTemp = null;
        string? cpuSource = null, gpuName = null;
        var approximate = false;
        var fans = new List<FanReading>();

        if (_computer is not null)
        {
            try
            {
                // Ayrık GPU'yu (NVIDIA/AMD) tümleşik GPU'ya tercih et.
                var gpuRank = int.MaxValue;
                foreach (var hw in _computer.Hardware)
                {
                    hw.Update();
                    foreach (var sub in hw.SubHardware) sub.Update();

                    switch (hw.HardwareType)
                    {
                        case HardwareType.Cpu:
                            var t = PickCpuTemp(hw);
                            if (t is not null) { cpuTemp = t.Value.Value; cpuSource = t.Value.Name; }
                            break;
                        case HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel:
                            var rank = hw.HardwareType == HardwareType.GpuIntel ? 1 : 0;
                            var gt = FirstTemp(hw, "GPU Core", "GPU Hot Spot");
                            if (gt is not null && rank < gpuRank) { gpuTemp = gt; gpuName = hw.Name; gpuRank = rank; }
                            break;
                        case HardwareType.Motherboard:
                            foreach (var sub in hw.SubHardware)
                                foreach (var s in sub.Sensors)
                                    if (s.SensorType == SensorType.Fan && s.Value is > 0)
                                        fans.Add(new FanReading(s.Name, s.Value.Value));
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Sensör okuma hatası");
            }
        }

        if (cpuTemp is null && _elevated)
        {
            cpuTemp = ReadAcpiFallback();
            approximate = cpuTemp is not null;
            if (approximate) cpuSource = L.T("ACPI termal bölge (yaklaşık)");
        }

        return new SensorReadings
        {
            CpuTemperatureC = cpuTemp,
            CpuTemperatureSource = cpuSource,
            CpuTemperatureApproximate = approximate,
            GpuTemperatureC = gpuTemp,
            GpuName = gpuName,
            Fans = fans,
            AdvancedUnavailableReason = cpuTemp is not null ? null : UnavailableReason(),
        };
    }

    private string UnavailableReason()
    {
        if (!_elevated) return L.T("CPU sıcaklığı için yönetici izni gerekli (Ayarlar → Gelişmiş sensörler).");
        if (!_pawnIoInstalled) return L.T("CPU sıcaklığı için PawnIO sürücüsü kurulu değil (kurulum adımları: Ayarlar → Gelişmiş sensörler).");
        return L.T("Bu donanımda CPU sıcaklık sensörü okunamadı.");
    }

    private static (string Name, double Value)? PickCpuTemp(IHardware hw)
    {
        string[] preferred = ["CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max", "Core Average"];
        var temps = hw.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value is > 0 and < 150).ToList();
        foreach (var name in preferred)
        {
            var s = temps.FirstOrDefault(x => x.Name == name);
            if (s is not null) return (s.Name, s.Value!.Value);
        }
        var any = temps.FirstOrDefault();
        return any is null ? null : (any.Name, any.Value!.Value);
    }

    private static double? FirstTemp(IHardware hw, params string[] names)
    {
        var temps = hw.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value is > 0 and < 150).ToList();
        foreach (var n in names)
            if (temps.FirstOrDefault(s => s.Name == n) is { } s) return s.Value;
        return temps.FirstOrDefault()?.Value;
    }

    /// <summary>ACPI termal bölgesi (yönetici gerektirir). Genellikle CPU'ya yakın bir değerdir ama tam CPU sıcaklığı değildir.</summary>
    private double? ReadAcpiFallback()
    {
        if (DateTime.UtcNow - _lastAcpiRead < TimeSpan.FromSeconds(30)) return _acpiTemp;
        _lastAcpiRead = DateTime.UtcNow;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            double? max = null;
            foreach (var o in searcher.Get())
            {
                using (o)
                {
                    var c = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15; // onda bir Kelvin
                    if (c is > 5 and < 130) max = Math.Max(max ?? c, c);
                }
            }
            _acpiTemp = max;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "ACPI termal bölge okunamadı");
            _acpiTemp = null;
        }
        return _acpiTemp;
    }

    public void Dispose()
    {
        try { _computer?.Close(); } catch { /* kapanışta yoksay */ }
        _computer = null;
    }
}
