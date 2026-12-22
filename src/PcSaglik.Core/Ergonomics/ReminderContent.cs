using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Ergonomics;

/// <summary>Hatırlatma metni. Tips: kısa, uygulanabilir öneriler. Consequences: olası sonuçlar (yalnızca uzun kullanım).</summary>
public sealed record ReminderText(
    string Title,
    string Message,
    IReadOnlyList<string> Tips,
    IReadOnlyList<string> Consequences,
    bool ShowStretchGuide = false);

/// <summary>Sağlıklı kullanım metinleri (seçili dilde).</summary>
public static class ReminderContent
{
    public static string MedicalDisclaimer =>
        L.T("Bu bilgiler genel bilgilendirme amaçlıdır, tıbbi tavsiye değildir. Süren bir ağrı veya rahatsızlıkta bir sağlık uzmanına danışın.");

    /// <summary>1 dakikalık esneme rehberi: her adım ~10–15 sn.</summary>
    public static IReadOnlyList<string> StretchGuide =>
    [
        L.T("Boyun: Başını yavaşça sağ omzuna doğru eğ, 10 sn tut; sonra sol tarafa."),
        L.T("Omuzlar: Omuzlarını kulaklarına doğru kaldır, 3 sn tut, bırak. 5 kez tekrarla."),
        L.T("Göğüs: Ellerini arkada birleştir, göğsünü öne açarak 10 sn tut."),
        L.T("Bilekler: Kolunu öne uzat, diğer elinle parmaklarını nazikçe geriye çek, 10 sn; diğer el."),
        L.T("Bel: Ayağa kalk, ellerini beline koy ve hafifçe geriye esne, 10 sn."),
        L.T("Gözler: Pencereden en uzak noktaya 20 sn bak, birkaç kez bilinçli göz kırp."),
    ];

    public static ReminderText For(ReminderRequest r) => r.Kind switch
    {
        ReminderKind.Eye => new(
            L.T("Gözlerini dinlendir (20-20-20)"),
            L.T("20 saniye boyunca en az 6 metre uzaktaki bir noktaya bak."),
            [L.T("Birkaç kez bilinçli olarak göz kırp; ekrana bakarken göz kırpma sayısı azalır."),
             L.T("Ekran parlaklığını ortam ışığına yakın tut.")],
            []),
        ReminderKind.Posture => new(
            L.T("Duruşunu kontrol et"),
            L.T("Sırtın dik ve destekli, omuzların gevşek, ayakların yerde mi?"),
            [L.T("Ekranın üst kenarı göz hizasında ya da biraz altında olmalı."),
             L.T("Dirsekler yaklaşık 90°, bilekler düz olmalı."),
             L.T("Ekran ile gözün arası yaklaşık bir kol boyu olmalı.")],
            []),
        ReminderKind.Break => new(
            L.T("Mola zamanı"),
            L.T("Bir süredir kesintisiz çalışıyorsun. Kalk, birkaç dakika hareket et."),
            [L.T("Kısa bir yürüyüş kan dolaşımını hızlandırır ve odağı tazeler."),
             L.T("Molada telefona değil, uzağa ve doğal ışığa bakmayı dene.")],
            [],
            ShowStretchGuide: true),
        ReminderKind.Water => new(
            L.T("Su içme zamanı"),
            L.T("Bir bardak su iç. Susuzluk yorgunluk ve baş ağrısı hissini artırabilir."),
            [L.T("Masanda bir su şişesi bulundurmak hatırlamayı kolaylaştırır.")],
            []),
        ReminderKind.Night => new(
            L.T("Saat geç oldu"),
            L.T("Gece geç saatte ekran kullanımı uyku düzenini bozabilir."),
            [L.T("Windows Gece Işığı'nı açarak mavi ışığı azalt (Ayarlar → Sistem → Ekran → Gece ışığı)."),
             L.T("Mümkünse yatmadan 30–60 dk önce ekranı bırak."),
             L.T("Ekran parlaklığını düşür.")],
            [L.T("Uykuya dalmada gecikme"), L.T("Ertesi gün yorgunluk ve odak kaybı")]),
        ReminderKind.LongUse => LongUse(r.Tier),
        _ => new(L.T("Hatırlatma"), "", [], []),
    };

    private static ReminderText LongUse(double hours)
    {
        var h = hours.ToString("0.#");
        if (hours >= 6)
            return new(
                L.F($"{h} saattir kesintisiz ekran başındasın"),
                L.T("Bu çok uzun bir süre. Şimdi en az 10–15 dakikalık gerçek bir mola vermen önerilir."),
                [L.T("Ayağa kalk, birkaç dakika yürü ve su iç."),
                 L.T("Gözlerini kapatıp 1 dakika dinlendir."),
                 L.T("Bugün kalan işleri daha kısa bloklara böl (ör. 50 dk çalışma + 10 dk mola).")],
                [L.T("Belirgin göz yorgunluğu, kuruluk ve bulanık görme"),
                 L.T("Boyun, omuz ve bel ağrısı; uzun vadede duruş bozuklukları"),
                 L.T("Bilek ve parmaklarda zorlanma"),
                 L.T("Uzun süre hareketsizliğe bağlı dolaşım yavaşlaması"),
                 L.T("Belirgin odak ve karar kalitesi düşüşü")],
                ShowStretchGuide: true);
        if (hours >= 4)
            return new(
                L.F($"{h} saattir kesintisiz ekran başındasın"),
                L.T("Verimin ve vücudun bir molayı hak ediyor. 5–10 dakika ekrandan uzaklaş."),
                [L.T("Aşağıdaki 1 dakikalık esneme rehberini uygula."),
                 L.T("Bir bardak su iç, mümkünse pencereyi aç.")],
                [L.T("Göz yorgunluğu ve kuruluğu"),
                 L.T("Boyun ve bel ağrısı"),
                 L.T("Bilek sorunları (uzun süreli klavye/fare kullanımı)"),
                 L.T("Odak kaybı ve hata yapma eğiliminde artış")],
                ShowStretchGuide: true);
        return new(
            L.F($"{h} saattir kesintisiz ekran başındasın"),
            L.T("Kısa bir mola ve birkaç esneme hareketi, kalan çalışmanı daha verimli kılar."),
            [L.T("Aşağıdaki 1 dakikalık esneme rehberini dene."),
             L.T("20 saniye uzağa bak, birkaç kez göz kırp.")],
            [L.T("Göz yorgunluğu ve kuruluğu"),
             L.T("Boyun ve omuzlarda gerginlik"),
             L.T("Odakta azalma")],
            ShowStretchGuide: true);
    }

    public static string KindName(ReminderKind kind) => kind switch
    {
        ReminderKind.Eye => L.T("Göz (20-20-20)"),
        ReminderKind.Posture => L.T("Duruş"),
        ReminderKind.Break => L.T("Mola"),
        ReminderKind.Water => L.T("Su"),
        ReminderKind.LongUse => L.T("Uzun kullanım"),
        ReminderKind.Night => L.T("Gece kullanımı"),
        _ => kind.ToString(),
    };
}
