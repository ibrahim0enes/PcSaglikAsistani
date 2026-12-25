# Varsayılan ayarlar ve eşikler

Kaynak: `src/PcSaglik.Core/Settings/AppSettings.cs`. Tüm değerler Ayarlar ekranından veya `settings.json`'dan değiştirilebilir;
aralık dışı değerler otomatik olarak güvenli aralığa çekilir.

## Genel

| Ayar | Varsayılan | Not |
|---|---|---|
| Dil | Windows'un dili (`auto`) | tr, en, zh, hi, es, ar, fr, pt, ru, de, ja; Windows'un dili bunlardan biri değilse İngilizce |
| Tema | Sistem | Açık / Koyu / Sistem |
| Windows ile başlat | Açık | Tepside sessiz başlar |
| Gelişmiş sensörler | **Kapalı** | Yönetici izni yalnızca kullanıcı isterse |

## İzleme

| Ayar | Varsayılan | Aralık |
|---|---|---|
| Ölçüm aralığı (pencere açık) | 2 sn | 1–10 (arayüz) |
| Ölçüm aralığı (yalnızca tepside) | 5 sn | 2–30 (arayüz) |
| Dakikalık özet saklama | 7 gün | 2–90 (arayüz) |

## Durum eşikleri (Dikkat / Kritik)

| Değer | Dikkat | Kritik | Skor cezası (Dikkat / Kritik) |
|---|---|---|---|
| CPU sıcaklığı | 80 °C | 90 °C | −10 / −25 |
| GPU sıcaklığı | 80 °C | 90 °C | −8 / −20 |
| CPU yükü | %85 | %95 | — (yalnızca renk) |
| RAM kullanımı | %80 | %92 | −8 / −15 |
| Disk doluluğu (en dolu sürücü) | %85 | %95 | −8 / −20 |
| Çalışma süresi | 7 gün | — | −5 |

Sağlık Skoru = 100 − cezalar. 80+ İyi, 60–79 Dikkat, <60 Kritik. Okunamayan sensör ceza almaz, "Veri yok" gösterilir.

## Sağlıklı kullanım

| Hatırlatma | Varsayılan | Aralık |
|---|---|---|
| Göz molası (20-20-20) | 20 dk | 1–240 |
| Duruş kontrolü | 40 dk | 1–240 |
| Mola | 50 dk | 1–480 |
| Mola süresi ("Mola ver") | 5 dk | 1–60 |
| Su içme | 60 dk | 1–480 |
| Boşta kalma = mola | 5 dk girdi yok | 1–60 |
| Erteleme | 10 dk | 1–120 |
| İki hatırlatma arası en az | 3 dk | 0–60 |
| Uzun kullanım kademeleri | 2, 4, 6 saat | en fazla 6 kademe |
| Gece uyarısı | 23:30–05:00, saatte bir | |
| Tam ekran/oyun/sunum/toplantıda bekle | Açık | |

Süreler **etkin kullanım** üzerinden sayılır. Mola (boşta kalma, "Mola ver" veya uyku) göz, duruş ve mola sayaçlarını
ve kesintisiz kullanım oturumunu sıfırlar; su sayacını sıfırlamaz. Tam ekran video izlerken girdi olmasa da süre mola sayılmaz.
Ekran süresine yalnızca son 2 dk içinde girdi olan (veya tam ekran kullanılan) süre eklenir.

**Susturma:** 1 saat, 3 saat veya yarın sabah 08:00'e kadar (en fazla 2 gün). Sayaçlar ve mola algılama sürer; süre dolunca birikenler
en az aralıkla, teker teker gösterilir.

## Kritik uyarılar

| Uyarı | Ne zaman | En sık |
|---|---|---|
| Aşırı ısınma | CPU veya GPU, kritik eşikte 1 dk'dan uzun kalırsa (3 °C altına inene kadar sürüyor sayılır) | 2 saatte bir |
| Disk arızası | Windows diski "Arızalı" bildirirse / "Uyarı" bildirirse | günde bir / haftada bir |
| Dolu disk | Kritik doluluk eşiği aşılır **ve** 50 GB'tan az yer kalırsa | haftada bir |

Hepsi açık gelir, ayrı ayrı kapatılabilir. Açılıştan sonraki ilk 2 dakikada uyarı çıkmaz, iki uyarı arasında en az 5 dk bırakılır. Oyun
veya sunumda bekletilir (ısınma uyarısı en fazla 12 saat). ACPI'den gelen yaklaşık CPU sıcaklığı uyarı üretmez.

## Otomatik kapatma

| Ayar | Varsayılan | Aralık |
|---|---|---|
| Boştayken otomatik uygula | **Kapalı** | |
| Test modu | **Açık** | Kapatmak onay ister |
| İşlem | Uyku | Uyku / Hazırda Beklet / Kapat (hiçbiri zorlanmaz) |
| Bekleme süresi | 30 dk | 1–240 (arayüzde 5–240) |
| Saat aralığı kuralı | Açık: 01:00–07:00 arası 15 dk | 1–240 dk |
| Yalnızca saat aralığında çalış | Kapalı | |
| Uyarı geri sayımı | 60 sn | 15–300 |
| Ertele | 30 dk | 5–240 |
| CPU eşiği (2 dk ort.) | %15 altı | 1–100 |
| Disk eşiği (2 dk ort.) | 10 MB/sn altı | 0,1–2000 |
| Ağ eşiği, indirme + yükleme (2 dk ort.) | 250 KB/sn altı | 1–1.000.000 |
| GPU eşiği (2 dk ort.) | %25 altı | 1–100 |
| Ses/video çalıyorsa bekle | Açık (son 60 sn) | |
| Tam ekran/oyun/sunum/toplantıda bekle | Açık | |
| Uyku engelleme isteklerine uy | Açık | |
| Windows Update çalışırken bekle | Açık | TiWorker, MoUsoCoreWorker, wuauclt |
| İstisna uygulamalar | Boş | en fazla 50 işlem adı |

Bir engel veya meşguliyet olduğunda "sakin" sayacı sıfırlanır; işlem ancak tam bekleme süresi kesintisiz sakin geçerse başlar.
Uygulama açılışında, iptalden sonra ve uyku dönüşünde de sayaç baştan başlar. Bir işlem uygulandıktan sonra kullanıcı
girdi yapana kadar yeniden tetiklenmez.

## İş bitince uyut

| Ayar | Varsayılan | Aralık |
|---|---|---|
| Bitince uygulanacak işlem | Uyku | Uyku / Hazırda Beklet / Kapat (hiçbiri zorlanmaz; son seçilen hatırlanır) |
| Deneme modu | Kapalı (iş başlatılırken seçilir) | |
| Sessizlik süresi | 10 dk | 2–120 |
| Uyarı geri sayımı | 120 sn | 30–600 |
| Başındaysan geri sayım (son 3 dk içinde girdi varsa) | 5 dk | 2–30 (normal geri sayımdan kısa olamaz) |
| Ertele | 15 dk | 5–120 |
| Çalışıyor sayılma: işlemci (1 dk ort.) | Tek çekirdeğin %5'i | 0,5–100 |
| Çalışıyor sayılma: dosya/ağ (1 dk ort.) | 5 KB/sn | 0,5–100.000 (arayüzde 1–500) |
| Çalışıyor sayılma: ekran kartı (1 dk ort.) | %10 (tüm motorların en yükseği) | 1–100 |
| Tüm sistem modu eşikleri | Otomatik kapatmanınkiler | |
| Boşta güç tüketimi | Otomatik: masaüstü 70 W, dizüstü 15 W | 0–1000 W (arayüzde 0–600) |
| Uykudaki / kapalıyken tüketim (sabit) | 2 W / 0,5 W | |
| Elektrik birim fiyatı | Girilmedi (yalnızca kWh) | 0–100 TL/kWh (arayüzde 0–20; para birimi Windows bölge ayarından alınır) |
| Döndüğünde özet göster | Açık | En az 5 dk uzak kalındıysa |

Sabit güvenlik kuralları: en az 2 dk izlenmeden iş bitmiş sayılmaz; iş bittiğinde son 3 dk içinde girdi varsa uyarı uzun
geri sayımla ve odağı çalmadan açılır, ayrıca tam ekran/sunum/toplantı sürüyorsa ertelenir; 2 dk'dan uzun tur boşluğu (uyku) sessizlik sayacını sıfırlar; geri sayım uyku nedeniyle 30 sn'den fazla geç dolduysa
işlem uygulanmaz.

## Bakım önerileri

| Ayar (`settings.json` → `Maintenance`) | Varsayılan | Aralık |
|---|---|---|
| `TempMinAgeDays`: geçici dosya en az kaç günlük olunca silinebilir | 2 gün | 1–90 |
| `TempSuggestGb`: temizlik önerisi eşiği | 1 GB | 0,1–500 |
| `RecycleBinSuggestGb`: Geri Dönüşüm Kutusu önerisi eşiği | 2 GB | 0,1–500 |
| `StartupAppsSuggestCount`: etkin başlangıç uygulaması sayısı | 8 | 1–100 |
| `UpdateSuggestDays`: son Windows (KB) güncellemesinden bu yana | 35 gün | 7–365 |
| `GpuDriverSuggestDays`: ekran kartı sürücüsü yaşı | 180 gün | 30–1000 |
| `BatteryWarningPercent` / `BatteryCriticalPercent`: pil sağlığı | %80 / %60 altı | 20–100 / 10–uyarı |
| `HotMinutesSuggest`: son 7 günde dikkat eşiği üzerinde geçen dakika | 30 dk | 1–10.000 |
| `SsdWearWarningPercent`: SSD ömür kullanımı (yalnızca yönetici modunda okunur) | %80 | 10–100 |

Bu eşikler Ayarlar → Bakım önerileri bölümünden değiştirilebilir.

### Sağlık Skoru kesintileri (Aşama 3 eklemeleri)

| Kalem | Dikkat | Kritik |
|---|---|---|
| Disk sağlığı (Windows bildirimi) | −10 (Uyarı) | −25 (Sağlıksız) |
| Sıcaklık geçmişi (7 gün) | −5 (≥ 30 dk eşik üzerinde) | −8 (kritik sıcaklığa ulaşıldı) |
| Windows güncellemeleri | −5 (yeniden başlatma bekliyor veya ≥ 35 gün) | — |
| Pil sağlığı (yalnızca dizüstü) | −3 (< %80) | −8 (< %60) |

Okunamayan kalemler puan düşürmez ("Veri yok").

### Tarama sıklığı

| Ne | Ne zaman |
|---|---|
| Disk sağlığı, başlangıç uygulamaları, temizlenebilir alan, sıcaklık geçmişi | Açılıştan 1 dk sonra, sonra 6 saatte bir |
| Pil raporu, Windows Update geçmişi, ekran kartı sürücüleri | 12 saatte bir |
| İşlem listesi ("Neden?" ve uygulama tablosu) | Yalnızca Sistem Sağlığı ekranı açıkken, her ölçümde |


## Kullanım raporları

| Ayar | Varsayılan | Aralık |
|---|---|---|
| Uygulama bazlı ekran süresi | Açık | Yalnızca uygulama adı + süre |
| Kategoriler | Verimli, Eğlence, İletişim, Diğer | en fazla 12; Diğer silinemez |
| Verimli: günlük hedef | **4 sa** | 0–12 sa (0 = yok) |
| Eğlence: günlük sınır | **3 sa** | 0–12 sa (0 = yok) |
| İletişim / Diğer | hedef ve sınır yok | |
| Toplam ekran süresi sınırı | Kapalı | 0–16 sa |
| Sınır aşılınca bildir | Açık | sınırda bir kez, +1 sa'te bir kez daha |
| Hedefe ulaşınca bildir | Açık | günde bir kez |
| Haftalık özet | Açık, **Pazartesi 10:00** | önceki hafta < 10 dk ise gösterilmez |
| Uygulama geçmişi saklama | 90 gün | 14–365 |

Varsayılan hedef ve sınırlar genel bir başlangıç noktasıdır (tıbbi öneri değildir); kişisel kullanıma göre değiştirilmelidir.
Karşılaştırma: devam eden dönem önceki dönemin **aynı uzunluktaki** kısmıyla karşılaştırılır. Gece kullanımı 23:00–05:00 arası sayılır.
Tarayıcılar site bazında ayrılmaz (gizlilik) ve varsayılan olarak "Diğer"dedir; tam ekran oyun olarak algılanan bilinmeyen
uygulamalar "Eğlence" sayılır. Kullanıcının yaptığı uygulama → kategori eşleştirmeleri "Varsayılanlara dön" ile silinmez.

## Ayarlar ekranından düzenlenebilenler

Genel, gelişmiş sensörler, sağlıklı kullanım, otomatik kapatma, iş bitince uyut, kullanım raporları (kategori adı/rengi/hedef/sınır, bildirimler,
haftalık özet günü/saati, ekran süresi sınırı, saklama), durum eşikleri (CPU/GPU sıcaklığı, CPU yükü, bellek, disk,
çalışma süresi), bakım önerisi eşikleri ve izleme aralıkları. Arayüz kaydırıcıları makul aralıklarla sınırlıdır; daha uç
değerler `settings.json`'dan verilebilir (yukarıdaki aralıklar dahilinde). Kaydet'e basılınca tümü hemen uygulanır.
