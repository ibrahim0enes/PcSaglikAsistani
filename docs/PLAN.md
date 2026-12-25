# Geliştirme planı

Tarih: 25.12.2026 · Durum: **Aşama A (1.0.1) yayınlandı, Aşama B (1.1.0) hazır, henüz yayınlanmadı**; C ve D onay bekliyor

## 1. Bulunan hatalar

### 1.1 Hatırlatma penceresi ekrandan taşıyor, düğmeler görünmüyor

Yeniden oluşturuldu: 11 dilde altı hatırlatma türünün hepsi ayrı bir kopyada ölçüldü
(çalışma alanı 1707×1019 birim, yani 2560×1600 ekran, %150 ölçek). Türkçe sonuçlar:

| Hatırlatma | Ekranın altına taşma | Esneme rehberi açılınca |
|---|---|---|
| Mola | 115 birim | 391 birim |
| Uzun kullanım | 194 birim | 471 birim |
| Gece | 119 birim | — |
| Duruş | 21 birim | — |
| Göz, Su | yok | — |

En kötü durum Fransızca uzun kullanım uyarısı: rehber açıkken 616 birim.

**Neden:** Pencere, yeri hesaplanırken henüz 258 birim yüksekliğinde. Metinler yerleşince uzuyor ama yeri yeniden
hesaplanmıyor. Düğmeler en altta olduğu için ilk onlar kayboluyor. Pencerede kapatma (X) düğmesi, Esc desteği ve kaydırma
da yok; mola ve uzun kullanım uyarıları yanıtsız kalınca ancak 5 dakika sonra kapanıyor.

**Kimi etkiler:** Bu pencere, gelişmiş sensörler açıkken bütün hatırlatmalarda, kapalıyken yalnızca uzun kullanım uyarısında
ve Windows bildirimi gösterilemediğinde kullanılıyor.

**Çözüm:**
- Pencere her boyut değiştiğinde sağ alt köşeye yeniden oturur.
- Yükseklik çalışma alanını aşamaz; uzun içerik kendi içinde kayar, **düğmeler her zaman görünür**.
- Sağ üste **X** eklenir; pencereye tıklandıktan sonra **Esc** de kapatır. İkisi de "Atla" sayılır.
- Fare pencerenin üzerinde hareket ettikçe otomatik kapanma süresi yeniden başlar.

### 1.2 Uygulama tepsideyken kısayol pencereyi açmıyor

Gelişmiş sensörler açıkken masaüstü/Başlat kısayoluna basınca hiçbir şey olmuyor. Günlükte bugün, uygulama
çalışırken bu şekilde sessizce kapanan 8 deneme var (kod ve günlükten bulundu, ayrı kopyada henüz denenmedi).

**Neden:** Kısayol, yönetici görevini başlatmayı deniyor. Görev zaten çalıştığı için Windows yeni pencere açmıyor ama
"başarılı" döndürüyor; uygulama da çalışan örneğe "pencereni göster" demeden kapanıyor.

**Çözüm:** Önce çalışan örnek var mı diye bakılır, varsa penceresi öne getirilir. Normal izinli kısayolun yönetici örneğine
haber verebilmesi için bu sinyale (yalnızca "pencereyi göster") aynı kullanıcı adına dar bir izin tanımlanır.

### 1.3 Küçük ekranlarda büyük pencereler

"İş bitince uyut" penceresi 780, ana pencere 800 birim yüksekliğinde açılıyor. Hesapla: 1920×1080 ekran %150 ölçekte yaklaşık
672, 1366×768 ekran ise yaklaşık 728 birim yer bırakıyor; yani iki pencere de taşar. Bu durum henüz denenmedi.

**Çözüm:** Bütün pencereler açılırken çalışma alanına sığdırılır. Kapatma uyarısı ve mola penceresi de aynı korumayı alır;
kapatma uyarısındaki **İptal** düğmesi hiçbir koşulda ekran dışında kalmaz.

### 1.4 Aşama A sonucu (25.12.2026)

- 11 dil × 3 ekran yüksekliği (1019, 672, 569 birim) ile bütün hatırlatmalar (rehber kapalı/açık), mola, kapatma uyarısı,
  "İş bitince uyut" ve ana pencere ölçüldü: taşan pencere veya gizli kalan düğme yok. 212 birim testi geçti.
- Kısayol, ayrı adlı bir kopyada uygulama açılırken, tepsideyken ve gelişmiş sensörler açıkken pencereyi açtı. İzin engelinin
  aşıldığı, düşük izinli bir işlemle ayrıca denendi. 1.0.1 geliştiricinin bilgisayarına kurulduktan
  sonra gerçek yönetici örneğiyle de denendi: Başlat menüsü kısayolu pencereyi öne getirdi.
- Ek düzeltme: kurulum dosyası, yönetici modunda çalışan programı fark etmeden devam ediyordu. Artık önce Windows onayıyla
  kapatmayı deniyor, program hâlâ açıksa hiçbir dosyaya dokunmadan duruyor. (Onay penceresi yolu henüz denenmedi.)

## 2. Eksikler

| # | Eksik | Neden önemli | Öncelik |
|---|---|---|---|
| E1 | Hatırlatmaları geçici susturma yok (yalnızca otomatik kapatma durdurulabiliyor) | Film, sınav veya yoğun işte tek yol ayarlardan tamamen kapatmak | Yüksek |
| E2 | Kritik durumda bildirim yok (aşırı ısınma, disk sağlığı, dolu disk) | Uyarı yalnızca pencere açılınca görülüyor; bir sağlık asistanından ilk beklenen şey | Yüksek |
| E3 | Yeni sürüm çıktığını öğrenme yolu yok | Bu sürümdeki düzeltmeler mevcut kullanıcılara ulaşmaz | Yüksek |
| E4 | Ayarları yedekleme / geri yükleme yok | Bilgisayar değişince her şey baştan ayarlanıyor | Orta |
| E5 | Raporları dışa aktarma yok | Veri kullanıcının, ama dışarı alamıyor | Orta |
| E6 | İşlemci sıcaklığı PawnIO sürücüsü olmadan okunamıyor (bu bilgisayarda da kurulu değil) | Ekranda nedeni yazıyor ama kurulum adımları gösterilmiyor | Orta |
| E7 | Pencere boyutu ve yeri hatırlanmıyor | Küçük ama her gün görülen bir pürüz | Düşük |
| E8 | Yüksek karşıtlık teması desteklenmiyor; ekran okuyucu etiketleri çok az | Erişilebilirlik | Düşük |
| E9 | Dosyalar kod imzalı değil; çevirileri ana dili konuşan biri okumadı | SmartScreen uyarısı ve olası çeviri hataları. İmza ücretli olabilir, ayrı karar ister | Ayrı karar |

## 3. Ekleme önerileri

| # | Öneri | Ne işe yarar |
|---|---|---|
| Ö1 | **Güç asistanı** | Pilde/prizde durumuna göre Windows güç modu önerir, ekran ve uyku sürelerini sade bir ekrandan gösterir, boşta harcanan enerjiyi yaklaşık TL olarak yazar |
| Ö2 | **Dürüst performans** | "Bilgisayarım neden yavaş?" sorusuna ölçümle yanıt: açılışı yavaşlatanlar, belleği dolduranlar, ısınınca yavaşlama. Kayıt defteri temizliği veya "RAM hızlandırma" yok |
| Ö3 | **Kara kutu** | Donma veya beklenmedik kapanmadan önceki son dakikaların sıcaklık ve yük kaydını gösterir |
| Ö4 | **Haftalık sağlık kartı** | Skor, ekran süresi ve molaları tek görselde özetler; paylaşmak kullanıcıya kalır |
| Ö5 | **Güvenlik durumu** | Virüsten koruma, güvenlik duvarı ve disk şifreleme açık mı; yalnızca okur, hiçbir ayarı değiştirmez |

## 4. Aşamalar

| Aşama | Sürüm | İçerik |
|---|---|---|
| **A. Düzeltmeler** | 1.0.1 | 1.1, 1.2, 1.3 |
| **B. Günlük kullanım** | 1.1.0 | E1–E7 |
| **C. Güç asistanı** | 1.2.0 | Ö1 |
| **D. Dürüst performans** | 1.3.0 | Ö2, ardından Ö3 |
| **Sonra** | — | Ö4, Ö5, E8 |

**Öneri:** Önce yalnızca A yapılıp 1.0.1 olarak yayınlansın. Yayındaki sürümü indiren herkes 1.1'deki hatayla karşılaşabilir.

### Her aşamada yapılacak kontroller
- Mevcut 203 test ve yeni davranışın testleri.
- Pencereler: 11 dil × bütün hatırlatma türleri × küçük ve büyük çalışma alanı; hiçbir düğme ekran dışında kalmamalı.
- Denemeler ayrı veri klasöründe yapılır; gerçek kayıtlara dokunulmaz, gerçek kapatma/uyku/temizlik çalıştırılmaz.
- Bilgisayardaki programı güncellemek ve yeni sürümü yayınlamak ayrı ayrı onaylanır.

### Aşama B sonucu (1.1.0)
- E1–E7 yapıldı ve 10 dile çevrildi. E3'te önerilen yol seçildi: uygulama hiç bağlanmaz, düğme sürüm sayfasını tarayıcıda açar.
- 257 birim testi geçti (45'i yeni). Ayarlar, Kullanım & Sağlık, Raporlar ve Sistem Sağlığı sayfaları ile uyarı penceresi 11 dilde, iki
  pencere boyutunda ölçüldü. Bu sırada bulunan kesik başlıklar, sarmayan notlar ve pencerenin görev çubuğunun altına taşması düzeltildi.
- Uyarı servisi sahte ölçümlerle denendi: açık hatırlatmanın üstüne binmiyor, tekrar etmiyor, yeniden başlatınca hatırlıyor.
- **Denenmedi:** gerçek PawnIO kurulumu, yönetici modunda "Yeniden denetle" sonrası yeniden başlatma, dosya seçme pencereleri, uyarının
  Windows bildirimi olarak görünümü, farklı ölçekli iki ekran.

## 5. Onay gerektiren karar: sürüm denetimi (E3)

Bugünkü söz: "internete hiçbir veri gönderilmez". Bu yüzden öneri, uygulamanın kendiliğinden **hiç bağlanmaması**: Ayarlar'a
"Yeni sürüme bak" düğmesi konur ve düğme yalnızca tarayıcıda sürüm sayfasını açar. Otomatik denetim daha kullanışlı olur ama
GitHub'a bağlanmayı gerektirir; istenirse varsayılanı kapalı bir seçenek olarak eklenir.

## 6. Değişmeyen kurallar
- Zorla kapatma yok, kayıt defteri "optimizasyonu" yok.
- Veriler yerelde kalır; klavye içeriği ve pencere başlıkları kaydedilmez.
- Silen veya kapatan her işlem kullanıcı onayı ister; yönetici izni yalnızca gerektiğinde ve nedeni yazılarak istenir.
