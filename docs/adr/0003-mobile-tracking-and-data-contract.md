# ADR-0003 — Mobil Tracking ve Veri Sözleşmesi

**Durum:** Kabul edildi

## Bağlam

iPhone, MediaPipe'ı çalıştırarak ham landmark verisi üretir ve bunu yerel ağdaki Chrome'a iletir. Tracking hattının güvenilir, deterministik ve Unity ile paylaşılan tek bir sözleşmede olması gerekir. Cihaz içi gesture veya kinematik analiz, hareket tanımlarının iOS bağımsız güncellenebilmesini engeller.

## Karar

### iOS MediaPipe CPU delegate

Hand Landmarker, iOS'ta CPU delegate ile çalışır. Tek, doğrulanabilir inference hattı sağlar. GPU/Metal geçişi ancak ayrı gerçek cihaz performans ölçümüyle değerlendirilir; sessiz geçiş yapılmaz.

Zorunlu model dosyası uygulama bundle'ında bulunur:
- `hand_landmarker.task`

### Kuyruk sahipliği

`TrackingProcessor`, tüm mutable tracking state'ini yalnız `processingQueue` üzerinde tutar. Hand MediaPipe callback'i bu kuyruğa aktarılır. `TrackingProcessor`, Hand frame'ini bekletmeden yayınlar.

`Pairing`, ana aktörde UI ve oturum yaşam döngüsünü yönetir; ham landmark işleme içermez.

### Ham landmark aktarımı

Her el için 21 normalized xyz ve 21 world xyz koordinatının tamamı ham olarak iOS → yerel WebSocket → web → Unity zincirinden geçer.

Cihaz içi gesture, açı, temas veya postür sınıflandırması yapılmaz; oyun mantığı Unity'ye bırakılmıştır. Bu mimari tercih, hareket tanımlarının iOS güncellemesi gerektirmeden Unity'de değiştirilebilmesini sağlar.

Kol/Pose hattı sistemin parçası değildir. `PoseTracker`, pose modeli, Arm JSON alanları ve Unity Arm tipleri kaldırılmıştır. İki el dışındaki veriler sözleşmeye eklenmez.

### Tek sürüm ve tek kaynak

`contracts/tracking/contract.json`, `protocolVersion` ve float tampon düzeninin tek düzenlenebilir kaynağıdır. `trackingSchemaVersion` kullanılmaz. `scripts/generate-tracking-contract.py` manifestten Swift, web ve Worker sabitlerini, Unity `BufferLayout.cs` dosyasını ve OpenAPI `ProtocolVersion` değerini üretir. Üretilen dosyalar elle değiştirilmez. Wire düzeni değiştiğinde `protocolVersion` manifestte artırılır; `--check` unutulan artışı ve üretim farkını reddeder. JSON alanlarının tüm ayrıntıları manifestte yer almaz; [tracking rehberi](../contracts/tracking.md) kod otoritelerini gösterir.

### Web: buffer ve stale kuralı

Web `ws.js`, gelen JSON mesajını tek seferde ve atomik olarak manifestte tanımlı float tamponuna yazar. Stale kuralı `ws.js`'e aittir; geçerli eşik kod ve tracking rehberinde açıklanır. Unity geçersiz frame'i hareket değerlendirmesinde kullanmaz. Görsel tutma, tracking geçerliliğinden ayrıdır (ADR-0006).

### Fail-closed kuralları

| Kural | Sahip | Davranış |
|-------|-------|---------|
| `protocolVersion` manifestle uyuşmaz | `ws.js` | Buffer değişmez, revision artmaz |
| Sıra dışı veya eski frame | iOS | Reddedilir |
| Stale eşiği aşılır | `ws.js` | `isStale()` → true |
| `tracking_lost` mesajı | `ws.js` | Buffer sıfırlanır |
| Aktivasyon öncesi `mediapipe` | `ws.js` | Yoksayılır |
| Kısmen geçersiz mesaj | `ws.js` | Tüm buffer değişmez |

## Sistem Sınırı

- Kamera görüntüsü ve landmark verisi Pairing API dahil hiçbir sunucuya gitmez.
- World landmark gösterim koordinatları Unity görsel katmanında tek yardımcı tarafından dönüştürülür (ADR-0006).

## Değerlendirilen Alternatifler

**Cihaz içi kinematik analiz:** Hareket tanımlarını cihazda tutmak her yeni hareket için iOS güncellemesi zorunlu kılar; Unity'nin tüm ham veriyi almasından daha kısıtlayıcıdır.

**Yalnız index-0 (HandWrist) gönderimi:** Daha az bant genişliği kullanır; ancak Unity oyun modüllerine tüm el geometrisini kapatır.

**GPU/Metal delegate:** Daha hızlı inference; ancak gerçek cihazda tek doğrulanabilir hattı kaldırır, ayrı ölçüm gerektirir.

## Sonuçlar

- Unity `HandData.WorldLandmarks[]` tüm 21 world landmarkı taşır; oyun modülleri bu diziyi okur.
- iOS `AVCaptureVideoDataOutput.alwaysDiscardsLateVideoFrames = true`; frame kuyruğu oluşturulmaz.
- Tracking hattının yeni bir veri türüne genişletilmesi mimari karar ve sözleşme güncellemesi gerektirir.

## Notlar

Tracking kaydı CSV'si (`TrackingRecordingSession` / `TrackingRecordingController`) Unity
tarafındaki geliştirici çıktısıdır; iOS tracking hattı veya bu ADR'deki JSON/buffer
sözleşmesi değiştirilmeden çalışır. Bkz. ADR-0004.

## İlgili Kaynaklar

- [Tracking rehberi](../contracts/tracking.md) — JSON, web tamponu ve Unity köprüsü açıklaması
- `contracts/tracking/contract.json` — sürüm ve tampon düzeninin canonical manifesti
- `contracts/tracking/vectors/` — platform-bağımsız test vektörleri
- `scripts/generate-tracking-contract.py` — manifest → Swift/JS/C#/OpenAPI üretici
- [ADR-0001](0001-system-boundary-and-deployment.md) — sistem sınırı ve deployment
- [ADR-0006](0006-unity-visualization-and-hierarchy.md) — Unity görsel sahipliği
- [docs/engineering-system-map.md](../engineering-system-map.md) — bileşen detayı ve sahiplik tablosu
