using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Analysis;

public enum RecommendationPriority { Info = 0, Low = 1, Medium = 2, High = 3, Critical = 4 }

/// <summary>Önerilen işlemi yapmanın riski (sorunun kendisinin değil).</summary>
public enum ActionRisk { None = 0, Low = 1, Medium = 2, High = 3 }

/// <summary>Kartta tek tıkla yapılabilecek işlem. Hepsi kullanıcı onayı ister; hiçbiri kayıt defteri/sistem dosyasına dokunmaz.</summary>
public enum MaintenanceActionKind
{
    None,
    /// <summary>Kullanıcı geçici klasöründeki eski dosyaları sil (kullanımdakiler atlanır).</summary>
    CleanTemp,
    /// <summary>Geri Dönüşüm Kutusu'nu boşalt (kalıcı silme).</summary>
    EmptyRecycleBin,
    /// <summary>Windows'un ilgili ayar sayfasını aç (ms-settings: adresi). Hiçbir şey değiştirmez.</summary>
    OpenSettings,
}

/// <summary>Bir bakım önerisi: Ne? Neden? Nasıl? Risk.</summary>
public sealed record Recommendation(
    string Id,
    RecommendationPriority Priority,
    string Title,
    string What,
    string Why,
    string How,
    ActionRisk Risk,
    string RiskText,
    MaintenanceActionKind Action = MaintenanceActionKind.None,
    string? ActionLabel = null,
    string? ActionTarget = null)
{
    public StatusLevel Level => Priority switch
    {
        RecommendationPriority.Critical => StatusLevel.Critical,
        RecommendationPriority.High or RecommendationPriority.Medium => StatusLevel.Warning,
        _ => StatusLevel.Good,
    };
}

/// <summary>
/// Ölçülen verilere göre kişiselleştirilmiş bakım önerileri üretir ve önceliğe göre sıralar.
/// Saf fonksiyon: aynı girdi = aynı çıktı. Veri olmayan konular sessizce atlanır.
/// </summary>
public static class MaintenanceAdvisor
{
    private const double Gb = 1024d * 1024 * 1024;

    public static IReadOnlyList<Recommendation> Advise(SystemSnapshot? snapshot, SystemFacts facts,
        ThresholdSettings t, MaintenanceSettings ms, DateTime now)
    {
        var list = new List<Recommendation>();
        DiskHealthRecs(facts, ms, list);
        if (snapshot is not null) DiskSpaceRecs(snapshot.Metrics, facts.Cleanup, t, list);
        CleanupRecs(facts.Cleanup, ms, list);
        UpdateRecs(facts.Updates, ms, now, list);
        if (snapshot is not null) UptimeRec(snapshot.Metrics.Uptime, facts.Updates, t, list);
        TemperatureRecs(facts.History, t, ms, list);
        StartupRecs(facts.Startup, ms, list);
        DriverRecs(facts.GpuDrivers, ms, now, list);
        BatteryRecs(facts.Battery, ms, list);
        RamRec(facts.History, t, list);

        return list
            .OrderByDescending(r => r.Priority)
            .ThenBy(r => r.Risk)
            .ThenBy(r => r.Title, StringComparer.CurrentCulture)
            .ToList();
    }

    private static void DiskHealthRecs(SystemFacts f, MaintenanceSettings ms, List<Recommendation> list)
    {
        foreach (var d in f.Disks ?? [])
        {
            if (d.Health is DiskHealth.Unhealthy or DiskHealth.Warning)
            {
                var critical = d.Health == DiskHealth.Unhealthy;
                list.Add(new($"disk-health-{d.Name}", critical ? RecommendationPriority.Critical : RecommendationPriority.High,
                    $"Disk sağlığı: {d.Name}",
                    $"Windows bu diskin durumunu '{(critical ? "Sağlıksız" : "Uyarı")}' olarak bildiriyor.",
                    "Disk kendi arıza belirtilerini (SMART) raporluyor. Bu, yakında veri kaybı yaşanabileceği anlamına gelebilir.",
                    "Önemli dosyalarınızı HEMEN başka bir diske veya buluta yedekleyin. Ardından diski değiştirmeyi planlayın. " +
                    "Ayrıntı için Ayarlar → Sistem → Depolama → Gelişmiş depolama ayarları → Diskler ve birimler.",
                    ActionRisk.None, "Yedek almak risksizdir; asıl risk beklemektir.",
                    MaintenanceActionKind.OpenSettings, "Disk ayarlarını aç", "ms-settings:disksandvolumes"));
            }
            if (d.Media == DiskMediaKind.Ssd && d.WearPercent is { } wear && wear >= ms.SsdWearWarningPercent)
            {
                list.Add(new($"ssd-wear-{d.Name}", RecommendationPriority.High, $"SSD ömrü: {d.Name}",
                    $"SSD'nin tahmini ömrünün %{wear:0}'i kullanılmış.",
                    "SSD hücreleri sınırlı sayıda yazılabilir. Ömür sonuna yaklaşan SSD salt okunur olabilir veya arızalanabilir.",
                    "Düzenli yedek alın ve diski değiştirmeyi planlayın. Gereksiz büyük yazmalardan (sürekli indirme/kayıt) kaçının.",
                    ActionRisk.None, "Bilgilendirme; hiçbir şey değiştirilmez."));
            }
        }
    }

    private static void DiskSpaceRecs(SystemMetrics m, CleanupEstimate? cleanup, ThresholdSettings t, List<Recommendation> list)
    {
        foreach (var d in m.Drives.Where(d => d.UsedPercent >= t.DiskFullWarningPercent))
        {
            var critical = d.UsedPercent >= t.DiskFullCriticalPercent;
            var systemRoot = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:").TrimEnd('\\');
            var isSystem = d.Name.TrimEnd('\\').Equals(systemRoot, StringComparison.OrdinalIgnoreCase);
            var cleanable = isSystem && cleanup is not null ? cleanup.TempBytes + cleanup.RecycleBinBytes : 0;
            list.Add(new($"disk-full-{d.Name}", critical ? RecommendationPriority.High : RecommendationPriority.Medium,
                $"Disk dolu: {d.Name}",
                $"{d.Name} %{d.UsedPercent:0} dolu, {Format.Bytes(d.FreeBytes)} boş.",
                isSystem
                    ? "Windows'un güncelleme, takas dosyası ve geçici dosyalar için boş alana ihtiyacı var. %10–15'ten az boş alan yavaşlamaya ve güncelleme hatalarına yol açar."
                    : "Dolu disklerde yeni dosya kaydedilemez ve parçalanma artar.",
                (cleanable > 0 ? $"Bu ekrandaki temizlik önerileriyle yaklaşık {Format.Bytes(cleanable)} açılabilir. Ayrıca " : "") +
                "Ayarlar → Depolama'dan büyük dosyaları ve kullanmadığınız uygulamaları görün; 'Depolama Algısı'nı açabilirsiniz.",
                ActionRisk.None, "Depolama ayarlarını açmak hiçbir şeyi silmez; ne silineceğine siz karar verirsiniz.",
                MaintenanceActionKind.OpenSettings, "Depolama ayarlarını aç", "ms-settings:storagesense"));
        }
    }

    private static void CleanupRecs(CleanupEstimate? c, MaintenanceSettings ms, List<Recommendation> list)
    {
        if (c is null) return;
        if (c.TempSkippedReason is null && c.TempBytes >= ms.TempSuggestGb * Gb)
        {
            list.Add(new("temp", c.TempBytes >= 10 * Gb ? RecommendationPriority.Medium : RecommendationPriority.Low,
                "Geçici dosyaları temizle",
                $"Geçici klasörünüzde {c.MinAgeDays} günden eski {c.TempFiles:N0} dosya ({Format.Bytes(c.TempBytes)}) var.",
                "Kurulum programları ve uygulamalar geçici dosyalarını çoğu zaman silmeyi unutur. Zamanla gigabaytlarca yer kaplar.",
                $"'Temizle' yalnızca kullanıcı geçici klasörünüzdeki (%TEMP%) {c.MinAgeDays} günden eski dosyaları siler. " +
                "Şu an kullanımda olan dosyalar atlanır; Windows klasörlerine ve belgelerinize dokunulmaz.",
                ActionRisk.Low, "Düşük: bu dosyalar uygulamaların artık ihtiyaç duymadığı geçici dosyalardır. Silinenler Geri Dönüşüm Kutusu'na gitmez.",
                MaintenanceActionKind.CleanTemp, "Temizle…"));
        }
        if (c.RecycleBinBytes >= ms.RecycleBinSuggestGb * Gb)
        {
            list.Add(new("recycle", RecommendationPriority.Low, "Geri Dönüşüm Kutusu'nu boşalt",
                $"Geri Dönüşüm Kutusu'nda {c.RecycleBinItems:N0} öğe ({Format.Bytes(c.RecycleBinBytes)}) var.",
                "Sildiğiniz dosyalar Geri Dönüşüm Kutusu boşaltılana kadar diskte yer kaplamaya devam eder.",
                "Önce Geri Dönüşüm Kutusu'nu açıp geri almak istediğiniz bir şey olmadığından emin olun, sonra 'Boşalt'a basın.",
                ActionRisk.Medium, "Orta: boşaltılan dosyalar kalıcı olarak silinir ve geri alınamaz.",
                MaintenanceActionKind.EmptyRecycleBin, "Boşalt…"));
        }
    }

    private static void UpdateRecs(UpdateInfo? u, MaintenanceSettings ms, DateTime now, List<Recommendation> list)
    {
        if (u is null || u.Error is not null) return;
        if (u.RebootRequired)
        {
            list.Add(new("update-reboot", RecommendationPriority.High, "Güncelleme yeniden başlatma bekliyor",
                "Windows bir güncellemeyi kurdu ve tamamlamak için yeniden başlatma bekliyor.",
                "Yeniden başlatılmadan güvenlik düzeltmeleri etkin olmaz; bazı sistem dosyaları eski hâlinde kalır.",
                "Çalışmalarınızı kaydedip uygun bir zamanda Başlat → Güç → 'Güncelleştir ve yeniden başlat'ı seçin.",
                ActionRisk.Low, "Düşük: kaydedilmemiş çalışmalarınızı önce kaydedin.",
                MaintenanceActionKind.OpenSettings, "Windows Update'i aç", "ms-settings:windowsupdate"));
            return;
        }
        if (u.LastQualityUpdate is { } last && (now - last).TotalDays >= ms.UpdateSuggestDays)
        {
            var days = (int)(now - last).TotalDays;
            list.Add(new("update-old", RecommendationPriority.Medium, "Windows güncellemeleri",
                $"Son başarılı Windows güncellemesi {days} gün önce kuruldu.",
                "Microsoft her ay güvenlik güncellemesi yayınlar. Uzun süre güncellenmeyen bilgisayar bilinen açıklara karşı korumasız kalır.",
                "Ayarlar → Windows Update → 'Güncelleştirmeleri denetle'. Güncellemeler duraklatıldıysa sürdürün.",
                ActionRisk.Low, "Düşük: güncelleme sırasında yeniden başlatma gerekebilir; önce çalışmanızı kaydedin.",
                MaintenanceActionKind.OpenSettings, "Windows Update'i aç", "ms-settings:windowsupdate"));
        }
    }

    private static void UptimeRec(TimeSpan uptime, UpdateInfo? u, ThresholdSettings t, List<Recommendation> list)
    {
        if (uptime.TotalDays < t.UptimeWarningDays || u?.RebootRequired == true) return;
        list.Add(new("uptime", RecommendationPriority.Low, "Yeniden başlatın",
            $"Bilgisayar {Format.Duration(uptime)} süredir yeniden başlatılmadı.",
            "Uzun süre açık kalan sistemde bellek sızıntıları birikir, bazı güncellemeler tamamlanmaz ve sürücü hataları kalıcılaşabilir.",
            "Çalışmanızı kaydedip Başlat → Güç → 'Yeniden başlat'ı seçin. ('Kapat', Hızlı Başlangıç nedeniyle sistemi tam sıfırlamaz.)",
            ActionRisk.None, "Yok: yalnızca kaydedilmemiş çalışmanızı önce kaydedin."));
    }

    private static void TemperatureRecs(TemperatureHistory? h, ThresholdSettings t, MaintenanceSettings ms, List<Recommendation> list)
    {
        if (h is null) return;
        var cpuHot = h.CpuHotMinutes7d >= ms.HotMinutesSuggest;
        var gpuHot = h.GpuHotMinutes7d >= ms.HotMinutesSuggest;
        var cpuCritical = h.CpuMax7d >= t.CpuTempCriticalC;
        var gpuCritical = h.GpuMax7d >= t.GpuTempCriticalC;
        if (!cpuHot && !gpuHot && !cpuCritical && !gpuCritical) return;

        var parts = new List<string>();
        if (cpuHot || cpuCritical) parts.Add($"işlemci {h.CpuHotMinutes7d} dk {t.CpuTempWarningC:0} °C üzerinde (en yüksek {h.CpuMax7d:0} °C)");
        if (gpuHot || gpuCritical) parts.Add($"ekran kartı {h.GpuHotMinutes7d} dk {t.GpuTempWarningC:0} °C üzerinde (en yüksek {h.GpuMax7d:0} °C)");
        var severe = cpuCritical || gpuCritical;
        list.Add(new("thermal", severe ? RecommendationPriority.High : RecommendationPriority.Medium,
            "Fiziksel bakım: soğutma",
            "Son 7 günde " + string.Join(", ", parts) + ".",
            "Fan ve soğutucu peteklerde biriken toz hava akışını azaltır; yıllar içinde termal macun kurur. Sonuç: yüksek sıcaklık, gürültülü fan, " +
            "performans düşüşü (termal kısma) ve daha kısa donanım ömrü.",
            "1) Havalandırma deliklerinin açık olduğundan emin olun; dizüstünü yatak/yorgan gibi yumuşak zeminde kullanmayın. " +
            "2) Kapalıyken hava deliklerini basınçlı havayla temizleyin (fanı döndürmeden tutun). " +
            (severe ? "3) Sorun sürerse yetkili serviste iç temizlik ve termal macun yenilemesi yaptırın." : "3) Oyunlarda kare hızı sınırı koymak ısıyı azaltır."),
            ActionRisk.Medium, "Orta: kasayı kendiniz açmak garantiyi etkileyebilir ve statik elektrik risklidir; emin değilseniz servise yaptırın."));
    }

    /// <summary>Genelde gerekmeyen başlatıcılar (oyun, sohbet, katman uygulamaları). Yalnızca öneri metninde öne çıkarılır.</summary>
    private static readonly string[] OptionalStartupHints =
        ["steam", "epic", "ea desktop", "eadm", "ealauncher", "overwolf", "medal", "discord", "spotify", "teams", "skype", "zoom",
         "ubisoft", "battle.net", "riot", "gog", "opera", "edgeautolaunch", "utorrent", "qbittorrent", "adobe"];

    private static void StartupRecs(IReadOnlyList<StartupItem>? items, MaintenanceSettings ms, List<Recommendation> list)
    {
        if (items is null) return;
        var enabled = items.Where(i => i.Enabled).ToList();
        if (enabled.Count < ms.StartupAppsSuggestCount) return;
        var optional = enabled
            .Where(i => OptionalStartupHints.Any(h => i.Name.Contains(h, StringComparison.OrdinalIgnoreCase) ||
                                                      i.Command.Contains(h, StringComparison.OrdinalIgnoreCase)))
            .Select(i => i.Name).Distinct().Take(8).ToList();
        list.Add(new("startup", RecommendationPriority.Low, "Başlangıç uygulamalarını gözden geçirin",
            $"Windows ile birlikte {enabled.Count} uygulama başlıyor.",
            "Her başlangıç uygulaması açılışı yavaşlatır, arka planda bellek kullanır ve bazıları sürekli ağ/disk etkinliği yapar.",
            "Ayarlar → Uygulamalar → Başlangıç'tan, her gün ilk iş kullanmadığınız uygulamaları kapatın. Kapatılan uygulama silinmez; elle açabilirsiniz." +
            (optional.Count > 0 ? $" Genelde gerektiğinde açılabilenler: {string.Join(", ", optional)}." : "") +
            " Sürücü, ses, güvenlik ve bulut yedekleme uygulamalarını açık bırakın.",
            ActionRisk.Low, "Düşük: kapattığınız bir uygulamayı aynı ekrandan tek tıkla geri açabilirsiniz. Bu uygulama ayarı kendisi değiştirmez.",
            MaintenanceActionKind.OpenSettings, "Başlangıç ayarlarını aç", "ms-settings:startupapps"));
    }

    private static void DriverRecs(IReadOnlyList<DriverInfo>? drivers, MaintenanceSettings ms, DateTime now, List<Recommendation> list)
    {
        if (drivers is null) return;
        var old = drivers
            .Where(d => d.Date is { } date && (now - date).TotalDays >= ms.GpuDriverSuggestDays)
            .Where(d => !d.Device.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) &&
                        !d.Device.Contains("Remote", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (old.Count == 0) return;
        var desc = string.Join(", ", old.Select(d => $"{d.Device} ({d.Date:dd.MM.yyyy})"));
        list.Add(new("gpu-driver", RecommendationPriority.Low, "Ekran kartı sürücüsü",
            $"Eski sürücü: {desc}.",
            "Yeni sürücüler oyun performansını, kararlılığı ve güvenlik açıklarını düzeltir. Tümleşik (Intel/AMD) ekran kartları da güç tüketimini etkiler.",
            "Sürücüyü üreticinin uygulamasından güncelleyin (NVIDIA App, AMD Adrenalin, Intel Driver & Support Assistant) " +
            "veya Windows Update → Gelişmiş seçenekler → İsteğe bağlı güncelleştirmeler.",
            ActionRisk.Low, "Düşük: nadiren sorun çıkarır. Çıkarsa Aygıt Yöneticisi → Sürücü → 'Sürücüyü Geri Al' ile önceki sürüme dönülebilir.",
            MaintenanceActionKind.OpenSettings, "İsteğe bağlı güncelleştirmeler", "ms-settings:windowsupdate-optionalupdates"));
    }

    private static void BatteryRecs(BatteryInfo? b, MaintenanceSettings ms, List<Recommendation> list)
    {
        if (b?.HealthPercent is not { } health || health >= ms.BatteryWarningPercent) return;
        var critical = health < ms.BatteryCriticalPercent;
        list.Add(new("battery", critical ? RecommendationPriority.Medium : RecommendationPriority.Low, "Pil bakımı",
            $"Pil, tasarım kapasitesinin %{health:0}'ini tutabiliyor ({b.FullChargeCapacityMWh / 1000.0:0.#} / {b.DesignCapacityMWh / 1000.0:0.#} Wh" +
            (b.CycleCount is > 0 ? $", {b.CycleCount} şarj döngüsü" : "") + ").",
            "Lityum piller zamanla kapasite kaybeder. Isı, sürekli %100 şarjda tutmak ve sık tam boşaltma bu kaybı hızlandırır.",
            "Bilgisayar çoğunlukla prizdeyse üreticinin pil koruma modunu açın (ör. şarjı %60–80'de sınırlama: ASUS MyASUS, Lenovo Vantage, Dell Power Manager). " +
            "Pili sıcak ortamda bırakmayın." + (critical ? " Kapasite çok düştüyse yetkili serviste pil değişimi düşünün." : ""),
            ActionRisk.None, "Yok: bu ayarlar üreticinin uygulamasından yapılır ve geri alınabilir."));
    }

    private static void RamRec(TemperatureHistory? h, ThresholdSettings t, List<Recommendation> list)
    {
        if (h?.RamAvg7d is not { } ram || h.MinutesWithData7d < 600 || ram < t.RamWarningPercent) return;
        list.Add(new("ram", RecommendationPriority.Low, "Bellek sürekli dolu",
            $"Son 7 günde bellek kullanımı ortalama %{ram:0}.",
            "Bellek sürekli doluysa Windows diske takas yapar; uygulamalar arası geçiş ve açılış yavaşlar.",
            "Sistem Sağlığı ekranında en çok bellek kullanan uygulamalara bakın; tarayıcı sekmelerini ve başlangıç uygulamalarını azaltın. " +
            "Sorun sürerse RAM yükseltmesi en etkili çözümdür.",
            ActionRisk.None, "Yok: bilgilendirme."));
    }
}
