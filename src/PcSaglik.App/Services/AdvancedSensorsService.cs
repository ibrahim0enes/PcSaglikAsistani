using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PcSaglik.App.Startup;
using PcSaglik.Platform.Sensors;
using PcSaglik.Platform.SystemIntegration;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Services;

/// <summary>
/// "Gelişmiş sensörler" (seçenek A): Uygulama normalde yönetici izni olmadan çalışır. Kullanıcı bu özelliği açarsa
/// tek seferlik UAC onayıyla bir zamanlanmış görev oluşturulur; görev uygulamayı oturum açılışında yönetici olarak başlatır.
/// </summary>
public sealed class AdvancedSensorsService(SettingsService settings, ILogger<AdvancedSensorsService> log)
{
    public static string Explanation =>
        L.T("CPU sıcaklığı, fan hızları ve disk sağlığı (SMART) gibi değerler donanıma doğrudan erişim gerektirdiği için " +
        "Windows bunları yalnızca yönetici izniyle okumaya izin verir.\n\n" +
        "Bu özelliği açtığınızda tek seferlik bir Windows onayı (UAC) istenir ve bir zamanlanmış görev oluşturulur. " +
        "Görev, uygulamayı oturum açtığınızda yönetici olarak başlatır; her açılışta yeniden onay istenmez.\n\n" +
        "Uygulama bu izni yalnızca sensörleri okumak için kullanır. Kayıt defterine veya sistem dosyalarına dokunmaz, " +
        "hiçbir veriyi internete göndermez. Özelliği istediğiniz zaman kapatabilirsiniz.");

    public bool IsElevated => Elevation.IsElevated;

    public bool IsPawnIoInstalled => SensorEnvironment.IsPawnIoInstalled;

    /// <summary>Görevi oluşturur (UAC ister). Başarılıysa ayarı açar.</summary>
    public async Task<(bool Ok, string Message)> EnableAsync()
    {
        var (ok, message) = await RunElevatedHelperAsync($"--setup-elevated \"{Elevation.CurrentUserName}\"");
        if (!ok) return (false, message);

        settings.Update(s => s.General.AdvancedSensors = true);
        TrySetAutoStart(false); // Açılışı artık zamanlanmış görev üstleniyor.
        log.LogInformation("Gelişmiş sensörler etkinleştirildi");
        return (true, L.T("Gelişmiş sensörler açıldı. Uygulama şimdi yönetici olarak yeniden başlatılacak."));
    }

    /// <summary>Görevi siler ve normal moda döner.</summary>
    public async Task<(bool Ok, string Message)> DisableAsync()
    {
        bool ok;
        string message;
        if (IsElevated)
        {
            ok = await Task.Run(() => ElevatedTask.Delete(out var output) || !ElevatedTask.Exists());
            message = ok ? "" : L.T("Zamanlanmış görev silinemedi.");
        }
        else
        {
            (ok, message) = await RunElevatedHelperAsync("--remove-elevated");
        }
        if (!ok) return (false, message);

        settings.Update(s => s.General.AdvancedSensors = false);
        TrySetAutoStart(settings.Current.General.StartWithWindows);
        log.LogInformation("Gelişmiş sensörler kapatıldı");
        return (true, IsElevated
            ? L.T("Gelişmiş sensörler kapatıldı. Uygulama bir sonraki açılışta normal izinle çalışacak.")
            : L.T("Gelişmiş sensörler kapatıldı."));
    }

    private async Task<(bool, string)> RunElevatedHelperAsync(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(AppPaths.ExePath, args) { UseShellExecute = true, Verb = "runas" });
            if (p is null) return (false, L.T("Yardımcı işlem başlatılamadı."));
            await p.WaitForExitAsync();
            return p.ExitCode == 0 ? (true, "") : (false, L.T("Zamanlanmış görev işlemi başarısız oldu. Ayrıntılar günlük dosyasında."));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED
        {
            return (false, L.T("Yönetici izni verilmedi; hiçbir şey değiştirilmedi."));
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Yükseltilmiş yardımcı çalıştırılamadı");
            return (false, L.T("İşlem başlatılamadı: ") + ex.Message);
        }
    }

    private void TrySetAutoStart(bool enabled)
    {
        try { AutoStart.Set(enabled, AppPaths.ExePath); }
        catch (Exception ex) { log.LogWarning(ex, "Otomatik başlatma kaydı güncellenemedi"); }
    }
}
