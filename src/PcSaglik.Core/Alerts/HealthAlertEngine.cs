using PcSaglik.Core.Analysis;
using PcSaglik.Core.Localization;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Alerts;

public enum HealthAlertKind { DiskHealth, Overheat, DiskFull }

/// <param name="Key">Aynı uyarının ne zaman gösterildiğini izlemek için kalıcı anahtar (ör. "disk-full:C:").</param>
/// <param name="Page">Ayrıntının bulunduğu sayfa.</param>
public sealed record HealthAlert(string Key, HealthAlertKind Kind, string Title, string Message, string Page);

/// <summary>
/// Hangi kritik durumun ne zaman bildirileceğine karar verir. Az ama önemli bildirim ilkesi:
/// - Sıcaklık, anlık sıçramada değil 1 dakikadan uzun süre kritik kalınca; en fazla 2 saatte bir. Yaklaşık (ACPI) değerler sayılmaz.
/// - Disk arızası günde bir, Windows'un "uyarı" durumu haftada bir.
/// - Dolu disk haftada bir ve yalnızca gerçekten az yer kaldıysa (büyük diskte %95 dolu, yüzlerce GB boş demek olabilir).
/// - Rahatsız etmeme durumunda bekler, bitince gösterilir. İki uyarı arasında en az 5 dakika olur.
/// Gösterim zamanları çağıran tarafından saklanır; uygulama yeniden başlayınca aynı uyarı tekrarlanmaz.
/// </summary>
public sealed class HealthAlertEngine(Func<string, DateTime?> lastShown)
{
    public static readonly TimeSpan HotDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan OverheatInterval = TimeSpan.FromHours(2);
    public static readonly TimeSpan DiskFailureInterval = TimeSpan.FromHours(24);
    public static readonly TimeSpan WeeklyInterval = TimeSpan.FromDays(7);
    public static readonly TimeSpan MinGap = TimeSpan.FromMinutes(5);
    public const long LowSpaceBytes = 50L * 1024 * 1024 * 1024;

    /// <summary>Sıcaklık eşiğin bu kadar altına inene dek "hâlâ sıcak" sayılır (89–91 °C arasında gidip gelen değer için).</summary>
    private const double Hysteresis = 3;
    /// <summary>Ölçümler arasında bundan büyük boşluk (uyku) sıcaklık süresini baştan başlatır.</summary>
    private static readonly TimeSpan MaxSampleGap = TimeSpan.FromMinutes(3);
    /// <summary>Uzun bir oyunda beklemiş uyarı bundan eskiyse artık gösterilmez.</summary>
    private static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(12);

    private sealed class HeatState
    {
        public DateTime? HotSince;
        public double Peak;
        public DateTime? PendingAt;
        public double PendingPeak;
    }

    private readonly HeatState _cpu = new(), _gpu = new();
    private DateTime? _lastSample;
    private DateTime? _lastAlert;

    /// <summary>Gösterilmesi gereken en önemli uyarı; yoksa null. Gösterildiyse <see cref="MarkShown"/> çağrılmalıdır.</summary>
    public HealthAlert? Check(SystemSnapshot s, SystemFacts? facts, ThresholdSettings t, AlertSettings a, bool quiet)
    {
        var now = s.Timestamp;
        if (_lastSample is { } last && (now < last || now - last > MaxSampleGap)) _cpu.HotSince = _gpu.HotSince = null;
        _lastSample = now;

        var cpuTemp = s.Sensors.CpuTemperatureApproximate ? null : s.Sensors.CpuTemperatureC;
        Track(_cpu, "overheat:cpu", a.Overheat ? cpuTemp : null, t.CpuTempCriticalC, now);
        Track(_gpu, "overheat:gpu", a.Overheat ? s.Sensors.GpuTemperatureC : null, t.GpuTempCriticalC, now);
        if (!a.Overheat) _cpu.PendingAt = _gpu.PendingAt = null;

        if (quiet || (_lastAlert is { } la && now >= la && now - la < MinGap)) return null;
        return DiskHealthAlert(facts, a, now) ?? HeatAlert(now) ?? DiskFullAlert(s.Metrics, t, a, now);
    }

    public void MarkShown(HealthAlert alert, DateTime now)
    {
        _lastAlert = now;
        if (alert.Key == "overheat:cpu") _cpu.PendingAt = null;
        if (alert.Key == "overheat:gpu") _gpu.PendingAt = null;
    }

    private void Track(HeatState h, string key, double? temp, double critical, DateTime now)
    {
        if (h.PendingAt is { } p && now - p > PendingLifetime) h.PendingAt = null;
        if (temp is not { } v || v < critical - Hysteresis || (h.HotSince is null && v < critical))
        {
            h.HotSince = null;
            return;
        }
        if (h.HotSince is null) (h.HotSince, h.Peak) = (now, v);
        h.Peak = Math.Max(h.Peak, v);
        if (now - h.HotSince < HotDuration) return;
        if (h.PendingAt is null && !Due(key, OverheatInterval, now)) return;
        h.PendingPeak = h.PendingAt is null ? h.Peak : Math.Max(h.PendingPeak, h.Peak);
        h.PendingAt ??= now;
    }

    private HealthAlert? HeatAlert(DateTime now)
    {
        if (_cpu.PendingAt is not null)
            return new("overheat:cpu", HealthAlertKind.Overheat, L.T("İşlemci aşırı ısındı"),
                L.F($"Sıcaklık {_cpu.PendingPeak:0} °C'ye ulaştı ve 1 dakikadan uzun süre kritik düzeyde kaldı. ") + HeatAdvice, "health");
        if (_gpu.PendingAt is not null)
            return new("overheat:gpu", HealthAlertKind.Overheat, L.T("Ekran kartı aşırı ısındı"),
                L.F($"Sıcaklık {_gpu.PendingPeak:0} °C'ye ulaştı ve 1 dakikadan uzun süre kritik düzeyde kaldı. ") + HeatAdvice, "health");
        return null;
    }

    private static string HeatAdvice =>
        L.T("Hava deliklerinin açık olduğundan emin ol ve ağır uygulamaları kapat. Sık yaşanıyorsa fan ve soğutucu temizliği gerekebilir.");

    private HealthAlert? DiskHealthAlert(SystemFacts? facts, AlertSettings a, DateTime now)
    {
        if (!a.DiskHealth) return null;
        foreach (var d in (facts?.Disks ?? []).OrderByDescending(d => d.Health))
        {
            var failing = d.Health == DiskHealth.Unhealthy;
            if (!failing && d.Health != DiskHealth.Warning) continue;
            var key = "disk-health:" + d.Name;
            if (!Due(key, failing ? DiskFailureInterval : WeeklyInterval, now)) continue;
            return new(key, HealthAlertKind.DiskHealth, L.F($"Disk arızalanabilir: {d.Name}"),
                L.T("Windows bu diskte sorun bildiriyor. Önemli dosyalarını hemen başka bir diske veya buluta yedekle."), "maintenance");
        }
        return null;
    }

    private HealthAlert? DiskFullAlert(SystemMetrics m, ThresholdSettings t, AlertSettings a, DateTime now)
    {
        if (!a.DiskFull) return null;
        foreach (var d in m.Drives.Where(d => d.TotalBytes > 0).OrderBy(d => d.FreeBytes))
        {
            if (d.UsedPercent < t.DiskFullCriticalPercent || d.FreeBytes >= LowSpaceBytes) continue;
            var key = "disk-full:" + d.Name;
            if (!Due(key, WeeklyInterval, now)) continue;
            return new(key, HealthAlertKind.DiskFull, L.F($"Disk neredeyse doldu: {d.Name}"),
                L.F($"Yalnızca {Format.Bytes(d.FreeBytes)} boş yer kaldı. Yer açılmazsa güncellemeler ve kayıtlar başarısız olabilir."), "maintenance");
        }
        return null;
    }

    /// <summary>Gelecekte görünen kayıt (saat geri alınmış) uyarıyı engellemez.</summary>
    private bool Due(string key, TimeSpan interval, DateTime now) =>
        lastShown(key) is not { } last || last > now || now - last >= interval;
}
