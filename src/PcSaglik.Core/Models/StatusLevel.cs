using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Models;

/// <summary>Renk kodlu durum: İyi / Dikkat / Kritik. Unknown = veri yok.</summary>
public enum StatusLevel
{
    Unknown = 0,
    Good = 1,
    Warning = 2,
    Critical = 3,
}

public static class StatusLevelExtensions
{
    public static string ToTurkish(this StatusLevel level) => level switch
    {
        StatusLevel.Good => L.T("İyi"),
        StatusLevel.Warning => L.T("Dikkat"),
        StatusLevel.Critical => L.T("Kritik"),
        _ => L.T("Veri yok"),
    };

    public static StatusLevel Max(StatusLevel a, StatusLevel b) => (StatusLevel)Math.Max((int)a, (int)b);
}
