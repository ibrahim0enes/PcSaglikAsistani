using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PcSaglik.Core.Localization;

/// <summary>Desteklenen bir arayüz dili. <paramref name="NativeName"/> dil listesinde kendi dilinde gösterilir.</summary>
public sealed record AppLanguage(string Code, string NativeName, string CultureName, bool RightToLeft = false);

/// <summary>
/// Çeviri. Kaynak dil Türkçedir ve Türkçe metnin kendisi anahtardır; diğer diller Strings\&lt;kod&gt;.json içinden okunur.
/// Yalnızca seçili dilin dosyası belleğe yüklenir. Çevirisi olmayan metin Türkçe gösterilir (uygulama asla boş metin göstermez).
///
/// Kullanım: <c>L.T("Kaydet")</c>, <c>L.F($"{n} dosya silindi")</c>, statik tablolarda çevrilecek metni işaretlemek için
/// <c>L.N("…")</c> (metni olduğu gibi döndürür; gösterilirken <c>L.T(değer)</c> ile çevrilir).
/// Çevirilerde çoğul: <c>"{0} {0|file|files}"</c> — biçim sayıya ve dile göre seçilir.
/// </summary>
public static class L
{
    public const string Auto = "auto";
    public const string SourceLanguage = "tr";

    public static IReadOnlyList<AppLanguage> Languages { get; } =
    [
        new("tr", "Türkçe", "tr-TR"),
        new("en", "English", "en-US"),
        new("zh", "简体中文", "zh-CN"),
        new("hi", "हिन्दी", "hi-IN"),
        new("es", "Español", "es-ES"),
        new("ar", "العربية", "ar-AE", RightToLeft: true),
        new("fr", "Français", "fr-FR"),
        new("pt", "Português (Brasil)", "pt-BR"),
        new("ru", "Русский", "ru-RU"),
        new("de", "Deutsch", "de-DE"),
        new("ja", "日本語", "ja-JP"),
    ];

    private sealed record State(AppLanguage Language, CultureInfo Culture, IReadOnlyDictionary<string, string>? Table);

    /// <summary>Windows'un görüntü dili. <see cref="Set"/> CurrentUICulture'ı değiştirdiği için ilk kullanımda saklanır.
    /// (InstalledUICulture kullanılmaz: .NET'te görüntü dilini değil bölge biçimini verir.)</summary>
    private static readonly CultureInfo WindowsUi = CultureInfo.CurrentUICulture;

    private static volatile State _state = new(Languages[0], CultureInfo.GetCultureInfo("tr-TR"), null);
    private static readonly ConcurrentDictionary<string, byte> MissingKeys = new();
    /// <summary>Uygulama kültürü değiştirmeden önceki Windows bölgesi (para birimi için).</summary>
    private static readonly (string Code, string Symbol) WindowsCurrency = ReadWindowsCurrency();

    /// <summary>
    /// Windows bölgesinin liste ayracı (CSV sütunları). Uygulama kültürü değiştirmeden önce okunur: Excel seçili arayüz dilini
    /// değil Windows bölgesini kullanır.
    /// </summary>
    public static string WindowsListSeparator { get; } =
        CultureInfo.CurrentCulture.TextInfo.ListSeparator is { Length: 1 } s ? s : ";";

    public static AppLanguage Language => _state.Language;
    /// <summary>Sayı ve tarih biçimleri için seçili dilin kültürü.</summary>
    public static CultureInfo Culture => _state.Culture;
    /// <summary>Elektrik fiyatı gibi tutarlar için para birimi (Windows bölge ayarından).</summary>
    public static string Currency => WindowsCurrency.Symbol;
    /// <summary>Para biriminin ISO kodu (ör. TRY, EUR).</summary>
    public static string CurrencyCode => WindowsCurrency.Code;
    /// <summary>Çevirisi bulunamayan metinler (günlük ve testler için).</summary>
    public static IReadOnlyCollection<string> Missing => MissingKeys.Keys.ToArray();

    /// <summary>Ayardaki dil kodunu geçerli bir koda çevirir; "auto" Windows görüntü diline göre seçilir, bilinmiyorsa İngilizce.</summary>
    public static string Resolve(string? setting, CultureInfo? windowsUi = null)
    {
        if (Find(setting) is { } l) return l.Code;
        var ui = windowsUi ?? WindowsUi;
        return Find(ui.TwoLetterISOLanguageName)?.Code ?? "en";
    }

    public static AppLanguage? Find(string? code) =>
        Languages.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Dili değiştirir. Yeni üretilen tüm metinler bu dilde olur; açık pencereler yeniden oluşturulmalıdır.</summary>
    public static void Set(string code)
    {
        var lang = Find(code) ?? Languages[0];
        var culture = CreateCulture(lang);
        _state = new State(lang, culture, lang.Code == SourceLanguage ? null : Load(lang.Code));
        MissingKeys.Clear();
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>Metni çevirir.</summary>
    public static string T(string source)
    {
        var table = _state.Table;
        if (table is null || source.Length == 0) return WithoutContext(source);
        if (table.TryGetValue(source, out var t)) return t;
        MissingKeys.TryAdd(source, 0);
        return WithoutContext(source);
    }

    /// <summary>
    /// Aynı yazılıp farklı çevrilen metinler "##" ile ayrılır: "Kapat" (pencereyi) ve "Kapat##bilgisayar" (bilgisayarı).
    /// Ek yalnızca anahtardadır, ekranda görünmez.
    /// </summary>
    private static string WithoutContext(string source)
    {
        var i = source.IndexOf("##", StringComparison.Ordinal);
        return i < 0 ? source : source[..i];
    }

    /// <summary>Çevirisi varsa çevirir, yoksa olduğu gibi döndürür (ör. uygulama adları: çoğu özel addır, eksik sayılmaz).</summary>
    public static string Maybe(string source) =>
        _state.Table is { } t && t.TryGetValue(source, out var v) ? v : source;

    /// <summary>İçinde değer geçen metni çevirir: <c>L.F($"{n} dosya silindi")</c>.</summary>
    public static string F(LocalizedText text)
    {
        var s = _state;
        return KeepLtr(Render(T(text.Key), text.Arguments, s.Language.Code, s.Culture));
    }

    private static readonly Regex LatinWithNumber = new(
        @"[A-Za-z0-9](?:(?:[A-Za-z0-9 .,°•×/_:+–-]|\(R\)|\(TM\))*[A-Za-z0-9%])?", RegexOptions.CultureInvariant);

    /// <summary>
    /// Sağdan sola dillerde "28 GB / 31.6 GB", "RTX 4080 Laptop GPU", "45%" gibi rakamlı Latin parçaların sırası bozulmasın
    /// diye başına LRM, sonuna RLM işareti koyar (görünmezler). Diğer dillerde metni olduğu gibi döndürür; tekrar uygulanabilir.
    /// WPF gömme/yalıtım işaretlerini (LRE, LRI) yok saydığı için bu ikisi kullanılır.
    /// </summary>
    public static string KeepLtr(string s) => !_state.Language.RightToLeft ? s
        : LatinWithNumber.Replace(s.Replace("\u200E", "").Replace("\u200F", ""), m =>
            m.Value.Any(char.IsAsciiDigit) && m.Value.Any(c => c == '%' || char.IsAsciiLetter(c)) ? "\u200E" + m.Value + "\u200F" : m.Value);

    /// <summary>Tümü soldan sağa okunan özel ad (ekran kartı, disk "C: (OS)", işlem adı): sağdan sola dillerde sırası korunur.</summary>
    public static string LtrName(string s) => _state.Language.RightToLeft && s.Length > 0 ? "\u200E" + s + "\u200E" : s;

    /// <summary>
    /// Metin çiziminde kullanılacak dil. Arapça dil etiketiyle WPF rakamları sağdan sola sayı gibi dizer ("GB 31.6 / GB 28") ve
    /// bazılarını Arap-Hint rakamına çevirir; bu yüzden orada en-US verilir. Harflerin birleşmesini etkilemez.
    /// </summary>
    public static CultureInfo TextCulture => _state.Language.RightToLeft ? CultureInfo.GetCultureInfo("en-US") : _state.Culture;

    /// <summary>Çevrilecek metni işaretler, değiştirmeden döndürür (statik tablolar ve veritabanına yazılan sabit metinler için).</summary>
    public static string N(string source) => source;

    /// <summary>Cümle içinde geçen işlem adı: dilin kuralına göre küçük harfle başlar (Almancada adlar büyük kalır).</summary>
    public static string InSentence(string s) => _state.Language.Code == "de" ? s : s.ToLower(_state.Culture);

    /// <summary>Bir dilin tüm çevirileri (testler ve araçlar için).</summary>
    public static IReadOnlyDictionary<string, string> Load(string code)
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream($"PcSaglik.Strings.{code}.json")
                           ?? throw new InvalidOperationException($"Dil dosyası bulunamadı: {code}");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    /// <summary>Çoğul seçeneklerini çözer ve değerleri yerleştirir.</summary>
    public static string Render(string template, object?[] args, string language, CultureInfo culture) =>
        string.Format(culture, template.Contains('|') ? ResolvePlurals(template, args, language) : template, args);

    private static string ResolvePlurals(string template, object?[] args, string language)
    {
        var sb = new StringBuilder(template.Length);
        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] == '{')
            {
                var end = template.IndexOf('}', i);
                var bar = template.IndexOf('|', i);
                if (end > 0 && bar > i && bar < end && int.TryParse(template.AsSpan(i + 1, bar - i - 1), NumberStyles.None,
                        CultureInfo.InvariantCulture, out var index) && index < args.Length)
                {
                    var forms = template[(bar + 1)..end].Split('|');
                    sb.Append(forms[Math.Min(PluralForm(language, args[index]), forms.Length - 1)]);
                    i = end;
                    continue;
                }
            }
            sb.Append(template[i]);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Çoğul biçimi sırası. en/es/pt/de/hi: tekil, çoğul. fr: 0–1 tekil. ru: 1 / 2–4 / 5+. ar: 1 / 2 / 3–10 / diğer. ja/zh: tek biçim.
    /// </summary>
    public static int PluralForm(string language, object? value)
    {
        double v;
        try { v = Math.Abs(Convert.ToDouble(value, CultureInfo.InvariantCulture)); }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException) { return int.MaxValue; }
        var whole = v == Math.Floor(v);
        var n = (long)Math.Min(v, 1e15);
        switch (language)
        {
            case "ja" or "zh": return 0;
            case "fr": return v < 2 ? 0 : 1;
            case "ru":
                if (!whole) return 1;
                if (n % 10 == 1 && n % 100 != 11) return 0;
                return n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? 1 : 2;
            case "ar":
                if (whole && n == 1) return 0;
                if (whole && n == 2) return 1;
                return n % 100 is >= 3 and <= 10 ? 2 : 3;
            default: return v == 1 ? 0 : 1;
        }
    }

    private static CultureInfo CreateCulture(AppLanguage lang)
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo(lang.CultureName).Clone();
        if (lang.RightToLeft)
        {
            // Sayılar soldan sağa ve Latin rakamlarıyla yazılır; ayraçlar da rakamlarla uyumlu olsun.
            c.NumberFormat = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        }
        return CultureInfo.ReadOnly(c);
    }

    private static (string Code, string Symbol) ReadWindowsCurrency()
    {
        try
        {
            var r = RegionInfo.CurrentRegion;
            return r.ISOCurrencySymbol switch { "TRY" => ("TRY", "TL"), "" or null => ("USD", "$"), var c => (c, r.CurrencySymbol) };
        }
        catch (ArgumentException) { return ("USD", "$"); }
    }
}

/// <summary>
/// <see cref="L.F"/> için metin toplayıcı: <c>$"{n} dosya"</c> ifadesinden <c>"{0} dosya"</c> anahtarını ve değerleri çıkarır.
/// </summary>
[InterpolatedStringHandler]
public readonly struct LocalizedText(int literalLength, int formattedCount)
{
    private readonly StringBuilder _key = new(literalLength + formattedCount * 4);
    private readonly List<object?> _args = new(formattedCount);

    public string Key => _key.ToString();
    public object?[] Arguments => [.. _args];

    public void AppendLiteral(string s) => _key.Append(s.Replace("{", "{{").Replace("}", "}}"));

    public void AppendFormatted<T>(T value, string? format = null)
    {
        _key.Append('{').Append(_args.Count);
        if (format is not null) _key.Append(':').Append(format);
        _key.Append('}');
        _args.Add(value);
    }
}
