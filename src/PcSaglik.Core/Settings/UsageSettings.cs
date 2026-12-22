using System.Text.RegularExpressions;
using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Settings;

/// <summary>Kullanıcının tanımladığı bir kullanım kategorisi (Verimli, Eğlence, İletişim...).</summary>
public sealed class UsageCategory
{
    /// <summary>Kalıcı kimlik. Ad değişse de uygulama eşleştirmeleri korunur.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>#RRGGBB</summary>
    public string Color { get; set; } = "#8A8F98";

    /// <summary>Hazır kategorilerin Türkçe adı ayar dosyasında anahtar olarak durur; kullanıcının verdiği adlar çevrilmez.</summary>
    private static readonly string[] BuiltInNames = [L.N("Verimli"), L.N("Eğlence"), L.N("İletişim"), L.N("Diğer"), L.N("Kategori")];

    /// <summary>Ekranda gösterilecek ad (hazır kategoriler seçili dilde).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayName => BuiltInNames.Contains(Name) ? L.T(Name) : Name;

    /// <summary>Düzenleme ekranındaki adı saklanacak ada çevirir: değiştirilmemiş hazır ad yine Türkçe anahtarıyla saklanır.</summary>
    public static string ToStoredName(string shown) => BuiltInNames.FirstOrDefault(n => L.T(n) == shown.Trim()) ?? shown;
    /// <summary>Günlük hedef (dk). Ulaşılınca tebrik bildirimi. 0 = yok.</summary>
    public int DailyGoalMinutes { get; set; }
    /// <summary>Günlük sınır (dk). Aşılınca nazik uyarı. 0 = yok.</summary>
    public int DailyLimitMinutes { get; set; }
}

/// <summary>Akıllı kullanım raporları: uygulama takibi, kategoriler, hedef/limitler, haftalık özet.</summary>
public sealed class UsageSettings
{
    /// <summary>Eşleştirilmemiş uygulamaların düştüğü, silinemeyen kategori.</summary>
    public const string OtherId = "other";

    /// <summary>Yeni kategoriler için renk paleti (açık ve koyu temada okunur).</summary>
    public static readonly string[] Palette =
        ["#3BA55D", "#E8833A", "#4C8BF5", "#A970FF", "#E5534B", "#2BB3C0", "#D4A72C", "#E06C9F", "#8A8F98"];

    /// <summary>Ön plandaki uygulamanın adını (pencere başlığını değil) kaydet.</summary>
    public bool TrackingEnabled { get; set; } = true;

    public List<UsageCategory> Categories { get; set; } = DefaultCategories();

    /// <summary>Kullanıcının elle yaptığı eşleştirmeler: uygulama kimliği (küçük harf exe adı) → kategori kimliği.</summary>
    public Dictionary<string, string> AppCategories { get; set; } = [];

    /// <summary>Günlük toplam ekran süresi sınırı (dk). 0 = yok.</summary>
    public int DailyScreenLimitMinutes { get; set; }

    public bool LimitNotifications { get; set; } = true;
    public bool GoalNotifications { get; set; } = true;

    public bool WeeklySummaryEnabled { get; set; } = true;
    public DayOfWeek WeeklySummaryDay { get; set; } = DayOfWeek.Monday;
    /// <summary>Bu saatten sonraki ilk etkin anda gösterilir (0–23).</summary>
    public int WeeklySummaryHour { get; set; } = 10;

    /// <summary>Uygulama kullanım geçmişinin saklanacağı gün. Haftalık karşılaştırma için en az 14.</summary>
    public int RetentionDays { get; set; } = 90;

    public static List<UsageCategory> DefaultCategories() =>
    [
        new() { Id = "productive", Name = L.N("Verimli"), Color = "#3BA55D", DailyGoalMinutes = 240 },
        new() { Id = "fun", Name = L.N("Eğlence"), Color = "#E8833A", DailyLimitMinutes = 180 },
        new() { Id = "communication", Name = L.N("İletişim"), Color = "#4C8BF5" },
        new() { Id = OtherId, Name = L.N("Diğer"), Color = "#8A8F98" },
    ];

    public UsageCategory Category(string id) =>
        Categories.FirstOrDefault(c => c.Id == id) ?? Categories.First(c => c.Id == OtherId);

    private static readonly Regex ColorRx = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    internal void Normalize()
    {
        var list = new List<UsageCategory>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in Categories ?? [])
        {
            if (c is null) continue;
            c.Id = (c.Id ?? "").Trim();
            if (c.Id.Length == 0) c.Id = "c" + Guid.NewGuid().ToString("N")[..8];
            if (!ids.Add(c.Id)) continue;
            c.Name = (c.Name ?? "").Trim();
            if (c.Name.Length == 0) c.Name = c.Id == OtherId ? L.N("Diğer") : L.N("Kategori");
            if (c.Name.Length > 30) c.Name = c.Name[..30];
            if (c.Color is null || !ColorRx.IsMatch(c.Color)) c.Color = Palette[list.Count % Palette.Length];
            c.DailyGoalMinutes = AppSettings.Clamp(c.DailyGoalMinutes, 0, 1440);
            c.DailyLimitMinutes = AppSettings.Clamp(c.DailyLimitMinutes, 0, 1440);
            list.Add(c);
            if (list.Count >= 12) break;
        }
        // "Diğer" her zaman vardır ve listenin sonundadır.
        var other = list.FirstOrDefault(c => c.Id == OtherId);
        if (other is null) other = new UsageCategory { Id = OtherId, Name = L.N("Diğer"), Color = "#8A8F98" };
        else list.Remove(other);
        if (list.Count >= 12) list.RemoveAt(list.Count - 1);
        list.Add(other);
        Categories = list;

        var known = list.Select(c => c.Id).ToHashSet();
        AppCategories = (AppCategories ?? [])
            .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null && known.Contains(kv.Value))
            .GroupBy(kv => kv.Key.Trim().ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.Last().Value);

        DailyScreenLimitMinutes = AppSettings.Clamp(DailyScreenLimitMinutes, 0, 1440);
        WeeklySummaryHour = AppSettings.Clamp(WeeklySummaryHour, 0, 23);
        if (!Enum.IsDefined(WeeklySummaryDay)) WeeklySummaryDay = DayOfWeek.Monday;
        RetentionDays = AppSettings.Clamp(RetentionDays, 14, 365);
    }
}
