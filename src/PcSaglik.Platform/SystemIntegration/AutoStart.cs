using Microsoft.Win32;

namespace PcSaglik.Platform.SystemIntegration;

/// <summary>Normal (yönetici olmayan) modda Windows ile başlama: HKCU\...\Run kaydı. Yönetici izni gerekmez.</summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "PcSaglikAsistani";
    public const string Argument = "--autostart";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(ValueName) is string;
    }

    public static void Set(bool enabled, string exePath)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled) k.SetValue(ValueName, $"\"{exePath}\" {Argument}");
        else if (k.GetValue(ValueName) is not null) k.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
