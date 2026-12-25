using System.ComponentModel;
using System.Windows.Media;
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
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        PageSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
    }
}
