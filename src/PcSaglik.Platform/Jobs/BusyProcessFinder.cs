using System.Diagnostics;
using PcSaglik.Core.Jobs;

namespace PcSaglik.Platform.Jobs;

/// <summary>"İş bitince uyut" penceresindeki aday: bir iş kökü ve altındaki tüm işlemlerin toplam etkinliği.</summary>
/// <param name="Name">Uzantısız exe adı.</param>
/// <param name="Description">Dosya açıklaması (ör. "Blender") veya bilinen uygulama adı.</param>
public sealed record BusyProcess(
    int RootPid,
    string Name,
    string Description,
    JobAppKind? Kind,
    int ProcessCount,
    double CpuCorePercent,
    double IoBytesPerSec,
    double GpuPercent);

/// <summary>
/// Şu an iş yapan uygulamaları bulur: tüm işlemleri kısa bir aralıkla iki kez ölçer, her işlemi iş köküne bağlar
/// (ör. Claude Code'un başlattığı derlemeler Claude Code'a sayılır) ve köke göre toplar. Bilinen uzun iş uygulamaları
/// (yapay zeka, render, indirme) o an sessiz olsalar da listelenir. Yönetici izni gerekmez.
/// </summary>
public static class BusyProcessFinder
{
    public static List<BusyProcess> Find(TimeSpan window, IReadOnlyDictionary<int, double>? gpuByPid, Func<string, bool> isSystem,
        int max = 12)
    {
        var own = Environment.ProcessId;
        var first = Measure(ProcessTree.Snapshot());
        var start = DateTime.UtcNow;
        Thread.Sleep(window);
        var entries = ProcessTree.Snapshot();
        var second = Measure(entries);
        var seconds = Math.Max(0.1, (DateTime.UtcNow - start).TotalSeconds);

        var byPid = entries.ToDictionary(e => e.Pid);
        int? ParentOf(int pid) => byPid.TryGetValue(pid, out var e) ? e.ParentPid : null;
        string? NameOf(int pid) => byPid.TryGetValue(pid, out var e) ? e.Name : null;

        var groups = new Dictionary<int, (double Cpu, double Io, double Gpu, int Count)>();
        foreach (var e in entries)
        {
            if (e.Pid <= 4 || e.Pid == own) continue;
            var root = JobApps.FindRoot(e.Pid, ParentOf, NameOf);
            if (root == own) continue;
            double cpu = 0, io = 0;
            if (second.TryGetValue(e.Pid, out var b) && first.TryGetValue(e.Pid, out var a) && a.CreationTime == b.CreationTime)
            {
                cpu = Math.Max(0, b.CpuTime100ns - a.CpuTime100ns) / (seconds * 10_000_000.0) * 100;
                io = b.IoBytes >= a.IoBytes ? (b.IoBytes - a.IoBytes) / seconds : 0;
            }
            var gpu = gpuByPid is not null && gpuByPid.TryGetValue(e.Pid, out var g) ? g : 0;
            var cur = groups.GetValueOrDefault(root);
            groups[root] = (cur.Cpu + cpu, cur.Io + io, Math.Max(cur.Gpu, gpu), cur.Count + 1);
        }

        var result = new List<BusyProcess>();
        foreach (var (root, g) in groups)
        {
            var name = NameOf(root);
            if (name is null || JobApps.IsBoundary(name)) continue;
            var known = JobApps.Describe(name);
            if (known is null && isSystem(name)) continue;
            var score = Score(g.Cpu, g.Io, g.Gpu);
            if (known is null && score < 2) continue; // sessiz ve tanınmayan: listeyi kalabalıklaştırmasın
            result.Add(new BusyProcess(root, name, known?.Name ?? DescriptionOf(root) ?? name, known?.Kind, g.Count, g.Cpu, g.Io, g.Gpu));
        }

        return result
            .OrderByDescending(p => p.Kind == JobAppKind.Ai)
            .ThenByDescending(p => Score(p.CpuCorePercent, p.IoBytesPerSec, p.GpuPercent) + (p.Kind is null ? 0 : 5))
            .Take(max)
            .ToList();
    }

    /// <summary>Kaba etkinlik puanı: 1 puan ≈ tek çekirdeğin %1'i ≈ 10 KB/sn G/Ç ≈ GPU %1.</summary>
    private static double Score(double cpu, double io, double gpu) => cpu + io / 10_240 + gpu;

    private static Dictionary<int, ProcessCounters> Measure(List<ProcessEntry> entries)
    {
        var d = new Dictionary<int, ProcessCounters>(entries.Count);
        foreach (var e in entries)
        {
            if (e.Pid <= 4) continue;
            if (ProcessTree.ReadCounters(e.Pid) is { } c) d[e.Pid] = c;
        }
        return d;
    }

    private static string? DescriptionOf(int pid)
    {
        try
        {
            if (ProcessTree.ImagePath(pid) is not { } path) return null;
            var info = FileVersionInfo.GetVersionInfo(path);
            var text = new[] { info.FileDescription, info.ProductName }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            return text?.Trim();
        }
        catch
        {
            return null;
        }
    }
}
