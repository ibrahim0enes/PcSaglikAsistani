using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Core.Monitoring;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

public class HealthScoreTests
{
    private static SystemSnapshot Snap(double? cpuTemp = 55, double? ram = 40, double diskUsed = 50, double uptimeDays = 1) =>
        new(DateTime.Now,
            new SystemMetrics
            {
                RamPercent = ram,
                Uptime = TimeSpan.FromDays(uptimeDays),
                Drives = [new DriveUsage("C:", "", 1000, (long)(1000 * (100 - diskUsed) / 100))],
            },
            new SensorReadings { CpuTemperatureC = cpuTemp, GpuTemperatureC = 50 },
            new ActivitySample(TimeSpan.Zero));

    [Fact]
    public void Healthy_system_scores_100()
    {
        var s = HealthScoreCalculator.Calculate(Snap(), new ThresholdSettings());
        Assert.Equal(100, s.Value);
        Assert.Equal(StatusLevel.Good, s.Level);
        Assert.Empty(s.Problems);
    }

    [Fact]
    public void Each_problem_has_reason_and_advice_and_lowers_score()
    {
        var s = HealthScoreCalculator.Calculate(Snap(cpuTemp: 93, ram: 95, diskUsed: 97, uptimeDays: 10), new ThresholdSettings());
        Assert.Equal(100 - 25 - 15 - 20 - 5, s.Value);
        Assert.Equal(StatusLevel.Critical, s.Level);
        Assert.All(s.Problems, p => { Assert.False(string.IsNullOrWhiteSpace(p.Reason)); Assert.False(string.IsNullOrWhiteSpace(p.Advice)); });
        Assert.Equal("CPU sıcaklığı", s.Problems.First().Title);
    }

    [Fact]
    public void Missing_sensor_shows_no_data_without_penalty()
    {
        var s = HealthScoreCalculator.Calculate(Snap(cpuTemp: null), new ThresholdSettings());
        var item = s.Items.Single(i => i.Title == "CPU sıcaklığı");
        Assert.Equal(StatusLevel.Unknown, item.Level);
        Assert.Equal(0, item.Penalty);
        Assert.Equal(100, s.Value);
    }

    [Theory]
    [InlineData(null, StatusLevel.Unknown)]
    [InlineData(10.0, StatusLevel.Good)]
    [InlineData(80.0, StatusLevel.Warning)]
    [InlineData(95.0, StatusLevel.Critical)]
    public void Status_evaluator_uses_thresholds(double? v, StatusLevel expected) =>
        Assert.Equal(expected, StatusEvaluator.Evaluate(v, 80, 90));
}

public class MinuteAggregatorTests
{
    private static SystemSnapshot At(DateTime t, double cpu, double? temp) =>
        new(t, new SystemMetrics { CpuPercent = cpu }, new SensorReadings { CpuTemperatureC = temp }, new ActivitySample(TimeSpan.Zero));

    [Fact]
    public void Produces_average_when_minute_changes()
    {
        var agg = new MinuteAggregator();
        var t = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Local);
        Assert.Null(agg.Add(At(t, 10, 50), 5));
        Assert.Null(agg.Add(At(t.AddSeconds(30), 30, 70), 5));
        var m = agg.Add(At(t.AddMinutes(1), 99, null), 5);
        Assert.NotNull(m);
        Assert.Equal(20, m.Cpu);
        Assert.Equal(60, m.CpuTemp);
        Assert.Equal(70, m.CpuTempMax);
        Assert.Equal(10, m.ActiveSeconds);
        Assert.Equal(2, m.Samples);
    }

    [Fact]
    public void Missing_values_are_ignored_not_zeroed()
    {
        var agg = new MinuteAggregator();
        var t = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Local);
        agg.Add(At(t, 10, null), 0);
        var m = agg.Flush()!;
        Assert.Null(m.CpuTemp);
        Assert.Null(agg.Flush());
    }
}

public class SettingsTests
{
    [Fact]
    public void Normalize_clamps_out_of_range_values()
    {
        var s = new AppSettings();
        s.Ergonomics.EyeIntervalMinutes = -5;
        s.Ergonomics.LongUseTiersHours = [6, -1, 2, 2, 100];
        s.Thresholds.CpuTempWarningC = 95;
        s.Thresholds.CpuTempCriticalC = 70; // kritik < dikkat olamaz
        s.Normalize();
        Assert.Equal(1, s.Ergonomics.EyeIntervalMinutes);
        Assert.Equal([2.0, 6.0], s.Ergonomics.LongUseTiersHours);
        Assert.True(s.Thresholds.CpuTempCriticalC >= s.Thresholds.CpuTempWarningC);
    }

    [Fact]
    public void Clone_round_trips_through_json()
    {
        var s = new AppSettings();
        s.General.Theme = AppTheme.Dark;
        s.Ergonomics.NightStart = new TimeOnly(22, 30);
        var c = s.Clone();
        Assert.Equal(AppTheme.Dark, c.General.Theme);
        Assert.Equal(new TimeOnly(22, 30), c.Ergonomics.NightStart);
        Assert.NotSame(s.Ergonomics, c.Ergonomics);
    }

    [Fact]
    public void Defaults_are_safe()
    {
        var s = new AppSettings();
        Assert.False(s.General.AdvancedSensors); // yönetici izni varsayılan olarak istenmez
        Assert.Equal(20, s.Ergonomics.EyeIntervalMinutes);
        Assert.Equal(50, s.Ergonomics.BreakIntervalMinutes);
    }
}
