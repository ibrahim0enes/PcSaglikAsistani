using System.Globalization;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Jobs;

/// <summary>
/// Tahmini enerji tasarrufu. Ölçüm değil tahmindir: boşta güç kullanıcı tarafından ayarlanabilir, varsayılanlar tipik
/// değerlerdir (ekranı kapalı, boşta bir masaüstü ~70 W, dizüstü ~15 W). Uyku ~2 W, hazırda bekletme/kapalı ~0,5 W.
/// </summary>
public static class JobEnergy
{
    public const double DesktopIdleWatts = 70;
    public const double LaptopIdleWatts = 15;

    public static double SleepingWatts(PowerAction a) => a == PowerAction.Sleep ? 2 : 0.5;

    public static double IdleWatts(JobWatchSettings s, bool isLaptop) =>
        s.IdleWatts > 0 ? s.IdleWatts : isLaptop ? LaptopIdleWatts : DesktopIdleWatts;

    /// <summary>Bilgisayar <paramref name="duration"/> boyunca boşta açık kalmak yerine uyuduysa kazanılan kWh.</summary>
    public static double SavedKWh(TimeSpan duration, double idleWatts, PowerAction action) =>
        duration <= TimeSpan.Zero ? 0 : Math.Max(0, idleWatts - SleepingWatts(action)) * duration.TotalHours / 1000;
}

/// <summary>
/// Bitmiş bir işin güç işleminden sonraki kaydı. Uyku/kapatma sırasında uygulama durabileceği için kalıcı saklanır
/// ve kullanıcı döndüğünde sabah özeti buradan üretilir.
/// </summary>
/// <param name="ActionAt">Güç işleminin uygulandığı (deneme modunda: uygulanacağı) an.</param>
/// <param name="Executed">Güç işlemi gerçekten uygulandı (deneme modunda false).</param>
/// <param name="SleptFrom">Bilgisayarın gerçekten uyuduğu an (izleme turlarındaki boşluktan); bilinmiyorsa null.</param>
public sealed record JobOutcome(
    string Name,
    DateTime StartedAt,
    DateTime FinishedAt,
    DateTime ActionAt,
    PowerAction Action,
    bool Simulated,
    bool Executed,
    double IdleWatts,
    double Price,
    DateTime? SleptFrom = null,
    DateTime? SleptUntil = null);

/// <summary>Sabah özeti metni ve tasarruf hesabı.</summary>
public sealed record JobSummary(string Title, string Message, TimeSpan OffDuration, double SavedKWh, double? SavedMoney)
{
    private static CultureInfo Tr => L.Culture;

    /// <summary>Kullanıcı bu süreden kısa sürede döndüyse özet gösterilmez (iş bittiğinde zaten başındaydı).</summary>
    public static readonly TimeSpan MinimumAway = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Kapalı/uyku süresi: gerçek uyku aralığı biliniyorsa o; değilse işlemden kullanıcının dönüşüne kadar geçen süre
    /// (kapatmada bilgisayarın yeniden açılışı, deneme modunda "uyusaydı" süresi).
    /// </summary>
    public static JobSummary? Build(JobOutcome o, DateTime returnedAt)
    {
        var off = o.SleptFrom is { } from && o.SleptUntil is { } until && until > from
            ? until - from
            : returnedAt - o.ActionAt;
        if (off < MinimumAway) return null;

        var kwh = JobEnergy.SavedKWh(off, o.IdleWatts, o.Action);
        double? money = o.Price > 0 ? kwh * o.Price : null;
        var saving = $"≈{kwh.ToString("0.00", Tr)} kWh" + (money is { } m ? $" (≈{m.ToString("0.00", Tr)} {L.Currency})" : "");
        var verb = (o.Action, o.Simulated) switch
        {
            (PowerAction.Sleep, false) => L.T("uyudu"),
            (PowerAction.Sleep, true) => L.T("uyurdu"),
            (PowerAction.Hibernate, false) => L.T("hazırda bekledi"),
            (PowerAction.Hibernate, true) => L.T("hazırda beklerdi"),
            (_, false) => L.T("kapalı kaldı"),
            (_, true) => L.T("kapalı kalırdı"),
        };

        if (o.Simulated)
        {
            return new JobSummary(
                L.T("Deneme: iş bitince uyutma"),
                L.F($"{o.Name} {o.FinishedAt:HH:mm}'de bitti. Gerçek modda bilgisayar {o.ActionAt:HH:mm}'den sen dönene kadar " +
                $"{Format.Duration(off)} {verb}; tasarruf {saving} olurdu."),
                off, kwh, money);
        }

        return new JobSummary(
            L.T("Gece işi bitti, bilgisayar dinlendi"),
            L.F($"{o.Name} {o.FinishedAt:HH:mm}'de bitti. Bilgisayar {Format.Duration(off)} {verb}: tahmini tasarruf {saving}.") +
            (o.Price > 0 ? "" : L.F($" {L.Currency} karşılığı için Ayarlar'a elektrik birim fiyatını girebilirsin.")),
            off, kwh, money);
    }
}
