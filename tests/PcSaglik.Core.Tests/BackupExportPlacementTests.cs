using PcSaglik.Core.Layout;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Usage;

namespace PcSaglik.Core.Tests;

public class SettingsBackupTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0);

    [Fact]
    public void Backup_restores_the_settings()
    {
        var s = new AppSettings().Normalize();
        s.General.Language = "de";
        s.Ergonomics.BreakIntervalMinutes = 77;
        s.Ergonomics.NightStart = new TimeOnly(22, 15);
        s.Usage.AppCategories["ornek"] = s.Usage.Categories[0].Id;
        s.Alerts.DiskFull = false;
        var r = SettingsBackup.Read(SettingsBackup.Create(s, "1.1.0", Now), new AppSettings().Normalize());
        Assert.Null(r.Error);
        Assert.Equal(Now, r.CreatedAt);
        Assert.Equal("de", r.Settings!.General.Language);
        Assert.Equal(77, r.Settings.Ergonomics.BreakIntervalMinutes);
        Assert.Equal(new TimeOnly(22, 15), r.Settings.Ergonomics.NightStart);
        Assert.Equal(s.Usage.Categories[0].Id, r.Settings.Usage.AppCategories["ornek"]);
        Assert.False(r.Settings.Alerts.DiskFull);
    }

    [Fact]
    public void State_of_this_computer_is_kept()
    {
        var other = new AppSettings().Normalize();
        other.General.AdvancedSensors = true;
        other.Ergonomics.MutedUntil = other.AutoShutdown.PausedUntil = Now.AddHours(1);
        var here = new AppSettings().Normalize();
        here.Ergonomics.MutedUntil = Now.AddHours(2);
        var json = SettingsBackup.Create(other, "1.1.0", Now);
        Assert.NotNull(other.Ergonomics.MutedUntil); // yedek almak kaynağı değiştirmez
        var s = SettingsBackup.Read(json, here).Settings!;
        Assert.False(s.General.AdvancedSensors);
        Assert.Null(s.AutoShutdown.PausedUntil);
        Assert.Equal(Now.AddHours(2), s.Ergonomics.MutedUntil);
    }

    [Theory]
    [InlineData(false, true, PowerAction.Shutdown, true)]   // burada kapalı → test
    [InlineData(true, true, PowerAction.Shutdown, true)]    // burada test modunda → test
    [InlineData(true, false, PowerAction.Sleep, true)]      // burada gerçek ama başka işlem → test
    [InlineData(true, false, PowerAction.Shutdown, false)]  // burada zaten aynı işlem gerçek modda → korunur
    public void Restored_file_cannot_turn_on_real_shutdown(bool enabled, bool test, PowerAction action, bool expectTest)
    {
        var file = new AppSettings().Normalize();
        (file.AutoShutdown.Enabled, file.AutoShutdown.TestMode, file.AutoShutdown.Action) = (true, false, PowerAction.Shutdown);
        var here = new AppSettings().Normalize();
        (here.AutoShutdown.Enabled, here.AutoShutdown.TestMode, here.AutoShutdown.Action) = (enabled, test, action);
        var r = SettingsBackup.Read(SettingsBackup.Create(file, "1.1.0", Now), here);
        Assert.Equal(expectTest, r.Settings!.AutoShutdown.TestMode);
        Assert.Equal(expectTest, r.ShutdownSetToTest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ bozuk")]
    [InlineData("{\"General\":{}}")]
    [InlineData("{\"App\":\"Baska\",\"Format\":1,\"Settings\":{}}")]
    [InlineData("{\"App\":\"PcSaglikAsistani\",\"Format\":1}")]
    [InlineData("{\"App\":\"PcSaglikAsistani\",\"Format\":2,\"Settings\":{}}")]
    [InlineData("{\"App\":\"PcSaglikAsistani\",\"Format\":1,\"Settings\":{\"AutoShutdown\":{\"Action\":\"Patlat\"}}}")]
    public void Wrong_or_damaged_files_are_refused_with_a_reason(string json)
    {
        var r = SettingsBackup.Read(json, new AppSettings().Normalize());
        Assert.Null(r.Settings);
        Assert.False(string.IsNullOrEmpty(r.Error));
    }

    [Fact]
    public void Out_of_range_values_in_a_backup_are_corrected()
    {
        var json = "{\"App\":\"PcSaglikAsistani\",\"Format\":1,\"Settings\":{\"Ergonomics\":{\"BreakIntervalMinutes\":-5},\"Alerts\":null}}";
        var s = SettingsBackup.Read(json, new AppSettings().Normalize()).Settings!;
        Assert.Equal(1, s.Ergonomics.BreakIntervalMinutes);
        Assert.True(s.Alerts.Overheat);
    }
}

public class UsageReportCsvTests
{
    private static readonly DateTime Day = new(2026, 12, 24);

    private static string Csv(string separator, ReportPeriod? period = null) => UsageReportCsv.Build(UsageReportBuilder.Build(new UsageReportInput
    {
        Period = period ?? ReportPeriod.Day(Day), Now = Day.AddDays(1).AddHours(9), Settings = new AppSettings().Normalize().Usage,
        Samples = [new(Day.AddHours(10), "a", 60), new(Day.AddHours(10).AddMinutes(1), "a", 60), new(Day.AddHours(23), "b", 40)],
        DisplayNames = new Dictionary<string, string> { ["a"] = "=HYPERLINK(\"x\";1)", ["b"] = "Çalışma; \"Not\"" },
        Breaks = 3,
    }), Day.AddDays(1), separator);

    [Fact]
    public void Times_add_up_and_every_hour_has_a_row()
    {
        var lines = Csv(";").Split("\r\n");
        Assert.Contains(lines, l => l.EndsWith(";0:02:40", StringComparison.Ordinal) && l.StartsWith("Ekran süresi", StringComparison.Ordinal));
        Assert.Contains("Mola;3", lines);
        Assert.Equal(24, lines.Count(l => l.Length > 5 && l[2] == ':' && l[5] == ';'));
        Assert.EndsWith(";0:02:00", lines.Single(l => l.StartsWith("10:00;", StringComparison.Ordinal)));
    }

    [Fact]
    public void App_names_cannot_become_formulas_or_break_columns()
    {
        var csv = Csv(";");
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\";1)\";", csv);
        Assert.Contains("\"Çalışma; \"\"Not\"\"\";", csv);
        Assert.DoesNotContain("\r\n=", csv);
    }

    [Fact]
    public void Separator_follows_windows_and_the_week_has_seven_rows()
    {
        var csv = Csv(",", ReportPeriod.Week(Day));
        Assert.Contains("Mola,3", csv);
        Assert.Equal(7, csv.Split("\r\n").Count(l => l.StartsWith("2026-12-2", StringComparison.Ordinal)));
        Assert.Equal("rapor-hafta-2026-12-21.csv", UsageReportCsv.FileName(ReportPeriod.Week(Day)));
        Assert.Equal("rapor-2026-12-24.csv", UsageReportCsv.FileName(ReportPeriod.Day(Day)));
    }
}

public class SavedPlacementTests
{
    [Fact]
    public void Placement_survives_a_round_trip()
    {
        var p = new SavedPlacement(-1200, 40, 1000, 700, true);
        Assert.Equal(p, SavedPlacement.Parse(p.ToString()));
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("1;2;3")] [InlineData("a;0;900;700;0")] [InlineData("0;0;10;700;0")]
    [InlineData("0;0;900;-700;0")] [InlineData("999999999;0;900;700;0")] [InlineData("99999999999999;0;900;700;0")] [InlineData("-2147483648;0;900;700;0")]
    public void Damaged_record_is_ignored(string? text) => Assert.Null(SavedPlacement.Parse(text));

    [Fact]
    public void Window_from_a_removed_or_smaller_screen_comes_back_into_view()
    {
        Assert.Equal(new(920, 340, 1000, 700, false), new SavedPlacement(3000, 900, 1000, 700, false).FitInto(0, 0, 1920, 1040));
        Assert.Equal(new(0, 48, 1366, 720, false), new SavedPlacement(100, 100, 1800, 1200, false).FitInto(0, 48, 1366, 768));
        var inside = new SavedPlacement(50, 60, 1000, 700, false);
        Assert.Equal(inside, inside.FitInto(0, 0, 1920, 1040));
    }
}
