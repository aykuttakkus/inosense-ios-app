# ADR-0002 — Eşleşme ve Yerel Transport

**Durum:** Kabul edildi

## Bağlam

Web oyunu başlatıldığında iPhone'un değişebilen LAN IP'sini ve WebSocket portunu bilmez. Kullanıcıya manuel IP girişi veya masaüstü kurulum yaptırılmaması gerekir. Veri yolu kurulumu ile el takip kamerasının başlatılması birbirinden ayrılmıştır.

## Karar

### Eşleşme mekanizması

Web, kısa ömürlü bir Pairing API oturumu oluşturur ve QR kodu gösterir. QR, Universal Link biçimindedir:

```text
https://<pairing-domain>/join/<sessionId>#pt=<pairingToken>
```

iPhone QR'ı okuyarak oturuma katılır, LAN IP, port ve protokol sürümünü Pairing API'ye bildirir. Web, endpoint hazır olana kadar kısa polling yapar; ardından doğrudan yerel WebSocket bağlantısına geçer.

Pairing işlemi tamamlansa da el takip kamerası otomatik başlamaz; bunun için ayrı kullanıcı eylemi gerekir.

### Görev-sınırlı tokenlar

Her oturum için dört bağımsız token kullanılır:

| Token | Yetki |
|-------|-------|
| `pairingToken` | Telefonun oturuma bir kez katılması (QR fragmentinde taşınır) |
| `webAccessToken` | Web polling, aktivasyon ve oturum yönetimi |
| `phoneAccessToken` | Telefon endpoint kaydı/güncellemesi |
| `connectionToken` | Yerel WebSocket `hello` doğrulaması |

Tokenlar 32 byte kriptografik rastgele veriden Base64URL ile üretilir. Ham değerler D1'e yazılmaz; yalnız HMAC-SHA-256 verifier saklanır. QR fragmenti kullanımı, `pairingToken`ın HTTP request target ve Referer header'ına girmesini önler.

### Oturum yaşam döngüsü

| Durum | Süre/Kural |
|-------|-----------|
| Kullanılmamış pairing oturumu | 5 dakika |
| Aktif oturum (ilk `hello_ack`'ten) | 30 dakika (iOS tarafında) |
| `hello_ack` sonrası aktivasyon | Web idempotent `/activate` çağrısı |
| Kapanış, expiry veya pairing sona erme | Tüm tokenları geçersiz kılar |

### Yerel WebSocket transport

`hello` / `hello_ack` el sıkışmasından sonra iPhone `stream_start` yayınlar. Kullanıcı oyunu başlatınca web `startGame` gönderir; kabul edilen `control_ack` Unity WebGL yüklemesini başlatır. Landmarklar bu kanaldan JSON olarak gelir; web doğrulayıp Unity'nin float tamponuna dönüştürür. Tamponun güncel boyutu ve sürümü [tracking manifestindedir](../../contracts/tracking/contract.json).

## Sistem Sınırı

- Pairing API kamera görüntüsü, landmark verisi veya oyun içeriği taşımaz.
- WebSocket trafiği buluta uğramaz; yalnız aynı Wi-Fi ağında akar.
- Tokenlar JavaScript bellekten dışarı (localStorage, sessionStorage, cookie, analytics, üçüncü taraf) çıkmaz.
- Bu karar `ws://` güvenlik durumunu belirlemez; kontrollü prototip kapsamıdır, ayrı güvenlik kararı gerektirir.

## Değerlendirilen Alternatifler

**Manuel IP ve port girişi:** Backend gerektirmez; ancak son kullanıcı için hata riski yüksektir.

**Bulut WebSocket relay:** Farklı ağlarda çalışır; ancak landmark verisini internete çıkarır ve gecikme ekler.

**Masaüstü Node.js bridge:** Mevcut altyapıyla çalışır; kullanıcıya masaüstü kurulumu zorunlu kılar.

**Tek ortak token:** Daha az alan kullanır; ancak bir sızıntı tüm oturum yetkilerini açar.

## Sonuçlar

- Küçük bir HTTPS backend zorunludur (Cloudflare Worker + D1).
- Oturum ve token yaşam döngüsü backend tarafından yönetilir.
- Landmark akış gecikmesi backend'den etkilenmez.
- Universal Link, iOS uygulama yüklü olmadığında HTTPS fallback sağlar.

## Notlar

Tracking kaydı CSV indirme ve Movement Editor import akışı bu protokolün parçası değildir;
yalnız Unity WebGL içinde gerçekleşir. Bkz. ADR-0004.

## İlgili Kaynaklar

- [ADR-0001](0001-system-boundary-and-deployment.md) — sistem sınırı ve deployment
- [docs/engineering-system-map.md](../engineering-system-map.md) — bileşen detayı ve sahiplik tablosu
- `services/pairing-api/public/openapi.yaml` — canonical OpenAPI sözleşmesi
