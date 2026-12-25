using System.Text;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Usage;

/// <summary>
/// Raporu Excel'de açılabilen CSV metnine çevirir: özet, kategoriler, uygulamalar ve zaman çizelgesi. Süreler sa:dk:sn
/// biçimindedir; Excel bunları her dilde süre olarak tanır ve toplayabilir.
/// </summary>
public static class UsageReportCsv
{
    /// <param name="separator">Windows bölgesinin liste ayracı (Türkçede ";"); Excel dosyayı buna göre sütunlara böler.</param>
    public static string Build(UsageReport r, DateTime now, string separator)
    {
        var sb = new StringBuilder();
        void Row(params string[] cells) => sb.AppendJoin(separator, cells.Select(c => Cell(c, separator))).Append("\r\n");
        var week = r.Period.Kind == ReportPeriodKind.Week;
        var catNames = r.Categories.ToDictionary(c => c.Id, c => c.Name);

        Row(L.T("PC Sağlık Asistanı"), r.Period.Subtitle(now));
        Row(L.T("Ekran süresi"), Time(r.TotalSeconds));
        Row(L.T("Karşılaştırılan dönem"), Time(r.PreviousTotalSeconds), r.ComparisonName);
        Row(L.T("Mola"), r.Breaks.ToString());
        Row(L.T("En uzun kesintisiz oturum"), Time((long)r.LongestSession.TotalSeconds));

        sb.Append("\r\n");
        Row(L.T("Kategori"), L.T("Süre"), L.T("Pay (%)"), L.T("Karşılaştırılan dönem"));
        foreach (var c in r.Categories) Row(c.Name, Time(c.Seconds), Percent(c.Share), Time(c.PreviousSeconds));

        sb.Append("\r\n");
        Row(L.T("Uygulama"), L.T("Kategori"), L.T("Süre"), L.T("Pay (%)"), L.T("Karşılaştırılan dönem"));
        foreach (var a in r.Apps)
            Row(a.DisplayName, catNames.GetValueOrDefault(a.CategoryId, ""), Time(a.Seconds), Percent(a.Share), Time(a.PreviousSeconds));

        sb.Append("\r\n");
        Row([week ? L.T("Gün") : L.T("Saat"), .. r.Categories.Select(c => c.Name), L.T("Toplam")]);
        foreach (var b in r.Timeline)
            Row([b.Start.ToString(week ? "yyyy-MM-dd" : "HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                .. b.SecondsPerCategory.Select(Time), Time(b.Total)]);
        return sb.ToString();
    }

    public static string FileName(ReportPeriod p) =>
        FormattableString.Invariant($"{(p.Kind == ReportPeriodKind.Week ? "rapor-hafta" : "rapor")}-{p.Start:yyyy-MM-dd}.csv");

    private static string Time(long seconds) => FormattableString.Invariant($"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}");
    private static string Percent(double share) => Math.Round(share * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Uygulama adları dış kaynaklıdır: = + - @ ile başlayan metni Excel formül sanmasın diye başına kesme işareti konur.
    /// Görünmez yön işaretleri temizlenir.
    /// </summary>
    private static string Cell(string s, string separator)
    {
        s = s.Replace("\u200E", "").Replace("\u200F", "");
        if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r') s = "'" + s;
        return s.Contains(separator) || s.AsSpan().IndexOfAny('"', '\n', '\r') >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
