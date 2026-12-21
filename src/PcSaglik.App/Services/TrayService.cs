using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H.NotifyIcon;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Models;
using PcSaglik.Core.Power;

namespace PcSaglik.App.Services;

/// <summary>Sistem tepsisi simgesi ve sağ tık menüsü: Aç, Mola ver, Otomatik kapatmayı geçici durdur, Çıkış.</summary>
public sealed class TrayService(MonitoringService monitor, ErgonomicsEngine engine, AutoShutdownService autoShutdown) : IDisposable
{
    private TaskbarIcon? _icon;
    private DispatcherTimer? _tooltipTimer;
    private MenuItem? _pauseItem;

    public void Create(Action open, Action takeBreak, Action exit)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Aç", open, bold: true));
        menu.Items.Add(Item("Mola ver", takeBreak));
        _pauseItem = new MenuItem();
        menu.Items.Add(_pauseItem);
        menu.Opened += (_, _) => UpdatePauseItem();
        UpdatePauseItem();
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Çıkış", exit));

        _icon = new TaskbarIcon
        {
            ToolTipText = "PC Sağlık Asistanı",
            IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico")),
            ContextMenu = menu,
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

    /// <summary>Menü her açıldığında: kapalı / durdurulmuş / çalışıyor durumuna göre öğe yeniden kurulur.</summary>
    private void UpdatePauseItem()
    {
        var item = _pauseItem!;
        item.Items.Clear();
        item.IsEnabled = true;
        item.ToolTip = null;
        // Önceki tıklama işleyicisini temizlemek için Click yerine Tag üzerinden çalışılır.
        item.Click -= OnPauseItemClick;

        var s = autoShutdown.Settings;
        if (!s.Enabled)
        {
            item.Header = "Otomatik kapatma kapalı";
            item.IsEnabled = false;
            item.ToolTip = "Ayarlar → Otomatik kapatma bölümünden açabilirsiniz";
            return;
        }
        if (autoShutdown.IsPaused)
        {
            item.Header = $"Otomatik kapatmayı sürdür ({AutoShutdownEngine.Until(s.PausedUntil!.Value, DateTime.Now)})";
            item.Click += OnPauseItemClick;
            return;
        }

        item.Header = "Otomatik kapatmayı geçici durdur";
        var now = DateTime.Now;
        item.Items.Add(Item("1 saat", () => autoShutdown.PauseUntil(DateTime.Now.AddHours(1))));
        item.Items.Add(Item("3 saat", () => autoShutdown.PauseUntil(DateTime.Now.AddHours(3))));
        var morning = AutoShutdownService.NextMorning(now);
        item.Items.Add(Item($"Yarın sabaha kadar ({morning:HH:mm})", () => autoShutdown.PauseUntil(AutoShutdownService.NextMorning(DateTime.Now))));
    }

    private void OnPauseItemClick(object sender, System.Windows.RoutedEventArgs e)
    {
        if (e.OriginalSource != sender) return; // alt öğe tıklamaları yukarı kabarcıklanır
        autoShutdown.Resume();
    }

    private void UpdateTooltip()
    {
        if (_icon is null) return;
        var score = monitor.LatestScore is { } s ? $"Sağlık skoru: {s.Value}" : "Ölçülüyor…";
        var use = engine.IsOnBreak ? "Moladasın" : $"Kesintisiz: {Format.Duration(engine.ContinuousUse)}";
        var auto = autoShutdown.Settings.Enabled ? "\nOto. kapatma: " + ShortState(autoShutdown.Status.State) + (autoShutdown.Settings.TestMode ? " (test)" : "") : "";
        // Tepsi ipucu en fazla 127 karakter olabilir.
        var text = $"PC Sağlık Asistanı\n{score}\n{use}{auto}";
        _icon.ToolTipText = text.Length > 127 ? text[..127] : text;
    }

    private static string ShortState(AutoShutdownState s) => s switch
    {
        AutoShutdownState.Paused => "durduruldu",
        AutoShutdownState.Snoozed => "ertelendi",
        AutoShutdownState.OutsideHours => "saat dışı",
        AutoShutdownState.Blocked => "engelli",
        AutoShutdownState.Countdown => "geri sayım",
        AutoShutdownState.Waiting => "boşta sayıyor",
        _ => "açık",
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
