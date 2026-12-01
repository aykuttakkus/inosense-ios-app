#!/usr/bin/env bash
# verify-toolchain.sh — fail-closed toolchain ve artefakt doğrulaması
# ADR-0005 gereksinimlerini denetler.
#
# Kullanım:
#   bash scripts/verify-toolchain.sh              # Tam doğrulama (yerel/release)
#   bash scripts/verify-toolchain.sh --scope web-ci  # Yalnız Node/npm/lockfile tutarlılığı
#                                                     # (Ubuntu CI için; Xcode/Unity atlanır)
#
# Ağ bağlantısı gerektirmez.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
TV="$REPO_ROOT/toolchain-versions.json"
FAIL=0

# Argüman ayrıştırma: izin verilen kullanımlar:
#   (argüman yok)           → full
#   --scope full            → full
#   --scope web-ci          → web-ci
# Başka her şey fail-closed hata.
SCOPE="full"
if [ $# -eq 0 ]; then
  : # varsayılan full
elif [ $# -eq 2 ] && [ "$1" = "--scope" ]; then
  case "$2" in
    full|web-ci) SCOPE="$2" ;;
    *) printf 'HATA: Geçersiz scope değeri "%s". İzin verilenler: full, web-ci\n' "$2" >&2; exit 1 ;;
  esac
else
  printf 'HATA: Geçersiz argüman. İzin verilen kullanımlar:\n' >&2
  printf '  bash scripts/verify-toolchain.sh\n' >&2
  printf '  bash scripts/verify-toolchain.sh --scope full\n' >&2
  printf '  bash scripts/verify-toolchain.sh --scope web-ci\n' >&2
  exit 1
fi

red()   { printf '\033[31m[FAIL]\033[0m %s\n' "$*"; FAIL=1; }
ok()    { printf '\033[32m[ OK ]\033[0m %s\n' "$*"; }
info()  { printf '\033[36m[INFO]\033[0m %s\n' "$*"; }

# ---------------------------------------------------------------------------
# toolchain-versions.json'dan değerleri oku (tek kaynak)
# ---------------------------------------------------------------------------
if [ ! -f "$TV" ]; then
  red "toolchain-versions.json bulunamadı: $TV"
  exit 1
fi

EXPECTED_NODE="v$(python3 -c "import json; print(json.load(open('$TV'))['node']['version'])")"
EXPECTED_NPM=$(python3 -c    "import json; print(json.load(open('$TV'))['npm']['version'])")

if [ "$SCOPE" = "full" ]; then
  EXPECTED_UNITY=$(python3 -c      "import json; print(json.load(open('$TV'))['unity']['editor'])")
  EXPECTED_URP=$(python3 -c        "import json; print(json.load(open('$TV'))['unity']['urp'])")
  EXPECTED_XCODE_SHORT="Xcode $(python3 -c "import json; v=json.load(open('$TV'))['xcode']['version']; print(v.split(' (')[0])")"
  EXPECTED_XCODE_BUILD="Build version $(python3 -c "import json; v=json.load(open('$TV'))['xcode']['version']; print(v.split('(')[1].rstrip(')'))")"
  EXPECTED_DEPLOYMENT=$(python3 -c "import json; print(json.load(open('$TV'))['xcode']['ios_deployment_target'])")
  EXPECTED_SWIFT=$(python3 -c      "import json; print(json.load(open('$TV'))['xcode']['swift_language_mode'])")
  HAND_SHA=$(python3 -c            "import json; print(json.load(open('$TV'))['mediapipe']['models']['hand_landmarker']['sha256'])")
fi

# ---------------------------------------------------------------------------
# web-ci kapsamı dışında: Unity, Xcode, MediaPipe
# ---------------------------------------------------------------------------
if [ "$SCOPE" = "full" ]; then

  # 1. Unity Editor sürümü
  UNITY_VER=$(grep 'm_EditorVersion:' "$REPO_ROOT/apps/unity/ProjectSettings/ProjectVersion.txt" | awk '{print $2}')
  if [ "$UNITY_VER" = "$EXPECTED_UNITY" ]; then
    ok "Unity Editor $UNITY_VER"
  else
    red "Unity Editor: beklenen $EXPECTED_UNITY, bulunan $UNITY_VER"
  fi

  # 2. Unity tüm doğrudan paketler — manifest/lock tutarlılığı
  python3 - "$REPO_ROOT" "$EXPECTED_URP" << 'PYEOF'
import json, sys
repo = sys.argv[1]; expected_urp = sys.argv[2]
manifest = json.load(open(f"{repo}/apps/unity/Packages/manifest.json"))
lock     = json.load(open(f"{repo}/apps/unity/Packages/packages-lock.json"))
lock_deps = lock.get("dependencies", {})
direct = {k:v for k,v in manifest["dependencies"].items() if not k.startswith("com.unity.modules.")}
fail = False
for pkg, ver in sorted(direct.items()):
    lock_entry = lock_deps.get(pkg, {})
    lock_ver = lock_entry.get("version", "NOT_IN_LOCK")
    if lock_ver == ver:
        print(f"\033[32m[ OK ]\033[0m Unity paket tutarlı: {pkg} = {ver}")
    else:
        print(f"\033[31m[FAIL]\033[0m Unity paket uyuşmazlık: {pkg} manifest={ver} lock={lock_ver}")
        fail = True
urp_key = next((k for k in lock_deps if "render-pipelines.universal" in k), None)
urp_lock = lock_deps[urp_key]["version"] if urp_key else "NOT_FOUND"
if urp_lock != expected_urp:
    print(f"\033[31m[FAIL]\033[0m URP lock: beklenen {expected_urp}, bulunan {urp_lock}")
    fail = True
sys.exit(1 if fail else 0)
PYEOF
  [ $? -eq 0 ] || FAIL=1

  # 3. GlobalSettings.asset — baseline dışı tip kayıtları
  GLOBAL_SETTINGS="$REPO_ROOT/apps/unity/Assets/Settings/UniversalRenderPipelineGlobalSettings.asset"
  if [ -f "$GLOBAL_SETTINGS" ]; then
    for MT in "URPTerrainShaderSetting" "UniversalRenderPipelineRuntimeTerrainShaders" "WorldRenderPipelineResources"; do
      if grep -q "$MT" "$GLOBAL_SETTINGS"; then
        red "GlobalSettings.asset — baseline dışı tip kaydı: $MT"
      else
        ok "GlobalSettings.asset — $MT yok"
      fi
    done
  else
    red "GlobalSettings.asset bulunamadı: $GLOBAL_SETTINGS"
  fi

fi  # end full scope Unity bölümü

# ---------------------------------------------------------------------------
# 4. Node / npm araç sürümleri (her iki kapsamda)
# ---------------------------------------------------------------------------
if command -v node >/dev/null 2>&1; then
  NODE_VER=$(node --version 2>/dev/null) || NODE_VER="CRASH"
  if [ "$NODE_VER" = "$EXPECTED_NODE" ]; then
    ok "Node $NODE_VER"
  elif [ "$NODE_VER" = "CRASH" ]; then
    red "Node binary çalışmıyor (dylib hatası?) — 'nvm install $(echo "$EXPECTED_NODE" | tr -d v) && nvm use' ile kurun"
  else
    red "Node: beklenen $EXPECTED_NODE, bulunan $NODE_VER — 'nvm use' veya 'nvm install $(echo "$EXPECTED_NODE" | tr -d v)' ile geçin"
  fi
else
  red "node komutu bulunamadı"
fi

if command -v npm >/dev/null 2>&1; then
  NPM_VER=$(npm --version 2>/dev/null) || NPM_VER="CRASH"
  if [ "$NPM_VER" = "$EXPECTED_NPM" ]; then
    ok "npm $NPM_VER"
  elif [ "$NPM_VER" = "CRASH" ]; then
    red "npm binary çalışmıyor — Node kurulumunu kontrol edin"
  else
    red "npm: beklenen $EXPECTED_NPM, bulunan $NPM_VER"
  fi
else
  red "npm komutu bulunamadı"
fi

# package.json engines / CI tutarlılığı (her iki kapsamda)
NODE_BARE=$(echo "$EXPECTED_NODE" | tr -d 'v')
ENGINES_NODE=$(python3 -c "import json; d=json.load(open('$REPO_ROOT/package.json')); print(d.get('engines',{}).get('node','NOT_FOUND'))")
CI_NODE=$(grep 'node-version-file' "$REPO_ROOT/.github/workflows/deploy-web.yml" 2>/dev/null | head -1)

if [ "$ENGINES_NODE" = "$NODE_BARE" ]; then
  ok "package.json engines.node = $ENGINES_NODE"
else
  red "package.json engines.node: beklenen $NODE_BARE, bulunan $ENGINES_NODE"
fi

if echo "$CI_NODE" | grep -q "package.json"; then
  ok "CI workflow node-version-file: package.json"
else
  red "CI workflow Node sürümü package.json'a bağlı değil"
fi

# ---------------------------------------------------------------------------
# web-ci kapsamı dışında: Xcode, MediaPipe, Git tracking
# ---------------------------------------------------------------------------
if [ "$SCOPE" = "full" ]; then

  # 5. Xcode sürümü ve iOS proje ayarları
  if command -v xcodebuild >/dev/null 2>&1; then
    XCODE_VER_OUT=$(xcodebuild -version 2>/dev/null)
    XCODE_VERSION=$(echo "$XCODE_VER_OUT" | head -1)
    XCODE_BUILD=$(echo "$XCODE_VER_OUT" | tail -1)
    if [ "$XCODE_VERSION" = "$EXPECTED_XCODE_SHORT" ] && [ "$XCODE_BUILD" = "$EXPECTED_XCODE_BUILD" ]; then
      ok "Xcode $XCODE_VERSION / $XCODE_BUILD"
    else
      red "Xcode: beklenen '$EXPECTED_XCODE_SHORT / $EXPECTED_XCODE_BUILD', bulunan '$XCODE_VERSION / $XCODE_BUILD'"
    fi

    PBXPROJ="$REPO_ROOT/apps/ios/InosenseApp.xcodeproj/project.pbxproj"
    if [ -f "$PBXPROJ" ]; then
      if grep -q "IPHONEOS_DEPLOYMENT_TARGET = $EXPECTED_DEPLOYMENT" "$PBXPROJ"; then
        ok "iOS deployment target $EXPECTED_DEPLOYMENT"
      else
        red "IPHONEOS_DEPLOYMENT_TARGET $EXPECTED_DEPLOYMENT bulunamadı"
      fi
      if grep -q "SWIFT_VERSION = $EXPECTED_SWIFT" "$PBXPROJ"; then
        ok "Swift version $EXPECTED_SWIFT"
      else
        red "SWIFT_VERSION $EXPECTED_SWIFT bulunamadı"
      fi
    fi

    IOS_BUILD_SCRIPT=$(python3 -c "import json; print(json.load(open('$TV'))['xcode']['ios_build_script'])")
    if [ -f "$REPO_ROOT/$IOS_BUILD_SCRIPT" ]; then
      ok "iOS build script mevcut: $IOS_BUILD_SCRIPT"
      info "  arm64 simulator doğrulaması için: bash $IOS_BUILD_SCRIPT"
    else
      red "iOS build script eksik: $IOS_BUILD_SCRIPT"
    fi
  else
    info "xcodebuild bulunamadı — Xcode denetimi atlandı"
  fi

  # 6. Model SHA-256 doğrulaması
  check_sha256() {
    local FILE="$1" EXPECTED="$2" LABEL="$3"
    if [ -f "$FILE" ]; then
      ACTUAL=$(shasum -a 256 "$FILE" | awk '{print $1}')
      if [ "$ACTUAL" = "$EXPECTED" ]; then
        ok "SHA-256 $LABEL"
      else
        red "SHA-256 uyuşmazlığı $LABEL — beklenen $EXPECTED, bulunan $ACTUAL"
      fi
    else
      red "Model dosyası bulunamadı: $FILE"
    fi
  }

  check_sha256 "$REPO_ROOT/apps/ios/App/hand_landmarker.task"  "$HAND_SHA" "iOS hand_landmarker.task"

fi  # end full scope Xcode/MediaPipe/Git bölümü

# ---------------------------------------------------------------------------
# Sonuç
# ---------------------------------------------------------------------------
echo ""
if [ "$SCOPE" = "web-ci" ]; then
  SCOPE_LABEL="(web-ci kapsam)"
else
  SCOPE_LABEL="(tam doğrulama)"
fi

if [ "$FAIL" -eq 0 ]; then
  printf '\033[32mTüm kontroller geçti %s.\033[0m\n' "$SCOPE_LABEL"
  exit 0
else
  printf '\033[31mBir veya daha fazla kontrol başarısız oldu %s.\033[0m\n' "$SCOPE_LABEL"
  exit 1
fi
