#!/usr/bin/env bash
# Downloads the PDFium library (Google's PDF engine, prebuilt by bblanchon/pdfium-binaries)
# for one platform into engines/pdfium/<rid>/. Skips if it's already there.
#   scripts/get-pdfium.sh osx-arm64 | osx-x64 | linux-x64 | win-x64 | win-arm64
set -euo pipefail
cd "$(dirname "$0")/.."

# One fixed version with its checksums, so every build ships the same, checked library.
# To update: change VERSION and the five SHA values (GitHub shows them beside each file of the release).
VERSION=chromium/8230

RID="${1:?usage: get-pdfium.sh <rid>}"
case "$RID" in
  osx-arm64) ASSET=pdfium-mac-arm64.tgz;  LIB=lib/libpdfium.dylib
             SHA=ff40366e606f1e8fc60a1bc263794f386ec6ce0c891f714d87f2e7c38e324110 ;;
  osx-x64)   ASSET=pdfium-mac-x64.tgz;    LIB=lib/libpdfium.dylib
             SHA=2904d29403216a75542c0aa4e3a93854962f46d1ec5cbbc1dac4dd5a4c817a0d ;;
  linux-x64) ASSET=pdfium-linux-x64.tgz;  LIB=lib/libpdfium.so
             SHA=c6574db9540041abed514ec5ab51a764a281b9c36bee764b81397ac39ead63a8 ;;
  win-x64)   ASSET=pdfium-win-x64.tgz;    LIB=bin/pdfium.dll
             SHA=87e9e231c61305fb571cd18e2fa19f9d95a2f3604bd2214a82153da9bfaebdfa ;;
  win-arm64) ASSET=pdfium-win-arm64.tgz;  LIB=bin/pdfium.dll
             SHA=30d2aa5c8f29a75bb3cb4c722c41231b4c81eb0712125f1fc36a19d08e6d5fe9 ;;
  *) echo "Unknown runtime: $RID"; exit 1 ;;
esac

DEST="engines/pdfium/$RID"
if [[ -f "$DEST/$(basename "$LIB")" ]]; then
  echo "PDFium for $RID: already downloaded"
  exit 0
fi

echo "Downloading PDFium for $RID..."
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
curl -fsSL "https://github.com/bblanchon/pdfium-binaries/releases/download/${VERSION/\//%2F}/$ASSET" -o "$TMP/pdfium.tgz"
ACTUAL=$( (sha256sum "$TMP/pdfium.tgz" 2>/dev/null || shasum -a 256 "$TMP/pdfium.tgz") | cut -d' ' -f1)
if [[ "$ACTUAL" != "$SHA" ]]; then
  echo "PDFium for $RID: the download isn't the expected file (checksum $ACTUAL), so it wasn't used."
  exit 1
fi
tar -xzf "$TMP/pdfium.tgz" -C "$TMP"
mkdir -p "$DEST"
cp "$TMP/$LIB" "$DEST/"
cp "$TMP/LICENSE" "$DEST/PDFium-LICENSE.txt" 2>/dev/null || true
echo "PDFium for $RID: $DEST/$(basename "$LIB")"
