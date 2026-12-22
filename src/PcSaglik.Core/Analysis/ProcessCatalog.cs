using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Analysis;

/// <summary>Bilinen bir işlemin ne olduğu ve kapatılmasının güvenli olup olmadığı.</summary>
/// <param name="IsSystem">Windows'un parçası: kapatılmamalı.</param>
public sealed record ProcessDescription(string What, bool IsSystem, string? Tip = null);

/// <summary>
/// Sık görülen işlemlerin açıklamaları: "Bu ne, neden çalışıyor?" sorusuna cevap.
/// Liste bilerek kısa tutuldu; bilinmeyen işlemler için genel bir açıklama döner.
/// </summary>
public static class ProcessCatalog
{
    private static readonly Dictionary<string, ProcessDescription> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows
        ["System"] = new(L.N("Windows çekirdeği (sürücüler ve donanım işlemleri)"), true, L.N("Sürekli yüksekse bir sürücü sorunu olabilir; sürücüleri güncelleyin.")),
        ["Memory Compression"] = new(L.N("Windows bellek sıkıştırma: RAM dolunca verileri sıkıştırarak yer açar"), true, L.N("Yüksekse bellek yetersiz demektir; açık uygulamaları azaltın.")),
        ["Registry"] = new(L.N("Windows kayıt defteri önbelleği"), true),
        ["svchost"] = new(L.N("Windows hizmet ana bilgisayarı (birçok Windows hizmeti bunun içinde çalışır)"), true, L.N("Kısa süreli yükselmeler (güncelleme, dizinleme) normaldir.")),
        ["dwm"] = new(L.N("Masaüstü Pencere Yöneticisi: ekrandaki her şeyi çizer"), true, L.N("Yüksek ekran yenileme hızı ve çok pencere bunu artırır.")),
        ["explorer"] = new(L.N("Dosya Gezgini, görev çubuğu ve Başlat menüsü"), true),
        ["csrss"] = new(L.N("Windows oturum altyapısı"), true),
        ["lsass"] = new(L.N("Windows oturum açma ve güvenlik hizmeti"), true),
        ["services"] = new(L.N("Windows hizmet denetleyicisi"), true),
        ["wininit"] = new(L.N("Windows başlatma işlemi"), true),
        ["winlogon"] = new(L.N("Windows oturum yönetimi"), true),
        ["smss"] = new(L.N("Windows oturum yöneticisi"), true),
        ["fontdrvhost"] = new(L.N("Windows yazı tipi sürücüsü"), true),
        ["sihost"] = new(L.N("Windows kabuk altyapısı"), true),
        ["ctfmon"] = new(L.N("Klavye düzeni ve giriş yöntemleri"), true),
        ["RuntimeBroker"] = new(L.N("Mağaza uygulamalarının izinlerini yöneten Windows işlemi"), true),
        ["SearchIndexer"] = new(L.N("Windows Arama dizinleyicisi: dosyaları hızlı arama için tarar"), true, L.N("Yeni çok dosya eklenince bir süre yüksek kalabilir, sonra düşer.")),
        ["SearchHost"] = new(L.N("Windows Arama arayüzü"), true),
        ["StartMenuExperienceHost"] = new(L.N("Başlat menüsü"), true),
        ["ShellExperienceHost"] = new(L.N("Windows kabuk arayüzü (bildirimler, takvim)"), true),
        ["TextInputHost"] = new(L.N("Dokunmatik klavye ve emoji paneli"), true),
        ["audiodg"] = new(L.N("Windows ses motoru (ses efektleri ve karıştırma)"), true, L.N("Ses efektleri/iyileştirmeleri yüksek CPU'ya yol açabilir.")),
        ["spoolsv"] = new(L.N("Yazdırma biriktiricisi"), true),
        ["WmiPrvSE"] = new(L.N("Windows yönetim araçları (WMI): uygulamalar sistem bilgisi okurken çalışır"), true),
        ["dllhost"] = new(L.N("Windows COM ana bilgisayarı (küçük resimler vb.)"), true),
        ["conhost"] = new(L.N("Komut satırı penceresi ana bilgisayarı"), true),
        ["taskhostw"] = new(L.N("Windows zamanlanmış görev ana bilgisayarı"), true),
        ["TiWorker"] = new(L.N("Windows Modül Yükleyici: güncellemeleri kurar"), true, L.N("Güncelleme sırasında yüksek olması normaldir; bitince düşer. Kapatmayın.")),
        ["TrustedInstaller"] = new(L.N("Windows güncelleme ve bileşen kurulumu"), true, L.N("Güncelleme sırasında normaldir.")),
        ["MoUsoCoreWorker"] = new(L.N("Windows Update tarayıcısı"), true, L.N("Güncelleme ararken kısa süre yüksek olabilir.")),
        ["wuauclt"] = new(L.N("Windows Update istemcisi"), true),
        ["MsMpEng"] = new(L.N("Microsoft Defender Antivirüs: tarama ve gerçek zamanlı koruma"), true, L.N("Tarama sırasında yüksek olur, bitince düşer. Kapatmayın; korumanız gider.")),
        ["MpDefenderCoreService"] = new(L.N("Microsoft Defender çekirdek hizmeti"), true),
        ["NisSrv"] = new(L.N("Microsoft Defender ağ koruması"), true),
        ["SecurityHealthService"] = new(L.N("Windows Güvenlik hizmeti"), true),
        ["SgrmBroker"] = new(L.N("Windows sistem bütünlüğü koruması"), true),
        ["CompPkgSrv"] = new(L.N("Windows bileşen paketi hizmeti"), true),
        ["vmmem"] = new(L.N("Sanal makine/WSL belleği (Linux için Windows Alt Sistemi, Docker)"), false, L.N("WSL veya Docker kullanmıyorsanız 'wsl --shutdown' ile kapatılabilir.")),
        ["vmmemWSL"] = new(L.N("WSL (Linux için Windows Alt Sistemi) belleği"), false, L.N("Kullanmıyorsanız 'wsl --shutdown' ile kapatılabilir.")),
        ["Widgets"] = new(L.N("Windows pencere öğeleri (haberler, hava durumu)"), false),
        ["PhoneExperienceHost"] = new(L.N("Telefon Bağlantısı"), false),
        ["OneDrive"] = new(L.N("OneDrive: dosyalarınızı buluta eşitler"), false, L.N("Büyük eşitleme sırasında yüksek olur; geçici olarak duraklatılabilir.")),
        ["MicrosoftEdgeUpdate"] = new(L.N("Edge güncelleyicisi"), false),
        ["msedge"] = new(L.N("Microsoft Edge tarayıcısı (her sekme ayrı işlem)"), false, L.N("Kullanmadığınız sekmeleri kapatın; Edge'in 'uyku sekmeleri' özelliği belleği azaltır.")),
        ["msedgewebview2"] = new(L.N("Edge WebView2: başka uygulamaların içindeki web görünümleri"), false),
        // Tarayıcılar ve sık uygulamalar
        ["chrome"] = new(L.N("Google Chrome tarayıcısı (her sekme ve eklenti ayrı işlem)"), false, L.N("Kullanmadığınız sekmeleri ve eklentileri kapatın; Ayarlar → Performans → Bellek Tasarrufu'nu açın.")),
        ["firefox"] = new(L.N("Mozilla Firefox tarayıcısı"), false, L.N("Kullanmadığınız sekmeleri kapatın.")),
        ["opera"] = new(L.N("Opera tarayıcısı"), false),
        ["brave"] = new(L.N("Brave tarayıcısı"), false),
        ["Discord"] = new(L.N("Discord sohbet uygulaması"), false, L.N("Donanım hızlandırma ve oyun içi katman kaynak kullanır.")),
        ["Spotify"] = new(L.N("Spotify müzik uygulaması"), false),
        ["Teams"] = new("Microsoft Teams", false),
        ["ms-teams"] = new("Microsoft Teams", false),
        ["Zoom"] = new(L.N("Zoom görüntülü görüşme"), false),
        ["slack"] = new("Slack", false),
        ["WhatsApp"] = new(L.N("WhatsApp masaüstü"), false),
        ["Telegram"] = new(L.N("Telegram masaüstü"), false),
        ["steam"] = new(L.N("Steam oyun istemcisi"), false, L.N("Kullanmıyorsanız kapatılabilir; indirme/güncelleme sırasında disk ve ağ kullanır.")),
        ["steamwebhelper"] = new(L.N("Steam arayüzü (web tabanlı)"), false),
        ["EpicGamesLauncher"] = new(L.N("Epic Games başlatıcısı"), false),
        ["EADesktop"] = new(L.N("EA uygulaması"), false),
        ["Overwolf"] = new(L.N("Overwolf oyun içi katman"), false),
        ["Medal"] = new(L.N("Medal oyun kaydı uygulaması"), false, L.N("Arka planda sürekli kayıt (tekrar oynatma) CPU/GPU kullanır.")),
        ["obs64"] = new(L.N("OBS Studio (kayıt/yayın)"), false),
        ["Code"] = new("Visual Studio Code", false, L.N("Eklentiler ve dil sunucuları ek işlemler başlatır.")),
        ["devenv"] = new("Visual Studio", false),
        ["MSBuild"] = new(L.N("Derleme aracı (Visual Studio/.NET)"), false, L.N("Derleme bitince düşer.")),
        ["VBCSCompiler"] = new(L.N(".NET derleyici sunucusu (derlemeleri hızlandırır)"), false, L.N("Derleme bittikten birkaç dakika sonra kendiliğinden kapanır.")),
        ["cl"] = new(L.N("C/C++ derleyicisi (Visual Studio)"), false, L.N("Derleme sırasında çok bellek kullanması normaldir.")),
        ["link"] = new(L.N("C/C++ bağlayıcısı (Visual Studio)"), false),
        ["UnrealEditor"] = new(L.N("Unreal Engine düzenleyicisi"), false, L.N("Büyük projelerde çok bellek ve GPU kullanır.")),
        ["UnrealEditor-Cmd"] = new(L.N("Unreal Engine komut satırı aracı (derleme, gölgelendirici, paketleme)"), false, L.N("İş bitince kapanır.")),
        ["ShaderCompileWorker"] = new(L.N("Unreal Engine gölgelendirici derleyicisi"), false, L.N("Gölgelendiriciler derlenirken işlemciyi yoğun kullanır; bitince kapanır.")),
        ["ChatGPT"] = new(L.N("ChatGPT masaüstü uygulaması"), false),
        ["claude"] = new(L.N("Claude masaüstü uygulaması"), false),
        ["esrv_svc"] = new(L.N("Intel sürücü ve destek yardımcısı hizmeti"), false),
        ["ipf_helper"] = new(L.N("Intel dinamik ayarlama (güç/ısı yönetimi) hizmeti"), true),
        ["Rider64"] = new("JetBrains Rider", false),
        ["Unity"] = new(L.N("Unity düzenleyicisi"), false),
        ["blender"] = new("Blender", false),
        ["dotnet"] = new(L.N(".NET uygulaması veya derleme aracı"), false),
        ["node"] = new(L.N("Node.js (geliştirme araçları, web sunucusu)"), false),
        ["python"] = new(L.N("Python betiği"), false),
        ["java"] = new(L.N("Java uygulaması"), false),
        ["javaw"] = new(L.N("Java uygulaması (ör. Minecraft)"), false),
        ["Photoshop"] = new("Adobe Photoshop", false),
        ["WINWORD"] = new("Microsoft Word", false),
        ["EXCEL"] = new("Microsoft Excel", false),
        ["POWERPNT"] = new("Microsoft PowerPoint", false),
        ["OUTLOOK"] = new("Microsoft Outlook", false),
        ["olk"] = new(L.N("Yeni Outlook"), false),
        // Sürücü/üretici yazılımları
        ["NVIDIA Broadcast"] = new(L.N("NVIDIA Broadcast (mikrofon/kamera efektleri)"), false, L.N("Efektler GPU kullanır; kullanmıyorsanız kapatılabilir.")),
        ["nvcontainer"] = new(L.N("NVIDIA sürücü yardımcı hizmetleri"), false),
        ["NVIDIA App"] = new(L.N("NVIDIA uygulaması (sürücü güncelleme, ayarlar)"), false),
        ["NVDisplay.Container"] = new(L.N("NVIDIA ekran sürücüsü hizmeti"), true),
        ["RtkAudUService64"] = new(L.N("Realtek ses sürücüsü hizmeti"), true),
        ["AsusOptimization"] = new(L.N("ASUS sistem hizmeti"), false),
        ["ArmouryCrate.Service"] = new(L.N("ASUS Armoury Crate hizmeti"), false),
        ["Cloudflare WARP"] = new("Cloudflare WARP VPN", false),
        ["ollama"] = new(L.N("Ollama (yerel yapay zekâ modelleri)"), false, L.N("Model çalışırken çok RAM/GPU kullanır; kullanmıyorsanız kapatılabilir.")),
        ["PcSaglikAsistani"] = new(L.N("Bu uygulama (PC Sağlık Asistanı)"), false),
    };

    public static ProcessDescription Describe(string processName)
    {
        var name = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        return Known.TryGetValue(name, out var d)
            ? d with { What = L.Maybe(d.What), Tip = d.Tip is { } tip ? L.Maybe(tip) : null }
            : new ProcessDescription(L.T("Tanınmayan uygulama. Ne olduğunu Görev Yöneticisi'nde sağ tık → 'Dosya konumunu aç' ile görebilirsiniz."), false);
    }

    public static bool IsKnown(string processName) => Known.ContainsKey(processName);
}
