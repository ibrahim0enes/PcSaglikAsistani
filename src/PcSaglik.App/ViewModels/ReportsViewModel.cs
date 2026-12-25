using PcSaglik.Core.Localization;

using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Controls;
using PcSaglik.App.Services;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Usage;

namespace PcSaglik.App.ViewModels;

public sealed record CategoryOption(string Id, string Name, Brush Brush);

/// <summary>Kategori özeti satırı (grafik açıklaması + hedef/sınır durumu).</summary>
public sealed record CategoryRow(string Name, Brush Brush, string Time, string Share, string? GoalText, double? GoalProgress,
    StatusLevel GoalLevel, string Change);

public sealed record StatTile(string Title, string Value, string Note);

/// <summary>Uygulama satırı. Kategori seçimi kullanıcı değiştirince kaydedilir.</summary>
public sealed partial class AppRowViewModel : ObservableObject
{
    private readonly Action<AppRowViewModel, CategoryOption> _changed;
    private bool _ready;

    public AppRowViewModel(AppUsage a, IReadOnlyList<CategoryOption> options, double maxSeconds, Action<AppRowViewModel, CategoryOption> changed)
    {
        _changed = changed;
        Id = a.App;
        Name = a.DisplayName;
        Time = Format.Duration(TimeSpan.FromSeconds(a.Seconds));
        Share = a.Share >= 0.01 ? L.F($"%{a.Share * 100:0}") : L.T("<%1");
        BarWidth = maxSeconds > 0 ? Math.Max(2, 160 * a.Seconds / maxSeconds) : 0;
        Options = options;
        Note = a.IsBrowser ? L.T("Tarayıcı: siteler takip edilmez, bu yüzden tek kalem olarak görünür.") : null;
        Suggested = !a.UserAssigned;
        SelectedCategory = options.FirstOrDefault(o => o.Id == a.CategoryId) ?? options[^1];
        BarBrush = SelectedCategory.Brush;
        _ready = true;
    }

    public string Id { get; }
    public string Name { get; }
    public string Time { get; }
    public string Share { get; }
    public double BarWidth { get; }
    public string? Note { get; }
    public IReadOnlyList<CategoryOption> Options { get; }
    [ObservableProperty] public partial bool Suggested { get; set; }
    [ObservableProperty] public partial Brush BarBrush { get; set; }
    [ObservableProperty] public partial CategoryOption SelectedCategory { get; set; }

    partial void OnSelectedCategoryChanged(CategoryOption value)
    {
        if (!_ready || value is null) return;
        BarBrush = value.Brush;
        Suggested = false;
        _changed(this, value);
    }
}

/// <summary>Raporlar: günlük/haftalık ekran süresi, kategoriler, uygulamalar, zaman çizelgesi ve karşılaştırma.</summary>
public sealed partial class ReportsViewModel : PageViewModel
{
    private readonly UsageService _usage;
    private readonly SettingsService _settings;
    private readonly Action<string> _navigate;
    private readonly DispatcherTimer _timer;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private ReportPeriod _period = ReportPeriod.Day(DateTime.Now);
    private int _loadVersion;
    private bool _disposed;

    public ReportsViewModel(UsageService usage, SettingsService settings, Action<string> navigate)
    {
        _usage = usage;
        _settings = settings;
        _navigate = navigate;
        _settings.Changed += OnSettingsChanged;
        // Devam eden dönem için dakikada bir tazele (grafik animasyonu yeniden oynamaz).
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _timer.Tick += (_, _) => { if (_period.Contains(DateTime.Now)) Load(); };
        _timer.Start();
        Load();
    }

    public override void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(AppSettings _) => _dispatcher.BeginInvoke(() => { if (!_disposed) Load(); });

    public string PrivacyNote =>
        L.T("Yalnızca ön plandaki uygulamanın adı ve süresi kaydedilir. Pencere başlıkları, açtığın siteler, belgeler ve yazdıkların " +
        "kaydedilmez. Tüm veriler bu bilgisayarda kalır.");

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsWeekly))] public partial bool IsDaily { get; set; } = true;
    public bool IsWeekly { get => !IsDaily; set => IsDaily = !value; }

    [ObservableProperty] public partial object? AnimationKey { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial bool CanGoNext { get; set; }
    [ObservableProperty] public partial bool IsCurrent { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial bool HasData { get; set; }
    [ObservableProperty] public partial string EmptyText { get; set; } = "";
    [ObservableProperty] public partial bool TrackingDisabled { get; set; }

    [ObservableProperty] public partial string TotalText { get; set; } = "";
    [ObservableProperty] public partial string ChangeText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<StatTile> Tiles { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChartSlice> Slices { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<CategoryRow> CategoryRows { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChartBar> TimelineBars { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Color> SeriesColors { get; set; } = [];
    [ObservableProperty] public partial int HighlightIndex { get; set; } = -1;
    [ObservableProperty] public partial int LabelEvery { get; set; } = 3;
    [ObservableProperty] public partial string TimelineTitle { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<AppRowViewModel> Apps { get; set; } = [];
    [ObservableProperty] public partial bool HasMoreApps { get; set; }
    [ObservableProperty] public partial bool ShowAllApps { get; set; }
    [ObservableProperty] public partial IReadOnlyList<string> Highlights { get; set; } = [];
    [ObservableProperty] public partial string? CurrentApp { get; set; }

    private UsageReport? _report;

    partial void OnIsDailyChanged(bool value)
    {
        var now = DateTime.Now;
        // Günlük → haftalık: seçili günün haftası. Haftalık → günlük: bu haftaysa bugün, değilse haftanın ilk günü.
        _period = value
            ? ReportPeriod.Day(_period.Contains(now) ? now : _period.Start)
            : ReportPeriod.Week(_period.Start);
        Load();
    }

    partial void OnShowAllAppsChanged(bool value) { if (_report is not null) BuildApps(_report); }

    [RelayCommand]
    private void Previous()
    {
        _period = _period.Previous;
        Load();
    }

    [RelayCommand]
    private void Next()
    {
        if (!CanGoNext) return;
        _period = _period.Next;
        Load();
    }

    [RelayCommand]
    private void GoToCurrent()
    {
        _period = IsDaily ? ReportPeriod.Day(DateTime.Now) : ReportPeriod.Week(DateTime.Now);
        Load();
    }

    [ObservableProperty] public partial string? ExportStatus { get; set; }

    /// <summary>Ekrandaki dönemi, kullanıcının seçtiği yere Excel'de açılabilen bir dosya olarak yazar.</summary>
    [RelayCommand]
    private void Export()
    {
        if (_report is not { HasData: true } report) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = UsageReportCsv.FileName(report.Period),
            Filter = L.T("Excel tablosu") + " (*.csv)|*.csv",
            DefaultExt = ".csv",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            // BOM: Excel dosyayı UTF-8 olarak tanısın, Türkçe ve diğer harfler bozulmasın.
            File.WriteAllText(dialog.FileName, UsageReportCsv.Build(report, DateTime.Now, L.WindowsListSeparator), new System.Text.UTF8Encoding(true));
            ExportStatus = L.F($"Rapor kaydedildi: {dialog.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ExportStatus = L.T("Dosya yazılamadı: ") + ex.Message;
        }
    }

    [RelayCommand] private void OpenSettings() => _navigate("settings");

    private void Load()
    {
        var period = _period;
        var now = DateTime.Now;
        var version = ++_loadVersion;
        Title = period.Title(now);
        Subtitle = period.Subtitle(now);
        IsCurrent = period.Contains(now);
        CanGoNext = period.Next.Start <= now;
        TrackingDisabled = !_settings.Current.Usage.TrackingEnabled;
        IsLoading = true;
        Task.Run(() => _usage.BuildReport(period, now)).ContinueWith(t =>
        {
            if (_disposed || version != _loadVersion) return;
            IsLoading = false;
            if (t.Exception is not null)
            {
                HasData = false;
                EmptyText = L.T("Rapor hazırlanamadı. Ayrıntılar günlük dosyasında.");
                return;
            }
            Apply(t.Result, now);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static Color ParseColor(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return Colors.Gray; }
    }

    private static Brush BrushOf(string hex)
    {
        var b = new SolidColorBrush(ParseColor(hex));
        b.Freeze();
        return b;
    }

    private static string D(long sec) => Format.Duration(TimeSpan.FromSeconds(sec));

    private void Apply(UsageReport r, DateTime now)
    {
        var periodChanged = !Equals(AnimationKey, r.Period);
        _report = r;
        var daily = r.Period.Kind == ReportPeriodKind.Day;
        HasData = r.HasData;
        EmptyText = r.Period.Start > now ? L.T("Bu dönem henüz gelmedi.")
            : TrackingDisabled ? L.T("Uygulama takibi kapalı. Ayarlar → Kullanım raporları'ndan açabilirsin.")
            : r.IsPartial ? L.T("Henüz kullanım kaydı yok. Bilgisayarı kullandıkça bu ekran dolacak.")
            : L.T("Bu dönem için kullanım kaydı yok. (Kayıtlar, uygulama takibinin açık olduğu günlerde tutulur.)");

        TotalText = D(r.TotalSeconds);
        ChangeText = r.Change is { } ch
            ? Math.Abs(ch) < 0.05 ? L.F($"{r.ComparisonName} hemen hemen aynı")
              : L.F($"{(ch < 0 ? "▼" : "▲")} %{Math.Abs(ch) * 100:0} {r.ComparisonName} ({D(r.PreviousTotalSeconds)})")
            : r.PreviousTotalSeconds > 0 ? L.F($"Karşılaştırma için önceki dönemde yeterli veri yok ({D(r.PreviousTotalSeconds)})")
            : L.T("Karşılaştırma için önceki dönemde veri yok");

        string Delta(int cur, int prev) => prev == 0 ? "" : cur == prev ? L.T("öncekiyle aynı") : L.F($"önceki: {prev}");
        string DeltaT(TimeSpan cur, TimeSpan prev) => prev == TimeSpan.Zero ? "" : L.F($"önceki: {Format.Duration(prev)}");
        var rem = r.Reminders;
        var tiles = new List<StatTile>();
        if (!daily) tiles.Add(new(L.T("Günlük ortalama"), D(r.DailyAverageSeconds), L.F($"{r.ActiveDays} günde kullanım")));
        tiles.Add(new(L.T("Mola"), r.Breaks.ToString(), Delta(r.Breaks, r.PreviousBreaks)));
        tiles.Add(new(L.T("En uzun kesintisiz oturum"), r.LongestSession > TimeSpan.Zero ? Format.Duration(r.LongestSession) : "—",
            DeltaT(r.LongestSession, r.PreviousLongestSession)));
        tiles.Add(new(L.T("Hatırlatmalar"), rem.Shown == 0 ? "—" : $"{rem.Done} / {rem.Shown}",
            rem.Shown == 0 ? L.T("Gösterilen hatırlatma yok") : L.F($"uygulandı · {rem.Snoozed} ertelendi · {rem.Skipped} atlandı")));
        if (r.NightSeconds > 0) tiles.Add(new(L.T("Gece kullanımı"), D(r.NightSeconds), L.T("gece uyarısı saatleri içinde")));
        Tiles = tiles;

        Slices = r.Categories.Where(c => c.Seconds > 0)
            .Select(c => new ChartSlice(c.Name, c.Seconds, ParseColor(c.Color), L.F($"{D(c.Seconds)} · %{c.Share * 100:0}"))).ToList();

        CategoryRows = r.Categories.Where(c => c.Seconds > 0 || c.GoalMinutes > 0 || c.LimitMinutes > 0).Select(c =>
        {
            string? goal = null;
            double? progress = null;
            var level = StatusLevel.Good;
            if (c.LimitMinutes > 0)
            {
                var lim = c.LimitMinutes * 60L;
                if (daily)
                {
                    progress = Math.Min(1, c.Seconds / (double)lim);
                    goal = c.Seconds >= lim ? L.F($"Sınır ({D(lim)}) {D(c.Seconds - lim)} aşıldı") : L.F($"Sınır {D(lim)} · {D(lim - c.Seconds)} kaldı");
                    level = c.Seconds >= lim ? StatusLevel.Warning : StatusLevel.Good;
                }
                else
                {
                    goal = c.DaysOverLimit > 0 ? L.F($"Günlük sınır ({D(lim)}) {c.DaysOverLimit} gün aşıldı") : L.F($"Günlük sınır ({D(lim)}) hiç aşılmadı");
                    level = c.DaysOverLimit > 0 ? StatusLevel.Warning : StatusLevel.Good;
                }
            }
            else if (c.GoalMinutes > 0)
            {
                var g = c.GoalMinutes * 60L;
                if (daily)
                {
                    progress = Math.Min(1, c.Seconds / (double)g);
                    goal = c.Seconds >= g ? L.F($"Hedefe ulaşıldı ({D(g)})") : L.F($"Hedef {D(g)} · %{c.Seconds * 100.0 / g:0}");
                }
                else goal = L.F($"Günlük hedefe ({D(g)}) {c.DaysGoalReached} gün ulaşıldı");
                level = StatusLevel.Good;
            }
            var change = c.PreviousSeconds > 0 && r.Change is not null
                ? L.F($"önceki: {D(c.PreviousSeconds)}") : "";
            return new CategoryRow(c.Name, BrushOf(c.Color), D(c.Seconds), c.Seconds > 0 ? L.F($"%{c.Share * 100:0}") : "", goal, progress, level, change);
        }).ToList();

        SeriesColors = r.Categories.Select(c => ParseColor(c.Color)).ToList();
        TimelineBars = r.Timeline.Select(b =>
        {
            var label = daily ? $"{b.Start:HH}:00 – {b.Start.AddHours(1):HH}:00" : b.Start.ToString(L.T("d MMMM dddd"), L.Culture);
            var parts = r.Categories.Select((c, i) => (c.Name, Sec: b.SecondsPerCategory[i])).Where(x => x.Sec > 0)
                .Select(x => $"{x.Name}: {D(x.Sec)}");
            var tip = b.Total > 0 ? $"{label} · {D(b.Total)}\n{string.Join("\n", parts)}" : label;
            return new ChartBar(b.Label, b.SecondsPerCategory.Select(v => (double)v).ToList(), tip);
        }).ToList();
        HighlightIndex = r.IsPartial ? daily ? now.Hour : (int)(now.Date - r.Period.Start).TotalDays : -1;
        LabelEvery = daily ? 3 : 1;
        TimelineTitle = daily ? L.T("Gün içinde (saat saat)") : L.T("Hafta boyunca (gün gün)");

        BuildApps(r);
        Highlights = r.Highlights;

        var cur = _usage.CurrentApp;
        CurrentApp = r.IsPartial && cur is not null
            ? L.F($"Şu an: {L.Maybe(cur.DisplayName)} ({_settings.Current.Usage.Category(AppCategoryCatalog.Resolve(cur.Id, _settings.Current.Usage)).DisplayName})")
            : null;

        if (periodChanged)
        {
            AnimationKey = r.Period;
            ExportStatus = null;
        }
    }

    private void BuildApps(UsageReport r)
    {
        var options = _settings.Current.Usage.Categories.Select(c => new CategoryOption(c.Id, c.DisplayName, BrushOf(c.Color))).ToList();
        var max = r.Apps.Count > 0 ? r.Apps[0].Seconds : 0;
        var visible = ShowAllApps ? r.Apps : r.Apps.Take(12);
        Apps = visible.Select(a => new AppRowViewModel(a, options, max, OnCategoryChanged)).ToList();
        HasMoreApps = r.Apps.Count > 12;
    }

    private void OnCategoryChanged(AppRowViewModel row, CategoryOption option)
    {
        // Ayar kaydı Changed olayını tetikler ve rapor yeniden hesaplanır (grafik animasyonu oynamaz).
        _usage.SetCategory(row.Id, option.Id);
    }
}
