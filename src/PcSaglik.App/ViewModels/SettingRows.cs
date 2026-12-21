using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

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

    public static string Minutes(double v) => v <= 0 ? "Kapalı" : Format.Duration(TimeSpan.FromMinutes(v));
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
        Name = c.Name;
        Color = ColorOption.For(c.Color);
        Goal = new NumberSetting("goal", "Günlük hedef", "Ulaşınca tebrik bildirimi", 0, 720, 15, NumberSetting.Minutes) { Value = c.DailyGoalMinutes };
        Limit = new NumberSetting("limit", "Günlük sınır", "Aşılınca nazik uyarı", 0, 720, 15, NumberSetting.Minutes) { Value = c.DailyLimitMinutes };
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
        Name = Name,
        Color = Color.Hex,
        DailyGoalMinutes = (int)Goal.Value,
        DailyLimitMinutes = (int)Limit.Value,
    };
}

public sealed record DayOption(DayOfWeek Value, string Name)
{
    public static IReadOnlyList<DayOption> All { get; } =
    [
        new(DayOfWeek.Monday, "Pazartesi"), new(DayOfWeek.Tuesday, "Salı"), new(DayOfWeek.Wednesday, "Çarşamba"),
        new(DayOfWeek.Thursday, "Perşembe"), new(DayOfWeek.Friday, "Cuma"), new(DayOfWeek.Saturday, "Cumartesi"),
        new(DayOfWeek.Sunday, "Pazar"),
    ];
}

public static class SettingRowFactory
{
    private static string Pct(double v) => $"%{v:0}";
    private static string Deg(double v) => $"{v:0} °C";
    private static string Days(double v) => $"{v:0} gün";
    private static string Sec(double v) => $"{v:0} sn";
    private static string Gb(double v) => $"{v:0.#} GB";

    public static ObservableCollection<NumberSetting> Thresholds(ThresholdSettings t) =>
    [
        new("cpuTempW", "CPU sıcaklığı: Dikkat", "Bu sıcaklıkta sarı uyarı", 50, 105, 1, Deg) { Value = t.CpuTempWarningC },
        new("cpuTempC", "CPU sıcaklığı: Kritik", "Dikkat eşiğinden düşük olamaz", 55, 110, 1, Deg) { Value = t.CpuTempCriticalC },
        new("gpuTempW", "GPU sıcaklığı: Dikkat", "", 50, 105, 1, Deg) { Value = t.GpuTempWarningC },
        new("gpuTempC", "GPU sıcaklığı: Kritik", "", 55, 110, 1, Deg) { Value = t.GpuTempCriticalC },
        new("cpuW", "CPU yükü: Dikkat", "Sürekli bu yükün üzerindeyse", 30, 100, 1, Pct) { Value = t.CpuLoadWarningPercent },
        new("cpuC", "CPU yükü: Kritik", "", 40, 100, 1, Pct) { Value = t.CpuLoadCriticalPercent },
        new("ramW", "Bellek: Dikkat", "", 30, 100, 1, Pct) { Value = t.RamWarningPercent },
        new("ramC", "Bellek: Kritik", "", 40, 100, 1, Pct) { Value = t.RamCriticalPercent },
        new("diskW", "Disk doluluğu: Dikkat", "Ayrıca 'Disk dolu' bakım önerisini tetikler", 50, 99, 1, Pct) { Value = t.DiskFullWarningPercent },
        new("diskC", "Disk doluluğu: Kritik", "", 60, 100, 1, Pct) { Value = t.DiskFullCriticalPercent },
        new("uptime", "Yeniden başlatma önerisi", "Bilgisayar bu kadar gündür yeniden başlatılmadıysa", 1, 30, 1, Days) { Value = t.UptimeWarningDays },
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

    public static ObservableCollection<NumberSetting> Monitoring(MonitoringSettings m) =>
    [
        new("fg", "Ölçüm aralığı (pencere açıkken)", "Kısa aralık daha akıcı grafik, biraz daha fazla işlemci", 1, 10, 1, Sec) { Value = m.ForegroundIntervalSeconds },
        new("bg", "Ölçüm aralığı (tepsideyken)", "Arka planda düşük kaynak kullanımı için", 2, 30, 1, Sec) { Value = m.BackgroundIntervalSeconds },
        new("ret", "Dakikalık ölçümleri sakla", "24 saat / 7 gün grafikleri bu verilerden çizilir", 2, 90, 1, Days) { Value = m.MinuteRetentionDays },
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
        new("tempAge", "Geçici dosya yaşı", "Temizlik yalnızca bundan eski dosyaları siler", 1, 30, 1, Days) { Value = s.TempMinAgeDays },
        new("tempGb", "Geçici dosya önerisi", "Temizlenebilir alan bunu aşınca önerilir", 0.5, 20, 0.5, Gb) { Value = s.TempSuggestGb },
        new("binGb", "Geri Dönüşüm Kutusu önerisi", "", 0.5, 50, 0.5, Gb) { Value = s.RecycleBinSuggestGb },
        new("startup", "Başlangıç uygulamaları", "Etkin başlangıç uygulaması sayısı bunu aşınca", 3, 30, 1, v => $"{v:0} uygulama") { Value = s.StartupAppsSuggestCount },
        new("update", "Windows güncellemesi", "Son güncellemenin üzerinden bu kadar gün geçince", 14, 120, 1, Days) { Value = s.UpdateSuggestDays },
        new("gpuDrv", "Ekran kartı sürücüsü", "Sürücü bu kadar günden eskiyse", 60, 730, 10, Days) { Value = s.GpuDriverSuggestDays },
        new("batW", "Pil sağlığı: Dikkat", "Tam şarj kapasitesi tasarımın bu yüzdesinin altındaysa", 50, 95, 1, Pct) { Value = s.BatteryWarningPercent },
        new("batC", "Pil sağlığı: Kritik", "", 30, 90, 1, Pct) { Value = s.BatteryCriticalPercent },
        new("hot", "Fiziksel bakım (sıcaklık)", "Son 7 günde dikkat eşiğinin üzerinde geçen süre", 10, 600, 10, v => $"{v:0} dk") { Value = s.HotMinutesSuggest },
        new("ssd", "SSD ömrü uyarısı", "Kullanılan ömür (yalnızca gelişmiş sensörlerle okunur)", 50, 100, 1, Pct) { Value = s.SsdWearWarningPercent },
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
        new("screen", "Günlük ekran süresi sınırı", "Toplam ekran süresi bunu aşınca nazik uyarı (0 = kapalı)", 0, 960, 30, NumberSetting.Minutes) { Value = u.DailyScreenLimitMinutes },
        new("uret", "Uygulama geçmişini sakla", "Haftalık karşılaştırma için en az 14 gün", 14, 365, 1, Days) { Value = u.RetentionDays },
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
