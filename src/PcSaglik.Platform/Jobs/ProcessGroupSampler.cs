namespace PcSaglik.Platform.Jobs;

/// <summary>Bir işlem ağacının tek ölçümü.</summary>
public readonly record struct GroupSample(bool Alive, int Count, double CpuCorePercent, double IoBytesPerSec, double GpuPercent);

/// <summary>
/// Kök işlemi ve onun başlattığı tüm alt işlemleri (ör. yapay zeka ajanının çalıştırdığı derleme, git, python) birlikte
/// izler. Yeni alt işlemler her ölçümde gruba eklenir; kapananlar çıkarılır. İşlem kimliği yeniden kullanımına karşı
/// her üyenin oluşturulma zamanı denetlenir. Sınıf iş parçacığı güvenli değildir (tek izleme döngüsünden çağrılır).
/// </summary>
public sealed class ProcessGroupSampler
{
    /// <summary>Üye işlem → oluşturulma zamanı.</summary>
    private readonly Dictionary<int, long> _members = new();
    private readonly Dictionary<int, (long Cpu, ulong Io)> _prev = new();
    private DateTime _prevAt;

    private ProcessGroupSampler(int rootPid, long creation)
    {
        RootPid = rootPid;
        _members[rootPid] = creation;
    }

    public int RootPid { get; }

    /// <summary>Kök işlem çalışmıyorsa veya erişilemiyorsa null.</summary>
    public static ProcessGroupSampler? TryCreate(int rootPid) =>
        ProcessTree.ReadCounters(rootPid) is { } c ? new ProcessGroupSampler(rootPid, c.CreationTime) : null;

    public GroupSample Sample(IReadOnlyDictionary<int, double>? gpuByPid)
    {
        var now = DateTime.UtcNow;
        var children = new Dictionary<int, List<int>>();
        foreach (var e in ProcessTree.Snapshot())
        {
            if (e.Pid == e.ParentPid) continue;
            if (!children.TryGetValue(e.ParentPid, out var list)) children[e.ParentPid] = list = [];
            list.Add(e.Pid);
        }

        var counters = new Dictionary<int, ProcessCounters>();
        // Mevcut üyeler: hâlâ aynı işlem mi?
        foreach (var (pid, creation) in _members.ToList())
        {
            if (ProcessTree.ReadCounters(pid) is { } c && c.CreationTime == creation) counters[pid] = c;
            else _members.Remove(pid);
        }

        // Yeni alt işlemler (çok seviyeli): ebeveyninden sonra oluşturulmuş olmalı (eski bir kimliğin yeniden kullanımı değil).
        var queue = new Queue<int>(_members.Keys);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            if (!children.TryGetValue(parent, out var kids)) continue;
            foreach (var kid in kids)
            {
                if (_members.ContainsKey(kid)) continue;
                if (ProcessTree.ReadCounters(kid) is not { } c || c.CreationTime < _members[parent]) continue;
                _members[kid] = c.CreationTime;
                counters[kid] = c;
                queue.Enqueue(kid);
            }
        }

        var seconds = _prevAt == default ? 0 : (now - _prevAt).TotalSeconds;
        double cpu = 0, io = 0, gpu = 0;
        foreach (var (pid, c) in counters)
        {
            if (seconds > 0 && _prev.TryGetValue(pid, out var p))
            {
                cpu += Math.Max(0, c.CpuTime100ns - p.Cpu) / (seconds * 10_000_000.0) * 100;
                io += c.IoBytes >= p.Io ? (c.IoBytes - p.Io) / seconds : 0;
            }
            if (gpuByPid is not null && gpuByPid.TryGetValue(pid, out var g)) gpu = Math.Max(gpu, g);
        }

        _prev.Clear();
        foreach (var (pid, c) in counters) _prev[pid] = (c.CpuTime100ns, c.IoBytes);
        _prevAt = now;
        return new GroupSample(_members.Count > 0, _members.Count, cpu, io, gpu);
    }
}
