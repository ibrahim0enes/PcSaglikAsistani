namespace PcSaglik.Core.Settings;

/// <summary>Bakım önerilerinin eşikleri. Varsayılanlar docs/VARSAYILANLAR.md ile aynı tutulmalıdır.</summary>
public sealed class MaintenanceSettings
{
    /// <summary>Geçici dosya temizliği yalnızca bu kadar günden eski dosyaları siler (açık programların dosyalarını korur).</summary>
    public int TempMinAgeDays { get; set; } = 2;
    /// <summary>Temizlenebilir geçici dosyalar bu boyutu aşınca öneri gösterilir (GB).</summary>
    public double TempSuggestGb { get; set; } = 1;
    /// <summary>Geri Dönüşüm Kutusu bu boyutu aşınca öneri gösterilir (GB).</summary>
    public double RecycleBinSuggestGb { get; set; } = 2;
    /// <summary>Etkin başlangıç uygulaması sayısı bunu aşınca öneri gösterilir.</summary>
    public int StartupAppsSuggestCount { get; set; } = 8;
    /// <summary>Son Windows güncellemesinin üzerinden bu kadar gün geçince öneri gösterilir.</summary>
    public int UpdateSuggestDays { get; set; } = 35;
    /// <summary>Ekran kartı sürücüsü bu kadar günden eskiyse öneri gösterilir.</summary>
    public int GpuDriverSuggestDays { get; set; } = 180;
    /// <summary>Pil sağlığı bu yüzdenin altındaysa "Dikkat".</summary>
    public double BatteryWarningPercent { get; set; } = 80;
    /// <summary>Pil sağlığı bu yüzdenin altındaysa "Kritik".</summary>
    public double BatteryCriticalPercent { get; set; } = 60;
    /// <summary>Son 7 günde sıcaklık bu kadar dakika dikkat eşiğini aşınca fiziksel bakım önerilir.</summary>
    public int HotMinutesSuggest { get; set; } = 30;
    /// <summary>SSD aşınması (kullanılan ömür) bu yüzdeyi aşınca öneri gösterilir. Yalnızca yönetici modunda okunur.</summary>
    public double SsdWearWarningPercent { get; set; } = 80;

    public void Normalize()
    {
        TempMinAgeDays = AppSettings.Clamp(TempMinAgeDays, 1, 90);
        TempSuggestGb = AppSettings.Clamp(TempSuggestGb, 0.1, 500);
        RecycleBinSuggestGb = AppSettings.Clamp(RecycleBinSuggestGb, 0.1, 500);
        StartupAppsSuggestCount = AppSettings.Clamp(StartupAppsSuggestCount, 1, 100);
        UpdateSuggestDays = AppSettings.Clamp(UpdateSuggestDays, 7, 365);
        GpuDriverSuggestDays = AppSettings.Clamp(GpuDriverSuggestDays, 30, 1000);
        BatteryWarningPercent = AppSettings.Clamp(BatteryWarningPercent, 20, 100);
        BatteryCriticalPercent = AppSettings.Clamp(BatteryCriticalPercent, 10, BatteryWarningPercent);
        HotMinutesSuggest = AppSettings.Clamp(HotMinutesSuggest, 1, 10_000);
        SsdWearWarningPercent = AppSettings.Clamp(SsdWearWarningPercent, 10, 100);
    }
}
