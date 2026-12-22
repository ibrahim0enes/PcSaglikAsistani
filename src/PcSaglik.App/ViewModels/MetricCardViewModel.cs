using CommunityToolkit.Mvvm.ComponentModel;
using PcSaglik.Core.Models;
using Wpf.Ui.Controls;

namespace PcSaglik.App.ViewModels;

/// <summary>Genel Bakış'taki ölçüm kartı.</summary>
public sealed partial class MetricCardViewModel(string title, SymbolRegular symbol, double historyMax = 100) : ObservableObject
{
    public string Title { get; } = title;
    public SymbolRegular Symbol { get; } = symbol;
    public double HistoryMax { get; } = historyMax;

    [ObservableProperty] public partial string Value { get; set; } = "…";
    [ObservableProperty] public partial string Detail { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLevel))] public partial StatusLevel Level { get; set; }
    public bool HasLevel => Level != StatusLevel.Unknown;
    [ObservableProperty] public partial double[] History { get; set; } = [];
}
