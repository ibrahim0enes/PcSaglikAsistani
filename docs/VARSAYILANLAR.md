# Varsayılan ayarlar ve eşikler

Kaynak: `src/PcSaglik.Core/Settings/AppSettings.cs`. Tüm değerler Ayarlar ekranından veya `settings.json`'dan değiştirilebilir;
aralık dışı değerler otomatik olarak güvenli aralığa çekilir.

## Genel

| Ayar | Varsayılan | Not |
|---|---|---|
| Tema | Sistem | Açık / Koyu / Sistem |
| Windows ile başlat | Açık | Tepside sessiz başlar |
| Gelişmiş sensörler | **Kapalı** | Yönetici izni yalnızca kullanıcı isterse |

## İzleme

| Ayar | Varsayılan | Aralık |
|---|---|---|
| Ölçüm aralığı (pencere açık) | 2 sn | 1–30 |
| Ölçüm aralığı (yalnızca tepside) | 5 sn | 2–60 |
| Dakikalık özet saklama | 7 gün | 1–90 |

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

Aşama 2'de otomatik kapatma eşikleri bu belgeye eklenecek.
