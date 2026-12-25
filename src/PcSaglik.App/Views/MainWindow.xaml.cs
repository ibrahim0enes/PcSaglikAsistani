using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using PcSaglik.App.ViewModels;
using Wpf.Ui.Controls;

namespace PcSaglik.App.Views;

public partial class MainWindow : FluentWindow
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        ScreenFit.ShrinkToFit(this);
        DataContext = vm;
        vm.PropertyChanged += OnVmPropertyChanged;
        Closed += (_, _) => vm.PropertyChanged -= OnVmPropertyChanged;
    }

    /// <summary>Sayfa geçişinde yumuşak belirme animasyonu.</summary>
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.CurrentPage)) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PageHost.BeginAnimation(OpacityProperty, null);
        PageHost.Opacity = 0;
        // Animasyon sayfa kurulduktan sonra başlar: kurulum süresi animasyondan yenmesin, geçiş sıçramasın.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            PageHost.Opacity = 1;
            PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            PageSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        });
    }
}
