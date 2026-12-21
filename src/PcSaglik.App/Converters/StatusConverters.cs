using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PcSaglik.Core.Models;

namespace PcSaglik.App.Converters;

/// <summary>Durum → renk: İyi yeşil, Dikkat amber, Kritik kırmızı, Veri yok gri.</summary>
public sealed class StatusToBrushConverter : IValueConverter
{
    public static readonly SolidColorBrush Good = Freeze(Color.FromRgb(0x10, 0xB9, 0x81));
    public static readonly SolidColorBrush Warning = Freeze(Color.FromRgb(0xF5, 0x9E, 0x0B));
    public static readonly SolidColorBrush Critical = Freeze(Color.FromRgb(0xEF, 0x44, 0x44));
    public static readonly SolidColorBrush Unknown = Freeze(Color.FromRgb(0x9C, 0xA3, 0xAF));

    public static Brush For(StatusLevel level) => level switch
    {
        StatusLevel.Good => Good,
        StatusLevel.Warning => Warning,
        StatusLevel.Critical => Critical,
        _ => Unknown,
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is StatusLevel l ? For(l) : Unknown;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

    private static SolidColorBrush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
}

public sealed class StatusToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is StatusLevel l ? l.ToTurkish() : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Boş metin / null / 0 → Collapsed.</summary>
public sealed class EmptyToCollapsedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var empty = value switch
        {
            null => true,
            string s => string.IsNullOrWhiteSpace(s),
            int i => i == 0,
            System.Collections.ICollection c => c.Count == 0,
            _ => false,
        };
        if (parameter as string == "invert") empty = !empty;
        return empty ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class InvertBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>true → Collapsed, false → Visible.</summary>
public sealed class InvertBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
