# Engineering System Map

Bu belge, Inosense sisteminin bileşenlerini, veri akışını, kararları ve doğrulama
yüzeylerini geliştiriciye tek referans noktası sunar. Mimari karar değiştirmeden önce
okunması zorunludur.

## 1. Belge Otorite Sırası

| Kayıt | Dosya | Kapsam |
|-------|-------|--------|
| Tracking sözleşmesi | `contracts/tracking/contract.json` | Tek kaynak manifest; `protocolVersion`, 254-float hand-only buffer düzeni |
| Pairing API | `services/pairing-api/public/openapi.yaml` | Endpoint, token ve durum kodları |
| Araç sürümleri | `toolchain-versions.json` | iOS MediaPipe, Unity, Node, Xcode |
| Mimari kararlar | `docs/adr/` | ADR-0001–ADR-0006; kalıcı sahiplik ve sınırlar |
| Bu belge | `docs/engineering-system-map.md` | Bileşen özeti ve referans navigasyonu |

Üretilen dosyalar (`*.generated.swift`, `*.generated.js`, `BufferLayout.cs`) elle
değiştirilmez; `scripts/generate-tracking-contract.py` çalıştırılarak güncellenir.

## 2. Veri Akışı

### Üretim hattı (canlı tracking)

```
iPhone (AVFoundation → MediaPipe CPU)
  Camera.swift           — AVCaptureVideoDataOutput, CMSampleBuffer
  HandTracker.swift      — MediaPipeTasksVision, .liveStream, .CPU delegate → HandFrame
  TrackingProcessor.swift — HandFrame → OutboundTrackingFrame
  TrackingMessageEncoder.swift — hand-only JSON üretir (protocolVersion 2)
  LocalTrackingTransport.swift / WebSocketServer.swift (InosenseCore)
        │ ws:// LAN
        ▼
Chrome (web shell)
  apps/web/              — WebSocket istemcisi, hand-only JSON → 254-float buffer (ws.js), session polling
        │ Unity WebGL bridge
        ▼
Unity WebGL (InosenseBridge.jslib → WebGLTrackingBridge.cs)
  TrackingController.cs  — 254-float tampondan frame oluşturma ve dağıtım
  WorldHandVisualizer.cs — world landmark görselleştirmesi (TrackingSandbox)
  RigBoneVisualizer.cs   — rig kemik görselleştirmesi (TrackingSandbox)
  MovementOrchestrator.cs — runtime MovementDefinition değerlendirmesi
  MovementResultIndicator.cs — kırmızı/yeşil ekran geri bildirimi
  InosenseBridge_PublishMovementRules → tracking-panel.js — Unity kararlarının web görünümü
```

### Pairing (bulut sınırı)

```
Web → Cloudflare Worker (services/pairing-api/)
  POST   /v1/sessions               — session başlatma
  GET    /v1/sessions/{id}          — endpoint hazır olana kadar polling
  POST   /v1/sessions/{id}/activate — aktivasyon
  DELETE /v1/sessions/{id}          — oturumu kapatma

iPhone → aynı Worker
  POST /v1/sessions/{id}/join      — QR token ile katılma
  PUT  /v1/sessions/{id}/endpoint  — yerel WebSocket adresini kaydetme
```

Landmark verisi ve kamera görüntüsü Pairing API üzerinden geçmez.
Landmark JSON yalnız aynı yerel ağdaki web istemcisine gider.

## 3. Unity Çalışma Yüzeyleri (Capture-free)

### TrackingSandbox sahnesi

Kaynak: `Assets/_Inosense/Tracking/Scenes/TrackingSandbox.unity`  
Assembly: `Inosense.Tracking.asmdef`

| Hierarchy grubu | İçerik |
|----------------|--------|
| `--- MANAGERS ---/Tracking` | `TrackingController` |
| `--- GAMEPLAY ---` | `TrackingVisualizer` prefab (`WorldHandVisualizer × 2`, `RigBoneVisualizer × 1`, `WorldHandPoseDriver × 1`) |
| `--- DEBUG ---/TrackingStatsHud` | `TrackingStatsHud` (korunur) |
| `--- UI ---/AngleRecording` | `TrackingRecordingController`; `SaveRecordingDialog`, `FileNameInput`, `SaveButton`, `CancelButton` |

Prefabın varsayılanında `Hands3D_WorldPreview` kapalı, `RigBonePreview` açıktır.
Teslim sahnesi override'ı düz world iskeletini açar; `RigBonePreview` ve rig mesh'i
kapalı tutar. Ürün görünümü için prefab bayrağı değil sahnedeki etkin durum okunur.

#### Recording ve CSV export (runtime)

Sınıf | Dosya | Rol
------|-------|----
`TrackingRecordingSession` | `Movement/Recording/TrackingRecordingSession.cs` | 152-kolon tracking CSV üretir
`TrackingRecordingController` | `Movement/Recording/TrackingRecordingController.cs` | Button OnClick bağları; save dialog → browser download
`InosenseBridge_DownloadText` | `Assets/Plugins/WebGL/InosenseBridge.jslib` | WebGL blob/anchor download köprüsü

**Serialized alanlar (`TrackingRecordingController`):**
- `_saveRecordingDialog` — `GameObject` (Hierarchy, Inspector'da wired)
- `_fileNameInput` — `TMP_InputField` (Inspector'da wired)

**Public Button OnClick metodları:** `StartRecording`, `OpenSaveDialog`, `SaveRecording`, `CancelSave`

**CSV şeması (152 kolon):**
`timestampMs, handSide, worldLm{0-20}XYZ (63), normalizedLm{0-20}XYZ (63),
jointAngle{0-9} (10), distanceRatio_* (10), rootCurl_* (4)`

#### Canlı açı HUD kaldırıldı

`LiveAngleDiagnosticsHud` ve `LiveAngleRecording` kalıcı olarak silinmiştir.
`TrackingStatsHud` ve `TrackingRecordingSession` korunur.

### Movement Editor (Editor-only)

Assembly: `Inosense.Movement.Editor.asmdef`  
Araç: `Tools → Movement Editor`

| Sınıf | Rol |
|-------|-----|
| `MovementEditorWindow` | Ana Editor penceresi; authoring, preview, CSV import |
| `TrackingRecordingReader` | Tracking CSV okur (152-kolon sözleşmesi); eski Capture CSV reddeder |
| `MovementPreview` / `HandRenderer` | `ReferenceHand` prefab sentetik önizlemesi |

**CSV Import akışı:**
1. `CSV İçe Aktar` butonu → `EditorUtility.OpenFilePanel` (`.csv` filtresi)
2. `TrackingRecordingReader.Read(path)` — salt-okunur import
3. Frame listesi, el tarafı ve süre gösterilir
4. Seçili frame → `MovementDefinition` angle authoring'e uygulanır

Kaynak CSV değiştirilmez. Klasör yolu saklanmaz.

### Runtime Movement değerlendirme

| Sınıf | Assembly | Rol |
|-------|----------|-----|
| `MovementOrchestrator` | `Inosense.Movement.asmdef` | Frame bazlı kural değerlendirmesi |
| `MovementDefinition` | `Inosense.Movement.asmdef` | ScriptableObject; angle/distance/finger kuralları |
| `MovementResultIndicator` | `Inosense.Movement.asmdef` | Kırmızı/yeşil ekran geri bildirimi (korunur) |
| `JointAngleCalculator` | `Inosense.Movement.asmdef` | World landmark → canonical eklem açısı |

## 4. Sahiplik Tablosu

| Sınıf / Modül | Sorumluluk | Statü | Girdi | Çıktı | Test |
|---------------|-----------|-------|-------|-------|------|
| `Camera.swift` | AVFoundation çerçeve yakalama | Runtime/iOS | AVCaptureSession | CMSampleBuffer | Fiziksel cihaz |
| `HandTracker.swift` | MediaPipe CPU delegate | Runtime/iOS | CMSampleBuffer | HandFrame (21 lm) | Fiziksel cihaz |
| `TrackingProcessor.swift` | Frame paketleme (hand-only) | Runtime/iOS | HandFrame | OutboundTrackingFrame | iOS unit tests |
| `TrackingMessageEncoder.swift` | Yerel taşıma için JSON kodlama | Runtime/iOS | OutboundTrackingFrame | `mediapipe` JSON (protocolVersion 2) | iOS build/encoder testleri |
| `WebSocketServer.swift` (InosenseCore) | LAN WebSocket sunucusu | Runtime/iOS | — | ws:// endpoint | `swift test` |
| `PairingClient.swift` (InosenseCore) | Pairing API istemcisi | Runtime/iOS | session JSON | token | `swift test` |
| `apps/web/` | Pairing arayüzü + WebSocket istemcisi | Runtime/Web | QR, ws:// | Unity bridge (254-float) | `npm test` |
| `TrackingController.cs` | Tamponu `TrackingFrame`e dönüştürme ve dağıtım | Runtime/Unity | WebGL köprüsünden 254-float tampon | LastFrame | EditMode/PlayMode |
| `WorldHandVisualizer.cs` | World landmark görselleştirmesi | Runtime/Unity | HandData | Sahne | PlayMode |
| `RigBoneVisualizer.cs` | Rig kemik görselleştirmesi | Geliştirme/Unity; teslim sahnesinde kapalı | Rig bones | Sahne | PlayMode |
| `WorldHandPoseDriver.cs` | World landmarktan rig pozu | Geliştirme/Unity; teslim sahnesinde kapalı | HandData | Rig bones | PlayMode |
| `TrackingStatsHud.cs` | Debug istatistik HUD'ı | Debug/Unity | LastFrame | OnGUI | Manuel |
| `TrackingRecordingSession.cs` | 152-kolon CSV kaydı | Runtime/Unity | HandData | CSV string | EditMode |
| `TrackingRecordingController.cs` | Save dialog + download köprüsü | Runtime/Unity | Button events | browser download | Manuel |
| `MovementOrchestrator.cs` | Kural değerlendirmesi | Runtime/Unity | LastFrame, defs | Sonuç | EditMode/PlayMode |
| `MovementResultIndicator.cs` | Kırmızı/yeşil görsel | Runtime/Unity | Sonuç | Ekran rengi | PlayMode |
| `apps/web/src/tracking-panel.js` | Aktif hareket kurallarını gösterir; değerlendirme yapmaz | Runtime/Web | Unity panel payload'ı | DOM satırları | `npm test`/cihaz smoke |
| `MovementEditorWindow.cs` | Authoring penceresi | Editor/Unity | CSV, ScriptableObject | MovementDefinition | EditMode |
| `TrackingRecordingReader.cs` | Tracking CSV okuyucu | Editor/Unity | .csv dosyası | CsvFrame[] | EditMode |
| `InosenseBridge_ReadBuffer` | Web tamponunu Unity belleğine kopyalama | Runtime/WebGL | Float32Array, revision | HEAPF32 | Web/Unity testleri |
| `InosenseBridge_PublishMovementRules` | Unity kural sonuçlarını web paneline aktarma | Runtime/WebGL | Panel payload | Web paneli | Web/cihaz smoke |
| `InosenseBridge_DownloadText` | CSV indirme köprüsü | Runtime/WebGL | fileName, content | Blob download | Manuel |
| `services/pairing-api/` | Session yönetimi | Cloud/Worker | HTTP | JSON, D1 | Wrangler tests |

## 5. Kabul Edilmiş Kararlar

### Kalıcı kırmızı/yeşil indicator

`MovementResultIndicator` runtime'da full-screen renk geri bildirimi sağlar.
Ekran rengi, landmark kalitesinden değil `MovementOrchestrator` sonucundan alınır.
Bkz. ADR-0004.

### Hareket panelinde tek değerlendirme sahibi

Aktif `MovementEntry` ve kuralların geçme kararını `MovementOrchestrator` üretir.
`InosenseBridge_PublishMovementRules` sonucu web'e iletir; `tracking-panel.js` yalnız
gösterir. Web paneli tracking tamponuna ya da Pairing API'ye yazmaz. Bkz. ADR-0004.

### Canlı açı HUD kaldırıldı; recording kalıcı

`LiveAngleDiagnosticsHud` kalıcı olarak silinmiştir. OnGUI debug çıktısı yoktur.
`TrackingRecordingSession` / `TrackingRecordingController` akışı kalıcı developer çıktısıdır;
debug özelliği değil. Bkz. ADR-0004.

### WorldHandVisualizer ve HandRenderer ayrı sınıflardır

`WorldHandVisualizer` (global namespace) — iPhone tracking canlı world landmark görselleştirmesi.  
`HandRenderer` (`Inosense.Movement`) — Editor'da `ReferenceHand` sentetik önizlemesi.  
Bu iki sınıf kasıtlı olarak ayrıdır; birleştirilmez. Bkz. ADR-0006.

### Hand-only tracking; Arm/Pose hattı kaldırıldı

`PoseTracker`, `PoseFrame`, `pose_landmarker_lite.task`, `ArmVisualizer`, `HandVisualizer`
(normalized küre/çizgi), `HandRigDriver`, `AutoWireHandRigDriver` ve `SetupWorldHandPosePrefab`
kalıcı olarak silinmiştir. Buffer 254 float; `trackingSchemaVersion` JSON'dan kaldırıldı.
Tracking sözleşmesi `contracts/tracking/contract.json` tek kaynağında tutulur.
Bkz. ADR-0003 ve ADR-0006.

### Stale frame ve görsel tutma

Web `ws.js`, son geçerli frame'den 300 ms sonra tamponu stale sayar. Unity
`TrackingController` bu durumda `LastFrame`i geçersiz yapar; hareket değerlendirmesi
eski frame'i kullanmaz. `WorldHandVisualizer` son çizilmiş iskeleti en fazla
0,7 saniye daha gösterebilir. Bu yalnız görsel tutmadır; yeni landmark üretmez
ve landmark FPS düşüşünü çözmez.

### Save dialog → browser download → Editor file picker sınırı

- **Runtime kayıt:** Hierarchy-managed `SaveRecordingDialog` + `TrackingRecordingController` + `InosenseBridge_DownloadText`
- **Editor import:** OS file picker + `TrackingRecordingReader.Read()` — salt-okunur, klasör yolu saklanmaz
- IndexedDB, directory picker veya server-side depolama kullanılmaz.
- Bkz. ADR-0004.

### Capture sistemi kaldırıldı

`Movement/Capture/` ve `com.github.homuler.mediapipe` paketi kaldırılmıştır.
Sebep: Masaüstü webcam MediaPipe pipeline'ı iOS-first mimarisiyle çelişir; `Mediapipe.Runtime`
Unity WebGL'de derlenmez; bakım yükü sıfır değer üretir. iOS tracking hattı ve tracking CSV
akışı korunmaktadır. Bkz. ADR-0004, ADR-0005.

## 6. Doğrulama Matrisi

### Otomatik testler

| Hedef | Komut | Kapsam |
|-------|-------|--------|
| Pairing API | `npm test` (proje kökü) | Sözleşme `--check` + endpoint testleri |
| iOS core | `cd apps/ios && swift test` | InosenseCore birim testleri |
| Unity EditMode | Unity Test Runner (EditMode) | Movement Editor, tracking reader, recording session |
| Unity PlayMode | Unity Test Runner (PlayMode) | TrackingSandbox scene referansları |

### Manuel smoke yüzeyleri

| Yüzey | Kontrol |
|-------|---------|
| Unity WebGL — recording | `Kaydı Başlat` → `Kaydı Bitir` → save dialog açılır → isimli `.csv` browser download oluşur |
| Unity WebGL — HUD | `LiveAngleDiagnosticsHud` sahnede bulunmaz |
| Movement Editor — import | `CSV İçe Aktar` → OS picker → frame listesi gösterilir; kaynak CSV değişmez |
| iOS fiziksel cihaz | MediaPipe CPU delegate, 21 landmark, `hand_landmarker.task` checksum |

### Silme / birleştirme kararı için zorunlu kanıt

Bir bileşeni kaldırmadan veya birleştirmeden önce aşağıdakiler doğrulanmalıdır:

1. **Kaynak taraması** — `rg` ile Assets/, scripts/, toolchain-versions.json, README
2. **Serialized wiring** — Unity `.unity` / `.prefab` YAML incelemesi
3. **Asmdef bağımlılığı** — referans veren assembly'lerin listesi
4. **Bridge ve plugin** — `.jslib`, `Package.swift`, `packages-lock.json` girdisi
5. **Test kanıtı** — kaldırma sonrası tüm ilgili testler geçmeli
