# ADR-0005 — Araç Zinciri, Test ve Kanıta Dayalı Denetim

**Durum:** Kabul edildi

## Bağlam

Node, Swift ve Unity bağımlılıkları farklı yöneticilerle çözülür. Teslim denetimi ayrıca yerel çalışma ağacındaki kaynak, Unity serialization ve testleri birlikte okumalıdır. Tek bir liste paket kilitlerinin; statik tarama da gerçek sahne veya cihaz testinin yerini alamaz.

## Karar

### Yeniden üretilebilir kurulum

| Alan | Otorite |
|---|---|
| Node/web/API | `package.json`, `package-lock.json`; kurulum `npm ci` |
| Unity | `apps/unity/Packages/manifest.json`, `packages-lock.json` |
| Swift | `apps/ios/Package.swift`, `Package.resolved`; binary target checksum'u |
| Editor, Node, Xcode ve iOS model artefaktı | `toolchain-versions.json` ve ilgili proje ayarları |

Araç/model sürümleri ADR içinde çoğaltılmaz. `scripts/verify-toolchain.sh` kayıtlı baseline'ı doğrular. iOS Hand Landmarker modeli uygulama bundle'ında bulunur ve checksum'u kayıtlıdır. Unity masaüstü MediaPipe Capture paketi ürünün parçası değildir (ADR-0004).

### Kanıt ve rapor sınırı

Teslim denetiminin kapsamı commitlenmemiş yerel çalışma ağacıdır. `.codex/skills/system-ownership-audit/SKILL.md` operasyonel giriş noktasıdır; betikler salt okunur aday üretir. Bir kod/assetin gereksiz olduğu, aynı property'nin iki aktif yazıcısı bulunduğu veya bir testin emekli edilebileceği kararı için çağrı zinciri, Unity scene/prefab `.meta` GUID ve override'ları, assembly sınırı, ürün niyeti ve ilgili testler birlikte incelenir. Sadece isim eşleşmesi ya da `rg` yokluğu kesin kanıt değildir.

Dosya kararı kanıt ve güven düzeyiyle yazılır. Static scan, Unity EditMode/PlayMode ve gerçek iPhone → web → Unity akışı ayrı doğrulama kapılarıdır. Çalıştırılamayan kapı `NOT_RUN` veya `MANUAL_VERIFY` kalır; nihai başarı diye sunulmaz. Testler platform, çalışma modu ve üretim modülüne göre düzenlenir; taşıma gerekirse Unity `.meta` dosyası ve test assembly keşfi korunur. Operasyonel dosya yapısı ve rapor alanları skill'in `references/` kaynaklarında tutulur.

## Sonuçlar

- Kilit dosyaları ve toolchain kaydı farklı görevler üstlenir; aynı sürüm elle birden fazla otoritede yönetilmez.
- Tooling Node sürümü `package.json#engines.node` üzerinden okunur (CI `node-version-file: package.json`). Ayrı `.nvmrc` dosyası kaldırıldı; `toolchain-versions.json` master kalır ve `verify-toolchain.sh` eşleşmeyi doğrular.
- `Library/`, `node_modules`, Swift `.build` ve Xcode `DerivedData` türetilmiş önbellektir.
- Kaynak silme veya sahiplik birleştirme, kanıt ve ilgili test kapıları olmadan tamamlandı sayılmaz.

## Reddedilen seçenekler

**Tek elle yazılan bağımlılık listesi:** Paket yöneticilerinin çözümleme kilidini karşılamaz.

**Statik tarama sonucunu nihai bulgu saymak:** Unity etkinlik/override ve dinamik çağrıları kaçırabilir.

## İlgili kaynaklar

- [Engineering System Map](../engineering-system-map.md) — güncel modül ve doğrulama haritası
- [`toolchain-versions.json`](../../toolchain-versions.json) — araç ve model kayıtları
- [`system-ownership-audit/SKILL.md`](../../.codex/skills/system-ownership-audit/SKILL.md) — denetim akışı
- [Spec-006](../../specs/006-system-ownership-audit/spec.md) — skill gereksinimleri
