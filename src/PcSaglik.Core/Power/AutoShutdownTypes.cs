using PcSaglik.Core.Settings;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Power;

/// <summary>Bir izleme turunda otomatik kapatma motoruna verilen girdiler.</summary>
/// <param name="InputIdle">Son fare/klavye girdisinden bu yana geçen süre.</param>
/// <param name="Blockers">Platformun tespit ettiği engeller (ses çalıyor, tam ekran, uyku engelleme isteği, Windows Update, istisna uygulama).</param>
public sealed record IdleInputs(
    TimeSpan InputIdle,
    double? CpuPercent,
    double? DiskBytesPerSec,
    double? NetBytesPerSec,
    double? GpuPercent,
    IReadOnlyList<string> Blockers);

public enum AutoShutdownState { Disabled, Paused, Snoozed, OutsideHours, Active, Waiting, Blocked, Countdown }

/// <summary>Arayüzde gösterilecek anlık durum.</summary>
public sealed record AutoShutdownStatus(
    AutoShutdownState State,
    string Text,
    TimeSpan IdleFor,
    TimeSpan Required,
    IReadOnlyList<string> Blockers,
    DateTime? Until = null)
{
    public static AutoShutdownStatus Initial => new(AutoShutdownState.Disabled, L.T("Kapalı"), TimeSpan.Zero, TimeSpan.Zero, []);
}

/// <summary>Başlamış bir geri sayım.</summary>
/// <param name="Simulated">Test modu veya elle başlatılan deneme: süre dolunca hiçbir şey kapatılmaz.</param>
/// <param name="Reason">"Neden?" açıklaması (günlüğe yazılır, pencerede gösterilir).</param>
public sealed record CountdownInfo(PowerAction Action, DateTime StartedAt, DateTime Deadline, bool Simulated, string Reason);

/// <summary>Motorun bir turda verdiği karar.</summary>
public abstract record AutoShutdownDecision;
/// <summary>Koşullar sağlandı: uyarı penceresini göster.</summary>
public sealed record CountdownStarted(CountdownInfo Countdown) : AutoShutdownDecision;
/// <summary>Geri sayım doldu ama pencere işlemi tetiklemedi (yedek yol): işlemi uygula.</summary>
public sealed record ExecuteDue(CountdownInfo Countdown) : AutoShutdownDecision;
/// <summary>Kullanıcı yeterince uzun süredir boşta ama bir engel var (her boşta kalma döneminde bir kez, günlük için).</summary>
public sealed record BlockedWhileIdle(IReadOnlyList<string> Reasons, TimeSpan InputIdle) : AutoShutdownDecision;

/// <summary>Güç olayı türleri (günlük/veritabanı).</summary>
public enum PowerEventKind { CountdownStarted, Cancelled, Snoozed, Executed, Simulated, Failed, Blocked, Paused, Resumed }

public static class PowerText
{
    public static string ActionName(PowerAction a) => a switch
    {
        PowerAction.Sleep => L.T("Uyku"),
        PowerAction.Hibernate => L.T("Hazırda Beklet"),
        PowerAction.Shutdown => L.T("Kapat##bilgisayar"),
        _ => a.ToString(),
    };

    /// <summary>"Bilgisayar uyku moduna geçecek" gibi başlık.</summary>
    public static string WillHappen(PowerAction a) => a switch
    {
        PowerAction.Sleep => L.T("Bilgisayar uyku moduna geçecek"),
        PowerAction.Hibernate => L.T("Bilgisayar hazırda bekletilecek"),
        PowerAction.Shutdown => L.T("Bilgisayar kapatılacak"),
        _ => a.ToString(),
    };

    public static string EventName(PowerEventKind k) => k switch
    {
        PowerEventKind.CountdownStarted => L.T("Geri sayım başladı"),
        PowerEventKind.Cancelled => L.T("İptal edildi"),
        PowerEventKind.Snoozed => L.T("Ertelendi"),
        PowerEventKind.Executed => L.T("Uygulandı"),
        PowerEventKind.Simulated => L.T("Simüle edildi (test)"),
        PowerEventKind.Failed => L.T("Başarısız"),
        PowerEventKind.Blocked => L.T("Engellendi"),
        PowerEventKind.Paused => L.T("Geçici durduruldu"),
        PowerEventKind.Resumed => L.T("Sürdürüldü"),
        _ => k.ToString(),
    };
}
