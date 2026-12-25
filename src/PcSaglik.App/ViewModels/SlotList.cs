using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PcSaglik.App.ViewModels;

/// <summary>Listede yeri sabit kalan, içeriği değişen satır.</summary>
public sealed partial class Slot<T>(T value) : ObservableObject
{
    [ObservableProperty] public partial T Value { get; set; } = value;
}

/// <summary>
/// Sık yenilenen listeler için: satırların görsel öğeleri korunur, yalnızca değişen değerler güncellenir.
/// (Listeyi her ölçümde yenisiyle değiştirmek bütün satırları baştan kurdurur.)
/// </summary>
public sealed class SlotList<T> : ObservableCollection<Slot<T>>
{
    public void Update(IReadOnlyList<T> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (i < Count) this[i].Value = rows[i];
            else Add(new Slot<T>(rows[i]));
        }
        while (Count > rows.Count) RemoveAt(Count - 1);
    }
}
