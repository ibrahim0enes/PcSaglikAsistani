using System.Text;
using PcSaglik.Core.Health;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Analysis;

/// <summary>
/// Her canlı değer için "NEDEN?" açıklaması: değer ne anlama geliyor, şu an neden bu seviyede, kim kullanıyor,
/// ne yapılabilir. Saf fonksiyon; işlem listesi yoksa (henüz ölçülmediyse) genel açıklama verir.
/// </summary>
public static class MetricExplainer
{
    public const string Cpu = "cpu", Ram = "ram", Gpu = "gpu", CpuTemp = "cpuTemp", GpuTemp = "gpuTemp",
        Disk = "disk", Net = "net", Uptime = "uptime";

    public static IReadOnlyDictionary<string, string> ExplainAll(
        SystemSnapshot s, ThresholdSettings t, IReadOnlyList<ProcessUsage>? processes, TemperatureHistory? history = null)
    {
        var m = s.Metrics;
        return new Dictionary<string, string>
        {
            [Cpu] = ExplainCpu(m.CpuPercent, t, processes),
            [Ram] = ExplainRam(m, t, processes),
            [Gpu] = ExplainGpu(m.GpuPercent, processes),
            [CpuTemp] = ExplainCpuTemp(s, t, history),
            [GpuTemp] = ExplainGpuTemp(s, t, history),
            [Disk] = ExplainDisk(m, processes),
            [Net] = ExplainNet(m),
            [Uptime] = ExplainUptime(m.Uptime, t),
        };
    }

    public static string ExplainCpu(double? cpu, ThresholdSettings t, IReadOnlyList<ProcessUsage>? processes)
    {
        if (cpu is not { } v) return L.T("Veri yok: işlemci kullanımı okunamadı. Bu nadirdir; uygulamayı yeniden başlatmayı deneyin.");
        var sb = new StringBuilder(L.T("İşlemcinin ne kadar meşgul olduğunu gösterir (tüm çekirdekler = %100). "));
        var level = StatusEvaluator.Evaluate(v, t.CpuLoadWarningPercent, t.CpuLoadCriticalPercent);
        sb.Append(level switch
        {
            StatusLevel.Critical => L.F($"Şu an %{v:0}: işlemci neredeyse tamamen dolu, bilgisayar yavaşlayabilir ve ısınabilir."),
            StatusLevel.Warning => L.F($"Şu an %{v:0}: yoğun. Oyun, derleme veya video işleme sırasında normaldir; boştayken sürekli böyleyse bir işlem takılmış olabilir."),
            _ => v < 10 ? L.F($"Şu an %{v:0}: işlemci rahat.") : L.F($"Şu an %{v:0}: normal aralıkta."),
        });
        AppendTop(sb, processes, p => p.CpuPercent, p => L.F($"%{p.CpuPercent:0.#}"), 0.5, L.T("En çok işlemci kullananlar"));
        if (level >= StatusLevel.Warning)
            sb.Append(L.T("\nNe yapılabilir: tanıdığınız ve şu an kullanmadığınız uygulamayı kapatın. Windows işlemlerini (Defender, güncelleme) kapatmayın; işleri bitince düşer."));
        return sb.ToString();
    }

    public static string ExplainRam(SystemMetrics m, ThresholdSettings t, IReadOnlyList<ProcessUsage>? processes)
    {
        if (m.RamPercent is not { } v) return L.T("Veri yok: bellek bilgisi okunamadı.");
        var sb = new StringBuilder(L.T("Açık uygulamaların kullandığı bellek (RAM). "));
        var free = Format.Bytes(Math.Max(0, m.RamTotalBytes - m.RamUsedBytes));
        var level = StatusEvaluator.Evaluate(v, t.RamWarningPercent, t.RamCriticalPercent);
        sb.Append(level switch
        {
            StatusLevel.Critical => L.F($"Şu an %{v:0} dolu, yalnızca {free} boş: Windows diske takas yapıyor olabilir, bu da her şeyi yavaşlatır."),
            StatusLevel.Warning => L.F($"Şu an %{v:0} dolu ({free} boş). Yeni uygulama açınca yavaşlama başlayabilir."),
            _ => L.F($"Şu an %{v:0} dolu ({free} boş): yeterli. Windows boş belleği önbellek olarak da kullanır; biraz dolu olması kötü değildir."),
        });
        AppendTop(sb, processes, p => p.MemoryBytes, p => Format.Bytes(p.MemoryBytes), 50 * 1024 * 1024, L.T("En çok bellek kullananlar"));
        if (level >= StatusLevel.Warning)
            sb.Append(L.T("\nNe yapılabilir: kullanmadığınız uygulama ve tarayıcı sekmelerini kapatın. Sorun sık yaşanıyorsa RAM yükseltmesi düşünülebilir."));
        return sb.ToString();
    }

    public static string ExplainGpu(double? gpu, IReadOnlyList<ProcessUsage>? processes)
    {
        if (gpu is not { } v) return L.T("Veri yok: ekran kartı kullanımı okunamadı (eski sürücü olabilir). Ekran kartı sürücüsünü güncelleyin.");
        var sb = new StringBuilder(L.T("Ekran kartının 3D motorunun ne kadar meşgul olduğu (Görev Yöneticisi'ndeki '3D' ile aynı). "));
        sb.Append(v >= 80 ? L.F($"Şu an %{v:0}: oyun, video düzenleme veya yapay zekâ işi için normal.") :
            v >= 30 ? L.F($"Şu an %{v:0}: orta düzey grafik işi.") : L.F($"Şu an %{v:0}: ekran kartı rahat."));
        AppendTop(sb, processes, p => p.GpuPercent, p => L.F($"%{p.GpuPercent:0}"), 1, L.T("En çok ekran kartı kullananlar"));
        return sb.ToString();
    }

    public static string ExplainCpuTemp(SystemSnapshot s, ThresholdSettings t, TemperatureHistory? h)
    {
        var temp = s.Sensors.CpuTemperatureC;
        if (temp is not { } c)
            return L.T("Veri yok: ") + (s.Sensors.AdvancedUnavailableReason ?? L.T("CPU sıcaklık sensörü okunamadı")) +
                   L.T(". Windows, işlemci sıcaklığını yönetici izni olmadan paylaşmaz. Ayarlar → Gelişmiş sensörler ile açabilirsiniz.");
        var sb = new StringBuilder();
        sb.Append(TemperatureVsLoad(L.T("İşlemci"), c, s.Metrics.CpuPercent, t.CpuTempWarningC, t.CpuTempCriticalC));
        if (h is { CpuMax7d: { } max7 })
            sb.Append(L.F($"\nSon 7 gün: en yüksek {max7:0} °C") + (h.CpuHotMinutes7d > 0 ? L.F($", {h.CpuHotMinutes7d} dk boyunca {t.CpuTempWarningC:0} °C üzerinde.") : L.T("; dikkat eşiği hiç aşılmadı.")));
        return sb.ToString();
    }

    public static string ExplainGpuTemp(SystemSnapshot s, ThresholdSettings t, TemperatureHistory? h)
    {
        if (s.Sensors.GpuTemperatureC is not { } c)
            return L.T("Veri yok: ekran kartı sıcaklığı okunamadı. Bazı tümleşik ekran kartları sıcaklık paylaşmaz.");
        var sb = new StringBuilder(TemperatureVsLoad(L.T("Ekran kartı"), c, s.Metrics.GpuPercent, t.GpuTempWarningC, t.GpuTempCriticalC));
        if (h is { GpuMax7d: { } max7 })
            sb.Append(L.F($"\nSon 7 gün: en yüksek {max7:0} °C") + (h.GpuHotMinutes7d > 0 ? L.F($", {h.GpuHotMinutes7d} dk boyunca {t.GpuTempWarningC:0} °C üzerinde.") : L.T("; dikkat eşiği hiç aşılmadı.")));
        return sb.ToString();
    }

    /// <summary>Sıcaklığı yükle birlikte yorumlar: yük altında sıcak = normal, boştayken sıcak = soğutma sorunu belirtisi.</summary>
    internal static string TemperatureVsLoad(string part, double temp, double? load, double warn, double crit)
    {
        var level = StatusEvaluator.Evaluate(temp, warn, crit);
        var loadText = load is { } ld ? L.F($"yük %{ld:0}") : L.T("yük bilinmiyor");
        return (level, load) switch
        {
            (StatusLevel.Critical, _) =>
                L.F($"{part} {temp:0} °C ({loadText}): kritik. Çip kendini korumak için yavaşlatıyor (termal kısma) olabilir. " +
                $"Havalandırma deliklerinin açık olduğundan emin olun; bu sık oluyorsa toz temizliği ve termal macun yenilemesi gerekebilir."),
            (StatusLevel.Warning, { } l) when l < 30 =>
                L.F($"{part} {temp:0} °C ama {loadText}: düşük yükte bu kadar sıcak olması soğutmanın zorlandığını gösterir " +
                $"(toz, tıkalı hava girişi veya yumuşak zemin). Fanları ve hava kanallarını kontrol edin."),
            (StatusLevel.Warning, _) =>
                L.F($"{part} {temp:0} °C ({loadText}): ağır iş altında bu seviye beklenir. Uzun süre böyle kalıyorsa hava akışını iyileştirin."),
            _ when load is { } l2 && l2 >= 70 =>
                L.F($"{part} {temp:0} °C ({loadText}): yüksek yüke rağmen serin, soğutma iyi çalışıyor."),
            _ => L.F($"{part} {temp:0} °C ({loadText}): normal aralıkta."),
        };
    }

    public static string ExplainDisk(SystemMetrics m, IReadOnlyList<ProcessUsage>? processes)
    {
        if (m.DiskActivePercent is not { } v) return L.T("Veri yok: disk etkinliği okunamadı.");
        var sb = new StringBuilder(L.F($"Diskin zamanının ne kadarında meşgul olduğu. Şu an %{v:0}, aktarım {Format.Rate(m.DiskBytesPerSec)}. "));
        sb.Append(v >= 90
            ? L.T("Disk sürekli dolu: uygulamalar geç açılır. Güncelleme, virüs taraması, büyük kopyalama veya bellek yetersizliğinde (takas) görülür.")
            : v >= 50 ? L.T("Orta düzey disk etkinliği.") : L.T("Disk rahat."));
        AppendTop(sb, processes, p => p.IoBytesPerSec, p => Format.Rate(p.IoBytesPerSec), 512 * 1024, L.T("En çok okuma/yazma yapanlar (disk ve diğer G/Ç)"));
        return sb.ToString();
    }

    public static string ExplainNet(SystemMetrics m) =>
        m.NetReceiveBytesPerSec is null
            ? L.T("Veri yok: ağ bağdaştırıcısı okunamadı.")
            : L.F($"Tüm ağ bağdaştırıcılarının toplam indirme (↓ {Format.Rate(m.NetReceiveBytesPerSec)}) ve yükleme (↑ {Format.Rate(m.NetSendBytesPerSec)}) hızı. " +
              $"Hangi uygulamanın ağ kullandığını Windows yönetici izni olmadan göstermez; bunun için Görev Yöneticisi → Uygulama geçmişi veya Kaynak İzleyicisi'ne bakabilirsiniz. " +
              $"Arka planda yüksekse güncelleme, bulut eşitleme (OneDrive) veya oyun istemcisi (Steam) indirme yapıyor olabilir.");

    public static string ExplainUptime(TimeSpan uptime, ThresholdSettings t) =>
        L.F($"Bilgisayarın son yeniden başlatmadan bu yana çalışma süresi: {Format.Duration(uptime)}. ") +
        (uptime.TotalDays >= t.UptimeWarningDays
            ? L.T("Uzun süre yeniden başlatılmayan bilgisayarda bekleyen güncellemeler tamamlanmaz ve bellek sızıntıları birikir. Bir yeniden başlatma önerilir. ")
            : L.T("Normal. ")) +
        L.T("Not: Hızlı Başlangıç açıkken 'Kapat' bu süreyi sıfırlamaz; yalnızca 'Yeniden başlat' sıfırlar.");

    private static void AppendTop(StringBuilder sb, IReadOnlyList<ProcessUsage>? processes,
        Func<ProcessUsage, double> key, Func<ProcessUsage, string> format, double minValue, string title)
    {
        if (processes is null) return;
        var top = processes.Where(p => key(p) >= minValue).OrderByDescending(key).Take(3).ToList();
        if (top.Count == 0) return;
        sb.Append('\n').Append(title).Append(": ");
        sb.Append(string.Join("; ", top.Select(p =>
        {
            var d = ProcessCatalog.Describe(p.Name);
            var count = p.Count > 1 ? $" ×{p.Count}" : "";
            return $"{p.Name}{count} {format(p)} ({d.What})";
        })));
        sb.Append('.');
    }

    private static void AppendTop(StringBuilder sb, IReadOnlyList<ProcessUsage>? processes,
        Func<ProcessUsage, long> key, Func<ProcessUsage, string> format, long minValue, string title) =>
        AppendTop(sb, processes, p => (double)key(p), format, minValue, title);
}
