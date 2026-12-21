using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcSaglik.App.ViewModels;

namespace PcSaglik.App.Views;

/// <summary>
/// Sağ alt köşede beliren, odağı çalmayan hatırlatma penceresi. Basit hatırlatmalar 45 sn, zengin uyarılar
/// (uzun kullanım) 5 dk sonra yanıtsız kapanır.
/// </summary>
public partial class ReminderPopup : Window
{
    private readonly DispatcherTimer _autoClose;

    public ReminderPopup(ReminderPopupViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.CloseRequested += Close;
        _autoClose = new DispatcherTimer { Interval = vm.IsRich ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(45) };
        _autoClose.Tick += (_, _) => Close();
        Loaded += OnLoaded;
        Closed += (_, _) => _autoClose.Stop();
    }

    public ReminderPopupViewModel ViewModel => (ReminderPopupViewModel)DataContext;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - ActualWidth;
        Top = wa.Bottom - ActualHeight;
        // Yumuşak giriş animasyonu
        Root.Opacity = 0;
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _autoClose.Start();
    }
}
