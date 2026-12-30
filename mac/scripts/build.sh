#!/bin/bash
# Builds Sona.app for Apple silicon and Intel, signs it and packs the installer.
#   mac/scripts/build.sh <output folder>
# SONA_SIGN_IDENTITY: a "Developer ID Application" identity. Without it the app is signed for local use only,
# and macOS asks the user to confirm the first start.
set -euo pipefail

out="${1:?output folder}"
mac="$(cd "$(dirname "$0")/.." && pwd)"
repo="$(cd "$mac/.." && pwd)"
identity="${SONA_SIGN_IDENTITY:--}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"

SONA_VERSION="$(sed -n 's/.*<Version>\([0-9.]*\)<\/Version>.*/\1/p' "$repo/Directory.Build.props")"
[[ "$SONA_VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "No version in Directory.Build.props" >&2; exit 1; }
SONA_BUILD="${GITHUB_RUN_NUMBER:-1}"
export SONA_VERSION SONA_BUILD

cd "$mac"
xcodegen generate --quiet
xcodebuild -project Sona.xcodeproj -scheme Sona -configuration Release \
  -destination 'generic/platform=macOS' -derivedDataPath "$out/derived" \
  ARCHS="arm64 x86_64" ONLY_ACTIVE_ARCH=NO CODE_SIGNING_ALLOWED=NO \
  -skipPackagePluginValidation -quiet build

app="$out/Sona.app"
rm -rf "$app"
ditto "$out/derived/Build/Products/Release/Sona.app" "$app"

# From the inside out: the app's seal covers the parts, so they have to be signed first.
options=(--force --sign "$identity")
if [[ "$identity" != "-" ]]; then options+=(--options runtime --timestamp); fi
if [[ -d "$app/Contents/Frameworks" ]]; then
  find "$app/Contents/Frameworks" -maxdepth 1 -mindepth 1 -print0 | while IFS= read -r -d '' part; do
    codesign "${options[@]}" "$part"
  done
fi
codesign "${options[@]}" --identifier dev.jhinx.sona.cli "$app/Contents/Helpers/sona"
codesign "${options[@]}" --entitlements "$mac/Sona/Sona.entitlements" "$app"
codesign --verify --strict --deep --verbose=1 "$app"

for binary in "$app/Contents/MacOS/Sona" "$app/Contents/Helpers/sona"; do
  lipo "$binary" -verify_arch arm64 x86_64 || { echo "$binary is not universal" >&2; exit 1; }
done
[[ "$("$app/Contents/Helpers/sona" --version)" == "$SONA_VERSION" ]] || { echo "The sona command reports another version" >&2; exit 1; }

"$mac/scripts/make-dmg.sh" "$app" "$out/Sona-$SONA_VERSION-mac.dmg"
if [[ "$identity" != "-" ]]; then codesign --force --sign "$identity" --timestamp "$out/Sona-$SONA_VERSION-mac.dmg"; fi
du -sh "$app" "$out/Sona-$SONA_VERSION-mac.dmg"
