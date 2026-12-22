using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Jobs;

/// <summary>İş bittiğinde ne yapılacağı.</summary>
public enum JobFinishStep
{
    /// <summary>Uzun süredir girdi yok: normal geri sayımlı uyarı.</summary>
    Countdown,
    /// <summary>Yakın zamanda girdi var: uzun geri sayımlı, odağı çalmayan uyarı.</summary>
    LongCountdown,
    /// <summary>Girdi var ve tam ekran/sunum/toplantı sürüyor: uyarı görülmeyebilir, sonra yeniden bakılır.</summary>
    Defer,
}

/// <summary>
/// "Yakın zamanda girdi" kullanıcının başında olduğunu KANITLAMAZ: bazı programlar yazılımla fare olayı üretir ve Windows'un
/// son girdi zamanını tazeler. Bu yüzden girdi görülünce işlemden vazgeçilmez; iptal için daha uzun süre tanınır.
/// </summary>
public static class JobFinishPolicy
{
    public static readonly TimeSpan RecentInput = TimeSpan.FromMinutes(3);

    /// <param name="inputIdle">Son girdiden beri geçen süre; bilinmiyorsa null (temkinli davranılır).</param>
    public static JobFinishStep Decide(TimeSpan? inputIdle, bool doNotDisturb)
    {
        if (inputIdle is { } idle && idle >= RecentInput) return JobFinishStep.Countdown;
        return doNotDisturb ? JobFinishStep.Defer : JobFinishStep.LongCountdown;
    }

    /// <summary>Uzun geri sayım hiçbir zaman normalinden kısa olmaz.</summary>
    public static int CountdownSeconds(bool recentInput, JobWatchSettings s) =>
        recentInput ? Math.Max(s.PresentCountdownMinutes * 60, s.CountdownSeconds) : s.CountdownSeconds;
}
