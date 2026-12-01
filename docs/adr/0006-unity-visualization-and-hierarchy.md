# ADR-0006 — Unity Görselleştirme ve Hierarchy Sahipliği

**Durum:** Kabul edildi

## Bağlam

Aynı el frame'ini ayrı normalized çizim, world iskelet ve rig sürücülerinde işlemek konum/ölçek farkı ve çift yazıcı oluşturdu. Teslim görünümünün hangi GameObject tarafından üretildiği, prefab varsayılanı ile sahne override'ı ayrılarak açıklanmalıdır.

## Karar

### Gösterim ve aktiflik

`TrackingSandbox` teslim sahnesinde `TrackingVisualizer/Hands3D_WorldPreview` altındaki sol ve sağ `WorldHandVisualizer` düz world landmark iskeletini gösterir. `RigBonePreview` ve PolyOne rig mesh kökü sahne override'ıyla pasiftir; rig sürücüsü geliştirme yüzeyi olarak korunur. Prefab asset'inin başlangıç aktiflik bayrakları teslim görünümünün otoritesi değildir; sahne override'ı belirleyicidir. `Hands [LEGACY_NORMALIZED]`, `Arms` ve ilgili `HandVisualizer`, `ArmVisualizer`, `HandRigDriver` sistemleri kaldırılmıştır.

`WorldHandVisualizer`, canlı iPhone frame'inin world landmarklarını çizer. Movement Editor'daki `HandRenderer`, `ReferenceHand` sentetik önizlemesini üretir ve ayrı kalır. İkisini birleştirmek, farklı yaşam döngülerini aynı sınıfa taşır.

### Koordinat ve rig sahipliği

`WorldHandDisplaySpace` normalized bilekten ekran çapasını, `WorldLandmarks[i] - WorldLandmarks[0]` farkından ise 3B el şeklini hesaplayan ortak koordinat otoritesidir. Bu dönüşüm hem world çizim hem rig için kullanılır. Rig açıldığında el pozunun tek yazarı `WorldHandPoseDriver` olur: anchor, rig kemikleri, filtre ve uniform ölçeği yönetir; `Awake` sırasında Animator'ın kemik dönüşlerini ezmesini engeller. `RigBoneVisualizer` frame çözmez veya ikinci pose hesaplamaz; sürücünün yazdığı nihai kemik transformlarını çizer. Çalışma sırası `TrackingController` → `WorldHandPoseDriver` → `RigBoneVisualizer` olarak korunur. PolyOne kaynak prefab asset'ine Apply yapılmaz; sahnedeki instance ve bağlantılar yönetilir.

World çizimin kısa süreli son iskeleti tutması sadece görsel karardır. Stale frame'i tekrar geçerli yapmaz ve hareket değerlendirmesine veri sağlamaz. Stale/sürüm kuralları ADR-0003 ve [tracking rehberindedir](../contracts/tracking.md).

### Hierarchy ve Inspector sınırı

Sahnede aktiflik, hareket seçimi, `MovementDefinition` referansları, görsel state nesneleri ve UI Button bağları Hierarchy/Inspector'da görünür olmalıdır. Runtime kodu frame dağıtımı, koordinat dönüşümü, tek rig pose yazımı ve hareket değerlendirmesini üstlenir. Aynı transform veya hareket sonucu için iki aktif runtime yazıcısı bulunamaz. Bilerek yapılan Inspector başlangıç değeri → runtime görünürlük geçişi çift sahiplik sayılmaz; gerçek yaşam döngüsü ve nesne üzerinden doğrulanır.

## Sonuçlar

- Teslim görünümünde yalnız world landmark iskeleti aktiftir; rig mesh ve kemik preview geliştirme aşamasındadır.
- `WorldHandVisualizer` ile `HandRenderer` farklı görevlerde kalır.
- Rig açıldığında mesh ve kemik preview aynı pose kaynağını kullanır.
- Unity scene/prefab `.meta` GUID, override ve script bağlantıları değişiklik sonrası doğrulanmalıdır.

## Reddedilen seçenekler

**Normalized legacy çizimi geri açmak:** İki el temsilini ve ayrı dönüşüm hattını geri getirir.

**World çizimle rig'i teslim sahnesinde birlikte açmak:** Kullanıcıya üst üste iki temsil gösterir.

**Rig kemiğini ayrı frame parser ve filtreyle çizmek:** Pose ve çizim arasında kare/ölçek farkı üretir.

**PolyOne kaynak prefabına Apply etmek:** Üçüncü taraf asseti gereksiz biçimde değiştirir.

## İlgili kaynaklar

- [ADR-0003](0003-mobile-tracking-and-data-contract.md) — el verisi ve frame geçerliliği
- [ADR-0004](0004-unity-movement-authoring-and-runtime.md) — hareket seçimi ve değerlendirme
- [Engineering System Map](../engineering-system-map.md) — sahne bileşenleri ve doğrulama
- [`TrackingVisualizer.prefab`](../../apps/unity/Assets/_Inosense/Tracking/Prefabs/TrackingVisualizer.prefab) — görsel bileşenler
- [`TrackingSandbox.unity`](../../apps/unity/Assets/_Inosense/Tracking/Scenes/TrackingSandbox.unity) — teslim etkinlik override'ları
