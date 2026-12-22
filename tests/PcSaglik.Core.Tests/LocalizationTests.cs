using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using PcSaglik.Core.Localization;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Tests;

/// <summary>Dili değiştiren testler başka testlerle aynı anda çalışmamalı (dil uygulama genelinde tektir).</summary>
[CollectionDefinition("Dil", DisableParallelization = true)]
public sealed class LanguageCollection;

/// <summary>Çeviri dosyalarının tamlığı ve biçimi. Dil değiştirmez.</summary>
public partial class TranslationFileTests
{
    public static TheoryData<string> Codes =>
        new(L.Languages.Where(l => l.Code != L.SourceLanguage).Select(l => l.Code));

    [Fact]
    public void Turkish_plus_ten_languages_are_offered()
    {
        Assert.Equal(11, L.Languages.Count);
        Assert.Equal(["ar"], L.Languages.Where(l => l.RightToLeft).Select(l => l.Code));
        Assert.All(L.Languages, l => Assert.Equal(l.CultureName, CultureInfo.GetCultureInfo(l.CultureName).Name));
    }

    /// <summary>Kodda ve ekranlarda geçen her metnin çevirisi olmalı; kullanılmayan çeviri de kalmamalı.</summary>
    [Theory, MemberData(nameof(Codes))]
    public void Every_source_text_is_translated_and_nothing_is_left_over(string code)
    {
        var table = L.Load(code);
        Assert.Empty(SourceTexts.Value.Except(table.Keys));
        Assert.Empty(table.Keys.Except(SourceTexts.Value));
        Assert.All(table, p => Assert.False(string.IsNullOrWhiteSpace(p.Value), $"{code}: boş çeviri: {p.Key}"));
    }

    [Theory, MemberData(nameof(Codes))]
    public void Placeholders_match_the_source(string code) =>
        Assert.All(L.Load(code), p => Assert.True(
            Indexes(p.Key).SetEquals(Indexes(p.Value)), $"{code}: {p.Key} → {p.Value}"));

    [Theory, MemberData(nameof(Codes))]
    public void Plural_choices_have_the_number_of_forms_the_language_needs(string code)
    {
        var expected = code switch { "ru" => 3, "ar" => 4, "ja" or "zh" => 0, _ => 2 };
        Assert.All(L.Load(code), p => Assert.All(PluralPattern().Matches(p.Value),
            m => Assert.True(m.Value.Count(c => c == '|') == expected, $"{code}: {p.Value}")));
    }

    /// <summary>Bozuk bir biçim ekranda çökme demektir: her şablon gerçek değerlerle bir kez üretilir.</summary>
    [Theory, MemberData(nameof(Codes))]
    public void Every_template_can_be_rendered(string code)
    {
        var culture = CultureInfo.GetCultureInfo(L.Find(code)!.CultureName);
        foreach (var (key, value) in L.Load(code).Where(p => Indexes(p.Key).Count > 0))
        {
            var args = Enumerable.Range(0, Indexes(key).Max() + 1).Select(i => Sample(key, i)).ToArray();
            var text = L.Render(value, args, code, culture);
            Assert.False(text.Contains('|') && !key.Contains('|'), $"{code}: çoğul çözülmedi: {text}");
        }
    }

    [Fact]
    public void Leading_and_trailing_spaces_are_kept_because_texts_are_joined()
    {
        foreach (var code in L.Languages.Skip(1).Select(l => l.Code))
            Assert.All(L.Load(code), p =>
            {
                Assert.Equal(p.Key.StartsWith('\n'), p.Value.StartsWith('\n'));
                Assert.Equal(p.Key.StartsWith(' '), p.Value.StartsWith(' '));
            });
    }

    private static HashSet<int> Indexes(string s) =>
        [.. IndexPattern().Matches(s.Replace("{{", "").Replace("}}", "")).Select(m => int.Parse(m.Groups[1].Value))];

    /// <summary>Yer tutucunun biçimine uygun örnek değer.</summary>
    private static object Sample(string key, int index)
    {
        var format = Regex.Match(key, $@"\{{{index}:([^}}]*)\}}").Groups[1].Value;
        if (format.StartsWith('X')) return unchecked((int)0x8000FFFF);
        if (format == @"h\:mm") return TimeSpan.FromMinutes(95);
        if (format.Contains(@"HH\:mm")) return new TimeOnly(23, 30);
        if (Regex.IsMatch(format, "[dMyH]")) return new DateTime(2026, 7, 15, 9, 5, 0);
        return 3;
    }

    [GeneratedRegex(@"\{(\d+)[:}|]")] private static partial Regex IndexPattern();
    [GeneratedRegex(@"\{\d+\|[^}]*\}")] private static partial Regex PluralPattern();
    [GeneratedRegex(@"\{l:T '((?:\\.|[^'\\])*)'\}")] private static partial Regex XamlPattern();

    // ---- Kaynaktaki metinler ----

    private static readonly Lazy<HashSet<string>> SourceTexts = new(() =>
    {
        var found = new HashSet<string>();
        var src = Path.Combine(ProjectRoot(), "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories))
        {
            var parts = file.Split(Path.DirectorySeparatorChar);
            if (parts.Contains("obj") || parts.Contains("bin")) continue;
            if (file.EndsWith(".xaml", StringComparison.Ordinal))
            {
                foreach (Match m in XamlPattern().Matches(File.ReadAllText(file)))
                {
                    var key = Regex.Replace(WebUtility.HtmlDecode(m.Groups[1].Value), @"\\(.)", "$1");
                    found.Add(key.StartsWith("{}", StringComparison.Ordinal) ? key[2..] : key);
                }
            }
            else if (file.EndsWith(".cs", StringComparison.Ordinal))
            {
                foreach (var call in CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                    if (call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "L" }, Name.Identifier.Text: "T" or "F" or "N" })
                        foreach (var key in Keys(call.ArgumentList.Arguments[0].Expression))
                            found.Add(key);
            }
        }
        found.Remove("");
        return found;
    });

    /// <summary>Bir L.T/L.F/L.N çağrısındaki sabit metin(ler). Değişken verilen çağrılar atlanır (metin L.N ile işaretlenmiştir).</summary>
    private static IEnumerable<string> Keys(ExpressionSyntax e)
    {
        switch (e)
        {
            case ParenthesizedExpressionSyntax p: return Keys(p.Expression);
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } c: return Keys(c.Left).Concat(Keys(c.Right));
            case ConditionalExpressionSyntax c: return Keys(c.WhenTrue).Concat(Keys(c.WhenFalse));
        }
        var parts = Flatten(e).ToList();
        if (!parts.All(p => p is InterpolatedStringExpressionSyntax || p.IsKind(SyntaxKind.StringLiteralExpression))) return [];
        var interpolated = parts.Any(p => p is InterpolatedStringExpressionSyntax);
        var key = new StringBuilder();
        var n = 0;
        foreach (var part in parts)
        {
            if (part is LiteralExpressionSyntax lit) { key.Append(interpolated ? Escape(lit.Token.ValueText) : lit.Token.ValueText); continue; }
            foreach (var c in ((InterpolatedStringExpressionSyntax)part).Contents)
            {
                if (c is InterpolatedStringTextSyntax t) key.Append(Escape(t.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}")));
                else if (c is InterpolationSyntax hole)
                    key.Append('{').Append(n++).Append(hole.FormatClause is { } f ? ":" + f.FormatStringToken.ValueText : "").Append('}');
            }
        }
        return [key.ToString()];

        static string Escape(string s) => s.Replace("{", "{{").Replace("}", "}}");
        static IEnumerable<ExpressionSyntax> Flatten(ExpressionSyntax x) =>
            x is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } b ? Flatten(b.Left).Concat(Flatten(b.Right)) : [x];
    }

    private static string ProjectRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}

public class PluralAndResolveTests
{
    [Theory]
    [InlineData("en", 1, 0)] [InlineData("en", 0, 1)] [InlineData("en", 2, 1)]
    [InlineData("fr", 0, 0)] [InlineData("fr", 1, 0)] [InlineData("fr", 2, 1)]
    [InlineData("ru", 1, 0)] [InlineData("ru", 3, 1)] [InlineData("ru", 5, 2)] [InlineData("ru", 11, 2)]
    [InlineData("ru", 12, 2)] [InlineData("ru", 21, 0)] [InlineData("ru", 22, 1)] [InlineData("ru", 111, 2)]
    [InlineData("ar", 1, 0)] [InlineData("ar", 2, 1)] [InlineData("ar", 7, 2)] [InlineData("ar", 11, 3)] [InlineData("ar", 103, 2)]
    [InlineData("ja", 5, 0)]
    public void Plural_form_follows_the_language(string code, int n, int form) => Assert.Equal(form, L.PluralForm(code, n));

    [Fact]
    public void Plural_choice_is_resolved_together_with_the_value()
    {
        var en = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("1 file", L.Render("{0:N0} {0|file|files}", [1], "en", en));
        Assert.Equal("1,200 files", L.Render("{0:N0} {0|file|files}", [1200], "en", en));
    }

    [Theory]
    [InlineData("de", "tr-TR", "de")]     // seçim Windows'tan önce gelir
    [InlineData("auto", "fr-CA", "fr")]
    [InlineData("auto", "zh-TW", "zh")]
    [InlineData("auto", "tr-TR", "tr")]
    [InlineData("auto", "sv-SE", "en")]   // desteklenmeyen Windows dili
    [InlineData("xx", "ja-JP", "ja")]     // bozuk ayar
    [InlineData(null, "pt-BR", "pt")]
    public void Setting_is_resolved_to_a_supported_language(string? setting, string windows, string expected) =>
        Assert.Equal(expected, L.Resolve(setting, CultureInfo.GetCultureInfo(windows)));

    [Fact]
    public void Unknown_language_setting_falls_back_to_auto()
    {
        var s = new AppSettings();
        Assert.Equal(L.Auto, s.General.Language);
        s.General.Language = "klingon";
        Assert.Equal(L.Auto, s.Normalize().General.Language);
        s.General.Language = "ja";
        Assert.Equal("ja", s.Normalize().General.Language);
    }
}

[Collection("Dil")]
public sealed class LanguageSwitchTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture, _ui = CultureInfo.CurrentUICulture;
    private readonly CultureInfo? _default = CultureInfo.DefaultThreadCurrentCulture, _defaultUi = CultureInfo.DefaultThreadCurrentUICulture;

    public void Dispose()
    {
        L.Set("tr");
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _ui;
        CultureInfo.DefaultThreadCurrentCulture = _default;
        CultureInfo.DefaultThreadCurrentUICulture = _defaultUi;
    }

    [Fact]
    public void Texts_follow_the_selected_language()
    {
        Assert.Equal("Kaydet", L.T("Kaydet"));
        L.Set("en");
        Assert.Equal("Save", L.T("Kaydet"));
        L.Set("de");
        Assert.Equal("Speichern", L.T("Kaydet"));
        L.Set("tr");
        Assert.Equal("Kaydet", L.T("Kaydet"));
    }

    [Fact]
    public void Missing_translation_shows_the_Turkish_text_and_is_recorded()
    {
        L.Set("en");
        Assert.Equal("Çevrilmemiş metin", L.T("Çevrilmemiş metin"));
        Assert.Contains("Çevrilmemiş metin", L.Missing);
        Assert.Equal("Steam", L.Maybe("Steam"));
        Assert.DoesNotContain("Steam", L.Missing);
    }

    [Fact]
    public void Same_word_with_different_meaning_is_translated_separately_and_the_suffix_is_never_shown()
    {
        Assert.Equal("Kapat", L.T("Kapat##bilgisayar"));
        L.Set("en");
        Assert.Equal("Close", L.T("Kapat"));
        Assert.Equal("Shut down", L.T("Kapat##bilgisayar"));
        Assert.All(L.Languages.Skip(1), l => Assert.All(L.Load(l.Code).Values, v => Assert.DoesNotContain("##", v)));
    }

    [Fact]
    public void Built_in_category_names_are_stored_in_Turkish_and_shown_in_the_selected_language()
    {
        L.Set("en");
        var c = new UsageCategory { Name = "Eğlence" };
        Assert.Equal(L.T("Eğlence"), c.DisplayName);
        Assert.NotEqual("Eğlence", c.DisplayName);
        Assert.Equal("Eğlence", UsageCategory.ToStoredName(c.DisplayName));
        Assert.Equal("My games", UsageCategory.ToStoredName("My games"));
        Assert.Equal("My games", new UsageCategory { Name = "My games" }.DisplayName);
    }

    [Fact]
    public void Arabic_uses_latin_digits_and_gregorian_dates()
    {
        L.Set("ar");
        Assert.Equal("1,234.5", 1234.5.ToString("N1", L.Culture));
        Assert.Contains("2026", new DateTime(2026, 7, 15).ToString("d MMMM yyyy", L.Culture));
    }

    [Fact]
    public void Latin_text_with_numbers_keeps_its_order_in_right_to_left_languages_only()
    {
        static string Ltr(string s) => "\u200E" + s + "\u200F";
        Assert.Equal("53 °C", Format.Temperature(53));
        L.Set("ar");
        Assert.Equal(Ltr("53 °C"), Format.Temperature(53));
        Assert.Equal(Ltr("28 GB / 31.6 GB"), L.KeepLtr("28 GB / 31.6 GB"));
        Assert.Equal(Ltr("53 °C • NVIDIA GeForce RTX 4080 Laptop GPU"), L.KeepLtr(Format.Temperature(53) + " • NVIDIA GeForce RTX 4080 Laptop GPU"));
        Assert.Equal(Ltr("45%"), L.KeepLtr("45%"));
        Assert.Equal(Format.Bytes(4096), L.KeepLtr(Format.Bytes(4096))); // iki kez uygulanınca işaret çoğalmaz
        Assert.Equal("12:45 · Windows", L.KeepLtr("12:45 · Windows")); // yalnız sayı veya yalnız ad: işaret gerekmez
        Assert.Equal("\u200EC: (OS)\u200E", L.LtrName("C: (OS)"));
        L.Set("en");
        Assert.Equal("C: (OS)", L.LtrName("C: (OS)"));
        Assert.Equal("53 °C", Format.Temperature(53));
    }
}
