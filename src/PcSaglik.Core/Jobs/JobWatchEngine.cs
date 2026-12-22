using System.Globalization;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Jobs;

/// <summary>İzlenen iş: bir işlem ağacı, bir klasör veya tüm sistem.</summary>
/// <param name="DisplayName">Kullanıcıya gösterilen ad, ör. "Ollama (ollama.exe)".</param>
/// <param name="ProcessId">İşlem modlarında kök işlem.</param>
/// <param name="FolderPath">Klasör modunda izlenen klasör.</param>
public sealed record JobTarget(JobFinishMode Mode, string DisplayName, int? ProcessId = null, string? FolderPath = null);

/// <summary>Bir izleme turunda motora verilen ölçümler.</summary>
/// <param name="TargetAlive">İşlem modlarında: kök işlem veya alt işlemlerinden en az biri çalışıyor.</param>
/// <param name="ProcessCount">İzlenen işlem ağacındaki işlem sayısı.</param>
/// <param name="CpuCorePercent">İşlem ağacının işlemci kullanımı (bir çekirdeğin yüzdesi).</param>
/// <param name="IoBytesPerSec">İşlem ağacının dosya + ağ G/Ç'si.</param>
/// <param name="GpuPercent">İşlem ağacının ekran kartı kullanımı (3D + hesaplama).</param>
/// <param name="FolderLastChange">Klasör modunda son dosya değişikliği.</param>
/// <param name="System">Tüm sistem: işlemci %, disk B/sn, ağ B/sn, ekran kartı %.</param>
public sealed record JobSample(
    TimeSpan InputIdle,
    bool TargetAlive = true,
    int ProcessCount = 0,
    double CpuCorePercent = 0,
    double IoBytesPerSec = 0,
    double GpuPercent = 0,
    DateTime? FolderLastChange = null,
    (double Cpu, double Disk, double Net, double Gpu) System = default);

/// <summary>Tüm sistem modunun "sakin" eşikleri (Otomatik kapatma ayarlarından).</summary>
public sealed record SystemCalmThresholds(double CpuPercent, double DiskBytesPerSec, double NetBytesPerSec, double GpuPercent)
{
    public static SystemCalmThresholds From(AutoShutdownSettings s) =>
        new(s.CpuMaxPercent, s.DiskMaxMBps * 1024 * 1024, s.NetMaxKBps * 1024, s.GpuMaxPercent);
}

public enum JobState { Running, Quiet, Finished }

/// <summary>Arayüz için anlık durum.</summary>
/// <param name="Activity">Son etkinliğin kısa açıklaması, ör. "işlemci %38 (tek çekirdek)".</param>
public sealed record JobStatus(
    JobState State,
    string Text,
    TimeSpan Elapsed,
    TimeSpan QuietFor,
    TimeSpan Required,
    DateTime LastActivity,
    string? Activity);

/// <summary>İş bitti: neden ve ne zaman.</summary>
public sealed record JobFinished(string Reason, DateTime At);

/// <summary>
/// "İş bitince uyut" motoru (saf mantık, test edilebilir). Her izleme turunda <see cref="Tick"/> çağrılır.
///
/// - Etkinlik, son 1 dakikanın ortalamasıyla değerlendirilir; anlık sıçramalar ve tek tük sessiz anlar sayılmaz.
/// - İşlem kapanınca (ve alt işlemi kalmayınca) iş hemen bitmiş sayılır.
/// - Sessizlik modlarında iş, <see cref="JobWatchSettings.QuietMinutes"/> boyunca kesintisiz sessiz kalırsa biter.
/// - İzleme başladıktan sonra en az <see cref="MinimumWatch"/> geçmeden "sessiz" kararı verilmez.
/// - İki tur arasında uzun boşluk (bilgisayar yine de uyudu): sessizlik sayacı baştan başlar.
/// Bitiş kararı yalnızca bir kez verilir.
/// </summary>
public sealed class JobWatchEngine
{
    public static readonly TimeSpan AverageWindow = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan MinimumWatch = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan SleepGap = TimeSpan.FromMinutes(2);

    private static CultureInfo Tr => L.Culture;

    private readonly JobWatchSettings _settings;
    private readonly SystemCalmThresholds _system;
    private readonly Queue<(DateTime At, JobSample S)> _samples = new();
    private DateTime _quietSince;
    private DateTime _lastActivity;
    private DateTime? _lastTick;
    private bool _finished;

    public JobWatchEngine(JobTarget target, JobWatchSettings settings, SystemCalmThresholds system, DateTime startedAt)
    {
        Target = target;
        _settings = settings;
        _system = system;
        StartedAt = startedAt;
        _quietSince = startedAt;
        _lastActivity = startedAt;
        Status = new JobStatus(JobState.Running, L.T("İzleme başladı"), TimeSpan.Zero, TimeSpan.Zero, Required, startedAt, null);
    }

    public JobTarget Target { get; }
    public DateTime StartedAt { get; }
    public JobStatus Status { get; private set; }
    public TimeSpan Required => TimeSpan.FromMinutes(_settings.QuietMinutes);

    public JobFinished? Tick(DateTime now, JobSample x)
    {
        if (_finished) return null;

        if (_lastTick is { } last && now - last > SleepGap)
        {
            _samples.Clear();
            _quietSince = now;
        }
        _lastTick = now;
        _samples.Enqueue((now, x));
        while (_samples.Count > 0 && now - _samples.Peek().At > AverageWindow) _samples.Dequeue();

        var elapsed = now - StartedAt;
        var mode = Target.Mode;

        if (mode is JobFinishMode.ProcessQuiet or JobFinishMode.ProcessExit && !x.TargetAlive)
            return Finish(now, elapsed, L.F($"{Target.DisplayName} kapandı."));

        var activity = mode switch
        {
            JobFinishMode.ProcessExit or JobFinishMode.ProcessQuiet => ProcessActivity(),
            JobFinishMode.FolderQuiet => FolderActivity(x, now),
            JobFinishMode.SystemQuiet => SystemActivity(),
            _ => null,
        };
        if (activity is not null)
        {
            _quietSince = now;
            _lastActivity = now;
        }

        if (mode == JobFinishMode.ProcessExit)
        {
            var count = x.ProcessCount > 1 ? L.F($" ({x.ProcessCount} işlem)") : "";
            Status = new(JobState.Running, L.F($"Çalışıyor{count} • kapanınca bitmiş sayılacak"), elapsed, TimeSpan.Zero, Required,
                _lastActivity, activity);
            return null;
        }

        var quietFor = now - _quietSince;
        if (activity is not null)
        {
            Status = new(JobState.Running, L.T("Çalışıyor • ") + activity, elapsed, TimeSpan.Zero, Required, _lastActivity, activity);
            return null;
        }

        Status = new(JobState.Quiet, L.F($"Sessiz: {Format.Duration(quietFor)} / {Format.Duration(Required)}"), elapsed, quietFor,
            Required, _lastActivity, null);
        if (quietFor < Required || elapsed < MinimumWatch) return null;

        var what = mode switch
        {
            JobFinishMode.FolderQuiet => L.F($"{Format.Duration(quietFor)} boyunca klasöre hiçbir dosya yazılmadı"),
            JobFinishMode.SystemQuiet => L.F($"{Format.Duration(quietFor)} boyunca işlemci, disk, ağ ve ekran kartı sakin kaldı"),
            _ => L.F($"{Format.Duration(quietFor)} boyunca işlemci, dosya/ağ ve ekran kartı etkinliği olmadı"),
        };
        return Finish(now, elapsed, $"{Target.DisplayName}: {what}.");
    }

    private JobFinished Finish(DateTime now, TimeSpan elapsed, string reason)
    {
        _finished = true;
        Status = new(JobState.Finished, L.T("Bitti"), elapsed, now - _quietSince, Required, _lastActivity, null);
        return new JobFinished(reason, now);
    }

    /// <summary>Son 1 dakikanın ortalamasında eşiklerden biri aşıldıysa kısa açıklama, değilse null.</summary>
    private string? ProcessActivity()
    {
        double cpu = 0, io = 0, gpu = 0;
        foreach (var (_, s) in _samples) { cpu += s.CpuCorePercent; io += s.IoBytesPerSec; gpu += s.GpuPercent; }
        var n = Math.Max(1, _samples.Count);
        cpu /= n; io /= n; gpu /= n;
        if (gpu >= _settings.GpuActivePercent) return L.F($"ekran kartı %{gpu.ToString("0", Tr)}");
        if (cpu >= _settings.CpuActiveCorePercent) return L.F($"işlemci %{cpu.ToString("0", Tr)} (tek çekirdek)");
        if (io >= _settings.IoActiveKBps * 1024) return L.F($"dosya/ağ {Format.Rate(io)}");
        return null;
    }

    private static string? FolderActivity(JobSample x, DateTime now) =>
        x.FolderLastChange is { } t && now - t < AverageWindow ? L.T("klasöre yazılıyor") : null;

    private string? SystemActivity()
    {
        double cpu = 0, disk = 0, net = 0, gpu = 0;
        foreach (var (_, s) in _samples) { cpu += s.System.Cpu; disk += s.System.Disk; net += s.System.Net; gpu += s.System.Gpu; }
        var n = Math.Max(1, _samples.Count);
        cpu /= n; disk /= n; net /= n; gpu /= n;
        if (net > _system.NetBytesPerSec) return L.F($"ağ {Format.Rate(net)}");
        if (disk > _system.DiskBytesPerSec) return L.F($"disk {Format.Rate(disk)}");
        if (gpu > _system.GpuPercent) return L.F($"ekran kartı %{gpu.ToString("0", Tr)}");
        if (cpu > _system.CpuPercent) return L.F($"işlemci %{cpu.ToString("0", Tr)}");
        return null;
    }
}
