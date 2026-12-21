using CommunityToolkit.Mvvm.ComponentModel;
using Wpf.Ui.Controls;

namespace PcSaglik.App.ViewModels;

public sealed record NavItem(string Key, string Title, SymbolRegular Symbol, Func<Action<string>, PageViewModel> Create);

/// <summary>Sol menü ve aktif sayfa. Sayfa değişince eski sayfa modeli Dispose edilir.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public MainViewModel(IReadOnlyList<NavItem> items)
    {
        Items = items;
        SelectedItem = items[0];
    }

    public IReadOnlyList<NavItem> Items { get; }

    [ObservableProperty] public partial NavItem? SelectedItem { get; set; }
    [ObservableProperty] public partial PageViewModel? CurrentPage { get; set; }

    partial void OnSelectedItemChanged(NavItem? value)
    {
        CurrentPage?.Dispose();
        CurrentPage = value?.Create(Navigate);
    }

    public void Navigate(string key)
    {
        var item = Items.FirstOrDefault(i => i.Key == key);
        if (item is not null) SelectedItem = item;
    }

    public void Dispose()
    {
        CurrentPage?.Dispose();
        CurrentPage = null;
    }
}
