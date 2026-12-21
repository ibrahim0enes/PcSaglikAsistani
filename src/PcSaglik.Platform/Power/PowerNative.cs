using System.Runtime.InteropServices;

namespace PcSaglik.Platform.Power;

/// <summary>Güç yönetimi Win32 bildirimleri. Hiçbiri zorla kapatma (EWX_FORCE) kullanmaz.</summary>
internal static class PowerNative
{
    // ---- powrprof ----
    internal const int SystemExecutionState = 16;

    [DllImport("powrprof.dll")]
    internal static extern uint CallNtPowerInformation(int level, IntPtr inBuf, uint inLen, out uint outBuf, uint outLen);

    [DllImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool GetPwrCapabilities(IntPtr capabilities);

    /// <summary>bForce parametresi Windows Vista'dan beri etkisizdir; uygulamalar uykuyu engelleyemez ama veri kaybolmaz.</summary>
    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool wakeupEventsDisabled);

    // Yürütme durumu bitleri (SetThreadExecutionState / PowerSetRequest ile istenen)
    internal const uint ES_SYSTEM_REQUIRED = 0x01;
    internal const uint ES_DISPLAY_REQUIRED = 0x02;
    internal const uint ES_AWAYMODE_REQUIRED = 0x40;

    // ---- user32 ----
    internal const uint EWX_SHUTDOWN = 0x01;
    internal const uint EWX_POWEROFF = 0x08;
    // EWX_FORCE (0x04) ve EWX_FORCEIFHUNG (0x10) BİLEREK kullanılmaz: kaydedilmemiş belgesi olan uygulamalar kapanmayı durdurabilir.
    internal const uint SHTDN_REASON_FLAG_PLANNED = 0x80000000;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ExitWindowsEx(uint flags, uint reason);

    internal static readonly IntPtr HWND_BROADCAST = new(0xFFFF);
    internal const uint WM_SYSCOMMAND = 0x0112;
    internal static readonly IntPtr SC_MONITORPOWER = new(0xF170);
    internal static readonly IntPtr MONITOR_OFF = new(2);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    internal const uint GW_OWNER = 4;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int GetWindowText(IntPtr hWnd, char[] text, int maxCount);

    [DllImport("user32.dll")]
    internal static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    // ---- advapi32: kapatma ayrıcalığı (standart kullanıcıda vardır ama kapalı gelir) ----
    internal const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
    internal const uint TOKEN_QUERY = 0x08;
    internal const uint SE_PRIVILEGE_ENABLED = 0x02;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct LUID { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct TOKEN_PRIVILEGES { public uint Count; public LUID Luid; public uint Attributes; }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool LookupPrivilegeValue(string? system, string name, out LUID luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AdjustTokenPrivileges(IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref TOKEN_PRIVILEGES state, uint len, IntPtr prev, IntPtr retLen);

    [DllImport("kernel32.dll")]
    internal static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(IntPtr h);
}
