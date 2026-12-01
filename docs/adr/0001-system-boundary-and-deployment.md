# ADR-0001 — Sistem Sınırı ve Deployment

**Durum:** Kabul edildi

## Bağlam

Inosense, iPhone kamerasından elde edilen el landmark verisini Unity WebGL oyununa aktarır. Her katmanın veri sahipliği ve sınırı açıktır. Kamera görüntüsünün buluta gitmemesi temel gereksinimdir.

## Karar

Sistem beş bileşenden oluşur; her bileşen tek bir sorumluluğa sahiptir ve veri akışı tek yönlüdür.

| Bileşen | Sorumluluk | Veri sınırı |
|---------|-----------|------------|
| **iOS uygulaması** | MediaPipe'ı çalıştırır, landmark üretir, yerel WebSocket sunucusunu barındırır | Kamera görüntüsü cihazda kalır; landmark JSON yalnız aynı yerel ağdaki web istemcisine aktarılır |
| **Cloudflare Pairing API** | QR eşleşme oturumu, kısa ömürlü tokenlar ve LAN endpoint yönetimi | Landmark, kamera görüntüsü veya oyun verisi taşımaz |
| **Web shell (Chrome)** | WebSocket istemcisi, JSON doğrulama, float tamponu ve Unity WebGL konağı | Pairing API ile HTTPS; iOS ile yerel `ws://` |
| **Unity WebGL** | Tampondan `HandData` üretir; hareket ve görsel akışları yürütür | Harici servis, Pairing API veya buluta landmark yazmaz; geliştirici tarafından başlatılan yerel CSV indirmesini üretebilir |
| **Yerel WebSocket** | iOS → web arası el landmark JSON kanalı | Buluta uğramaz; aynı Wi-Fi ağında doğrudan |

## Sistem Sınırı

- Kamera görüntüsü Pairing API dahil hiçbir sunucuya gönderilmez.
- Landmark verisi yalnız cihaz ile aynı yerel ağdaki `ws://` bağlantısı üzerinden akar.
- Pairing API, oturum ve token yaşam döngüsünün dışında hiçbir şey bilmez.
- Sistem klinik teşhis veya acil durum ürünü değildir; landmark tabanlı oyun/egzersiz uygulamasıdır.

## Deployment

| Katman | Teknoloji | Kapsam |
|--------|-----------|--------|
| Pairing API | Cloudflare Worker + D1 | Yalnız oturum/token; kısa ömürlü kayıtlar |
| Web + Unity WebGL | Statik hosting (GitHub Pages veya eşdeğeri) | `apps/web/dist` |
| iOS | Yerel cihaz kurulumu (App Store değil) | `apps/ios/` |
| Araç zinciri | Sürümleri sabitlenen yerel derleme ortamı | `toolchain-versions.json` ve paket kilitleri |

Release `0.1.0` kapsamı: backend ve frontend yayınlanır; iOS uygulaması geliştirme ekibinin telefonunda yerel istemci olarak çalışır.

## Gerekçe

Kullanıcıya masaüstü kurulumu, ekstra sertifika veya başka bir uygulama yükleme zorunluluğu getirilmemektedir. Yerel ağ mimarisinin yeterli bant genişliği ve düşük gecikme sağladığı mevcut prototipte doğrulanmıştır. Pairing API yalnız bootstrapping sorununu çözer; veri yoluna dahil değildir.

## Sonuçlar

- Chrome Local Network Access izni gerekir.
- Telefon ve bilgisayar aynı Wi-Fi ağında olmalıdır.
- iOS kaynak kodu App Store gönderimi için hazır değildir; bu karar ayrı bir ADR değişikliği gerektirir.
- `ws://` güvenlik durumu kontrollü prototip kapsamındadır; pilot öncesinde ayrı güvenlik kararı gerekir.

## Notlar

Tracking kaydı CSV'si (`TrackingRecordingController` → `InosenseBridge_DownloadText`) yalnız
geliştirici tarafından başlatılan yerel çıktıdır; Pairing API veya buluta veri taşımaz.
Bu akış ADR-0004'te ayrıntılı tanımlanmıştır.

## İlgili Kaynaklar

- `README.md` — sürüm matrisi, kurulum ve komutlar
- [docs/engineering-system-map.md](../engineering-system-map.md) — bileşen detayı ve sahiplik tablosu
- [ADR-0002](0002-pairing-and-local-transport.md) — eşleşme ve yerel transport kararı
- [ADR-0003](0003-mobile-tracking-and-data-contract.md) — mobil tracking kanalının teknik kararı
- `services/pairing-api/public/openapi.yaml` — Pairing API endpoint sözleşmesi
