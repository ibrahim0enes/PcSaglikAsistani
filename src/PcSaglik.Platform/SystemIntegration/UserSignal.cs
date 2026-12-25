using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace PcSaglik.Platform.SystemIntegration;

/// <summary>
/// Yönetici olarak çalışan örneğin, aynı kullanıcının normal izinli işlemlerinden gelen "pencereni göster" isteğini
/// duyabilmesi için olay nesnesi. Windows varsayılan olarak yönetici işleminin nesnelerine normal izinli işlemlerin
/// dokunmasına izin vermez; burada yalnızca bu kullanıcıya ve yalnızca "sinyal ver / bekle" hakkı tanınır.
/// Kapatma gibi başka istekler için KULLANILMAZ.
/// </summary>
public static class UserSignal
{
    /// <param name="integrity">Sinyal verebilecek en düşük bütünlük düzeyi (SDDL): ME = normal izinli işlem.</param>
    public static EventWaitHandle Create(string name, string integrity = "ME")
    {
        using var me = WindowsIdentity.GetCurrent();
        // 0x100002 = SYNCHRONIZE | EVENT_MODIFY_STATE; 0x1F0003 = tam erişim (yalnızca SYSTEM ve yöneticiler).
        var sddl = $"D:(A;;0x1F0003;;;SY)(A;;0x1F0003;;;BA)(A;;0x100002;;;{me.User!.Value})S:(ML;;NW;;;{integrity})";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, 1, out var sd, IntPtr.Zero)) throw new Win32Exception();
        try
        {
            var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), lpSecurityDescriptor = sd };
            var handle = CreateEventEx(ref sa, name, 0, SignalAndWait);
            if (handle.IsInvalid) { var error = Marshal.GetLastWin32Error(); handle.Dispose(); throw new Win32Exception(error); }
            var ev = new EventWaitHandle(false, EventResetMode.AutoReset);
            ev.SafeWaitHandle.Dispose();
            ev.SafeWaitHandle = handle;
            return ev;
        }
        finally { LocalFree(sd); }
    }

    /// <summary>Kullanıcının az önce tıkladığı işlem, öne gelme hakkını çalışan örneğe devreder; aksi halde pencere arkada açılabilir.</summary>
    public static void AllowForeground() => AllowSetForegroundWindow(-1);

    private const uint SignalAndWait = 0x100002;

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out IntPtr descriptor, IntPtr size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateEventExW")]
    private static extern SafeWaitHandle CreateEventEx(ref SECURITY_ATTRIBUTES attributes, string name, uint flags, uint access);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
