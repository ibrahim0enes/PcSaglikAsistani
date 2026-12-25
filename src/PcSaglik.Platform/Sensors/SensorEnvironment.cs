using Microsoft.Win32;

namespace PcSaglik.Platform.Sensors;

public static class SensorEnvironment
{
    private const string PawnIoUninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";

    /// <summary>
    /// LibreHardwareMonitor'ın CPU sensörleri için kullandığı PawnIO sürücüsü kurulu mu? Kütüphane bu bilgiyi yalnızca ilk
    /// kullanımda okur; uygulama açıkken yapılan kurulum da görülsün diye aynı kayıt burada her seferinde (salt okunur) sorgulanır.
    /// </summary>
    public static bool IsPawnIoInstalled => HasKey(RegistryView.Registry64) || HasKey(RegistryView.Registry32);

    private static bool HasKey(RegistryView view)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = root.OpenSubKey(PawnIoUninstallKey);
            return Version.TryParse(key?.GetValue("DisplayVersion") as string, out _);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
}
