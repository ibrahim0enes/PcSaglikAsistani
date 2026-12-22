using PcSaglik.Core.Localization;

using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PcSaglik.App.Views;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;
using PcSaglik.Data;
using PcSaglik.Platform.Power;

namespace PcSaglik.App.Services;

/// <summary>
/// Otomatik kapatma akışı: izleme turlarını motora iletir, koşullar sağlanınca geri sayım penceresini açar ve
/// kullanıcının seçimine göre işlemi uygular, erteler veya iptal eder.
///
/// Güvenlik:
/// - Varsayılan olarak kapalı ve test modunda. Test modunda veya "Akışı dene" ile başlatılan geri sayımda hiçbir şey kapatılmaz.
/// - Güç işlemleri asla zorlanmaz (<see cref="PowerActions"/>).
/// - Her olay (geri sayım, iptal, erteleme, uygulama, simülasyon, engel, hata) "ne zaman, neden" bilgisiyle
///   veritabanına ve günlük dosyasına yazılır.
/// </summary>
public sealed class AutoShutdownService : IDisposable
{
    private readonly MonitoringService _monitor;
    private readonly AutoShutdownEngine _engine;
    private readonly IdleBlockerDetector _blockers;
    private readonly PowerActions _power;
    private readonly HistoryRepository? _history;
    private readonly SettingsService _settings;
    private readonly ToastNotifier _toast;
    private readonly ILogger _log;
    private Dispatcher _dispatcher = null!;
    private ShutdownCountdownWindow? _window;

    /// <summary>Durum değişti (arka plan iş parçacığında olabilir).</summary>
    public event Action? StatusChanged;

    public AutoShutdownService(MonitoringService monitor, AutoShutdownEngine engine, IdleBlockerDetector blockers,
        PowerActions power, HistoryRepository? history, SettingsService settings, ToastNotifier toast,
        ILogger<AutoShutdownService> log)
    {
        _monitor = monitor;
        _engine = engine;
        _blockers = blockers;
        _power = power;
        _history = history;
        _settings = settings;
        _toast = toast;
        _log = log;
    }

    public AutoShutdownStatus Status => _engine.Status;
    public AutoShutdownSettings Settings => _settings.Current.AutoShutdown;
    public PowerActions Power => _power;

    public void Start(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _settings.Changed += s =>
        {
            _engine.UpdateSettings(s.AutoShutdown);
            StatusChanged?.Invoke();
        };
        _monitor.Updated += OnMonitorUpdated;
        var s = Settings;
        _log.LogInformation("Otomatik kapatma: {State}, test modu: {Test}, işlem: {Action}, bekleme: {Idle} dk",
            s.Enabled ? "açık" : "kapalı", s.TestMode, s.Action, s.IdleMinutes);
    }

    private void OnMonitorUpdated()
    {
        try
        {
            if (_monitor.Latest is not { } snap) return;
            var s = Settings;
            var now = DateTime.Now;
            var activity = snap.Activity;

            // Engeller yalnızca gerektiğinde (özellik açık ve kullanıcı en az 1 dk boştayken) tespit edilir: düşük CPU.
            IReadOnlyList<string> blockers = [];
            var needBlockers = s.Enabled && _engine.Countdown is null && !(s.PausedUntil > now)
                               && activity.InputIdle >= AutoShutdownEngine.ActiveThreshold;
            if (needBlockers)
            {
                var list = new List<string>();
                if (s.BlockOnFullscreen && activity.DoNotDisturb)
                    list.Add(L.F($"{L.T(activity.DoNotDisturbReason ?? "Tam ekran uygulama")} sürüyor"));
                list.AddRange(_blockers.Detect(s, now));
                blockers = list;
            }

            var m = snap.Metrics;
            var net = (m.NetReceiveBytesPerSec ?? 0) + (m.NetSendBytesPerSec ?? 0);
            var decision = _engine.Tick(new IdleInputs(activity.InputIdle, m.CpuPercent, m.DiskBytesPerSec, net, m.GpuPercent, blockers));

            switch (decision)
            {
                case CountdownStarted c:
                    Record(PowerEventKind.CountdownStarted, c.Countdown.Action, c.Countdown.Simulated, c.Countdown.Reason);
                    _log.LogInformation("Otomatik kapatma geri sayımı: {Action} (test: {Test}). Neden: {Reason}",
                        c.Countdown.Action, c.Countdown.Simulated, c.Countdown.Reason);
                    _dispatcher.BeginInvoke(() => ShowWindow(c.Countdown));
                    break;
                case ExecuteDue e:
                    _dispatcher.BeginInvoke(() =>
                    {
                        _window?.CloseSilently();
                        Execute(e.Countdown, L.T("Geri sayım doldu"));
                    });
                    break;
                case BlockedWhileIdle b:
                    var reason = L.F($"{Core.Models.Format.Duration(b.InputIdle)} boyunca boşta, ancak: {string.Join("; ", b.Reasons)}");
                    Record(PowerEventKind.Blocked, s.Action, s.TestMode, reason);
                    _log.LogInformation("Otomatik kapatma engellendi: {Reason}", reason);
                    break;
            }
            StatusChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Otomatik kapatma turunda hata");
        }
    }

    /// <summary>"Akışı dene": her zaman simülasyon, hiçbir şey kapatılmaz.</summary>
    public bool StartTest()
    {
        var cd = _engine.StartTest();
        if (cd is null) return false;
        Record(PowerEventKind.CountdownStarted, cd.Action, true, cd.Reason);
        _log.LogInformation("Otomatik kapatma: elle deneme başlatıldı ({Action})", cd.Action);
        ShowWindow(cd);
        StatusChanged?.Invoke();
        return true;
    }

    private void ShowWindow(CountdownInfo cd)
    {
        _window?.CloseSilently();
        IReadOnlyList<OpenDocumentApp> docs = [];
        try { docs = OpenDocumentsDetector.Find(); }
        catch (Exception ex) { _log.LogDebug(ex, "Açık belgeler okunamadı"); }

        var w = new ShutdownCountdownWindow(cd, docs, _settings.Current.AutoShutdown.SnoozeMinutes);
        w.Completed += result => OnWindowCompleted(cd, result, docs);
        _window = w;
        w.Show();
        w.Activate();
    }

    private void OnWindowCompleted(CountdownInfo cd, CountdownResult result, IReadOnlyList<OpenDocumentApp> docs)
    {
        _window = null;
        switch (result)
        {
            case CountdownResult.ExecuteNow:
                Execute(_engine.TryBeginExecute(), L.T("Kullanıcı 'Şimdi uygula' dedi"), docs);
                break;
            case CountdownResult.Expired:
                Execute(_engine.TryBeginExecute(), L.T("Geri sayım doldu"), docs);
                break;
            case CountdownResult.Snooze:
                if (_engine.Snooze() is { } z)
                {
                    var until = _engine.SnoozedUntil ?? DateTime.Now;
                    Record(PowerEventKind.Snoozed, z.Action, z.Simulated, L.F($"Kullanıcı {Settings.SnoozeMinutes} dk erteledi ({AutoShutdownEngine.Until(until, DateTime.Now)})"));
                }
                break;
            default:
                if (_engine.Cancel() is { } c)
                    Record(PowerEventKind.Cancelled, c.Action, c.Simulated,
                        result == CountdownResult.Cancel ? L.T("Kullanıcı iptal etti") : L.T("Uyarı penceresi kapatıldı"));
                break;
        }
        StatusChanged?.Invoke();
    }

    private void Execute(CountdownInfo? cd, string trigger, IReadOnlyList<OpenDocumentApp>? docs = null)
    {
        if (cd is null) return; // zaten uygulandı veya iptal edildi
        var docText = docs is { Count: > 0 }
            ? L.T(" Açık belge uygulamaları: ") + string.Join(", ", docs.Select(d => d.HasUnsavedMarker ? d.Name + L.T(" (kaydedilmemiş olabilir)") : d.Name)) + "."
            : "";
        var reason = $"{trigger}. {cd.Reason}{docText}";
        var name = PowerText.ActionName(cd.Action);

        if (cd.Simulated)
        {
            Record(PowerEventKind.Simulated, cd.Action, true, reason);
            _log.LogInformation("TEST MODU: {Action} uygulanırdı. {Reason}", cd.Action, reason);
            _toast.ShowInfo(L.T("Test modu: hiçbir şey kapatılmadı"),
                L.F($"Gerçek modda şimdi '{name}' uygulanırdı. Ayrıntılar Ayarlar → Otomatik kapatma → Son olaylar'da."));
            StatusChanged?.Invoke();
            return;
        }

        // Kapatmada işlem sonlanabileceği için kayıt ÖNCE yazılır.
        Record(PowerEventKind.Executed, cd.Action, false, reason);
        _log.LogWarning("Otomatik kapatma uygulanıyor: {Action}. {Reason}", cd.Action, reason);

        Task.Run(() =>
        {
            var (ok, message) = _power.Execute(cd.Action);
            if (ok)
            {
                _log.LogInformation("Güç işlemi sonucu: {Message}", message);
                return;
            }
            Record(PowerEventKind.Failed, cd.Action, false, message);
            _log.LogError("Güç işlemi başarısız: {Message}", message);
            _dispatcher.BeginInvoke(() => _toast.ShowInfo(L.F($"{name} uygulanamadı"), message));
        });
    }

    /// <summary>Tepsi menüsü: belirtilen zamana kadar otomatik kapatmayı durdurur (yeniden başlatmada korunur).</summary>
    public void PauseUntil(DateTime until)
    {
        _settings.Update(s => s.AutoShutdown.PausedUntil = until);
        Record(PowerEventKind.Paused, null, Settings.TestMode, L.F($"Kullanıcı geçici olarak durdurdu ({AutoShutdownEngine.Until(until, DateTime.Now)})"));
        _log.LogInformation("Otomatik kapatma {Until} zamanına kadar durduruldu", until);
    }

    public void Resume()
    {
        _settings.Update(s => s.AutoShutdown.PausedUntil = null);
        Record(PowerEventKind.Resumed, null, Settings.TestMode, L.T("Kullanıcı sürdürdü"));
        _log.LogInformation("Otomatik kapatma sürdürüldü");
    }

    public bool IsPaused => Settings.PausedUntil is { } p && p > DateTime.Now;

    /// <summary>"Yarın sabaha kadar": en az 1 saat sonraki ilk 08:00.</summary>
    public static DateTime NextMorning(DateTime now)
    {
        var t = now.Date.AddHours(8);
        while (t < now.AddHours(1)) t = t.AddDays(1);
        return t;
    }

    public IReadOnlyList<PowerEventRecord> RecentEvents(int limit = 15)
    {
        if (_history is null) return [];
        try { return _history.RecentPowerEvents(limit); }
        catch (Exception ex) { _log.LogWarning(ex, "Kapatma olayları okunamadı"); return []; }
    }

    private void Record(PowerEventKind kind, PowerAction? action, bool test, string? reason)
    {
        if (_history is null) return;
        try { _history.AddPowerEvent(DateTime.Now, kind, action, test, reason); }
        catch (Exception ex) { _log.LogWarning(ex, "Kapatma olayı kaydedilemedi"); }
    }

    public void Dispose()
    {
        _monitor.Updated -= OnMonitorUpdated;
        _blockers.Dispose();
    }
}
