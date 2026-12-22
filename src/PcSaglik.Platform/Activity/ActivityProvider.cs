using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Models;
using static PcSaglik.Platform.Native.NativeMethods;
using PcSaglik.Core.Localization;

namespace PcSaglik.Platform.Activity;

/// <summary>
/// Kullanıcı etkinliği. Gizlilik: klavye/fare kancası KURULMAZ; yalnızca son girdinin zamanı (GetLastInputInfo) okunur.
///
/// Rahatsız etmeme durumları:
/// - Tam ekran uygulama, Direct3D oyun, sunum modu (SHQueryUserNotificationState)
/// - Ön plandaki pencerenin tüm monitörü kaplaması (kenarlıksız tam ekran oyunlar/videolar)
/// - Mikrofonun bir uygulama tarafından kullanılması (toplantı/arama)
/// </summary>
public sealed class ActivityProvider(ILogger<ActivityProvider> log) : IActivityProvider
{
    private const string MicKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
    private bool _micErrorLogged;

    public ActivitySample Sample()
    {
        var idle = GetInputIdle();
        string? reason = null;
        var passive = false;

        try
        {
            if (SHQueryUserNotificationState(out var state) == 0)
            {
                reason = state switch
                {
                    QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN => L.N("Tam ekran oyun"),
                    QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE => L.N("Sunum modu"),
                    QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY => L.N("Tam ekran uygulama"),
                    _ => null,
                };
            }
            if (reason is null && IsForegroundFullscreen()) reason = L.N("Tam ekran uygulama");
            passive = reason is not null;
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Tam ekran durumu okunamadı");
        }

        if (reason is null && IsMicrophoneInUse()) reason = L.N("Toplantı / arama (mikrofon kullanımda)");

        return new ActivitySample(idle, reason is not null, reason, passive);
    }

    public static TimeSpan GetInputIdle()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        // Her ikisi de 32 bit tık sayacı; işaretsiz çıkarma ~49 günde bir taşmayı doğru işler.
        var ms = unchecked((uint)Environment.TickCount - info.dwTime);
        return TimeSpan.FromMilliseconds(ms);
    }

    private static bool IsForegroundFullscreen()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow() || hwnd == GetDesktopWindow()) return false;

        var cls = new char[64];
        var len = GetClassName(hwnd, cls, cls.Length);
        var name = new string(cls, 0, Math.Max(0, len));
        if (name is "Progman" or "WorkerW" or "Shell_TrayWnd") return false; // masaüstü / görev çubuğu

        if (!GetWindowRect(hwnd, out var r)) return false;
        var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref mi)) return false;
        var m = mi.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    /// <summary>
    /// Windows gizlilik kayıtlarından mikrofonun şu an kullanılıp kullanılmadığını okur (LastUsedTimeStop = 0 → kullanımda).
    /// Yalnızca "kullanımda mı" bilgisi okunur; ses kaydedilmez.
    /// </summary>
    private bool IsMicrophoneInUse()
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(MicKey);
            if (root is null) return false;
            foreach (var name in root.GetSubKeyNames())
            {
                using var sub = root.OpenSubKey(name);
                if (sub is null) continue;
                if (name == "NonPackaged")
                {
                    foreach (var app in sub.GetSubKeyNames())
                    {
                        using var a = sub.OpenSubKey(app);
                        if (InUse(a)) return true;
                    }
                }
                else if (InUse(sub)) return true;
            }
        }
        catch (Exception ex)
        {
            if (!_micErrorLogged) { _micErrorLogged = true; log.LogDebug(ex, "Mikrofon durumu okunamadı"); }
        }
        return false;

        static bool InUse(RegistryKey? k) =>
            k?.GetValue("LastUsedTimeStart") is long start && start > 0 &&
            k.GetValue("LastUsedTimeStop") is long stop && stop == 0;
    }
}
