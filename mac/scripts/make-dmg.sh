#!/bin/bash
# Packs Sona.app into the installer window: drag Sona into Applications.
#   mac/scripts/make-dmg.sh <Sona.app> <Sona.dmg>
set -euo pipefail
app="${1:?Sona.app}"
dmg="${2:?Sona.dmg}"
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

python3 -m venv "$work/venv"
"$work/venv/bin/pip" --quiet --disable-pip-version-check install "dmgbuild==1.6.7" "pillow==12.2.0"
"$work/venv/bin/python" "$here/dmg-background.py" "$work"
tiffutil -cathidpicheck "$work/background.png" "$work/background@2x.png" -out "$work/background.tiff" >/dev/null 2>&1
rm -f "$dmg"
# macOS sometimes still holds the new volume for a moment, so try again before giving up.
for attempt in 1 2 3; do
  if "$work/venv/bin/dmgbuild" -s "$here/dmg-settings.py" -D app="$app" -D background="$work/background.tiff" Sona "$dmg"; then
    hdiutil verify -quiet "$dmg"
    exit 0
  fi
  rm -f "$dmg"
  sleep $((attempt * 3))
done
echo "The installer could not be created" >&2
exit 1
