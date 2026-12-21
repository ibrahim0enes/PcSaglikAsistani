using PcSaglik.Core.Monitoring;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Usage;

namespace PcSaglik.Core.Tests;

public class UsageSettingsTests
{
    [Fact]
    public void Defaults_have_productive_fun_communication_and_other_last()
    {
        var s = new AppSettings().Normalize().Usage;
        Assert.Equal(["productive", "fun", "communication", UsageSettings.OtherId], s.Categories.Select(c => c.Id));
        Assert.Equal(180, s.Category("fun").DailyLimitMinutes);
        Assert.Equal(240, s.Category("productive").DailyGoalMinutes);
    }

    [Fact]
    public void Normalize_restores_other_drops_duplicates_and_bad_mappings()
    {
        var s = new UsageSettings
        {
            Categories =
            [
                new() { Id = "a", Name = "  ", Color = "kırmızı", DailyLimitMinutes = 99999 },
                new() { Id = "a", Name = "Kopya" },
            ],
            AppCategories = new() { ["Code"] = "a", ["discord"] = "silinmiş" },
            RetentionDays = 3,
            WeeklySummaryHour = 40,
        };
        new AppSettings { Usage = s }.Normalize();
        Assert.Equal(["a", UsageSettings.OtherId], s.Categories.Select(c => c.Id));
        Assert.Equal("Kategori", s.Categories[0].Name);
        Assert.Matches("^#[0-9A-F]{6}$", s.Categories[0].Color);
        Assert.Equal(1440, s.Categories[0].DailyLimitMinutes);
        Assert.Equal("a", s.AppCategories["code"]);           // anahtar küçük harfe çevrildi
        Assert.False(s.AppCategories.ContainsKey("discord")); // olmayan kategori atıldı
        Assert.Equal(14, s.RetentionDays);
        Assert.Equal(23, s.WeeklySummaryHour);
    }

    [Fact]
    public void Resolve_prefers_user_then_builtin_then_game_hint_then_other()
    {
        var s = new AppSettings().Normalize().Usage;
        Assert.Equal("productive", AppCategoryCatalog.Resolve("code", s));
        Assert.Equal("communication", AppCategoryCatalog.Resolve("discord", s));
        Assert.Equal(UsageSettings.OtherId, AppCategoryCatalog.Resolve("chrome", s)); // tarayıcı: siteler takip edilmez
        Assert.Equal("fun", AppCategoryCatalog.Resolve("bilinmeyenoyun", s, isGame: true));
        Assert.Equal(UsageSettings.OtherId, AppCategoryCatalog.Resolve("bilinmeyen", s));
        s.AppCategories["code"] = "fun";
        Assert.Equal("fun", AppCategoryCatalog.Resolve("code", s));
    }
}

public class ReportPeriodTests
{
    [Fact]
    public void Week_starts_on_monday()
    {
        var p = ReportPeriod.Week(new DateTime(2026, 12, 20, 15, 0, 0)); // Pazar
        Assert.Equal(new DateTime(2026, 12, 14), p.Start);
        Assert.Equal(new DateTime(2026, 12, 21), p.End);
        Assert.Equal(DayOfWeek.Monday, ReportPeriod.Week(new DateTime(2026, 12, 21)).Start.DayOfWeek);
    }

    [Fact]
    public void Current_period_compares_with_same_elapsed_part_of_previous()
    {
        var now = new DateTime(2026, 12, 23, 14, 30, 0); // Çarşamba
        var (from, to) = ReportPeriod.Day(now).ComparisonRange(now);
        Assert.Equal(new DateTime(2026, 12, 22), from);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 30, 0), to);

        var (wf, wt) = ReportPeriod.Week(now).ComparisonRange(now);
        Assert.Equal(new DateTime(2026, 12, 14), wf);
        Assert.Equal(new DateTime(2026, 12, 16, 14, 30, 0), wt);

        var past = ReportPeriod.Day(new DateTime(2026, 12, 1));
        Assert.Equal((new DateTime(2026, 11, 30), new DateTime(2026, 12, 1)), past.ComparisonRange(now));
    }

    [Fact]
    public void Titles_are_turkish()
    {
        var now = new DateTime(2026, 12, 23, 10, 0, 0);
        Assert.Equal("Bugün", ReportPeriod.Day(now).Title(now));
        Assert.Equal("Dün", ReportPeriod.Day(now.AddDays(-1)).Title(now));
        Assert.Equal("Bu hafta", ReportPeriod.Week(now).Title(now));
        Assert.Equal("Geçen hafta", ReportPeriod.Week(now.AddDays(-7)).Title(now));
        Assert.Equal("30 Kasım–6 Aralık 2026", ReportPeriod.Week(new DateTime(2026, 12, 2)).Title(now).Replace(" – ", "–"));
    }
}

public class UsageReportBuilderTests
{
    private static readonly DateTime Day = new(2026, 12, 21); // Pazartesi
    private static readonly UsageSettings S = new AppSettings().Normalize().Usage;

    /// <summary>Başlangıçtan itibaren dakika dakika tam (60 sn) kullanım.</summary>
    private static IEnumerable<AppUsageSample> Minutes(string app, DateTime start, int minutes) =>
        Enumerable.Range(0, minutes).Select(i => new AppUsageSample(start.AddMinutes(i), app, 60));

    private static UsageReport Build(ReportPeriod p, IEnumerable<AppUsageSample> cur, IEnumerable<AppUsageSample>? prev = null,
        DateTime? now = null, int breaks = 0, TimeSpan longest = default) =>
        UsageReportBuilder.Build(new UsageReportInput
        {
            Period = p,
            Now = now ?? p.End.AddDays(1),
            Settings = S,
            Samples = cur.ToList(),
            PreviousSamples = (prev ?? []).ToList(),
            DisplayNames = new Dictionary<string, string> { ["code"] = "Visual Studio Code" },
            Breaks = breaks,
            LongestSession = longest,
        });

    [Fact]
    public void Daily_totals_categories_apps_and_hourly_timeline()
    {
        var samples = Minutes("code", Day.AddHours(9), 120)          // 2 sa verimli
            .Concat(Minutes("steam", Day.AddHours(20), 30))          // 30 dk eğlence
            .Concat(Minutes("chrome", Day.AddHours(11), 30));        // 30 dk diğer
        var r = Build(ReportPeriod.Day(Day), samples);

        Assert.Equal(3 * 3600, r.TotalSeconds);
        Assert.Equal("Visual Studio Code", r.Apps[0].DisplayName);
        Assert.Equal(2.0 / 3, r.Apps[0].Share, 3);
        Assert.Equal(2 * 3600, r.Categories.Single(c => c.Id == "productive").Seconds);
        Assert.Equal(30 * 60, r.Categories.Single(c => c.Id == "fun").Seconds);
        Assert.True(r.Apps.Single(a => a.App == "chrome").IsBrowser);

        Assert.Equal(24, r.Timeline.Count);
        Assert.Equal(3600, r.Timeline[9].Total);
        Assert.Equal(30 * 60, r.Timeline[20].SecondsPerCategory[1]); // "fun" ikinci kategori
        Assert.Equal(0, r.Timeline[3].Total);
    }

    [Fact]
    public void Samples_outside_period_are_ignored()
    {
        var r = Build(ReportPeriod.Day(Day), Minutes("code", Day.AddMinutes(-30), 60));
        Assert.Equal(30 * 60, r.TotalSeconds);
    }

    [Fact]
    public void Weekly_counts_limit_days_goal_days_and_average()
    {
        // Eğlence sınırı 3 sa: Pzt 4 sa, Sal 1 sa. Verimli hedefi 4 sa: Çar 5 sa.
        var samples = Minutes("steam", Day.AddHours(10), 240)
            .Concat(Minutes("steam", Day.AddDays(1).AddHours(10), 60))
            .Concat(Minutes("code", Day.AddDays(2).AddHours(8), 300));
        var r = Build(ReportPeriod.Week(Day), samples);

        var fun = r.Categories.Single(c => c.Id == "fun");
        Assert.Equal(1, fun.DaysOverLimit);
        Assert.Equal(1, r.Categories.Single(c => c.Id == "productive").DaysGoalReached);
        Assert.Equal(3, r.ActiveDays);
        Assert.Equal(r.TotalSeconds / 3, r.DailyAverageSeconds);
        Assert.Equal(7, r.Timeline.Count);
        Assert.Equal(240 * 60, r.Timeline[0].Total);
        Assert.Contains(r.Highlights, h => h.Contains("Eğlence") && h.Contains("1 gün aştın"));
        Assert.Contains(r.Highlights, h => h.Contains("Verimli hedefine"));
    }

    [Fact]
    public void Comparison_is_reported_only_with_enough_previous_data()
    {
        var cur = Minutes("code", Day.AddHours(9), 60);
        var r1 = Build(ReportPeriod.Day(Day), cur, Minutes("code", Day.AddDays(-1).AddHours(9), 120));
        Assert.Equal(-0.5, r1.Change!.Value, 3);
        Assert.Contains(r1.Highlights, h => h.Contains("%50 daha az"));

        var r2 = Build(ReportPeriod.Day(Day), cur, Minutes("code", Day.AddDays(-1).AddHours(9), 5));
        Assert.Null(r2.Change);
    }

    [Fact]
    public void Night_usage_breaks_and_long_sessions_appear_in_highlights()
    {
        var samples = Minutes("code", Day.AddHours(23).AddMinutes(10), 40).Concat(Minutes("code", Day.AddHours(13), 150));
        var r = Build(ReportPeriod.Day(Day), samples, longest: TimeSpan.FromMinutes(150));
        Assert.Equal(40 * 60, r.NightSeconds);
        Assert.Contains(r.Highlights, h => h.Contains("Gece"));
        Assert.Contains(r.Highlights, h => h.Contains("hiç mola kaydedilmedi"));
        Assert.Contains(r.Highlights, h => h.Contains("En uzun kesintisiz oturumun"));

        var withBreaks = Build(ReportPeriod.Day(Day), samples, breaks: 3);
        Assert.Contains(withBreaks.Highlights, h => h.Contains("3 mola"));
    }

    [Fact]
    public void Empty_period_has_no_data_and_no_highlights()
    {
        var r = Build(ReportPeriod.Day(Day), []);
        Assert.False(r.HasData);
        Assert.Empty(r.Highlights);
        Assert.All(r.Timeline, b => Assert.Equal(0, b.Total));
    }

    [Theory]
    [InlineData(23, 30, true)]
    [InlineData(2, 0, true)]
    [InlineData(5, 0, false)]
    [InlineData(12, 0, false)]
    public void Night_window_wraps_midnight(int h, int m, bool expected) =>
        Assert.Equal(expected, UsageReportBuilder.IsNight(new TimeOnly(h, m), new TimeOnly(23, 0), new TimeOnly(5, 0)));
}

public class UsageLimitEvaluatorTests
{
    private static readonly UsageSettings S = new AppSettings().Normalize().Usage;

    private static IReadOnlyList<UsageAlert> Eval(long funMin, long productiveMin, IReadOnlySet<string>? shown = null, UsageSettings? s = null) =>
        UsageLimitEvaluator.Evaluate(
            new Dictionary<string, long> { ["fun"] = funMin * 60, ["productive"] = productiveMin * 60 },
            (funMin + productiveMin) * 60, s ?? S, shown ?? new HashSet<string>());

    [Fact]
    public void No_alert_below_limits_and_goals() => Assert.Empty(Eval(179, 239));

    [Fact]
    public void Limit_then_single_follow_up_after_an_hour()
    {
        var first = Eval(181, 0);
        Assert.Single(first);
        Assert.Equal("limit:fun", first[0].Key);
        Assert.Contains("ne dersin", first[0].Message);

        Assert.Empty(Eval(200, 0, new HashSet<string> { "limit:fun" }));
        var follow = Eval(241, 0, new HashSet<string> { "limit:fun" });
        Assert.Equal("limit2:fun", Assert.Single(follow).Key);
        Assert.Empty(Eval(400, 0, new HashSet<string> { "limit:fun", "limit2:fun" }));
    }

    [Fact]
    public void Goal_reached_once_and_respects_switches()
    {
        Assert.Equal("goal:productive", Assert.Single(Eval(0, 240)).Key);
        Assert.Empty(Eval(0, 300, new HashSet<string> { "goal:productive" }));
        var off = new AppSettings().Normalize().Usage;
        off.GoalNotifications = false;
        off.LimitNotifications = false;
        Assert.Empty(Eval(500, 500, s: off));
    }

    [Fact]
    public void Screen_limit_when_configured()
    {
        var s = new AppSettings().Normalize().Usage;
        s.DailyScreenLimitMinutes = 60;
        Assert.Contains(Eval(10, 55, s: s), a => a.Key == "screen");
    }
}

public class WeeklySummaryPlannerTests
{
    private static readonly UsageSettings S = new AppSettings().Normalize().Usage; // Pazartesi 10:00

    [Fact]
    public void Due_after_configured_time_for_previous_week_once()
    {
        var monday9 = new DateTime(2026, 12, 21, 9, 0, 0);
        Assert.Null(WeeklySummaryPlanner.DueWeek(monday9, null, S));
        var monday11 = monday9.AddHours(2);
        Assert.Equal(new DateTime(2026, 12, 14), WeeklySummaryPlanner.DueWeek(monday11, null, S));
        Assert.Null(WeeklySummaryPlanner.DueWeek(monday11, new DateTime(2026, 12, 14), S));
        // Bilgisayar Çarşamba açıldıysa yine gösterilir.
        Assert.Equal(new DateTime(2026, 12, 14), WeeklySummaryPlanner.DueWeek(monday11.AddDays(2), new DateTime(2026, 12, 7), S));
    }

    [Fact]
    public void Disabled_never_due()
    {
        var s = new AppSettings().Normalize().Usage;
        s.WeeklySummaryEnabled = false;
        Assert.Null(WeeklySummaryPlanner.DueWeek(new DateTime(2026, 12, 23), null, s));
    }

    [Fact]
    public void Compose_mentions_total_breaks_and_top_app()
    {
        var day = new DateTime(2026, 12, 14);
        var samples = Enumerable.Range(0, 300).Select(i => new AppUsageSample(day.AddHours(9).AddMinutes(i), "code", 60)).ToList();
        var r = UsageReportBuilder.Build(new UsageReportInput
        {
            Period = ReportPeriod.Week(day), Now = day.AddDays(8), Settings = S, Samples = samples, Breaks = 4,
            DisplayNames = new Dictionary<string, string> { ["code"] = "Visual Studio Code" },
        });
        var (title, msg) = WeeklySummaryPlanner.Compose(r);
        Assert.Equal("Haftalık özetin hazır", title);
        Assert.Contains("5 sa 0 dk", msg);
        Assert.Contains("4 mola", msg);
        Assert.Contains("Visual Studio Code", msg);
    }
}

public class TrendBuilderTests
{
    [Fact]
    public void Fill_places_points_in_buckets_and_leaves_gaps_empty()
    {
        var from = new DateTime(2026, 12, 21, 0, 0, 0);
        var raw = new[]
        {
            new TrendPoint(from.AddMinutes(10), 20, 40, null, null, null, 50),
            new TrendPoint(from.AddMinutes(25), 30, 41, null, null, null, 51),
            new TrendPoint(from.AddHours(5), 99, 99, null, null, null, null), // aralık dışı
        };
        var pts = TrendBuilder.Fill(raw, from, TimeSpan.FromMinutes(5), 6);
        Assert.Equal(6, pts.Count);
        Assert.Equal(from.AddMinutes(5), pts[1].Start);
        Assert.Equal(20, pts[2].Cpu);
        Assert.Equal(30, pts[5].Cpu);
        Assert.False(pts[0].HasData);
        Assert.False(pts[3].HasData);
    }
}
