namespace PcSaglik.Core.Settings;

/// <summary>
/// Kritik durum bildirimleri. Eşikler "Durum eşikleri" bölümündeki Kritik değerlerdir. Hatırlatmaları susturmak
/// bunları susturmaz; buradan ayrı ayrı kapatılabilir.
/// </summary>
public sealed class AlertSettings
{
    /// <summary>İşlemci veya ekran kartı 1 dakikadan uzun süre kritik sıcaklıkta kaldı.</summary>
    public bool Overheat { get; set; } = true;
    /// <summary>Windows bir diskin arızalanmak üzere olduğunu bildiriyor.</summary>
    public bool DiskHealth { get; set; } = true;
    /// <summary>Bir sürücüde neredeyse hiç boş yer kalmadı.</summary>
    public bool DiskFull { get; set; } = true;
}
