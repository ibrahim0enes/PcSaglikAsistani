namespace PcSaglik.Core.Ergonomics;

public enum ReminderKind
{
    Eye,
    Posture,
    Break,
    Water,
    /// <summary>Kademeli uzun kullanım uyarısı (2/4/6 saat...).</summary>
    LongUse,
    /// <summary>Gece geç saat kullanım uyarısı.</summary>
    Night,
}

/// <summary>Bir hatırlatmanın sonucu. Raporlara yansır.</summary>
public enum ReminderOutcome
{
    Shown,
    Done,
    Snoozed,
    Skipped,
    /// <summary>Tam ekran/toplantı nedeniyle sonraya bırakıldı.</summary>
    Deferred,
    /// <summary>Kullanıcı yanıt vermeden kapandı.</summary>
    Ignored,
}

/// <param name="Tier">Yalnızca LongUse için: kaçıncı kademe (saat cinsinden eşik).</param>
public sealed record ReminderRequest(ReminderKind Kind, DateTime CreatedAt, TimeSpan ContinuousUse, double Tier = 0);

/// <summary>Mola nedeni.</summary>
public enum BreakSource { Idle, Manual, Sleep }
