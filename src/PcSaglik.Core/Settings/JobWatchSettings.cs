namespace PcSaglik.Core.Settings;

/// <summary>"İş bitince uyut": izlenen işin ne zaman bitmiş sayılacağı.</summary>
public enum JobFinishMode
{
    /// <summary>İşlem ve alt işlemleri 1 dakika boyunca etkinlik göstermedi (önerilen; yapay zeka, render, betik).</summary>
    ProcessQuiet,
    /// <summary>İşlem ve tüm alt işlemleri kapandı.</summary>
    ProcessExit,
    /// <summary>Çıktı klasörüne belirli süre hiçbir dosya yazılmadı.</summary>
    FolderQuiet,
    /// <summary>Tüm sistem sakinleşti (indirmeler; eşikler Otomatik kapatma ayarlarından alınır).</summary>
    SystemQuiet,
}

/// <summary>
/// "İş bitince uyut" (görev bekçisi). Kullanıcı her işi açıkça başlatır; iş sürerken bilgisayar uyumaz, iş bitince
/// otomatik kapatmadaki güvenli akışla (uyarı, geri sayım, iptal, açık belge uyarısı, asla zorla kapatma) uyutulur.
/// </summary>
public sealed class JobWatchSettings
{
    /// <summary>İş bitince uygulanacak işlem (başlatma penceresinde son seçilen hatırlanır).</summary>
    public PowerAction Action { get; set; } = PowerAction.Sleep;

    /// <summary>İş bu kadar dakika sessiz kalırsa bitmiş sayılır.</summary>
    public int QuietMinutes { get; set; } = 10;

    /// <summary>Uyarı penceresindeki geri sayım (sn).</summary>
    public int CountdownSeconds { get; set; } = 120;

    /// <summary>İş bittiğinde yakın zamanda klavye/fare girdisi varsa geri sayım (dk): başındaysan iptal edecek vaktin olsun.</summary>
    public int PresentCountdownMinutes { get; set; } = 5;

    /// <summary>"Ertele" süresi (dk).</summary>
    public int SnoozeMinutes { get; set; } = 15;

    // Bir işlem grubunun "etkin" sayılma eşikleri (son 1 dakikanın ortalaması). Herhangi biri aşılırsa iş sürüyor demektir.
    /// <summary>İşlemci kullanımı, bir çekirdeğin yüzdesi olarak (Görev Yöneticisi tüm çekirdeklere böler).</summary>
    public double CpuActiveCorePercent { get; set; } = 5;
    /// <summary>Dosya ve ağ G/Ç'si (KB/sn). Yapay zeka yanıt akışı da bu yolla görünür.</summary>
    public double IoActiveKBps { get; set; } = 5;
    /// <summary>Ekran kartı kullanımı (3D ve hesaplama motorları).</summary>
    public double GpuActivePercent { get; set; } = 10;

    /// <summary>Bilgisayarın boşta açıkken tükettiği güç (W). 0 = otomatik (masaüstü 70 W, dizüstü 15 W).</summary>
    public double IdleWatts { get; set; } = 0;
    /// <summary>Elektrik birim fiyatı (TL/kWh, vergiler dahil). 0 = girilmedi; yalnızca kWh gösterilir.</summary>
    public double ElectricityPrice { get; set; } = 0;
    /// <summary>Uyandıktan sonra "gece ne oldu" özeti.</summary>
    public bool MorningSummary { get; set; } = true;

    public void Normalize()
    {
        QuietMinutes = AppSettings.Clamp(QuietMinutes, 2, 120);
        CountdownSeconds = AppSettings.Clamp(CountdownSeconds, 30, 600);
        PresentCountdownMinutes = AppSettings.Clamp(PresentCountdownMinutes, 2, 30);
        SnoozeMinutes = AppSettings.Clamp(SnoozeMinutes, 5, 120);
        CpuActiveCorePercent = AppSettings.Clamp(CpuActiveCorePercent, 0.5, 100);
        IoActiveKBps = AppSettings.Clamp(IoActiveKBps, 0.5, 100_000);
        GpuActivePercent = AppSettings.Clamp(GpuActivePercent, 1, 100);
        IdleWatts = AppSettings.Clamp(IdleWatts, 0, 1000);
        ElectricityPrice = AppSettings.Clamp(ElectricityPrice, 0, 100);
        if (!Enum.IsDefined(Action)) Action = PowerAction.Sleep;
    }
}
