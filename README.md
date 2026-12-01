# Inosense

Inosense, iPhone kamerasında çalışan MediaPipe el takibini aynı Wi-Fi ağındaki Unity WebGL uygulamasına aktarır. Kamera görüntüsü cihazdan çıkmaz; yalnız iki ele ait landmark verisi yerel WebSocket üzerinden tarayıcıya gönderilir. Cloudflare üzerindeki Pairing API yalnız kısa ömürlü eşleşme ve bağlantı bilgilerini yönetir.

## İçindekiler

- [Release kapsamı](#release-kapsamı)
- [Sürüm matrisi](#sürüm-matrisi)
- [Repo yapısı](#repo-yapısı)
- [Gereksinimler](#gereksinimler)
- [Temiz kurulum](#temiz-kurulum)
- [Sorun giderme](#sorun-giderme)
- [Doğrulama komutları](#doğrulama-komutları)
- [Backend yayın hazırlığı](#backend-yayın-hazırlığı)
- [Frontend yayın hazırlığı](#frontend-yayın-hazırlığı)
- [iOS yerel istemcisi](#ios-yerel-istemcisi)
- [Güvenlik ve gizlilik](#güvenlik-ve-gizlilik)
- [Bilinen sınırlar](#bilinen-sınırlar)
- [Teknik belgeler](#teknik-belgeler)

## Release kapsamı

Mevcut sürüm `0.1.0`'dır. Backend ve frontend ayrı yayınlanır. iOS uygulaması App Store'a gönderilmez; geliştirme ekibinin telefonunda yerel istemci olarak kalır. Canlı uçtan uca akış, gerçek cihaz smoke testiyle ayrıca doğrulanır.

```text
Web/Unity → Pairing API ← iOS
Web/Unity ← yerel WebSocket ← iOS MediaPipe CPU
```

- Pairing API: Cloudflare Worker + D1.
- Frontend: Vite web shell + Unity WebGL build.
- iOS: AVFoundation, MediaPipe Hand Landmarker ve yerel WebSocket sunucusu.
- Buluta kamera görüntüsü veya landmark gönderilmez.

Tracking mesajı `protocolVersion: 2` kullanır. iPhone, görülen her el için 21 normalized
ve 21 world landmark içeren JSON gönderir; web bunu Unity'nin okuduğu 254 float'lık
tampona dönüştürür. `contracts/tracking/contract.json` sürüm ve tampon düzeninin
kaynağıdır; JSON alanlarının çalışan tanımı iOS `TrackingMessageEncoder.swift` ve
web `ws.js` içindedir.

## Sürüm matrisi

| Bileşen | Sürüm / hedef | Kaynak |
|---|---|---|
| Ürün sürümü (release etiketi) | `0.1.0` | `package.json`, Unity `bundleVersion`, iOS `MARKETING_VERSION`, Worker `/health` |
| Node.js | `24.22.2` | `package.json#engines.node` |
| npm | `11.6.2` | `package.json#packageManager` |
| Vite | `6.4.4` | `package-lock.json` |
| Wrangler | `4.152.0` | `package-lock.json` |
| Unity | `6000.3.8f1` | `apps/unity/ProjectSettings/ProjectVersion.txt` |
| URP | `17.3.0` | `apps/unity/Packages/manifest.json` |
| Swift language/tools | `6.0` | Xcode projesi ve `apps/ios/Package.swift` |
| iOS minimum | `15.0` | Xcode projesi ve `apps/ios/Package.swift` |
| MediaPipe Tasks | `1.1.1` | `apps/ios/Package.swift` |
| Hand Landmarker modeli | SHA-256 `fbc2a300…07cde1` | `toolchain-versions.json` |

Ürün sürümü, tracking `protocolVersion` değerinden ve MediaPipe sürümünden ayrıdır.
`0.1.0` dört yerde elle tutulur; otomatik olarak tek dosyadan üretilmez.
Bağımlılık sürümleri manifestlerde sabitlenir; README yalnız özet görünümüdür.
Bir bağımlılık güncellendiğinde manifest/lockfile ve bu tablo aynı değişiklikte
güncellenmelidir.

## Repo yapısı

```text
apps/ios/                 Yerel iOS istemcisi ve Swift testleri
apps/unity/               Unity kaynak projesi ve Unity testleri
apps/web/                 Web shell, tarayıcı protokolü ve WebGL build
services/pairing-api/     Worker, D1 migration ve OpenAPI sözleşmesi
contracts/tracking/       Protokol sürümü, float düzeni ve test vektörleri
scripts/                  Sözleşme üretimi, araç ve iOS build doğrulaması
docs/                     Mimari, protokol ve karar kayıtları
```

Bu dosya projenin tek README'sidir. Ayrıntılı mimari için `docs/engineering-system-map.md`, sözleşmeler için `contracts/tracking/contract.json` ve `services/pairing-api/public/openapi.yaml` kullanılır. Derleme önbellekleri, `node_modules`, Swift `.build`, Xcode `DerivedData`, Unity `Library/Temp/Logs`, Wrangler yerel durumu ve frontend `dist` Git'e eklenmez.

## Gereksinimler

- Demo için: Git, Xcode `26.6 (17F113)`, aynı Wi-Fi ağında iPhone ve güncel Chrome. Kurulum betiği Node.js `24.22.2` ve npm `11.6.2` sürümlerini seçer veya proje içine kurar.
- Test ve geliştirme komutları için ayrıca Python 3 gerekir; web demosunun ilk kurulumu Python gerektirmez.
- Unity kaynaklarını açmak veya test etmek için ayrıca Unity `6000.3.8f1` gerekir. İzlenen WebGL çıktısını göstermek için Unity Editor gerekmez.
- Kendi backend'ini yayınlamak için ayrıca Cloudflare hesabı, Wrangler oturumu ve bir D1 veritabanı gerekir. Demo mevcut canlı Pairing API'yi kullanır.

## Temiz kurulum

Komutlar repo kökünde çalıştırılır. Temiz klonda `hand_landmarker.task` ve dört
WebGL build dosyası zaten izlenir; model indirme scripti veya ilk kurulumda Unity
build'i çalıştırmak gerekmez. iOS paketi üç MediaPipe `1.1.1` XCFramework'ünü Swift
Package Manager ile çözer; `.task` model dosyası bundan ayrıdır.

### Tek komutla kurulum

```bash
git clone https://github.com/aykuttakkus/inosense-ios-app.git && cd inosense-ios-app && bash scripts/setup.sh
```

`scripts/setup.sh`, gereken Node sürümünü `package.json#engines.node` değerinden
okur (ayrı sürüm dosyası tutulmaz). `fnm` veya `nvm` kuruluysa sürümü seçer;
yoksa resmi Node arşivini SHA-256 ile doğrulayıp Git'e eklenmeyen `.tools/`
klasörüne kurar. Ardından npm sürümünü eşler, `npm ci` çalıştırır ve **durur**;
web sunucusunu açmaz. Scriptin seçtiği Node sürümü çağıran terminalde kalıcı
olmaz. Sonraki komutları aynı sürümle çalıştırmak için `fnm use 24.22.2` veya
`nvm use 24.22.2` kullan; sürüm yöneticisi yoksa `bash scripts/setup.sh --demo`
proje içindeki Node ile web demosunu başlatabilir.

### Web ve iPhone uygulamasını çalıştırma

Kurulumdan sonra web demosunu ayrı bir komutla başlat:

```bash
bash scripts/setup.sh --demo
```

Bu komut Vite'ın terminalde yazdığı **Local** adresinde web'i açar (genellikle
`http://localhost:5173`; port doluysa farklı olabilir). `Ctrl+C` ile durdur.

Telefonda [apps/ios/InosenseApp.xcodeproj](apps/ios/InosenseApp.xcodeproj)
projesini Xcode ile aç. Başka bir geliştiricinin telefonuna kurarken
**Signing & Capabilities** bölümünde kendi Apple Team'ini seç; mevcut
`com.aykutakkus.inosense` bundle ID'si hesabında kullanılamıyorsa benzersiz
bir bundle ID gir. iPhone'u hedef seç ve **Run** ile uygulamayı başlat.
Web'deki QR'ı uygulamadan okut. Telefon ve tarayıcı aynı Wi-Fi ağında olmalı;
telefonda kamera/yerel ağ, tarayıcıda Local Network Access izni verilmelidir.
Xcode Run Scheme içindeki `PAIRING_API_BASE_URL` varsayılan olarak demo Worker
adresidir; farklı Worker kullanıyorsan iki taraftaki adresleri eşleştir.

### Araç sürümlerini doğrula (Unity/Xcode gerektirir)

Xcode `26.6` ve Unity `6000.3.8f1` kuruluysa tüm araç zincirini kontrol et:

```bash
bash scripts/verify-toolchain.sh
```

Bu script kurulu araç sürümlerini, Unity paket kilidini, model SHA-256 değerini
ve CI ayarını kontrol eder; eksik araç varsa `[FAIL]` raporlar.

### Web ve iOS testleri ile build (geliştirici / release)

Node sürümü çağıran terminalde seçiliyse test ve build'ler için:

```bash
python3 scripts/generate-tracking-contract.py --check
npm test
cd apps/ios && swift test && cd ../..
bash scripts/build-ios-simulator.sh
VITE_API_BASE_URL=https://inosense-pairing-api.aykuttakkus.workers.dev npm run build:web
```

`npm test`, sözleşme drift kontrolünü, OpenAPI lint'ini ve web/Worker testlerini
çalıştırır. `swift test` iOS çekirdek paketini; `build-ios-simulator.sh` Xcode App
target'ını arm64 simülatörde derler. Build scripti arm64 macOS, Xcode `26.6` ve
kullanılabilir iPhone simülatörü ister. Production build komutu API adresini
açıkça verir ve mevcut WebGL artefaktlarını web çıktısına kopyalar; Unity kaynak
projesini yeniden derlemez. Kendi Worker'ını kullanıyorsan `VITE_API_BASE_URL`
değerini onun HTTPS origin'iyle değiştir.
Node'u terminalde ayrıca seçmeden web/Worker testlerini çalıştırmak için
`bash scripts/setup.sh --test` kullanılabilir (mevcut bağımlılıkları kullanır).

### Web'i canlı Pairing API ile aç (ayrıntı)

```bash
npm run dev:web
```

Vite'ın terminalde yazdığı yerel adres açılır. Bu komutun proxy'si **canlı Cloudflare
Worker'ını** kullanır; yerel `npm run dev:api` sürecini başlatmaz. iPhone ve
tarayıcı aynı Wi-Fi ağında olmalı, telefonda kamera/yerel ağ izinleri ve
tarayıcıda Local Network Access izni verilmelidir. Xcode ile cihazda çalıştırırken
`Edit Scheme → Run → Arguments → Environment Variables` içindeki
`PAIRING_API_BASE_URL`, web'in kullandığı Pairing API adresiyle aynı olmalıdır.
Depodaki shared scheme şu an canlı Worker HTTPS adresine ayarlıdır. Bu scheme
değeri Xcode dışından başlatılan dağıtımlar için kalıcı uygulama ayarı değildir.

### İsteğe bağlı: yerel Worker ve D1

Bu adım, Worker'ı canlıya göndermeden yerel HTTP API'yi geliştirmek içindir.
`services/pairing-api/.dev.vars.example` dosyasını aynı dizinde `.dev.vars`
olarak kopyala ve örnek `HMAC_SECRET` değerini `openssl rand -base64 32` çıktısıyla
değiştir. Secret'ı Git'e ekleme. Ardından:

```bash
npm run db:migrate:local
npm run dev:api
```

Yerel API `http://localhost:8787` adresindedir (`/health`, `/docs`,
`/openapi.yaml`). Bu yerel Worker için `wrangler.example.toml` kullanılır;
canlı `wrangler.toml` ve uzak D1 değiştirilmez. Mevcut `dev:web` komutu canlı
Worker'a proxy yaptığı için iki komutu birlikte başlatmak web'i yerel API'ye
geçirmez. Tam yerel web+Worker akışı için Vite proxy hedefi ile gönderdiği
`Origin` başlığı ve Worker'ın izin verdiği `WEB_ORIGIN` birlikte yerel ortama
göre yapılandırılmalıdır.

## Sorun giderme

| Belirti | Olası neden / çözüm |
|---|---|
| Web 5173 yerine farklı porta açılıyor | 5173 portu dolu; Vite'ın terminale yazdığı **Local** adresini kullan ya da eski süreci kapat |
| Telefon QR'ı okuyor ama eşleşme ilerlemiyor | Telefon ve tarayıcı aynı Wi-Fi ağında mı? Ağda istemci izolasyonu (AP isolation) kapalı olmalı |
| Chrome bağlanıyor ama landmark gelmiyor | Tarayıcıda Local Network Access izni ve telefonda kamera/yerel ağ izinleri verilmiş olmalı |
| `npm ci` yanlış Node sürümünde hata veriyor | `bash scripts/setup.sh` çalıştır; gereken Node sürümünü seçip bağımlılıkları kurar |
| Yeni terminalde Node sürümü yine eski | Seçim script'e özeldir; `fnm use 24.22.2` / `nvm use 24.22.2`, ya da `--demo` / `--test` modlarını kullan |
| iOS'ta eşleşme başarısız | Xcode scheme'deki `PAIRING_API_BASE_URL`, web'in kullandığı Worker adresiyle aynı mı? |

## Doğrulama komutları

| Komut | Kontrol |
|---|---|
| `npm test` | Tracking sözleşmesi `--check`, OpenAPI lint, web/backend bileşen testleri |
| `npm run check:backend` | OpenAPI lint + yalnız backend testleri |
| `npm run build:web` | Frontend production build |
| `cd apps/ios && swift test` | Swift çekirdek testleri |
| `bash scripts/build-ios-simulator.sh` | iOS App target'ı ve MediaPipe bağlantısı, arm64 simülatör build |

Unity testleri Unity Test Runner ile `EditMode` ve `PlayMode` platformlarında çalıştırılır. Proje mutlaka `6000.3.8f1` ile açılmalıdır.

## Backend yayın hazırlığı

Depodaki `wrangler.toml`, mevcut canlı `inosense-pairing-delivery` D1 veritabanına işaret eder.
Temiz bir veritabanının güncel şeması tek `0001_sessions.sql` migration'ında tanımlıdır.
Mevcut uzak veritabanının migration geçmişi daha önce uygulanan `0002` kaydını içerebilir;
uygulanmış migration kayıtları yeniden yazılmaz. Aşağıdaki adımlar projeyi kendi
Cloudflare ortamında sıfırdan kuracak geliştirici içindir.

1. Cloudflare'da kendine ait bir D1 veritabanı oluştur.
2. `cp services/pairing-api/wrangler.example.toml services/pairing-api/wrangler.personal.toml` çalıştır. Bu kişisel yapılandırma Git'e eklenmez; depodaki canlı `wrangler.toml` dosyasını değiştirme.
3. Kişisel dosyada Worker `name`, `database_name`, `database_id` değerlerini kendi kaynaklarınla eşleştir.
4. `WEB_ORIGIN` değerini yayınlanacak frontend'in tam HTTPS origin'i yap; yol veya sondaki slash ekleme.
5. `npm run check:backend` ve `npx wrangler deploy --dry-run --config services/pairing-api/wrangler.personal.toml` çalıştır.
6. Yeni veritabanında `npx wrangler d1 migrations apply DB --remote --config services/pairing-api/wrangler.personal.toml` komutuyla `0001_sessions.sql` migration'ını uygula.
7. `npx wrangler deploy --config services/pairing-api/wrangler.personal.toml` çalıştır. Secret henüz yüklenmediği için oturum istekleri bu kısa aşamada 503 döner.
8. Production secret'ını düz metin dosyaya yazmadan `npx wrangler secret put HMAC_SECRET --config services/pairing-api/wrangler.personal.toml` ile yükle. Bu komut Worker'ın yeni sürümünü hemen yayınlar.
9. `/health`, `/docs`, `/openapi.yaml` ve session oluşturma akışını production origin'de smoke test et.

Worker yalnız aynı origin'i veya `WEB_ORIGIN` ile açıkça izin verilen frontend'i kabul eder. Native iOS isteklerinde tarayıcı `Origin` başlığı bulunmadığından CORS uygulanmaz; bearer token doğrulaması devam eder.

## Frontend yayın hazırlığı

Frontend ve Worker farklı originlerdeyse production build'e API origin'i verilmelidir:

```bash
VITE_API_BASE_URL=https://<worker-adresi> npm run build:web
```

`apps/web/.env.production` yerelde varsa Vite onu da okur, ancak Git'te tutulmaz.
GitHub Actions yayınında API adresi workflow tarafından açıkça verilir.
Kendi yayın build'inde adresi yukarıdaki komutla ver; aksi halde web, API
isteklerini kendi origin'ine göreli gönderir.

Yayınlanacak tek klasör `apps/web/dist`'tir. Build; web shell dosyalarıyla birlikte yalnız şu Unity çıktıları içerir:

```text
unity/WebGL/Build/WebGL.loader.js
unity/WebGL/Build/WebGL.framework.js
unity/WebGL/Build/WebGL.wasm
unity/WebGL/Build/WebGL.data
```

Yeni Unity build alınırken bu dört dosya aynı adlarla `apps/web/unity/WebGL/Build/` içine konur ve frontend yeniden build edilir. Vite asset yolları GitHub Pages alt dizinlerinde çalışacak şekilde göreli üretilir.

## iOS yerel istemcisi

iOS kaynakları `apps/ios/App`, paylaşılmış çekirdek kod `apps/ios/Sources` altındadır. MediaPipe CPU delegate kullanır; model uygulama paketindeki `hand_landmarker.task` dosyasıdır.

Uygulamayı Xcode'dan telefonda çalıştırmadan önce shared scheme içindeki
`PAIRING_API_BASE_URL` değerini kullanılan HTTPS Worker adresiyle eşleştir.
Bu değişken `SessionCoordinator.swift` tarafından çalışma anında okunur; başka
dağıtım yönteminde Xcode Run Scheme ortam değişkeni otomatik taşınmaz. Kamera
ve yerel ağ izinleri gerçek cihazda verilmelidir. App Store dağıtımı, Universal
Link production entitlement'ı, mağaza ikonları ve mağaza metadata'sı bu
release'in kapsamı dışındadır.

## Güvenlik ve gizlilik

- Ham tokenlar D1'e yazılmaz; eşleşme/web/telefon tokenları için HMAC, WebSocket bağlantı tokenı için SHA-256 doğrulayıcısı saklanır.
- Pairing token tek kullanımlı ve kısa ömürlüdür.
- Production HMAC secret en az 32 bayt olmalı ve yalnız Cloudflare secret olarak tutulmalıdır.
- CORS wildcard kullanılmaz.
- Kamera görüntüsü ve landmark verisi Pairing API üzerinden geçmez.
- Sistem tıbbi teşhis veya acil durum ürünü değildir.

## Bilinen sınırlar

- Uçtan uca kabul testi, gerçek backend ve frontend yayınından sonra iPhone + Chrome ile yapılmalıdır.
- Chrome Local Network Access izni gereklidir.
- Telefon ve tarayıcı aynı, istemci izolasyonu olmayan Wi-Fi ağında olmalıdır.
- iOS bu sürümde yalnız yerel cihaz kurulumudur; App Store fallback akışı beklenmemelidir.

## Teknik belgeler

| Kaynak | Ne için okunur? |
|---|---|
| [Engineering System Map](docs/engineering-system-map.md) | Güncel veri akışı, modül sahipliği, Unity sahnesi ve doğrulama yüzeyleri |
| [ADR dosyaları](docs/adr/) | Altı kalıcı mimari karar ve gerekçeleri |
| [Tracking rehberi](docs/contracts/tracking.md) | iPhone JSON'u, web tamponu ve Unity köprüsü arasındaki sözleşme sınırları |
| [Tracking manifesti](contracts/tracking/contract.json) | Protokol sürümü ve float tamponunun tek düzenlenebilir kaynağı |
| [Pairing OpenAPI](services/pairing-api/public/openapi.yaml) | Eşleşme HTTP istek ve yanıtlarının otoritesi |

### Mimari karar haritası

| Karar | Sahiplik ve sınır |
|---|---|
| [ADR-0001](docs/adr/0001-system-boundary-and-deployment.md) | Katmanlar, gizlilik ve deployment |
| [ADR-0002](docs/adr/0002-pairing-and-local-transport.md) | QR eşleşmesi, tokenlar ve yerel WebSocket |
| [ADR-0003](docs/adr/0003-mobile-tracking-and-data-contract.md) | iOS el takibi, tek protokol sürümü ve tracking verisi |
| [ADR-0004](docs/adr/0004-unity-movement-authoring-and-runtime.md) | Movement Editor, CSV, runtime evaluator ve web paneli |
| [ADR-0005](docs/adr/0005-toolchain-and-reproducibility.md) | Araç zinciri, test ve kanıtlı denetim |
| [ADR-0006](docs/adr/0006-unity-visualization-and-hierarchy.md) | World iskelet, rig geliştirme yüzeyi ve Hierarchy sahipliği |

Önceki feature ADR'lerinin uygulama sırası `specs/` ve Git geçmişinde kalır; güncel
mimari kararlar yalnız bu altı dosyadadır.
