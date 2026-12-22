using PcSaglik.Core.Localization;

using System.Globalization;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Usage;

/// <summary>Bir dakikada bir uygulamanın ön planda etkin kullanıldığı saniye. Zaman yereldir.</summary>
public sealed record AppUsageSample(DateTime MinuteStart, string App, int Seconds);

public enum ReportPeriodKind { Day, Week }

/// <summary>Rapor dönemi: bir gün veya Pazartesi başlayan bir hafta.</summary>
public sealed record ReportPeriod(ReportPeriodKind Kind, DateTime Start)
{
    private static CultureInfo Tr => L.Culture;

    public DateTime End => Kind == ReportPeriodKind.Day ? Start.AddDays(1) : Start.AddDays(7);

    public static ReportPeriod Day(DateTime d) => new(ReportPeriodKind.Day, d.Date);
    public static ReportPeriod Week(DateTime d) => new(ReportPeriodKind.Week, WeekStart(d));

    /// <summary>Haftanın Pazartesi günü (Türkiye'de hafta Pazartesi başlar).</summary>
    public static DateTime WeekStart(DateTime d)
    {
        var date = d.Date;
        return date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    }

    public ReportPeriod Previous => Kind == ReportPeriodKind.Day ? Day(Start.AddDays(-1)) : Week(Start.AddDays(-7));
    public ReportPeriod Next => Kind == ReportPeriodKind.Day ? Day(Start.AddDays(1)) : Week(Start.AddDays(7));

    public bool Contains(DateTime t) => t >= Start && t < End;

    /// <summary>Dönemin şimdiye kadarki sonu (devam eden dönemde "şimdi").</summary>
    public DateTime EffectiveEnd(DateTime now) => now >= End ? End : now <= Start ? Start : now;

    /// <summary>
    /// Karşılaştırma aralığı: önceki dönem. Dönem devam ediyorsa önceki dönemin yalnızca aynı uzunluktaki başı alınır
    /// (ör. bugün 14:00'e kadar ↔ dün 14:00'e kadar), böylece yarım gün tam günle karşılaştırılmaz.
    /// </summary>
    public (DateTime From, DateTime To) ComparisonRange(DateTime now)
    {
        var p = Previous;
        return (p.Start, p.Start + (EffectiveEnd(now) - Start));
    }

    public string Title(DateTime now)
    {
        if (Kind == ReportPeriodKind.Day)
        {
            if (Start == now.Date) return L.T("Bugün");
            if (Start == now.Date.AddDays(-1)) return L.T("Dün");
            return Start.ToString(L.T("d MMMM yyyy, dddd"), Tr);
        }
        var cur = WeekStart(now);
        if (Start == cur) return L.T("Bu hafta");
        if (Start == cur.AddDays(-7)) return L.T("Geçen hafta");
        var last = Start.AddDays(6);
        return Start.Month == last.Month
            ? L.F($"{Start:%d}–{last:d MMMM yyyy}")
            : L.F($"{Start:d MMMM} – {last:d MMMM yyyy}");
    }

    public string Subtitle(DateTime now)
    {
        if (Kind == ReportPeriodKind.Day) return Start.ToString(L.T("d MMMM yyyy, dddd"), Tr);
        var last = Start.AddDays(6);
        return L.F($"{Start:d MMMM} – {last:d MMMM yyyy}");
    }

    public string ComparisonName(DateTime now) => (Kind, Contains(now)) switch
    {
        (ReportPeriodKind.Day, true) => L.T("dünün aynı saatine göre"),
        (ReportPeriodKind.Day, false) => L.T("önceki güne göre"),
        (_, true) => L.T("geçen haftanın aynı dönemine göre"),
        _ => L.T("önceki haftaya göre"),
    };
}

/// <summary>Hatırlatmalara verilen yanıtlar (raporlara yansır).</summary>
public sealed record ReminderStats(int Shown, int Done, int Snoozed, int Skipped, int Deferred)
{
    public static readonly ReminderStats Empty = new(0, 0, 0, 0, 0);
    public int Responded => Done + Snoozed + Skipped;
}

public sealed record CategoryUsage(
    string Id, string Name, string Color, long Seconds, double Share, long PreviousSeconds,
    int GoalMinutes, int LimitMinutes, int DaysOverLimit, int DaysGoalReached);

public sealed record AppUsage(string App, string DisplayName, string CategoryId, bool UserAssigned, bool IsBrowser,
    long Seconds, double Share, long PreviousSeconds);

/// <summary>Zaman çizelgesinin bir dilimi (günlükte saat, haftalıkta gün). Değerler rapordaki kategori sırasıyla.</summary>
public sealed record TimelineBucket(DateTime Start, string Label, IReadOnlyList<long> SecondsPerCategory)
{
    public long Total => SecondsPerCategory.Sum();
}

public sealed record UsageReport(
    ReportPeriod Period,
    bool IsPartial,
    string ComparisonName,
    long TotalSeconds,
    long PreviousTotalSeconds,
    IReadOnlyList<CategoryUsage> Categories,
    IReadOnlyList<AppUsage> Apps,
    IReadOnlyList<TimelineBucket> Timeline,
    int Breaks,
    int PreviousBreaks,
    TimeSpan LongestSession,
    TimeSpan PreviousLongestSession,
    ReminderStats Reminders,
    long NightSeconds,
    int ActiveDays,
    int DaysOverScreenLimit,
    IReadOnlyList<string> Highlights)
{
    public bool HasData => TotalSeconds > 0;

    /// <summary>Önceki döneme göre değişim oranı; karşılaştırma anlamsızsa (önceki &lt; 10 dk) null.</summary>
    public double? Change => PreviousTotalSeconds >= 600 ? (TotalSeconds - PreviousTotalSeconds) / (double)PreviousTotalSeconds : null;

    /// <summary>Haftalıkta: kullanım olan gün başına ortalama.</summary>
    public long DailyAverageSeconds => ActiveDays > 0 ? TotalSeconds / ActiveDays : 0;
}

public sealed record UsageReportInput
{
    public required ReportPeriod Period { get; init; }
    public required DateTime Now { get; init; }
    public required UsageSettings Settings { get; init; }
    public required IReadOnlyList<AppUsageSample> Samples { get; init; }
    public IReadOnlyList<AppUsageSample> PreviousSamples { get; init; } = [];
    public IReadOnlyDictionary<string, string> DisplayNames { get; init; } = new Dictionary<string, string>();
    public IReadOnlySet<string> Games { get; init; } = new HashSet<string>();
    public int Breaks { get; init; }
    public int PreviousBreaks { get; init; }
    public TimeSpan LongestSession { get; init; }
    public TimeSpan PreviousLongestSession { get; init; }
    public ReminderStats Reminders { get; init; } = ReminderStats.Empty;
    public TimeOnly NightStart { get; init; } = new(23, 0);
    public TimeOnly NightEnd { get; init; } = new(5, 0);
}

/// <summary>Ham kullanım kayıtlarından günlük/haftalık rapor üretir (saf mantık, test edilir).</summary>
public static class UsageReportBuilder
{
    private static CultureInfo Tr => L.Culture;

    public static UsageReport Build(UsageReportInput i)
    {
        var s = i.Settings;
        var period = i.Period;
        var cats = s.Categories;
        var catIndex = cats.Select((c, idx) => (c.Id, idx)).ToDictionary(x => x.Id, x => x.idx);

        string CatOf(string app) => AppCategoryCatalog.Resolve(app, s, i.Games.Contains(app));

        var samples = i.Samples.Where(x => period.Contains(x.MinuteStart) && x.Seconds > 0).ToList();
        var prev = i.PreviousSamples.Where(x => x.Seconds > 0).ToList();

        // Uygulamalar
        var prevByApp = prev.GroupBy(x => x.App).ToDictionary(g => g.Key, g => (long)g.Sum(x => x.Seconds));
        long total = samples.Sum(x => (long)x.Seconds);
        long prevTotal = prev.Sum(x => (long)x.Seconds);
        var apps = samples.GroupBy(x => x.App)
            .Select(g =>
            {
                var sec = g.Sum(x => (long)x.Seconds);
                return new AppUsage(g.Key, i.DisplayNames.TryGetValue(g.Key, out var n) && !string.IsNullOrWhiteSpace(n) ? L.Maybe(n) : g.Key,
                    CatOf(g.Key), AppCategoryCatalog.IsUserAssigned(g.Key, s), AppCategoryCatalog.Browsers.Contains(g.Key),
                    sec, total > 0 ? sec / (double)total : 0, prevByApp.GetValueOrDefault(g.Key));
            })
            .OrderByDescending(a => a.Seconds).ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        // Gün bazında kategori toplamları (hedef/limit günleri için)
        var perDay = samples.GroupBy(x => x.MinuteStart.Date)
            .ToDictionary(g => g.Key, g => g.GroupBy(x => CatOf(x.App)).ToDictionary(c => c.Key, c => c.Sum(x => (long)x.Seconds)));
        var activeDays = perDay.Count(d => d.Value.Values.Sum() >= 60);
        var daysOverScreen = s.DailyScreenLimitMinutes > 0
            ? perDay.Count(d => d.Value.Values.Sum() >= s.DailyScreenLimitMinutes * 60L) : 0;

        var prevByCat = prev.GroupBy(x => CatOf(x.App)).ToDictionary(g => g.Key, g => g.Sum(x => (long)x.Seconds));
        var byCat = samples.GroupBy(x => CatOf(x.App)).ToDictionary(g => g.Key, g => g.Sum(x => (long)x.Seconds));
        var categories = cats.Select(c =>
        {
            var sec = byCat.GetValueOrDefault(c.Id);
            return new CategoryUsage(c.Id, c.DisplayName, c.Color, sec, total > 0 ? sec / (double)total : 0, prevByCat.GetValueOrDefault(c.Id),
                c.DailyGoalMinutes, c.DailyLimitMinutes,
                c.DailyLimitMinutes > 0 ? perDay.Count(d => d.Value.GetValueOrDefault(c.Id) >= c.DailyLimitMinutes * 60L) : 0,
                c.DailyGoalMinutes > 0 ? perDay.Count(d => d.Value.GetValueOrDefault(c.Id) >= c.DailyGoalMinutes * 60L) : 0);
        }).ToList();

        // Zaman çizelgesi
        var buckets = new List<TimelineBucket>();
        var count = period.Kind == ReportPeriodKind.Day ? 24 : 7;
        var arrays = Enumerable.Range(0, count).Select(_ => new long[cats.Count]).ToArray();
        foreach (var x in samples)
        {
            var b = period.Kind == ReportPeriodKind.Day ? x.MinuteStart.Hour : (int)(x.MinuteStart.Date - period.Start).TotalDays;
            if (b < 0 || b >= count) continue;
            arrays[b][catIndex.GetValueOrDefault(CatOf(x.App), cats.Count - 1)] += x.Seconds;
        }
        for (var b = 0; b < count; b++)
        {
            var start = period.Kind == ReportPeriodKind.Day ? period.Start.AddHours(b) : period.Start.AddDays(b);
            var label = period.Kind == ReportPeriodKind.Day ? b.ToString("00") : start.ToString(L.T("ddd d"), Tr);
            buckets.Add(new TimelineBucket(start, label, arrays[b]));
        }

        var night = samples.Where(x => IsNight(TimeOnly.FromDateTime(x.MinuteStart), i.NightStart, i.NightEnd)).Sum(x => (long)x.Seconds);

        var partial = period.Contains(i.Now);
        var report = new UsageReport(period, partial, period.ComparisonName(i.Now), total, prevTotal, categories, apps, buckets,
            i.Breaks, i.PreviousBreaks, i.LongestSession, i.PreviousLongestSession, i.Reminders, night, activeDays, daysOverScreen, []);
        return report with { Highlights = Highlights(report, s) };
    }

    public static bool IsNight(TimeOnly t, TimeOnly start, TimeOnly end) =>
        start <= end ? t >= start && t < end : t >= start || t < end;

    private static string D(long seconds) => Format.Duration(TimeSpan.FromSeconds(seconds));

    /// <summary>Raporun öne çıkan bulguları (kısa, yargılamayan cümleler).</summary>
    private static IReadOnlyList<string> Highlights(UsageReport r, UsageSettings s)
    {
        var list = new List<string>();
        if (!r.HasData) return list;
        var week = r.Period.Kind == ReportPeriodKind.Week;

        if (r.Change is { } ch)
        {
            var pct = Math.Abs(ch * 100);
            list.Add(pct < 5
                ? L.F($"Ekran süren {r.ComparisonName} hemen hemen aynı ({D(r.PreviousTotalSeconds)} → {D(r.TotalSeconds)}).")
                : L.F($"Ekran süren {r.ComparisonName} %{pct:0} {(ch < 0 ? L.T("daha az") : L.T("daha fazla"))} ({D(r.PreviousTotalSeconds)} → {D(r.TotalSeconds)})."));
        }

        if (r.Apps.Count > 0)
        {
            var top = r.Apps[0];
            list.Add(L.F($"En çok kullandığın uygulama: {top.DisplayName} ({D(top.Seconds)}, %{top.Share * 100:0})."));
        }

        var topCat = r.Categories.Where(c => c.Seconds > 0).MaxBy(c => c.Seconds);
        if (topCat is not null && topCat.Id != UsageSettings.OtherId)
            list.Add(L.F($"Zamanının en büyük kısmı {topCat.Name} kategorisinde geçti (%{topCat.Share * 100:0})."));

        foreach (var c in r.Categories)
        {
            if (c.LimitMinutes > 0 && c.DaysOverLimit > 0)
                list.Add(week
                    ? L.F($"{c.Name} için günlük sınırı ({D(c.LimitMinutes * 60L)}) {c.DaysOverLimit} gün aştın.")
                    : L.F($"{c.Name} için günlük sınırı ({D(c.LimitMinutes * 60L)}) {D(c.Seconds - c.LimitMinutes * 60L)} aştın."));
            if (c.GoalMinutes > 0)
            {
                if (week && c.DaysGoalReached > 0)
                    list.Add(L.F($"{c.Name} hedefine ({D(c.GoalMinutes * 60L)}) {c.DaysGoalReached} gün ulaştın."));
                else if (!week && c.DaysGoalReached > 0)
                    list.Add(L.F($"{c.Name} hedefine ulaştın ({D(c.Seconds)} / {D(c.GoalMinutes * 60L)})."));
            }
        }
        if (s.DailyScreenLimitMinutes > 0 && r.DaysOverScreenLimit > 0)
            list.Add(week
                ? L.F($"Günlük ekran süresi sınırını ({D(s.DailyScreenLimitMinutes * 60L)}) {r.DaysOverScreenLimit} gün aştın.")
                : L.F($"Günlük ekran süresi sınırını ({D(s.DailyScreenLimitMinutes * 60L)}) aştın."));

        if (r.Breaks > 0 && r.TotalSeconds >= 3600)
            list.Add(L.F($"Ortalama her {D(r.TotalSeconds / r.Breaks)} kullanımda bir mola verdin ({r.Breaks} mola)."));
        else if (r.Breaks == 0 && r.TotalSeconds >= 2 * 3600)
            list.Add(L.T("Bu dönemde hiç mola kaydedilmedi. 50–60 dakikada bir kısa mola göz ve kas yorgunluğunu azaltır."));

        if (r.LongestSession >= TimeSpan.FromHours(2))
            list.Add(L.F($"En uzun kesintisiz oturumun {Format.Duration(r.LongestSession)} sürdü. Uzun oturumları kısa molalarla bölmek önerilir."));

        if (r.NightSeconds >= 15 * 60)
            list.Add(L.F($"Gece geç saatlerde {D(r.NightSeconds)} kullanım var; bu uyku düzenini etkileyebilir."));

        var rem = r.Reminders;
        if (rem.Responded >= 3)
            list.Add(L.F($"Yanıtladığın hatırlatmalar: %{rem.Done * 100.0 / rem.Responded:0} uygulandı, " +
                     $"%{rem.Snoozed * 100.0 / rem.Responded:0} ertelendi, %{rem.Skipped * 100.0 / rem.Responded:0} atlandı."));
        return list;
    }
}
