using Microsoft.Data.Sqlite;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Monitoring;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Usage;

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
    public int Cleanup(int minuteRetentionDays, int usageRetentionDays = 90)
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
            DELETE FROM app_usage WHERE ts < $u;
            DELETE FROM usage_alerts WHERE ts < $u;
            DELETE FROM job_runs WHERE started < $e;
            """;
        cmd.Parameters.AddWithValue("$u", Database.ToUnix(DateTime.Now.AddDays(-usageRetentionDays)));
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

    // ---------------- Aşama 4: kullanım raporları ve grafikler ----------------

    /// <summary>Bir dakikanın uygulama sürelerini ekler (aynı dakika tekrar yazılırsa toplanır).</summary>
    public void AddAppUsage(DateTime minuteStart, IReadOnlyDictionary<string, int> secondsByApp)
    {
        if (secondsByApp.Count == 0) return;
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO app_usage(ts, app, seconds) VALUES ($ts, $app, $s)
            ON CONFLICT(ts, app) DO UPDATE SET seconds = MIN(60, seconds + excluded.seconds);
            """;
        var ts = cmd.Parameters.AddWithValue("$ts", Database.ToUnix(minuteStart));
        var app = cmd.Parameters.AddWithValue("$app", "");
        var sec = cmd.Parameters.AddWithValue("$s", 0);
        foreach (var (k, v) in secondsByApp)
        {
            if (v <= 0) continue;
            app.Value = k;
            sec.Value = Math.Min(60, v);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void UpsertAppInfo(string app, string display, bool isGame)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_info(app, display, is_game, last_seen) VALUES ($a, $d, $g, $t)
            ON CONFLICT(app) DO UPDATE SET display = excluded.display, is_game = MAX(is_game, excluded.is_game), last_seen = excluded.last_seen;
            """;
        cmd.Parameters.AddWithValue("$a", app);
        cmd.Parameters.AddWithValue("$d", display);
        cmd.Parameters.AddWithValue("$g", isGame ? 1 : 0);
        cmd.Parameters.AddWithValue("$t", Database.ToUnix(DateTime.Now));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Bilinen uygulamaların görünen adları ve oyun işaretleri.</summary>
    public (Dictionary<string, string> Names, HashSet<string> Games) GetAppInfo()
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT app, display, is_game FROM app_info;";
        using var r = cmd.ExecuteReader();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (r.Read())
        {
            if (!r.IsDBNull(1)) names[r.GetString(0)] = r.GetString(1);
            if (r.GetInt64(2) != 0) games.Add(r.GetString(0));
        }
        return (names, games);
    }

    public List<AppUsageSample> GetAppUsage(DateTime from, DateTime to)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT ts, app, seconds FROM app_usage WHERE ts >= $f AND ts < $t;";
        cmd.Parameters.AddWithValue("$f", Database.ToUnix(from));
        cmd.Parameters.AddWithValue("$t", Database.ToUnix(to));
        using var r = cmd.ExecuteReader();
        var list = new List<AppUsageSample>();
        while (r.Read()) list.Add(new AppUsageSample(Database.FromUnix(r.GetInt64(0)), r.GetString(1), r.GetInt32(2)));
        return list;
    }

    public int CountBreaks(DateTime from, DateTime to)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM breaks WHERE ts >= $f AND ts < $t;";
        cmd.Parameters.AddWithValue("$f", Database.ToUnix(from));
        cmd.Parameters.AddWithValue("$t", Database.ToUnix(to));
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public TimeSpan LongestSession(DateTime from, DateTime to)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(end_ts - start_ts), 0) FROM usage_sessions WHERE start_ts >= $f AND start_ts < $t;";
        cmd.Parameters.AddWithValue("$f", Database.ToUnix(from));
        cmd.Parameters.AddWithValue("$t", Database.ToUnix(to));
        return TimeSpan.FromSeconds(Convert.ToInt64(cmd.ExecuteScalar()));
    }

    public Dictionary<ReminderOutcome, int> CountReminderOutcomes(DateTime from, DateTime to)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT outcome, COUNT(*) FROM reminder_events WHERE ts >= $f AND ts < $t GROUP BY outcome;";
        cmd.Parameters.AddWithValue("$f", Database.ToUnix(from));
        cmd.Parameters.AddWithValue("$t", Database.ToUnix(to));
        using var r = cmd.ExecuteReader();
        var d = new Dictionary<ReminderOutcome, int>();
        while (r.Read())
            if (Enum.TryParse<ReminderOutcome>(r.GetString(0), out var o)) d[o] = r.GetInt32(1);
        return d;
    }

    public HashSet<string> GetUsageAlerts(DateTime day)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT key FROM usage_alerts WHERE day = $d;";
        cmd.Parameters.AddWithValue("$d", day.ToString("yyyy-MM-dd"));
        using var r = cmd.ExecuteReader();
        var set = new HashSet<string>();
        while (r.Read()) set.Add(r.GetString(0));
        return set;
    }

    public void AddUsageAlert(DateTime at, string key)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO usage_alerts(day, key, ts) VALUES ($d, $k, $t);";
        cmd.Parameters.AddWithValue("$d", at.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$t", Database.ToUnix(at));
        cmd.ExecuteNonQuery();
    }

    public string? GetState(string key)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_state WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetState(string key, string value)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO app_state(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    // ---------------- Aşama 5: iş bitince uyut ----------------

    public long AddJobRun(JobRunRecord r)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT INTO job_runs(started, finished, name, mode, outcome, action, simulated, off_seconds, saved_kwh, reason)
            VALUES ($s, $f, $n, $m, $o, $a, $sim, $off, $kwh, $r);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$s", Database.ToUnix(r.Started));
        cmd.Parameters.AddWithValue("$f", r.Finished is { } f ? Database.ToUnix(f) : DBNull.Value);
        cmd.Parameters.AddWithValue("$n", r.Name);
        cmd.Parameters.AddWithValue("$m", r.Mode.ToString());
        cmd.Parameters.AddWithValue("$o", r.Outcome.ToString());
        cmd.Parameters.AddWithValue("$a", (object?)r.Action?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$sim", r.Simulated ? 1 : 0);
        cmd.Parameters.AddWithValue("$off", r.OffSeconds is { } o ? o : DBNull.Value);
        cmd.Parameters.AddWithValue("$kwh", r.SavedKWh is { } k ? k : DBNull.Value);
        cmd.Parameters.AddWithValue("$r", (object?)r.Reason ?? DBNull.Value);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    /// <summary>Kullanıcı döndüğünde: uyku/kapalı süresi ve tahmini tasarruf.</summary>
    public void SetJobRunSavings(long id, long offSeconds, double savedKWh)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE job_runs SET off_seconds = $o, saved_kwh = $k WHERE id = $id;";
        cmd.Parameters.AddWithValue("$o", offSeconds);
        cmd.Parameters.AddWithValue("$k", savedKWh);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<JobRunRecord> RecentJobRuns(int limit)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT started, finished, name, mode, outcome, action, simulated, off_seconds, saved_kwh, reason
            FROM job_runs ORDER BY started DESC, id DESC LIMIT $n;
            """;
        cmd.Parameters.AddWithValue("$n", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<JobRunRecord>();
        while (r.Read())
        {
            if (!Enum.TryParse<JobFinishMode>(r.GetString(3), out var mode) || !Enum.TryParse<JobOutcomeKind>(r.GetString(4), out var outcome)) continue;
            PowerAction? action = !r.IsDBNull(5) && Enum.TryParse<PowerAction>(r.GetString(5), out var a) ? a : null;
            list.Add(new JobRunRecord(Database.FromUnix(r.GetInt64(0)), r.IsDBNull(1) ? null : Database.FromUnix(r.GetInt64(1)),
                r.GetString(2), mode, outcome, action, r.GetInt64(6) != 0, r.IsDBNull(7) ? null : r.GetInt64(7),
                r.IsDBNull(8) ? null : r.GetDouble(8), r.IsDBNull(9) ? null : r.GetString(9)));
        }
        return list;
    }

    /// <summary>Kullanıcı isteğiyle tüm uygulama kullanım geçmişini siler (ekran süresi, molalar ve ölçümler korunur).</summary>
    public void DeleteAppUsageHistory()
    {
        using var c = db.Open();
        Database.Exec(c, "DELETE FROM app_usage; DELETE FROM app_info; DELETE FROM usage_alerts;");
    }

    /// <summary>
    /// Grafikler için dilimlenmiş ortalamalar (ör. 24 saat → 5 dk, 7 gün → 1 sa). Veri olmayan dilimler dönmez;
    /// <see cref="TrendBuilder.Fill"/> ile boşluklar tamamlanır.
    /// </summary>
    public List<TrendPoint> GetTrend(DateTime from, TimeSpan bucket)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT ($f + ((ts - $f) / $b) * $b) AS bucket,
                   AVG(cpu), AVG(ram), AVG(gpu), AVG(cpu_temp), MAX(COALESCE(cpu_temp_max, cpu_temp)), AVG(gpu_temp)
            FROM metrics_minute WHERE ts >= $f
            GROUP BY bucket ORDER BY bucket;
            """;
        cmd.Parameters.AddWithValue("$f", Database.ToUnix(from));
        cmd.Parameters.AddWithValue("$b", (long)bucket.TotalSeconds);
        using var r = cmd.ExecuteReader();
        var list = new List<TrendPoint>();
        double? D(int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
        while (r.Read())
            list.Add(new TrendPoint(Database.FromUnix(r.GetInt64(0)), D(1), D(2), D(3), D(4), D(5), D(6)));
        return list;
    }
}

/// <summary>Kaydedilmiş bir bakım işlemi.</summary>
public sealed record MaintenanceEventRecord(DateTime At, MaintenanceActionKind Action, long Items, long Bytes, string? Detail);

/// <summary>Kaydedilmiş bir otomatik kapatma olayı.</summary>
/// <summary>"İş bitince uyut" sonucu.</summary>
public enum JobOutcomeKind
{
    /// <summary>Güç işlemi uygulandı.</summary>
    Executed,
    /// <summary>Deneme modu: hiçbir şey kapatılmadı.</summary>
    Simulated,
    /// <summary>İş bittiğinde kullanıcı başındaydı: yalnızca bildirildi.</summary>
    NotifiedOnly,
    /// <summary>Uyarı penceresinde iptal edildi.</summary>
    Cancelled,
    /// <summary>Kullanıcı izlemeyi durdurdu.</summary>
    Stopped,
    /// <summary>Güç işlemi uygulanamadı.</summary>
    Failed,
}

public sealed record JobRunRecord(
    DateTime Started,
    DateTime? Finished,
    string Name,
    JobFinishMode Mode,
    JobOutcomeKind Outcome,
    PowerAction? Action,
    bool Simulated,
    long? OffSeconds = null,
    double? SavedKWh = null,
    string? Reason = null);

public sealed record PowerEventRecord(DateTime At, PowerEventKind Kind, PowerAction? Action, bool TestMode, string? Reason);
