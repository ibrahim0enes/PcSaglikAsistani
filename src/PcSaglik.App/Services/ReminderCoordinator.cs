using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PcSaglik.App.ViewModels;
using PcSaglik.App.Views;
using PcSaglik.Core.Alerts;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Localization;
using PcSaglik.Data;
using PcSaglik.Platform.SystemIntegration;

namespace PcSaglik.App.Services;

/// <summary>
/// Ergonomi motorunun ürettiği hatırlatmaları gösterir ve kullanıcının yanıtını motora/veritabanına iletir.
/// - Basit hatırlatmalar: Windows toast bildirimi.
/// - Uzun kullanım uyarıları ve yönetici modunda tüm hatırlatmalar: uygulama içi pencere
///   (yükseltilmiş işlemlerde toast düğmeleri güvenilir şekilde geri dönmez).
/// Her gösterim ve yanıt (ertelendi/atlandı dahil) raporlar için kaydedilir.
/// </summary>
public sealed class ReminderCoordinator
{
    private readonly MonitoringService _monitor;
    private readonly ErgonomicsEngine _engine;
    private readonly HistoryRepository? _history;
    private readonly ToastNotifier _toast;
    private readonly SettingsService _settings;
    private readonly ILogger _log;
    private Dispatcher _dispatcher = null!;
    private ReminderPopup? _popup;
    private BreakWindow? _breakWindow;
    private bool _alertOpen;

    /// <summary>Pencereyi aç (isteğe bağlı sayfa anahtarıyla, ör. "reports").</summary>
    public event Action<string?>? OpenMainWindowRequested;

    public ReminderCoordinator(MonitoringService monitor, ErgonomicsEngine engine, HistoryRepository? history,
        ToastNotifier toast, SettingsService settings, ILogger<ReminderCoordinator> log)
    {
        _monitor = monitor;
        _engine = engine;
        _history = history;
        _toast = toast;
        _settings = settings;
        _log = log;
    }

    public void Start(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _toast.Initialize();
        _toast.Responded += (k, o, t) => _dispatcher.BeginInvoke(() => OnResponse(k, o, t));
        _toast.OpenRequested += page => _dispatcher.BeginInvoke(() => OpenMainWindowRequested?.Invoke(page));
        _monitor.ReminderDue += r => _dispatcher.BeginInvoke(() => Show(r));
        _engine.ReminderDeferred += k => Record(k, ReminderOutcome.Deferred);
    }

    // ---- Geçici susturma ----
    public DateTime? MutedUntil => _settings.Current.Ergonomics is var e && e.IsMuted(DateTime.Now) ? e.MutedUntil : null;

    public void MuteUntil(DateTime until)
    {
        _settings.Update(s => s.Ergonomics.MutedUntil = until);
        _log.LogInformation("Hatırlatmalar {Until} zamanına kadar susturuldu", until);
    }

    public void Unmute()
    {
        _settings.Update(s => s.Ergonomics.MutedUntil = null);
        _log.LogInformation("Hatırlatmalar yeniden açıldı");
    }

    /// <summary>
    /// Kritik uyarı: normalde Windows bildirimi, yönetici modunda veya bildirim gösterilemezse uygulama içi pencere.
    /// Ekranda bir hatırlatma varsa üstüne binmez, false döner.
    /// </summary>
    public bool ShowAlert(HealthAlert alert)
    {
        if (_popup is not null) return false;
        if (!Elevation.IsElevated && _toast.ShowInfo(alert.Title, alert.Message, alert.Page, L.T("Ayrıntıyı aç"))) return true;
        var vm = new ReminderPopupViewModel(alert);
        var popup = new ReminderPopup(vm);
        popup.Closed += (_, _) =>
        {
            _popup = null;
            _alertOpen = false;
            if (vm.Selected?.Action == "open") OpenMainWindowRequested?.Invoke(alert.Page);
        };
        _popup = popup;
        _alertOpen = true;
        popup.Show();
        return true;
    }

    private void Show(ReminderRequest r)
    {
        if (_alertOpen)
        {
            // Kritik uyarı ekrandayken hatırlatma onu kapatmasın; ertelenmiş gibi biraz sonra yeniden gelir.
            _engine.Acknowledge(r.Kind, ReminderOutcome.Snoozed, r.Tier);
            return;
        }
        try
        {
            Record(r.Kind, ReminderOutcome.Shown, r.Tier);
            var text = ReminderContent.For(r);
            _log.LogInformation("Hatırlatma: {Kind} (kesintisiz {Use})", r.Kind, r.ContinuousUse);

            var rich = r.Kind == ReminderKind.LongUse;
            if (!rich && !Elevation.IsElevated && _toast.Show(r, text)) return;
            ShowPopup(r, new ReminderPopupViewModel(r, text));
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Hatırlatma gösterilemedi");
        }
    }

    private void ShowPopup(ReminderRequest r, ReminderPopupViewModel vm)
    {
        _popup?.Close();
        var popup = new ReminderPopup(vm);
        popup.Closed += (_, _) =>
        {
            if (_popup == popup) _popup = null;
            var choice = vm.Selected;
            if (choice is null)
            {
                OnResponse(r.Kind, ReminderOutcome.Ignored, r.Tier);
                return;
            }
            OnResponse(r.Kind, choice.Outcome, r.Tier);
            if (choice.Action == "break") StartBreak();
            if (choice.Action == "nightlight") OpenNightLightSettings();
        };
        _popup = popup;
        popup.Show();
    }

    private void OnResponse(ReminderKind kind, ReminderOutcome outcome, double tier)
    {
        _engine.Acknowledge(kind, outcome, tier);
        Record(kind, outcome, tier);
        // Toast'tan "Molaya başla" seçildiğinde mola penceresini aç.
        if (kind == ReminderKind.Break && outcome == ReminderOutcome.Done && _popup is null && _breakWindow is null) StartBreak();
    }

    /// <summary>Manuel mola: motor mola moduna geçer, geri sayım penceresi açılır.</summary>
    public void StartBreak()
    {
        if (_breakWindow is not null) { _breakWindow.Activate(); return; }
        var duration = TimeSpan.FromMinutes(_settings.Current.Ergonomics.BreakDurationMinutes);
        _engine.StartManualBreak(duration);
        var w = new BreakWindow(duration);
        w.Closed += (_, _) =>
        {
            _breakWindow = null;
            if (w.EndedEarly) _engine.EndManualBreak();
        };
        _breakWindow = w;
        w.Show();
        w.Activate();
    }

    private static void OpenNightLightSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:nightlight") { UseShellExecute = true }); }
        catch { /* ayar sayfası açılamazsa sessizce geç */ }
    }

    private void Record(ReminderKind kind, ReminderOutcome outcome, double tier = 0)
    {
        if (_history is null) return;
        try { _history.AddReminderEvent(DateTime.Now, kind, outcome, tier); }
        catch (Exception ex) { _log.LogWarning(ex, "Hatırlatma olayı kaydedilemedi"); }
    }
}
