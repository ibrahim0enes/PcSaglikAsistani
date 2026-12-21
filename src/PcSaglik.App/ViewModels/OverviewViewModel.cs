using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Core.Power;
using Wpf.Ui.Controls;

namespace PcSaglik.App.ViewModels;

/// <summary>Genel Bakış: Sağlık Skoru, ekran süresi, kesintisiz kullanım, CPU/RAM/sıcaklık/GPU kartları, en önemli 3 öneri.</summary>
public sealed partial class OverviewViewModel : LivePageViewModel
{
    private readonly ErgonomicsEngine _engine;
    private readonly ReminderCoordinator _reminders;
    private readonly SettingsService _settings;
    private readonly AutoShutdownService _autoShutdown;
    private readonly SystemAnalysisService _analysis;
    private readonly Action<string> _navigate;

    public OverviewViewModel(MonitoringService monitor, ErgonomicsEngine engine, ReminderCoordinator reminders,
        SettingsService settings, AutoShutdownService autoShutdown, SystemAnalysisService analysis, Action<string> navigate)
        : base(monitor, secondTicker: true)
    {
        _analysis = analysis;
        _engine = engine;
        _reminders = reminders;
        _settings = settings;
        _autoShutdown = autoShutdown;
        _navigate = navigate;
        Refresh();
        OnSecond();
    }

    public string Greeting => DateTime.Now.Hour switch
    {
        < 6 => "İyi geceler",
        < 12 => "Günaydın",
        < 18 => "İyi günler",
        _ => "İyi akşamlar",
    };

    [ObservableProperty] public partial double Score { get; set; }
    [ObservableProperty] public partial StatusLevel ScoreLevel { get; set; }
    [ObservableProperty] public partial string ScoreCaption { get; set; } = "Ölçülüyor";
    [ObservableProperty] public partial string ScoreSummary { get; set; } = "";

    [ObservableProperty] public partial string ScreenTimeToday { get; set; } = "0 dk";
    [ObservableProperty] public partial string ContinuousUse { get; set; } = "00:00:00";
    [ObservableProperty] public partial string BreakInfo { get; set; } = "";
    [ObservableProperty] public partial string NextReminder { get; set; } = "";
    [ObservableProperty] public partial string? DoNotDisturb { get; set; }
    [ObservableProperty] public partial string? SensorNotice { get; set; }
    [ObservableProperty] public partial IReadOnlyList<TopRecommendation> Recommendations { get; set; } = [];
    [ObservableProperty] public partial bool HasNoRecommendations { get; set; }

    // Otomatik kapatma durumu (yalnızca özellik açıkken gösterilir)
    [ObservableProperty] public partial bool AutoShutdownVisible { get; set; }
    [ObservableProperty] public partial string AutoShutdownText { get; set; } = "";
    [ObservableProperty] public partial bool AutoShutdownTest { get; set; }
    [ObservableProperty] public partial bool AutoShutdownPaused { get; set; }

    public MetricCardViewModel Cpu { get; } = new("İşlemci (CPU)", SymbolRegular.DeveloperBoard24);
    public MetricCardViewModel Ram { get; } = new("Bellek (RAM)", SymbolRegular.Board24);
    public MetricCardViewModel Temperature { get; } = new("CPU sıcaklığı", SymbolRegular.Temperature24, 110);
    public MetricCardViewModel Gpu { get; } = new("Ekran kartı (GPU)", SymbolRegular.Games24);

    protected override void Refresh()
    {
        if (Monitor.Latest is not { } s || Monitor.LatestScore is not { } score) return;
        var t = _settings.Current.Thresholds;

        Score = score.Value;
        ScoreLevel = score.Level;
        ScoreCaption = score.Level.ToTurkish();
        var problems = score.Problems.ToList();
        ScoreSummary = problems.Count == 0
            ? "Ölçülen tüm değerler normal aralıkta."
            : $"{problems.Count} konu puanı düşürüyor. Ayrıntılar Sistem Sağlığı ekranında.";
        Recommendations = BuildTopRecommendations(problems);
        HasNoRecommendations = Recommendations.Count == 0;

        var m = s.Metrics;
        Cpu.Value = Format.Percent(m.CpuPercent);
        Cpu.Detail = $"Çalışma süresi: {Format.Duration(m.Uptime)}";
        Cpu.Level = StatusEvaluator.Evaluate(m.CpuPercent, t.CpuLoadWarningPercent, t.CpuLoadCriticalPercent);
        Cpu.History = Monitor.History.Get("cpu");

        Ram.Value = Format.Percent(m.RamPercent);
        Ram.Detail = m.RamTotalBytes > 0 ? $"{Format.Bytes(m.RamUsedBytes)} / {Format.Bytes(m.RamTotalBytes)}" : "";
        Ram.Level = StatusEvaluator.Evaluate(m.RamPercent, t.RamWarningPercent, t.RamCriticalPercent);
        Ram.History = Monitor.History.Get("ram");

        Temperature.Value = Format.Temperature(s.Sensors.CpuTemperatureC);
        Temperature.Detail = s.Sensors.CpuTemperatureC is null ? "Neden? Aşağıdaki nota bakın" : s.Sensors.CpuTemperatureSource ?? "";
        Temperature.Level = StatusEvaluator.Evaluate(s.Sensors.CpuTemperatureC, t.CpuTempWarningC, t.CpuTempCriticalC);
        Temperature.History = Monitor.History.Get("cpuTemp");

        Gpu.Value = Format.Percent(m.GpuPercent);
        Gpu.Detail = s.Sensors.GpuTemperatureC is { } gt ? $"{Format.Temperature(gt)} • {s.Sensors.GpuName}" : "Sıcaklık: veri yok";
        Gpu.Level = s.Sensors.GpuTemperatureC is { } g
            ? StatusEvaluator.Evaluate(g, t.GpuTempWarningC, t.GpuTempCriticalC)
            : m.GpuPercent is null ? StatusLevel.Unknown : StatusLevel.Good;
        Gpu.History = Monitor.History.Get("gpu");

        SensorNotice = s.Sensors.AdvancedUnavailableReason;
        DoNotDisturb = s.Activity.DoNotDisturb
            ? $"Rahatsız etmeme: {s.Activity.DoNotDisturbReason}. Hatırlatmalar bu durum bitince gösterilecek."
            : null;
    }

    private void RefreshAutoShutdown()
    {
        var s = _autoShutdown.Settings;
        AutoShutdownVisible = s.Enabled;
        if (!s.Enabled) return;
        var st = _autoShutdown.Status;
        AutoShutdownTest = s.TestMode;
        AutoShutdownPaused = _autoShutdown.IsPaused;
        AutoShutdownText = $"Otomatik kapatma ({PowerText.ActionName(s.Action)}): {st.Text}";
    }

    [RelayCommand] private void PauseAutoShutdown() { _autoShutdown.PauseUntil(DateTime.Now.AddHours(1)); RefreshAutoShutdown(); }
    [RelayCommand] private void ResumeAutoShutdown() { _autoShutdown.Resume(); RefreshAutoShutdown(); }

    protected override void OnSecond()
    {
        RefreshAutoShutdown();
        ContinuousUse = _engine.IsOnBreak ? "Moladasın" : Format.Clock(_engine.ContinuousUse);
        ScreenTimeToday = Format.Duration(Monitor.ScreenTimeToday);
        BreakInfo = $"Bugün {Monitor.BreaksToday} mola • en uzun oturum {Format.Duration(Max(Monitor.LongestSessionToday, _engine.ContinuousUse))}";

        var next = new[] { ReminderKind.Break, ReminderKind.Eye, ReminderKind.Posture, ReminderKind.Water }
            .Select(k => (Kind: k, Left: _engine.TimeUntil(k)))
            .Where(x => x.Left is not null)
            .OrderBy(x => x.Left)
            .FirstOrDefault();
        NextReminder = !_settings.Current.Ergonomics.Enabled ? "Hatırlatmalar kapalı"
            : next.Left is { } left ? $"Sıradaki: {ReminderContent.KindName(next.Kind)} • {Math.Max(1, (int)Math.Ceiling(left.TotalMinutes))} dk"
            : "";
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    /// <summary>
    /// En önemli 3 öneri: bakım önerileri (disk, güncelleme, pil, sıcaklık geçmişi…) ile anlık sorunlar
    /// (şu anki sıcaklık, bellek) birlikte, önem sırasına göre.
    /// </summary>
    private IReadOnlyList<TopRecommendation> BuildTopRecommendations(IReadOnlyList<ScoreItem> problems)
    {
        string[] liveOnly = ["CPU sıcaklığı", "GPU sıcaklığı", "Bellek (RAM)"];
        var fromAdvisor = _analysis.GetRecommendations()
            .Where(r => r.Priority > RecommendationPriority.Info)
            .Select(r => new TopRecommendation(r.Title, r.What, r.How, r.Level, "maintenance"));
        var live = problems
            .Where(p => liveOnly.Contains(p.Title))
            .Select(p => new TopRecommendation(p.Title, p.Reason, p.Advice ?? "", p.Level, "health"));
        return live.Concat(fromAdvisor)
            .OrderByDescending(r => r.Level)
            .Take(3)
            .ToList();
    }

    [RelayCommand] private void OpenTarget(string? key) => _navigate(key ?? "maintenance");

    [RelayCommand] private void StartBreak() => _reminders.StartBreak();
    [RelayCommand] private void OpenSettings() => _navigate("settings");
    [RelayCommand] private void OpenHealth() => _navigate("health");
}

/// <summary>Genel Bakış'taki öne çıkan öneri.</summary>
/// <param name="Target">Ayrıntılar için gidilecek sayfa.</param>
public sealed record TopRecommendation(string Title, string Reason, string Advice, StatusLevel Level, string Target);
