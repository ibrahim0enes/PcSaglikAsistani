using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H.NotifyIcon;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Models;
using PcSaglik.Core.Power;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Services;

/// <summary>Sistem tepsisi simgesi ve sağ tık menüsü: Aç, Mola ver, Hatırlatmaları sustur, Otomatik kapatmayı geçici durdur, Çıkış.</summary>
public sealed class TrayService(MonitoringService monitor, ErgonomicsEngine engine, AutoShutdownService autoShutdown,
    JobWatchService jobs, ReminderCoordinator reminders, SettingsService settings) : IDisposable
{
    private TaskbarIcon? _icon;
    private DispatcherTimer? _tooltipTimer;
    private MenuItem? _pauseItem;
    private MenuItem? _muteItem;
    private MenuItem? _jobItem;
    private Action? _openJobWindow;
    private Func<ContextMenu>? _buildMenu;

    public void Create(Action open, Action takeBreak, Action openJobWindow, Action exit)
    {
        _openJobWindow = openJobWindow;
        _buildMenu = () => BuildMenu(open, takeBreak, exit);

        _icon = new TaskbarIcon
        {
            ToolTipText = L.T("PC Sağlık Asistanı"),
            IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico")),
            ContextMenu = _buildMenu(),
            NoLeftClickDelay = true,
        };
        _icon.TrayLeftMouseUp += (_, _) => open();
        // Verimlilik modu kapalı: hatırlatma zamanlamasının Windows tarafından geciktirilmemesi için.
        _icon.ForceCreate(enablesEfficiencyMode: false);

        _tooltipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _tooltipTimer.Tick += (_, _) => UpdateTooltip();
        _tooltipTimer.Start();
        UpdateTooltip();
    }

    /// <summary>Dil değişince menü ve ipucu yeni dilde kurulur (simge yerinde kalır).</summary>
    public void RefreshLanguage()
    {
        if (_icon is null || _buildMenu is null) return;
        _icon.ContextMenu = _buildMenu();
        UpdateTooltip();
    }

    private ContextMenu BuildMenu(Action open, Action takeBreak, Action exit)
    {
        var menu = new ContextMenu();
        Localization.LocalizedWindow.Apply(menu);
        menu.Items.Add(Item(L.T("Aç"), open, bold: true));
        menu.Items.Add(Item(L.T("Mola ver"), takeBreak));
        _muteItem = new MenuItem();
        menu.Items.Add(_muteItem);
        _jobItem = new MenuItem();
        _jobItem.Click += (_, _) =>
        {
            if (jobs.Current is not null) jobs.StopJob();
            else _openJobWindow?.Invoke();
        };
        menu.Items.Add(_jobItem);
        _pauseItem = new MenuItem();
        menu.Items.Add(_pauseItem);
        menu.Opened += (_, _) => { UpdateMuteItem(); UpdatePauseItem(); UpdateJobItem(); };
        UpdateMuteItem();
        UpdateJobItem();
        UpdatePauseItem();
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L.T("Çıkış"), exit));

        Localization.LocalizedWindow.Apply(menu);
        return menu;
    }

    /// <summary>Menü her açıldığında: kapalı / durdurulmuş / çalışıyor durumuna göre öğe yeniden kurulur.</summary>
    private void UpdatePauseItem()
    {
        var item = _pauseItem!;
        ResetItem(item, OnPauseItemClick);

        var s = autoShutdown.Settings;
        if (!s.Enabled)
        {
            item.Header = L.T("Otomatik kapatma kapalı");
            item.IsEnabled = false;
            item.ToolTip = L.T("Ayarlar → Otomatik kapatma bölümünden açabilirsiniz");
            return;
        }
        if (autoShutdown.IsPaused)
        {
            item.Header = L.F($"Otomatik kapatmayı sürdür ({AutoShutdownEngine.Until(s.PausedUntil!.Value, DateTime.Now)})");
            item.Click += OnPauseItemClick;
            return;
        }

        item.Header = L.T("Otomatik kapatmayı geçici durdur");
        AddDurations(item, autoShutdown.PauseUntil);
    }

    /// <summary>Hatırlatmaları geçici susturma. Kritik uyarıları ve kapatma uyarısını etkilemez.</summary>
    private void UpdateMuteItem()
    {
        var item = _muteItem!;
        ResetItem(item, OnMuteItemClick);

        if (!settings.Current.Ergonomics.Enabled)
        {
            item.Header = L.T("Hatırlatmalar kapalı");
            item.IsEnabled = false;
            item.ToolTip = L.T("Ayarlar → Sağlıklı kullanım bölümünden açabilirsiniz");
            return;
        }
        if (reminders.MutedUntil is { } until)
        {
            item.Header = L.F($"Hatırlatmaları sürdür ({AutoShutdownEngine.Until(until, DateTime.Now)})");
            item.Click += OnMuteItemClick;
            return;
        }
        item.Header = L.T("Hatırlatmaları sustur");
        AddDurations(item, reminders.MuteUntil);
    }

    private static void ResetItem(MenuItem item, System.Windows.RoutedEventHandler click)
    {
        item.Items.Clear();
        item.IsEnabled = true;
        item.ToolTip = null;
        item.Click -= click;
    }

    private static void AddDurations(MenuItem item, Action<DateTime> until)
    {
        item.Items.Add(Item(L.T("1 saat"), () => until(DateTime.Now.AddHours(1))));
        item.Items.Add(Item(L.T("3 saat"), () => until(DateTime.Now.AddHours(3))));
        var morning = AutoShutdownService.NextMorning(DateTime.Now);
        item.Items.Add(Item(L.F($"Yarın sabaha kadar ({morning:HH:mm})"), () => until(AutoShutdownService.NextMorning(DateTime.Now))));
    }

    private void OnMuteItemClick(object sender, System.Windows.RoutedEventArgs e)
    {
        if (e.OriginalSource != sender) return;
        reminders.Unmute();
        UpdateTooltip();
    }

    private void UpdateJobItem()
    {
        if (_jobItem is null) return;
        _jobItem.Header = jobs.Current is { } j ? L.F($"İş izlemeyi durdur ({j.Name})") : L.T("İş bitince uyut…");
    }

    private void OnPauseItemClick(object sender, System.Windows.RoutedEventArgs e)
    {
        if (e.OriginalSource != sender) return; // alt öğe tıklamaları yukarı kabarcıklanır
        autoShutdown.Resume();
    }

    private void UpdateTooltip()
    {
        if (_icon is null) return;
        var score = monitor.LatestScore is { } s ? L.F($"Sağlık skoru: {s.Value}") : L.T("Ölçülüyor…");
        var use = engine.IsOnBreak ? L.T("Moladasın") : L.F($"Kesintisiz: {Format.Duration(engine.ContinuousUse)}");
        var muted = reminders.MutedUntil is not null ? L.T("\nHatırlatmalar susturuldu") : "";
        var auto = autoShutdown.Settings.Enabled ? L.T("\nOto. kapatma: ") + ShortState(autoShutdown.Status.State) + (autoShutdown.Settings.TestMode ? L.T(" (test)") : "") : "";
        var job = jobs.Current is { } j ? L.T("\nİzlenen iş: ") + j.Name : "";
        // Tepsi ipucu en fazla 127 karakter olabilir.
        var text = L.F($"PC Sağlık Asistanı\n{score}\n{use}{muted}{job}{auto}");
        _icon.ToolTipText = text.Length > 127 ? text[..127] : text;
    }

    private static string ShortState(AutoShutdownState s) => s switch
    {
        AutoShutdownState.Paused => L.T("durduruldu"),
        AutoShutdownState.Snoozed => L.T("ertelendi"),
        AutoShutdownState.OutsideHours => L.T("saat dışı"),
        AutoShutdownState.Blocked => L.T("engelli"),
        AutoShutdownState.Countdown => L.T("geri sayım"),
        AutoShutdownState.Waiting => L.T("boşta sayıyor"),
        _ => L.T("açık"),
    };

    private static MenuItem Item(string header, Action action, bool bold = false)
    {
        var mi = new MenuItem { Header = header };
        if (bold) mi.FontWeight = System.Windows.FontWeights.SemiBold;
        mi.Click += (_, _) => action();
        return mi;
    }

    public void Dispose()
    {
        _tooltipTimer?.Stop();
        _icon?.Dispose();
        _icon = null;
    }
}
