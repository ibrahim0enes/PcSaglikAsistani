using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

public class AutoShutdownEngineTests
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(5);

    private static (AutoShutdownEngine Engine, FakeClock Clock, AutoShutdownSettings Settings) Create(
        Action<AutoShutdownSettings>? configure = null, DateTime? start = null)
    {
        var s = new AutoShutdownSettings { Enabled = true, TestMode = true, IdleMinutes = 30, ScheduleEnabled = false };
        configure?.Invoke(s);
        s.Normalize();
        var clock = new FakeClock(start ?? new DateTime(2026, 12, 21, 14, 0, 0));
        return (new AutoShutdownEngine(s, clock), clock, s);
    }

    private static IdleInputs Quiet(TimeSpan inputIdle, params string[] blockers) =>
        new(inputIdle, CpuPercent: 3, DiskBytesPerSec: 100_000, NetBytesPerSec: 5_000, GpuPercent: 2, blockers);

    /// <summary>
    /// Kullanıcı başlangıçta boşta kalmaya başlar; girdi süresi zamanla artar. Verilen süre boyunca 5 sn'lik turlar
    /// çalıştırır ve ilk kararı döndürür.
    /// </summary>
    private static AutoShutdownDecision? RunIdle(AutoShutdownEngine e, FakeClock c, TimeSpan duration,
        Func<TimeSpan, IdleInputs>? inputs = null, TimeSpan? idleAtStart = null)
    {
        var idle = idleAtStart ?? TimeSpan.Zero;
        var end = c.Now + duration;
        while (c.Now < end)
        {
            c.Advance(Step);
            idle += Step;
            if (e.Tick((inputs ?? (i => Quiet(i)))(idle)) is { } d) return d;
        }
        return null;
    }

    [Fact]
    public void Disabled_engine_never_starts_countdown()
    {
        var (e, c, _) = Create(s => s.Enabled = false);
        Assert.Null(RunIdle(e, c, TimeSpan.FromHours(3)));
        Assert.Equal(AutoShutdownState.Disabled, e.Status.State);
    }

    [Fact]
    public void Countdown_starts_after_required_idle_when_system_is_quiet()
    {
        var (e, c, _) = Create();
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(29)));
        var d = RunIdle(e, c, TimeSpan.FromMinutes(2), idleAtStart: TimeSpan.FromMinutes(29));
        var started = Assert.IsType<CountdownStarted>(d);
        Assert.True(started.Countdown.Simulated); // test modu varsayılan
        Assert.Equal(PowerAction.Sleep, started.Countdown.Action);
        Assert.Equal(60, (started.Countdown.Deadline - started.Countdown.StartedAt).TotalSeconds);
        Assert.Contains("boyunca fare/klavye kullanılmadı", started.Countdown.Reason);
    }

    [Fact]
    public void App_start_does_not_trigger_even_if_input_was_idle_long_before()
    {
        // Kullanıcı 2 saattir boşta, uygulama yeni açıldı: tam süre beklenmeli.
        var (e, c, _) = Create();
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(29), idleAtStart: TimeSpan.FromHours(2)));
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(2), idleAtStart: TimeSpan.FromHours(2.5)));
    }

    [Theory]
    [InlineData("cpu")]
    [InlineData("net")]
    [InlineData("disk")]
    [InlineData("gpu")]
    public void Sustained_resource_use_blocks_and_restarts_quiet_timer(string resource)
    {
        var (e, c, _) = Create();
        IdleInputs Busy(TimeSpan idle) => resource switch
        {
            "cpu" => Quiet(idle) with { CpuPercent = 60 },
            "net" => Quiet(idle) with { NetBytesPerSec = 3_000_000 }, // indirme
            "disk" => Quiet(idle) with { DiskBytesPerSec = 80_000_000 },
            _ => Quiet(idle) with { GpuPercent = 90 },
        };
        // 1 saat boyunca meşgul (ör. indirme): hiç başlamamalı; yalnızca bir kez "engellendi" kaydı.
        var decisions = new List<AutoShutdownDecision>();
        var idle = TimeSpan.Zero;
        for (var t = TimeSpan.Zero; t < TimeSpan.FromHours(1); t += Step)
        {
            c.Advance(Step); idle += Step;
            if (e.Tick(Busy(idle)) is { } d) decisions.Add(d);
        }
        Assert.Single(decisions);
        Assert.IsType<BlockedWhileIdle>(decisions[0]);
        Assert.Equal(AutoShutdownState.Blocked, e.Status.State);

        // İş bitti: ortalama düşene kadar + tam 30 dk daha beklenmeli.
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(29), idleAtStart: idle));
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(4), idleAtStart: idle + TimeSpan.FromMinutes(29)));
    }

    [Fact]
    public void Short_cpu_spike_is_averaged_out()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        var n = 0;
        // Her 2 dakikada bir 5 sn'lik %80 sıçrama: ortalama eşik altında kalır.
        var d = RunIdle(e, c, TimeSpan.FromMinutes(12), i => n++ % 24 == 0 ? Quiet(i) with { CpuPercent = 80 } : Quiet(i));
        Assert.IsType<CountdownStarted>(d);
    }

    [Fact]
    public void Blocker_such_as_audio_prevents_countdown()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        Assert.IsType<BlockedWhileIdle>(RunIdle(e, c, TimeSpan.FromHours(1), i => Quiet(i, "Ses veya video çalıyor")));
        // Aynı boşta kalma dönemi sürerken engel yeniden kaydedilmez ve geri sayım başlamaz.
        Assert.Null(RunIdle(e, c, TimeSpan.FromHours(1), i => Quiet(i, "Ses veya video çalıyor"), idleAtStart: TimeSpan.FromHours(1)));
        Assert.Contains("Ses veya video çalıyor", e.Status.Blockers);
    }

    [Fact]
    public void User_activity_resets_idle()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(9)));
        // Kullanıcı fareye dokundu.
        c.Advance(Step);
        Assert.Null(e.Tick(Quiet(TimeSpan.FromSeconds(1))));
        Assert.Equal(AutoShutdownState.Active, e.Status.State);
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(9)));
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(2), idleAtStart: TimeSpan.FromMinutes(9)));
    }

    [Fact]
    public void Countdown_executes_only_once_and_then_requires_full_idle_again()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(11)));
        var first = e.TryBeginExecute();
        Assert.NotNull(first);
        Assert.Null(e.TryBeginExecute()); // pencere + yedek yol yarışında çift işlem yok

        // Kullanıcı dönmedikçe (girdi yok) hiç yeniden başlamaz: uyku başarısız olsa bile uyarı yağmuru olmaz.
        Assert.Null(RunIdle(e, c, TimeSpan.FromHours(2), idleAtStart: TimeSpan.FromMinutes(11)));
        Assert.Equal(AutoShutdownState.Waiting, e.Status.State);

        // Kullanıcı döndü, sonra yeniden tam süre boşta kaldı: yeniden başlar.
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(9)));
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(2), idleAtStart: TimeSpan.FromMinutes(9)));
    }

    [Fact]
    public void Engine_executes_by_itself_if_window_never_responds()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(11)));
        var d = RunIdle(e, c, TimeSpan.FromSeconds(70), idleAtStart: TimeSpan.FromMinutes(11));
        Assert.IsType<ExecuteDue>(d);
        Assert.Null(e.Countdown);
    }

    [Fact]
    public void Cancel_requires_new_full_idle_period()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(11)));
        Assert.NotNull(e.Cancel());
        Assert.Null(e.TryBeginExecute());
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(9), idleAtStart: TimeSpan.FromMinutes(11)));
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(2), idleAtStart: TimeSpan.FromMinutes(20)));
    }

    [Fact]
    public void Snooze_suppresses_for_configured_minutes()
    {
        var (e, c, _) = Create(s => { s.IdleMinutes = 10; s.SnoozeMinutes = 30; });
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(11)));
        Assert.NotNull(e.Snooze());
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(29), idleAtStart: TimeSpan.FromMinutes(11)));
        Assert.Equal(AutoShutdownState.Snoozed, e.Status.State);
        // Erteleme bitti: yeniden tam 10 dk sakinlik gerekir.
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(13), idleAtStart: TimeSpan.FromMinutes(40)));
    }

    [Fact]
    public void Pause_from_settings_is_respected()
    {
        var (e, c, s) = Create(s => s.IdleMinutes = 10);
        s.PausedUntil = c.Now.AddHours(1);
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(59)));
        Assert.Equal(AutoShutdownState.Paused, e.Status.State);
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(12), idleAtStart: TimeSpan.FromMinutes(59)));
    }

    [Fact]
    public void Night_window_uses_shorter_idle_time_across_midnight()
    {
        var (e, c, _) = Create(s =>
        {
            s.IdleMinutes = 60; s.ScheduleEnabled = true;
            s.WindowStart = new TimeOnly(23, 0); s.WindowEnd = new TimeOnly(7, 0); s.WindowIdleMinutes = 15;
        }, start: new DateTime(2026, 12, 21, 23, 50, 0));
        Assert.Equal(TimeSpan.FromMinutes(15), e.RequiredIdle(c.Now.AddMinutes(20))); // 00:10
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(16)));
    }

    [Fact]
    public void Only_during_window_blocks_outside_hours()
    {
        var (e, c, _) = Create(s =>
        {
            s.IdleMinutes = 10; s.OnlyDuringWindow = true;
            s.WindowStart = new TimeOnly(1, 0); s.WindowEnd = new TimeOnly(7, 0);
        });
        Assert.Null(RunIdle(e, c, TimeSpan.FromHours(2)));
        Assert.Equal(AutoShutdownState.OutsideHours, e.Status.State);
    }

    [Fact]
    public void Sleep_gap_resets_timer_and_cancels_pending_countdown()
    {
        var (e, c, _) = Create(s => s.IdleMinutes = 10);
        Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(11)));
        c.Advance(TimeSpan.FromHours(6)); // bilgisayar uyudu
        Assert.Null(e.Tick(Quiet(TimeSpan.FromHours(6))));
        Assert.Null(e.Countdown);
        Assert.Null(RunIdle(e, c, TimeSpan.FromMinutes(9), idleAtStart: TimeSpan.FromHours(6)));
    }

    [Fact]
    public void Manual_test_is_always_simulated_even_when_test_mode_is_off()
    {
        var (e, _, _) = Create(s => s.TestMode = false);
        var cd = e.StartTest();
        Assert.NotNull(cd);
        Assert.True(cd!.Simulated);
        Assert.Null(e.StartTest()); // ikinci deneme aynı anda başlamaz
    }

    [Fact]
    public void Real_mode_countdown_is_not_simulated()
    {
        var (e, c, _) = Create(s => { s.IdleMinutes = 10; s.TestMode = false; s.Action = PowerAction.Shutdown; });
        var d = Assert.IsType<CountdownStarted>(RunIdle(e, c, TimeSpan.FromMinutes(11)));
        Assert.False(d.Countdown.Simulated);
        Assert.Equal(PowerAction.Shutdown, d.Countdown.Action);
    }

    [Fact]
    public void Settings_normalize_exception_apps_and_ranges()
    {
        var s = new AutoShutdownSettings
        {
            ExceptionApps = ["  OBS64.EXE ", @"C:\Program Files\HandBrake\HandBrake.exe", "obs64", "", "\"qbittorrent\""],
            IdleMinutes = 0, CountdownSeconds = 1, OnlyDuringWindow = true, ScheduleEnabled = false,
        };
        s.Normalize();
        Assert.Equal(["OBS64", "HandBrake", "qbittorrent"], s.ExceptionApps);
        Assert.Equal(1, s.IdleMinutes);
        Assert.Equal(15, s.CountdownSeconds);
        Assert.True(s.ScheduleEnabled);
    }

    [Fact]
    public void Defaults_are_safe()
    {
        var s = new AppSettings().Normalize().AutoShutdown;
        Assert.False(s.Enabled);
        Assert.True(s.TestMode);
        Assert.Equal(PowerAction.Sleep, s.Action);
        Assert.Equal(60, s.CountdownSeconds);
    }
}
