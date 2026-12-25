using System.Globalization;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Alerts;
using PcSaglik.Data;

namespace PcSaglik.App.Services;

/// <summary>
/// Kritik durumları (aşırı ısınma, arızalanan disk, dolu disk) her ölçümde denetler ve bildirir. Gösterim zamanları
/// veritabanında tutulur; uygulama yeniden başlayınca aynı uyarı tekrarlanmaz.
/// </summary>
public sealed class HealthAlertService : IDisposable
{
    /// <summary>Açılışta ortalık sakinleşsin; bilgisayar açılır açılmaz uyarı çıkmasın.</summary>
    private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(2);

    private readonly MonitoringService _monitor;
    private readonly ReminderCoordinator _reminders;
    private readonly HistoryRepository? _history;
    private readonly SettingsService _settings;
    private readonly ILogger _log;
    private readonly HealthAlertEngine _engine;
    private readonly Dictionary<string, DateTime?> _shown = [];
    private Dispatcher? _dispatcher;
    private DateTime _startAt;
    private volatile bool _showing;

    public HealthAlertService(MonitoringService monitor, ReminderCoordinator reminders, HistoryRepository? history,
        SettingsService settings, ILogger<HealthAlertService> log)
    {
        _monitor = monitor;
        _reminders = reminders;
        _history = history;
        _settings = settings;
        _log = log;
        _engine = new HealthAlertEngine(LastShown);
    }

    public void Start(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _startAt = DateTime.Now + StartDelay;
        _monitor.Updated += OnUpdated;
    }

    /// <summary>İzleme turunda (arka plan iş parçacığı).</summary>
    private void OnUpdated()
    {
        if (_showing || _monitor.Latest is not { } s || s.Timestamp < _startAt) return;
        var set = _settings.Current;
        var quiet = s.Activity.DoNotDisturb && set.Ergonomics.RespectDoNotDisturb;
        if (_engine.Check(s, _monitor.Facts, set.Thresholds, set.Alerts, quiet) is not { } alert) return;

        _showing = true;
        _dispatcher!.BeginInvoke(() =>
        {
            try
            {
                if (!_reminders.ShowAlert(alert)) return; // açık bir hatırlatma var; sonraki turda yeniden denenir
                var now = DateTime.Now;
                lock (_shown) _shown[alert.Key] = now;
                _engine.MarkShown(alert, now);
                _log.LogInformation("Kritik uyarı gösterildi: {Key}", alert.Key);
                try { _history?.SetState(StateKey(alert.Key), now.ToString("O", CultureInfo.InvariantCulture)); }
                catch (Exception ex) { _log.LogWarning(ex, "Uyarı zamanı kaydedilemedi"); }
            }
            catch (Exception ex) { _log.LogError(ex, "Kritik uyarı gösterilemedi"); }
            finally { _showing = false; }
        });
    }

    private static string StateKey(string key) => "alert:" + key;

    private DateTime? LastShown(string key)
    {
        lock (_shown)
        {
            if (_shown.TryGetValue(key, out var known)) return known;
            DateTime? value = null;
            try
            {
                if (DateTime.TryParse(_history?.GetState(StateKey(key)), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)) value = d;
            }
            catch (Exception ex) { _log.LogWarning(ex, "Uyarı zamanı okunamadı"); }
            return _shown[key] = value;
        }
    }

    public void Dispose() => _monitor.Updated -= OnUpdated;
}
