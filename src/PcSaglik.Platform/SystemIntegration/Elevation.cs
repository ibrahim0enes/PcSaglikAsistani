using System.Security.Principal;

namespace PcSaglik.Platform.SystemIntegration;

public static class Elevation
{
    private static readonly Lazy<bool> _isElevated = new(() =>
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    });

    /// <summary>İşlem yönetici olarak (yükseltilmiş) mı çalışıyor?</summary>
    public static bool IsElevated => _isElevated.Value;

    /// <summary>Oturum açmış kullanıcının adı (DOMAIN\kullanıcı).</summary>
    public static string CurrentUserName
    {
        get { using var id = WindowsIdentity.GetCurrent(); return id.Name; }
    }
}
