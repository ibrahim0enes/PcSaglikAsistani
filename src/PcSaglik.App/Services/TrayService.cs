using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H.NotifyIcon;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Models;

namespace PcSaglik.App.Services;

/// <summary>Sistem tepsisi simgesi ve sağ tık menüsü: Aç, Mola ver, Otomatik kapatmayı geçici durdur, Çıkış.</summary>
public sealed class TrayService(MonitoringService monitor, ErgonomicsEngine engine) : IDisposable
{
    private TaskbarIcon? _icon;
    private DispatcherTimer? _tooltipTimer;

    public void Create(Action open, Action takeBreak, Action exit)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Aç", open, bold: true));
        menu.Items.Add(Item("Mola ver", takeBreak));
        var pause = Item("Otomatik kapatmayı geçici durdur", () => { });
        pause.IsEnabled = false;
        pause.ToolTip = "Otomatik kapatma Aşama 2'de eklenecek";
        menu.Items.Add(pause);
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

    private void UpdateTooltip()
    {
        if (_icon is null) return;
        var score = monitor.LatestScore is { } s ? $"Sağlık skoru: {s.Value}" : "Ölçülüyor…";
        var use = engine.IsOnBreak ? "Moladasın" : $"Kesintisiz: {Format.Duration(engine.ContinuousUse)}";
        // Tepsi ipucu en fazla 127 karakter olabilir.
        _icon.ToolTipText = $"PC Sağlık Asistanı\n{score}\n{use}";
    }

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
