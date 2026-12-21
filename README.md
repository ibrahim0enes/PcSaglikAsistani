# PC Sağlık Asistanı

Bilgisayarı verimli ve sağlıklı kullanmaya yardım eden, sistem tepsisinde hafifçe çalışan bir Windows 10/11 uygulaması.
Arayüz Türkçedir. **Tüm veriler bu bilgisayarda kalır, internete hiçbir veri gönderilmez.**

> Durum: **Aşama 1 tamam.** Tepsi uygulaması, canlı izleme, Genel Bakış, Sistem Sağlığı (ön sürüm), mola hatırlatmaları.
> Aşama 2: boşta kalma + güvenli otomatik kapatma · Aşama 3: "Neden?" analizi + bakım · Aşama 4: raporlar + kurulum dosyası.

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

26 birim testi; ergonomi motorunu (mola algılama, rahatsız etmeme, erteleme, uzun kullanım kademeleri, uyku dönüşü),
Sağlık Skorunu, dakikalık özetleri ve ayar doğrulamasını kapsar.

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
- Mikrofon için yalnızca Windows'un "şu an kullanımda mı" kaydı okunur (toplantı algılama); ses kaydedilmez.
- Dakikalık ölçüm özetleri 7 gün, hatırlatma/mola olayları 180 gün saklanır.
- Bozuk ayar dosyası `settings.json.bozuk-<tarih>.json` olarak yedeklenir ve varsayılanlarla devam edilir.

## Ölçülen kaynak kullanımı (Aşama 1, Debug derlemesi)

Test makinesi: 32 iş parçacıklı CPU, RTX 4080 Laptop + Intel iGPU.

| Durum | Özel bellek | Çalışma kümesi* | CPU |
|---|---|---|---|
| Yalnızca tepside | **67 MB** | 150 MB | tek çekirdeğin %0,57'si (toplamın %0,02'si) |
| Pencere açık | 98 MB | 205 MB | tek çekirdeğin ~%2,8'i |

\* Çalışma kümesi, diğer işlemlerle paylaşılan Windows/.NET DLL'lerini de sayar. Görev Yöneticisi'nin "Bellek" sütunu özel belleğe yakındır.

Bu değerlere ulaşmak için arayüz **yazılım çizimi** kullanır. Donanım çizimi hibrit GPU'lu dizüstülerde hem Intel hem NVIDIA
Direct3D sürücülerini yükleyip ~150 MB ek bellek tüketiyordu. Ölçüm aralığı pencere kapalıyken 5 sn'ye çıkar, sensörler 10 sn'de bir okunur.

## Mimari

```
src/
  PcSaglik.Core      Saf iş mantığı (Windows'a bağımlı değil, test edilir): ayarlar, ergonomi motoru, sağlık skoru, özetleme
  PcSaglik.Platform  Windows uygulamaları: P/Invoke, PDH sayaçları, LibreHardwareMonitor, etkinlik, zamanlanmış görev
  PcSaglik.Data      SQLite şeması (sürümlü geçişler) ve depolar
  PcSaglik.App       WPF + WPF-UI arayüzü, tepsi, bildirimler, izleme döngüsü
tests/
  PcSaglik.Core.Tests  xUnit v3
```

- **Tek izleme döngüsü** (`MonitoringService`): ölç → ergonomi motorunu besle → dakikalık özet → arayüzü bilgilendir.
  Hiçbir ölçüm hatası döngüyü durdurmaz; okunamayan değerler "Veri yok" olur.
- **Bildirimler:** Basit hatırlatmalar Windows toast bildirimidir. Uzun kullanım uyarıları (olası sonuçlar + esneme rehberi)
  ve yönetici modundaki tüm hatırlatmalar uygulama içi, odağı çalmayan bir pencerede gösterilir.
- **Windows ile başlama:** Normal modda `HKCU\...\Run` kaydı, gelişmiş modda zamanlanmış görev. Debug derlemesi bu kaydı yazmaz.

Kullanılan paketler: WPF-UI 4.3 (MIT), H.NotifyIcon.Wpf (MIT), CommunityToolkit.Mvvm (MIT), LibreHardwareMonitorLib (MPL-2.0),
Microsoft.Data.Sqlite (MIT), Microsoft.Toolkit.Uwp.Notifications (MIT), Serilog (Apache-2.0), xUnit v3 (Apache-2.0).

## .exe oluşturma

Tek dosyalık, .NET kurulumu gerektirmeyen sürüm:

```powershell
dotnet publish src/PcSaglik.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Çıktı: `publish\PcSaglikAsistani.exe`. Kurulum dosyası (Inno Setup) Aşama 4'te eklenecek.

Varsayılan ayarlar ve eşikler: [docs/VARSAYILANLAR.md](docs/VARSAYILANLAR.md)
