using PcSaglik.Core.Settings;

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
    public static readonly AutoShutdownStatus Initial = new(AutoShutdownState.Disabled, "Kapalı", TimeSpan.Zero, TimeSpan.Zero, []);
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
        PowerAction.Sleep => "Uyku",
        PowerAction.Hibernate => "Hazırda Beklet",
        PowerAction.Shutdown => "Kapat",
        _ => a.ToString(),
    };

    /// <summary>"Bilgisayar uyku moduna geçecek" gibi başlık.</summary>
    public static string WillHappen(PowerAction a) => a switch
    {
        PowerAction.Sleep => "Bilgisayar uyku moduna geçecek",
        PowerAction.Hibernate => "Bilgisayar hazırda bekletilecek",
        PowerAction.Shutdown => "Bilgisayar kapatılacak",
        _ => a.ToString(),
    };

    public static string EventName(PowerEventKind k) => k switch
    {
        PowerEventKind.CountdownStarted => "Geri sayım başladı",
        PowerEventKind.Cancelled => "İptal edildi",
        PowerEventKind.Snoozed => "Ertelendi",
        PowerEventKind.Executed => "Uygulandı",
        PowerEventKind.Simulated => "Simüle edildi (test)",
        PowerEventKind.Failed => "Başarısız",
        PowerEventKind.Blocked => "Engellendi",
        PowerEventKind.Paused => "Geçici durduruldu",
        PowerEventKind.Resumed => "Sürdürüldü",
        _ => k.ToString(),
    };
}
