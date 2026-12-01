# ADR-0004 — Unity Hareket Authoring ve Runtime

**Durum:** Kabul edildi

## Bağlam

Inosense, fizik/klinik egzersiz hareketlerini Unity oyununa input olarak sunmak üzere bir
hareket tanımlama sistemi içerir. Sistemin üç bağlamı vardır: Movement Editor ile tanım
authoring, iPhone tracking CSV'sinin Editor'a importu ve iPhone tracking hattıyla runtime
değerlendirme. Masaüstü webcam ile çalışan Capture sistemi denenmiş ve kaldırılmıştır
(bkz. Capture Emekliliği). Bu üç bağlam aynı canonical açı sözleşmesini paylaşır.

## Karar

### Modüller ve sınırlar

| Modül | Sorumluluk | Bilmemesi gerekenler |
|-------|-----------|---------------------|
| **TrackingRecordingSession** | iPhone tracking verisinden 152-kolon CSV üretir | Oyun, WebSocket, `TrackingController` |
| **TrackingRecordingController** | Save dialog UI yaşam döngüsü; `InosenseBridge_DownloadText` ile browser download | WebSocket taşıması, CSV şeması |
| **Movement Editor** | Tracking CSV önizler, açı/tolerans/mesafe kuralı düzenler, `MovementDefinition` asset'i üretir | WebSocket, iOS ayrıntıları, runtime görsel |
| **TrackingRecordingReader** | Yalnız `TrackingRecordingSession` çıktısı olan 152-kolon tracking CSV'sini okur; eski Capture CSV reddedilir | Oyun, runtime |
| **Runtime** | Ham iPhone el verisini tanımlayla karşılaştırır; `MovementMatch` üretir | WebSocket, CSV, UnityEditor |
| **HandRenderer** | Movement Editor'da `ReferenceHand` sentetik önizlemesini çizer | MediaPipe, `TrackingController`, CSV, canonical açı hesabı |
| **Web hareket paneli** | Unity'nin yayımladığı aktif hareket ve tekil kural sonuçlarını gösterir | Kural matematiği, movement asset sahipliği, WebSocket protokolü |

### Tracking kaydı ve CSV export (runtime)

Kullanıcı TrackingSandbox'ta `Kaydı Başlat` → `Kaydı Bitir` akışını tamamlar:

1. `TrackingRecordingController.StartRecording()` → `TrackingRecordingSession.Start()`
2. Her `Update()` döngüsünde `TrackingController.LastFrame`'den aktif el kaydedilir.
3. `OpenSaveDialog()` → CSV tamamlanır; `SaveRecordingDialog` aktif olur.
4. Geliştirici dosya adını girer, `SaveRecording()` çağrılır.
5. `InosenseBridge_DownloadText(fileName, csv)` → tarayıcı normal Downloads akışına indirir.

`[DllImport("__Internal")]` yalnız `#if UNITY_WEBGL && !UNITY_EDITOR` içinde tanımlanır;
Editor/non-WebGL'de `Debug.Log` fallback çalışır.

**CSV şeması (152 kolon):**
`timestampMs, handSide, worldLm{0-20}XYZ (63), normalizedLm{0-20}XYZ (63),
jointAngle{0-9} (10), distanceRatio_* (10), rootCurl_* (4)`

### Movement Editor — tracking CSV import

1. `CSV İçe Aktar` butonu → `EditorUtility.OpenFilePanel` (`.csv` filtresi)
2. `TrackingRecordingReader.Read(path)` — 152-kolon tracking header zorunludur; hata
   durumunda `RecordingReadResult.Fail` döner.
3. Frame listesi, el tarafı ve süre gösterilir.
4. Seçili frame → `MovementDefinition` angle authoring'e uygulanır.

Kaynak CSV değiştirilmez. Klasör yolu saklanmaz.

### Canonical açı sözleşmesi

On eklem açısı üç nokta `A` (proksimal), `B` (eklem), `C` (distal) üzerinde hesaplanır:

```text
flexion = 180° - acos(clamp(dot(normalize(A−B), normalize(C−B)), −1, 1))
```

| Eklem | Landmark üçlüsü |
|-------|----------------|
| Thumb MCP | 1 → 2 → 3 |
| Thumb IP | 2 → 3 → 4 |
| Index PIP | 5 → 6 → 7 |
| Index DIP | 6 → 7 → 8 |
| Middle PIP | 9 → 10 → 11 |
| Middle DIP | 10 → 11 → 12 |
| Ring PIP | 13 → 14 → 15 |
| Ring DIP | 14 → 15 → 16 |
| Pinky PIP | 17 → 18 → 19 |
| Pinky DIP | 18 → 19 → 20 |

Geçersiz landmark veya degenerate segment durumunda açı geçersiz sayılır. Hesap Editor ve
Runtime'da aynı `JointAngleCalculator`'dan yapılır.

### MovementDefinition yapısı

Bir `MovementDefinition` asset'i üç kural kategorisini `AND` sonucuyla değerlendirir:

- **JointAngleRules** — seçili eklem için hedef açı ve asimetrik tolerans
- **DistanceRules** — iki normalized landmark arasındaki oran (IndexMCP–PinkyMCP avuç içi
  genişliğine normalize)
- **FingerFlexionLimitRules** — seçili parmak için MCP, PIP ve DIP üst sınırları

Boş tanım kaydedilemez. Tolerans `0°`'den büyük olmalıdır.

### Runtime değerlendirme

```csharp
MovementMatch Evaluate(TrackingFrame frame, MovementDefinition definition)
```

- `IsCorrect`: tüm aktif kurallar geçerse `true`
- `FailureReason`: `None`, `FrameStale`, `SelectedHandMissing`, `InvalidAngle`,
  `InvalidDefinition`, `OutOfRange`

`MovementOrchestrator`, sahnedeki `MovementSet` ve `MovementEntry` bileşenlerinden oluşan
Hierarchy'yi okur; sibling sırasına göre ilk eşleşen tanımı `HasMatch` ve
`MatchedDefinition` olarak sunar.

### Web hareket kuralı paneli

Aktif hareket seçiminin ve her açı, mesafe veya flexion kuralının geçme kararının tek sahibi Unity'dir. `MovementOrchestrator`, yalnız Hierarchy'deki aktif `MovementEntry` tanımlarından panel payload'ı üretir. `InosenseBridge_PublishMovementRules` bu türetilmiş sonucu web'e iletir; `apps/web/src/tracking-panel.js` her hareketin kurallarını gösterir. Web, landmarklardan açı hesaplamaz, ikinci evaluator çalıştırmaz veya movement asset'lerini yönetmez. Panel payload'ı tracking JSON'una, yerel WebSocket'e ya da float tamponuna eklenmez. Ürün görünümündeki her tekil kural satırı kendi Unity `passed` sonucunu gösterir; genel hareket sonucu bu satırların kararını değiştirmez. Ayrıntılı sunum ve geçmiş uygulama adımları [Spec-010](../../specs/010-web-movement-rule-panel/spec.md) içindedir.

### MovementResultIndicator

`MovementResultIndicator`, yalnız `HasMatch` sonucuna göre hazır görsel state'lerin
aktifliğini değiştirir. Renk, sprite, boyut ve konum Inspector'dan atanır; script görsel
özellik üretmez. Bu ürün davranışıdır; cleanup adayı değildir.

### TrackingStatsHud

`TrackingStatsHud` korunur. `LiveAngleDiagnosticsHud` kalıcı olarak kaldırılmıştır.
OnGUI açı/oran debug çıktısı yoktur.

### Hierarchy + Inspector kompozisyonu

```text
--- MANAGERS ---
└── Movement
    ├── Active Movement Sets
    │   └── [MovementSet]
    │       └── [MovementEntry → MovementDefinition.asset]
    └── MovementOrchestrator

--- UI ---
└── AngleRecording  (Canvas)
    ├── [TrackingRecordingController]
    │   serialized: _saveRecordingDialog, _fileNameInput
    ├── StartButton  → StartRecording()
    ├── StopButton   → OpenSaveDialog()
    └── SaveRecordingDialog  (başlangıçta devre dışı)
        ├── FileNameInput  (TMP_InputField)
        ├── SaveButton    → SaveRecording()
        └── CancelButton  → CancelSave()

--- UI ---
└── MovementHud
    └── Indicator
        ├── MovementResultIndicator
        ├── IncorrectState/Image
        ├── CorrectState/Image
        └── MovementName/Text
```

### Capture emekliliği

Masaüstü Unity MediaPipe ile yapılan webcam Capture denemesi, iPhone'daki MediaPipe hattıyla
aynı sonuçları güvenilir biçimde üretmemiştir. Küçük landmark/açı farkları, yalnız
doğru/yanlış dönen movement değerlendirmesinde tutarsız sonuç riski yaratmaktadır. Ayrıca
`Mediapipe.Runtime` paketi Unity WebGL'de derlenmemektedir.

Kaldırılanlar:
- `Movement/Capture/` ağacı (scene, assembly, kod, testler, `.meta` dosyaları)
- `com.github.homuler.mediapipe` Unity paketi ve manifest/lockfile girdisi
- setup-mediapipe.sh kurulum betiği
- Toolchain, README ve verify-toolchain içindeki Unity plugin referansları

Korunanlar: iOS MediaPipe CPU delegate hattı, Tracking V2 sözleşmesi, `HandRenderer`/
`ReferenceHand`, `TrackingRecordingSession` / `TrackingRecordingController`.

## Sistem Sınırı

- Hareket paneli tracking JSON'unu, WebGL tracking köprüsünü ve float tamponu sözleşmesini değiştirmez.
- Kamera görüntüsü veya video kalıcı olarak kaydedilmez; yalnız landmark/açı/zaman verisi
  saklanır.
- Bu sistem klinik teşhis veya acil durum ürünü değildir.
- `InosenseBridge_DownloadText` yalnız `#if UNITY_WEBGL && !UNITY_EDITOR` içinde çağrılır;
  browser download WebGL build'e özgüdür.

## Değerlendirilen Alternatifler

**Makine öğrenmesi sınıflandırması:** 3–4 tekrar ML modeli eğitmek için yetersizdir.

**Cihaz içi kinematik analiz:** Her yeni hareket için iOS güncellemesi gerektirir.

**Tek genel set asset'i:** Sahne hiyerarşisinde hangi hareketlerin aktif olduğunu görünmez
kılar.

**Directory picker / IndexedDB:** Browser güvenlik izni karmaşıklığı ekler; normal Downloads
akışı yeterlidir.

**Web'de ikinci hareket evaluator'ı:** Kural matematiğini ve aktif asset listesini iki platformda çoğaltır; reddedildi.

## Sonuçlar

- `JointAngleCalculator` Editor ve Runtime'da aynı değeri üretmelidir; round-trip farkı
  `≤ 0.5°` olmalıdır.
- Tracking CSV yalnız `TrackingRecordingSession`'ın 152-kolon sözleşmesini karşılarsa
  Movement Editor'a import edilebilir.
- Hierarchy tabanlı kompozisyon, hangi hareketlerin aktif olduğunu doğrudan Inspector'dan
  görmeyi sağlar.

## İlgili Kaynaklar

- [ADR-0003](0003-mobile-tracking-and-data-contract.md) — tracking hattı ve tampon sözleşmesi
- [ADR-0001](0001-system-boundary-and-deployment.md) — WebGL deployment sınırı
- [docs/engineering-system-map.md](../engineering-system-map.md) — bileşen detayı ve sahne wiring
- `apps/unity/Assets/_Inosense/Movement/` — Unity kaynak kodu
