namespace PcSaglik.Core.Analysis;

/// <summary>Bilinen bir işlemin ne olduğu ve kapatılmasının güvenli olup olmadığı.</summary>
/// <param name="IsSystem">Windows'un parçası: kapatılmamalı.</param>
public sealed record ProcessDescription(string What, bool IsSystem, string? Tip = null);

/// <summary>
/// Sık görülen işlemlerin Türkçe açıklamaları: "Bu ne, neden çalışıyor?" sorusuna cevap.
/// Liste bilerek kısa tutuldu; bilinmeyen işlemler için genel bir açıklama döner.
/// </summary>
public static class ProcessCatalog
{
    private static readonly Dictionary<string, ProcessDescription> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows
        ["System"] = new("Windows çekirdeği (sürücüler ve donanım işlemleri)", true, "Sürekli yüksekse bir sürücü sorunu olabilir; sürücüleri güncelleyin."),
        ["Memory Compression"] = new("Windows bellek sıkıştırma: RAM dolunca verileri sıkıştırarak yer açar", true, "Yüksekse bellek yetersiz demektir; açık uygulamaları azaltın."),
        ["Registry"] = new("Windows kayıt defteri önbelleği", true),
        ["svchost"] = new("Windows hizmet ana bilgisayarı (birçok Windows hizmeti bunun içinde çalışır)", true, "Kısa süreli yükselmeler (güncelleme, dizinleme) normaldir."),
        ["dwm"] = new("Masaüstü Pencere Yöneticisi: ekrandaki her şeyi çizer", true, "Yüksek ekran yenileme hızı ve çok pencere bunu artırır."),
        ["explorer"] = new("Dosya Gezgini, görev çubuğu ve Başlat menüsü", true),
        ["csrss"] = new("Windows oturum altyapısı", true),
        ["lsass"] = new("Windows oturum açma ve güvenlik hizmeti", true),
        ["services"] = new("Windows hizmet denetleyicisi", true),
        ["wininit"] = new("Windows başlatma işlemi", true),
        ["winlogon"] = new("Windows oturum yönetimi", true),
        ["smss"] = new("Windows oturum yöneticisi", true),
        ["fontdrvhost"] = new("Windows yazı tipi sürücüsü", true),
        ["sihost"] = new("Windows kabuk altyapısı", true),
        ["ctfmon"] = new("Klavye düzeni ve giriş yöntemleri", true),
        ["RuntimeBroker"] = new("Mağaza uygulamalarının izinlerini yöneten Windows işlemi", true),
        ["SearchIndexer"] = new("Windows Arama dizinleyicisi: dosyaları hızlı arama için tarar", true, "Yeni çok dosya eklenince bir süre yüksek kalabilir, sonra düşer."),
        ["SearchHost"] = new("Windows Arama arayüzü", true),
        ["StartMenuExperienceHost"] = new("Başlat menüsü", true),
        ["ShellExperienceHost"] = new("Windows kabuk arayüzü (bildirimler, takvim)", true),
        ["TextInputHost"] = new("Dokunmatik klavye ve emoji paneli", true),
        ["audiodg"] = new("Windows ses motoru (ses efektleri ve karıştırma)", true, "Ses efektleri/iyileştirmeleri yüksek CPU'ya yol açabilir."),
        ["spoolsv"] = new("Yazdırma biriktiricisi", true),
        ["WmiPrvSE"] = new("Windows yönetim araçları (WMI): uygulamalar sistem bilgisi okurken çalışır", true),
        ["dllhost"] = new("Windows COM ana bilgisayarı (küçük resimler vb.)", true),
        ["conhost"] = new("Komut satırı penceresi ana bilgisayarı", true),
        ["taskhostw"] = new("Windows zamanlanmış görev ana bilgisayarı", true),
        ["TiWorker"] = new("Windows Modül Yükleyici: güncellemeleri kurar", true, "Güncelleme sırasında yüksek olması normaldir; bitince düşer. Kapatmayın."),
        ["TrustedInstaller"] = new("Windows güncelleme ve bileşen kurulumu", true, "Güncelleme sırasında normaldir."),
        ["MoUsoCoreWorker"] = new("Windows Update tarayıcısı", true, "Güncelleme ararken kısa süre yüksek olabilir."),
        ["wuauclt"] = new("Windows Update istemcisi", true),
        ["MsMpEng"] = new("Microsoft Defender Antivirüs: tarama ve gerçek zamanlı koruma", true, "Tarama sırasında yüksek olur, bitince düşer. Kapatmayın; korumanız gider."),
        ["MpDefenderCoreService"] = new("Microsoft Defender çekirdek hizmeti", true),
        ["NisSrv"] = new("Microsoft Defender ağ koruması", true),
        ["SecurityHealthService"] = new("Windows Güvenlik hizmeti", true),
        ["SgrmBroker"] = new("Windows sistem bütünlüğü koruması", true),
        ["CompPkgSrv"] = new("Windows bileşen paketi hizmeti", true),
        ["vmmem"] = new("Sanal makine/WSL belleği (Linux için Windows Alt Sistemi, Docker)", false, "WSL veya Docker kullanmıyorsanız 'wsl --shutdown' ile kapatılabilir."),
        ["vmmemWSL"] = new("WSL (Linux için Windows Alt Sistemi) belleği", false, "Kullanmıyorsanız 'wsl --shutdown' ile kapatılabilir."),
        ["Widgets"] = new("Windows pencere öğeleri (haberler, hava durumu)", false),
        ["PhoneExperienceHost"] = new("Telefon Bağlantısı", false),
        ["OneDrive"] = new("OneDrive: dosyalarınızı buluta eşitler", false, "Büyük eşitleme sırasında yüksek olur; geçici olarak duraklatılabilir."),
        ["MicrosoftEdgeUpdate"] = new("Edge güncelleyicisi", false),
        ["msedge"] = new("Microsoft Edge tarayıcısı (her sekme ayrı işlem)", false, "Kullanmadığınız sekmeleri kapatın; Edge'in 'uyku sekmeleri' özelliği belleği azaltır."),
        ["msedgewebview2"] = new("Edge WebView2: başka uygulamaların içindeki web görünümleri", false),
        // Tarayıcılar ve sık uygulamalar
        ["chrome"] = new("Google Chrome tarayıcısı (her sekme ve eklenti ayrı işlem)", false, "Kullanmadığınız sekmeleri ve eklentileri kapatın; Ayarlar → Performans → Bellek Tasarrufu'nu açın."),
        ["firefox"] = new("Mozilla Firefox tarayıcısı", false, "Kullanmadığınız sekmeleri kapatın."),
        ["opera"] = new("Opera tarayıcısı", false),
        ["brave"] = new("Brave tarayıcısı", false),
        ["Discord"] = new("Discord sohbet uygulaması", false, "Donanım hızlandırma ve oyun içi katman kaynak kullanır."),
        ["Spotify"] = new("Spotify müzik uygulaması", false),
        ["Teams"] = new("Microsoft Teams", false),
        ["ms-teams"] = new("Microsoft Teams", false),
        ["Zoom"] = new("Zoom görüntülü görüşme", false),
        ["slack"] = new("Slack", false),
        ["WhatsApp"] = new("WhatsApp masaüstü", false),
        ["Telegram"] = new("Telegram masaüstü", false),
        ["steam"] = new("Steam oyun istemcisi", false, "Kullanmıyorsanız kapatılabilir; indirme/güncelleme sırasında disk ve ağ kullanır."),
        ["steamwebhelper"] = new("Steam arayüzü (web tabanlı)", false),
        ["EpicGamesLauncher"] = new("Epic Games başlatıcısı", false),
        ["EADesktop"] = new("EA uygulaması", false),
        ["Overwolf"] = new("Overwolf oyun içi katman", false),
        ["Medal"] = new("Medal oyun kaydı uygulaması", false, "Arka planda sürekli kayıt (tekrar oynatma) CPU/GPU kullanır."),
        ["obs64"] = new("OBS Studio (kayıt/yayın)", false),
        ["Code"] = new("Visual Studio Code", false, "Eklentiler ve dil sunucuları ek işlemler başlatır."),
        ["devenv"] = new("Visual Studio", false),
        ["MSBuild"] = new("Derleme aracı (Visual Studio/.NET)", false, "Derleme bitince düşer."),
        ["VBCSCompiler"] = new(".NET derleyici sunucusu (derlemeleri hızlandırır)", false, "Derleme bittikten birkaç dakika sonra kendiliğinden kapanır."),
        ["cl"] = new("C/C++ derleyicisi (Visual Studio)", false, "Derleme sırasında çok bellek kullanması normaldir."),
        ["link"] = new("C/C++ bağlayıcısı (Visual Studio)", false),
        ["UnrealEditor"] = new("Unreal Engine düzenleyicisi", false, "Büyük projelerde çok bellek ve GPU kullanır."),
        ["UnrealEditor-Cmd"] = new("Unreal Engine komut satırı aracı (derleme, gölgelendirici, paketleme)", false, "İş bitince kapanır."),
        ["ShaderCompileWorker"] = new("Unreal Engine gölgelendirici derleyicisi", false, "Gölgelendiriciler derlenirken işlemciyi yoğun kullanır; bitince kapanır."),
        ["ChatGPT"] = new("ChatGPT masaüstü uygulaması", false),
        ["claude"] = new("Claude masaüstü uygulaması", false),
        ["esrv_svc"] = new("Intel sürücü ve destek yardımcısı hizmeti", false),
        ["ipf_helper"] = new("Intel dinamik ayarlama (güç/ısı yönetimi) hizmeti", true),
        ["Rider64"] = new("JetBrains Rider", false),
        ["Unity"] = new("Unity düzenleyicisi", false),
        ["blender"] = new("Blender", false),
        ["dotnet"] = new(".NET uygulaması veya derleme aracı", false),
        ["node"] = new("Node.js (geliştirme araçları, web sunucusu)", false),
        ["python"] = new("Python betiği", false),
        ["java"] = new("Java uygulaması", false),
        ["javaw"] = new("Java uygulaması (ör. Minecraft)", false),
        ["Photoshop"] = new("Adobe Photoshop", false),
        ["WINWORD"] = new("Microsoft Word", false),
        ["EXCEL"] = new("Microsoft Excel", false),
        ["POWERPNT"] = new("Microsoft PowerPoint", false),
        ["OUTLOOK"] = new("Microsoft Outlook", false),
        ["olk"] = new("Yeni Outlook", false),
        // Sürücü/üretici yazılımları
        ["NVIDIA Broadcast"] = new("NVIDIA Broadcast (mikrofon/kamera efektleri)", false, "Efektler GPU kullanır; kullanmıyorsanız kapatılabilir."),
        ["nvcontainer"] = new("NVIDIA sürücü yardımcı hizmetleri", false),
        ["NVIDIA App"] = new("NVIDIA uygulaması (sürücü güncelleme, ayarlar)", false),
        ["NVDisplay.Container"] = new("NVIDIA ekran sürücüsü hizmeti", true),
        ["RtkAudUService64"] = new("Realtek ses sürücüsü hizmeti", true),
        ["AsusOptimization"] = new("ASUS sistem hizmeti", false),
        ["ArmouryCrate.Service"] = new("ASUS Armoury Crate hizmeti", false),
        ["Cloudflare WARP"] = new("Cloudflare WARP VPN", false),
        ["ollama"] = new("Ollama (yerel yapay zekâ modelleri)", false, "Model çalışırken çok RAM/GPU kullanır; kullanmıyorsanız kapatılabilir."),
        ["PcSaglikAsistani"] = new("Bu uygulama (PC Sağlık Asistanı)", false),
    };

    public static ProcessDescription Describe(string processName)
    {
        var name = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        return Known.TryGetValue(name, out var d)
            ? d
            : new ProcessDescription("Tanınmayan uygulama. Ne olduğunu Görev Yöneticisi'nde sağ tık → 'Dosya konumunu aç' ile görebilirsiniz.", false);
    }

    public static bool IsKnown(string processName) => Known.ContainsKey(processName);
}
