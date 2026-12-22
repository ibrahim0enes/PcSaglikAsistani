using System.Windows;
using System.Windows.Markup;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Localization;

/// <summary>XAML'de çeviri: <c>Text="{l:T 'Kaydet'}"</c>. Dil değişince pencere yeniden oluşturulur.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    [ConstructorArgument("key")] public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        L.T(Key.StartsWith("{}", StringComparison.Ordinal) ? Key[2..] : Key); // "{}": XAML'de süslü ayraçla başlayan metnin kaçışı
}

/// <summary>Pencerenin yazı yönünü ve dilini (Çince/Japonca karakter biçimleri dahil) seçili dile göre ayarlar.</summary>
public static class LocalizedWindow
{
    public static void Apply(FrameworkElement root)
    {
        root.Language = XmlLanguage.GetLanguage(L.TextCulture.IetfLanguageTag);
        root.FlowDirection = L.Language.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
