namespace PcSaglik.Core.Analysis;

/// <summary>
/// Aynı adlı işlemlerin toplamı (ör. tüm chrome.exe işlemleri). Görev Yöneticisi'ndeki gibi CPU, tüm çekirdeklerin yüzdesidir.
/// </summary>
/// <param name="Name">İşlem adı (.exe olmadan).</param>
/// <param name="Count">Bu adla çalışan işlem sayısı.</param>
/// <param name="CpuPercent">Son örnek aralığındaki ortalama CPU (%; tüm çekirdekler = 100).</param>
/// <param name="MemoryBytes">Özel çalışma kümesi (Görev Yöneticisi'nin "Bellek" sütunu).</param>
/// <param name="IoBytesPerSec">Okuma + yazma (disk ve diğer G/Ç) bayt/sn.</param>
/// <param name="GpuPercent">3D motor kullanımı (%), bilinmiyorsa 0.</param>
public sealed record ProcessUsage(string Name, int Count, double CpuPercent, long MemoryBytes, double IoBytesPerSec, double GpuPercent);

public enum DiskMediaKind { Unknown, Hdd, Ssd }

public enum DiskHealth { Unknown, Healthy, Warning, Unhealthy }

/// <summary>Fiziksel disk ve Windows'un bildirdiği sağlık durumu. Aşınma/sıcaklık yalnızca yönetici modunda okunabilir.</summary>
public sealed record PhysicalDiskInfo(
    string Name, DiskMediaKind Media, string Bus, DiskHealth Health, long SizeBytes,
    double? WearPercent = null, double? TemperatureC = null, long? PowerOnHours = null);

/// <summary>Pil kapasitesi (mWh). Sağlık = tam şarj kapasitesi / tasarım kapasitesi.</summary>
public sealed record BatteryInfo(long DesignCapacityMWh, long FullChargeCapacityMWh, int? CycleCount, int? ChargePercent, bool? OnAcPower)
{
    public double? HealthPercent => DesignCapacityMWh > 0 && FullChargeCapacityMWh > 0
        ? Math.Min(100, 100.0 * FullChargeCapacityMWh / DesignCapacityMWh)
        : null;
}

/// <summary>Windows ile başlayan bir uygulama (yalnızca okunur; uygulama bunları değiştirmez).</summary>
public sealed record StartupItem(string Name, string Command, string Location, bool Enabled);

/// <summary>Windows Update bilgisi. Okunamazsa <see cref="Error"/> doludur.</summary>
/// <param name="LastQualityUpdate">Son başarılı güncelleme (Defender tanım güncellemeleri hariç).</param>
/// <param name="RebootRequired">Kurulan bir güncelleme yeniden başlatma bekliyor.</param>
public sealed record UpdateInfo(DateTime? LastQualityUpdate, string? LastQualityTitle, bool RebootRequired, string? Error = null);

public sealed record DriverInfo(string Device, string Version, DateTime? Date);

/// <summary>Güvenle temizlenebilecek alanın tahmini.</summary>
/// <param name="TempBytes">Kullanıcı geçici klasöründe, <paramref name="MinAgeDays"/> günden eski dosyalar.</param>
public sealed record CleanupEstimate(long TempBytes, int TempFiles, long RecycleBinBytes, long RecycleBinItems, int MinAgeDays, string? TempSkippedReason = null);

/// <summary>Dakikalık özetlerden sıcaklık ve yük geçmişi. Veri yoksa alanlar null'dır.</summary>
/// <param name="CpuHotMinutes7d">Son 7 günde CPU sıcaklığının dikkat eşiğini aştığı dakika sayısı.</param>
/// <param name="GpuHotMinutes7d">Son 7 günde GPU sıcaklığının dikkat eşiğini aştığı dakika sayısı.</param>
public sealed record TemperatureHistory(
    double? CpuAvg24h, double? CpuMax24h, double? CpuMax7d, int CpuHotMinutes7d,
    double? GpuAvg24h, double? GpuMax7d, int GpuHotMinutes7d,
    double? CpuLoadAvg24h, double? RamAvg24h, double? RamAvg7d, int MinutesWithData7d)
{
    public static readonly TemperatureHistory Empty = new(null, null, null, 0, null, null, 0, null, null, null, 0);
}

/// <summary>
/// Yavaş değişen sistem bilgileri. Periyodik bir taramayla toplanır (açılıştan kısa süre sonra ve birkaç saatte bir).
/// Her alan bağımsızdır: biri okunamazsa diğerleri yine kullanılır ("veri yok", çökme yok).
/// </summary>
public sealed record SystemFacts
{
    public DateTime CollectedAt { get; init; }
    public IReadOnlyList<PhysicalDiskInfo>? Disks { get; init; }
    public string? DisksError { get; init; }
    /// <summary>null + <see cref="HasBattery"/> false = masaüstü (pil yok).</summary>
    public BatteryInfo? Battery { get; init; }
    public bool HasBattery { get; init; }
    public string? BatteryError { get; init; }
    public IReadOnlyList<StartupItem>? Startup { get; init; }
    public UpdateInfo? Updates { get; init; }
    public IReadOnlyList<DriverInfo>? GpuDrivers { get; init; }
    public CleanupEstimate? Cleanup { get; init; }
    public TemperatureHistory? History { get; init; }

    public static readonly SystemFacts Empty = new();
}
