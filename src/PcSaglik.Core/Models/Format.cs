using System.Globalization;

namespace PcSaglik.Core.Models;

/// <summary>Türkçe biçimlendirme yardımcıları.</summary>
public static class Format
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string Bytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var i = 0;
        while (bytes >= 1024 && i < units.Length - 1) { bytes /= 1024; i++; }
        return bytes.ToString(i >= 3 ? "0.#" : "0", Tr) + " " + units[i];
    }

    public static string Rate(double? bytesPerSec) => bytesPerSec is { } b ? Bytes(b) + "/sn" : "—";

    /// <summary>"2 sa 15 dk", "45 dk", "3 gün 4 sa".</summary>
    public static string Duration(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays} gün {t.Hours} sa";
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours} sa {t.Minutes} dk";
        return $"{t.Minutes} dk";
    }

    /// <summary>Sayaç biçimi: 01:23:45.</summary>
    public static string Clock(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    public static string Percent(double? v) => v is { } x ? "%" + x.ToString("0", Tr) : "Veri yok";

    public static string Temperature(double? c) => c is { } x ? x.ToString("0", Tr) + " °C" : "Veri yok";
}
