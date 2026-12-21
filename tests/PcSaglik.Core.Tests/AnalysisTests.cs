using PcSaglik.Core.Analysis;
using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

public class MaintenanceAdvisorTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0);
    private static readonly ThresholdSettings T = new();
    private static readonly MaintenanceSettings M = new();

    private static SystemSnapshot Snap(double diskUsed = 50, double uptimeDays = 1, double? cpuTemp = 55, double? cpu = 10) =>
        new(Now,
            new SystemMetrics
            {
                CpuPercent = cpu,
                RamPercent = 40,
                Uptime = TimeSpan.FromDays(uptimeDays),
                Drives = [new DriveUsage("C:\\", "", 1000 * Gb, (long)(1000 * Gb * (100 - diskUsed) / 100))],
            },
            new SensorReadings { CpuTemperatureC = cpuTemp, GpuTemperatureC = 50 },
            new ActivitySample(TimeSpan.Zero));

    private static IReadOnlyList<Recommendation> Advise(SystemFacts f, SystemSnapshot? s = null) =>
        MaintenanceAdvisor.Advise(s ?? Snap(), f, T, M, Now);

    [Fact]
    public void Healthy_system_has_no_recommendations()
    {
        var f = new SystemFacts
        {
            Disks = [new("SSD", DiskMediaKind.Ssd, "NVMe", DiskHealth.Healthy, 1000 * Gb)],
            Battery = new BatteryInfo(90_000, 85_000, 100, 80, true),
            HasBattery = true,
            Startup = [new("OneDrive", "x", "Kullanıcı", true)],
            Updates = new UpdateInfo(Now.AddDays(-5), "KB1", false),
            GpuDrivers = [new("GPU", "1", Now.AddDays(-20))],
            Cleanup = new CleanupEstimate(100 * 1024 * 1024, 10, 0, 0, 2),
            History = TemperatureHistory.Empty,
        };
        Assert.Empty(Advise(f));
    }

    [Fact]
    public void Empty_facts_do_not_crash_and_only_use_live_data()
    {
        var recs = Advise(SystemFacts.Empty, Snap(diskUsed: 96, uptimeDays: 10));
        Assert.Contains(recs, r => r.Id.StartsWith("disk-full"));
        Assert.Contains(recs, r => r.Id == "uptime");
        Assert.Empty(MaintenanceAdvisor.Advise(null, SystemFacts.Empty, T, M, Now));
    }

    [Fact]
    public void Every_recommendation_has_what_why_how_and_risk()
    {
        var f = new SystemFacts
        {
            Disks = [new("HDD", DiskMediaKind.Hdd, "SATA", DiskHealth.Unhealthy, Gb), new("SSD", DiskMediaKind.Ssd, "NVMe", DiskHealth.Healthy, Gb, WearPercent: 90)],
            Battery = new BatteryInfo(90_000, 40_000, 800, 50, false),
            HasBattery = true,
            Startup = Enumerable.Range(0, 12).Select(i => new StartupItem($"App{i}", "steam.exe", "Kullanıcı", true)).ToList(),
            Updates = new UpdateInfo(Now.AddDays(-90), "KB1", false),
            GpuDrivers = [new("NVIDIA", "1", Now.AddDays(-400))],
            Cleanup = new CleanupEstimate(20 * Gb, 5000, 5 * Gb, 30, 2),
            History = new TemperatureHistory(70, 95, 97, 300, 60, 92, 120, 30, 85, 85, 5000),
        };
        var recs = Advise(f, Snap(diskUsed: 97, uptimeDays: 12));
        Assert.True(recs.Count >= 10);
        Assert.All(recs, r =>
        {
            Assert.False(string.IsNullOrWhiteSpace(r.What));
            Assert.False(string.IsNullOrWhiteSpace(r.Why));
            Assert.False(string.IsNullOrWhiteSpace(r.How));
            Assert.False(string.IsNullOrWhiteSpace(r.RiskText));
            if (r.Action != MaintenanceActionKind.None) Assert.False(string.IsNullOrWhiteSpace(r.ActionLabel));
            if (r.Action == MaintenanceActionKind.OpenSettings) Assert.StartsWith("ms-settings:", r.ActionTarget);
        });
    }

    [Fact]
    public void Sorted_by_priority_and_failing_disk_comes_first()
    {
        var f = new SystemFacts
        {
            Disks = [new("Eski HDD", DiskMediaKind.Hdd, "SATA", DiskHealth.Unhealthy, Gb)],
            Cleanup = new CleanupEstimate(5 * Gb, 100, 0, 0, 2),
            Updates = new UpdateInfo(Now.AddDays(-60), "KB1", false),
        };
        var recs = Advise(f);
        Assert.Equal("disk-health-Eski HDD", recs[0].Id);
        Assert.Equal(RecommendationPriority.Critical, recs[0].Priority);
        Assert.True(recs.Zip(recs.Skip(1)).All(p => p.First.Priority >= p.Second.Priority));
    }

    [Fact]
    public void Full_system_drive_without_trailing_slash_mentions_cleanable_space()
    {
        var snap = Snap(diskUsed: 94) with { };
        var m = snap.Metrics with { Drives = [new DriveUsage("C:", "", 1000 * Gb, 60 * Gb)] };
        var rec = Assert.Single(Advise(new SystemFacts { Cleanup = new CleanupEstimate(16 * Gb, 100, 0, 0, 2) }, snap with { Metrics = m }),
            r => r.Id.StartsWith("disk-full"));
        Assert.Contains("açılabilir", rec.How);
        Assert.Contains("Windows'un", rec.Why);
    }

    [Fact]
    public void Temp_cleanup_suggested_above_threshold_as_low_risk_one_click_action()
    {
        Assert.DoesNotContain(Advise(new SystemFacts { Cleanup = new CleanupEstimate((long)(0.5 * Gb), 10, 0, 0, 2) }), r => r.Id == "temp");
        var rec = Assert.Single(Advise(new SystemFacts { Cleanup = new CleanupEstimate(3 * Gb, 10, 0, 0, 2) }), r => r.Id == "temp");
        Assert.Equal(MaintenanceActionKind.CleanTemp, rec.Action);
        Assert.Equal(ActionRisk.Low, rec.Risk);
    }

    [Fact]
    public void Temp_cleanup_not_offered_when_temp_folder_is_unsafe()
    {
        var c = new CleanupEstimate(0, 0, 0, 0, 2, TempSkippedReason: "Geçici klasör beklenmeyen bir konumda");
        Assert.DoesNotContain(Advise(new SystemFacts { Cleanup = c }), r => r.Action == MaintenanceActionKind.CleanTemp);
    }

    [Fact]
    public void Emptying_recycle_bin_is_marked_medium_risk_because_it_is_permanent()
    {
        var rec = Assert.Single(Advise(new SystemFacts { Cleanup = new CleanupEstimate(0, 0, 3 * Gb, 12, 2) }), r => r.Id == "recycle");
        Assert.Equal(ActionRisk.Medium, rec.Risk);
        Assert.Contains("geri alınamaz", rec.RiskText);
    }

    [Fact]
    public void Pending_reboot_replaces_uptime_and_update_age_advice()
    {
        var f = new SystemFacts { Updates = new UpdateInfo(Now.AddDays(-90), "KB1", RebootRequired: true) };
        var recs = Advise(f, Snap(uptimeDays: 20));
        Assert.Contains(recs, r => r.Id == "update-reboot" && r.Priority == RecommendationPriority.High);
        Assert.DoesNotContain(recs, r => r.Id is "uptime" or "update-old");
    }

    [Fact]
    public void Update_read_error_produces_no_update_advice()
    {
        Assert.DoesNotContain(Advise(new SystemFacts { Updates = new UpdateInfo(null, null, false, "okunamadı") }), r => r.Id.StartsWith("update"));
    }

    [Theory]
    [InlineData(85_000, null)]                              // %94: öneri yok
    [InlineData(65_000, RecommendationPriority.Low)]        // %72: dikkat
    [InlineData(45_000, RecommendationPriority.Medium)]     // %50: kritik
    public void Battery_advice_depends_on_health(long full, RecommendationPriority? expected)
    {
        var f = new SystemFacts { Battery = new BatteryInfo(90_000, full, null, 90, true), HasBattery = true };
        var rec = Advise(f).SingleOrDefault(r => r.Id == "battery");
        Assert.Equal(expected, rec?.Priority);
    }

    [Fact]
    public void Startup_advice_mentions_optional_launchers_but_not_system_apps()
    {
        var items = new List<StartupItem>
        {
            new("Steam", "\"C:\\Steam\\steam.exe\" -silent", "Kullanıcı", true),
            new("Discord", "Update.exe --processStart Discord.exe", "Kullanıcı", true),
            new("SecurityHealth", "SecurityHealthSystray.exe", "Tüm kullanıcılar", true),
            new("Overwolf", "OverwolfLauncher.exe", "Kullanıcı", false), // devre dışı: sayılmaz
        };
        items.AddRange(Enumerable.Range(0, 6).Select(i => new StartupItem($"Driver{i}", "x.exe", "Tüm kullanıcılar", true)));
        var rec = Assert.Single(Advise(new SystemFacts { Startup = items }), r => r.Id == "startup");
        Assert.Contains("9 uygulama", rec.What);
        Assert.Contains("Steam", rec.How);
        Assert.Contains("Discord", rec.How);
        Assert.DoesNotContain("SecurityHealth", rec.How);
        Assert.DoesNotContain("Overwolf", rec.How);
        Assert.Equal("ms-settings:startupapps", rec.ActionTarget);
    }

    [Fact]
    public void Thermal_advice_from_history_and_severe_when_critical_reached()
    {
        var warm = new TemperatureHistory(70, 85, 86, 45, null, null, 0, 30, 50, 50, 3000);
        var hot = warm with { CpuMax7d = 98 };
        Assert.Equal(RecommendationPriority.Medium, Advise(new SystemFacts { History = warm }).Single(r => r.Id == "thermal").Priority);
        Assert.Equal(RecommendationPriority.High, Advise(new SystemFacts { History = hot }).Single(r => r.Id == "thermal").Priority);
        Assert.DoesNotContain(Advise(new SystemFacts { History = warm with { CpuHotMinutes7d = 5 } }), r => r.Id == "thermal");
    }

    [Fact]
    public void Old_gpu_driver_suggested_but_basic_display_adapter_ignored()
    {
        var f = new SystemFacts
        {
            GpuDrivers = [new("Microsoft Basic Display Adapter", "10", Now.AddDays(-2000)), new("Intel UHD", "31", Now.AddDays(-300))],
        };
        var rec = Assert.Single(Advise(f), r => r.Id == "gpu-driver");
        Assert.Contains("Intel UHD", rec.What);
        Assert.DoesNotContain("Basic Display", rec.What);
    }
}

public class MetricExplainerTests
{
    private static readonly ThresholdSettings T = new();

    private static readonly IReadOnlyList<ProcessUsage> Procs =
    [
        new("chrome", 24, 30, 2_000_000_000, 100, 5),
        new("MsMpEng", 1, 40, 300_000_000, 5_000_000, 0),
        new("bilinmeyen-uygulama", 1, 2, 80_000_000, 0, 0),
    ];

    private static SystemSnapshot Snap(double? cpu = 90, double? cpuTemp = 85, double? gpu = 10) =>
        new(DateTime.Now,
            new SystemMetrics { CpuPercent = cpu, RamPercent = 60, RamUsedBytes = 6L << 30, RamTotalBytes = 10L << 30, GpuPercent = gpu, DiskActivePercent = 20, NetReceiveBytesPerSec = 0, Uptime = TimeSpan.FromDays(2) },
            new SensorReadings { CpuTemperatureC = cpuTemp, GpuTemperatureC = null },
            new ActivitySample(TimeSpan.Zero));

    [Fact]
    public void High_cpu_names_top_processes_with_what_they_are()
    {
        var text = MetricExplainer.ExplainAll(Snap(), T, Procs)[MetricExplainer.Cpu];
        Assert.Contains("%90", text);
        Assert.Contains("MsMpEng", text);
        Assert.Contains("Defender", text);
        Assert.Contains("chrome ×24", text);
        Assert.True(text.IndexOf("MsMpEng", StringComparison.Ordinal) < text.IndexOf("chrome", StringComparison.Ordinal), "en çok kullanan önce");
        Assert.Contains("Ne yapılabilir", text);
    }

    [Fact]
    public void Every_metric_has_an_explanation_even_without_process_data()
    {
        var all = MetricExplainer.ExplainAll(Snap(cpu: null, cpuTemp: null, gpu: null), T, processes: null);
        Assert.Equal(8, all.Count);
        Assert.All(all.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
        Assert.StartsWith("Veri yok", all[MetricExplainer.Cpu]);
        Assert.StartsWith("Veri yok", all[MetricExplainer.CpuTemp]);
        Assert.Contains("yönetici", all[MetricExplainer.CpuTemp]);
        Assert.StartsWith("Veri yok", all[MetricExplainer.GpuTemp]);
    }

    [Fact]
    public void Hot_at_low_load_points_to_cooling_problem_but_hot_under_load_is_expected()
    {
        Assert.Contains("soğutma", MetricExplainer.ExplainAll(Snap(cpu: 10, cpuTemp: 85), T, null)[MetricExplainer.CpuTemp]);
        Assert.Contains("beklenir", MetricExplainer.ExplainAll(Snap(cpu: 95, cpuTemp: 85), T, null)[MetricExplainer.CpuTemp]);
        Assert.Contains("kritik", MetricExplainer.ExplainAll(Snap(cpu: 95, cpuTemp: 96), T, null)[MetricExplainer.CpuTemp]);
    }

    [Fact]
    public void Unknown_process_gets_generic_description()
    {
        Assert.Contains("Tanınmayan", ProcessCatalog.Describe("bilinmeyen-uygulama").What);
        Assert.True(ProcessCatalog.Describe("MSMPENG.exe").IsSystem);
        Assert.False(ProcessCatalog.Describe("chrome").IsSystem);
    }
}

public class HealthScoreWithFactsTests
{
    private static SystemSnapshot Snap() =>
        new(DateTime.Now,
            new SystemMetrics { RamPercent = 40, Uptime = TimeSpan.FromDays(1), Drives = [new DriveUsage("C:", "", 1000, 500)] },
            new SensorReadings { CpuTemperatureC = 50, GpuTemperatureC = 50 },
            new ActivitySample(TimeSpan.Zero));

    [Fact]
    public void Without_facts_score_is_unchanged()
    {
        Assert.Equal(100, HealthScoreCalculator.Calculate(Snap(), new ThresholdSettings()).Value);
        Assert.Equal(100, HealthScoreCalculator.Calculate(Snap(), new ThresholdSettings(), SystemFacts.Empty).Value);
    }

    [Fact]
    public void Failing_disk_and_worn_battery_lower_the_score_with_reasons()
    {
        var facts = new SystemFacts
        {
            Disks = [new("HDD", DiskMediaKind.Hdd, "SATA", DiskHealth.Unhealthy, 1)],
            Battery = new BatteryInfo(100, 50, null, null, null),
            HasBattery = true,
            Updates = new UpdateInfo(DateTime.Now.AddDays(-1), "KB", RebootRequired: true),
        };
        var s = HealthScoreCalculator.Calculate(Snap(), new ThresholdSettings(), facts);
        Assert.Equal(100 - 25 - 8 - 5, s.Value);
        Assert.Equal("Disk sağlığı", s.Problems.First().Title);
        Assert.All(s.Problems, p => Assert.False(string.IsNullOrWhiteSpace(p.Advice)));
    }

    [Fact]
    public void Missing_fact_shows_as_no_data_without_penalty()
    {
        var facts = new SystemFacts { DisksError = "okunamadı", HasBattery = true, BatteryError = "rapor yok", Updates = new UpdateInfo(null, null, false, "hata") };
        var s = HealthScoreCalculator.Calculate(Snap(), new ThresholdSettings(), facts);
        Assert.Equal(100, s.Value);
        Assert.Contains(s.Items, i => i.Title == "Disk sağlığı" && i.Level == StatusLevel.Unknown);
        Assert.Contains(s.Items, i => i.Title == "Pil sağlığı" && i.Level == StatusLevel.Unknown);
    }

    [Fact]
    public void Desktop_without_battery_has_no_battery_item()
    {
        var s = HealthScoreCalculator.Calculate(Snap(), new ThresholdSettings(), new SystemFacts { HasBattery = false });
        Assert.DoesNotContain(s.Items, i => i.Title == "Pil sağlığı");
    }

    [Fact]
    public void Maintenance_settings_are_clamped()
    {
        var m = new MaintenanceSettings { TempMinAgeDays = 0, BatteryWarningPercent = 50, BatteryCriticalPercent = 90, UpdateSuggestDays = 1 };
        m.Normalize();
        Assert.Equal(1, m.TempMinAgeDays);
        Assert.Equal(50, m.BatteryCriticalPercent);
        Assert.Equal(7, m.UpdateSuggestDays);
    }
}
