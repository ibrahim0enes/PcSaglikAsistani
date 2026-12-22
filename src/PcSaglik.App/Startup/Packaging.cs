using System.Runtime.InteropServices;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Startup;

/// <summary>
/// Microsoft Store (MSIX paketi) sürümüne özgü davranışlar. Aynı ikili dosya hem kurulum/taşınabilir sürümde hem de
/// paket içinde çalışır; farklar çalışma anında algılanır:
/// <list type="bullet">
/// <item>Windows ile başlama: HKCU Run kaydı yerine paketin <c>StartupTask</c>'ı (Görev Yöneticisi → Başlangıç'ta görünür).</item>
/// <item>Veri klasörü: paketin kendi LocalState klasörü; uygulama kaldırılınca Windows siler.</item>
/// <item>Gelişmiş sensörler (yönetici zamanlanmış görevi) kullanılamaz.</item>
/// </list>
/// </summary>
public static class Packaging
{
    /// <summary>AppxManifest.xml içindeki StartupTask kimliği.</summary>
    public const string StartupTaskId = "PcSaglikStartup";

    public static readonly bool IsPackaged = DetectPackaged();

    private const int AppModelErrorNoPackage = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);

    private static bool DetectPackaged()
    {
        try
        {
            var length = 0;
            return GetCurrentPackageFullName(ref length, null) != AppModelErrorNoPackage;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Paketin özel veri klasörü (…\Packages\&lt;paket&gt;\LocalState).</summary>
    public static string PackageDataDir => Windows.Storage.ApplicationData.Current.LocalFolder.Path;

    /// <summary>Uygulama Windows oturum açılışında StartupTask tarafından mı başlatıldı?</summary>
    public static bool WasStartedByStartupTask()
    {
        if (!IsPackaged) return false;
        try { return AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask; }
        catch { return false; }
    }

    /// <summary>
    /// StartupTask'ı istenen duruma getirir. Kullanıcı Windows'ta (Görev Yöneticisi / Ayarlar) kapattıysa uygulama
    /// yeniden açamaz; bu durumda kullanıcıya gösterilecek bir not döner, aksi halde null.
    /// </summary>
    public static async Task<string?> SetStartupTaskAsync(bool enabled)
    {
        var task = await StartupTask.GetAsync(StartupTaskId);
        if (enabled)
        {
            var state = task.State;
            if (state == StartupTaskState.Disabled) state = await task.RequestEnableAsync();
            return StartupNote(state);
        }
        if (task.State == StartupTaskState.Enabled) task.Disable();
        return null;
    }

    /// <summary>Ayarlar ekranı için: Windows ile başlama kullanıcı/ilke tarafından engelleniyorsa açıklama.</summary>
    public static async Task<string?> GetStartupNoteAsync()
    {
        if (!IsPackaged) return null;
        try { return StartupNote((await StartupTask.GetAsync(StartupTaskId)).State); }
        catch { return null; }
    }

    private static string? StartupNote(StartupTaskState state) => state switch
    {
        StartupTaskState.DisabledByUser =>
            L.T("Windows'ta kapatılmış. Açmak için: Görev Yöneticisi → Başlangıç uygulamaları → PC Sağlık Asistanı → Etkinleştir."),
        StartupTaskState.DisabledByPolicy => L.T("Kuruluşunuzun ilkesi bu uygulamanın Windows ile başlamasına izin vermiyor."),
        _ => null,
    };
}
