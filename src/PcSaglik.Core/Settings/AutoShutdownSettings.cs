namespace PcSaglik.Core.Settings;

/// <summary>Boşta kalınca uygulanacak güç işlemi. Hiçbiri zorla (force) yapılmaz.</summary>
public enum PowerAction { Sleep, Hibernate, Shutdown }

/// <summary>
/// Akıllı boşta kalma ve otomatik kapatma. Varsayılan olarak KAPALI ve TEST MODUNDA gelir:
/// kullanıcı açıkça etkinleştirip test modunu kapatmadıkça bilgisayar hiçbir zaman kapatılmaz.
/// </summary>
public sealed class AutoShutdownSettings
{
    public bool Enabled { get; set; } = false;
    /// <summary>Açıkken tüm akış (geri sayım dahil) çalışır ama güç işlemi uygulanmaz; yalnızca günlüğe yazılır.</summary>
    public bool TestMode { get; set; } = true;
    public PowerAction Action { get; set; } = PowerAction.Sleep;

    /// <summary>Bu kadar süre boyunca girdi yoksa ve sistem sakinse işlem başlar.</summary>
    public int IdleMinutes { get; set; } = 30;

    /// <summary>Saat aralığı kuralı: aralık içinde daha kısa bekleme süresi kullanılır (ör. gece).</summary>
    public bool ScheduleEnabled { get; set; } = true;
    public TimeOnly WindowStart { get; set; } = new(1, 0);
    public TimeOnly WindowEnd { get; set; } = new(7, 0);
    public int WindowIdleMinutes { get; set; } = 15;
    /// <summary>Yalnızca saat aralığı içinde çalış (aralık dışında hiç kapatma).</summary>
    public bool OnlyDuringWindow { get; set; } = false;

    /// <summary>Uyarı penceresindeki geri sayım (sn).</summary>
    public int CountdownSeconds { get; set; } = 60;
    /// <summary>"Ertele" düğmesinin süresi (dk).</summary>
    public int SnoozeMinutes { get; set; } = 30;

    // Sistem sakin mi? Değerler son 2 dakikanın ortalamasıyla karşılaştırılır (anlık sıçramalar sayılmaz).
    public double CpuMaxPercent { get; set; } = 15;
    public double DiskMaxMBps { get; set; } = 10;
    public double NetMaxKBps { get; set; } = 250;
    public double GpuMaxPercent { get; set; } = 25;

    // Kapatmayı engelleyen durumlar
    public bool BlockOnAudio { get; set; } = true;
    public bool BlockOnFullscreen { get; set; } = true;
    public bool BlockOnPowerRequests { get; set; } = true;
    public bool BlockOnWindowsUpdate { get; set; } = true;
    /// <summary>Bu uygulamalardan biri açıksa hiçbir işlem yapılmaz (işlem adları, ör. "obs64").</summary>
    public List<string> ExceptionApps { get; set; } = [];

    /// <summary>Tepsi menüsünden "geçici durdur" seçildiyse bu zamana kadar çalışmaz. Yeniden başlatmada korunur.</summary>
    public DateTime? PausedUntil { get; set; }

    public void Normalize()
    {
        IdleMinutes = AppSettings.Clamp(IdleMinutes, 1, 240);
        WindowIdleMinutes = AppSettings.Clamp(WindowIdleMinutes, 1, 240);
        CountdownSeconds = AppSettings.Clamp(CountdownSeconds, 15, 300);
        SnoozeMinutes = AppSettings.Clamp(SnoozeMinutes, 5, 240);
        CpuMaxPercent = AppSettings.Clamp(CpuMaxPercent, 1, 100);
        DiskMaxMBps = AppSettings.Clamp(DiskMaxMBps, 0.1, 2000);
        NetMaxKBps = AppSettings.Clamp(NetMaxKBps, 1, 1_000_000);
        GpuMaxPercent = AppSettings.Clamp(GpuMaxPercent, 1, 100);
        if (!Enum.IsDefined(Action)) Action = PowerAction.Sleep;
        if (OnlyDuringWindow) ScheduleEnabled = true;
        ExceptionApps = (ExceptionApps ?? [])
            .Select(NormalizeProcessName)
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .ToList();
    }

    /// <summary>"C:\...\OBS64.EXE " → "OBS64".</summary>
    public static string NormalizeProcessName(string? name)
    {
        var n = (name ?? "").Trim().Trim('"');
        n = Path.GetFileName(n);
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        return n.Trim();
    }
}
