using System.Text.Json;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Settings;

/// <summary>Okunan yedek. Başarısızsa <see cref="Settings"/> null'dır ve <see cref="Error"/> nedeni söyler.</summary>
/// <param name="ShutdownSetToTest">Yedekte gerçek modda olan otomatik kapatma, güvenlik için test moduna alındı.</param>
public sealed record BackupResult(AppSettings? Settings, string? Error, DateTime? CreatedAt = null, bool ShutdownSetToTest = false);

/// <summary>
/// Ayar yedeği: yalnızca ayarları içeren okunabilir bir JSON dosyası (geçmiş kayıtları içermez). Geri yüklerken bu bilgisayara
/// özgü durumlar korunur ve başka bir bilgisayardan gelen dosya, otomatik kapatmayı onaysız gerçek moda geçiremez.
/// </summary>
public static class SettingsBackup
{
    public const string AppId = "PcSaglikAsistani";
    public const int FormatVersion = 1;
    /// <summary>Gerçek yedekler birkaç KB'tır; yanlış seçilen dev bir dosya belleğe okunmasın.</summary>
    public const long MaxFileBytes = 2 * 1024 * 1024;

    private sealed record Envelope(string? App, int Format, string? AppVersion, DateTime CreatedAt, AppSettings? Settings);

    public static string Create(AppSettings settings, string appVersion, DateTime now)
    {
        var s = settings.Clone();
        s.AutoShutdown.PausedUntil = null;
        s.Ergonomics.MutedUntil = null;
        return JsonSerializer.Serialize(new Envelope(AppId, FormatVersion, appVersion, now, s), AppSettings.JsonOptions);
    }

    public static BackupResult Read(string json, AppSettings current)
    {
        Envelope? e;
        try { e = JsonSerializer.Deserialize<Envelope>(json, AppSettings.JsonOptions); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or FormatException)
        {
            return new(null, L.T("Dosya okunamadı: geçerli bir ayar yedeği değil veya bozulmuş."));
        }
        if (e?.App != AppId || e.Settings is null) return new(null, L.T("Bu dosya bir PC Sağlık Asistanı ayar yedeği değil."));
        if (e.Format > FormatVersion) return new(null, L.T("Bu yedek uygulamanın daha yeni bir sürümüyle alınmış. Önce uygulamayı güncelle."));

        var s = e.Settings.Normalize();
        // Zamanlanmış görev ve geçici durumlar bu bilgisayara aittir, dosyadan gelmez.
        s.General.AdvancedSensors = current.General.AdvancedSensors;
        s.AutoShutdown.PausedUntil = current.AutoShutdown.PausedUntil;
        s.Ergonomics.MutedUntil = current.Ergonomics.MutedUntil;

        // Gerçek mod her zaman bu bilgisayarda onaylanır: yalnızca aynı işlem burada zaten gerçek moddaysa korunur.
        var cur = current.AutoShutdown;
        var alreadyLive = cur.Enabled && !cur.TestMode && cur.Action == s.AutoShutdown.Action;
        var toTest = s.AutoShutdown is { Enabled: true, TestMode: false } && !alreadyLive;
        if (toTest) s.AutoShutdown.TestMode = true;
        return new(s, null, e.CreatedAt, toTest);
    }
}
