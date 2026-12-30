# Sona on a Mac

Hold a key, speak, let go. Your words appear where you were typing. Speech is turned
into text on your Mac, and your voice is not uploaded.

You need macOS 14 or newer, on Apple silicon or Intel, and about 2 GB of free space.

## Install

1. Download the file ending in `-mac.dmg` from the
   [latest release](https://github.com/JhinxDev/Sona/releases/latest).
2. Open it and drag **Sona** into **Applications**.
3. Open Sona from Applications. macOS stops the first start with a message that it could
   not check Sona. Click **Done**, not Move to Trash.
4. Open **System Settings > Privacy & Security**, scroll down to the message about Sona
   and click **Open Anyway**. Confirm with your password. You do this once per version.

The message appears because this version is not registered with Apple. If you want to be
sure the file is the original, compare its checksum with `SHA256SUMS.txt` on the release
page. In Terminal: `shasum -a 256 ~/Downloads/Sona-*-mac.dmg`

## Set up

Sona guides you through this on the first start.

1. **Microphone.** Click Allow when macOS asks.
2. **Speech model.** Sona picks the right one for your Mac. The download happens once.
   After that Sona also works without internet.
3. **Shortcut.** Sona works in one of two ways:

| | Hold Right Command | Control + Shift + Space |
| --- | --- | --- |
| Permission | One extra permission | None |
| What happens | The text appears where you type | The text is copied. Press Command + V |

### The extra permission for Right Command

macOS lets only approved apps notice a single key and press Command + V for you. The page
is in **System Settings > Privacy & Security**, and its name depends on your version:

| macOS | Page | What to do |
| --- | --- | --- |
| 14 to 26 | Accessibility | Turn on the switch next to Sona |
| 27.0 to 27.2 | Device Control and Data Access | Turn on the switch next to Sona |
| 27.3 or newer | System & App Protection Override | See below |

On macOS 27.3 or newer:

1. Click **+** and pick Sona. If it is not listed, use **Choose App** and pick it in Applications.
2. Click **Override System Protections**. The highlighted **Choose Apps** is not enough,
   because macOS then ignores the keys Sona presses.
3. Confirm the warnings, click **Allow** and enter your password.

These warnings are strongly worded because the permission is broad. Sona uses it to see
your shortcut key, to check that you are still in the same text field, and to paste. It
does not record what you type. If you would rather not allow it, use Control + Shift + Space.

## Use

- **Hold** Right Command, speak, let go.
- **Tap it twice** to speak hands-free. Tap once more to finish.
- **Esc** cancels.
- If you changed to another app, field or web page while speaking, Sona does not paste.
  The text is copied, and you decide where it goes.
- Say "new line" or "new paragraph" for a line break.
- Sona takes out hesitations such as "um". If you dictate in Portuguese or German, where "um"
  is a word, choose your language in Settings.
- Your last text is always on the Home page. History is off until you turn it on.

Fn, Right Option and "press once to start, again to stop" are in **Settings**.

## Update

Download the new version, quit Sona and drag it into Applications again. Your settings
and models stay. macOS treats the new version as a different app, so you have to allow
the microphone again. For Right Command, select Sona on the permission page, remove it with
**-** and add it again.

## Remove

Quit Sona and move it from Applications to the Trash. Settings, history and models are in
`~/Library/Application Support/Sona`. Delete that folder as well if you want nothing left.

## If something does not work

| Problem | What helps |
| --- | --- |
| Right Command does nothing | Look at Settings in Sona. If the permission is missing or limited, it says so |
| It worked before the update | Remove Sona from the permission page and add it again |
| "Nothing heard" | Choose another microphone in Settings, or check that it is not muted |
| Fn opens emoji or dictation | System Settings > Keyboard > Press fn key to > Do Nothing |
| The text is copied but not pasted | The other app did not accept it. Press Command + V |
| macOS asks about the clipboard | Sona leaves the text on the clipboard instead of reading your old one |

## What the Mac version does not have yet

Cleaning up wording with a local language model, rules per app, live text while you speak,
Discord call protection and the theme collection exist only on Windows so far.

## Command line and AI agents

The `sona` command is inside the app and talks to the running Sona:

```sh
/Applications/Sona.app/Contents/Helpers/sona status
/Applications/Sona.app/Contents/Helpers/sona transcribe ~/Desktop/note.m4a
/Applications/Sona.app/Contents/Helpers/sona --help
```

With `--mcp` it is an MCP server over stdio. It can read the status, change settings, manage
models and turn a file into text. It cannot start the microphone and never returns what
you dictated.

## Build it yourself

You need a Mac with Xcode 26 and [XcodeGen](https://github.com/yonaskolb/XcodeGen).

```sh
git clone https://github.com/JhinxDev/Sona.git
cd Sona
mac/scripts/build.sh ~/Desktop/sona-build
```

The text rules and other logic in `mac/SonaCore` also build and test on Windows and Linux
with `swift test --package-path mac/SonaCore`.
