using PcSaglik.App.ViewModels;
using Wpf.Ui.Controls;

namespace PcSaglik.App.Views;

public partial class JobWatchWindow : FluentWindow
{
    public JobWatchWindow(JobWatchViewModel vm)
    {
        InitializeComponent();
        ScreenFit.ShrinkToFit(this);
        DataContext = vm;
        vm.CloseRequested += _ => Close();
        Activated += (_, _) => vm.RefreshExplanation();
    }
}
