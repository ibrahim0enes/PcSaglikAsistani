using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.ViewModels;

/// <summary>Kaydırıcılı sayısal ayar satırı (eşikler, süreler). Tek şablonla çizilir.</summary>
public sealed partial class NumberSetting : ObservableObject
{
    private readonly Func<double, string> _format;

    public NumberSetting(string key, string title, string caption, double min, double max, double step, Func<double, string> format)
    {
        Key = key;
        Title = title;
        Caption = caption;
        Minimum = min;
        Maximum = max;
        Step = step;
        _format = format;
    }

    public string Key { get; }
    public string Title { get; }
    public string Caption { get; }
    public double Minimum { get; }
    public double Maximum { get; }
    public double Step { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Display))] public partial double Value { get; set; }
    public string Display => _format(Value);

    public static string Minutes(double v) => v <= 0 ? L.T("Kapalı") : Format.Duration(TimeSpan.FromMinutes(v));
}

/// <summary>Renk seçeneği (kategori rengi).</summary>
public sealed record ColorOption(string Hex, Brush Brush)
{
    public static IReadOnlyList<ColorOption> Palette { get; } = UsageSettings.Palette.Select(h =>
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h));
        b.Freeze();
        return new ColorOption(h, b);
    }).ToList();

    public static ColorOption For(string hex) =>
        Palette.FirstOrDefault(p => string.Equals(p.Hex, hex, StringComparison.OrdinalIgnoreCase)) ?? Palette[^1];
}

/// <summary>Ayarlar'daki düzenlenebilir kategori satırı.</summary>
public sealed partial class CategoryEditViewModel : ObservableObject
{
    private readonly Action<CategoryEditViewModel> _remove;

    public CategoryEditViewModel(UsageCategory c, Action<CategoryEditViewModel> remove)
    {
        _remove = remove;
        Id = c.Id;
        Name = c.DisplayName;
        Color = ColorOption.For(c.Color);
        Goal = new NumberSetting("goal", L.T("Günlük hedef"), L.T("Ulaşınca tebrik bildirimi"), 0, 720, 15, NumberSetting.Minutes) { Value = c.DailyGoalMinutes };
        Limit = new NumberSetting("limit", L.T("Günlük sınır"), L.T("Aşılınca nazik uyarı"), 0, 720, 15, NumberSetting.Minutes) { Value = c.DailyLimitMinutes };
    }

    public string Id { get; }
    public bool CanRemove => Id != UsageSettings.OtherId;
    public IReadOnlyList<ColorOption> Colors => ColorOption.Palette;
    public NumberSetting Goal { get; }
    public NumberSetting Limit { get; }
    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial ColorOption Color { get; set; }

    [RelayCommand] private void Remove() => _remove(this);

    public UsageCategory ToModel() => new()
    {
        Id = Id,
        Name = UsageCategory.ToStoredName(Name),
        Color = Color.Hex,
        DailyGoalMinutes = (int)Goal.Value,
        DailyLimitMinutes = (int)Limit.Value,
    };
}

public sealed record DayOption(DayOfWeek Value, string Name)
{
    public static IReadOnlyList<DayOption> All =>
    [
        new(DayOfWeek.Monday, L.T("Pazartesi")), new(DayOfWeek.Tuesday, L.T("Salı")), new(DayOfWeek.Wednesday, L.T("Çarşamba")),
        new(DayOfWeek.Thursday, L.T("Perşembe")), new(DayOfWeek.Friday, L.T("Cuma")), new(DayOfWeek.Saturday, L.T("Cumartesi")),
        new(DayOfWeek.Sunday, L.T("Pazar")),
    ];
}

public static class SettingRowFactory
{
    /// <summary>Elektrik fiyatı kaydırıcısı: para biriminin değerine göre okunur bir aralık.</summary>
    private static (double Max, double Step) PriceScale => L.CurrencyCode switch
    {
        "TRY" or "RUB" or "INR" or "EGP" => (20, 0.1),
        "JPY" or "HUF" or "KRW" => (100, 1),
        _ => (3, 0.01),
    };

    private static string Pct(double v) => L.F($"%{v:0}");
    private static string Deg(double v) => L.KeepLtr($"{v:0} °C");
    private static string Days(double v) => L.F($"{v:0} gün");
    private static string Sec(double v) => L.F($"{v:0} sn");
    private static string Gb(double v) => $"{v:0.#} GB";

    public static ObservableCollection<NumberSetting> Thresholds(ThresholdSettings t) =>
    [
        new("cpuTempW", L.T("CPU sıcaklığı: Dikkat"), L.T("Bu sıcaklıkta sarı uyarı"), 50, 105, 1, Deg) { Value = t.CpuTempWarningC },
        new("cpuTempC", L.T("CPU sıcaklığı: Kritik"), L.T("Dikkat eşiğinden düşük olamaz"), 55, 110, 1, Deg) { Value = t.CpuTempCriticalC },
        new("gpuTempW", L.T("GPU sıcaklığı: Dikkat"), "", 50, 105, 1, Deg) { Value = t.GpuTempWarningC },
        new("gpuTempC", L.T("GPU sıcaklığı: Kritik"), "", 55, 110, 1, Deg) { Value = t.GpuTempCriticalC },
        new("cpuW", L.T("CPU yükü: Dikkat"), L.T("Sürekli bu yükün üzerindeyse"), 30, 100, 1, Pct) { Value = t.CpuLoadWarningPercent },
        new("cpuC", L.T("CPU yükü: Kritik"), "", 40, 100, 1, Pct) { Value = t.CpuLoadCriticalPercent },
        new("ramW", L.T("Bellek: Dikkat"), "", 30, 100, 1, Pct) { Value = t.RamWarningPercent },
        new("ramC", L.T("Bellek: Kritik"), "", 40, 100, 1, Pct) { Value = t.RamCriticalPercent },
        new("diskW", L.T("Disk doluluğu: Dikkat"), L.T("Ayrıca 'Disk dolu' bakım önerisini tetikler"), 50, 99, 1, Pct) { Value = t.DiskFullWarningPercent },
        new("diskC", L.T("Disk doluluğu: Kritik"), "", 60, 100, 1, Pct) { Value = t.DiskFullCriticalPercent },
        new("uptime", L.T("Yeniden başlatma önerisi"), L.T("Bilgisayar bu kadar gündür yeniden başlatılmadıysa"), 1, 30, 1, Days) { Value = t.UptimeWarningDays },
    ];

    public static void Apply(IEnumerable<NumberSetting> rows, ThresholdSettings t)
    {
        foreach (var r in rows)
        {
            switch (r.Key)
            {
                case "cpuTempW": t.CpuTempWarningC = r.Value; break;
                case "cpuTempC": t.CpuTempCriticalC = r.Value; break;
                case "gpuTempW": t.GpuTempWarningC = r.Value; break;
                case "gpuTempC": t.GpuTempCriticalC = r.Value; break;
                case "cpuW": t.CpuLoadWarningPercent = r.Value; break;
                case "cpuC": t.CpuLoadCriticalPercent = r.Value; break;
                case "ramW": t.RamWarningPercent = r.Value; break;
                case "ramC": t.RamCriticalPercent = r.Value; break;
                case "diskW": t.DiskFullWarningPercent = r.Value; break;
                case "diskC": t.DiskFullCriticalPercent = r.Value; break;
                case "uptime": t.UptimeWarningDays = (int)r.Value; break;
            }
        }
    }

    public static ObservableCollection<NumberSetting> JobWatch(JobWatchSettings j) =>
    [
        new("quiet", L.T("Sessizlik süresi"), L.T("İzlenen iş bu kadar süre etkinlik göstermezse bitmiş sayılır"), 2, 120, 1, NumberSetting.Minutes) { Value = j.QuietMinutes },
        new("cd", L.T("Uyarı geri sayımı"), L.T("İş bitince uyutmadan önce iptal edebilmen için"), 30, 600, 15, Sec) { Value = j.CountdownSeconds },
        new("present", L.T("Başındaysan geri sayım"), L.T("Son 3 dk içinde klavye/fare girdisi varsa uyarı bu kadar sürer"), 2, 30, 1, NumberSetting.Minutes) { Value = j.PresentCountdownMinutes },
        new("snooze", L.T("Erteleme süresi"), L.T("Uyarı penceresindeki 'Ertele' düğmesi"), 5, 120, 5, NumberSetting.Minutes) { Value = j.SnoozeMinutes },
        new("cpu", L.T("Çalışıyor sayılma: işlemci"), L.T("Bir çekirdeğin yüzdesi (Görev Yöneticisi bunu tüm çekirdeklere böler)"), 1, 100, 1, Pct) { Value = j.CpuActiveCorePercent },
        new("io", L.T("Çalışıyor sayılma: dosya/ağ"), L.T("Yapay zekanın yanıt akışı da bu yolla görünür; düşük tutun"), 1, 500, 1, v => L.F($"{v:0} KB/sn")) { Value = j.IoActiveKBps },
        new("gpu", L.T("Çalışıyor sayılma: ekran kartı"), L.T("3D ve hesaplama (CUDA vb.) motorlarının en yükseği"), 1, 100, 1, Pct) { Value = j.GpuActivePercent },
        new("watts", L.T("Boşta güç tüketimi"), L.T("Tasarruf tahmini için. 0 = otomatik (masaüstü 70 W, dizüstü 15 W)"), 0, 600, 5, v => v <= 0 ? L.T("Otomatik") : $"{v:0} W") { Value = j.IdleWatts },
        new("price", L.T("Elektrik birim fiyatı"), L.F($"Faturadaki {L.Currency}/kWh (vergiler dahil). 0 = yalnızca kWh göster"), 0, PriceScale.Max, PriceScale.Step, v => v <= 0 ? L.T("Girilmedi") : $"{v:0.00} {L.Currency}/kWh") { Value = j.ElectricityPrice },
    ];

    public static void Apply(IEnumerable<NumberSetting> rows, JobWatchSettings j)
    {
        foreach (var r in rows)
        {
            switch (r.Key)
            {
                case "quiet": j.QuietMinutes = (int)r.Value; break;
                case "cd": j.CountdownSeconds = (int)r.Value; break;
                case "present": j.PresentCountdownMinutes = (int)r.Value; break;
                case "snooze": j.SnoozeMinutes = (int)r.Value; break;
                case "cpu": j.CpuActiveCorePercent = r.Value; break;
                case "io": j.IoActiveKBps = r.Value; break;
                case "gpu": j.GpuActivePercent = r.Value; break;
                case "watts": j.IdleWatts = r.Value; break;
                case "price": j.ElectricityPrice = Math.Round(r.Value, 2); break;
            }
        }
    }

    public static ObservableCollection<NumberSetting> Monitoring(MonitoringSettings m) =>
    [
        new("fg", L.T("Ölçüm aralığı (pencere açıkken)"), L.T("Kısa aralık daha akıcı grafik, biraz daha fazla işlemci"), 1, 10, 1, Sec) { Value = m.ForegroundIntervalSeconds },
        new("bg", L.T("Ölçüm aralığı (tepsideyken)"), L.T("Arka planda düşük kaynak kullanımı için"), 2, 30, 1, Sec) { Value = m.BackgroundIntervalSeconds },
        new("ret", L.T("Dakikalık ölçümleri sakla"), L.T("24 saat / 7 gün grafikleri bu verilerden çizilir"), 2, 90, 1, Days) { Value = m.MinuteRetentionDays },
    ];

    public static void Apply(IEnumerable<NumberSetting> rows, MonitoringSettings m)
    {
        foreach (var r in rows)
        {
            switch (r.Key)
            {
                case "fg": m.ForegroundIntervalSeconds = (int)r.Value; break;
                case "bg": m.BackgroundIntervalSeconds = (int)r.Value; break;
                case "ret": m.MinuteRetentionDays = (int)r.Value; break;
            }
        }
    }

    public static ObservableCollection<NumberSetting> Maintenance(MaintenanceSettings s) =>
    [
        new("tempAge", L.T("Geçici dosya yaşı"), L.T("Temizlik yalnızca bundan eski dosyaları siler"), 1, 30, 1, Days) { Value = s.TempMinAgeDays },
        new("tempGb", L.T("Geçici dosya önerisi"), L.T("Temizlenebilir alan bunu aşınca önerilir"), 0.5, 20, 0.5, Gb) { Value = s.TempSuggestGb },
        new("binGb", L.T("Geri Dönüşüm Kutusu önerisi"), "", 0.5, 50, 0.5, Gb) { Value = s.RecycleBinSuggestGb },
        new("startup", L.T("Başlangıç uygulamaları"), L.T("Etkin başlangıç uygulaması sayısı bunu aşınca"), 3, 30, 1, v => L.F($"{v:0} uygulama")) { Value = s.StartupAppsSuggestCount },
        new("update", L.T("Windows güncellemesi"), L.T("Son güncellemenin üzerinden bu kadar gün geçince"), 14, 120, 1, Days) { Value = s.UpdateSuggestDays },
        new("gpuDrv", L.T("Ekran kartı sürücüsü"), L.T("Sürücü bu kadar günden eskiyse"), 60, 730, 10, Days) { Value = s.GpuDriverSuggestDays },
        new("batW", L.T("Pil sağlığı: Dikkat"), L.T("Tam şarj kapasitesi tasarımın bu yüzdesinin altındaysa"), 50, 95, 1, Pct) { Value = s.BatteryWarningPercent },
        new("batC", L.T("Pil sağlığı: Kritik"), "", 30, 90, 1, Pct) { Value = s.BatteryCriticalPercent },
        new("hot", L.T("Fiziksel bakım (sıcaklık)"), L.T("Son 7 günde dikkat eşiğinin üzerinde geçen süre"), 10, 600, 10, v => L.F($"{v:0} dk")) { Value = s.HotMinutesSuggest },
        new("ssd", L.T("SSD ömrü uyarısı"), L.T("Kullanılan ömür (yalnızca gelişmiş sensörlerle okunur)"), 50, 100, 1, Pct) { Value = s.SsdWearWarningPercent },
    ];

    public static void Apply(IEnumerable<NumberSetting> rows, MaintenanceSettings s)
    {
        foreach (var r in rows)
        {
            switch (r.Key)
            {
                case "tempAge": s.TempMinAgeDays = (int)r.Value; break;
                case "tempGb": s.TempSuggestGb = r.Value; break;
                case "binGb": s.RecycleBinSuggestGb = r.Value; break;
                case "startup": s.StartupAppsSuggestCount = (int)r.Value; break;
                case "update": s.UpdateSuggestDays = (int)r.Value; break;
                case "gpuDrv": s.GpuDriverSuggestDays = (int)r.Value; break;
                case "batW": s.BatteryWarningPercent = r.Value; break;
                case "batC": s.BatteryCriticalPercent = r.Value; break;
                case "hot": s.HotMinutesSuggest = (int)r.Value; break;
                case "ssd": s.SsdWearWarningPercent = r.Value; break;
            }
        }
    }

    public static ObservableCollection<NumberSetting> Usage(UsageSettings u) =>
    [
        new("screen", L.T("Günlük ekran süresi sınırı"), L.T("Toplam ekran süresi bunu aşınca nazik uyarı (0 = kapalı)"), 0, 960, 30, NumberSetting.Minutes) { Value = u.DailyScreenLimitMinutes },
        new("uret", L.T("Uygulama geçmişini sakla"), L.T("Haftalık karşılaştırma için en az 14 gün"), 14, 365, 1, Days) { Value = u.RetentionDays },
    ];

    public static void Apply(IEnumerable<NumberSetting> rows, UsageSettings u)
    {
        foreach (var r in rows)
        {
            switch (r.Key)
            {
                case "screen": u.DailyScreenLimitMinutes = (int)r.Value; break;
                case "uret": u.RetentionDays = (int)r.Value; break;
            }
        }
    }
}
