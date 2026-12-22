using System.Globalization;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Models;

/// <summary>Seçili dile göre biçimlendirme yardımcıları.</summary>
public static class Format
{
    private static CultureInfo Tr => L.Culture;

    public static string Bytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var i = 0;
        while (bytes >= 1024 && i < units.Length - 1) { bytes /= 1024; i++; }
        return L.KeepLtr(bytes.ToString(i >= 3 ? "0.#" : "0", Tr) + " " + units[i]);
    }

    public static string Rate(double? bytesPerSec) => bytesPerSec is { } b ? Bytes(b) + L.T("/sn") : "—";

    /// <summary>"2 sa 15 dk", "45 dk", "3 gün 4 sa".</summary>
    public static string Duration(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalDays >= 1) return L.F($"{(int)t.TotalDays} gün {t.Hours} sa");
        if (t.TotalHours >= 1) return L.F($"{(int)t.TotalHours} sa {t.Minutes} dk");
        return L.F($"{t.Minutes} dk");
    }

    /// <summary>Sayaç biçimi: 01:23:45.</summary>
    public static string Clock(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    public static string Percent(double? v) => v is { } x ? L.F($"%{x:0}") : L.T("Veri yok");

    public static string Temperature(double? c) => c is { } x ? L.KeepLtr(x.ToString("0", Tr) + " °C") : L.T("Veri yok");
}
