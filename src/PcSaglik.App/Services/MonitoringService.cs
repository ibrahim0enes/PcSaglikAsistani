using Microsoft.Extensions.Logging;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Core.Monitoring;
using PcSaglik.Data;

namespace PcSaglik.App.Services;

/// <summary>
/// Tek arka plan döngüsü: ölç → ergonomi motorunu besle → dakikalık özet yaz → arayüzü bilgilendir.
/// Tek zamanlayıcı kullanılarak CPU uyanmaları en aza indirilir. Pencere kapalıyken aralık uzar ve sensörler
/// daha seyrek okunur. Döngüdeki hiçbir hata uygulamayı durdurmaz; günlüğe yazılır ve bir sonraki turda devam edilir.
/// </summary>
public sealed class MonitoringService : IDisposable
{
    /// <summary>Bu kadar süre girdi yoksa ekran süresine sayılmaz (tam ekran video hariç).</summary>
    private static readonly TimeSpan ScreenTimeIdleLimit = TimeSpan.FromMinutes(2);

    private readonly ISystemMetricsProvider _metrics;
    private readonly ISensorProvider _sensors;
    private readonly IActivityProvider _activity;
    private readonly ErgonomicsEngine _engine;
    private readonly HistoryRepository? _history;
    private readonly SettingsService _settings;
    private readonly ILogger _log;
    private readonly MinuteAggregator _aggregator = new();
    private readonly CancellationTokenSource _cts = new();

    private PeriodicTimer? _timer;
    private Task? _loop;
    private volatile bool _uiVisible;
    private long _tick;
    private SensorReadings? _lastSensors;
    private DateTime _lastTickAt;
    private DateTime _today = DateTime.Today;
    private DateTime _lastCleanup = DateTime.MinValue;
    private int _consecutiveErrors;

    public SystemSnapshot? Latest { get; private set; }
    public HealthScore? LatestScore { get; private set; }

    /// <summary>Periyodik sistem taramasının sonucu (disk sağlığı, pil, güncellemeler). Sağlık Skoruna dahil edilir.</summary>
    public Core.Analysis.SystemFacts? Facts { get; set; }
    public MetricHistory History { get; } = new();

    public TimeSpan ScreenTimeToday { get; private set; }
    public int BreaksToday { get; private set; }
    public TimeSpan LongestSessionToday { get; private set; }

    /// <summary>Her turdan sonra (arka plan iş parçacığında).</summary>
    public event Action? Updated;
    /// <summary>
    /// Her turda: zaman, bu turda ekran süresine eklenen saniye (0 = etkin değil) ve etkinlik örneği.
    /// Uygulama kullanım takibi buna bağlanır (arka plan iş parçacığında).
    /// </summary>
    public event Action<DateTime, double, ActivitySample>? Ticked;
    /// <summary>Gösterilmesi gereken hatırlatma (arka plan iş parçacığında).</summary>
    public event Action<ReminderRequest>? ReminderDue;

    public MonitoringService(ISystemMetricsProvider metrics, ISensorProvider sensors, IActivityProvider activity,
        ErgonomicsEngine engine, HistoryRepository? history, SettingsService settings, ILogger<MonitoringService> log)
    {
        _metrics = metrics;
        _sensors = sensors;
        _activity = activity;
        _engine = engine;
        _history = history;
        _settings = settings;
        _log = log;

        _engine.SessionEnded += OnSessionEnded;
        _engine.BreakStarted += OnBreakStarted;
        _settings.Changed += s =>
        {
            _engine.UpdateSettings(s.Ergonomics);
            UpdatePeriod();
        };
    }

    public void Start()
    {
        LoadTodayStats();
        _lastTickAt = DateTime.Now;
        _loop = Task.Run(LoopAsync);
    }

    /// <summary>Pencere açık/kapalı: ölçüm sıklığını ayarlar.</summary>
    public void SetUiVisible(bool visible)
    {
        _uiVisible = visible;
        UpdatePeriod();
    }

    private TimeSpan Period => TimeSpan.FromSeconds(_uiVisible
        ? _settings.Current.Monitoring.ForegroundIntervalSeconds
        : _settings.Current.Monitoring.BackgroundIntervalSeconds);

    private void UpdatePeriod()
    {
        try { if (_timer is not null) _timer.Period = Period; }
        catch (ObjectDisposedException) { }
    }

    private async Task LoopAsync()
    {
        _timer = new PeriodicTimer(Period);
        Tick();
        try
        {
            while (await _timer.WaitForNextTickAsync(_cts.Token)) Tick();
        }
        catch (OperationCanceledException) { }
    }

    private void Tick()
    {
        try
        {
            var now = DateTime.Now;
            if (now.Date != _today) RollOverDay(now);

            var metrics = _metrics.Sample();
            // Sensör okuma görece pahalıdır: pencere kapalıyken her iki turda bir.
            if (_uiVisible || _lastSensors is null || _tick % 2 == 0) _lastSensors = _sensors.Read();
            var activity = _activity.Sample();
            var snapshot = new SystemSnapshot(now, metrics, _lastSensors, activity);

            // Ekran süresi: uyku dönüşü gibi büyük boşlukları sayma.
            var delta = now - _lastTickAt;
            _lastTickAt = now;
            var plausible = delta > TimeSpan.Zero && delta < Period * 3 + TimeSpan.FromSeconds(5);
            var active = plausible && (activity.InputIdle < ScreenTimeIdleLimit || activity.PassiveScreenUse);
            if (active) ScreenTimeToday += delta;

            var reminder = _engine.Tick(activity);
            try { Ticked?.Invoke(now, active ? delta.TotalSeconds : 0, activity); }
            catch (Exception ex) { if (_consecutiveErrors < 3) _log.LogWarning(ex, "Kullanım takibi turunda hata"); }

            if (_aggregator.Add(snapshot, active ? delta.TotalSeconds : 0) is { } minute)
                Db(() => _history!.InsertMinute(minute));

            History.Add("cpu", metrics.CpuPercent);
            History.Add("ram", metrics.RamPercent);
            History.Add("gpu", metrics.GpuPercent);
            History.Add("cpuTemp", _lastSensors.CpuTemperatureC);
            History.Add("gpuTemp", _lastSensors.GpuTemperatureC);

            LatestScore = HealthScoreCalculator.Calculate(snapshot, _settings.Current.Thresholds, Facts, _settings.Current.Maintenance);
            Latest = snapshot;
            _tick++;
            _consecutiveErrors = 0;

            if (now - _lastCleanup > TimeSpan.FromHours(24))
            {
                _lastCleanup = now;
                Db(() => _history!.Cleanup(_settings.Current.Monitoring.MinuteRetentionDays, _settings.Current.Usage.RetentionDays));
            }

            Updated?.Invoke();
            if (reminder is not null) ReminderDue?.Invoke(reminder);
        }
        catch (Exception ex)
        {
            // Aynı hatanın günlüğü doldurmasını önle.
            if (_consecutiveErrors++ < 3) _log.LogError(ex, "İzleme turunda hata");
        }
    }

    private void RollOverDay(DateTime now)
    {
        _today = now.Date;
        ScreenTimeToday = TimeSpan.Zero;
        BreaksToday = 0;
        LongestSessionToday = TimeSpan.Zero;
    }

    private void LoadTodayStats()
    {
        if (_history is null) return;
        Db(() =>
        {
            ScreenTimeToday = TimeSpan.FromSeconds(_history.GetActiveSecondsSince(DateTime.Today));
            BreaksToday = _history.CountBreaksSince(DateTime.Today);
            LongestSessionToday = _history.LongestSessionSince(DateTime.Today);
        });
    }

    private void OnSessionEnded(DateTime start, DateTime end)
    {
        if (end - start > LongestSessionToday && start.Date == DateTime.Today) LongestSessionToday = end - start;
        if (end - start >= TimeSpan.FromMinutes(1)) Db(() => _history!.AddSession(start, end));
    }

    private void OnBreakStarted(DateTime at, BreakSource source)
    {
        BreaksToday++;
        Db(() => _history!.AddBreak(at, source));
        _log.LogInformation("Mola başladı ({Source})", source);
    }

    /// <summary>Veritabanı hatası izlemeyi durdurmaz.</summary>
    private void Db(Action action)
    {
        if (_history is null) return;
        try { action(); }
        catch (Exception ex) { _log.LogWarning(ex, "Veritabanı işlemi başarısız"); }
    }

    public void Stop()
    {
        _cts.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(3)); } catch { /* kapanış */ }
        if (_aggregator.Flush() is { } last) Db(() => _history!.InsertMinute(last));
        if (_engine.ContinuousUse > TimeSpan.FromMinutes(1))
        {
            var end = DateTime.Now;
            Db(() => _history!.AddSession(end - _engine.ContinuousUse, end));
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _metrics.Dispose();
        _sensors.Dispose();
        _cts.Dispose();
    }
}
