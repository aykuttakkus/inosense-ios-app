#!/usr/bin/env bash
# Inosense tek komutluk kurulum.
#
# Gereken Node surumunu package.json#engines.node degerinden okur. fnm/nvm
# varsa kullanir; yoksa resmi Node arsivini SHA-256 ile dogrulayip repo icine
# kurar. Varsayilan mod yalniz bagimliliklari kurar; diger modlar daha sonra
# mevcut kurulumu kullanarak web demosunu veya testleri baslatir.
#
# Kullanim: bash scripts/setup.sh [--demo|--test]
set -euo pipefail

MODE="${1:-install}"
if [ "$#" -gt 1 ] || { [ "$MODE" != "install" ] && [ "$MODE" != "--demo" ] && [ "$MODE" != "--test" ]; }; then
  echo "Kullanim: bash scripts/setup.sh [--demo|--test]" >&2
  exit 2
fi

# Script nerede calisirsa calissin repo kokune gec.
cd "$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

read_engine_node() {
  # Ilk kurulumda Node ve Python bulunmayabilir; package.json'daki engines
  # alanini POSIX araclariyla oku. Surum bicimini asagida dogrula.
  if command -v node >/dev/null 2>&1 \
     && node -e 'process.stdout.write(require("./package.json").engines.node)' 2>/dev/null; then
    return 0
  fi
  sed -nE '/"engines"[[:space:]]*:/,/^[[:space:]]*}/s/.*"node"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' package.json | head -1
}

NODE_VERSION="$(read_engine_node)"
if [[ ! "$NODE_VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "HATA: package.json#engines.node icinde gecerli bir tam Node surumu bulunamadi." >&2
  exit 1
fi
echo "==> Gereken Node surumu (package.json#engines.node): $NODE_VERSION"

USED_MANAGER=0
LOCAL_NODE_DIR=""

select_node() {
  if command -v fnm >/dev/null 2>&1; then
    echo "==> fnm bulundu; Node $NODE_VERSION seciliyor"
    eval "$(fnm env)"
    if ! fnm use "$NODE_VERSION"; then
      fnm install "$NODE_VERSION"
      fnm use "$NODE_VERSION"
    fi
    USED_MANAGER=1
    return 0
  fi

  local nvm_sh="${NVM_DIR:-$HOME/.nvm}/nvm.sh"
  if [ -s "$nvm_sh" ]; then
    echo "==> nvm bulundu; Node $NODE_VERSION seciliyor"
    export NVM_DIR="${NVM_DIR:-$HOME/.nvm}"
    # shellcheck disable=SC1090
    . "$nvm_sh"
    if ! nvm use "$NODE_VERSION" >/dev/null 2>&1; then
      nvm install "$NODE_VERSION"
      nvm use "$NODE_VERSION"
    fi
    USED_MANAGER=1
    return 0
  fi

  # Surum yoneticisi yok: mevcut Node eslesiyorsa onu kullan.
  local current
  current="$(node --version 2>/dev/null || echo yok)"
  if [ "$current" = "v$NODE_VERSION" ]; then
    echo "==> Surum yoneticisi yok; mevcut Node zaten $current"
    return 0
  fi

  # Temiz macOS klonu: Node'u sistem genelinde degistirmeden proje icine kur.
  local platform architecture archive folder node_dir downloads expected actual
  platform="$(uname -s)"
  architecture="$(uname -m)"
  if [ "$platform" != "Darwin" ] || { [ "$architecture" != "arm64" ] && [ "$architecture" != "x86_64" ]; }; then
    echo "HATA: Otomatik Node kurulumu macOS arm64/x86_64 icin desteklenir (bulunan: $platform/$architecture)." >&2
    exit 1
  fi
  [ "$architecture" = "x86_64" ] && architecture="x64"
  folder="node-v${NODE_VERSION}-darwin-${architecture}"
  archive="${folder}.tar.gz"
  node_dir="$PWD/.tools/$folder"

  if [ ! -x "$node_dir/bin/node" ]; then
    command -v curl >/dev/null 2>&1 || { echo "HATA: curl gerekli." >&2; exit 1; }
    command -v shasum >/dev/null 2>&1 || { echo "HATA: shasum gerekli." >&2; exit 1; }
    mkdir -p "$PWD/.tools"
    downloads="$(mktemp -d "$PWD/.tools/node-download.XXXXXX")"
    trap 'rm -rf "$downloads"' EXIT
    echo "==> Node $NODE_VERSION resmi arsivden indiriliyor (ilk kurulum)"
    curl -fsSL --retry 3 "https://nodejs.org/dist/v${NODE_VERSION}/SHASUMS256.txt" -o "$downloads/SHASUMS256.txt"
    expected="$(awk -v file="$archive" '$2 == file { print $1 }' "$downloads/SHASUMS256.txt")"
    [ -n "$expected" ] || { echo "HATA: Node arsivi SHA-256 listesinde bulunamadi." >&2; exit 1; }
    curl -fsSL --retry 3 "https://nodejs.org/dist/v${NODE_VERSION}/${archive}" -o "$downloads/$archive"
    actual="$(shasum -a 256 "$downloads/$archive" | awk '{ print $1 }')"
    [ "$actual" = "$expected" ] || { echo "HATA: Node arsivinin SHA-256 degeri uyusmuyor." >&2; exit 1; }
    tar -xzf "$downloads/$archive" -C "$downloads"
    mv "$downloads/$folder" "$node_dir"
    rm -rf "$downloads"
    trap - EXIT
  fi
  export PATH="$node_dir/bin:$PATH"
  LOCAL_NODE_DIR="$node_dir"
  USED_MANAGER=1
  echo "==> Proje ici Node secildi: $node_dir"
}

select_node

echo "==> Aktif: node $(node --version)  /  npm $(npm --version)"

# Surum yoneticisi kullandiysak npm'i package.json#packageManager ile hizala
# (bu durumda global degil, secilen Node surumunun kendi dizininde islem yapilir).
if [ "$USED_MANAGER" = "1" ]; then
  PM="$(node -e 'process.stdout.write((require("./package.json").packageManager||"").replace("npm@",""))' 2>/dev/null || true)"
  if [ -n "$PM" ] && [ "$(npm --version)" != "$PM" ]; then
    echo "==> npm $PM kuruluyor (package.json#packageManager)"
    if [ -n "$LOCAL_NODE_DIR" ]; then
      npm install --global --prefix "$LOCAL_NODE_DIR" "npm@$PM"
    else
      npm install --global "npm@$PM"
    fi
  fi
fi

PM="$(node -e 'process.stdout.write((require("./package.json").packageManager||"").replace("npm@",""))')"
if [ -n "$PM" ] && [ "$(npm --version)" != "$PM" ]; then
  echo "HATA: npm $PM gerekli (bulunan: $(npm --version)). fnm/nvm ile Node $NODE_VERSION secin veya npm surumunu guncelleyin." >&2
  exit 1
fi

case "$MODE" in
  install)
    echo "==> Bagimliliklar kuruluyor: npm ci"
    npm ci
    echo "Kurulum tamam. Web sunucusu baslatilmadi."
    echo "  Demoyu baslat: bash scripts/setup.sh --demo"
    echo "  Testleri calistir: bash scripts/setup.sh --test"
    ;;
  --demo)
    if [ ! -x node_modules/.bin/vite ]; then
      echo "HATA: Bagimliliklar kurulu degil. Once bash scripts/setup.sh calistirin." >&2
      exit 1
    fi
    echo "==> Demo baslatiliyor (canli Pairing API). Vite'nin asagida yazdigi Local adresini acin."
    exec npm run dev:web
    ;;
  --test)
    if [ ! -x node_modules/.bin/redocly ]; then
      echo "HATA: Bagimliliklar kurulu degil. Once bash scripts/setup.sh calistirin." >&2
      exit 1
    fi
    echo "==> Web ve backend testleri calistiriliyor"
    exec npm test
    ;;
esac
