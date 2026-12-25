using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcSaglik.App.ViewModels;

namespace PcSaglik.App.Views;

/// <summary>
/// Sağ alt köşede beliren, odağı çalmayan hatırlatma penceresi. Basit hatırlatmalar 45 sn, zengin uyarılar
/// (uzun kullanım) 5 dk sonra yanıtsız kapanır; fare üzerinde hareket ettikçe süre yeniden başlar.
/// X ve Esc "Atla" ile aynıdır.
/// </summary>
public partial class ReminderPopup : Window
{
    private readonly DispatcherTimer _autoClose;
    private Point? _lastMouse;

    public ReminderPopup(ReminderPopupViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.CloseRequested += Close;
        _autoClose = new DispatcherTimer { Interval = vm.IsRich ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(45) };
        _autoClose.Tick += (_, _) => Close();
        ScreenFit.AnchorBottomRight(this);
        Loaded += OnLoaded;
        PreviewMouseMove += OnMouseActivity;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            vm.DismissCommand.Execute(null);
        };
        Closed += (_, _) => _autoClose.Stop();
    }

    public ReminderPopupViewModel ViewModel => (ReminderPopupViewModel)DataContext;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Yumuşak giriş animasyonu
        Root.Opacity = 0;
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _autoClose.Start();
    }

    /// <summary>
    /// Okurken kapanmasın. Yalnızca gerçek hareket sayılır: pencere duran imlecin altında açıldığında da olay gelir ve
    /// bu durumda pencere sonsuza dek açık kalmamalıdır.
    /// </summary>
    private void OnMouseActivity(object sender, MouseEventArgs e)
    {
        var p = PointToScreen(e.GetPosition(this));
        if (_lastMouse is { } last && last != p)
        {
            _autoClose.Stop();
            _autoClose.Start();
        }
        _lastMouse = p;
    }
}
