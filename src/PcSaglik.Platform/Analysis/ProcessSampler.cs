using System.Runtime.InteropServices;
using PcSaglik.Core.Analysis;

namespace PcSaglik.Platform.Analysis;

/// <summary>
/// Tüm işlemlerin CPU, bellek ve G/Ç kullanımını tek bir sistem çağrısıyla (NtQuerySystemInformation) okur.
/// Yönetici izni gerekmez; korumalı işlemler (Defender vb.) de görünür. Yalnızca Sistem Sağlığı ekranı açıkken çağrılır.
/// İki örnek arasındaki farktan oran hesaplar; ilk çağrı yalnızca CPU/G/Ç için 0 döndürür.
/// </summary>
public sealed class ProcessSampler : IDisposable
{
    private const int SystemProcessInformation = 5;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    // SYSTEM_PROCESS_INFORMATION (x64) alan konumları.
    private const int OffNext = 0, OffWsPrivate = 8, OffUserTime = 40, OffKernelTime = 48, OffNameLength = 56, OffNameBuffer = 64,
        OffPid = 80, OffReadBytes = 232, OffWriteBytes = 240;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);

    private readonly record struct Raw(long Pid, long CreateKey, string Name, long WsPrivate, long CpuTime, long Io);

    private readonly Func<IReadOnlyDictionary<int, double>>? _gpuByPid;
    private Dictionary<long, Raw> _previous = [];
    private DateTime _previousAt;
    private IntPtr _buffer;
    private int _size = 1 << 20;
    private readonly Lock _gate = new(); // ölçüm arka planda çalışırken Dispose tamponu serbest bırakmasın

    /// <param name="gpuByPid">İşlem başına GPU 3D kullanımı (PDH'den), yoksa null.</param>
    public ProcessSampler(Func<IReadOnlyDictionary<int, double>>? gpuByPid = null)
    {
        _gpuByPid = gpuByPid;
        _buffer = Marshal.AllocHGlobal(_size);
    }

    /// <summary>İşlemleri ada göre gruplanmış hâlde döndürür. Hata olursa null (ekran "veri yok" gösterir).</summary>
    public IReadOnlyList<ProcessUsage>? Sample()
    {
        lock (_gate) return SampleCore();
    }

    private IReadOnlyList<ProcessUsage>? SampleCore()
    {
        if (_buffer == IntPtr.Zero) return null;
        var now = DateTime.UtcNow;
        var current = ReadAll();
        if (current is null) return null;

        var elapsed = (now - _previousAt).TotalSeconds;
        var cpuScale = _previous.Count > 0 && elapsed > 0.2 ? 100.0 / (elapsed * 1e7 * Environment.ProcessorCount) : 0;
        var gpu = SafeGpu();

        var groups = new Dictionary<string, (int Count, double Cpu, long Mem, double Io, double Gpu)>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in current.Values)
        {
            double cpu = 0, io = 0;
            if (cpuScale > 0 && _previous.TryGetValue(r.Pid, out var p) && p.CreateKey == r.CreateKey)
            {
                cpu = Math.Max(0, r.CpuTime - p.CpuTime) * cpuScale;
                io = Math.Max(0, r.Io - p.Io) / elapsed;
            }
            var g = gpu is not null && gpu.TryGetValue((int)r.Pid, out var gv) ? gv : 0;
            groups.TryGetValue(r.Name, out var acc);
            groups[r.Name] = (acc.Count + 1, acc.Cpu + cpu, acc.Mem + r.WsPrivate, acc.Io + io, acc.Gpu + g);
        }

        _previous = current;
        _previousAt = now;
        return groups
            .Select(kv => new ProcessUsage(kv.Key, kv.Value.Count, Math.Min(100, kv.Value.Cpu), kv.Value.Mem, kv.Value.Io, Math.Min(100, kv.Value.Gpu)))
            .ToList();
    }

    private IReadOnlyDictionary<int, double>? SafeGpu()
    {
        try { return _gpuByPid?.Invoke(); }
        catch { return null; }
    }

    private Dictionary<long, Raw>? ReadAll()
    {
        int status;
        int needed;
        while ((status = NtQuerySystemInformation(SystemProcessInformation, _buffer, _size, out needed)) == StatusInfoLengthMismatch)
        {
            Marshal.FreeHGlobal(_buffer);
            _size = Math.Max(needed, _size) + 64 * 1024;
            _buffer = Marshal.AllocHGlobal(_size);
        }
        if (status != 0) return null;

        var result = new Dictionary<long, Raw>(512);
        var offset = 0;
        while (true)
        {
            var p = _buffer + offset;
            var next = Marshal.ReadInt32(p, OffNext);
            var pid = Marshal.ReadInt64(p, OffPid);
            if (pid != 0) // 0 = Sistem boşta işlemi
            {
                var len = (ushort)Marshal.ReadInt16(p, OffNameLength);
                var namePtr = Marshal.ReadIntPtr(p, OffNameBuffer);
                var name = namePtr == IntPtr.Zero || len == 0 ? "System" : Marshal.PtrToStringUni(namePtr, len / 2);
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                var cpu = Marshal.ReadInt64(p, OffUserTime) + Marshal.ReadInt64(p, OffKernelTime);
                var io = Marshal.ReadInt64(p, OffReadBytes) + Marshal.ReadInt64(p, OffWriteBytes);
                // PID'ler yeniden kullanılabilir: oluşturma zamanı (32) ile aynı işlem olduğunu doğrula.
                result[pid] = new Raw(pid, Marshal.ReadInt64(p, 32), name, Marshal.ReadInt64(p, OffWsPrivate), cpu, io);
            }
            if (next == 0 || offset + next >= _size) break;
            offset += next;
        }
        return result;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }
}
