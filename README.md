# PC Sağlık Asistanı

**[English](README.en.md)**

Bilgisayarı verimli ve sağlıklı kullanmaya yardım eden, sistem tepsisinde hafifçe çalışan bir Windows 10/11 uygulaması.
Arayüz 11 dildedir: Türkçe, English, 简体中文, हिन्दी, Español, العربية, Français, Português (Brasil), Русский, Deutsch, 日本語
(bkz. [Diller](#diller)). **Tüm veriler bu bilgisayarda kalır, internete hiçbir veri gönderilmez.**

> Durum: **sürüm 1.1.0.** Tepsi uygulaması, canlı izleme, Genel Bakış, mola hatırlatmaları, test modlu güvenli
> otomatik kapatma, "Neden?" açıklamalı Sistem Sağlığı ve 24 saat / 7 gün grafikleri, Sağlık Skoru, onaylı tek tık işlemli
> Bakım ekranı, uygulama bazlı kullanım raporları (kategoriler, hedef/sınırlar, haftalık özet), tüm eşiklerin düzenlenebildiği
> Ayarlar ekranı, "İş bitince uyut", kritik uyarılar, hatırlatma susturma, ayar yedeği, rapor dışa aktarma, 11 dil ve kurulum dosyası.

## İndir

- **Kurulum dosyası / taşınabilir exe:** GitHub sayfasındaki **Releases** bölümünde (en son sürüm).
- **winget:** `winget install pcsaglikasistani` (paket kabul edildikten sonra)
- **Microsoft Store:** yayınlandığında bağlantısı tanıtım sayfasında olacak.

Yayınlama adımları ve mağaza metinleri: [docs/YAYINLAMA.md](docs/YAYINLAMA.md). Lisans: [MIT](LICENSE) ·
üçüncü taraf bileşenler: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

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
| `--exit` | Çalışan örneği temiz kapatır (kurulum/güncelleme kullanır) |
| `--uninstall` | Windows ile başlama ve bildirim kaydını, varsa yönetici görevini siler (kaldırıcı kullanır) |

## Test

```powershell
dotnet test --project tests/PcSaglik.Core.Tests
```

203 birim testi; ergonomi motorunu (mola algılama, rahatsız etmeme, erteleme, uzun kullanım kademeleri, uyku dönüşü),
otomatik kapatma motorunu (eşik ortalamaları, engeller, gece aralığı, iptal/erteleme/duraklatma, tek seferlik uygulama,
uyku dönüşü, test modu), bakım önerilerini (her kural, öncelik sırası, risk seviyeleri, eksik veri), "Neden?" açıklamalarını,
Sağlık Skorunu (disk/pil/güncelleme dahil), dakikalık özetleri, ayar doğrulamasını, kullanım raporlarını (dönemler,
karşılaştırma, zaman çizelgesi, hedef/sınır günleri, öne çıkanlar), sınır/hedef uyarılarını, haftalık özet zamanlamasını,
grafik verisinin doldurulmasını, "İş bitince uyut" kararlarını ve çevirileri (eksik/fazla metin, yer tutucular, çoğul biçimler)
kapsar.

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
- **Son 24 saat / 7 gün:** dakikalık özetlerden sıcaklık, yük ve bellek ortalamaları; CPU/RAM/GPU yükü ve sıcaklık grafikleri
  (Dikkat/Kritik eşik çizgileriyle, üzerine gelince değer). Bilgisayarın kapalı olduğu aralıklar boşluk olarak çizilir.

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

## Kullanım raporları (Aşama 4)

**Ne kaydedilir?** Her ölçümde ön plandaki pencerenin **yalnızca uygulama adı** (`chrome`, `code` gibi işlem adı) ve
o dakikada kaç saniye kullanıldığı. Pencere başlıkları, ziyaret edilen siteler, belge adları ve klavye içeriği **kaydedilmez**.
Bu yüzden tarayıcılar site bazında ayrılmaz, varsayılan olarak "Diğer" kategorisindedir. Süre, ekran süresiyle aynı "etkin
kullanım" tanımıyla sayılır: son 2 dk içinde girdi olmalı ya da tam ekran video/oyun açık olmalı. Kilit ekranı sayılmaz.
Ayarlar → Kullanım raporları'ndan kapatılabilir; geçmiş tek tıkla (onaylı) silinebilir.

**Raporlar ekranı**
- **Günlük / Haftalık** (hafta Pazartesi başlar), önceki/sonraki dönem, "Bugün" düğmesi.
- Ekran süresi ve **karşılaştırma**: bugün → dünün aynı saatine kadar; bu hafta → geçen haftanın aynı dönemine; geçmiş
  dönemler → bir önceki tam dönem. Önceki dönemde 10 dk'dan az veri varsa yüzde gösterilmez.
- **Pasta grafik** (kategoriler), kategori listesi: hedef ilerlemesi / sınıra kalan süre, haftalıkta sınırın aşıldığı gün sayısı.
- Mola sayısı, en uzun kesintisiz oturum, hatırlatmalara verilen yanıtlar.
- **Zaman çizelgesi**: günlükte saat saat, haftalıkta gün gün, kategori renkli yığılmış sütunlar.
- **Öne çıkanlar**: değişim, en çok kullanılan uygulama/kategori, hedef ve sınırlar, mola sıklığı, uzun oturumlar, gece kullanımı.
  Genel bilgilendirmedir, tıbbi tavsiye değildir.
- **Uygulamalar**: süre ve pay; her uygulamanın kategorisi listeden değiştirilebilir ("öneri" etiketi = hazır eşleştirme).

**Kategoriler:** Verimli, Eğlence, İletişim, Diğer (+ en fazla 8 özel). ~130 yaygın uygulama hazır eşleştirmelidir
(VS Code, Office, Steam, Spotify, Discord, Teams…). Listede olmayan ve tam ekran oyun olarak algılanan uygulamalar Eğlence sayılır.

**Uyarılar (nazik, Windows bildirimi):** kategori sınırına ulaşınca bir kez, 1 saat daha aşılınca bir kez daha; hedefe ulaşınca
bir tebrik; isteğe bağlı toplam ekran süresi sınırı. Tam ekran/oyun/toplantıda bekletilir. Bildirimdeki "Raporu aç" Raporlar
ekranını açar.

**Haftalık özet:** önceki haftanın (Pzt–Paz) toplamı, değişim, mola sayısı, en uzun oturum ve en çok kullanılan uygulama.
Varsayılan Pazartesi 10:00'dan sonraki ilk kullanımda bir kez; bilgisayar o gün kapalıysa sonraki açılışta gösterilir.

### Aşama 4'ü elle test etme

1. Uygulamayı açın, birkaç dakika farklı uygulamalar (ör. VS Code, tarayıcı, Discord) kullanın. Raporlar ekranı dakikada bir
   yenilenir; pasta grafik, kategoriler, zaman çizelgesi ve uygulama listesi dolar. Grafiklerin üzerine gelince ayrıntı görünür.
2. Uygulamalar listesinde bir uygulamanın kategorisini değiştirin: pasta grafik ve kategori toplamları hemen güncellenir.
3. **Sınır uyarısı (hızlı):** Ayarlar → Kullanım raporları → Diğer kategorisine 15 dk sınır koyun → Kaydet. Tarayıcıda 15 dk
   geçirince nazik bir bildirim gelir. Aynı gün ikinci kez yalnızca 1 saat sonra gelir.
4. **Haftalık özet:** Ayarlar'da gün/saati şu anki saatin öncesine alın. Önceki haftada en az 10 dk kayıt varsa 5 dk içinde
   bildirim gelir (haftada bir kez; tekrar denemek için `data.db` → `app_state` → `weekly_summary_last_week` silinebilir).
5. **Grafikler:** Sistem Sağlığı → "Son 24 saat / 7 gün" → 24 saat / 7 gün geçişi; yük ve sıcaklık grafikleri, eşik çizgileri.
6. **Ayarlar:** eşikleri değiştirin (ör. Bellek: Dikkat → %50) → Kaydet. Genel Bakış'taki renkler ve Sağlık Skoru hemen değişir.
   "Varsayılanlara dön" uygulama-kategori eşleştirmelerinizi korur.

## İş bitince uyut (Aşama 5)

Yapay zeka ajanı, render, büyük indirme ya da uzun bir betik başlatıp yatarsın; iş 2 saatte biter ama bilgisayar sabaha kadar
boşuna açık kalır. "İş bitince uyut" bu boşluğu kapatır: **işi sen seçersin**, iş sürerken bilgisayar uyumaz, iş bitince
güvenli akışla uyur ya da kapanır, döndüğünde de "gece ne oldu" özetini görürsün.

**Başlatma:** tepsi menüsü → "İş bitince uyut…" veya Genel Bakış'taki kart. Pencere, şu an iş yapan uygulamaları ölçüp listeler
(yapay zeka araçları başta: Claude Code, Codex, Ollama, LM Studio, llama.cpp…; render, indirme, derleme, betik). Üç izleme yolu:

| Yol | İş ne zaman bitmiş sayılır? |
|---|---|
| Bir uygulama (ve tüm alt işlemleri) | **Sessizleşince:** işlemci (tek çekirdek %5), dosya/ağ (5 KB/sn) ve ekran kartı (%10, CUDA dahil) 1 dk ortalaması eşiklerin altında 10 dk kalınca. **veya Kapanınca.** Her iki modda uygulama kapanırsa iş biter. |
| Bir klasör | Klasöre (alt klasörler dahil) 10 dk hiçbir dosya yazılmayınca (render çıktısı, indirme klasörü). |
| Tüm sistem | Otomatik kapatmanın CPU/disk/ağ/GPU eşikleri 10 dk boyunca altında kalınca. |

- **Uygulama kökü:** listede tek tek işlemler değil işler görünür. Terminal → pwsh → claude → bash → dotnet zincirinde iş
  "Claude Code"dur; ajanın başlattığı tüm alt işlemler (sonradan başlayanlar dahil) aynı işe sayılır.
- **Uyanık tutma:** izleme sürerken Windows'a "sistem gerekli" denir (`SetThreadExecutionState`); ekran kapanabilir ama bilgisayar
  uyumaz. Bu süre boyunca normal otomatik kapatma da (uyku engelleme isteklerine uyduğu için) bekler. İş bitince bırakılır.
- **Güvenli bitiş:** iş bittiğinde otomatik kapatmanın uyarı penceresi açılır (varsayılan 120 sn geri sayım, açık belge uyarısı,
  İptal / Ertele / Şimdi uygula). Hiçbir zaman zorla kapatılmaz. **Son 3 dk içinde girdi varsa** uyarı 5 dk sürer (Ayarlar'dan
  2–30 dk) ve yazdığın pencereden odağı çalmaz; kullanıyorsan İptal'e basman yeter. Girdi varken tamamen vazgeçilmez, çünkü bazı
  programlar yazılımla fare olayı üretip Windows'a "kullanıcı başında" dedirtir. O sırada tam ekran oyun/sunum/toplantı
  sürüyorsa uyarı ertelenir ve erteleme süresi dolunca yeniden bakılır. Geri sayım sırasında bilgisayar başka nedenle uyuyup uyandıysa uyanır uyanmaz tekrar uyutulmaz.
- **Deneme modu:** pencerede işaretlenirse her şey gösterilir ama hiçbir şey uyutulmaz/kapatılmaz.
- **Sabah özeti:** döndüğünde (ilk girdi) bildirim: işin bitiş saati, bilgisayarın ne kadar uyuduğu (izleme turlarındaki gerçek
  boşluktan ölçülür) ve tahmini tasarruf (kWh; Ayarlar'da elektrik birim fiyatı girildiyse TL). Boşta tüketim varsayılan
  olarak masaüstü 70 W / dizüstü 15 W kabul edilir; Ayarlar'dan değiştirilebilir. Her iş `job_runs` tablosuna yazılır.

### Aşama 5'i elle test etme (deneme modunda)

1. Bir terminalde uzun bir iş başlatın, ör. `pwsh -c "1..60 | % { Start-Sleep 5; Get-ChildItem C:\Windows -Recurse -EA 0 | Out-Null }"`.
2. Tepsi → "İş bitince uyut…" → listede `pwsh` (veya kendi aracınız) görünür → **Deneme modu**'nu işaretleyin → İzlemeyi başlat.
   Genel Bakış kartında "Çalışıyor • işlemci %…" yazar.
3. Hızlı deneme için Ayarlar → İş bitince uyut → Sessizlik süresi 2 dk. İş bitince (veya terminali kapatınca) ~2–3 dk içinde
   uyarı penceresi "TEST MODU" etiketiyle açılır: son 3 dk klavye/fareye dokunduysanız 5 dk, dokunmadıysanız 120 sn sayar.
4. "Şimdi uygula" → "Deneme: hiçbir şey kapatılmadı" bildirimi. En az 5 dk sonra fareyi oynatınca deneme özeti
   ("… uyusaydı tahmini tasarruf … olurdu") gelir.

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
olması gerekir (resmi sitesi: pawnio.eu). Uygulama sürücüyü kendisi indirmez veya kurmaz; kurulu değilse Ayarlar → Gelişmiş
sensörler altında üç adımlık kurulum rehberini, resmi siteyi açan düğmeyi ve "Yeniden denetle" düğmesini gösterir. PawnIO ayrı bir
sürücüdür: onu destekleyen başka programlar da onunla donanıma erişebilir. Kurmazsanız yalnızca kesin CPU sıcaklığı eksik kalır.
PawnIO yoksa, yönetici modunda yaklaşık bir değer için ACPI termal bölgesi denenir. GPU sıcaklığı (NVIDIA/AMD) yönetici izni
gerektirmez.

## Günlük kullanım (1.1.0)

- **Hatırlatmaları sustur:** Tepsi menüsünden 1 saat, 3 saat veya yarın sabaha kadar; "Kullanım & Sağlık" sayfasından 1 saat. Süre
  dolunca hatırlatmalar kendiliğinden döner. Molalar ve ekran süresi sayılmaya devam eder, kritik uyarılar susmaz.
- **Kritik uyarılar:** İşlemci veya ekran kartı 1 dakikadan uzun süre kritik sıcaklıkta kalırsa, Windows bir diskte sorun bildirirse
  veya disk neredeyse dolarsa bildirim çıkar. Her biri Ayarlar'dan kapatılabilir; sıklıkları [VARSAYILANLAR](docs/VARSAYILANLAR.md)
  dosyasındadır. Oyun veya sunum sırasında uyarı bekletilir.
- **Ayar yedeği:** Ayarlar → Genel → Yedekle / Geri yükle. Dosyada yalnızca ayarlar bulunur. Geri yükleme otomatik kapatmayı gerçek
  modda açmaz (test moduna alır), gelişmiş sensör ayarına dokunmaz ve önceki ayarları `settings.json.onceki.json` olarak saklar.
- **Raporu dışa aktar:** Raporlar → Dışa aktar, seçili günü veya haftayı Excel'de açılan bir CSV dosyasına yazar.
- **Yeni sürüme bak:** Ayarlar → Hakkında. Sürüm sayfasını tarayıcıda açar; uygulamanın kendisi internete bağlanmaz.
- Ana pencere son boyutunda ve yerinde açılır; kayıtlı ekran artık yoksa görünen bir ekrana alınır.

## Diller

**Ayarlar → Genel → Dil**. Varsayılan "Windows'un dilini kullan"dır; Windows'un dili listede yoksa İngilizce açılır. Kaydet'e
basınca pencere ve tepsi menüsü hemen yeni dile geçer; uygulama yeniden başlamaz, süren izleme ve sayaçlar kesilmez.

- Kaynak dil Türkçedir: koddaki Türkçe metin aynı zamanda çeviri anahtarıdır (`L.T("…")`, `L.F($"…")`, XAML'de `{l:T '…'}`).
- Çeviriler `src/PcSaglik.Core/Localization/Strings/<kod>.json` dosyalarındadır. Çevirisi olmayan metin Türkçe gösterilir.
- Çoğul biçimler metnin içinde yazılır: `{0|file|files}` (Rusça 3, Arapça 4 biçim; Çince ve Japoncada gerekmez).
- Aynı kelimenin iki anlamı `##` ile ayrılır: `Kapat##bilgisayar`. Ek hiçbir zaman ekranda görünmez.
- Arapçada pencereler sağdan sola dizilir; grafikler ve ölçü birimleri soldan sağa kalır.
- Geçmişe yazılmış olay açıklamaları yazıldıkları dilde kalır. Günlük dosyaları her zaman Türkçedir.
- Çeviriler ana dili konuşan biri tarafından gözden geçirilmedi; düzeltme önerileri ilgili JSON dosyasına yapılabilir.

**Yeni dil eklemek:** `en.json`'u `<kod>.json` olarak kopyalayıp değerleri çevirin, `L.cs` içindeki `Languages` listesine bir satır
ekleyin, testleri çalıştırın. Testler eksik metni, bozuk yer tutucuyu ve yanlış çoğul sayısını gösterir.

## Veri ve gizlilik

| Dosya | Konum |
|---|---|
| Ayarlar | `%LOCALAPPDATA%\PcSaglikAsistani\settings.json` |
| Veritabanı (SQLite) | `%LOCALAPPDATA%\PcSaglikAsistani\data.db` |
| Günlükler (7 gün) | `%LOCALAPPDATA%\PcSaglikAsistani\logs\` |

- Klavye/fare kancası kurulmaz; yalnızca **son girdinin zamanı** (`GetLastInputInfo`) okunur.
- Pencere başlıkları kaydedilmez. Kullanım raporları için yalnızca ön plandaki uygulamanın adı ve süresi kaydedilir
  (bkz. Kullanım raporları); kapatılabilir ve silinebilir.
- Sistem taraması yalnızca okur: disk sağlığı ve sürücüler WMI'dan, pil Windows'un pil raporundan, güncelleme geçmişi
  Windows Update API'sinden, başlangıç uygulamaları kayıt defterinden **okunarak** alınır. Hiçbir şey internete gönderilmez.
- Mikrofon için yalnızca Windows'un "şu an kullanımda mı" kaydı okunur (toplantı algılama); ses kaydedilmez.
- Ses çalıyor mu? sorusu için yalnızca çıkış aygıtlarının anlık seviyesi (0–1) okunur; ses içeriği okunmaz.
- "İş bitince uyut" yalnızca seçilen işlemlerin işlemci süresini, G/Ç bayt sayaçlarını ve ekran kartı kullanımını okur; komut
  satırı, dosya adları veya içerik okunmaz/kaydedilmez. Klasör izlemede yalnızca "son değişiklik zamanı" tutulur.
- Dakikalık ölçüm özetleri 7 gün, uygulama kullanımı 90 gün; hatırlatma, mola, kapatma, bakım olayları ve iş kayıtları 180 gün saklanır.
- Yalnızca Debug derlemesinde `PCSAGLIK_DATA_DIR` ortam değişkeni veri klasörünü değiştirir. Test araçları bunu **mutlaka** kullanmalıdır;
  yoksa kurulu uygulamanın veritabanına yazabilirler.
- Bozuk ayar dosyası `settings.json.bozuk-<tarih>.json` olarak yedeklenir ve varsayılanlarla devam edilir.

## Ölçülen kaynak kullanımı (Debug derlemesi)

Test makinesi: 32 iş parçacıklı CPU, RTX 4080 Laptop + Intel iGPU.

| Durum | Özel bellek | Çalışma kümesi* | CPU |
|---|---|---|---|
| Yalnızca tepside | **67 MB** | 150 MB | tek çekirdeğin %0,57'si (toplamın %0,02'si) |
| Tepside + otomatik kapatma engel denetimleri sürekli | 73 MB | — | tek çekirdeğin %0,52'si |
| Tepside, sistem taramasından sonra (Aşama 3) | 60–62 MB | — | tek çekirdeğin %0,4'ü; taramanın kendisi ~4 sn CPU |
| Yalnızca tepside, kullanım takibi açık (Aşama 4) | **60 MB** | — | tek çekirdeğin %0,68'i (toplamın %0,02'si) |
| Pencere açık (1.1.0, ekran kartı çizimi) | 240–325 MB | 362 MB | — |
| Pencere kapatıldıktan sonra (1.1.0) | 127 MB | 25 MB | — |

\* Çalışma kümesi, diğer işlemlerle paylaşılan Windows/.NET DLL'lerini de sayar. Görev Yöneticisi'nin "Bellek" sütunu özel belleğe yakındır.

Tepside beklerken arayüz **yazılım çizimi** kullanır; ana pencere açılınca ekran kartına geçer. Ekran kartı çizimi hibrit GPU'lu
dizüstülerde hem Intel hem NVIDIA Direct3D sürücülerini yükleyip ~150 MB ek bellek tüketir, ama kaydırmada kare süresini
~28–38 ms'den ~8–14 ms'ye indirir. Pencere kapanınca yazılım çizimine dönülür ve kullanılmayan bellek bırakılır.
Uzun sayfalar (`ProgressiveStackPanel`) küçük dilimler hâlinde kurulur, işlem listesi arka planda ölçülür. Ölçüm aralığı pencere kapalıyken 5 sn'ye çıkar, sensörler 10 sn'de bir okunur.
Otomatik kapatma engelleri (ses, uyku istekleri, işlem listesi) yalnızca özellik açıkken ve kullanıcı en az 1 dk boştayken
denetlenir; işlem listesi en fazla 20 sn'de bir okunur. Sistem taraması on binlerce dosya ve WMI/COM nesnesi işler; bittikten
sonra çöp toplayıcı bir kez "agresif" modda çalıştırılarak bellek işletim sistemine geri verilir (önce 101 MB, sonra 60 MB).

## Mimari

```
src/
  PcSaglik.Core      Saf iş mantığı (Windows'a bağımlı değil, test edilir): ayarlar, ergonomi motoru, sağlık skoru, özetleme,
                     otomatik kapatma motoru, bakım önerileri, "Neden?" açıklamaları, işlem kataloğu, kullanım raporu
                     oluşturucu, sınır/hedef uyarıları, haftalık özet, uygulama kategorileri, çeviriler (`Localization`)
  PcSaglik.Platform  Windows uygulamaları: P/Invoke, PDH sayaçları, LibreHardwareMonitor, etkinlik, zamanlanmış görev,
                     güç işlemleri, işlem örnekleyici, sistem bilgisi okuyucu (WMI, pil raporu, Windows Update), güvenli temizlik,
                     ön plandaki uygulama (yalnızca işlem adı)
  PcSaglik.Data      SQLite şeması (sürümlü geçişler) ve depolar
  PcSaglik.App       WPF + WPF-UI arayüzü, tepsi, bildirimler, izleme döngüsü, kütüphanesiz grafik denetimleri
                     (halka, yığılmış sütun, çizgi; tema renkleriyle, animasyonlu)
installer/           Inno Setup kurulum betiği
build.ps1            Test + yayımlama + kurulum dosyası
tests/
  PcSaglik.Core.Tests  xUnit v3
```

- **Tek izleme döngüsü** (`MonitoringService`): ölç → ergonomi motorunu besle → dakikalık özet → arayüzü bilgilendir.
  `AutoShutdownService` aynı turlara bağlanır, engelleri toplar ve kararı saf `AutoShutdownEngine`'e (Core) bırakır.
  Hiçbir ölçüm hatası döngüyü durdurmaz; okunamayan değerler "Veri yok" olur.
- **Kullanım** (`UsageService`): izleme döngüsünün her turunda ön plandaki uygulamaya etkin saniyeleri ekler, dakikada bir
  `app_usage` tablosuna yazar, 30 sn'de bir sınır/hedefleri, 5 dk'da bir haftalık özeti denetler. Raporu saf
  `UsageReportBuilder` (Core) üretir.
- **İş bitince uyut** (`JobWatchService`): izleme turlarında seçilen işlem ağacını (`ProcessGroupSampler`, Toolhelp32 +
  `GetProcessTimes`/`GetProcessIoCounters`, tüm GPU motorları) veya klasörü örnekler; kararı saf `JobWatchEngine`'e (Core)
  bırakır. Bitince otomatik kapatmanın uyarı penceresini ve `PowerActions`'ı kullanır; özet ve tasarrufu `JobSummary` (Core) hesaplar.
- **Sistem analizi** (`SystemAnalysisService`): yavaş değişen bilgileri arka planda toplar (`SystemFacts`), Sağlık Skoruna verir
  ve önerileri saf `MaintenanceAdvisor`'a (Core) ürettirir.
- **Bildirimler:** Basit hatırlatmalar Windows toast bildirimidir. Uzun kullanım uyarıları (olası sonuçlar + esneme rehberi)
  ve yönetici modundaki tüm hatırlatmalar uygulama içi, odağı çalmayan bir pencerede gösterilir.
- **Windows ile başlama:** Normal modda `HKCU\...\Run` kaydı, gelişmiş modda zamanlanmış görev. Debug derlemesi bu kaydı yazmaz.

Kullanılan paketler: WPF-UI 4.3 (MIT), H.NotifyIcon.Wpf (MIT), CommunityToolkit.Mvvm (MIT), LibreHardwareMonitorLib (MPL-2.0),
Microsoft.Data.Sqlite (MIT), Microsoft.Toolkit.Uwp.Notifications (MIT), System.Management (MIT), Serilog (Apache-2.0), xUnit v3 (Apache-2.0).

## .exe ve kurulum dosyası oluşturma

Hepsi tek komut (testler → yayımlama → kurulum dosyası):

```powershell
.\build.ps1
```

| Çıktı | Açıklama |
|---|---|
| `publish\app\` | .NET kurulumu gerektirmeyen (self-contained, ReadyToRun) uygulama klasörü, ~207 MB |
| `publish\portable\PcSaglikAsistani.exe` | `-Portable` ile: tek dosyalık taşınabilir sürüm, ~72 MB |
| `installer\Output\PcSaglikAsistani-Kurulum-1.1.0.exe` | Kurulum dosyası (Inno Setup 6 kuruluysa), ~59 MB |

`-SkipTests` testleri atlar. Inno Setup 6 kurulu değilse betik kurulum adımını atlayıp nasıl kurulacağını yazar:

```powershell
winget install JRSoftware.InnoSetup
```

Elle yayımlama (tek dosya):

```powershell
dotnet publish src/PcSaglik.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish\portable
```

**Kurulum dosyası** (`installer/PcSaglikAsistani.iss`):
- **Yönetici izni istemez**; kullanıcının kendi klasörüne (`%LOCALAPPDATA%\Programs\PcSaglikAsistani`) kurar, Başlat menüsü
  kısayolu ekler (masaüstü kısayolu isteğe bağlı). Sihirbaz Windows'un dilinde açılır (Çince ve Hintçede İngilizce),
  Windows 10 2004+ x64.
- Güncellemede çalışan sürüm `--exit` ile **temiz** kapatılır (veriler yazılır); zorla sonlandırılmaz.
- Kaldırırken `--uninstall` çalışır: Windows ile başlama ve bildirim kaydı silinir. Gelişmiş sensörler açıldıysa yönetici
  görevi de silinir; bu yalnızca o durumda UAC onayı ister.
- Son olarak **ayarlar, ölçüm geçmişi ve raporların silinip silinmeyeceği sorulur** (varsayılan: Hayır, veriler kalır).
- Kurulum dosyası imzalı değildir; ilk çalıştırmada Windows SmartScreen "Tanınmayan uygulama" uyarısı gösterebilir.

Varsayılan ayarlar ve eşikler: [docs/VARSAYILANLAR.md](docs/VARSAYILANLAR.md)

## Yayınlama (GitHub, winget, Microsoft Store, itch.io)

- `.github/workflows/ci.yml`: her gönderimde derleme ve testler.
- `.github/workflows/release.yml`: `v1.2.3` etiketi gönderilince kurulum dosyası, taşınabilir exe ve `SHA256SUMS.txt` ile
  GitHub sürümü oluşturur.
- `.github/workflows/pages.yml`: `site/` klasöründeki tanıtım ve gizlilik sayfasını GitHub Pages'te yayınlar.
- `installer/winget/New-WingetManifest.ps1`: winget tanım dosyalarını üretir ve doğrular.
- `installer/msix/build-msix.ps1`: Microsoft Store için MSIX paketi üretir (Windows SDK gerekir). Store sürümünde Windows ile
  başlama paketin başlangıç göreviyle yapılır, veriler paketin klasöründe tutulur ve gelişmiş sensörler kapalıdır.

Adım adım rehber ve mağaza metinleri: [docs/YAYINLAMA.md](docs/YAYINLAMA.md).
