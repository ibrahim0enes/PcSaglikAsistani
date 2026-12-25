using System.Text.Json;
using System.Text.Json.Serialization;

namespace PcSaglik.Core.Settings;

public enum AppTheme { System, Light, Dark }

/// <summary>
/// Tüm kullanıcı ayarları. Varsayılan değerler burada tanımlıdır ve docs/VARSAYILANLAR.md ile aynı tutulmalıdır.
/// Bozuk veya aralık dışı değerler <see cref="Normalize"/> ile güvenli aralığa çekilir.
/// </summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public GeneralSettings General { get; set; } = new();
    public MonitoringSettings Monitoring { get; set; } = new();
    public ThresholdSettings Thresholds { get; set; } = new();
    public ErgonomicsSettings Ergonomics { get; set; } = new();
    public AutoShutdownSettings AutoShutdown { get; set; } = new();
    public MaintenanceSettings Maintenance { get; set; } = new();
    public UsageSettings Usage { get; set; } = new();
    public JobWatchSettings JobWatch { get; set; } = new();
    public AlertSettings Alerts { get; set; } = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, JsonOptions), JsonOptions)!;

    /// <summary>Eksik alt nesneleri tamamlar ve tüm değerleri güvenli aralıklara çeker.</summary>
    public AppSettings Normalize()
    {
        General ??= new();
        Monitoring ??= new();
        Thresholds ??= new();
        Ergonomics ??= new();
        AutoShutdown ??= new();
        Maintenance ??= new();
        Usage ??= new();
        JobWatch ??= new();
        Alerts ??= new();
        General.Language = Localization.L.Find(General.Language)?.Code ?? Localization.L.Auto;
        Monitoring.Normalize();
        Thresholds.Normalize();
        Ergonomics.Normalize();
        AutoShutdown.Normalize();
        Maintenance.Normalize();
        Usage.Normalize();
        JobWatch.Normalize();
        return this;
    }

    internal static int Clamp(int v, int min, int max) => Math.Clamp(v, min, max);
    internal static double Clamp(double v, double min, double max) => double.IsNaN(v) ? min : Math.Clamp(v, min, max);
}

public sealed class GeneralSettings
{
    /// <summary>Arayüz dili: "auto" (Windows görüntü dili) veya <see cref="Localization.L.Languages"/> içindeki bir kod.</summary>
    public string Language { get; set; } = Localization.L.Auto;
    public AppTheme Theme { get; set; } = AppTheme.System;
    /// <summary>Windows açılışında tepside başlat.</summary>
    public bool StartWithWindows { get; set; } = true;
    /// <summary>
    /// Gelişmiş sensörler (CPU sıcaklığı, fan, SMART). Açıkken uygulama oturum açılışında bir zamanlanmış görevle
    /// yönetici olarak başlar. Varsayılan kapalı: yönetici izni yalnızca kullanıcı isterse kullanılır.
    /// </summary>
    public bool AdvancedSensors { get; set; } = false;
}

public sealed class MonitoringSettings
{
    /// <summary>Pencere açıkken ölçüm aralığı (sn).</summary>
    public int ForegroundIntervalSeconds { get; set; } = 2;
    /// <summary>Uygulama yalnızca tepsideyken ölçüm aralığı (sn).</summary>
    public int BackgroundIntervalSeconds { get; set; } = 5;
    /// <summary>Dakikalık ölçüm özetlerinin saklanacağı gün sayısı.</summary>
    public int MinuteRetentionDays { get; set; } = 7;

    internal void Normalize()
    {
        ForegroundIntervalSeconds = AppSettings.Clamp(ForegroundIntervalSeconds, 1, 30);
        BackgroundIntervalSeconds = AppSettings.Clamp(BackgroundIntervalSeconds, 2, 60);
        MinuteRetentionDays = AppSettings.Clamp(MinuteRetentionDays, 1, 90);
    }
}

/// <summary>İyi / Dikkat / Kritik eşikleri.</summary>
public sealed class ThresholdSettings
{
    public double CpuTempWarningC { get; set; } = 80;
    public double CpuTempCriticalC { get; set; } = 90;
    public double GpuTempWarningC { get; set; } = 80;
    public double GpuTempCriticalC { get; set; } = 90;
    public double CpuLoadWarningPercent { get; set; } = 85;
    public double CpuLoadCriticalPercent { get; set; } = 95;
    public double RamWarningPercent { get; set; } = 80;
    public double RamCriticalPercent { get; set; } = 92;
    public double DiskFullWarningPercent { get; set; } = 85;
    public double DiskFullCriticalPercent { get; set; } = 95;
    public int UptimeWarningDays { get; set; } = 7;

    internal void Normalize()
    {
        CpuTempWarningC = AppSettings.Clamp(CpuTempWarningC, 40, 110);
        CpuTempCriticalC = AppSettings.Clamp(CpuTempCriticalC, CpuTempWarningC, 115);
        GpuTempWarningC = AppSettings.Clamp(GpuTempWarningC, 40, 110);
        GpuTempCriticalC = AppSettings.Clamp(GpuTempCriticalC, GpuTempWarningC, 115);
        CpuLoadWarningPercent = AppSettings.Clamp(CpuLoadWarningPercent, 10, 100);
        CpuLoadCriticalPercent = AppSettings.Clamp(CpuLoadCriticalPercent, CpuLoadWarningPercent, 100);
        RamWarningPercent = AppSettings.Clamp(RamWarningPercent, 10, 100);
        RamCriticalPercent = AppSettings.Clamp(RamCriticalPercent, RamWarningPercent, 100);
        DiskFullWarningPercent = AppSettings.Clamp(DiskFullWarningPercent, 10, 100);
        DiskFullCriticalPercent = AppSettings.Clamp(DiskFullCriticalPercent, DiskFullWarningPercent, 100);
        UptimeWarningDays = AppSettings.Clamp(UptimeWarningDays, 1, 90);
    }
}

/// <summary>Sağlıklı kullanım (ergonomi) hatırlatmaları.</summary>
public sealed class ErgonomicsSettings
{
    public bool Enabled { get; set; } = true;

    public bool EyeEnabled { get; set; } = true;
    /// <summary>20-20-20 kuralı: her 20 dakikada 20 saniye boyunca 6 metre (20 feet) uzağa bak.</summary>
    public int EyeIntervalMinutes { get; set; } = 20;

    public bool PostureEnabled { get; set; } = true;
    public int PostureIntervalMinutes { get; set; } = 40;

    public bool BreakEnabled { get; set; } = true;
    public int BreakIntervalMinutes { get; set; } = 50;
    /// <summary>"Mola ver" ile başlatılan molanın süresi.</summary>
    public int BreakDurationMinutes { get; set; } = 5;

    public bool WaterEnabled { get; set; } = true;
    public int WaterIntervalMinutes { get; set; } = 60;

    /// <summary>Bu süre boyunca girdi yoksa mola sayılır ve sayaçlar sıfırlanır.</summary>
    public int BreakIdleThresholdMinutes { get; set; } = 5;
    public int SnoozeMinutes { get; set; } = 10;
    /// <summary>İki hatırlatma arasında en az bu kadar süre olur (bildirim yağmurunu önler).</summary>
    public int MinGapBetweenRemindersMinutes { get; set; } = 3;

    public bool LongUseEnabled { get; set; } = true;
    /// <summary>Kesintisiz kullanım kademeleri (saat).</summary>
    public List<double> LongUseTiersHours { get; set; } = [2, 4, 6];

    public bool NightEnabled { get; set; } = true;
    public TimeOnly NightStart { get; set; } = new(23, 30);
    public TimeOnly NightEnd { get; set; } = new(5, 0);
    public int NightRepeatMinutes { get; set; } = 60;

    /// <summary>Tam ekran, oyun, sunum ve toplantı sırasında hatırlatmaları ertele.</summary>
    public bool RespectDoNotDisturb { get; set; } = true;

    /// <summary>"Hatırlatmaları sustur" seçildiyse bu zamana kadar hatırlatma gösterilmez. Yeniden başlatmada korunur.</summary>
    public DateTime? MutedUntil { get; set; }

    /// <summary>En uzun seçenek ertesi sabahtır; daha ilerisi bozuk kayıt veya değişmiş saat demektir ve yok sayılır.</summary>
    public bool IsMuted(DateTime now) => MutedUntil is { } m && now < m && m - now <= TimeSpan.FromDays(2);

    internal void Normalize()
    {
        EyeIntervalMinutes = AppSettings.Clamp(EyeIntervalMinutes, 1, 240);
        PostureIntervalMinutes = AppSettings.Clamp(PostureIntervalMinutes, 1, 240);
        BreakIntervalMinutes = AppSettings.Clamp(BreakIntervalMinutes, 1, 480);
        BreakDurationMinutes = AppSettings.Clamp(BreakDurationMinutes, 1, 60);
        WaterIntervalMinutes = AppSettings.Clamp(WaterIntervalMinutes, 1, 480);
        BreakIdleThresholdMinutes = AppSettings.Clamp(BreakIdleThresholdMinutes, 1, 60);
        SnoozeMinutes = AppSettings.Clamp(SnoozeMinutes, 1, 120);
        MinGapBetweenRemindersMinutes = AppSettings.Clamp(MinGapBetweenRemindersMinutes, 0, 60);
        NightRepeatMinutes = AppSettings.Clamp(NightRepeatMinutes, 5, 480);
        LongUseTiersHours = (LongUseTiersHours ?? [])
            .Where(h => h > 0 && h <= 24).Distinct().Order().Take(6).ToList();
        if (LongUseTiersHours.Count == 0) LongUseTiersHours = [2, 4, 6];
    }
}
