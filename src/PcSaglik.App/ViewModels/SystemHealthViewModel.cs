using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Platform.Analysis;
using PcSaglik.Platform.Sensors;
using PcSaglik.Platform.SystemIntegration;

namespace PcSaglik.App.ViewModels;

/// <summary>Canlı değer satırı. Kalıcı nesne: "Neden?" açık/kapalı durumu yenilemelerde korunur.</summary>
public sealed partial class MetricRowViewModel(string key, string name) : ObservableObject
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    [ObservableProperty] public partial string Value { get; set; } = "";
    [ObservableProperty] public partial StatusLevel Level { get; set; }
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial string Why { get; set; } = "";
    [ObservableProperty] public partial bool IsExpanded { get; set; }
}

public sealed record DriveRow(string Name, string Detail, double UsedPercent, StatusLevel Level);
public sealed record ProcessRow(string Name, string What, string? Tip, bool IsSystem, string Cpu, string Memory, string Io, string Gpu);
public sealed record InfoRow(string Title, string Value, StatusLevel Level, string Note);

/// <summary>
/// Sistem Sağlığı: canlı değerler ve her biri için "Neden?" açıklaması, en çok kaynak kullanan uygulamalar (ne oldukları ile),
/// Sağlık Skoru dökümü, disk/pil/güncelleme durumu ve son 24 saat / 7 gün özeti.
/// İşlem listesi yalnızca bu ekran açıkken ölçülür.
/// </summary>
public sealed partial class SystemHealthViewModel : LivePageViewModel
{
    private readonly SettingsService _settings;
    private readonly SystemAnalysisService _analysis;
    private readonly Action<string> _navigate;
    private readonly ProcessSampler _sampler;
    private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private IReadOnlyList<ProcessUsage>? _processes;

    public static IReadOnlyList<string> SortOptions { get; } = ["İşlemci", "Bellek", "Okuma/yazma", "Ekran kartı"];

    public SystemHealthViewModel(MonitoringService monitor, SettingsService settings, SystemAnalysisService analysis,
        Func<IReadOnlyDictionary<int, double>>? gpuByPid, Action<string> navigate) : base(monitor)
    {
        _settings = settings;
        _analysis = analysis;
        _navigate = navigate;
        _sampler = new ProcessSampler(gpuByPid);
        SensorMode = Elevation.IsElevated
            ? SensorEnvironment.IsPawnIoInstalled ? "Gelişmiş sensörler etkin (yönetici modu, PawnIO kurulu)" : "Yönetici modu etkin, ancak PawnIO sürücüsü kurulu değil"
            : "Normal mod (yönetici izni yok). CPU sıcaklığı ve fanlar için Ayarlar → Gelişmiş sensörler.";
        Rows =
        [
            new(MetricExplainer.Cpu, "CPU kullanımı"),
            new(MetricExplainer.Ram, "Bellek (RAM)"),
            new(MetricExplainer.Gpu, "GPU kullanımı (3D)"),
            new(MetricExplainer.CpuTemp, "CPU sıcaklığı"),
            new(MetricExplainer.GpuTemp, "GPU sıcaklığı"),
            new(MetricExplainer.Disk, "Disk etkinliği"),
            new(MetricExplainer.Net, "Ağ"),
            new(MetricExplainer.Uptime, "Çalışma süresi"),
        ];
        _analysis.Changed += OnAnalysisChanged;
        _processes = _sampler.Sample(); // ilk örnek (oranlar bir sonraki turda)
        RefreshFacts();
        Refresh();
    }

    public string SensorMode { get; }
    public IReadOnlyList<MetricRowViewModel> Rows { get; }

    [ObservableProperty] public partial int Score { get; set; }
    [ObservableProperty] public partial StatusLevel ScoreLevel { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ScoreItem> ScoreItems { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriveRow> Drives { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<FanReading> Fans { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ProcessRow> Processes { get; set; } = [];
    [ObservableProperty] public partial string ProcessNote { get; set; } = "Ölçülüyor…";
    [ObservableProperty] public partial string SelectedSort { get; set; } = "İşlemci";
    [ObservableProperty] public partial IReadOnlyList<InfoRow> Hardware { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<InfoRow> Trends { get; set; } = [];
    [ObservableProperty] public partial string ScanStatus { get; set; } = "";
    [ObservableProperty] public partial bool IsScanning { get; set; }

    partial void OnSelectedSortChanged(string value) => UpdateProcessRows();

    protected override void Refresh()
    {
        if (Monitor.Latest is not { } s || Monitor.LatestScore is not { } score) return;
        var t = _settings.Current.Thresholds;
        var m = s.Metrics;

        try { _processes = _sampler.Sample() ?? _processes; } catch { /* işlem listesi isteğe bağlı */ }
        UpdateProcessRows();

        Score = score.Value;
        ScoreLevel = score.Level;
        ScoreItems = score.Items;

        var why = MetricExplainer.ExplainAll(s, t, _processes, _analysis.Facts.History);
        Set(MetricExplainer.Cpu, Format.Percent(m.CpuPercent), StatusEvaluator.Evaluate(m.CpuPercent, t.CpuLoadWarningPercent, t.CpuLoadCriticalPercent),
            TopName(p => p.CpuPercent, 1) is { } c ? $"En çok: {c}" : "", why);
        Set(MetricExplainer.Ram, Format.Percent(m.RamPercent), StatusEvaluator.Evaluate(m.RamPercent, t.RamWarningPercent, t.RamCriticalPercent),
            m.RamTotalBytes > 0 ? $"{Format.Bytes(m.RamUsedBytes)} / {Format.Bytes(m.RamTotalBytes)} kullanılıyor" : "", why);
        Set(MetricExplainer.Gpu, Format.Percent(m.GpuPercent), m.GpuPercent is null ? StatusLevel.Unknown : StatusLevel.Good, s.Sensors.GpuName ?? "", why);
        Set(MetricExplainer.CpuTemp, Format.Temperature(s.Sensors.CpuTemperatureC),
            StatusEvaluator.Evaluate(s.Sensors.CpuTemperatureC, t.CpuTempWarningC, t.CpuTempCriticalC),
            s.Sensors.CpuTemperatureC is null ? "Yönetici izni gerekir" : s.Sensors.CpuTemperatureSource ?? "", why);
        Set(MetricExplainer.GpuTemp, Format.Temperature(s.Sensors.GpuTemperatureC),
            StatusEvaluator.Evaluate(s.Sensors.GpuTemperatureC, t.GpuTempWarningC, t.GpuTempCriticalC), "", why);
        Set(MetricExplainer.Disk, Format.Percent(m.DiskActivePercent), m.DiskActivePercent is null ? StatusLevel.Unknown : StatusLevel.Good,
            $"Aktarım: {Format.Rate(m.DiskBytesPerSec)}", why);
        Set(MetricExplainer.Net, $"↓ {Format.Rate(m.NetReceiveBytesPerSec)}", m.NetReceiveBytesPerSec is null ? StatusLevel.Unknown : StatusLevel.Good,
            $"↑ {Format.Rate(m.NetSendBytesPerSec)}", why);
        Set(MetricExplainer.Uptime, Format.Duration(m.Uptime), m.Uptime.TotalDays >= t.UptimeWarningDays ? StatusLevel.Warning : StatusLevel.Good,
            "Son yeniden başlatmadan bu yana", why);

        Drives = m.Drives.Select(d => new DriveRow(
            string.IsNullOrWhiteSpace(d.Label) ? d.Name : $"{d.Name} ({d.Label})",
            $"{Format.Bytes(d.FreeBytes)} boş / {Format.Bytes(d.TotalBytes)}",
            d.UsedPercent,
            StatusEvaluator.Evaluate(d.UsedPercent, t.DiskFullWarningPercent, t.DiskFullCriticalPercent))).ToList();

        Fans = s.Sensors.Fans;
    }

    private void Set(string key, string value, StatusLevel level, string note, IReadOnlyDictionary<string, string> why)
    {
        var row = Rows.First(r => r.Key == key);
        row.Value = value;
        row.Level = level;
        row.Note = note;
        row.Why = why.TryGetValue(key, out var w) ? w : "";
    }

    private string? TopName(Func<ProcessUsage, double> key, double min) =>
        _processes?.Where(p => key(p) >= min && p.Name != "System").MaxBy(key) is { } p ? $"{p.Name} %{key(p):0}" : null;

    private void UpdateProcessRows()
    {
        if (_processes is null)
        {
            ProcessNote = "İşlem listesi okunamadı (veri yok).";
            Processes = [];
            return;
        }
        Func<ProcessUsage, double> key = SelectedSort switch
        {
            "Bellek" => p => p.MemoryBytes,
            "Okuma/yazma" => p => p.IoBytesPerSec,
            "Ekran kartı" => p => p.GpuPercent,
            _ => p => p.CpuPercent,
        };
        Processes = _processes
            .OrderByDescending(key).ThenByDescending(p => p.MemoryBytes)
            .Take(10)
            .Select(p =>
            {
                var d = ProcessCatalog.Describe(p.Name);
                return new ProcessRow(p.Count > 1 ? $"{p.Name} ×{p.Count}" : p.Name, d.What, d.Tip, d.IsSystem,
                    $"%{p.CpuPercent:0.#}", Format.Bytes(p.MemoryBytes), Format.Rate(p.IoBytesPerSec), p.GpuPercent > 0 ? $"%{p.GpuPercent:0}" : "—");
            })
            .ToList();
        ProcessNote = $"{_processes.Sum(p => p.Count)} işlem, aynı adlılar birleştirildi. CPU tüm çekirdeklerin yüzdesidir (Görev Yöneticisi ile aynı). " +
                      "Windows işlemlerini (\"Windows\" etiketli) kapatmayın.";
    }

    private void OnAnalysisChanged() => _dispatcher.BeginInvoke(RefreshFacts);

    private void RefreshFacts()
    {
        var f = _analysis.Facts;
        var ms = _settings.Current.Maintenance;
        var t = _settings.Current.Thresholds;
        IsScanning = _analysis.IsScanning;
        ScanStatus = IsScanning ? "Taranıyor…" :
            _analysis.LastScan is { } at ? $"Son tarama: {at:HH:mm}" : "Henüz taranmadı (açılıştan 1 dk sonra otomatik taranır)";

        var hw = new List<InfoRow>();
        if (f.Disks is { Count: > 0 } disks)
        {
            foreach (var d in disks)
            {
                var media = d.Media switch { DiskMediaKind.Ssd => "SSD", DiskMediaKind.Hdd => "HDD", _ => "Disk" };
                var extra = new List<string> { $"{media}{(d.Bus.Length > 0 ? " • " + d.Bus : "")} • {Format.Bytes(d.SizeBytes)}" };
                if (d.WearPercent is { } w) extra.Add($"ömür kullanımı %{w:0}");
                if (d.TemperatureC is { } tc) extra.Add($"{tc:0} °C");
                if (d.WearPercent is null && d.Media == DiskMediaKind.Ssd) extra.Add("aşınma: yönetici modunda okunur");
                var (text, level) = d.Health switch
                {
                    DiskHealth.Healthy => ("Sağlıklı", StatusLevel.Good),
                    DiskHealth.Warning => ("Uyarı", StatusLevel.Warning),
                    DiskHealth.Unhealthy => ("Sağlıksız: yedek alın!", StatusLevel.Critical),
                    _ => ("Veri yok", StatusLevel.Unknown),
                };
                if (d.WearPercent >= ms.SsdWearWarningPercent) level = StatusLevelExtensions.Max(level, StatusLevel.Warning);
                hw.Add(new InfoRow(d.Name, text, level, string.Join(" • ", extra)));
            }
        }
        else hw.Add(new InfoRow("Disk sağlığı", "Veri yok", StatusLevel.Unknown, f.DisksError ?? "Tarama bekleniyor"));

        if (f.HasBattery)
        {
            if (f.Battery?.HealthPercent is { } bh)
            {
                var b = f.Battery!;
                var level = bh < ms.BatteryCriticalPercent ? StatusLevel.Critical : bh < ms.BatteryWarningPercent ? StatusLevel.Warning : StatusLevel.Good;
                hw.Add(new InfoRow("Pil sağlığı", $"%{bh:0}", level,
                    $"Tam şarj {b.FullChargeCapacityMWh / 1000.0:0.#} Wh / tasarım {b.DesignCapacityMWh / 1000.0:0.#} Wh" +
                    (b.CycleCount is { } cyc ? $" • {cyc} döngü" : "") + (b.ChargePercent is { } cp ? $" • şu an %{cp}" : "") +
                    (b.OnAcPower == true ? " • prizde" : "")));
            }
            else hw.Add(new InfoRow("Pil sağlığı", "Veri yok", StatusLevel.Unknown, f.BatteryError ?? "Tarama bekleniyor"));
        }

        if (f.Updates is { } u)
        {
            if (u.Error is not null) hw.Add(new InfoRow("Windows Update", "Veri yok", StatusLevel.Unknown, u.Error));
            else
            {
                var days = u.LastQualityUpdate is { } lu ? (int)(DateTime.Now - lu).TotalDays : (int?)null;
                var level = u.RebootRequired || days >= ms.UpdateSuggestDays ? StatusLevel.Warning : days is null ? StatusLevel.Unknown : StatusLevel.Good;
                hw.Add(new InfoRow("Windows Update",
                    u.RebootRequired ? "Yeniden başlatma bekliyor" : days is { } dd ? (dd == 0 ? "Bugün güncellendi" : $"{dd} gün önce güncellendi") : "Geçmiş boş",
                    level, u.LastQualityTitle ?? ""));
            }
        }
        foreach (var d in f.GpuDrivers ?? [])
        {
            var age = d.Date is { } dt ? (int)(DateTime.Now - dt).TotalDays : (int?)null;
            hw.Add(new InfoRow(d.Device, d.Date is { } date ? $"Sürücü {date:dd.MM.yyyy}" : "Sürücü tarihi yok",
                age >= ms.GpuDriverSuggestDays ? StatusLevel.Warning : age is null ? StatusLevel.Unknown : StatusLevel.Good,
                $"Sürüm {d.Version}" + (age is { } a ? $" • {a} gün önce" : "")));
        }
        Hardware = hw;

        var h = f.History;
        if (h is null || h.MinutesWithData7d == 0)
        {
            Trends = [new InfoRow("Geçmiş", "Veri yok", StatusLevel.Unknown, "Uygulama çalıştıkça dakikalık özetler birikir (7 gün saklanır).")];
        }
        else
        {
            static string T(double? v) => v is { } x ? $"{x:0} °C" : "veri yok";
            static string P(double? v) => v is { } x ? $"%{x:0}" : "veri yok";
            Trends =
            [
                new("CPU sıcaklığı", h.CpuMax24h is null ? "Veri yok" : $"ort. {T(h.CpuAvg24h)} / en yüksek {T(h.CpuMax24h)}",
                    h.CpuMax24h is null ? StatusLevel.Unknown : StatusEvaluator.Evaluate(h.CpuMax24h, t.CpuTempWarningC, t.CpuTempCriticalC),
                    h.CpuMax7d is null ? "Yönetici izni olmadan okunamaz" : $"Son 7 gün en yüksek {T(h.CpuMax7d)}, {h.CpuHotMinutes7d} dk eşik üzerinde"),
                new("GPU sıcaklığı", h.GpuAvg24h is null ? "Veri yok" : $"ort. {T(h.GpuAvg24h)}", h.GpuMax7d is null ? StatusLevel.Unknown : StatusEvaluator.Evaluate(h.GpuMax7d, t.GpuTempWarningC, t.GpuTempCriticalC),
                    $"Son 7 gün en yüksek {T(h.GpuMax7d)}, {h.GpuHotMinutes7d} dk eşik üzerinde"),
                new("CPU yükü", $"ort. {P(h.CpuLoadAvg24h)}", StatusLevel.Good, "Son 24 saat (yalnızca bilgisayar açıkken)"),
                new("Bellek", $"ort. {P(h.RamAvg24h)}", StatusEvaluator.Evaluate(h.RamAvg7d, t.RamWarningPercent, t.RamCriticalPercent),
                    $"Son 7 gün ortalaması {P(h.RamAvg7d)}"),
            ];
        }
    }

    [RelayCommand] private void OpenSettings() => _navigate("settings");
    [RelayCommand] private void OpenMaintenance() => _navigate("maintenance");
    [RelayCommand] private Task Scan() => _analysis.ScanAsync(force: true);

    public override void Dispose()
    {
        _analysis.Changed -= OnAnalysisChanged;
        base.Dispose();
        _sampler.Dispose();
    }
}
