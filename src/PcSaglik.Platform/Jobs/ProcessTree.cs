using System.Runtime.InteropServices;
using System.Text;

namespace PcSaglik.Platform.Jobs;

/// <summary>Bir işlemin anlık bilgisi (exe adı uzantısız).</summary>
public readonly record struct ProcessEntry(int Pid, int ParentPid, string Name);

/// <summary>Bir işlemin birikimli sayaçları: işlemci süresi (100 ns) ve toplam G/Ç baytı (dosya + ağ + cihaz).</summary>
public readonly record struct ProcessCounters(long CreationTime, long CpuTime100ns, ulong IoBytes);

/// <summary>
/// İşlem listesi ve işlem başına sayaçlar. Yalnızca "sınırlı sorgu" izni kullanılır: yönetici izni gerekmez, başka
/// kullanıcıların/korumalı işlemlerin sayaçları okunamazsa o işlem atlanır. Pencere başlığı veya komut satırı okunmaz.
/// </summary>
public static class ProcessTree
{
    public static List<ProcessEntry> Snapshot()
    {
        var list = new List<ProcessEntry>(400);
        var snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return list;
        try
        {
            var e = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (!Process32FirstW(snap, ref e)) return list;
            do
            {
                var name = e.szExeFile ?? "";
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                list.Add(new ProcessEntry((int)e.th32ProcessID, (int)e.th32ParentProcessID, name));
            } while (Process32NextW(snap, ref e));
        }
        finally
        {
            CloseHandle(snap);
        }
        return list;
    }

    /// <summary>İşlemin sayaçları; erişilemiyorsa veya kapanmışsa null.</summary>
    public static ProcessCounters? ReadCounters(int pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            if (!GetProcessTimes(h, out var creation, out var exit, out var kernel, out var user)) return null;
            if (exit != 0 && GetExitCodeProcess(h, out var code) && code != STILL_ACTIVE) return null;
            ulong io = 0;
            if (GetProcessIoCounters(h, out var c)) io = c.ReadTransferCount + c.WriteTransferCount + c.OtherTransferCount;
            return new ProcessCounters(creation, kernel + user, io);
        }
        finally
        {
            CloseHandle(h);
        }
    }

    /// <summary>İşlemin tam yolu (dosya açıklamasını okumak için); erişilemiyorsa null.</summary>
    public static string? ImagePath(int pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private const uint TH32CS_SNAPPROCESS = 0x2;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint STILL_ACTIVE = 259;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IO_COUNTERS counters);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
