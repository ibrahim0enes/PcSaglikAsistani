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
/// 0–100 Sağlık Skoru (Aşama 1 ön sürümü: anlık ölçümlere dayanır). 100'den başlar, her sorun için puan düşer.
/// Aşama 3'te geçmiş trendler, SMART ve batarya sağlığı eklenecektir.
/// </summary>
public static class HealthScoreCalculator
{
    public static HealthScore Calculate(SystemSnapshot s, ThresholdSettings t)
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
}
