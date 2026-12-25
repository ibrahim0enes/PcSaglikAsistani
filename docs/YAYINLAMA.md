# Yayınlama rehberi

PC Sağlık Asistanı'nı ücretsiz olarak dağıtmak için hazırlanan her şey bu depodadır. Hesap açma, kimlik doğrulama ve
"Gönder" adımları sizindir; aşağıdaki sırayı izlemeniz önerilir, çünkü sonraki adımlar GitHub sürümüne ve
gizlilik sayfasına bağlantı verir.

| Platform | Ne hazır | Sizin yapacağınız |
|---|---|---|
| GitHub Releases | `.github/workflows/release.yml`: etiket gönderilince kurulum + taşınabilir exe + SHA256SUMS | Depoyu açmak, göndermek, `v1.0.0` etiketi |
| GitHub Pages | `site/` (Türkçe ve İngilizce tanıtım + gizlilik politikası), `.github/workflows/pages.yml` | Pages kaynağını "GitHub Actions" yapmak |
| winget | `installer/winget/New-WingetManifest.ps1` | Betiği çalıştırıp `microsoft/winget-pkgs`'e PR açmak |
| Microsoft Store | `installer/msix/` (paket tanımı, logolar, `build-msix.ps1`) | Partner Center hesabı, ad ayırma, paketi yüklemek |
| itch.io | Aşağıdaki metinler | Proje sayfası açıp dosyaları yüklemek |
| SourceForge | — | GitHub'dan içe aktarma |

---

## 0. Başlamadan önce

- **Commit'lerdeki e-posta:** Depo herkese açıldığında commit geçmişindeki ad ve e-posta adresi herkes tarafından görülebilir.
  Gizli kalmasını istiyorsanız GitHub → Settings → Emails → "Keep my email addresses private" seçeneğini açın ve
  gönderimden önce geçmişteki adresi GitHub'ın verdiği `…@users.noreply.github.com` adresiyle değiştirin.
- **Lisans:** `LICENSE` (MIT) ve `THIRD-PARTY-NOTICES.md` her dağıtıma eklenir.
- **Sürüm numarası:** Tek yer `Directory.Build.props` → `<Version>`. Etiket (`v1.0.0`) bununla aynı olmalıdır.

## 1. GitHub Releases

1. GitHub'da **herkese açık** bir depo oluşturun; önerilen ad `PcSaglikAsistani` (README, lisans eklemeden, boş).
2. Depoyu bağlayıp gönderin:
   ```powershell
   git remote add origin https://github.com/<kullanıcı>/PcSaglikAsistani.git
   git push -u origin main
   ```
3. **CI** iş akışı derleme ve testleri çalıştırır (Actions sekmesi).
4. Sürüm etiketi gönderin:
   ```powershell
   git tag v1.0.0
   git push origin v1.0.0
   ```
   **Release** iş akışı ~10 dakikada `PcSaglikAsistani-Kurulum-1.0.0.exe`, `PcSaglikAsistani-Tasinabilir-1.0.0.exe` ve
   `SHA256SUMS.txt` dosyalarıyla sürüm sayfasını oluşturur.

## 2. GitHub Pages (tanıtım + gizlilik sayfası)

1. Depo → **Settings → Pages → Build and deployment → Source: GitHub Actions**.
2. Actions → **Pages** → **Run workflow** (sonraki `site/` değişikliklerinde kendiliğinden çalışır).
3. Adresler:
   - Tanıtım: `https://<kullanıcı>.github.io/PcSaglikAsistani/`
   - Gizlilik politikası: `https://<kullanıcı>.github.io/PcSaglikAsistani/gizlilik.html` (Store ve winget bunu ister)
   - İngilizce: aynı adreste `en.html` ve `privacy.html`. Tarayıcısı Türkçe olmayan ziyaretçi `en.html`'e yönlendirilir.

Sayfa, indirme düğmelerini GitHub'daki en son sürümden kendisi bulur. Store sayfası yayınlanınca `site/index.html` ve
`site/en.html` içindeki `STORE_URL` değerini doldurun.

## 3. winget

GitHub sürümü yayınlandıktan **sonra**:

```powershell
.\installer\winget\New-WingetManifest.ps1 -Owner <github-kullanıcı-adı> -Publisher "Görünen Ad" -Validate
```

Betik kurulum dosyasını sürüm sayfasından indirip SHA-256 özetini alır ve
`publish\winget\manifests\…\1.0.0\` altına dört YAML dosyası yazar. Göndermek için iki yol:

- **wingetcreate ile (kolay):** `winget install Microsoft.WingetCreate`, sonra
  `wingetcreate submit --token <GitHub kişisel erişim belirteci> <klasör>`. Belirteci yalnızca kendi bilgisayarınızda girin.
- **Elle:** `microsoft/winget-pkgs` deposunu çatallayın (fork), klasörü aynı yolla `manifests/` altına ekleyip PR açın.

Microsoft'un otomatik denetimleri ve inceleme birkaç gün sürebilir. Kabul edilince kullanıcılar şöyle kurar:
`winget install pcsaglikasistani`.
Kabul edilince `site/index.html` ve `site/en.html` içindeki `WINGET_READY` değerini `true` yapın; sitede komut görünür.

Yeni sürümlerde: `wingetcreate update <PaketKimliği> -u <yeni kurulum URL'si> -v <sürüm> --submit`.

## 4. Microsoft Store

### Hesap ve ad
1. https://storedeveloper.microsoft.com adresinden **bireysel geliştirici** hesabı açın (ücretsiz; kimlik doğrulaması ister).
2. Partner Center → **Uygulamalar ve oyunlar → Yeni ürün → MSIX veya PWA uygulaması** → ad: **PC Sağlık Asistanı**.
3. Ürün → **Ürün yönetimi → Ürün kimliği** sayfasındaki üç değeri not edin:
   `Package/Identity/Name`, `Package/Identity/Publisher`, `Package/Properties/PublisherDisplayName`.

### Paket
```powershell
.\installer\msix\build-msix.ps1 -IdentityName "<Name>" -Publisher "<Publisher>" -PublisherDisplayName "<PublisherDisplayName>"
```
Çıktı: `publish\msix\PcSaglikAsistani-1.0.0.msix`. İmzasızdır; Store kendi sertifikasıyla imzalar.
(Windows SDK gerekir: `winget install Microsoft.WindowsSDK.10.0.26100`.)

Store sürümündeki farklar (kod çalışma anında algılar):
- "Windows ile başlat" Windows'un başlangıç görevini kullanır; Görev Yöneticisi → Başlangıç'ta görünür.
- Veriler paketin kendi klasöründe tutulur ve uygulama kaldırılınca Windows tarafından silinir.
- **Gelişmiş sensörler kullanılamaz** (Store uygulamaları oturum açılışında yönetici olarak başlatılamaz). Ayarlar'da
  bu durum açıklanır ve GitHub sürümüne yönlendirilir.

### Gönderim
- **Fiyatlandırma:** Ücretsiz · **Pazarlar:** tümü veya yalnızca Türkiye
- **Özellikler (Properties):** Kategori **Yardımcı programlar ve araçlar**; gizlilik politikası URL'si (bkz. 2. adım)
- **Yaş derecelendirmesi:** anket; kullanıcı içeriği, sohbet, satın alma, konum yok → genellikle 3+
- **Paketler:** `.msix` dosyasını sürükleyin
- **Mağaza listesi:** Paket 11 dil bildirir (`AppxManifest.template.xml` → `Resources`). Türkçe ve İngilizce liste için
  aşağıdaki metinler + en az 1 ekran görüntüsü (1366×768 veya üstü, PNG). Diğer diller için liste isteğe bağlıdır.
- **Gönderim seçenekleri → Kısıtlı yetenekler (runFullTrust) gerekçesi:** aşağıda
- Onay genellikle 1-3 iş günü sürer.

## 5. itch.io

1. https://itch.io → **Upload new project**.
2. **Kind of project:** Downloadable · **Classification:** Tools · **Pricing:** No payments (veya "$0 or donate").
3. Kurulum ve taşınabilir exe'yi yükleyin, ikisini de **Windows** olarak işaretleyin.
4. Açıklama için aşağıdaki uzun açıklamayı kullanın; **Visibility: Public** → Save.

## 6. SourceForge

https://sourceforge.net → **Create a project → Import from GitHub** (GitHub hesabınızla bağlanın). İçe aktarma ayarlarında
**releases**'ı açarsanız GitHub sürümleri SourceForge'a kendiliğinden yansıtılır.

## Yeni sürüm yayınlama

1. `Directory.Build.props` → `<Version>` değerini artırın, `docs/surum-notlari/X.Y.Z.md` dosyasını yazın (sürüm sayfasında
   görünür), commit'leyin.
2. `git tag vX.Y.Z` ve `git push origin main vX.Y.Z`: GitHub sürümü kendiliğinden oluşur.
3. winget: `wingetcreate update … --submit`.
4. Store: aynı kimlik değerleriyle `build-msix.ps1`, Partner Center'da **Güncelleme** gönderimi.
5. itch.io: yeni dosyaları yükleyin.

---

## Mağaza metinleri

### Kısa açıklama (≤ 200 karakter)
Bilgisayarınızın sağlığını izler, mola hatırlatır, kullanım raporu çıkarır ve boşta kalan bilgisayarı güvenle uyutur.
Tüm veriler bilgisayarınızda kalır.

### Uzun açıklama
PC Sağlık Asistanı, bilgisayarınızı hem verimli hem de sağlıklı kullanmanıza yardım eden, sistem tepsisinde hafifçe
çalışan bir uygulamadır.

**Sistem sağlığı:** İşlemci, bellek, disk, GPU ve sıcaklıkları canlı izler. 24 saatlik ve 7 günlük grafikler, anlaşılır
"Neden?" açıklamaları ve tek bakışta durumu gösteren bir Sağlık Skoru sunar.

**Sağlıklı kullanım:** 20-20-20 göz molası, duruş, hareket ve su hatırlatmaları. Gerçek molalarınızı algılar, uzun süreli
kullanımda nazikçe uyarır, gece saatlerinde gece ışığını hatırlatır. Windows'un "Rahatsız etmeyin" ayarına saygı gösterir.

**Kullanım raporları:** Hangi uygulamada ne kadar zaman geçirdiğinizi kategorilerle (verimli, eğlence, iletişim…) gösterir.
Günlük hedefler ve sınırlar koyabilir, haftalık özet alabilirsiniz.

**Güvenli otomatik kapatma:** Bilgisayar gerçekten boştaysa (indirme, video, sunum vb. yoksa) önce uyarır, sonra uyku veya
kapatma uygular. İptal etmek tek tıktır; açık işiniz asla zorla kapatılmaz.

**İş bitince uyut:** Yapay zeka, render veya indirme gece bitince bilgisayar sabaha kadar boşuna açık kalmaz. İzlenecek uygulamayı
veya klasörü seçersiniz; iş gerçekten bitince uygulama önce uyarır, sonra bilgisayarı uyutur ve döndüğünüzde özet gösterir.

**Bakım önerileri:** Dolan diskler, bekleyen güncellemeler, başlangıç uygulamaları ve disk sağlığı için öneriler. Geçici
dosya temizliği yalnızca ne silineceğini gösterip onayınızı aldıktan sonra yapılır.

**Gizlilik:** Tüm veriler yalnızca bilgisayarınızda saklanır, internete hiçbir veri gönderilmez. Klavyede yazdıklarınız
asla kaydedilmez; pencere başlıkları tutulmaz. Kayıt defterini veya sistem dosyalarını kurcalayan "optimizasyon" yapmaz.

**Diller:** Türkçe, İngilizce, Çince (Basitleştirilmiş), Hintçe, İspanyolca, Arapça, Fransızca, Portekizce (Brezilya), Rusça,
Almanca ve Japonca.

Ücretsiz, reklamsız ve açık kaynaktır (MIT).

### Özellik listesi (Store "Features")
- İş bitince uyut: yapay zeka, render veya indirme bitince bilgisayarı uyutma
- CPU, bellek, disk, GPU ve sıcaklığın canlı izlenmesi
- 24 saatlik ve 7 günlük performans grafikleri
- "Neden?" açıklamaları ve Sağlık Skoru
- Göz, duruş, hareket ve su molası hatırlatmaları
- Gerçek mola ve boşta kalma algılama
- Uygulama bazlı kullanım raporları ve kategoriler
- Günlük hedefler, sınırlar ve haftalık özet
- Uyarılı, iptal edilebilir güvenli otomatik uyku/kapatma
- Onaylı geçici dosya temizliği ve bakım önerileri
- 11 dil, açık ve koyu tema
- Tüm veriler yerelde; internete veri gönderilmez

### Arama terimleri (Store, en fazla 7)
mola hatırlatıcı · ekran süresi · sistem izleme · ergonomi · otomatik kapatma · kullanım raporu · pc sağlık

### Sürüm notları (1.1.0)
- Hatırlatmalar tepsi menüsünden 1 saat, 3 saat veya yarın sabaha kadar susturulabiliyor.
- Aşırı ısınma, disk arızası ve dolu disk için uyarı.
- Ayarları yedekleme ve geri yükleme; raporları Excel'de açılan dosyaya aktarma.
- İşlemci sıcaklığı için adım adım kurulum rehberi, "Yeni sürüme bak" düğmesi.
- Ana pencere son boyutunda ve yerinde açılıyor.

### Sürüm notları (1.0.1)
- Mola, duruş, gece ve uzun kullanım hatırlatmaları artık ekrandan taşmıyor; düğmeler her zaman görünür. X düğmesi ve Esc
  ile kapatılabilir.
- Gelişmiş sensörler açıkken, uygulama tepsideyken kısayola basınca pencere açılıyor.
- Pencereler küçük veya yüksek ölçekli ekranlara sığıyor.
- Kurulum, çalışan programı fark ediyor ve kapanmadan dosyalara dokunmuyor.

### Sürüm notları (1.0.0)
İlk sürüm: sistem sağlığı izleme ve grafikler, mola hatırlatmaları, kullanım raporları, güvenli otomatik kapatma,
"İş bitince uyut", bakım önerileri ve 11 dil.

### İngilizce metinler (Store, itch.io)

**Ad:** PC Health Assistant

**Short description:** Watches your computer's health, reminds you to take breaks, reports app usage and puts the PC to sleep when your
job is done. All data stays on your computer.

**Description:**

PC Health Assistant is a light system tray app that helps you use your computer efficiently and healthily.

**Sleep when done:** An AI task, render or download finishes at night, but the computer stays on until morning. Pick the app or folder to
watch: when the job is really done, the app warns you, puts the computer to sleep and shows a summary when you return.

**System health:** Live CPU, memory, disk, GPU and temperatures, 24-hour and 7-day charts, plain "Why?" explanations and a Health Score
that shows the state at a glance.

**Healthy use:** 20-20-20 eye breaks, posture, movement and water reminders. It detects your real breaks, warns gently during long
sessions and respects the Windows "Do not disturb" setting.

**Usage reports:** See how much time you spend in each app, by category (productive, entertainment, communication…). Set daily goals and
limits and get a weekly summary.

**Safe auto shutdown:** If the computer is really idle (no download, video or presentation), it warns first, then sleeps or shuts down.
One click cancels it; your open work is never force-closed.

**Maintenance tips:** Advice on full disks, pending updates, startup apps and disk health. Temporary files are cleaned only after showing
what will be deleted and getting your approval.

**Privacy:** All data is stored only on your computer and nothing is sent to the internet. What you type is never recorded; window titles
are not kept. No "optimizer" tricks that touch the registry or system files.

**Languages:** English, Turkish, Chinese (Simplified), Hindi, Spanish, Arabic, French, Portuguese (Brazil), Russian, German, Japanese.

Free, no ads, open source (MIT).

**Features:** Sleep when done (AI, render, download) · Live CPU, memory, disk, GPU and temperature · 24-hour and 7-day charts · "Why?"
explanations and Health Score · Eye, posture, movement and water breaks · Per-app usage reports · Daily goals, limits and weekly summary ·
Cancelable auto sleep/shutdown · Maintenance tips · 11 languages, light and dark theme · All data stays local

**Search terms:** break reminder · screen time · system monitor · ergonomics · auto shutdown · sleep when done · pc health

**Release notes (1.1.0):** Mute reminders for 1 hour, 3 hours or until tomorrow morning from the tray menu. Alerts for overheating, disk
failure and a full disk. Back up and restore settings, export reports to a file that opens in Excel. Step-by-step guide for CPU temperature
and a button to check for a new version. The main window reopens where you left it.

**Release notes (1.0.1):** Reminders no longer run off the screen; their buttons always stay visible, and you can close them with X or
Esc. The shortcut now opens the window when the app is already in the tray with advanced sensors on. Windows fit small and high-DPI
screens.

**Release notes (1.0.0):** First release: system health and charts, break reminders, usage reports, safe auto shutdown, Sleep when done,
maintenance tips and 11 languages.

### Kısıtlı yetenek gerekçesi (runFullTrust)
PC Sağlık Asistanı bir WPF masaüstü uygulamasıdır ve MSIX ile paketlenmiştir. runFullTrust, uygulamanın masaüstü (Win32)
uygulaması olarak çalışabilmesi için gereklidir: sistem performans sayaçlarını okumak, öndeki uygulamanın adını belirlemek
(kullanım raporları için), son girdi zamanını okumak (mola algılama için; tuş içeriği okunmaz) ve kullanıcı onayıyla uyku/kapatma
işlemini başlatmak. Uygulama internete veri göndermez.

### Sertifikasyon notları (Notes for certification)
Uygulama sistem tepsisinde çalışır; ilk açılışta ana pencere görünür. Pencereyi kapatmak uygulamayı tepsiye gizler; tamamen
kapatmak için tepsi simgesine sağ tıklayıp "Çıkış" seçilir. Otomatik kapatma varsayılan olarak kapalıdır; açıldığında da önce test modundadır
ve yalnızca bildirim gösterir; Ayarlar → Otomatik kapatma → "Akışı dene" ile güvenli biçimde denenebilir. Hesap veya giriş gerekmez.
