using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

public class ErgonomicsEngineTests
{
    private static readonly ActivitySample Active = new(TimeSpan.FromSeconds(1));

    private static (ErgonomicsEngine Engine, FakeClock Clock, ErgonomicsSettings Settings) Create(Action<ErgonomicsSettings>? configure = null)
    {
        var s = new ErgonomicsSettings
        {
            // Testleri tek türe odaklamak için hepsini kapatıp gerekeni açıyoruz.
            EyeEnabled = false, PostureEnabled = false, BreakEnabled = false, WaterEnabled = false,
            LongUseEnabled = false, NightEnabled = false, MinGapBetweenRemindersMinutes = 0,
        };
        configure?.Invoke(s);
        var clock = new FakeClock(new DateTime(2026, 12, 21, 10, 0, 0));
        return (new ErgonomicsEngine(s, clock), clock, s);
    }

    /// <summary>Etkin kullanımı 5 sn'lik turlarla simüle eder; gösterilen hatırlatmaları döndürür.</summary>
    private static List<ReminderRequest> Run(ErgonomicsEngine e, FakeClock c, TimeSpan duration, ActivitySample? sample = null)
    {
        var shown = new List<ReminderRequest>();
        var end = c.Now + duration;
        while (c.Now < end)
        {
            c.Advance(TimeSpan.FromSeconds(5));
            if (e.Tick(sample ?? Active) is { } r) shown.Add(r);
        }
        return shown;
    }

    [Fact]
    public void Eye_reminder_fires_after_interval_of_active_use()
    {
        var (e, c, _) = Create(s => { s.EyeEnabled = true; s.EyeIntervalMinutes = 20; });
        e.Tick(Active); // oturum başlar
        Assert.Empty(Run(e, c, TimeSpan.FromMinutes(19)));
        var shown = Run(e, c, TimeSpan.FromMinutes(2));
        Assert.Single(shown);
        Assert.Equal(ReminderKind.Eye, shown[0].Kind);
    }

    [Fact]
    public void Muted_reminders_stay_silent_and_return_one_at_a_time()
    {
        var (e, c, s) = Create(x => { x.BreakEnabled = x.WaterEnabled = true; x.BreakIntervalMinutes = 50; x.WaterIntervalMinutes = 60; x.MinGapBetweenRemindersMinutes = 3; });
        var deferred = 0;
        e.ReminderDeferred += _ => deferred++;
        s.MutedUntil = c.Now.AddHours(3);
        e.Tick(Active);
        Assert.Empty(Run(e, c, TimeSpan.FromHours(3) - TimeSpan.FromSeconds(5)));
        Assert.Equal(0, deferred);
        var shown = Run(e, c, TimeSpan.FromMinutes(5));
        Assert.Equal([ReminderKind.Break, ReminderKind.Water], shown.Select(r => r.Kind));
        Assert.True(shown[1].CreatedAt - shown[0].CreatedAt >= TimeSpan.FromMinutes(3));
    }

    [Fact]
    public void Breaks_are_still_counted_while_muted_and_a_far_future_mute_is_ignored()
    {
        var (e, c, s) = Create(x => { x.EyeEnabled = true; x.EyeIntervalMinutes = 20; });
        s.MutedUntil = c.Now.AddHours(1);
        var breaks = 0;
        e.BreakStarted += (_, _) => breaks++;
        e.Tick(Active);
        Run(e, c, TimeSpan.FromMinutes(6), new ActivitySample(TimeSpan.FromMinutes(6)));
        Assert.Equal(1, breaks);
        s.MutedUntil = c.Now.AddYears(1);
        Assert.Single(Run(e, c, TimeSpan.FromMinutes(21)));
    }

    [Fact]
    public void Idle_longer_than_threshold_counts_as_break_and_resets_counters()
    {
        var (e, c, _) = Create(s => { s.EyeEnabled = true; s.EyeIntervalMinutes = 20; s.BreakIdleThresholdMinutes = 5; });
        var breaks = 0;
        e.BreakStarted += (_, _) => breaks++;
        e.Tick(Active);
        Run(e, c, TimeSpan.FromMinutes(15));

        // 6 dk girdi yok → mola
        Run(e, c, TimeSpan.FromMinutes(6), new ActivitySample(TimeSpan.FromMinutes(6)));
        Assert.True(e.IsOnBreak);
        Assert.Equal(1, breaks);

        // Dönüşten sonra sayaç sıfırdan başlar: 15 dk daha hatırlatma yok
        Assert.Empty(Run(e, c, TimeSpan.FromMinutes(15)));
        Assert.False(e.IsOnBreak);
    }

    [Fact]
    public void Fullscreen_video_without_input_is_not_a_break()
    {
        var (e, c, _) = Create(s => s.BreakIdleThresholdMinutes = 5);
        e.Tick(Active);
        Run(e, c, TimeSpan.FromMinutes(30), new ActivitySample(TimeSpan.FromMinutes(30), true, "Tam ekran", PassiveScreenUse: true));
        Assert.False(e.IsOnBreak);
        Assert.True(e.ContinuousUse >= TimeSpan.FromMinutes(29));
    }

    [Fact]
    public void Reminder_is_deferred_during_do_not_disturb_and_shown_afterwards()
    {
        var (e, c, _) = Create(s => { s.EyeEnabled = true; s.EyeIntervalMinutes = 1; });
        var deferred = new List<ReminderKind>();
        e.ReminderDeferred += deferred.Add;
        e.Tick(Active);
        var dnd = new ActivitySample(TimeSpan.FromSeconds(1), DoNotDisturb: true, DoNotDisturbReason: "Oyun");
        Assert.Empty(Run(e, c, TimeSpan.FromMinutes(3), dnd));
        Assert.Equal([ReminderKind.Eye], deferred); // yalnızca bir kez bildirilir

        var shown = Run(e, c, TimeSpan.FromSeconds(10));
        Assert.Single(shown);
    }

    [Fact]
    public void Snooze_delays_reminder_by_snooze_minutes()
    {
        var (e, c, _) = Create(s => { s.WaterEnabled = true; s.WaterIntervalMinutes = 60; s.SnoozeMinutes = 10; });
        e.Tick(Active);
        var first = Run(e, c, TimeSpan.FromMinutes(61));
        Assert.Single(first);
        e.Acknowledge(ReminderKind.Water, ReminderOutcome.Snoozed);
        Assert.Empty(Run(e, c, TimeSpan.FromMinutes(9)));
        Assert.Single(Run(e, c, TimeSpan.FromMinutes(2)));
    }

    [Fact]
    public void Long_use_tiers_fire_once_each_in_order()
    {
        var (e, c, _) = Create(s => { s.LongUseEnabled = true; s.LongUseTiersHours = [2, 4]; });
        e.Tick(Active);
        var shown = Run(e, c, TimeSpan.FromHours(4) + TimeSpan.FromMinutes(1));
        Assert.Equal(2, shown.Count);
        Assert.All(shown, r => Assert.Equal(ReminderKind.LongUse, r.Kind));
        Assert.Equal([2.0, 4.0], shown.Select(r => r.Tier));
    }

    [Fact]
    public void Only_one_reminder_per_min_gap_and_break_has_priority()
    {
        var (e, c, _) = Create(s =>
        {
            s.EyeEnabled = true; s.EyeIntervalMinutes = 10;
            s.BreakEnabled = true; s.BreakIntervalMinutes = 10;
            s.MinGapBetweenRemindersMinutes = 3;
        });
        e.Tick(Active);
        var shown = Run(e, c, TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(5));
        Assert.Single(shown);
        Assert.Equal(ReminderKind.Break, shown[0].Kind); // mola, göz hatırlatmasını da kapsar
        Assert.Empty(Run(e, c, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void Returning_from_sleep_counts_as_break()
    {
        var (e, c, _) = Create(s => s.BreakIdleThresholdMinutes = 5);
        BreakSource? source = null;
        e.BreakStarted += (_, s) => source = s;
        e.Tick(Active);
        Run(e, c, TimeSpan.FromMinutes(30));
        c.Advance(TimeSpan.FromHours(1)); // uyku
        e.Tick(Active);
        Assert.Equal(BreakSource.Sleep, source);
    }

    [Fact]
    public void Manual_break_ends_session_and_resets_continuous_use()
    {
        var (e, c, _) = Create();
        DateTime? sessionStart = null, sessionEnd = null;
        e.SessionEnded += (s, end) => (sessionStart, sessionEnd) = (s, end);
        e.Tick(Active);
        Run(e, c, TimeSpan.FromMinutes(40));
        e.StartManualBreak(TimeSpan.FromMinutes(5));
        Assert.True(e.IsOnBreak);
        Assert.NotNull(sessionEnd);
        Assert.True(sessionEnd - sessionStart >= TimeSpan.FromMinutes(39));
        Run(e, c, TimeSpan.FromMinutes(6));
        Assert.False(e.IsOnBreak);
        Assert.True(e.ContinuousUse < TimeSpan.FromMinutes(2));
    }

    [Theory]
    [InlineData(23, 45, true)]
    [InlineData(2, 0, true)]
    [InlineData(5, 0, false)]
    [InlineData(12, 0, false)]
    public void Night_window_crosses_midnight(int h, int m, bool expected)
    {
        var (e, _, _) = Create(s => { s.NightStart = new(23, 30); s.NightEnd = new(5, 0); });
        Assert.Equal(expected, e.IsNight(new TimeOnly(h, m)));
    }

    [Fact]
    public void Disabled_engine_shows_nothing_but_tracks_use()
    {
        var (e, c, _) = Create(s => { s.Enabled = false; s.EyeEnabled = true; s.EyeIntervalMinutes = 1; });
        e.Tick(Active);
        Assert.Empty(Run(e, c, TimeSpan.FromMinutes(10)));
        Assert.True(e.ContinuousUse >= TimeSpan.FromMinutes(9));
    }
}
