using PcSaglik.Core.Localization;
using PcSaglik.Core.Jobs;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

public class JobWatchEngineTests
{
    private static readonly DateTime T0 = new(2026, 12, 21, 23, 0, 0);
    private static readonly SystemCalmThresholds Calm = SystemCalmThresholds.From(new AutoShutdownSettings());
    private static readonly TimeSpan Away = TimeSpan.FromHours(1);

    private static JobWatchEngine Engine(JobFinishMode mode, int quietMinutes = 10) =>
        new(new JobTarget(mode, "Ollama (ollama)", ProcessId: 42), new JobWatchSettings { QuietMinutes = quietMinutes }, Calm, T0);

    /// <summary>Her 5 sn'de bir tur; <paramref name="sample"/> o anın ölçümünü verir. İlk bitiş kararını döndürür.</summary>
    private static (JobFinished? Finished, DateTime At) Run(JobWatchEngine e, TimeSpan duration, Func<DateTime, JobSample> sample,
        DateTime? from = null)
    {
        var start = from ?? T0;
        for (var t = start; t <= start + duration; t = t.AddSeconds(5))
        {
            if (e.Tick(t, sample(t)) is { } f) return (f, t);
        }
        return (null, start + duration);
    }

    private static JobSample Busy(DateTime _) => new(Away, CpuCorePercent: 80, ProcessCount: 3);
    private static JobSample Quiet(DateTime _) => new(Away, CpuCorePercent: 0.3, IoBytesPerSec: 200, ProcessCount: 1);

    [Fact]
    public void Busy_process_never_finishes()
    {
        var (f, _) = Run(Engine(JobFinishMode.ProcessQuiet), TimeSpan.FromHours(3), Busy);
        Assert.Null(f);
    }

    [Fact]
    public void Finishes_after_quiet_minutes_once_the_work_stops()
    {
        var e = Engine(JobFinishMode.ProcessQuiet);
        var workEnds = T0.AddMinutes(30);
        var (f, at) = Run(e, TimeSpan.FromHours(2), t => t < workEnds ? Busy(t) : Quiet(t));
        Assert.NotNull(f);
        // 1 dk'lık ortalama penceresi sönümlendikten sonra 10 dk sessizlik.
        Assert.InRange(at, workEnds.AddMinutes(10), workEnds.AddMinutes(11.5));
        Assert.Contains("Ollama", f.Reason);
        Assert.Equal(JobState.Finished, e.Status.State);
    }

    [Fact]
    public void Short_pauses_shorter_than_quiet_minutes_do_not_finish_the_job()
    {
        // Yapay zeka ajanı: 5 dk düşünür/bekler, 1 dk araç çalıştırır.
        var (f, _) = Run(Engine(JobFinishMode.ProcessQuiet), TimeSpan.FromHours(2),
            t => (t - T0).TotalMinutes % 6 < 1 ? Busy(t) : Quiet(t));
        Assert.Null(f);
    }

    [Fact]
    public void Small_but_steady_io_counts_as_activity()
    {
        // Yanıt akışı: işlemci boşta ama 8 KB/sn ağ trafiği (eşik 5 KB/sn).
        var (f, _) = Run(Engine(JobFinishMode.ProcessQuiet), TimeSpan.FromHours(1),
            _ => new JobSample(Away, CpuCorePercent: 0.5, IoBytesPerSec: 8 * 1024));
        Assert.Null(f);
    }

    [Fact]
    public void Gpu_compute_counts_as_activity()
    {
        var (f, _) = Run(Engine(JobFinishMode.ProcessQuiet), TimeSpan.FromHours(1),
            _ => new JobSample(Away, CpuCorePercent: 1, GpuPercent: 95));
        Assert.Null(f);
    }

    [Fact]
    public void Process_exit_finishes_immediately_in_both_process_modes()
    {
        foreach (var mode in new[] { JobFinishMode.ProcessExit, JobFinishMode.ProcessQuiet })
        {
            var exitAt = T0.AddMinutes(40);
            var (f, at) = Run(Engine(mode), TimeSpan.FromHours(2),
                t => t < exitAt ? Busy(t) : new JobSample(Away, TargetAlive: false));
            Assert.NotNull(f);
            Assert.Equal(exitAt, at);
            Assert.Contains("kapandı", f.Reason);
        }
    }

    [Fact]
    public void Exit_mode_ignores_quiet_periods()
    {
        var (f, _) = Run(Engine(JobFinishMode.ProcessExit), TimeSpan.FromHours(2), Quiet);
        Assert.Null(f);
    }

    [Fact]
    public void Never_finishes_before_minimum_watch_even_with_short_quiet_time()
    {
        var (f, at) = Run(Engine(JobFinishMode.ProcessQuiet, quietMinutes: 1), TimeSpan.FromMinutes(10), Quiet);
        Assert.NotNull(f);
        Assert.True(at - T0 >= JobWatchEngine.MinimumWatch);
    }

    [Fact]
    public void Folder_mode_finishes_after_last_write_plus_quiet_minutes()
    {
        var e = new JobWatchEngine(new JobTarget(JobFinishMode.FolderQuiet, "Klasör: Render", FolderPath: @"C:\r"),
            new JobWatchSettings { QuietMinutes = 10 }, Calm, T0);
        var lastWrite = T0.AddMinutes(25);
        var (f, at) = Run(e, TimeSpan.FromHours(1), t => new JobSample(Away, FolderLastChange: t < lastWrite ? t : lastWrite));
        Assert.NotNull(f);
        Assert.InRange(at, lastWrite.AddMinutes(10), lastWrite.AddMinutes(11.5));
        Assert.Contains("dosya yazılmadı", f.Reason);
    }

    [Fact]
    public void System_mode_waits_for_download_to_end()
    {
        var e = new JobWatchEngine(new JobTarget(JobFinishMode.SystemQuiet, "Tüm sistem"), new JobWatchSettings { QuietMinutes = 10 }, Calm, T0);
        var done = T0.AddMinutes(50);
        var (f, at) = Run(e, TimeSpan.FromHours(2),
            t => new JobSample(Away, System: (5, 0, t < done ? 30 * 1024 * 1024 : 1024, 0)));
        Assert.NotNull(f);
        Assert.InRange(at, done.AddMinutes(10), done.AddMinutes(11.5));
    }

    [Fact]
    public void Sleep_gap_restarts_the_quiet_counter()
    {
        var e = Engine(JobFinishMode.ProcessQuiet);
        // 8 dk sessiz, sonra bilgisayar (kapak kapandı vb.) 1 saat uyudu.
        var (f1, _) = Run(e, TimeSpan.FromMinutes(8), Quiet);
        Assert.Null(f1);
        var wake = T0.AddMinutes(68);
        Assert.Null(e.Tick(wake, Quiet(wake)));
        Assert.Equal(TimeSpan.Zero, e.Status.QuietFor);
        var (f2, at) = Run(e, TimeSpan.FromMinutes(15), Quiet, wake.AddSeconds(5));
        Assert.NotNull(f2);
        Assert.InRange(at, wake.AddMinutes(10), wake.AddMinutes(10.2));
    }

    [Fact]
    public void Finish_is_reported_only_once()
    {
        var e = Engine(JobFinishMode.ProcessExit);
        Assert.NotNull(e.Tick(T0.AddMinutes(1), new JobSample(Away, TargetAlive: false)));
        Assert.Null(e.Tick(T0.AddMinutes(2), new JobSample(Away, TargetAlive: false)));
    }

    [Fact]
    public void Status_text_shows_quiet_progress()
    {
        var e = Engine(JobFinishMode.ProcessQuiet);
        Run(e, TimeSpan.FromMinutes(4), Quiet);
        Assert.Equal(JobState.Quiet, e.Status.State);
        Assert.StartsWith("Sessiz: ", e.Status.Text);
        Assert.EndsWith("/ 10 dk", e.Status.Text);
    }
}

public class JobFinishPolicyTests
{
    [Theory]
    [InlineData(180, false, JobFinishStep.Countdown)]
    [InlineData(180, true, JobFinishStep.Countdown)]      // gece açık kalan tam ekran terminal uyumayı engellemesin
    [InlineData(20, false, JobFinishStep.LongCountdown)]  // yazılımla üretilen girdi de buraya düşer: vazgeçilmez
    [InlineData(20, true, JobFinishStep.Defer)]
    public void Step_depends_on_recent_input_and_fullscreen(int idleSeconds, bool dnd, JobFinishStep expected) =>
        Assert.Equal(expected, JobFinishPolicy.Decide(TimeSpan.FromSeconds(idleSeconds), dnd));

    [Fact]
    public void Unknown_input_time_is_treated_carefully() =>
        Assert.Equal(JobFinishStep.LongCountdown, JobFinishPolicy.Decide(null, false));

    [Fact]
    public void Long_countdown_is_never_shorter_than_normal()
    {
        var s = new JobWatchSettings();
        Assert.Equal(120, JobFinishPolicy.CountdownSeconds(false, s));
        Assert.Equal(300, JobFinishPolicy.CountdownSeconds(true, s));
        s.CountdownSeconds = 600;
        Assert.Equal(600, JobFinishPolicy.CountdownSeconds(true, s));
        s.PresentCountdownMinutes = 99;
        s.Normalize();
        Assert.Equal(30, s.PresentCountdownMinutes);
    }
}

public class JobEnergyAndSummaryTests
{
    private static readonly DateTime Finished = new(2026, 12, 22, 2, 13, 0);

    [Fact]
    public void Idle_watts_default_by_device_type_or_user_value()
    {
        Assert.Equal(70, JobEnergy.IdleWatts(new JobWatchSettings(), isLaptop: false));
        Assert.Equal(15, JobEnergy.IdleWatts(new JobWatchSettings(), isLaptop: true));
        Assert.Equal(120, JobEnergy.IdleWatts(new JobWatchSettings { IdleWatts = 120 }, isLaptop: true));
    }

    [Fact]
    public void Saved_energy_subtracts_sleep_power()
    {
        // 70 W yerine 2 W, 5 saat: 68 W × 5 sa = 0,34 kWh
        Assert.Equal(0.34, JobEnergy.SavedKWh(TimeSpan.FromHours(5), 70, PowerAction.Sleep), 3);
        Assert.Equal(0.3475, JobEnergy.SavedKWh(TimeSpan.FromHours(5), 70, PowerAction.Shutdown), 4);
        Assert.Equal(0, JobEnergy.SavedKWh(TimeSpan.FromHours(-1), 70, PowerAction.Sleep));
    }

    private static JobOutcome Outcome(bool simulated, double price = 0) =>
        new("Ollama (ollama)", Finished.AddHours(-2), Finished, Finished.AddMinutes(2), PowerAction.Sleep, simulated,
            Executed: !simulated, IdleWatts: 70, Price: price);

    [Fact]
    public void Real_summary_uses_measured_sleep_interval_and_money_when_price_set()
    {
        var o = Outcome(false, price: 3) with { SleptFrom = Finished.AddMinutes(3), SleptUntil = Finished.AddMinutes(3).AddHours(5) };
        var s = JobSummary.Build(o, Finished.AddHours(6));
        Assert.NotNull(s);
        Assert.Equal(TimeSpan.FromHours(5), s.OffDuration);
        Assert.Equal(0.34, s.SavedKWh, 3);
        Assert.Equal(1.02, s.SavedMoney!.Value, 2);
        Assert.Contains("02:13", s.Message);
        Assert.Contains("5 sa 0 dk uyudu", s.Message);
        Assert.Contains($"1,02 {L.Currency}", s.Message); // para birimi Windows bölgesinden gelir (Türkiye'de TL)
    }

    [Fact]
    public void Real_summary_without_price_suggests_entering_it()
    {
        var o = Outcome(false) with { SleptFrom = Finished, SleptUntil = Finished.AddHours(4) };
        var s = JobSummary.Build(o, Finished.AddHours(4))!;
        Assert.Null(s.SavedMoney);
        Assert.Contains("birim fiyat", s.Message);
    }

    [Fact]
    public void Simulated_summary_uses_time_until_user_returned()
    {
        var o = Outcome(true);
        var s = JobSummary.Build(o, o.ActionAt.AddHours(3))!;
        Assert.Equal(TimeSpan.FromHours(3), s.OffDuration);
        Assert.StartsWith("Deneme", s.Title);
        Assert.Contains("olurdu", s.Message);
        Assert.Contains("uyurdu", s.Message);
        Assert.DoesNotContain("uyudu", s.Message);
    }

    [Fact]
    public void No_summary_when_user_came_back_quickly()
    {
        var o = Outcome(true);
        Assert.Null(JobSummary.Build(o, o.ActionAt.AddMinutes(3)));
    }
}

public class JobAppsTests
{
    [Fact]
    public void Root_is_first_process_below_shell_or_terminal()
    {
        // explorer(1) → WindowsTerminal(2) → pwsh(3) → claude(10) → bash(11) → dotnet(12)
        var parent = new Dictionary<int, int> { [2] = 1, [3] = 2, [10] = 3, [11] = 10, [12] = 11 };
        var name = new Dictionary<int, string>
        {
            [1] = "explorer", [2] = "WindowsTerminal", [3] = "pwsh", [10] = "claude", [11] = "bash", [12] = "dotnet",
        };
        int? P(int pid) => parent.TryGetValue(pid, out var p) ? p : null;
        string? N(int pid) => name.TryGetValue(pid, out var n) ? n : null;

        Assert.Equal(10, JobApps.FindRoot(12, P, N));
        Assert.Equal(10, JobApps.FindRoot(10, P, N));
    }

    [Fact]
    public void Root_of_app_started_from_explorer_is_itself_and_cycles_are_safe()
    {
        var parent = new Dictionary<int, int> { [20] = 1, [21] = 20, [30] = 31, [31] = 30 };
        var name = new Dictionary<int, string> { [1] = "explorer", [20] = "blender", [21] = "blender", [30] = "a", [31] = "b" };
        int? P(int pid) => parent.TryGetValue(pid, out var p) ? p : null;
        string? N(int pid) => name.TryGetValue(pid, out var n) ? n : null;

        Assert.Equal(20, JobApps.FindRoot(21, P, N));
        Assert.Contains(JobApps.FindRoot(30, P, N), new[] { 30, 31 });
    }

    [Fact]
    public void Known_ai_apps_are_described()
    {
        Assert.Equal(JobAppKind.Ai, JobApps.Describe("ollama")!.Value.Kind);
        Assert.Equal("Claude Code", JobApps.Describe("CLAUDE")!.Value.Name);
        Assert.Null(JobApps.Describe("notepad"));
        Assert.True(JobApps.IsContainer("pwsh"));
        Assert.False(JobApps.IsBoundary("pwsh")); // kabukta doğrudan çalışan betik listelenebilir
        Assert.True(JobApps.IsBoundary("explorer"));
    }

    [Fact]
    public void Settings_are_clamped()
    {
        var s = new JobWatchSettings { QuietMinutes = 0, CountdownSeconds = 5, CpuActiveCorePercent = -3, ElectricityPrice = 500, Action = (PowerAction)99 };
        s.Normalize();
        Assert.Equal(2, s.QuietMinutes);
        Assert.Equal(30, s.CountdownSeconds);
        Assert.Equal(0.5, s.CpuActiveCorePercent);
        Assert.Equal(100, s.ElectricityPrice);
        Assert.Equal(PowerAction.Sleep, s.Action);
    }
}
