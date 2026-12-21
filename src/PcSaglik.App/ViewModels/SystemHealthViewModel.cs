using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Platform.Sensors;
using PcSaglik.Platform.SystemIntegration;

namespace PcSaglik.App.ViewModels;

public sealed record MetricRow(string Name, string Value, StatusLevel Level, string Note);
public sealed record DriveRow(string Name, string Detail, double UsedPercent, StatusLevel Level);

/// <summary>
/// Sistem Sağlığı (Aşama 1 sürümü): tüm canlı değerler ve Sağlık Skoru dökümü.
/// Ayrıntılı "Neden?" açıklamaları (en çok kaynak kullanan işlemler, başlangıç programları) Aşama 3'te eklenecek.
/// </summary>
public sealed partial class SystemHealthViewModel : LivePageViewModel
{
    private readonly SettingsService _settings;
    private readonly Action<string> _navigate;

    public SystemHealthViewModel(MonitoringService monitor, SettingsService settings, Action<string> navigate) : base(monitor)
    {
        _settings = settings;
        _navigate = navigate;
        SensorMode = Elevation.IsElevated
            ? SensorEnvironment.IsPawnIoInstalled ? "Gelişmiş sensörler etkin (yönetici modu, PawnIO kurulu)" : "Yönetici modu etkin, ancak PawnIO sürücüsü kurulu değil"
            : "Normal mod (yönetici izni yok). CPU sıcaklığı ve fanlar için Ayarlar → Gelişmiş sensörler.";
        Refresh();
    }

    public string SensorMode { get; }

    [ObservableProperty] public partial int Score { get; set; }
    [ObservableProperty] public partial StatusLevel ScoreLevel { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ScoreItem> ScoreItems { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<MetricRow> Rows { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriveRow> Drives { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<FanReading> Fans { get; set; } = [];

    protected override void Refresh()
    {
        if (Monitor.Latest is not { } s || Monitor.LatestScore is not { } score) return;
        var t = _settings.Current.Thresholds;
        var m = s.Metrics;

        Score = score.Value;
        ScoreLevel = score.Level;
        ScoreItems = score.Items;

        Rows =
        [
            new("CPU kullanımı", Format.Percent(m.CpuPercent),
                StatusEvaluator.Evaluate(m.CpuPercent, t.CpuLoadWarningPercent, t.CpuLoadCriticalPercent),
                "Kısa süreli yüksek değerler normaldir; sürekli yüksekse arka plan işlemlerini kontrol edin."),
            new("Bellek (RAM)", Format.Percent(m.RamPercent),
                StatusEvaluator.Evaluate(m.RamPercent, t.RamWarningPercent, t.RamCriticalPercent),
                m.RamTotalBytes > 0 ? $"{Format.Bytes(m.RamUsedBytes)} / {Format.Bytes(m.RamTotalBytes)} kullanılıyor" : ""),
            new("GPU kullanımı (3D)", Format.Percent(m.GpuPercent), m.GpuPercent is null ? StatusLevel.Unknown : StatusLevel.Good,
                s.Sensors.GpuName ?? ""),
            new("CPU sıcaklığı", Format.Temperature(s.Sensors.CpuTemperatureC),
                StatusEvaluator.Evaluate(s.Sensors.CpuTemperatureC, t.CpuTempWarningC, t.CpuTempCriticalC),
                s.Sensors.CpuTemperatureC is null ? s.Sensors.AdvancedUnavailableReason ?? "" : s.Sensors.CpuTemperatureSource ?? ""),
            new("GPU sıcaklığı", Format.Temperature(s.Sensors.GpuTemperatureC),
                StatusEvaluator.Evaluate(s.Sensors.GpuTemperatureC, t.GpuTempWarningC, t.GpuTempCriticalC), ""),
            new("Disk etkinliği", Format.Percent(m.DiskActivePercent), m.DiskActivePercent is null ? StatusLevel.Unknown : StatusLevel.Good,
                $"Aktarım: {Format.Rate(m.DiskBytesPerSec)}"),
            new("Ağ", $"↓ {Format.Rate(m.NetReceiveBytesPerSec)}", m.NetReceiveBytesPerSec is null ? StatusLevel.Unknown : StatusLevel.Good,
                $"↑ {Format.Rate(m.NetSendBytesPerSec)}"),
            new("Çalışma süresi", Format.Duration(m.Uptime),
                m.Uptime.TotalDays >= t.UptimeWarningDays ? StatusLevel.Warning : StatusLevel.Good,
                "Son yeniden başlatmadan bu yana geçen süre"),
        ];

        Drives = m.Drives.Select(d => new DriveRow(
            string.IsNullOrWhiteSpace(d.Label) ? d.Name : $"{d.Name} ({d.Label})",
            $"{Format.Bytes(d.FreeBytes)} boş / {Format.Bytes(d.TotalBytes)}",
            d.UsedPercent,
            StatusEvaluator.Evaluate(d.UsedPercent, t.DiskFullWarningPercent, t.DiskFullCriticalPercent))).ToList();

        Fans = s.Sensors.Fans;
    }

    [RelayCommand] private void OpenSettings() => _navigate("settings");
}
