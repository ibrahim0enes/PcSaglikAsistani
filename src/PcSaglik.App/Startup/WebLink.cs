using System.Diagnostics;
using PcSaglik.Platform.SystemIntegration;

namespace PcSaglik.App.Startup;

/// <summary>
/// Web sayfalarını kullanıcının tarayıcısında açar. Uygulama internete kendisi bağlanmaz; yalnızca kullanıcı düğmeye basınca
/// adresi tarayıcıya verir.
/// </summary>
public static class WebLink
{
    public const string Releases = "https://github.com/ibrahim0enes/PcSaglikAsistani/releases/latest";
    public const string PawnIo = "https://pawnio.eu/";

    public static bool Open(string url)
    {
        try
        {
            // Yönetici modunda adres Gezgin'e verilir: tarayıcı yönetici izniyle değil, kullanıcının normal izniyle açılsın.
            using var p = Process.Start(Elevation.IsElevated
                ? new ProcessStartInfo("explorer.exe", $"\"{url}\"")
                : new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException) { return false; }
    }
}
