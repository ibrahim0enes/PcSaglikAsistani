using System.Globalization;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Usage;
using PcSaglik.Data;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Services;

/// <summary>
/// Akıllı kullanım raporları: ön plandaki uygulamanın etkin kullanım süresini dakikalık olarak kaydeder, günlük
/// hedef/sınırları denetler (nazik bildirim) ve haftalık özeti gösterir. Rapor verisini Raporlar ekranına sağlar.
///
/// Ekran süresiyle aynı tanım kullanılır: son 2 dk içinde girdi varsa veya tam ekran video/oyun açıksa etkin sayılır.
/// Gizlilik: yalnızca uygulamanın exe adı ve açıklaması saklanır; pencere başlığı, belge adı, site adresi saklanmaz.
/// </summary>
public sealed class UsageService : IDisposable
{
    private static readonly TimeSpan AlertCheckInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WeeklyCheckInterval = TimeSpan.FromMinutes(5);
    private const string WeeklyStateKey = "weekly_summary_last_week";

    private readonly MonitoringService _monitor;
    private readonly IForegroundAppProvider _foreground;
    private readonly HistoryRepository? _history;
    private readonly SettingsService _settings;
    private readonly ToastNotifier _toast;
    private readonly ILogger _log;
    private readonly object _gate = new();

    // Yazılmamış geçerli dakika
    private DateTime _minuteStart;
    private readonly Dictionary<string, double> _minute = new(StringComparer.Ordinal);
    // Bugünün uygulama toplamları (sn); sınır denetimi ve canlı rapor için
    private DateTime _today = DateTime.Today;
    private readonly Dictionary<string, double> _todayByApp = new(StringComparer.Ordinal);
    private HashSet<string> _alertsShown = [];
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _games = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _infoWritten = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastAlertCheck = DateTime.MinValue;
    private DateTime _lastWeeklyCheck = DateTime.MinValue;
    private Dispatcher? _dispatcher;
    private int _errors;

    public UsageService(MonitoringService monitor, IForegroundAppProvider foreground, HistoryRepository? history,
        SettingsService settings, ToastNotifier toast, ILogger<UsageService> log)
    {
        _monitor = monitor;
        _foreground = foreground;
        _history = history;
        _settings = settings;
        _toast = toast;
        _log = log;
    }

    /// <summary>Şu an ön plandaki uygulama (Raporlar ekranındaki "şu an" satırı için).</summary>
    public ForegroundApp? CurrentApp { get; private set; }

    public void Start(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        LoadToday();
        _monitor.Ticked += OnTick;
    }

    private void LoadToday()
    {
        if (_history is null) return;
        try
        {
            var (names, games) = _history.GetAppInfo();
            lock (_gate)
            {
                foreach (var (k, v) in names) _names[k] = v;
                _games.UnionWith(games);
                _todayByApp.Clear();
                foreach (var x in _history.GetAppUsage(_today, _today.AddDays(1)))
                    _todayByApp[x.App] = _todayByApp.GetValueOrDefault(x.App) + x.Seconds;
                _alertsShown = _history.GetUsageAlerts(_today);
            }
        }
        catch (Exception ex) { _log.LogWarning(ex, "Bugünkü kullanım verisi okunamadı"); }
    }

    /// <summary>İzleme turunda (arka plan iş parçacığı).</summary>
    private void OnTick(DateTime now, double activeSeconds, ActivitySample activity)
    {
        var s = _settings.Current.Usage;
        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);

        lock (_gate)
        {
            if (minute != _minuteStart)
            {
                FlushLocked();
                _minuteStart = minute;
            }
            if (now.Date != _today)
            {
                _today = now.Date;
                _todayByApp.Clear();
                _alertsShown = [];
            }
        }
        if (!s.TrackingEnabled)
        {
            CurrentApp = null;
            return;
        }

        var app = _foreground.GetForegroundApp();
        CurrentApp = app;
        if (app is null || activeSeconds <= 0) return;

        var isGame = activity.DoNotDisturbReason == "Tam ekran oyun";
        lock (_gate)
        {
            _minute[app.Id] = _minute.GetValueOrDefault(app.Id) + activeSeconds;
            _todayByApp[app.Id] = _todayByApp.GetValueOrDefault(app.Id) + activeSeconds;
            _names[app.Id] = app.DisplayName;
            if (isGame) _games.Add(app.Id);
        }
        if (_infoWritten.Add(app.Id) || (isGame && _infoWritten.Add(app.Id + "#game")))
            Db(() => _history!.UpsertAppInfo(app.Id, app.DisplayName, isGame));

        if (now - _lastAlertCheck >= AlertCheckInterval)
        {
            _lastAlertCheck = now;
            CheckAlerts(now, activity, s);
        }
        if (now - _lastWeeklyCheck >= WeeklyCheckInterval)
        {
            _lastWeeklyCheck = now;
            CheckWeeklySummary(now, activity, s);
        }
    }

    private void FlushLocked()
    {
        if (_minute.Count == 0 || _minuteStart == default) { _minute.Clear(); return; }
        var data = _minute.Where(kv => kv.Value >= 0.5).ToDictionary(kv => kv.Key, kv => (int)Math.Round(Math.Min(60, kv.Value)));
        var at = _minuteStart;
        _minute.Clear();
        if (data.Count > 0) Db(() => _history!.AddAppUsage(at, data));
    }

    private bool Quiet(ActivitySample activity) =>
        _settings.Current.Ergonomics is var e && ((activity.DoNotDisturb && e.RespectDoNotDisturb) || e.IsMuted(DateTime.Now));

    private void CheckAlerts(DateTime now, ActivitySample activity, UsageSettings s)
    {
        if (!s.LimitNotifications && !s.GoalNotifications) return;
        if (Quiet(activity)) return; // tam ekranda, toplantıda veya susturulmuşken rahatsız etme; bir sonraki denetimde gösterilir

        Dictionary<string, long> byCat;
        long total;
        HashSet<string> shown;
        lock (_gate)
        {
            byCat = _todayByApp.GroupBy(kv => AppCategoryCatalog.Resolve(kv.Key, s, _games.Contains(kv.Key)))
                .ToDictionary(g => g.Key, g => (long)g.Sum(kv => kv.Value));
            total = (long)_todayByApp.Values.Sum();
            shown = [.. _alertsShown];
        }
        foreach (var alert in UsageLimitEvaluator.Evaluate(byCat, total, s, shown))
        {
            lock (_gate) _alertsShown.Add(alert.Key);
            Db(() => _history!.AddUsageAlert(now, alert.Key));
            _log.LogInformation("Kullanım bildirimi: {Key}", alert.Key);
            Show(alert.Title, alert.Message);
            break; // aynı anda tek bildirim; diğerleri sonraki denetimde
        }
    }

    private void CheckWeeklySummary(DateTime now, ActivitySample activity, UsageSettings s)
    {
        if (_history is null || Quiet(activity)) return;
        try
        {
            DateTime? last = DateTime.TryParseExact(_history.GetState(WeeklyStateKey), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var d) ? d : null;
            if (WeeklySummaryPlanner.DueWeek(now, last, s) is not { } week) return;
            _history.SetState(WeeklyStateKey, week.ToString("yyyy-MM-dd"));
            var report = BuildReport(ReportPeriod.Week(week), now);
            if (report.TotalSeconds < 10 * 60) return; // anlamlı veri yok
            var (title, message) = WeeklySummaryPlanner.Compose(report);
            _log.LogInformation("Haftalık özet gösterildi ({Week:yyyy-MM-dd})", week);
            Show(title, message);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Haftalık özet hazırlanamadı"); }
    }

    private void Show(string title, string message) =>
        _dispatcher?.BeginInvoke(() => _toast.ShowInfo(title, message, "reports", L.T("Raporu aç")));

    /// <summary>Raporu veritabanı ve henüz yazılmamış son dakikadan üretir (arayüz veya arka plan iş parçacığında).</summary>
    public UsageReport BuildReport(ReportPeriod period, DateTime now)
    {
        var s = _settings.Current.Usage;
        var samples = new List<AppUsageSample>();
        var prev = new List<AppUsageSample>();
        var breaks = 0;
        var prevBreaks = 0;
        TimeSpan longest = TimeSpan.Zero, prevLongest = TimeSpan.Zero;
        var reminders = ReminderStats.Empty;
        var (cFrom, cTo) = period.ComparisonRange(now);
        if (_history is not null)
        {
            try
            {
                samples = _history.GetAppUsage(period.Start, period.End);
                prev = _history.GetAppUsage(cFrom, cTo);
                breaks = _history.CountBreaks(period.Start, period.End);
                prevBreaks = _history.CountBreaks(cFrom, cTo);
                longest = _history.LongestSession(period.Start, period.End);
                prevLongest = _history.LongestSession(cFrom, cTo);
                var o = _history.CountReminderOutcomes(period.Start, period.End);
                int C(ReminderOutcome x) => o.GetValueOrDefault(x);
                reminders = new ReminderStats(C(ReminderOutcome.Shown), C(ReminderOutcome.Done), C(ReminderOutcome.Snoozed),
                    C(ReminderOutcome.Skipped) + C(ReminderOutcome.Ignored), C(ReminderOutcome.Deferred));
            }
            catch (Exception ex) { _log.LogWarning(ex, "Rapor verisi okunamadı"); }
        }

        Dictionary<string, string> names;
        HashSet<string> games;
        lock (_gate)
        {
            // Yazılmamış geçerli dakikayı da ekle: rapor "şimdi"yi göstersin.
            if (period.Contains(_minuteStart))
                samples.AddRange(_minute.Where(kv => kv.Value >= 0.5).Select(kv => new AppUsageSample(_minuteStart, kv.Key, (int)Math.Round(kv.Value))));
            names = new(_names, StringComparer.OrdinalIgnoreCase);
            games = new(_games, StringComparer.OrdinalIgnoreCase);
        }

        // Devam eden oturum en uzun oturumdan uzunsa onu göster.
        if (period.Contains(now))
        {
            var continuous = _monitor.LongestSessionToday;
            if (continuous > longest) longest = continuous;
        }

        var e = _settings.Current.Ergonomics;
        return UsageReportBuilder.Build(new UsageReportInput
        {
            Period = period,
            Now = now,
            Settings = s,
            Samples = samples,
            PreviousSamples = prev,
            DisplayNames = names,
            Games = games,
            Breaks = breaks,
            PreviousBreaks = prevBreaks,
            LongestSession = longest,
            PreviousLongestSession = prevLongest,
            Reminders = reminders,
            NightStart = e.NightStart,
            NightEnd = e.NightEnd,
        });
    }

    /// <summary>Bugün en çok kullanılan uygulamalar (Genel Bakış için).</summary>
    public IReadOnlyList<(string App, string Name, TimeSpan Time)> TopAppsToday(int n)
    {
        lock (_gate)
        {
            return _todayByApp.OrderByDescending(kv => kv.Value).Take(n)
                .Select(kv => (kv.Key, _names.GetValueOrDefault(kv.Key) ?? kv.Key, TimeSpan.FromSeconds(kv.Value))).ToList();
        }
    }

    /// <summary>Kullanıcı bir uygulamanın kategorisini değiştirdi.</summary>
    public void SetCategory(string app, string categoryId)
    {
        _settings.Update(s =>
        {
            if (AppCategoryCatalog.DefaultCategory(app) == categoryId && !_games.Contains(app)) s.Usage.AppCategories.Remove(app);
            else s.Usage.AppCategories[app] = categoryId;
        });
    }

    /// <summary>Kullanıcı isteğiyle uygulama kullanım geçmişini siler.</summary>
    public void DeleteHistory()
    {
        lock (_gate)
        {
            _minute.Clear();
            _todayByApp.Clear();
            _games.Clear();
            _infoWritten.Clear();
            _alertsShown = [];
        }
        Db(() => _history!.DeleteAppUsageHistory());
        _log.LogInformation("Uygulama kullanım geçmişi kullanıcı isteğiyle silindi");
    }

    private void Db(Action action)
    {
        if (_history is null) return;
        try { action(); }
        catch (Exception ex) { if (_errors++ < 3) _log.LogWarning(ex, "Kullanım verisi yazılamadı"); }
    }

    public void Dispose()
    {
        _monitor.Ticked -= OnTick;
        lock (_gate) FlushLocked();
    }
}
