#!/usr/bin/env bash
# build-ios-simulator.sh — Xcode 26.6 ile arm64 iOS simulator build doğrulaması
# MediaPipe xcframework'leri yalnız arm64 binary içerir; x86_64 simulator desteklenmez.
# Makineye özgü simülatör UUID'si gerektirmez; kullanılabilir iPhone simülatörünü bulur.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
TV="$REPO_ROOT/toolchain-versions.json"

fail() { printf '\033[31m[HATA]\033[0m %s\n' "$*" >&2; exit 1; }
ok()   { printf '\033[32m[ OK ]\033[0m %s\n' "$*"; }
info() { printf '\033[36m[INFO]\033[0m %s\n' "$*"; }

# ---------------------------------------------------------------------------
# 1. arm64 macOS kontrolü
# ---------------------------------------------------------------------------
ARCH=$(uname -m)
if [ "$ARCH" != "arm64" ]; then
  fail "Bu script yalnız arm64 macOS üzerinde çalışır (mevcut: $ARCH). MediaPipe xcframework'leri x86_64 desteklemez."
fi
ok "macOS arch: arm64"

# ---------------------------------------------------------------------------
# 2. Xcode sürüm kontrolü (toolchain-versions.json'dan)
# ---------------------------------------------------------------------------
if [ ! -f "$TV" ]; then
  fail "toolchain-versions.json bulunamadı: $TV"
fi

EXPECTED_XCODE_VERSION=$(python3 -c "import json; print(json.load(open('$TV'))['xcode']['version'])")
EXPECTED_SHORT="Xcode $(echo "$EXPECTED_XCODE_VERSION" | cut -d' ' -f1)"
EXPECTED_BUILD="Build version $(echo "$EXPECTED_XCODE_VERSION" | grep -o '([^)]*' | tr -d '(')"

if ! command -v xcodebuild >/dev/null 2>&1; then
  fail "xcodebuild bulunamadı. Xcode $EXPECTED_XCODE_VERSION kurulu mu?"
fi

XCODE_VER_OUTPUT=$(xcodebuild -version 2>/dev/null)
ACTUAL_SHORT=$(echo "$XCODE_VER_OUTPUT" | head -1)
ACTUAL_BUILD=$(echo "$XCODE_VER_OUTPUT" | tail -1)

if [ "$ACTUAL_SHORT" != "$EXPECTED_SHORT" ] || [ "$ACTUAL_BUILD" != "$EXPECTED_BUILD" ]; then
  fail "Xcode sürüm uyuşmazlığı.
  Beklenen: $EXPECTED_SHORT / $EXPECTED_BUILD
  Bulunan:  $ACTUAL_SHORT / $ACTUAL_BUILD"
fi
ok "Xcode: $ACTUAL_SHORT / $ACTUAL_BUILD"

# ---------------------------------------------------------------------------
# 3. Kullanılabilir arm64 iPhone simülatörü seç
# ---------------------------------------------------------------------------
SIMCTL_OUTPUT=$(xcrun simctl list devices available 2>/dev/null)
SIM_ID=$(echo "$SIMCTL_OUTPUT" \
  | grep -E -m 1 "iPhone [0-9]+ \(" \
  | grep -o '[0-9A-F-]\{36\}')

if [ -z "$SIM_ID" ]; then
  fail "Kullanılabilir iPhone simülatörü bulunamadı. 'xcrun simctl list devices available' çıktısını kontrol edin."
fi

SIM_NAME=$(echo "$SIMCTL_OUTPUT" \
  | grep "$SIM_ID" \
  | sed 's/^[[:space:]]*//' \
  | sed 's/ ([0-9A-F-]*).*//')
info "Seçilen simülatör: $SIM_NAME ($SIM_ID)"

# ---------------------------------------------------------------------------
# 4. Geçici DerivedData dizini
# ---------------------------------------------------------------------------
DERIVED_DATA=$(mktemp -d)
trap 'rm -rf "$DERIVED_DATA"' EXIT
info "DerivedData: $DERIVED_DATA"

# ---------------------------------------------------------------------------
# 5. xcodebuild — tek çağrı, log dosyasına yönlendirme, hata halinde son satırlar
# ---------------------------------------------------------------------------
PROJ="$REPO_ROOT/apps/ios/InosenseApp.xcodeproj"
if [ ! -d "$PROJ" ]; then
  fail "Xcode projesi bulunamadı: $PROJ"
fi

LOG="$DERIVED_DATA/build.log"
info "Build başlatılıyor..."

set +e
xcodebuild \
  -project "$PROJ" \
  -scheme InosenseApp \
  -sdk iphonesimulator \
  -destination "platform=iOS Simulator,id=$SIM_ID,arch=arm64" \
  -derivedDataPath "$DERIVED_DATA" \
  build \
  > "$LOG" 2>&1
BUILD_EXIT=$?
set -e

if [ $BUILD_EXIT -ne 0 ]; then
  echo "--- Son 30 log satırı ---" >&2
  tail -30 "$LOG" >&2
  fail "xcodebuild başarısız (exit $BUILD_EXIT)."
fi

grep -qE "BUILD SUCCEEDED" "$LOG" \
  || fail "build.log içinde 'BUILD SUCCEEDED' bulunamadı."

ok "iOS arm64 simulator build: BUILD SUCCEEDED"
info "Simülatör: $SIM_NAME ($SIM_ID)"
info "Xcode: $EXPECTED_XCODE_VERSION"
