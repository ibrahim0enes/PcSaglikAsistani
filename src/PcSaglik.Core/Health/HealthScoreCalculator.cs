using PcSaglik.Core.Analysis;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Health;

/// <summary>Skor dökümündeki bir kalem: neden puan düştü (veya düşmedi) ve ne yapılabilir.</summary>
public sealed record ScoreItem(string Title, StatusLevel Level, int Penalty, string Reason, string? Advice);

public sealed record HealthScore(int Value, StatusLevel Level, IReadOnlyList<ScoreItem> Items)
{
    /// <summary>Puan düşüren kalemler, en etkiliden başlayarak.</summary>
    public IEnumerable<ScoreItem> Problems => Items.Where(i => i.Penalty > 0).OrderByDescending(i => i.Penalty);
}

/// <summary>
/// 0–100 Sağlık Skoru. 100'den başlar, her sorun için puan düşer. Anlık ölçümler (sıcaklık, RAM, disk doluluğu,
/// çalışma süresi) ile periyodik taramadan gelen yavaş değişen bilgiler (disk sağlığı, pil, güncellemeler,
/// 7 günlük sıcaklık geçmişi) birlikte değerlendirilir. Veri olmayan kalem puan düşürmez, "veri yok" olarak görünür.
/// </summary>
public static class HealthScoreCalculator
{
    public static HealthScore Calculate(SystemSnapshot s, ThresholdSettings t, SystemFacts? facts = null, MaintenanceSettings? ms = null)
    {
        var items = new List<ScoreItem>
        {
            Temperature("CPU sıcaklığı", s.Sensors.CpuTemperatureC, t.CpuTempWarningC, t.CpuTempCriticalC, 10, 25,
                s.Sensors.AdvancedUnavailableReason,
                "Fan ve hava kanallarındaki tozu temizleyin; dizüstüyse sert ve düz bir zeminde kullanın. Sürekli yüksekse termal macun yenilenmesi gerekebilir."),
            Temperature("GPU sıcaklığı", s.Sensors.GpuTemperatureC, t.GpuTempWarningC, t.GpuTempCriticalC, 8, 20,
                "GPU sıcaklık sensörü okunamadı",
                "Kasa hava akışını ve ekran kartı fanlarını kontrol edin; oyun sırasında kare hızı sınırı koymak ısıyı azaltır."),
            Ram(s.Metrics, t),
            Disk(s.Metrics, t),
            Uptime(s.Metrics, t),
        };
        if (facts is not null)
        {
            ms ??= new MaintenanceSettings();
            items.Add(DiskHealthItem(facts));
            if (TemperatureHistoryItem(facts.History, t, ms) is { } th) items.Add(th);
            items.Add(UpdatesItem(facts.Updates, ms, s.Timestamp));
            if (facts.HasBattery) items.Add(BatteryItem(facts, ms));
        }

        var score = Math.Clamp(100 - items.Sum(i => i.Penalty), 0, 100);
        var level = score >= 80 ? StatusLevel.Good : score >= 60 ? StatusLevel.Warning : StatusLevel.Critical;
        return new HealthScore(score, level, items);
    }

    private static ScoreItem Temperature(string title, double? value, double warn, double crit, int warnPenalty, int critPenalty,
        string? unavailableReason, string advice)
    {
        var level = StatusEvaluator.Evaluate(value, warn, crit);
        return level switch
        {
            StatusLevel.Unknown => new(title, level, 0, unavailableReason ?? "Sensör okunamadı", null),
            StatusLevel.Critical => new(title, level, critPenalty, $"{value:0} °C — kritik eşik {crit:0} °C aşıldı", advice),
            StatusLevel.Warning => new(title, level, warnPenalty, $"{value:0} °C — dikkat eşiği {warn:0} °C aşıldı", advice),
            _ => new(title, level, 0, $"{value:0} °C — normal aralıkta", null),
        };
    }

    private static ScoreItem Ram(SystemMetrics m, ThresholdSettings t)
    {
        const string title = "Bellek (RAM)";
        var level = StatusEvaluator.Evaluate(m.RamPercent, t.RamWarningPercent, t.RamCriticalPercent);
        const string advice = "Kullanmadığınız uygulama ve tarayıcı sekmelerini kapatın. Sürekli yüksekse en çok bellek kullanan işlemleri Sistem Sağlığı ekranından inceleyin.";
        return level switch
        {
            StatusLevel.Unknown => new(title, level, 0, "Bellek bilgisi okunamadı", null),
            StatusLevel.Critical => new(title, level, 15, $"%{m.RamPercent:0} dolu — sistem yavaşlayabilir, disk takas alanı kullanılıyor olabilir", advice),
            StatusLevel.Warning => new(title, level, 8, $"%{m.RamPercent:0} dolu", advice),
            _ => new(title, level, 0, $"%{m.RamPercent:0} dolu — yeterli boş bellek var", null),
        };
    }

    private static ScoreItem Disk(SystemMetrics m, ThresholdSettings t)
    {
        const string title = "Disk doluluğu";
        if (m.Drives.Count == 0) return new(title, StatusLevel.Unknown, 0, "Disk bilgisi okunamadı", null);
        var worst = m.Drives.MaxBy(d => d.UsedPercent)!;
        var level = StatusEvaluator.Evaluate(worst.UsedPercent, t.DiskFullWarningPercent, t.DiskFullCriticalPercent);
        var free = Format.Bytes(worst.FreeBytes);
        const string advice = "Geçici dosyaları ve Geri Dönüşüm Kutusu'nu temizleyin, büyük ve kullanılmayan dosyaları taşıyın. Windows'un sorunsuz çalışması için %10–15 boş alan önerilir.";
        return level switch
        {
            StatusLevel.Critical => new(title, level, 20, $"{worst.Name} %{worst.UsedPercent:0} dolu, yalnızca {free} boş", advice),
            StatusLevel.Warning => new(title, level, 8, $"{worst.Name} %{worst.UsedPercent:0} dolu ({free} boş)", advice),
            _ => new(title, level, 0, $"En dolu sürücü {worst.Name}: %{worst.UsedPercent:0}", null),
        };
    }

    private static ScoreItem Uptime(SystemMetrics m, ThresholdSettings t)
    {
        const string title = "Çalışma süresi";
        var days = m.Uptime.TotalDays;
        if (days >= t.UptimeWarningDays)
            return new(title, StatusLevel.Warning, 5, $"Bilgisayar {Format.Duration(m.Uptime)} süredir yeniden başlatılmadı",
                "Yeniden başlatmak bekleyen güncellemeleri tamamlar ve bellekte biriken sızıntıları temizler. (Not: 'Kapat' komutu hızlı başlangıç nedeniyle bu süreyi sıfırlamayabilir.)");
        return new(title, StatusLevel.Good, 0, $"{Format.Duration(m.Uptime)}", null);
    }

    private static ScoreItem DiskHealthItem(SystemFacts f)
    {
        const string title = "Disk sağlığı";
        if (f.Disks is not { Count: > 0 } disks)
            return new(title, StatusLevel.Unknown, 0, f.DisksError ?? "Disk sağlık bilgisi henüz okunmadı", null);
        const string advice = "Önemli dosyalarınızı hemen yedekleyin ve diski değiştirmeyi planlayın. Ayrıntılar Bakım ekranında.";
        var bad = disks.Where(d => d.Health == DiskHealth.Unhealthy).ToList();
        if (bad.Count > 0) return new(title, StatusLevel.Critical, 25, $"{string.Join(", ", bad.Select(d => d.Name))}: Windows 'sağlıksız' bildiriyor", advice);
        var warn = disks.Where(d => d.Health == DiskHealth.Warning).ToList();
        if (warn.Count > 0) return new(title, StatusLevel.Warning, 10, $"{string.Join(", ", warn.Select(d => d.Name))}: Windows uyarı bildiriyor", advice);
        if (disks.All(d => d.Health == DiskHealth.Unknown)) return new(title, StatusLevel.Unknown, 0, "Diskler sağlık bilgisi paylaşmıyor", null);
        return new(title, StatusLevel.Good, 0, disks.Count == 1 ? "Disk sağlıklı" : $"{disks.Count} diskin hepsi sağlıklı", null);
    }

    private static ScoreItem? TemperatureHistoryItem(TemperatureHistory? h, ThresholdSettings t, MaintenanceSettings ms)
    {
        if (h is null || h.MinutesWithData7d == 0 || (h.CpuMax7d is null && h.GpuMax7d is null)) return null;
        const string title = "Sıcaklık geçmişi (7 gün)";
        const string advice = "Hava deliklerini temizleyin ve sert zeminde kullanın. Ayrıntılar Bakım ekranında.";
        var hot = Math.Max(h.CpuHotMinutes7d, h.GpuHotMinutes7d);
        var critical = h.CpuMax7d >= t.CpuTempCriticalC || h.GpuMax7d >= t.GpuTempCriticalC;
        if (critical) return new(title, StatusLevel.Critical, 8, $"Kritik sıcaklığa ulaşıldı ({hot} dk dikkat eşiği üzerinde)", advice);
        if (hot >= ms.HotMinutesSuggest) return new(title, StatusLevel.Warning, 5, $"{hot} dk dikkat eşiği üzerinde", advice);
        return new(title, StatusLevel.Good, 0, hot == 0 ? "Dikkat eşiği hiç aşılmadı" : $"Yalnızca {hot} dk eşik üzerinde", null);
    }

    private static ScoreItem UpdatesItem(UpdateInfo? u, MaintenanceSettings ms, DateTime now)
    {
        const string title = "Windows güncellemeleri";
        if (u is null) return new(title, StatusLevel.Unknown, 0, "Güncelleme bilgisi henüz okunmadı", null);
        if (u.Error is not null) return new(title, StatusLevel.Unknown, 0, u.Error, null);
        if (u.RebootRequired)
            return new(title, StatusLevel.Warning, 5, "Kurulan bir güncelleme yeniden başlatma bekliyor", "Çalışmanızı kaydedip yeniden başlatın.");
        if (u.LastQualityUpdate is not { } last) return new(title, StatusLevel.Unknown, 0, "Güncelleme geçmişi boş", null);
        var days = (int)(now - last).TotalDays;
        if (days >= ms.UpdateSuggestDays)
            return new(title, StatusLevel.Warning, 5, $"Son güncelleme {days} gün önce", "Ayarlar → Windows Update → Güncelleştirmeleri denetle.");
        return new(title, StatusLevel.Good, 0, days <= 0 ? "Son güncelleme bugün" : $"Son güncelleme {days} gün önce", null);
    }

    private static ScoreItem BatteryItem(SystemFacts f, MaintenanceSettings ms)
    {
        const string title = "Pil sağlığı";
        if (f.Battery?.HealthPercent is not { } h) return new(title, StatusLevel.Unknown, 0, f.BatteryError ?? "Pil kapasitesi okunamadı", null);
        const string advice = "Prizde kullanıyorsanız üreticinin şarj sınırlama özelliğini açın. Ayrıntılar Bakım ekranında.";
        if (h < ms.BatteryCriticalPercent) return new(title, StatusLevel.Critical, 8, $"Tasarım kapasitesinin %{h:0}'i", advice);
        if (h < ms.BatteryWarningPercent) return new(title, StatusLevel.Warning, 3, $"Tasarım kapasitesinin %{h:0}'i", advice);
        return new(title, StatusLevel.Good, 0, $"Tasarım kapasitesinin %{h:0}'i", null);
    }
}
