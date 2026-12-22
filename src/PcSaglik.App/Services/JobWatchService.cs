using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PcSaglik.App.Views;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Jobs;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;
using PcSaglik.Data;
using PcSaglik.Platform.Jobs;
using PcSaglik.Platform.Metrics;
using PcSaglik.Platform.Power;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Services;

/// <summary>Kullanıcının başlattığı izleme isteği.</summary>
/// <param name="Simulated">Deneme modu: iş bitince her şey gösterilir ama hiçbir şey uyutulmaz/kapatılmaz.</param>
public sealed record JobRequest(JobTarget Target, PowerAction Action, bool Simulated);

public enum JobPhase { Watching, Countdown, Snoozed }

/// <summary>Arayüz için izlenen işin anlık görünümü.</summary>
public sealed record JobView(string Name, JobFinishMode Mode, JobPhase Phase, JobStatus Status, PowerAction Action, bool Simulated,
    DateTime StartedAt);

/// <summary>
/// "İş bitince uyut" (görev bekçisi): kullanıcının seçtiği iş (işlem ağacı, klasör veya tüm sistem) bitene kadar
/// bilgisayarı uyanık tutar; iş bitince otomatik kapatmanın güvenli akışıyla (uyarı penceresi, geri sayım, iptal/ertele,
/// açık belge uyarısı, asla zorla kapatma) uyutur ya da kapatır. Kullanıcı döndüğünde "gece ne oldu" özetini ve
/// tahmini enerji tasarrufunu gösterir.
///
/// Güvenlik: iş bittiğinde son 3 dk içinde girdi varsa uyarı uzun geri sayımla (varsayılan 5 dk) ve odağı çalmadan açılır;
/// tam ekran/sunum/toplantı sürüyorsa uyarı ertelenir (bkz. <see cref="JobFinishPolicy"/>).
/// Deneme modunda hiçbir güç işlemi uygulanmaz. Her sonuç günlüğe ve veritabanına "neden" bilgisiyle yazılır.
/// </summary>
public sealed class JobWatchService : IDisposable
{
    private const string PendingKey = "jobwatch.pending";
    private static readonly TimeSpan ReturnedThreshold = TimeSpan.FromMinutes(1);

    private readonly MonitoringService _monitor;
    private readonly SystemMetricsProvider _metrics;
    private readonly PowerActions _power;
    private readonly HistoryRepository? _history;
    private readonly SettingsService _settings;
    private readonly ToastNotifier _toast;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private Dispatcher _dispatcher = null!;

    private ActiveJob? _job;
    private PendingState? _pending;
    private DateTime? _lastTick;
    private ShutdownCountdownWindow? _window;
    private DispatcherTimer? _snoozeTimer;

    /// <summary>Durum değişti (arka plan iş parçacığında olabilir).</summary>
    public event Action? Changed;

    public JobWatchService(MonitoringService monitor, SystemMetricsProvider metrics, PowerActions power, HistoryRepository? history,
        SettingsService settings, ToastNotifier toast, ILogger<JobWatchService> log)
    {
        _monitor = monitor;
        _metrics = metrics;
        _power = power;
        _history = history;
        _settings = settings;
        _toast = toast;
        _log = log;
    }

    public JobWatchSettings Settings => _settings.Current.JobWatch;
    public PowerActions Power => _power;

    public JobView? Current
    {
        get
        {
            lock (_gate)
            {
                return _job is { } j
                    ? new JobView(j.Request.Target.DisplayName, j.Request.Target.Mode, j.Phase, j.Engine.Status, j.Request.Action,
                        j.Request.Simulated, j.Engine.StartedAt)
                    : null;
            }
        }
    }

    public void Start(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _pending = LoadPending();
        if (_pending is { } p && p.Outcome.Executed && p.Outcome.SleptFrom is null)
        {
            // Uygulama yeniden başladı: güç işlemi kapatmaydı (veya yeniden başlatma oldu). Kapalı kalınan süre ≈ şimdiye kadar.
            _pending = p with { Outcome = p.Outcome with { SleptFrom = p.Outcome.ActionAt, SleptUntil = DateTime.Now } };
            SavePending();
        }
        _monitor.Updated += OnMonitorUpdated;
    }

    /// <summary>Şu an iş yapan uygulamalar (pencere açılınca, arka planda ~1,5 sn ölçer).</summary>
    public Task<List<BusyProcess>> FindCandidatesAsync() => Task.Run(() =>
    {
        var gpu = new Dictionary<int, double>(_metrics.GpuByPid);
        foreach (var (pid, v) in _metrics.GpuAllEnginesByPid) gpu[pid] = Math.Max(gpu.GetValueOrDefault(pid), v);
        return BusyProcessFinder.Find(TimeSpan.FromSeconds(1.5), gpu, name => ProcessCatalog.Describe(name).IsSystem);
    });

    /// <summary>İzlemeyi başlatır (arayüz iş parçacığından). Başarısızsa kullanıcıya gösterilecek hata metni döner.</summary>
    public string? StartJob(JobRequest req)
    {
        var t = req.Target;
        ProcessGroupSampler? sampler = null;
        FolderActivityWatcher? folder = null;
        switch (t.Mode)
        {
            case JobFinishMode.ProcessQuiet or JobFinishMode.ProcessExit:
                if (t.ProcessId is not { } pid || ProcessGroupSampler.TryCreate(pid) is not { } s)
                    return L.T("Seçilen uygulama artık çalışmıyor veya okunamıyor. Listeyi yenileyip tekrar deneyin.");
                sampler = s;
                break;
            case JobFinishMode.FolderQuiet:
                if (string.IsNullOrWhiteSpace(t.FolderPath) || !Directory.Exists(t.FolderPath)) return L.T("Klasör bulunamadı.");
                try { folder = new FolderActivityWatcher(t.FolderPath); }
                catch (Exception ex) { return L.T("Klasör izlenemiyor: ") + ex.Message; }
                break;
        }

        if (_job is not null) StopJob(L.T("Yeni bir iş başlatıldı"));

        var now = DateTime.Now;
        var settings = _settings.Current;
        var engine = new JobWatchEngine(t, settings.JobWatch, SystemCalmThresholds.From(settings.AutoShutdown), now);
        lock (_gate) _job = new ActiveJob(req, engine, sampler, folder);
        if (sampler is not null) _metrics.DetailedGpu = true;
        var awake = KeepAwake.Set(true);
        _settings.Update(s => s.JobWatch.Action = req.Action);

        _log.LogInformation("İş izleme başladı: {Name} ({Mode}), bitince {Action}, deneme: {Sim}, uyanık tutma: {Awake}",
            t.DisplayName, t.Mode, req.Action, req.Simulated, awake);
        Changed?.Invoke();
        return null;
    }

    /// <summary>Kullanıcı izlemeyi durdurdu (arayüz iş parçacığından).</summary>
    public void StopJob(string? reason = null)
    {
        reason ??= L.T("Kullanıcı izlemeyi durdurdu");
        ActiveJob? j;
        lock (_gate) { j = _job; _job = null; }
        if (j is null) return;
        _snoozeTimer?.Stop();
        _window?.CloseSilently();
        _window = null;
        Release(j);
        AddRun(j, JobOutcomeKind.Stopped, null, reason);
        _log.LogInformation("İş izleme durduruldu: {Name}. {Reason}", j.Request.Target.DisplayName, reason);
        Changed?.Invoke();
    }

    private void OnMonitorUpdated()
    {
        try
        {
            if (_monitor.Latest is not { } snap) return;
            var now = DateTime.Now;
            var gap = _lastTick is { } last && now - last > JobWatchEngine.SleepGap ? last : (DateTime?)null;
            _lastTick = now;
            CheckPending(now, gap, snap.Activity.InputIdle);

            ActiveJob? j;
            lock (_gate) j = _job is { Phase: JobPhase.Watching } x ? x : null;
            if (j is null) return;

            var m = snap.Metrics;
            var system = (m.CpuPercent ?? 0, m.DiskBytesPerSec ?? 0, (m.NetReceiveBytesPerSec ?? 0) + (m.NetSendBytesPerSec ?? 0), m.GpuPercent ?? 0);
            JobSample sample;
            if (j.Sampler is { } sampler)
            {
                var g = sampler.Sample(_metrics.GpuAllEnginesByPid);
                sample = new JobSample(snap.Activity.InputIdle, g.Alive, g.Count, g.CpuCorePercent, g.IoBytesPerSec, g.GpuPercent, System: system);
            }
            else
            {
                sample = new JobSample(snap.Activity.InputIdle, FolderLastChange: j.Folder?.LastChange, System: system);
            }

            var finished = j.Engine.Tick(now, sample);
            if (finished is not null) _dispatcher.BeginInvoke(() => OnFinished(j, finished));
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "İş izleme turunda hata");
        }
    }

    private void OnFinished(ActiveJob j, JobFinished f)
    {
        lock (_gate) if (_job != j) return;
        j.FinishedAt = f.At;
        j.Reason = f.Reason;
        Release(j);
        _log.LogInformation("İş bitti: {Reason}", f.Reason);

        Proceed(j);
    }

    private JobFinishStep NextStep()
    {
        var a = _monitor.Latest?.Activity;
        return JobFinishPolicy.Decide(a?.InputIdle, a?.DoNotDisturb ?? false);
    }

    /// <summary>İş bitti (veya erteleme doldu): duruma göre uyarıyı aç ya da ertele.</summary>
    private void Proceed(ActiveJob j)
    {
        var step = NextStep();
        if (step == JobFinishStep.Defer) Defer(j);
        else StartCountdown(j, recentInput: step == JobFinishStep.LongCountdown);
    }

    private void Defer(ActiveJob j) =>
        Snooze(j, L.F($"{L.T(_monitor.Latest?.Activity.DoNotDisturbReason ?? "Tam ekran uygulama")} sürüyor"));

    private void NotifyOnly(ActiveJob j, string note)
    {
        lock (_gate) if (_job == j) _job = null;
        AddRun(j, JobOutcomeKind.NotifiedOnly, null, $"{j.Reason} {note}");
        _log.LogInformation("İş bitti, yalnızca bildirildi: {Note}", note);
        _toast.ShowInfo(L.F($"İş bitti: {j.Request.Target.DisplayName}"), $"{j.Reason} {note}");
        Changed?.Invoke();
    }

    private void StartCountdown(ActiveJob j, bool recentInput)
    {
        lock (_gate) j.Phase = JobPhase.Countdown;
        var r = j.Request;
        var now = DateTime.Now;
        var seconds = JobFinishPolicy.CountdownSeconds(recentInput, Settings);
        var info = new CountdownInfo(r.Action, now, now.AddSeconds(seconds), r.Simulated,
            L.F($"İş bitince uyut: {j.Reason} Bilgisayar boşuna açık kalmasın diye işlem uygulanacak. " +
            $"İzleme {now - j.Engine.StartedAt:h\\:mm} sürdü.") +
            (recentInput ? L.T(" Az önce klavye/fare girdisi görüldüğü için süre uzun tutuldu; bilgisayarı kullanıyorsan İptal'e bas.") : ""));

        IReadOnlyList<OpenDocumentApp> docs = [];
        try { docs = OpenDocumentsDetector.Find(); }
        catch (Exception ex) { _log.LogDebug(ex, "Açık belgeler okunamadı"); }

        _window?.CloseSilently();
        var w = new ShutdownCountdownWindow(info, docs, Settings.SnoozeMinutes, activate: !recentInput);
        w.Completed += result => OnCountdownCompleted(j, info, result);
        _window = w;
        w.Show();
        if (!recentInput) w.Activate();
        _log.LogInformation("İş bitti uyarısı açıldı: {Seconds} sn, yakın zamanda girdi: {Recent}", seconds, recentInput);
        Record(PowerEventKind.CountdownStarted, r.Action, r.Simulated, info.Reason);
        Changed?.Invoke();
    }

    private void OnCountdownCompleted(ActiveJob j, CountdownInfo info, CountdownResult result)
    {
        _window = null;
        lock (_gate) if (_job != j) return;
        switch (result)
        {
            case CountdownResult.Expired when DateTime.Now - info.Deadline > TimeSpan.FromSeconds(30):
                // Geri sayım sırasında bilgisayar başka bir nedenle uyudu ve şimdi uyandı: uyanır uyanmaz uyutma.
                NotifyOnly(j, L.T("Bilgisayar bu arada uyumuştu; tekrar uyutulmadı."));
                break;
            case CountdownResult.Expired when NextStep() == JobFinishStep.Defer:
                // Geri sayım sürerken kullanıcı oyuna/toplantıya geçmiş: uyarıyı görmemiş olabilir.
                Defer(j);
                break;
            case CountdownResult.Expired:
            case CountdownResult.ExecuteNow:
                Execute(j, info, result == CountdownResult.ExecuteNow ? L.T("Kullanıcı 'Şimdi uygula' dedi") : L.T("Geri sayım doldu"));
                break;
            case CountdownResult.Snooze:
                Snooze(j);
                break;
            default:
                lock (_gate) _job = null;
                AddRun(j, JobOutcomeKind.Cancelled, null, result == CountdownResult.Cancel ? L.T("Kullanıcı iptal etti") : L.T("Uyarı penceresi kapatıldı"));
                Record(PowerEventKind.Cancelled, info.Action, info.Simulated, L.T("İş bitince uyut: kullanıcı iptal etti"));
                Changed?.Invoke();
                break;
        }
    }

    private void Snooze(ActiveJob j, string? why = null)
    {
        lock (_gate) j.Phase = JobPhase.Snoozed;
        var minutes = Settings.SnoozeMinutes;
        Record(PowerEventKind.Snoozed, j.Request.Action, j.Request.Simulated, L.F($"İş bitince uyut: {minutes} dk ertelendi") + (why is null ? "" : $" ({why})"));
        _log.LogInformation("İş bitti uyarısı {Minutes} dk ertelendi. {Why}", minutes, why ?? "Kullanıcı erteledi");
        _snoozeTimer?.Stop();
        _snoozeTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(minutes) };
        _snoozeTimer.Tick += (_, _) =>
        {
            _snoozeTimer?.Stop();
            lock (_gate) if (_job != j || j.Phase != JobPhase.Snoozed) return;
            Proceed(j);
        };
        _snoozeTimer.Start();
        Changed?.Invoke();
    }

    private void Execute(ActiveJob j, CountdownInfo info, string trigger)
    {
        lock (_gate) _job = null;
        var r = j.Request;
        var now = DateTime.Now;
        var s = Settings;
        var outcome = new JobOutcome(r.Target.DisplayName, j.Engine.StartedAt, j.FinishedAt ?? now, now, r.Action, r.Simulated,
            Executed: !r.Simulated, JobEnergy.IdleWatts(s, DeviceInfo.HasBattery()), s.ElectricityPrice);
        var reason = $"{trigger}. {j.Reason}";
        var runId = AddRun(j, r.Simulated ? JobOutcomeKind.Simulated : JobOutcomeKind.Executed, r.Action, reason);
        _pending = new PendingState(outcome, runId);
        SavePending();
        var name = PowerText.ActionName(r.Action);

        if (r.Simulated)
        {
            Record(PowerEventKind.Simulated, r.Action, true, L.T("İş bitince uyut: ") + reason);
            _log.LogInformation("DENEME: iş bitince {Action} uygulanırdı. {Reason}", r.Action, reason);
            _toast.ShowInfo(L.T("Deneme: hiçbir şey kapatılmadı"),
                L.F($"Gerçek modda şimdi '{name}' uygulanırdı. Döndüğünde ne kadar tasarruf olacağını göstereceğim."));
            Changed?.Invoke();
            return;
        }

        // Kapatmada işlem sonlanabileceği için kayıt ÖNCE yazılır.
        Record(PowerEventKind.Executed, r.Action, false, L.T("İş bitince uyut: ") + reason);
        _log.LogWarning("İş bitince uyut: {Action} uygulanıyor. {Reason}", r.Action, reason);
        Changed?.Invoke();
        Task.Run(() =>
        {
            var (ok, message) = _power.Execute(r.Action);
            if (ok) { _log.LogInformation("Güç işlemi sonucu: {Message}", message); return; }
            _log.LogError("Güç işlemi başarısız: {Message}", message);
            Record(PowerEventKind.Failed, r.Action, false, L.T("İş bitince uyut: ") + message);
            _pending = null;
            ClearPending();
            _dispatcher.BeginInvoke(() => _toast.ShowInfo(L.F($"{name} uygulanamadı"), message));
        });
    }

    /// <summary>
    /// Güç işleminden sonra: izleme turlarındaki boşluktan gerçek uyku aralığını çıkarır; kullanıcı dönünce (yakın
    /// zamanda girdi) sabah özetini gösterir ve tasarrufu kaydeder.
    /// </summary>
    private void CheckPending(DateTime now, DateTime? gapStart, TimeSpan inputIdle)
    {
        if (_pending is not { } p) return;
        var o = p.Outcome;
        if (gapStart is { } from && o.Executed && o.SleptFrom is null)
        {
            _pending = p = p with { Outcome = o = o with { SleptFrom = from, SleptUntil = now } };
            SavePending();
        }
        if (inputIdle >= ReturnedThreshold) return;

        // Gerçek işlemde, uyku gerçekleşmeden (pencere kapanırken vb.) özet gösterme; 10 dk içinde uyumadıysa vazgeç.
        var ready = o.SleptUntil is not null
                    || (!o.Executed && now - o.ActionAt >= ReturnedThreshold)
                    || (o.Executed && now - o.ActionAt >= TimeSpan.FromMinutes(10));
        if (!ready) return;

        _pending = null;
        ClearPending();
        var summary = JobSummary.Build(o, now);
        if (summary is null) return;
        try { _history?.SetJobRunSavings(p.RunId, (long)summary.OffDuration.TotalSeconds, summary.SavedKWh); }
        catch (Exception ex) { _log.LogWarning(ex, "İş tasarrufu kaydedilemedi"); }
        _log.LogInformation("İş özeti: {Message}", summary.Message);
        if (Settings.MorningSummary) _dispatcher.BeginInvoke(() => _toast.ShowInfo(summary.Title, summary.Message, "overview"));
    }

    private void Release(ActiveJob j)
    {
        KeepAwake.Set(false);
        _metrics.DetailedGpu = false;
        j.Folder?.Dispose();
    }

    private long AddRun(ActiveJob j, JobOutcomeKind outcome, PowerAction? action, string? reason)
    {
        if (_history is null) return 0;
        try
        {
            var r = j.Request;
            return _history.AddJobRun(new JobRunRecord(j.Engine.StartedAt, j.FinishedAt, r.Target.DisplayName, r.Target.Mode, outcome,
                action ?? r.Action, r.Simulated, Reason: reason));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "İş kaydı yazılamadı");
            return 0;
        }
    }

    private void Record(PowerEventKind kind, PowerAction action, bool test, string reason)
    {
        try { _history?.AddPowerEvent(DateTime.Now, kind, action, test, reason); }
        catch (Exception ex) { _log.LogWarning(ex, "Güç olayı kaydedilemedi"); }
    }

    private PendingState? LoadPending()
    {
        try { return _history?.GetState(PendingKey) is { Length: > 0 } json ? JsonSerializer.Deserialize<PendingState>(json) : null; }
        catch (Exception ex) { _log.LogWarning(ex, "Bekleyen iş özeti okunamadı"); return null; }
    }

    private void SavePending()
    {
        try { if (_pending is { } p) _history?.SetState(PendingKey, JsonSerializer.Serialize(p)); }
        catch (Exception ex) { _log.LogWarning(ex, "Bekleyen iş özeti yazılamadı"); }
    }

    private void ClearPending()
    {
        try { _history?.SetState(PendingKey, ""); }
        catch (Exception ex) { _log.LogWarning(ex, "Bekleyen iş özeti silinemedi"); }
    }

    public void Dispose()
    {
        _monitor.Updated -= OnMonitorUpdated;
        _snoozeTimer?.Stop();
        ActiveJob? j;
        lock (_gate) { j = _job; _job = null; }
        if (j is not null)
        {
            j.Folder?.Dispose();
            AddRun(j, JobOutcomeKind.Stopped, null, L.T("Uygulama kapatıldı"));
        }
    }

    private sealed class ActiveJob(JobRequest request, JobWatchEngine engine, ProcessGroupSampler? sampler, FolderActivityWatcher? folder)
    {
        public JobRequest Request { get; } = request;
        public JobWatchEngine Engine { get; } = engine;
        public ProcessGroupSampler? Sampler { get; } = sampler;
        public FolderActivityWatcher? Folder { get; } = folder;
        public JobPhase Phase { get; set; } = JobPhase.Watching;
        public DateTime? FinishedAt { get; set; }
        public string Reason { get; set; } = "";
    }

    private sealed record PendingState(JobOutcome Outcome, long RunId);
}
