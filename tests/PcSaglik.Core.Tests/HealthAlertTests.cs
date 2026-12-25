using PcSaglik.Core.Alerts;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

public class HealthAlertTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private readonly Dictionary<string, DateTime> _shown = [];
    private readonly HealthAlertEngine _engine;
    private readonly ThresholdSettings _t = new();
    private readonly AlertSettings _a = new();
    private DateTime _now = new(2026, 12, 25, 10, 0, 0);

    public HealthAlertTests() => _engine = new(k => _shown.TryGetValue(k, out var d) ? d : null);

    private HealthAlert? Tick(double? cpu = null, double? gpu = null, bool approx = false, bool quiet = false, SystemFacts? facts = null,
        DriveUsage[]? drives = null, int seconds = 5)
    {
        _now += TimeSpan.FromSeconds(seconds);
        var s = new SystemSnapshot(_now, new SystemMetrics { Drives = drives ?? [] },
            new SensorReadings { CpuTemperatureC = cpu, GpuTemperatureC = gpu, CpuTemperatureApproximate = approx }, new ActivitySample(TimeSpan.Zero));
        var alert = _engine.Check(s, facts, _t, _a, quiet);
        if (alert is not null) { _shown[alert.Key] = _now; _engine.MarkShown(alert, _now); }
        return alert;
    }

    private List<HealthAlert> Run(int seconds, double? cpu = null, double? gpu = null, bool approx = false, bool quiet = false,
        SystemFacts? facts = null, DriveUsage[]? drives = null) =>
        Enumerable.Range(0, seconds / 5).Select(_ => Tick(cpu, gpu, approx, quiet, facts, drives)).OfType<HealthAlert>().ToList();

    [Fact]
    public void Short_temperature_spike_is_not_reported()
    {
        Assert.Empty(Run(50, cpu: 97));
        Assert.Empty(Run(600, cpu: 60));
    }

    [Fact]
    public void Sustained_critical_temperature_is_reported_once_with_its_peak()
    {
        Tick(cpu: 99);
        var a = Assert.Single(Run(600, cpu: 93));
        Assert.Equal("overheat:cpu", a.Key);
        Assert.Contains("99", a.Message);
        Assert.Equal("health", a.Page);
    }

    [Fact]
    public void Temperature_that_flickers_around_the_threshold_still_counts()
    {
        var alerts = Enumerable.Range(0, 20).Select(i => Tick(cpu: i % 2 == 0 ? 91 : 89)).OfType<HealthAlert>();
        Assert.Single(alerts);
    }

    [Fact]
    public void Overheating_is_repeated_only_after_two_hours()
    {
        Assert.Single(Run(3600, gpu: 95));
        Assert.Empty(Run(3000, gpu: 95));
        Assert.Single(Run(1200, gpu: 95));
    }

    [Fact]
    public void Approximate_and_missing_temperatures_never_alert()
    {
        Assert.Empty(Run(600, cpu: 105, approx: true));
        Assert.Empty(Run(600));
    }

    [Fact]
    public void Sleep_restarts_the_hot_period()
    {
        Run(40, cpu: 95);
        Assert.Null(Tick(cpu: 95, seconds: 3600));
        Assert.Empty(Run(50, cpu: 95));
        Assert.Single(Run(30, cpu: 95));
    }

    [Fact]
    public void Alert_raised_during_a_game_waits_until_it_ends()
    {
        Assert.Empty(Run(300, gpu: 95, quiet: true));
        Assert.Empty(Run(300, gpu: 60, quiet: true));
        Assert.Contains("95", Assert.Single(Run(60, gpu: 60)).Message);
    }

    [Fact]
    public void Alert_from_a_very_long_session_is_dropped()
    {
        Run(300, gpu: 95, quiet: true);
        for (var i = 0; i < 13 * 60; i++) Tick(gpu: 60, quiet: true, seconds: 60);
        Assert.Empty(Run(60, gpu: 60));
    }

    private static SystemFacts Disk(DiskHealth h) => new() { Disks = [new PhysicalDiskInfo("Disk A", DiskMediaKind.Ssd, "NVMe", h, 500 * Gb)] };

    [Fact]
    public void Failing_disk_is_reported_daily_and_warning_weekly()
    {
        var bad = Disk(DiskHealth.Unhealthy);
        Assert.Equal(HealthAlertKind.DiskHealth, Tick(facts: bad)!.Kind);
        Assert.Null(Tick(facts: bad, seconds: 23 * 3600));
        Assert.NotNull(Tick(facts: bad, seconds: 3600));
        Assert.Null(Tick(facts: Disk(DiskHealth.Warning), seconds: 6 * 86400));
        Assert.NotNull(Tick(facts: Disk(DiskHealth.Warning), seconds: 86400));
        Assert.Null(Tick(facts: Disk(DiskHealth.Healthy), seconds: 30 * 86400));
        Assert.Null(Tick(facts: Disk(DiskHealth.Unknown), seconds: 30 * 86400));
    }

    [Fact]
    public void Full_disk_is_reported_weekly_and_only_when_little_space_is_left()
    {
        DriveUsage[] small = [new("C:", "", 500 * Gb, 10 * Gb)], big = [new("D:", "", 4000 * Gb, 120 * Gb)], half = [new("E:", "", 100 * Gb, 50 * Gb)];
        Assert.Null(Tick(drives: big));
        Assert.Null(Tick(drives: half));
        Assert.Equal("disk-full:C:", Tick(drives: small)!.Key);
        Assert.Null(Tick(drives: small, seconds: 6 * 86400));
        Assert.NotNull(Tick(drives: small, seconds: 86400));
    }

    [Fact]
    public void Most_important_alert_comes_first_and_the_next_one_waits_five_minutes()
    {
        DriveUsage[] full = [new("C:", "", 500 * Gb, 10 * Gb)];
        var alerts = Run(600, facts: Disk(DiskHealth.Unhealthy), drives: full);
        Assert.Equal([HealthAlertKind.DiskHealth, HealthAlertKind.DiskFull], alerts.Select(a => a.Kind));
        Assert.True(_shown["disk-full:C:"] - _shown["disk-health:Disk A"] >= HealthAlertEngine.MinGap);
    }

    [Fact]
    public void Each_alert_type_can_be_turned_off()
    {
        (_a.Overheat, _a.DiskHealth, _a.DiskFull) = (false, false, false);
        Assert.Empty(Run(600, cpu: 100, gpu: 100, facts: Disk(DiskHealth.Unhealthy), drives: [new("C:", "", 500 * Gb, Gb)]));
    }

    [Fact]
    public void Record_from_the_future_does_not_silence_alerts()
    {
        _shown["disk-health:Disk A"] = _now.AddYears(1);
        Assert.NotNull(Tick(facts: Disk(DiskHealth.Unhealthy)));
    }
}
