namespace PcSaglik.Core.Models;

/// <summary>Bir sürücünün doluluk bilgisi.</summary>
public sealed record DriveUsage(string Name, string Label, long TotalBytes, long FreeBytes)
{
    public double UsedPercent => TotalBytes <= 0 ? 0 : 100.0 * (TotalBytes - FreeBytes) / TotalBytes;
}

/// <summary>Ucuz işletim sistemi API'lerinden gelen ölçümler. Okunamayan değer null'dır.</summary>
public sealed record SystemMetrics
{
    public double? CpuPercent { get; init; }
    public double? RamPercent { get; init; }
    public long RamUsedBytes { get; init; }
    public long RamTotalBytes { get; init; }
    public double? GpuPercent { get; init; }
    public double? DiskBytesPerSec { get; init; }
    public double? DiskActivePercent { get; init; }
    public double? NetReceiveBytesPerSec { get; init; }
    public double? NetSendBytesPerSec { get; init; }
    public TimeSpan Uptime { get; init; }
    public IReadOnlyList<DriveUsage> Drives { get; init; } = [];

    public static readonly SystemMetrics Empty = new();
}

public sealed record FanReading(string Name, double Rpm);

/// <summary>Donanım sensörleri. Unavailable* alanları neden "veri yok" gösterildiğini açıklar.</summary>
public sealed record SensorReadings
{
    public double? CpuTemperatureC { get; init; }
    public string? CpuTemperatureSource { get; init; }
    /// <summary>Değer işlemci sensöründen değil ACPI termal bölgesinden geldi; kritik uyarı için yeterince güvenilir değil.</summary>
    public bool CpuTemperatureApproximate { get; init; }
    public double? GpuTemperatureC { get; init; }
    public string? GpuName { get; init; }
    public IReadOnlyList<FanReading> Fans { get; init; } = [];

    /// <summary>Gelişmiş sensörler (CPU sıcaklığı, fan) neden okunamıyor? null = sorun yok.</summary>
    public string? AdvancedUnavailableReason { get; init; }

    public static SensorReadings None(string? reason) => new() { AdvancedUnavailableReason = reason };
}

/// <summary>Kullanıcı etkinliği örneği.</summary>
/// <param name="InputIdle">Son fare/klavye girdisinden bu yana geçen süre.</param>
/// <param name="DoNotDisturb">Tam ekran, oyun, sunum veya toplantı: hatırlatmalar ertelenir.</param>
/// <param name="DoNotDisturbReason">Rahatsız etmeme nedeni: Türkçe anahtar; gösterirken <c>L.T</c> ile çevrilir.</param>
/// <param name="PassiveScreenUse">Girdi olmasa bile ekran kullanılıyor (ör. tam ekran video). Mola sayılmaz.</param>
public sealed record ActivitySample(
    TimeSpan InputIdle,
    bool DoNotDisturb = false,
    string? DoNotDisturbReason = null,
    bool PassiveScreenUse = false);

/// <summary>Tek bir izleme turunun tüm sonuçları.</summary>
public sealed record SystemSnapshot(DateTime Timestamp, SystemMetrics Metrics, SensorReadings Sensors, ActivitySample Activity);
