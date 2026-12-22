using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace PcSaglik.Data;

/// <summary>
/// Yerel SQLite veritabanı (%LOCALAPPDATA%\PcSaglikAsistani\data.db). Şema sürümlenir; yeni sürümler
/// <see cref="Migrations"/> listesine eklenir. Tüm veriler bu bilgisayarda kalır.
/// </summary>
public sealed class Database
{
    private readonly string _connectionString;
    private readonly ILogger<Database> _log;

    /// <summary>Sıra önemlidir: indeks i, şema sürümü i+1'e geçişi tanımlar.</summary>
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE metrics_minute(
            ts INTEGER PRIMARY KEY,           -- dakika başlangıcı, Unix saniye (UTC)
            cpu REAL, ram REAL, gpu REAL,
            cpu_temp REAL, cpu_temp_max REAL, gpu_temp REAL,
            disk_bps REAL, net_bps REAL,
            active_seconds INTEGER NOT NULL DEFAULT 0,
            samples INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE reminder_events(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            ts INTEGER NOT NULL,
            kind TEXT NOT NULL,
            outcome TEXT NOT NULL,
            tier REAL
        );
        CREATE INDEX ix_reminder_events_ts ON reminder_events(ts);
        CREATE TABLE usage_sessions(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            start_ts INTEGER NOT NULL,
            end_ts INTEGER NOT NULL
        );
        CREATE INDEX ix_usage_sessions_start ON usage_sessions(start_ts);
        CREATE TABLE breaks(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            ts INTEGER NOT NULL,
            source TEXT NOT NULL
        );
        CREATE INDEX ix_breaks_ts ON breaks(ts);
        """,
        // v2 (Aşama 2): otomatik kapatma olayları — her işlem "ne zaman, neden" bilgisiyle kaydedilir.
        """
        CREATE TABLE power_events(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            ts INTEGER NOT NULL,
            event TEXT NOT NULL,              -- PowerEventKind
            action TEXT,                      -- PowerAction
            test_mode INTEGER NOT NULL DEFAULT 0,
            reason TEXT
        );
        CREATE INDEX ix_power_events_ts ON power_events(ts);
        """,
        // v3 (Aşama 3): kullanıcı onayıyla yapılan bakım işlemleri (geçici dosya temizliği, Geri Dönüşüm Kutusu).
        """
        CREATE TABLE maintenance_events(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            ts INTEGER NOT NULL,
            action TEXT NOT NULL,             -- MaintenanceActionKind
            items INTEGER NOT NULL DEFAULT 0,
            bytes INTEGER NOT NULL DEFAULT 0,
            detail TEXT
        );
        CREATE INDEX ix_maintenance_events_ts ON maintenance_events(ts);
        """,
        // v4 (Aşama 4): uygulama bazlı ekran süresi. Yalnızca exe adı saklanır; pencere başlığı ASLA saklanmaz.
        """
        CREATE TABLE app_usage(
            ts INTEGER NOT NULL,              -- dakika başlangıcı, Unix saniye (UTC)
            app TEXT NOT NULL,                -- küçük harfli exe adı (uzantısız)
            seconds INTEGER NOT NULL,
            PRIMARY KEY(ts, app)
        ) WITHOUT ROWID;
        CREATE TABLE app_info(
            app TEXT PRIMARY KEY,
            display TEXT,                     -- dosya açıklaması, ör. "Google Chrome"
            is_game INTEGER NOT NULL DEFAULT 0,
            last_seen INTEGER
        );
        CREATE TABLE usage_alerts(
            day TEXT NOT NULL,                -- yyyy-MM-dd (yerel)
            key TEXT NOT NULL,
            ts INTEGER NOT NULL,
            PRIMARY KEY(day, key)
        ) WITHOUT ROWID;
        CREATE TABLE app_state(
            key TEXT PRIMARY KEY,
            value TEXT
        );
        """,
        // v5 (Aşama 5): "İş bitince uyut" geçmişi ve tahmini enerji tasarrufu. Yalnızca uygulama adı ve süreler saklanır.
        """
        CREATE TABLE job_runs(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            started INTEGER NOT NULL,
            finished INTEGER,
            name TEXT NOT NULL,
            mode TEXT NOT NULL,               -- JobFinishMode
            outcome TEXT NOT NULL,            -- JobOutcomeKind
            action TEXT,                      -- PowerAction
            simulated INTEGER NOT NULL DEFAULT 0,
            off_seconds INTEGER,              -- uyku/kapalı kalınan süre (deneme modunda: "olurdu")
            saved_kwh REAL,
            reason TEXT
        );
        CREATE INDEX ix_job_runs_started ON job_runs(started);
        """,
    ];

    public Database(string path, ILogger<Database> log)
    {
        _log = log;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = true,
        }.ToString();
    }

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        return c;
    }

    /// <summary>Veritabanını oluşturur ve bekleyen şema geçişlerini uygular.</summary>
    public void Initialize()
    {
        using var c = Open();
        Exec(c, "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;");
        var version = Convert.ToInt32(Scalar(c, "PRAGMA user_version;"));
        for (var v = version; v < Migrations.Length; v++)
        {
            using var tx = c.BeginTransaction();
            using (var cmd = c.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = Migrations[v] + $"\nPRAGMA user_version = {v + 1};";
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
            _log.LogInformation("Veritabanı şeması {From} → {To} sürümüne yükseltildi", v, v + 1);
        }
    }

    internal static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    internal static object? Scalar(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    internal static long ToUnix(DateTime t) => new DateTimeOffset(t.ToUniversalTime()).ToUnixTimeSeconds();
    internal static DateTime FromUnix(long s) => DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime;
}
