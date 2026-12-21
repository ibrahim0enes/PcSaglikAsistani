# PC Sağlık Asistanı

Bilgisayarı verimli ve sağlıklı kullanmaya yardım eden, sistem tepsisinde hafifçe çalışan bir Windows 10/11 uygulaması.
Arayüz Türkçedir. **Tüm veriler bu bilgisayarda kalır, internete hiçbir veri gönderilmez.**

> Durum: **Aşama 3 tamam.** Tepsi uygulaması, canlı izleme, Genel Bakış, mola hatırlatmaları, test modlu güvenli otomatik
> kapatma, "Neden?" açıklamalı Sistem Sağlığı, genişletilmiş Sağlık Skoru ve onaylı tek tık işlemli Bakım ekranı.
> Aşama 4: raporlar, grafikler, ayar ekranının tamamlanması + kurulum dosyası.

## Gereksinimler

- Windows 10 (2004 / 19041) veya Windows 11, x64
- Geliştirme için: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (LTS, Kasım 2028'e kadar destekli)
- İsteğe bağlı: Visual Studio 2022 17.14+ / Visual Studio 2026 veya JetBrains Rider

## Çalıştırma

```powershell
dotnet run --project src/PcSaglik.App
```

Uygulama açılınca ana pencere görünür ve tepside bir simge oluşur. Pencereyi kapatmak uygulamayı kapatmaz;
tepsi simgesine sağ tıklayıp **Çıkış** deyin.

Komut satırı bayrakları:

| Bayrak | Anlamı |
|---|---|
| `--autostart` | Pencere açmadan, yalnızca tepside başlar (Windows açılışı bu bayrağı kullanır) |
| `--elevated-task` | Gelişmiş sensörler görevinin kullandığı bayrak (elle kullanmayın) |
| `--setup-elevated <kullanıcı>` / `--remove-elevated` | Yalnızca yönetici görevini oluşturan/silen yardımcı modlar |

## Test

```powershell
dotnet test --project tests/PcSaglik.Core.Tests
```

73 birim testi; ergonomi motorunu (mola algılama, rahatsız etmeme, erteleme, uzun kullanım kademeleri, uyku dönüşü),
otomatik kapatma motorunu (eşik ortalamaları, engeller, gece aralığı, iptal/erteleme/duraklatma, tek seferlik uygulama,
uyku dönüşü, test modu), bakım önerilerini (her kural, öncelik sırası, risk seviyeleri, eksik veri), "Neden?" açıklamalarını,
Sağlık Skorunu (disk/pil/güncelleme dahil), dakikalık özetleri ve ayar doğrulamasını kapsar.

### Aşama 1'i elle test etme

1. **Canlı izleme:** Genel Bakış'ta CPU/RAM/GPU değerleri birkaç saniyede bir güncellenmeli, mini grafikler dolmalı.
   Bir oyun veya ağır bir işlem açıp değerlerin ve renklerin (İyi/Dikkat/Kritik) değiştiğini görün.
2. **Sağlık Skoru:** "Dökümü gör" → her kalem için neden ve ne yapılmalı yazar. Toplam = 100 − cezalar.
3. **Hatırlatmalar (hızlı test):** Ayarlar → Sağlıklı kullanım → Göz molası kaydırıcısını 5 dk'ya alın → Kaydet.
   5 dk sonra Windows bildirimi gelir; "Yaptım / Ertele / Atla" seçenekleri Kullanım & Sağlık → *Bugünkü hatırlatmalar*'a yansır.
4. **Rahatsız etmeme:** Tam ekran bir video veya oyun açın. Genel Bakış'ta ay simgeli uyarı görünür; hatırlatmalar
   tam ekrandan çıkınca gelir.
5. **Mola algılama:** 5 dk fare/klavyeye dokunmayın → Kullanım & Sağlık'ta *Bugünkü molalar* artar, kesintisiz sayaç sıfırlanır.
6. **Mola ver:** Tepsi menüsü veya Genel Bakış → geri sayımlı mola penceresi ve esneme adımları açılır.
7. **Kaynak kullanımı:** `--autostart` ile başlatıp Görev Yöneticisi → Ayrıntılar'da *Bellek (etkin özel çalışma kümesi)*
   ve CPU'ya bakın (aşağıdaki ölçümler).

## Otomatik kapatma (Aşama 2)

**Varsayılan olarak kapalı ve test modunda gelir.** Ayarlar → Otomatik kapatma bölümünden açılır. Test modu kapatılırken
ayrıca onay istenir.

**"Boşta" sayılmak için hepsi birlikte sağlanmalı:**

- Bekleme süresi boyunca (varsayılan 30 dk, 01:00–07:00 arası 15 dk) fare/klavye girdisi yok
- Aynı süre boyunca sistem sakin: CPU, disk, ağ ve GPU'nun **son 2 dakikalık ortalaması** eşiklerin altında
  (kısa sıçramalar sayılmaz, sürekli iş sayılır)
- Engel yok: ses/video çalmıyor (son 60 sn), tam ekran/oyun/sunum/toplantı yok, uyku engelleme isteği yok
  (`powercfg /requests` mantığı), Windows Update çalışmıyor, istisna listesindeki uygulama açık değil

Bir engel bittiğinde (ör. indirme tamamlandı) tam bekleme süresi **yeniden** başlar. Uygulama açıldıktan sonra da önce
tam süre beklenir.

**Süre dolunca:** ortada büyük, her zaman üstte duran bir pencere açılır: 60 sn geri sayım, "Neden?" açıklaması,
açık belge uyarısı ve **[İptal] [30 dk ertele] [Şimdi uygula]**. Esc = İptal. Enter'a bağlı varsayılan düğme bilerek yoktur.

**Güvenlik:**

- **Asla zorla kapatılmaz.** Kapat için `ExitWindowsEx(EWX_SHUTDOWN | EWX_POWEROFF)` kullanılır, `EWX_FORCE` kullanılmaz.
  Kaydedilmemiş belgesi olan uygulamalar Windows'un "bu uygulama kapanmayı engelliyor" ekranını gösterir. Uyku ve hazırda
  bekletmede açık belgeler korunur.
- Word, Excel, Not Defteri, VS Code, Photoshop gibi belge uygulamaları açıksa, ya da bir pencere başlığında `*` veya `●`
  varsa uyarı penceresinde ayrıca belirtilir. Başlıklar yalnızca bellekte okunur, kaydedilmez.
- **Modern Bekleme** (S0) kullanan bilgisayarlarda klasik uyku (S3) yoktur. Burada "Uyku", ekran kapatılarak Windows'un
  bekleme moduna geçmesiyle yapılır. Hazırda bekletme sistemde kapalıysa seçenek "kullanılamıyor" görünür; uygulama sistem
  ayarını değiştirmez.
- İşlem uygulandıktan (veya test modunda simüle edildikten) sonra kullanıcı dönüp girdi yapana kadar yeniden tetiklenmez.
- **Akışı dene** düğmesi uyarı penceresini hemen açar ve **her zaman** simülasyondur, test modu kapalı olsa bile.
- Tepsi menüsü → **Otomatik kapatmayı geçici durdur**: 1 saat / 3 saat / yarın sabaha kadar. Bu, yeniden başlatmada da korunur.

**Kayıt:** Her olay (geri sayım, iptal, erteleme, uygulandı, simüle edildi, engellendi, başarısız, durduruldu) zamanı ve
nedeniyle `data.db` → `power_events` tablosuna ve günlük dosyasına yazılır. Son olaylar Ayarlar'da listelenir.

### Aşama 2'yi elle test etme

1. Ayarlar → Otomatik kapatma → **Akışı dene**: uyarı penceresi açılır (TEST MODU rozeti). Üç düğmeyi ayrı ayrı deneyin;
   her biri "Son kapatma olayları" listesine düşer.
2. **Boşta kalma:** "Boştayken otomatik uygula"yı açın (test modu açık kalsın). `settings.json` içinde
   `"AutoShutdown": { "IdleMinutes": 1, "CountdownSeconds": 15 }` yapıp uygulamayı yeniden başlatın. Arayüzün en düşük
   değeri 5 dk'dır. 1–2 dk fareye dokunmayın: geri sayım açılır, süre dolunca "Simüle edildi" kaydı ve bir bildirim gelir.
3. **Engeller:** Aynı ayarla bir video/müzik açın (ses engeli) veya büyük bir dosya indirin (ağ eşiği). Ayarlar'daki
   "Şu anki durum" satırı ve "Engellendi" kaydı nedeni gösterir; geri sayım başlamaz.
4. **Duraklatma:** Tepsi menüsü → Otomatik kapatmayı geçici durdur → 1 saat. Genel Bakış'ta durum "Geçici olarak durduruldu" olur.
5. Gerçek işlemi denemek isterseniz test modunu kapatın (onay istenir) ve önce açık belgelerinizi kaydedin.

## Sistem analizi ve bakım (Aşama 3)

**Sistem Sağlığı ekranı**
- Her canlı değerin yanında **Neden?** düğmesi: değerin ne anlama geldiği, şu anki seviyenin nedeni, en çok kullanan
  uygulamalar (ne oldukları ile) ve ne yapılabileceği. Sıcaklık yükle birlikte yorumlanır: yük altında sıcak = beklenir,
  boştayken sıcak = soğutma sorunu belirtisi.
- **En çok kaynak kullanan uygulamalar:** işlemci, bellek, okuma/yazma veya ekran kartına göre sıralanır; aynı adlı işlemler
  birleştirilir (ör. `chrome ×24`). Sık görülen ~100 işlem için Türkçe "ne olduğu" açıklaması ve "Windows" etiketi vardır.
  Liste tek bir sistem çağrısıyla (`NtQuerySystemInformation`) ve yalnızca bu ekran açıkken ölçülür.
- **Donanım ve güncellemeler:** disk sağlığı (Windows'un bildirdiği SMART durumu), pil sağlığı (tasarım/tam şarj kapasitesi),
  son Windows güncellemesi, bekleyen yeniden başlatma, ekran kartı sürücü tarihleri.
- **Son 24 saat / 7 gün:** dakikalık özetlerden sıcaklık, yük ve bellek ortalamaları (grafikler Aşama 4'te).

**Sağlık Skoru** artık disk sağlığı, pil sağlığı, Windows güncellemeleri ve 7 günlük sıcaklık geçmişini de içerir.
Okunamayan kalem puan düşürmez, "Veri yok" olarak görünür.

**Bakım ekranı:** öneriler önceliğe göre sıralanır; her kartta **Ne? Neden? Nasıl? Risk** ve varsa bir işlem düğmesi bulunur.

| Öneri | Ne zaman | İşlem |
|---|---|---|
| Disk sağlığı / SSD ömrü | Windows "Uyarı/Sağlıksız" bildirirse; SSD aşınması ≥ %80 (yönetici modunda) | Disk ayarlarını aç |
| Disk dolu | Doluluk ≥ %85 | Depolama ayarlarını aç |
| Geçici dosyalar | 2 günden eski geçici dosyalar ≥ 1 GB | **Temizle…** (onaylı) |
| Geri Dönüşüm Kutusu | ≥ 2 GB | **Boşalt…** (onaylı, "önce içine bak" seçeneğiyle) |
| Güncelleme yeniden başlatma bekliyor / güncellemeler eski | Bekleyen yeniden başlatma; son KB güncellemesi ≥ 35 gün | Windows Update'i aç |
| Yeniden başlatın | Çalışma süresi ≥ 7 gün | — |
| Fiziksel bakım (soğutma) | Son 7 günde ≥ 30 dk dikkat eşiği üzerinde veya kritik sıcaklık | — (toz temizliği / termal macun rehberi) |
| Başlangıç uygulamaları | ≥ 8 etkin uygulama | Başlangıç ayarlarını aç |
| Ekran kartı sürücüsü | ≥ 180 gün eski | İsteğe bağlı güncelleştirmeler |
| Pil bakımı | Pil sağlığı < %80 | — (şarj sınırlama önerisi) |
| Bellek sürekli dolu | 7 günlük ortalama ≥ %80 | — |

**Güvenlik:**
- Tek tıkla yapılan işlemler yalnızca **geçici dosya temizliği** ve **Geri Dönüşüm Kutusu**dur; ikisi de önce ne silineceğini
  (dosya sayısı, boyut) gösterip onay ister. Diğer düğmeler yalnızca ilgili Windows Ayarlar sayfasını açar (`ms-settings:`).
- Geçici dosya temizliği yalnızca `%LOCALAPPDATA%\Temp` içinde çalışır. `TEMP` değişkeni başka bir yeri gösteriyorsa hiç çalışmaz.
  Silinecek dosyanın hem oluşturulma hem değiştirilme zamanı 2 günden eski olmalıdır, yani az önce çıkarılmış eski tarihli
  dosyalar korunur. Kullanımdaki, salt okunur ve sistem dosyaları atlanır. Bağlantı noktalarının (junction/symlink) içine girilmez.
- Kayıt defteri temizliği, hizmet kapatma, "RAM temizleme" ve sistem dosyası değişikliği **yapılmaz**. Başlangıç uygulamaları
  yalnızca okunur; kapatmak Windows'un kendi ekranından yapılır.
- Her bakım işlemi zamanı, silinen dosya sayısı ve açılan alanla `data.db` → `maintenance_events` tablosuna yazılır.

**Tarama:** açılıştan 1 dk sonra ve 6 saatte bir arka planda, düşük öncelikle yapılır. Pil raporu (`powercfg /batteryreport`),
güncelleme geçmişi ve sürücüler 12 saatte bir okunur. Tümü yönetici izni gerektirmez. Bakım ve Sistem Sağlığı ekranlarından
elle de taranabilir.

### Aşama 3'ü elle test etme

1. Uygulamayı açın, 1 dk bekleyin (veya Sistem Sağlığı → **Şimdi tara**). "Donanım ve güncellemeler" kartı disk, pil,
   Windows Update ve sürücü bilgisiyle dolar.
2. Sistem Sağlığı → bir değerin **Neden?** düğmesine basın. Bir şey derleyin veya oyun açın; açıklamadaki "en çok kullananlar"
   ve uygulama listesi değişir. "Sırala" ile bellek/okuma-yazma/ekran kartına göre sıralayın.
3. Bakım ekranında kartları inceleyin. **Temizle…** onay penceresi silinecek dosya sayısını ve boyutu gösterir; **Vazgeç** hiçbir
   şeyi silmez. Temizlik yapılırsa sonuç ve "Son bakım işlemleri" listesi güncellenir.
4. Genel Bakış → "Öne çıkan öneriler" en önemli 3 öneriyi gösterir; **Ayrıntılar** ilgili ekrana gider.

## Gelişmiş sensörler (CPU sıcaklığı, fanlar)

CPU sıcaklığı ve fan hızları donanıma doğrudan erişim gerektirir; Windows bunu yalnızca yönetici iznine açar.
Uygulama varsayılan olarak **yönetici izni olmadan** çalışır ve bu değerleri "Veri yok" olarak, nedenini yazarak gösterir.

**Ayarlar → Gelişmiş sensörler → Aç**:

1. Neden izin gerektiği açıklanır, onayınız alınır.
2. Tek seferlik Windows UAC onayı istenir ve `PcSaglikAsistani\GelismisSensorler` adlı bir zamanlanmış görev oluşturulur.
   Görev, uygulamayı oturum açılışında yönetici olarak başlatır, böylece her açılışta UAC sorusu çıkmaz.
3. Uygulama yönetici olarak yeniden başlar.

Kapatmak için aynı düğmeye basın (görev silinir). Görev Zamanlayıcı'da da görebilir/silebilirsiniz.

**PawnIO sürücüsü:** Sensör kütüphanesi LibreHardwareMonitor (0.9.6), eski ve Windows Defender tarafından işaretlenen WinRing0
sürücüsü yerine imzalı **PawnIO** sürücüsünü kullanır. CPU sıcaklığının okunabilmesi için PawnIO'nun bilgisayarda kurulu
olması gerekir (resmi sitesi: pawnio.eu). Uygulama sürücüyü kendisi indirmez veya kurmaz; kurulu değilse bunu ekranda belirtir.
PawnIO yoksa, yönetici modunda yaklaşık bir değer için ACPI termal bölgesi denenir. GPU sıcaklığı (NVIDIA/AMD) yönetici izni
gerektirmez.

## Veri ve gizlilik

| Dosya | Konum |
|---|---|
| Ayarlar | `%LOCALAPPDATA%\PcSaglikAsistani\settings.json` |
| Veritabanı (SQLite) | `%LOCALAPPDATA%\PcSaglikAsistani\data.db` |
| Günlükler (7 gün) | `%LOCALAPPDATA%\PcSaglikAsistani\logs\` |

- Klavye/fare kancası kurulmaz; yalnızca **son girdinin zamanı** (`GetLastInputInfo`) okunur.
- Pencere başlıkları kaydedilmez.
- Sistem taraması yalnızca okur: disk sağlığı ve sürücüler WMI'dan, pil Windows'un pil raporundan, güncelleme geçmişi
  Windows Update API'sinden, başlangıç uygulamaları kayıt defterinden **okunarak** alınır. Hiçbir şey internete gönderilmez.
- Mikrofon için yalnızca Windows'un "şu an kullanımda mı" kaydı okunur (toplantı algılama); ses kaydedilmez.
- Ses çalıyor mu? sorusu için yalnızca çıkış aygıtlarının anlık seviyesi (0–1) okunur; ses içeriği okunmaz.
- Dakikalık ölçüm özetleri 7 gün; hatırlatma, mola, kapatma ve bakım olayları 180 gün saklanır.
- Bozuk ayar dosyası `settings.json.bozuk-<tarih>.json` olarak yedeklenir ve varsayılanlarla devam edilir.

## Ölçülen kaynak kullanımı (Debug derlemesi)

Test makinesi: 32 iş parçacıklı CPU, RTX 4080 Laptop + Intel iGPU.

| Durum | Özel bellek | Çalışma kümesi* | CPU |
|---|---|---|---|
| Yalnızca tepside | **67 MB** | 150 MB | tek çekirdeğin %0,57'si (toplamın %0,02'si) |
| Tepside + otomatik kapatma engel denetimleri sürekli | 73 MB | — | tek çekirdeğin %0,52'si |
| Tepside, sistem taramasından sonra (Aşama 3) | 60–62 MB | — | tek çekirdeğin %0,4'ü; taramanın kendisi ~4 sn CPU |
| Pencere açık | 98 MB | 205 MB | tek çekirdeğin ~%2,8'i |

\* Çalışma kümesi, diğer işlemlerle paylaşılan Windows/.NET DLL'lerini de sayar. Görev Yöneticisi'nin "Bellek" sütunu özel belleğe yakındır.

Bu değerlere ulaşmak için arayüz **yazılım çizimi** kullanır. Donanım çizimi hibrit GPU'lu dizüstülerde hem Intel hem NVIDIA
Direct3D sürücülerini yükleyip ~150 MB ek bellek tüketiyordu. Ölçüm aralığı pencere kapalıyken 5 sn'ye çıkar, sensörler 10 sn'de bir okunur.
Otomatik kapatma engelleri (ses, uyku istekleri, işlem listesi) yalnızca özellik açıkken ve kullanıcı en az 1 dk boştayken
denetlenir; işlem listesi en fazla 20 sn'de bir okunur. Sistem taraması on binlerce dosya ve WMI/COM nesnesi işler; bittikten
sonra çöp toplayıcı bir kez "agresif" modda çalıştırılarak bellek işletim sistemine geri verilir (önce 101 MB, sonra 60 MB).

## Mimari

```
src/
  PcSaglik.Core      Saf iş mantığı (Windows'a bağımlı değil, test edilir): ayarlar, ergonomi motoru, sağlık skoru, özetleme,
                     otomatik kapatma motoru, bakım önerileri, "Neden?" açıklamaları, işlem kataloğu
  PcSaglik.Platform  Windows uygulamaları: P/Invoke, PDH sayaçları, LibreHardwareMonitor, etkinlik, zamanlanmış görev,
                     güç işlemleri, işlem örnekleyici, sistem bilgisi okuyucu (WMI, pil raporu, Windows Update), güvenli temizlik
  PcSaglik.Data      SQLite şeması (sürümlü geçişler) ve depolar
  PcSaglik.App       WPF + WPF-UI arayüzü, tepsi, bildirimler, izleme döngüsü
tests/
  PcSaglik.Core.Tests  xUnit v3
```

- **Tek izleme döngüsü** (`MonitoringService`): ölç → ergonomi motorunu besle → dakikalık özet → arayüzü bilgilendir.
  `AutoShutdownService` aynı turlara bağlanır, engelleri toplar ve kararı saf `AutoShutdownEngine`'e (Core) bırakır.
  Hiçbir ölçüm hatası döngüyü durdurmaz; okunamayan değerler "Veri yok" olur.
- **Sistem analizi** (`SystemAnalysisService`): yavaş değişen bilgileri arka planda toplar (`SystemFacts`), Sağlık Skoruna verir
  ve önerileri saf `MaintenanceAdvisor`'a (Core) ürettirir.
- **Bildirimler:** Basit hatırlatmalar Windows toast bildirimidir. Uzun kullanım uyarıları (olası sonuçlar + esneme rehberi)
  ve yönetici modundaki tüm hatırlatmalar uygulama içi, odağı çalmayan bir pencerede gösterilir.
- **Windows ile başlama:** Normal modda `HKCU\...\Run` kaydı, gelişmiş modda zamanlanmış görev. Debug derlemesi bu kaydı yazmaz.

Kullanılan paketler: WPF-UI 4.3 (MIT), H.NotifyIcon.Wpf (MIT), CommunityToolkit.Mvvm (MIT), LibreHardwareMonitorLib (MPL-2.0),
Microsoft.Data.Sqlite (MIT), Microsoft.Toolkit.Uwp.Notifications (MIT), System.Management (MIT), Serilog (Apache-2.0), xUnit v3 (Apache-2.0).

## .exe oluşturma

Tek dosyalık, .NET kurulumu gerektirmeyen sürüm:

```powershell
dotnet publish src/PcSaglik.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Çıktı: `publish\PcSaglikAsistani.exe`. Kurulum dosyası (Inno Setup) Aşama 4'te eklenecek.

Varsayılan ayarlar ve eşikler: [docs/VARSAYILANLAR.md](docs/VARSAYILANLAR.md)
