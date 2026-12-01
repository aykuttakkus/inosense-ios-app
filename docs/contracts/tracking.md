# Tracking Sözleşmesi

Bu belge, iPhone'dan web'e giden el verisinin nasıl Unity tamponuna dönüştürüldüğünü açıklar. **Geçerli sürüm ve tampon yerleşiminin tek düzenlenebilir kaynağı** [`contract.json`](../../contracts/tracking/contract.json) dosyasıdır. Buradaki sayılar okuma kolaylığı içindir; uyuşmazlıkta manifest geçerlidir.

## Sözleşmenin kapsamı

| Yüzey | Otorite | İçerik |
|---|---|---|
| Protokol sürümü ve float tamponu | `contracts/tracking/contract.json` | `protocolVersion`, landmark sayısı, offsetler ve toplam uzunluk |
| Yerel WebSocket JSON'u | iOS `TrackingMessageEncoder.swift` ve web `ws.js` | Mesaj türleri, alanlar, doğrulama ve aktivasyon davranışı; bunların tamamı manifestten üretilmez |
| Pairing HTTP istek/yanıtları | `services/pairing-api/public/openapi.yaml` | Oturum, token, endpoint ve HTTP hata şemaları |

## Güncel el verisi

`mediapipe` mesajı `streamId`, `sequence`, `timestamp`, `protocolVersion`, `leftHand` ve `rightHand` alanlarını taşır. Her elin `detected` bayrağı vardır. Görülen elde 21 `normalized` ve 21 `world` `{x, y, z}` noktası bulunur; görülmeyen elde iki dizi boştur. Kol, pose, gesture veya hareket sınıflandırması taşınmaz.

Web `ws.js` mesajı doğrulayıp iki eli tek seferde `Float32Array` tamponuna yazar. Geçerli manifestte tampon **254 float**: her el için 1 takip bayrağı + 63 normalized + 63 world sayı. Sol el 0–126, sağ el 127–253 aralığındadır. Unity `WebGLTrackingBridge` ve `TrackingController` bu tamponu okur; Unity doğrudan WebSocket JSON'u çözmez.

`hello`/`hello_ack` bağlantıyı kurar; `stream_start` yeni akışı başlatır; `tracking_lost` tamponu sıfırlar. Web, aktivasyon bitmeden landmark tamponuna yazmaz. `mediapipe` mesajında yanlış `protocolVersion` veya bozuk el dizisi tamponu değiştirmez. Son geçerli frame'den **300 ms** sonra web tamponu stale sayar. Unity'nin düz iskeleti son görünümü kısa süre tutması ayrı bir görsel karardır; tracking frame'i yeniden geçerli yapmaz.

## Üretim ve doğrulama

`scripts/generate-tracking-contract.py`, manifestten Swift, web JS, Worker JS ve Unity `BufferLayout.cs` sabitlerini üretir; ayrıca OpenAPI `ProtocolVersion` enum değerini günceller. Üretilen dosyalar elle değiştirilmez. `--check` manifest/çıktı ayrışmasını ve wire düzeni değiştiğinde unutulan sürüm artışını reddeder.

```bash
python3 scripts/generate-tracking-contract.py --check
npm test
```

[`vectors/`](../../contracts/tracking/vectors/) içindeki dört JSON örneği web parser testlerinde kullanılır. Bu örnekler tüm platformlarda paylaşılan çalışan testler olarak sunulmaz. `ws.js` içindeki bazı offsetler ve `InosenseBridge.jslib` içindeki uzunluk kontrolü hâlâ elle yazılıdır; manifest değişikliğinde bu tüketiciler ayrıca doğrulanmalıdır.

Mimari kararlar: [ADR-0002](../adr/0002-pairing-and-local-transport.md), [ADR-0003](../adr/0003-mobile-tracking-and-data-contract.md) ve [ADR-0006](../adr/0006-unity-visualization-and-hierarchy.md).
