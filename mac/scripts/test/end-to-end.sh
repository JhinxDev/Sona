#!/bin/bash
# Installs Sona from its installer file and dictates into TextEdit, the way a user would.
# The voice is a file made with "say"; everything after the microphone is the real path.
#   end-to-end.sh <Sona.dmg> <model file> <evidence folder>
# Only for throwaway test Macs: it presses keys and changes the clipboard.
set -uo pipefail
[[ -n "${GITHUB_ACTIONS:-}" ]] || { echo "Refusing to press keys on a real Mac" >&2; exit 2; }

dmg="$1"; model="$2"; evidence="$3"
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
mkdir -p "$evidence"
export SONA_PROFILE="$work/profile"
app=/Applications/Sona.app
sona="$app/Contents/Helpers/sona"
failures=0
RIGHT_COMMAND=54; ESCAPE=53; SPACE=49; SHIFT=56

check() { # name, expected (regular expression), actual
  if [[ "$3" =~ $2 ]]; then echo "ok    $1"; else echo "FAIL  $1: expected [$2], got [$3]"; failures=$((failures + 1)); fi
}
picture() { screencapture -x "$evidence/$1.png" 2>/dev/null || true; }
field() { "$sona" "${@:2}" | python3 -c 'import json,sys
value=json.load(sys.stdin)
for part in sys.argv[1].split("."): value=(value or {}).get(part)
print(value)' "$1"; }
result() { # waits for the end of a dictation
  for _ in $(seq 1 240); do
    local phase; phase="$(field data.phase status)"
    if [[ "$phase" == finished ]]; then field data.lastResult status; return; fi
    if [[ "$phase" == idle && "${1:-}" == idle ]]; then echo idle; return; fi
    sleep 0.25
  done
  echo timeout
}
listening() { # the phase once Sona records, or the last one seen after a few seconds
  local phase
  for _ in $(seq 1 12); do phase="$(field data.phase status)"; [[ "$phase" == recording ]] && break; sleep 0.25; done
  echo "$phase"
}
writer=com.apple.TextEdit
typed() { "$work/keys" read "$writer"; }
has_text_box() {
  for _ in $(seq 1 "$1"); do "$work/keys" read "$writer" >/dev/null && { sleep 0.5; return 0; }; sleep 0.5; done
  return 1
}
fresh_document() {
  if [[ "$writer" == com.apple.TextEdit ]]; then
    local file; file="$(mktemp "$work/note-XXXXXX")"; mv "$file" "$file.txt"
    open -a TextEdit "$file.txt"; sleep 2
    has_text_box 40 && return
    echo "note  TextEdit shows no window on this Mac, so a small test window takes its place"
    pkill -x TextEdit; writer=dev.jhinx.sona.textbox
  fi
  pkill -x TextBox; sleep 0.5
  open -n "$work/TextBox.app"; sleep 1
  has_text_box 40 || { echo "FAIL  no text box to dictate into"; exit 1; }
}
make_text_box() {
  local contents="$work/TextBox.app/Contents"
  mkdir -p "$contents/MacOS"
  swiftc -O "$here/textbox.swift" -o "$contents/MacOS/TextBox" || exit 1
  plutil -create xml1 "$contents/Info.plist"
  plutil -insert CFBundleIdentifier -string dev.jhinx.sona.textbox "$contents/Info.plist"
  plutil -insert CFBundleExecutable -string TextBox "$contents/Info.plist"
  plutil -insert CFBundlePackageType -string APPL "$contents/Info.plist"
}
start_sona() { # settings
  pkill -x Sona 2>/dev/null; sleep 1
  mkdir -p "$SONA_PROFILE/Models"
  cp "$model" "$SONA_PROFILE/Models/"
  printf '%s' "$1" > "$SONA_PROFILE/preferences.json"
  "$app/Contents/MacOS/Sona" --profile "$SONA_PROFILE" --test-audio "$work/voice.wav" --processor-only \
    >>"$evidence/app.log" 2>&1 &
  for _ in $(seq 1 60); do [[ "$(field data.phase status 2>/dev/null)" == idle ]] && return; sleep 0.5; done
  echo "FAIL  Sona did not start"; cat "$evidence/app.log"; exit 1
}

echo "macOS $(sw_vers -productVersion) on $(uname -m)"
swiftc -O "$here/keys.swift" -o "$work/keys" || exit 1
make_text_box
say -o "$work/voice.aiff" "Please send the blue folder to Martin before lunch."
afconvert -f WAVE -d LEI16@16000 -c 1 "$work/voice.aiff" "$work/voice.wav"

volume="$(hdiutil attach -nobrowse "$dmg" | sed -n 's/.*\(\/Volumes\/.*\)/\1/p' | tail -1)"
check "installer holds the app and the Applications link" "Applications.*Sona.app" "$(ls "$volume" | tr '\n' ' ')"
rm -rf "$app"; ditto "$volume/Sona.app" "$app"
hdiutil detach -quiet "$volume"
codesign --verify --strict --deep "$app"; check "signature is intact" "^0$" "$?"

base='"onboardingDone":true,"model":"whisper-base","keepHistory":true,"language":"en","restoreClipboard":true'
start_sona "{$base,\"shortcut\":\"rightCommand\"}"
"$sona" doctor | tee "$evidence/doctor.json"
check "model is ready" "True" "$(field data.modelReady doctor)"
check "macOS lets the test press keys" "granted" "$(field data.controlPermission doctor)"
check "holding Right Command is active" "rightCommand" "$(field data.shortcut status)"
picture main-window

echo "Hold Right Command in a text box"
fresh_document
printf 'what was copied before' | pbcopy
"$work/keys" hold $RIGHT_COMMAND 7 & sleep 1.5
# The question comes first: a picture can take seconds on these Macs.
check "Sona listens while the key is down" "recording" "$(listening)"
picture recording
wait $!
check "text was pasted" "^pasted$" "$(result)"
picture pasted
check "the text box has the sentence" "[Bb]lue folder to Martin" "$(typed)"
sleep 1.5
check "old clipboard is back" "what was copied before" "$(pbpaste)"

echo "Press the shortcut again while Sona is still writing"
fresh_document
"$work/keys" hold $RIGHT_COMMAND 4.5; "$work/keys" hold $RIGHT_COMMAND 0.1; "$work/keys" hold $RIGHT_COMMAND 0.1
check "the first text still arrives" "^pasted$" "$(result)"
sleep 1
"$work/keys" hold $RIGHT_COMMAND 6 & sleep 1.5
check "the next press records again" "recording" "$(listening)"
wait $!
check "the next text arrives" "^pasted$" "$(result)"

echo "Hold another key while Sona wants to paste"
fresh_document
"$work/keys" hold $RIGHT_COMMAND 4.5; "$work/keys" hold $SHIFT 15 131074 &
check "text is kept for Command+V" "^copied:keysHeld$" "$(result)"
wait $!
check "text is on the clipboard" "[Bb]lue folder" "$(pbpaste)"
check "nothing was typed" "^$" "$(typed)"

echo "Change the app while speaking"
fresh_document
"$work/keys" hold $RIGHT_COMMAND 4.5 & sleep 2; open -a Calculator; wait $!
check "text is kept for Command+V" "^copied:appChanged$" "$(result)"
picture app-changed
check "text is on the clipboard" "[Bb]lue folder" "$(pbpaste)"
pkill -x Calculator
check "nothing was typed" "^$" "$(typed)"

echo "Cancel with Escape"
fresh_document
sleep 6
"$work/keys" hold $RIGHT_COMMAND 3 & sleep 1.5; "$work/keys" tap $ESCAPE; wait $!
check "nothing happens" "^idle$" "$(result idle)"
check "nothing was typed" "^$" "$(typed)"

echo "A short press is not a dictation"
"$work/keys" hold $RIGHT_COMMAND 0.1; sleep 0.8
check "a short press does nothing" "^idle " "$(field data.phase status) $(field data.lastResult status)"

echo "The shortcut that needs no permission"
start_sona "{$base,\"shortcut\":\"controlShiftSpace\",\"autoPaste\":false}"
check "Control+Shift+Space is active" "controlShiftSpace" "$(field data.shortcut status)"
fresh_document
"$work/keys" chord $SPACE 4.5 393216
check "text waits on the clipboard" "^copied:autoPasteOff$" "$(result)"
check "text is on the clipboard" "[Bb]lue folder" "$(pbpaste)"

echo "Command line and AI agents"
check "file to text" "[Bb]lue folder" "$(field data.text transcribe "$work/voice.wav")"
answer="$(printf '%s\n' '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}' '{"jsonrpc":"2.0","id":2,"method":"tools/list"}' 'not json' '{"jsonrpc":"2.0","id":3,"method":"ping"}' | "$sona" --mcp)"
check "MCP answers" '"id":2.*"id":3' "$(echo "$answer" | tr '\n' ' ')"
check "history was kept" "[1-9]" "$(python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); print(len(d if isinstance(d,list) else d["items"]))' "$SONA_PROFILE/history.json" 2>&1)"
check "socket is private" "^600$" "$(stat -f %Lp "$SONA_PROFILE/agent.sock")"
check "sona status shows no dictated text" "^0$" "$("$sona" status | grep -c -i folder)"

"$work/keys" quit dev.jhinx.sona; sleep 2
check "Sona quits" "^$" "$(pgrep -x Sona)"
rm -rf "$work"
echo "$failures failed"
exit $((failures > 0))
