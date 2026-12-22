using System.Net.NetworkInformation;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Models;
using static PcSaglik.Platform.Native.NativeMethods;

namespace PcSaglik.Platform.Metrics;

/// <summary>
/// CPU, RAM, GPU yükü, disk etkinliği, ağ ve sürücü doluluğu. Yalnızca ucuz ve yönetici izni gerektirmeyen API'ler kullanılır.
/// Her değer ayrı try/catch içinde okunur: biri başarısız olursa diğerleri etkilenmez, değer null ("veri yok") olur.
/// </summary>
public sealed class SystemMetricsProvider : ISystemMetricsProvider
{
    private static readonly TimeSpan DriveRefreshInterval = TimeSpan.FromSeconds(60);

    private readonly ILogger _log;
    private readonly PdhQuery _pdh = new();
    private readonly HashSet<string> _reportedErrors = [];

    private ulong _prevIdle, _prevKernel, _prevUser;
    private long _prevNetRx, _prevNetTx;
    private DateTime _prevNetTime;
    private IReadOnlyList<DriveUsage> _drives = [];
    private DateTime _drivesRefreshed = DateTime.MinValue;
    private volatile IReadOnlyDictionary<int, double> _gpuByPid = new Dictionary<int, double>();

    /// <summary>Son örnekte işlem başına GPU 3D kullanımı (%). "Neden?" açıklamaları için; ek maliyeti yoktur.</summary>
    public IReadOnlyDictionary<int, double> GpuByPid => _gpuByPid;

    private readonly object _detailGate = new();
    private PdhQuery? _gpuDetail;
    private volatile IReadOnlyDictionary<int, double> _gpuAllByPid = new Dictionary<int, double>();

    /// <summary>
    /// İşlem başına tüm GPU motorlarının (3D, hesaplama/CUDA, video…) en yüksek kullanımı (%). Yapay zeka ve render işleri
    /// çoğunlukla 3D değil hesaplama motorunu kullanır. Yalnızca <see cref="DetailedGpu"/> açıkken (bir iş izlenirken) ölçülür.
    /// </summary>
    public IReadOnlyDictionary<int, double> GpuAllEnginesByPid => _gpuAllByPid;

    /// <summary>Ayrıntılı GPU ölçümü (tüm motor örnekleri; görece pahalı olduğu için yalnızca gerektiğinde).</summary>
    public bool DetailedGpu
    {
        get { lock (_detailGate) return _gpuDetail is not null; }
        set
        {
            lock (_detailGate)
            {
                if (value && _gpuDetail is null)
                {
                    var q = new PdhQuery();
                    if (q.TryAdd("all", @"\GPU Engine(*)\Utilization Percentage")) { q.Collect(); _gpuDetail = q; }
                    else q.Dispose();
                }
                else if (!value && _gpuDetail is not null)
                {
                    _gpuDetail.Dispose();
                    _gpuDetail = null;
                    _gpuAllByPid = new Dictionary<int, double>();
                }
            }
        }
    }

    private void SampleDetailedGpu()
    {
        lock (_detailGate)
        {
            if (_gpuDetail is null) return;
            _gpuDetail.Collect();
            var items = _gpuDetail.GetArray("all");
            if (items is null) return;
            var byPid = new Dictionary<int, double>();
            foreach (var (name, value) in items)
            {
                if (value <= 0 || PidOf(name) is not { } pid) continue;
                byPid[pid] = Math.Max(byPid.GetValueOrDefault(pid), Math.Min(100, value));
            }
            _gpuAllByPid = byPid;
        }
    }

    public SystemMetricsProvider(ILogger<SystemMetricsProvider> log)
    {
        _log = log;
        if (!_pdh.TryAdd("diskBytes", @"\PhysicalDisk(_Total)\Disk Bytes/sec")) _log.LogWarning("PDH: disk bayt sayacı eklenemedi");
        if (!_pdh.TryAdd("diskIdle", @"\PhysicalDisk(_Total)\% Idle Time")) _log.LogWarning("PDH: disk boşta sayacı eklenemedi");
        // Tüm GPU'ların 3D motor kullanımı (Görev Yöneticisi'ndeki "3D" grafiği ile aynı kaynak). Tüm üreticilerde çalışır.
        if (!_pdh.TryAdd("gpu3d", @"\GPU Engine(*engtype_3D)\Utilization Percentage")) _log.LogInformation("PDH: GPU motor sayacı yok (eski sürücü olabilir)");
        _pdh.Collect(); // oran sayaçları için ilk örnek
        ReadCpu();
        ReadNetwork();
    }

    public SystemMetrics Sample()
    {
        Try("pdh", _pdh.Collect);

        double? diskBytes = null, diskActive = null, gpu = null;
        Try("disk", () =>
        {
            diskBytes = _pdh.Get("diskBytes");
            if (_pdh.Get("diskIdle") is { } idle) diskActive = Math.Clamp(100 - idle, 0, 100);
        });
        Try("gpu", () =>
        {
            var items = _pdh.GetArray("gpu3d");
            if (items is { Count: > 0 })
            {
                // Örnek adı "pid_1234_luid_0x..._phys_0_eng_0_engtype_3D". Aynı fiziksel GPU'nun motorlarını topla, en yükseği al.
                gpu = items
                    .GroupBy(i => LuidOf(i.Name))
                    .Select(g => g.Sum(x => x.Value))
                    .DefaultIfEmpty(0).Max();
                gpu = Math.Clamp(gpu.Value, 0, 100);
                var byPid = new Dictionary<int, double>();
                foreach (var (name, value) in items)
                {
                    if (value <= 0 || PidOf(name) is not { } pid) continue;
                    byPid[pid] = byPid.GetValueOrDefault(pid) + value;
                }
                _gpuByPid = byPid;
            }
        });

        Try("gpuDetail", SampleDetailedGpu);

        double? cpu = null;
        Try("cpu", () => cpu = ReadCpu());

        double? ramPct = null; long ramUsed = 0, ramTotal = 0;
        Try("ram", () =>
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref m))
            {
                ramTotal = (long)m.ullTotalPhys;
                ramUsed = (long)(m.ullTotalPhys - m.ullAvailPhys);
                ramPct = ramTotal > 0 ? 100.0 * ramUsed / ramTotal : null;
            }
        });

        (double? rx, double? tx) net = (null, null);
        Try("net", () => net = ReadNetwork());

        Try("drives", RefreshDrivesIfDue);

        return new SystemMetrics
        {
            CpuPercent = cpu,
            RamPercent = ramPct,
            RamUsedBytes = ramUsed,
            RamTotalBytes = ramTotal,
            GpuPercent = gpu,
            DiskBytesPerSec = diskBytes,
            DiskActivePercent = diskActive,
            NetReceiveBytesPerSec = net.rx,
            NetSendBytesPerSec = net.tx,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
            Drives = _drives,
        };
    }

    private static int? PidOf(string instance)
    {
        if (!instance.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) return null;
        var end = instance.IndexOf('_', 4);
        return end > 4 && int.TryParse(instance.AsSpan(4, end - 4), out var pid) ? pid : null;
    }

    private static string LuidOf(string instance)
    {
        var i = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return "";
        var end = instance.IndexOf("_phys", i, StringComparison.OrdinalIgnoreCase);
        return end < 0 ? instance[i..] : instance[i..end];
    }

    /// <summary>GetSystemTimes farkından CPU kullanımı. Çekirdek süresi boşta süreyi de içerir.</summary>
    private double? ReadCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        var dIdle = idle.Value - _prevIdle;
        var dTotal = kernel.Value - _prevKernel + (user.Value - _prevUser);
        var first = _prevKernel == 0;
        (_prevIdle, _prevKernel, _prevUser) = (idle.Value, kernel.Value, user.Value);
        if (first || dTotal == 0) return null;
        return Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
    }

    private (double? rx, double? tx) ReadNetwork()
    {
        long rx = 0, tx = 0;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up ||
                ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var st = ni.GetIPStatistics();
            rx += st.BytesReceived;
            tx += st.BytesSent;
        }
        var now = DateTime.UtcNow;
        var secs = (now - _prevNetTime).TotalSeconds;
        var first = _prevNetTime == default;
        var result = first || secs <= 0 ? ((double?)null, (double?)null)
            : (Math.Max(0, (rx - _prevNetRx) / secs), Math.Max(0, (tx - _prevNetTx) / secs));
        (_prevNetRx, _prevNetTx, _prevNetTime) = (rx, tx, now);
        return result;
    }

    private void RefreshDrivesIfDue()
    {
        if (DateTime.UtcNow - _drivesRefreshed < DriveRefreshInterval) return;
        _drivesRefreshed = DateTime.UtcNow;
        var list = new List<DriveUsage>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                list.Add(new DriveUsage(d.Name.TrimEnd('\\'), d.VolumeLabel, d.TotalSize, d.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Hazır olmayan/erişilemeyen sürücüyü atla.
            }
        }
        _drives = list;
    }

    private void Try(string what, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            if (_reportedErrors.Add(what)) _log.LogWarning(ex, "Ölçüm okunamadı: {What}", what);
        }
    }

    public void Dispose()
    {
        DetailedGpu = false;
        _pdh.Dispose();
    }
}
