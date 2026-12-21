using Microsoft.Data.Sqlite;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Monitoring;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;

namespace PcSaglik.Data;

/// <summary>Ölçüm özetleri, hatırlatma olayları, kullanım oturumları ve molalar.</summary>
public sealed class HistoryRepository(Database db)
{
    public void InsertMinute(MinuteAggregate m)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO metrics_minute(ts, cpu, ram, gpu, cpu_temp, cpu_temp_max, gpu_temp, disk_bps, net_bps, active_seconds, samples)
            VALUES ($ts, $cpu, $ram, $gpu, $ct, $ctm, $gt, $disk, $net, $act, $n);
            """;
        cmd.Parameters.AddWithValue("$ts", Database.ToUnix(m.MinuteStartUtc));
        cmd.Parameters.AddWithValue("$cpu", (object?)m.Cpu ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ram", (object?)m.Ram ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$gpu", (object?)m.Gpu ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ct", (object?)m.CpuTemp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ctm", (object?)m.CpuTempMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$gt", (object?)m.GpuTemp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$disk", (object?)m.DiskBytesPerSec ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$net", (object?)m.NetBytesPerSec ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$act", m.ActiveSeconds);
        cmd.Parameters.AddWithValue("$n", m.Samples);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Belirtilen zamandan bu yana etkin ekran süresi (sn).</summary>
    public long GetActiveSecondsSince(DateTime since)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(active_seconds), 0) FROM metrics_minute WHERE ts >= $since;";
        cmd.Parameters.AddWithValue("$since", Database.ToUnix(since));
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    public void AddReminderEvent(DateTime at, ReminderKind kind, ReminderOutcome outcome, double tier = 0)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO reminder_events(ts, kind, outcome, tier) VALUES ($ts, $k, $o, $t);";
        cmd.Parameters.AddWithValue("$ts", Database.ToUnix(at));
        cmd.Parameters.AddWithValue("$k", kind.ToString());
        cmd.Parameters.AddWithValue("$o", outcome.ToString());
        cmd.Parameters.AddWithValue("$t", tier);
        cmd.ExecuteNonQuery();
    }

    public void AddSession(DateTime start, DateTime end)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO usage_sessions(start_ts, end_ts) VALUES ($s, $e);";
        cmd.Parameters.AddWithValue("$s", Database.ToUnix(start));
        cmd.Parameters.AddWithValue("$e", Database.ToUnix(end));
        cmd.ExecuteNonQuery();
    }

    public void AddBreak(DateTime at, BreakSource source)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO breaks(ts, source) VALUES ($ts, $s);";
        cmd.Parameters.AddWithValue("$ts", Database.ToUnix(at));
        cmd.Parameters.AddWithValue("$s", source.ToString());
        cmd.ExecuteNonQuery();
    }

    public int CountBreaksSince(DateTime since)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        // Uyku dönüşleri de moladır; sayılır.
        cmd.CommandText = "SELECT COUNT(*) FROM breaks WHERE ts >= $since;";
        cmd.Parameters.AddWithValue("$since", Database.ToUnix(since));
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public TimeSpan LongestSessionSince(DateTime since)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(end_ts - start_ts), 0) FROM usage_sessions WHERE start_ts >= $since;";
        cmd.Parameters.AddWithValue("$since", Database.ToUnix(since));
        return TimeSpan.FromSeconds(Convert.ToInt64(cmd.ExecuteScalar()));
    }

    public Dictionary<ReminderOutcome, int> CountReminderOutcomesSince(DateTime since)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT outcome, COUNT(*) FROM reminder_events WHERE ts >= $since GROUP BY outcome;";
        cmd.Parameters.AddWithValue("$since", Database.ToUnix(since));
        using var r = cmd.ExecuteReader();
        var d = new Dictionary<ReminderOutcome, int>();
        while (r.Read())
            if (Enum.TryParse<ReminderOutcome>(r.GetString(0), out var o)) d[o] = r.GetInt32(1);
        return d;
    }

    /// <summary>Saklama süresi dolan dakikalık ölçümleri siler. Olaylar raporlar için 180 gün tutulur.</summary>
    public int Cleanup(int minuteRetentionDays)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            DELETE FROM metrics_minute WHERE ts < $m;
            DELETE FROM reminder_events WHERE ts < $e;
            DELETE FROM usage_sessions WHERE start_ts < $e;
            DELETE FROM breaks WHERE ts < $e;
            DELETE FROM power_events WHERE ts < $e;
            DELETE FROM maintenance_events WHERE ts < $e;
            """;
        cmd.Parameters.AddWithValue("$m", Database.ToUnix(DateTime.Now.AddDays(-minuteRetentionDays)));
        cmd.Parameters.AddWithValue("$e", Database.ToUnix(DateTime.Now.AddDays(-180)));
        return cmd.ExecuteNonQuery();
    }

    public void AddPowerEvent(DateTime at, PowerEventKind kind, PowerAction? action, bool testMode, string? reason)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO power_events(ts, event, action, test_mode, reason) VALUES ($ts, $e, $a, $t, $r);";
        cmd.Parameters.AddWithValue("$ts", Database.ToUnix(at));
        cmd.Parameters.AddWithValue("$e", kind.ToString());
        cmd.Parameters.AddWithValue("$a", (object?)action?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$t", testMode ? 1 : 0);
        cmd.Parameters.AddWithValue("$r", (object?)reason ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void AddMaintenanceEvent(DateTime at, MaintenanceActionKind action, long items, long bytes, string? detail)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO maintenance_events(ts, action, items, bytes, detail) VALUES ($ts, $a, $i, $b, $d);";
        cmd.Parameters.AddWithValue("$ts", Database.ToUnix(at));
        cmd.Parameters.AddWithValue("$a", action.ToString());
        cmd.Parameters.AddWithValue("$i", items);
        cmd.Parameters.AddWithValue("$b", bytes);
        cmd.Parameters.AddWithValue("$d", (object?)detail ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<MaintenanceEventRecord> RecentMaintenanceEvents(int limit)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT ts, action, items, bytes, detail FROM maintenance_events ORDER BY ts DESC, id DESC LIMIT $n;";
        cmd.Parameters.AddWithValue("$n", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<MaintenanceEventRecord>();
        while (r.Read())
        {
            if (!Enum.TryParse<MaintenanceActionKind>(r.GetString(1), out var action)) continue;
            list.Add(new MaintenanceEventRecord(Database.FromUnix(r.GetInt64(0)), action, r.GetInt64(2), r.GetInt64(3),
                r.IsDBNull(4) ? null : r.GetString(4)));
        }
        return list;
    }

    /// <summary>Dakikalık özetlerden son 24 saat / 7 günün sıcaklık ve yük özeti. Veri yoksa alanlar null.</summary>
    public TemperatureHistory GetTemperatureHistory(DateTime now, double cpuWarnC, double gpuWarnC)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT
              AVG(CASE WHEN ts >= $d1 THEN cpu_temp END),
              MAX(CASE WHEN ts >= $d1 THEN COALESCE(cpu_temp_max, cpu_temp) END),
              MAX(COALESCE(cpu_temp_max, cpu_temp)),
              SUM(CASE WHEN COALESCE(cpu_temp_max, cpu_temp) >= $cw THEN 1 ELSE 0 END),
              AVG(CASE WHEN ts >= $d1 THEN gpu_temp END),
              MAX(gpu_temp),
              SUM(CASE WHEN gpu_temp >= $gw THEN 1 ELSE 0 END),
              AVG(CASE WHEN ts >= $d1 THEN cpu END),
              AVG(CASE WHEN ts >= $d1 THEN ram END),
              AVG(ram),
              COUNT(*)
            FROM metrics_minute WHERE ts >= $d7;
            """;
        cmd.Parameters.AddWithValue("$d1", Database.ToUnix(now.AddDays(-1)));
        cmd.Parameters.AddWithValue("$d7", Database.ToUnix(now.AddDays(-7)));
        cmd.Parameters.AddWithValue("$cw", cpuWarnC);
        cmd.Parameters.AddWithValue("$gw", gpuWarnC);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return TemperatureHistory.Empty;
        double? D(int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
        int I(int i) => r.IsDBNull(i) ? 0 : (int)r.GetInt64(i);
        return new TemperatureHistory(D(0), D(1), D(2), I(3), D(4), D(5), I(6), D(7), D(8), D(9), I(10));
    }

    public IReadOnlyList<PowerEventRecord> RecentPowerEvents(int limit)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT ts, event, action, test_mode, reason FROM power_events ORDER BY ts DESC, id DESC LIMIT $n;";
        cmd.Parameters.AddWithValue("$n", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<PowerEventRecord>();
        while (r.Read())
        {
            if (!Enum.TryParse<PowerEventKind>(r.GetString(1), out var kind)) continue;
            PowerAction? action = !r.IsDBNull(2) && Enum.TryParse<PowerAction>(r.GetString(2), out var a) ? a : null;
            list.Add(new PowerEventRecord(Database.FromUnix(r.GetInt64(0)), kind, action, r.GetInt64(3) != 0,
                r.IsDBNull(4) ? null : r.GetString(4)));
        }
        return list;
    }
}

/// <summary>Kaydedilmiş bir bakım işlemi.</summary>
public sealed record MaintenanceEventRecord(DateTime At, MaintenanceActionKind Action, long Items, long Bytes, string? Detail);

/// <summary>Kaydedilmiş bir otomatik kapatma olayı.</summary>
public sealed record PowerEventRecord(DateTime At, PowerEventKind Kind, PowerAction? Action, bool TestMode, string? Reason);
