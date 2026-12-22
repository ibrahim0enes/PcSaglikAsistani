using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Usage;

public enum UsageAlertKind { CategoryLimit, CategoryLimitFollowUp, ScreenLimit, Goal }

/// <summary>Gösterilecek nazik uyarı. <see cref="Key"/> gün içinde tekrar gösterilmemesi için kullanılır.</summary>
public sealed record UsageAlert(string Key, UsageAlertKind Kind, string Title, string Message);

/// <summary>
/// Günlük hedef ve sınırların denetimi. Her uyarı günde bir kez gösterilir; sınır aşıldıktan bir saat sonra
/// yalnızca bir kez daha hatırlatılır. Dil yargılamayan ve önerici tutulur.
/// </summary>
public static class UsageLimitEvaluator
{
    public static readonly TimeSpan FollowUpAfter = TimeSpan.FromHours(1);

    public static IReadOnlyList<UsageAlert> Evaluate(
        IReadOnlyDictionary<string, long> secondsByCategory, long totalSeconds, UsageSettings s, IReadOnlySet<string> alreadyShown)
    {
        var list = new List<UsageAlert>();
        static string D(long sec) => Format.Duration(TimeSpan.FromSeconds(sec));

        foreach (var c in s.Categories)
        {
            var sec = secondsByCategory.GetValueOrDefault(c.Id);
            if (s.LimitNotifications && c.DailyLimitMinutes > 0)
            {
                var limit = c.DailyLimitMinutes * 60L;
                var key = $"limit:{c.Id}";
                var followKey = $"limit2:{c.Id}";
                if (sec >= limit + (long)FollowUpAfter.TotalSeconds && !alreadyShown.Contains(followKey))
                {
                    list.Add(new UsageAlert(followKey, UsageAlertKind.CategoryLimitFollowUp,
                        L.F($"{c.DisplayName}: sınırın üzerinde 1 saat"),
                        L.F($"Bugün {c.DisplayName} uygulamalarında {D(sec)} geçirdin (sınır: {D(limit)}). Belki gözlerini dinlendirip " +
                        $"kısa bir yürüyüş yapmanın zamanıdır. Bugün bu konuda başka uyarı gelmeyecek.")));
                }
                else if (sec >= limit && !alreadyShown.Contains(key) && !alreadyShown.Contains(followKey))
                {
                    list.Add(new UsageAlert(key, UsageAlertKind.CategoryLimit,
                        L.F($"{c.DisplayName} için günlük sınırına ulaştın"),
                        L.F($"Bugün {c.DisplayName} uygulamalarında {D(sec)} geçirdin (sınır: {D(limit)}). Kısa bir mola vermeye ne dersin? " +
                        $"Sınırı Ayarlar → Kullanım raporları'ndan değiştirebilirsin.")));
                }
            }
            if (s.GoalNotifications && c.DailyGoalMinutes > 0)
            {
                var goal = c.DailyGoalMinutes * 60L;
                var key = $"goal:{c.Id}";
                if (sec >= goal && !alreadyShown.Contains(key))
                    list.Add(new UsageAlert(key, UsageAlertKind.Goal,
                        L.F($"Tebrikler, {c.DisplayName} hedefine ulaştın"),
                        L.F($"Bugün {c.DisplayName} uygulamalarında {D(sec)} geçirdin (hedef: {D(goal)}). Gözlerini ve sırtını dinlendirmeyi unutma.")));
            }
        }

        if (s.LimitNotifications && s.DailyScreenLimitMinutes > 0)
        {
            var limit = s.DailyScreenLimitMinutes * 60L;
            if (totalSeconds >= limit && !alreadyShown.Contains("screen"))
                list.Add(new UsageAlert("screen", UsageAlertKind.ScreenLimit,
                    L.T("Günlük ekran süresi sınırına ulaştın"),
                    L.F($"Bugünkü ekran süren {D(totalSeconds)} oldu (sınır: {D(limit)}). Uygunsa günü burada bitirmeyi düşünebilirsin.")));
        }
        return list;
    }
}

/// <summary>
/// Haftalık özet bildiriminin zamanı. Özet, son tamamlanan takvim haftasını (Pzt–Paz) kapsar ve seçilen gün/saatten
/// sonraki ilk etkin anda bir kez gösterilir. Bilgisayar o hafta hiç açılmazsa atlanır.
/// </summary>
public static class WeeklySummaryPlanner
{
    /// <summary>Özetlenmesi gereken haftanın başlangıcı veya null.</summary>
    public static DateTime? DueWeek(DateTime now, DateTime? lastSentWeekStart, UsageSettings s)
    {
        if (!s.WeeklySummaryEnabled) return null;
        var thisWeek = ReportPeriod.WeekStart(now);
        var due = thisWeek.AddDays(((int)s.WeeklySummaryDay + 6) % 7).AddHours(s.WeeklySummaryHour);
        if (now < due) return null;
        var target = thisWeek.AddDays(-7);
        if (lastSentWeekStart is { } last && last >= target) return null;
        return target;
    }

    public static (string Title, string Message) Compose(UsageReport r)
    {
        static string D(long sec) => Format.Duration(TimeSpan.FromSeconds(sec));
        var parts = new List<string> { L.F($"Ekran süresi {D(r.TotalSeconds)}") };
        if (r.Change is { } ch && Math.Abs(ch) >= 0.05)
            parts[0] += L.F($" (önceki haftaya göre %{Math.Abs(ch) * 100:0} {(ch < 0 ? L.T("az") : L.T("fazla"))})");
        parts.Add(L.F($"{r.Breaks} mola"));
        if (r.LongestSession > TimeSpan.Zero) parts.Add(L.F($"en uzun oturum {Format.Duration(r.LongestSession)}"));
        if (r.Apps.Count > 0) parts.Add(L.F($"en çok {r.Apps[0].DisplayName}"));
        var over = r.Categories.Where(c => c.DaysOverLimit > 0).Select(c => L.F($"{c.Name} sınırı {c.DaysOverLimit} gün aşıldı")).ToList();
        var msg = string.Join(" · ", parts) + "." + (over.Count > 0 ? " " + string.Join(", ", over) + "." : "");
        return (L.T("Haftalık özetin hazır"), msg);
    }
}
