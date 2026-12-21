namespace PcSaglik.Core.Ergonomics;

/// <summary>Hatırlatma metni. Tips: kısa, uygulanabilir öneriler. Consequences: olası sonuçlar (yalnızca uzun kullanım).</summary>
public sealed record ReminderText(
    string Title,
    string Message,
    IReadOnlyList<string> Tips,
    IReadOnlyList<string> Consequences,
    bool ShowStretchGuide = false);

/// <summary>Sağlıklı kullanım metinleri (Türkçe).</summary>
public static class ReminderContent
{
    public const string MedicalDisclaimer =
        "Bu bilgiler genel bilgilendirme amaçlıdır, tıbbi tavsiye değildir. Süren bir ağrı veya rahatsızlıkta bir sağlık uzmanına danışın.";

    /// <summary>1 dakikalık esneme rehberi: her adım ~10–15 sn.</summary>
    public static readonly IReadOnlyList<string> StretchGuide =
    [
        "Boyun: Başını yavaşça sağ omzuna doğru eğ, 10 sn tut; sonra sol tarafa.",
        "Omuzlar: Omuzlarını kulaklarına doğru kaldır, 3 sn tut, bırak. 5 kez tekrarla.",
        "Göğüs: Ellerini arkada birleştir, göğsünü öne açarak 10 sn tut.",
        "Bilekler: Kolunu öne uzat, diğer elinle parmaklarını nazikçe geriye çek, 10 sn; diğer el.",
        "Bel: Ayağa kalk, ellerini beline koy ve hafifçe geriye esne, 10 sn.",
        "Gözler: Pencereden en uzak noktaya 20 sn bak, birkaç kez bilinçli göz kırp.",
    ];

    public static ReminderText For(ReminderRequest r) => r.Kind switch
    {
        ReminderKind.Eye => new(
            "Gözlerini dinlendir (20-20-20)",
            "20 saniye boyunca en az 6 metre uzaktaki bir noktaya bak.",
            ["Birkaç kez bilinçli olarak göz kırp; ekrana bakarken göz kırpma sayısı azalır.",
             "Ekran parlaklığını ortam ışığına yakın tut."],
            []),
        ReminderKind.Posture => new(
            "Duruşunu kontrol et",
            "Sırtın dik ve destekli, omuzların gevşek, ayakların yerde mi?",
            ["Ekranın üst kenarı göz hizasında ya da biraz altında olmalı.",
             "Dirsekler yaklaşık 90°, bilekler düz olmalı.",
             "Ekran ile gözün arası yaklaşık bir kol boyu olmalı."],
            []),
        ReminderKind.Break => new(
            "Mola zamanı",
            "Bir süredir kesintisiz çalışıyorsun. Kalk, birkaç dakika hareket et.",
            ["Kısa bir yürüyüş kan dolaşımını hızlandırır ve odağı tazeler.",
             "Molada telefona değil, uzağa ve doğal ışığa bakmayı dene."],
            [],
            ShowStretchGuide: true),
        ReminderKind.Water => new(
            "Su içme zamanı",
            "Bir bardak su iç. Susuzluk yorgunluk ve baş ağrısı hissini artırabilir.",
            ["Masanda bir su şişesi bulundurmak hatırlamayı kolaylaştırır."],
            []),
        ReminderKind.Night => new(
            "Saat geç oldu",
            "Gece geç saatte ekran kullanımı uyku düzenini bozabilir.",
            ["Windows Gece Işığı'nı açarak mavi ışığı azalt (Ayarlar → Sistem → Ekran → Gece ışığı).",
             "Mümkünse yatmadan 30–60 dk önce ekranı bırak.",
             "Ekran parlaklığını düşür."],
            ["Uykuya dalmada gecikme", "Ertesi gün yorgunluk ve odak kaybı"]),
        ReminderKind.LongUse => LongUse(r.Tier),
        _ => new("Hatırlatma", "", [], []),
    };

    private static ReminderText LongUse(double hours)
    {
        var h = hours.ToString("0.#");
        if (hours >= 6)
            return new(
                $"{h} saattir kesintisiz ekran başındasın",
                "Bu çok uzun bir süre. Şimdi en az 10–15 dakikalık gerçek bir mola vermen önerilir.",
                ["Ayağa kalk, birkaç dakika yürü ve su iç.",
                 "Gözlerini kapatıp 1 dakika dinlendir.",
                 "Bugün kalan işleri daha kısa bloklara böl (ör. 50 dk çalışma + 10 dk mola)."],
                ["Belirgin göz yorgunluğu, kuruluk ve bulanık görme",
                 "Boyun, omuz ve bel ağrısı; uzun vadede duruş bozuklukları",
                 "Bilek ve parmaklarda zorlanma",
                 "Uzun süre hareketsizliğe bağlı dolaşım yavaşlaması",
                 "Belirgin odak ve karar kalitesi düşüşü"],
                ShowStretchGuide: true);
        if (hours >= 4)
            return new(
                $"{h} saattir kesintisiz ekran başındasın",
                "Verimin ve vücudun bir molayı hak ediyor. 5–10 dakika ekrandan uzaklaş.",
                ["Aşağıdaki 1 dakikalık esneme rehberini uygula.",
                 "Bir bardak su iç, mümkünse pencereyi aç."],
                ["Göz yorgunluğu ve kuruluğu",
                 "Boyun ve bel ağrısı",
                 "Bilek sorunları (uzun süreli klavye/fare kullanımı)",
                 "Odak kaybı ve hata yapma eğiliminde artış"],
                ShowStretchGuide: true);
        return new(
            $"{h} saattir kesintisiz ekran başındasın",
            "Kısa bir mola ve birkaç esneme hareketi, kalan çalışmanı daha verimli kılar.",
            ["Aşağıdaki 1 dakikalık esneme rehberini dene.",
             "20 saniye uzağa bak, birkaç kez göz kırp."],
            ["Göz yorgunluğu ve kuruluğu",
             "Boyun ve omuzlarda gerginlik",
             "Odakta azalma"],
            ShowStretchGuide: true);
    }

    public static string KindName(ReminderKind kind) => kind switch
    {
        ReminderKind.Eye => "Göz (20-20-20)",
        ReminderKind.Posture => "Duruş",
        ReminderKind.Break => "Mola",
        ReminderKind.Water => "Su",
        ReminderKind.LongUse => "Uzun kullanım",
        ReminderKind.Night => "Gece kullanımı",
        _ => kind.ToString(),
    };
}
