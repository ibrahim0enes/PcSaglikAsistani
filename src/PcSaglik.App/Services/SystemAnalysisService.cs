using PcSaglik.Core.Localization;

using Microsoft.Extensions.Logging;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Models;
using PcSaglik.Data;
using PcSaglik.Platform.Analysis;

namespace PcSaglik.App.Services;

/// <summary>
/// Yavaş değişen sistem bilgilerini (disk sağlığı, pil, güncellemeler, başlangıç uygulamaları, temizlenebilir alan,
/// sıcaklık geçmişi) arka planda toplar ve bakım önerilerini üretir. Açılıştan 1 dk sonra ve 6 saatte bir tarar;
/// pahalı okumalar (pil raporu, güncelleme geçmişi, sürücüler) 12 saatte bir yenilenir. Bakım ekranından elle de taranabilir.
/// Temizlik işlemleri yalnızca kullanıcı onayından sonra çağrılır ve "ne zaman, ne kadar" bilgisiyle kaydedilir.
/// </summary>
public sealed class SystemAnalysisService : IDisposable
{
    private static readonly TimeSpan FirstScanDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ScanInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan SlowFactsInterval = TimeSpan.FromHours(12);

    private readonly SystemFactsCollector _collector;
    private readonly CleanupService _cleanup;
    private readonly HistoryRepository? _history;
    private readonly MonitoringService _monitor;
    private readonly SettingsService _settings;
    private readonly ILogger<SystemAnalysisService> _log;
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private Timer? _timer;
    private DateTime _slowFactsAt = DateTime.MinValue;
    private volatile bool _scanning;

    public SystemAnalysisService(SystemFactsCollector collector, CleanupService cleanup, HistoryRepository? history,
        MonitoringService monitor, SettingsService settings, ILogger<SystemAnalysisService> log)
    {
        _collector = collector;
        _cleanup = cleanup;
        _history = history;
        _monitor = monitor;
        _settings = settings;
        _log = log;
    }

    public SystemFacts Facts { get; private set; } = SystemFacts.Empty;
    public DateTime? LastScan { get; private set; }
    public bool IsScanning => _scanning;

    /// <summary>Tarama başladığında, bittiğinde veya bir temizlik yapıldığında (arka plan iş parçacığından).</summary>
    public event Action? Changed;

    public void Start() =>
        _timer = new Timer(_ => _ = ScanAsync(force: false), null, FirstScanDelay, ScanInterval);

    /// <summary>Güncel ölçümler + son tarama ile önerileri üretir (ucuz, saf hesaplama).</summary>
    public IReadOnlyList<Recommendation> GetRecommendations()
    {
        var s = _settings.Current;
        return MaintenanceAdvisor.Advise(_monitor.Latest, Facts, s.Thresholds, s.Maintenance, DateTime.Now);
    }

    public IReadOnlyList<MaintenanceEventRecord> RecentEvents(int limit)
    {
        try { return _history?.RecentMaintenanceEvents(limit) ?? []; }
        catch (Exception ex) { _log.LogWarning(ex, "Bakım olayları okunamadı"); return []; }
    }

    public async Task ScanAsync(bool force)
    {
        if (!await _scanGate.WaitAsync(0).ConfigureAwait(false)) return; // zaten taranıyor
        _scanning = true;
        Changed?.Invoke();
        try
        {
            var facts = await Task.Run(() => Collect(force)).ConfigureAwait(false);
            Facts = facts;
            LastScan = facts.CollectedAt;
            _monitor.Facts = facts;
            _log.LogInformation("Sistem taraması bitti: {Disks} disk, pil {Battery}, {Startup} başlangıç uygulaması, temizlenebilir {Temp} + çöp {Bin}, son güncelleme {Update}",
                facts.Disks?.Count, facts.Battery?.HealthPercent is { } h ? $"%{h:0}" : facts.HasBattery ? "okunamadı" : "yok",
                facts.Startup?.Count(i => i.Enabled), Format.Bytes(facts.Cleanup?.TempBytes ?? 0), Format.Bytes(facts.Cleanup?.RecycleBinBytes ?? 0),
                facts.Updates?.LastQualityUpdate?.ToString("dd.MM.yyyy") ?? facts.Updates?.Error ?? "?");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Sistem taraması başarısız");
        }
        finally
        {
            _scanning = false;
            _scanGate.Release();
            Changed?.Invoke();
            ReleaseScanMemory();
            var gc = GC.GetGCMemoryInfo();
            using var proc = System.Diagnostics.Process.GetCurrentProcess();
            _log.LogDebug("Tarama sonrası bellek: özel {Private} MB, GC yığını {Heap} MB, GC ayrılmış {Committed} MB",
                proc.PrivateMemorySize64 >> 20, gc.HeapSizeBytes >> 20, gc.TotalCommittedBytes >> 20);
        }
    }

    /// <summary>
    /// Tarama on binlerce dosya bilgisi ve WMI/COM nesnesi oluşturur. Bunlar artık gereksiz: arka plan bellek hedefi
    /// (&lt;100 MB) için çöp toplayıcıyı bir kez sıkıştırarak çalıştır ve boş bölgeleri sisteme geri ver. Tarama birkaç saatte bir olduğundan maliyeti önemsizdir.
    /// </summary>
    private static void ReleaseScanMemory()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers(); // WMI/COM sarmalayıcıları sonlandırıcılarla serbest kalır
        // Aggressive: boşalan bellek bölgelerini de işletim sistemine geri verir (normal toplama onları ileride kullanmak üzere tutar).
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private SystemFacts Collect(bool force)
    {
        var previousPriority = Thread.CurrentThread.Priority;
        Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; // kullanıcının işini yavaşlatma
        try
        {
            var now = DateTime.Now;
            var prev = Facts;
            var slow = force || now - _slowFactsAt >= SlowFactsInterval || prev.CollectedAt == default;
            var s = _settings.Current;

            var (disks, disksError) = _collector.ReadDisks();
            var startup = _collector.ReadStartup();
            var cleanup = Safe(() => _cleanup.Estimate(s.Maintenance.TempMinAgeDays), "temizlik tahmini");
            var history = _history is null ? null : Safe(() => _history.GetTemperatureHistory(now, s.Thresholds.CpuTempWarningC, s.Thresholds.GpuTempWarningC), "sıcaklık geçmişi");

            BatteryInfo? battery = prev.Battery;
            var hasBattery = prev.HasBattery;
            var batteryError = prev.BatteryError;
            var updates = prev.Updates;
            var drivers = prev.GpuDrivers;
            if (slow)
            {
                (battery, hasBattery, batteryError) = _collector.ReadBattery();
                updates = _collector.ReadUpdates();
                drivers = _collector.ReadGpuDrivers();
                _slowFactsAt = now;
            }

            return new SystemFacts
            {
                CollectedAt = now,
                Disks = disks,
                DisksError = disksError,
                Battery = battery,
                HasBattery = hasBattery,
                BatteryError = batteryError,
                Startup = startup,
                Updates = updates,
                GpuDrivers = drivers,
                Cleanup = cleanup,
                History = history,
            };
        }
        finally
        {
            Thread.CurrentThread.Priority = previousPriority;
        }
    }

    private T? Safe<T>(Func<T> f, string what) where T : class
    {
        try { return f(); }
        catch (Exception ex) { _log.LogWarning(ex, "Okunamadı: {What}", what); return null; }
    }

    /// <summary>Kullanıcı onayından sonra: geçici klasördeki eski dosyaları siler.</summary>
    public async Task<CleanupResult> CleanTempAsync()
    {
        var days = _settings.Current.Maintenance.TempMinAgeDays;
        var result = await Task.Run(() =>
        {
            try { return _cleanup.CleanTemp(days); }
            catch (Exception ex)
            {
                _log.LogError(ex, "Geçici dosya temizliği başarısız");
                return new CleanupResult(0, 0, 0, 0, L.T("Temizlik sırasında beklenmeyen bir hata oluştu."));
            }
        }).ConfigureAwait(false);
        Record(MaintenanceActionKind.CleanTemp, result,
            L.F($"{days} günden eski dosyalar; {result.SkippedFiles} dosya kullanımda/korumalı olduğu için atlandı; {result.DeletedFolders} boş klasör silindi"));
        await RefreshCleanupAsync().ConfigureAwait(false);
        return result;
    }

    /// <summary>Kullanıcı onayından sonra: Geri Dönüşüm Kutusu'nu boşaltır.</summary>
    public async Task<CleanupResult> EmptyRecycleBinAsync()
    {
        var result = await Task.Run(() =>
        {
            try { return _cleanup.EmptyRecycleBin(); }
            catch (Exception ex)
            {
                _log.LogError(ex, "Geri Dönüşüm Kutusu boşaltılamadı");
                return new CleanupResult(0, 0, 0, 0, L.T("Geri Dönüşüm Kutusu boşaltılamadı."));
            }
        }).ConfigureAwait(false);
        Record(MaintenanceActionKind.EmptyRecycleBin, result, null);
        await RefreshCleanupAsync().ConfigureAwait(false);
        return result;
    }

    private void Record(MaintenanceActionKind action, CleanupResult r, string? detail)
    {
        try { _history?.AddMaintenanceEvent(DateTime.Now, action, r.DeletedFiles, r.FreedBytes, r.Error ?? detail); }
        catch (Exception ex) { _log.LogWarning(ex, "Bakım olayı kaydedilemedi"); }
    }

    private async Task RefreshCleanupAsync()
    {
        var days = _settings.Current.Maintenance.TempMinAgeDays;
        var estimate = await Task.Run(() => Safe(() => _cleanup.Estimate(days), "temizlik tahmini")).ConfigureAwait(false);
        if (estimate is not null)
        {
            Facts = Facts with { Cleanup = estimate };
            _monitor.Facts = Facts;
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
