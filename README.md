<p align="center">
  <img src="src/Sona.App/Assets/Sona.png" width="88" height="88" alt="Sona" />
</p>

<h1 align="center">Sona</h1>

<p align="center">
  <strong>Local voice dictation for Windows and Mac. Your voice, your words, on your computer.</strong>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-E11D48?style=flat-square" alt="License: MIT" /></a>
  <a href="https://github.com/JhinxDev/Sona/releases/latest"><img src="https://img.shields.io/github/v/release/JhinxDev/Sona?style=flat-square&color=A855F7" alt="Latest release" /></a>
  <img src="https://img.shields.io/badge/status-Beta-7C5CFF?style=flat-square" alt="Status: Beta" />
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20macOS-0078D4?style=flat-square" alt="Platforms: Windows and macOS" />
  <a href="https://github.com/JhinxDev/Sona/actions/workflows/ci.yml"><img src="https://github.com/JhinxDev/Sona/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI" /></a>
  <a href="https://github.com/JhinxDev/Sona/actions/workflows/windows-clipboard.yml"><img src="https://github.com/JhinxDev/Sona/actions/workflows/windows-clipboard.yml/badge.svg?branch=main" alt="Clipboard CI" /></a>
  <a href="https://github.com/JhinxDev/Sona/actions/workflows/mac.yml"><img src="https://github.com/JhinxDev/Sona/actions/workflows/mac.yml/badge.svg?branch=main" alt="Mac CI" /></a>
</p>

<p align="center">
  <a href="https://github.com/JhinxDev/Sona/releases/latest">Download for Windows or Mac</a> ·
  <a href="docs/INSTALL.md">Windows Guide</a> ·
  <a href="docs/MAC.md">Mac Guide</a> ·
  <a href="#what-works-on-windows">What Works</a> ·
  <a href="#build-and-run">Build and Run</a> ·
  <a href="#privacy-and-network-calls">Privacy</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

**Sona** is local voice dictation for Windows and Mac that turns speech into text in your
focused app, using Qwen3-ASR, Parakeet, Nemotron 3.5 or Whisper on your own
computer. It keeps a reviewable draft. On Windows it can also polish wording locally and
mute your Discord microphone while you dictate. There is no Sona account, no
subscription and no cloud speech service. Built by a solo developer; report edge
cases or bugs on [GitHub Issues](https://github.com/JhinxDev/Sona/issues).

Sona is an **early Beta release**. The installers for Windows and Mac on [GitHub Releases](https://github.com/JhinxDev/Sona/releases/latest) are unsigned previews with SHA-256 checksums. The guides for [Windows](docs/INSTALL.md) and [Mac](docs/MAC.md) cover the first start and how to remove Sona. Build-from-source instructions are below.

[![Watch the Sona trailer: dictation with no subscription](docs/images/sona-trailer-r11b.jpg)](https://www.youtube.com/watch?v=Xyz4TkNP58w)

The updated 4K trailer on [Jhinx Dev](https://www.youtube.com/watch?v=Xyz4TkNP58w)
shows Sona with actual app captures and a prerecorded local recognition
demonstration. The recording display replays measured speech and transcript
events; the receiving field illustrates insertion. It includes AI-assisted
narration, music and background art. [Capture details](docs/images/README.md).

## Install on Windows

Use the [latest Windows installer](https://github.com/JhinxDev/Sona/releases/latest),
or compile the current source with `tools/installer/build-installer.ps1`. See
[installing Sona](docs/INSTALL.md) for requirements, first-run model steps,
uninstall behavior and the unsigned-preview warning. The installer is
self-contained (no separate .NET install), needs no administrator rights, and
bundles the pinned Whisper CPU engine; model weights are downloaded inside Sona
from the Dictation Models page.

## Install on a Mac

Download the `-mac.dmg` file from the
[latest release](https://github.com/JhinxDev/Sona/releases/latest), open it and drag Sona
into Applications. It needs macOS 14 or newer and runs on Apple silicon and Intel. The
[Mac guide](docs/MAC.md) shows the first start, because macOS warns about apps that are
not registered with Apple.

The Mac version is a native app of its own. It shares the text rules with Windows, and
both are tested against the same list of examples. What it has today:

| | Windows | Mac |
| --- | --- | --- |
| Hold a key to speak, tap twice for hands-free | Ctrl + Windows | Right Command, Right Option or Fn |
| Without extra permission | Yes | Control + Shift + Space, then paste yourself |
| Text appears where you type, only in the field where you started | Yes | Yes |
| Speech models | Qwen3-ASR, Parakeet, Nemotron, Whisper | Parakeet on Apple silicon, Whisper |
| Vocabulary, snippets, history, audio files | Yes | Yes |
| Command line and MCP | `sona-agent` | `sona` |
| Local wording cleanup, rules per app, live text, Discord protection, themes | Yes | Not yet |

There is no Linux build.

## The app

![Sona 0.7.0 Home with an editable draft, word count, original transcript expander and export actions](docs/images/home-070.png)

Home keeps both your edited draft and original transcript ready to copy,
save locally, teach corrections from, or export as Markdown, plain text or JSON.
Captures in this repository use isolated profiles with synthetic text and no live
microphone.

![Sona 0.7.0 Modes page with recent app quick-pick chips and per-app rules](docs/images/modes-070.png)

Per-app rules combine a draft style with a cleanup tone for a captured app, with
recent foreground app chips for one-click rule creation. Voice, audio and
transcripts stay on this PC.

<details>
<summary>More 0.7.0 interface captures</summary>

![History grouped by local day with Copy, Open draft, Delete draft and Markdown export](docs/images/history-070.png)

![Settings About and content-free local diagnostics summary](docs/images/settings-diagnostics-070.png)

![Dictation Models showing Whisper cards, Memory controls and GPU/CPU runtime selector](docs/images/models-070.png)

![Compact recording capsule with a measured waveform](docs/images/sona-capsule-glass-042.png)

</details>

## What works on Windows

- **Hold Ctrl + Windows** in a focused text field while you speak. Release to
  paste the finished draft, then review and send it yourself. Double-tap for
  hands-free dictation and tap once to stop. Esc cancels.
- **Optional Enter-to-send.** During hands-free recording, Enter waits for the
  complete draft, inserts once, verifies the inserted text in the same composer,
  and only then submits. Focus, field identity and readback guard every step.
- **Only the chat where you started.** Some apps, such as Claude, use one text box for
  every chat. Sona compares the page at the start and the end of each dictation. If
  another chat is open by then, nothing is inserted or sent, and the draft stays in Sona.
  [How it works](docs/ENTER-DELIVERY.md#only-the-chat-where-you-started).
- **Optional waiting draft.** Open something else while you speak, such as your chat
  app's settings. The finished draft waits up to three minutes and goes into the text
  box where you started once you are back in it. Sona never moves a window for that and
  never presses Enter for you.
  [How it works](docs/ENTER-DELIVERY.md#a-draft-that-waits-for-its-text-box).
- **A reviewable draft by default.** Home keeps the original transcript and an
  editable result, with one-click Copy, Use original, Clear draft, local save,
  correction learning and export (`.md`, `.txt` or `.json`). A focus change
  preserves the draft instead of inserting it into a different field, and a
  retained-draft notice opens review or copy. Successful delivery preserves the
  previous clipboard (including safe HGLOBAL-backed app formats while excluding
  unsafe OLE/serialized framework objects) and falls back to bounded single-line
  direct Unicode insertion when Windows cannot capture the clipboard.
- **Per-app modes.** Ordered rules map a captured app name, executable or package
  identity to a draft style (Clean, Verbatim, Notes), a cleanup tone
  (Polished, Casual, Lowercase, AI Prompt), and optional per-app cleanup
  instructions. Recent foreground apps appear as quick-pick chips when creating a
  rule; unmatched apps use the default mode.
- **Live transcription** (optional). Local audio snapshots update provisional
  text every few seconds. Final recognition and cleanup still run after stopping.
  Partial text is never typed into another app.
- **Local recognition choices.** Qwen3-ASR 1.7B (`transcribe.cpp 0.6.0`), NVIDIA
  Parakeet v3 and Nemotron 3.5 ASR 0.6B (`NeMo-Speech.cpp 0.3.1`), and six
  Whisper (`whisper.cpp b5907`) models offer CPU or NVIDIA CUDA 12.4 options with
  pinned SHA-256 verification. Selected and actually loaded models are shown
  separately, parallel warm-up loads speech and cleanup workers together, and
  idle timers release inactive workers on your schedule.
- **Harness-grade local cleanup.** Choose between Qwen3.5 4B, Gemma 4 E2B, or
  Spokenly Cleanup 1 on `llama.cpp b13171` to fix punctuation, fillers,
  repetition, spoken corrections, lists, and AI Prompt structure, with global
  or per-app custom instructions and a one-click Home **Re-polish** button.
  Verbatim and exact snippets bypass it, and the original transcript remains
  available.
- **Vocabulary and snippets.** Recognition hints, explicit spelling corrections
  and whole-utterance snippet expansion help with names, terminology and
  recurring text.
- **History and saved drafts.** Grouped by local day with search and quick clear,
  date ranges, pause, per-row Copy, double-click/Enter or button Open draft,
  per-row Delete, filtered Markdown export and bulk clear. Saving history is
  opt-in, capped at 200 text entries, and stores no audio. Explicitly saved drafts
  stay separate.
- **Microphone check and local diagnostics.** Test your selected microphone with
  an opt-in 30-second level meter in Settings → Audio & typing, and inspect or
  copy a content-free local diagnostics summary in Settings → About.
- **Discord call protection** (optional). Mute your microphone while Sona or a
  watched app records, and optionally silence incoming audio. A call where you
  are already deafened counts as protected and is left untouched. Sona ships no
  shared credentials; you connect your own Discord application.
- **Workspace fit.** Eight light/dark glass themes, Inter typography, four
  selectable recording displays (Dynamic Pill, Minimal Wave, Capsule, Panel), a
  microphone picker and local audio file transcription (`.wav`, `.mp3`, `.m4a`,
  `.flac`, `.wma`, `.aac`, `.mp4` up to 5 minutes).
- **Recognizable background workers.** Task Manager shows **Sona Speech Engine**
  and **Sona Text Polish** rather than upstream binary names.
- **Connect your tools.** A concurrent current-user JSON CLI and stdio MCP
  interface expose status (including elevation awareness), validated settings,
  models and call protection, with no remote microphone control.

## Build and run

You need Windows x64 and PowerShell for the source build below; the installer needs
neither. The native UI is verified on Windows 11 x64. A microphone is needed for
live dictation. The [Mac guide](docs/MAC.md#build-it-yourself) covers building the Mac app.
Initial SDK, NuGet, engine and model downloads need internet
access. The setup script provisions the pinned .NET 8 SDK, Whisper CPU engine and
Small model into a directory you choose.

```powershell
git clone https://github.com/JhinxDev/Sona.git
cd Sona

$env:SONA_RUNTIME = Join-Path $env:LOCALAPPDATA 'Sona\runtime'
.\tools\setup-runtime.ps1 -RuntimeRoot $env:SONA_RUNTIME -BuildTools
$env:DOTNET_ROOT = Join-Path $env:SONA_RUNTIME 'sdk'
$env:DOTNET_CLI_HOME = Join-Path $env:SONA_RUNTIME 'dotnet-home'
$env:NUGET_PACKAGES = Join-Path $env:SONA_RUNTIME 'nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$sonaDotnet = Join-Path $env:SONA_RUNTIME 'sdk\dotnet.exe'

& $sonaDotnet build .\src\Sona.App\Sona.App.csproj -c Release --disable-build-servers -p:UseSharedCompilation=false
& $sonaDotnet build .\src\Sona.Agent\Sona.Agent.csproj -c Release --disable-build-servers -p:UseSharedCompilation=false
& .\src\Sona.App\bin\Release\net8.0-windows\Sona.exe
```

Keep `SONA_RUNTIME` set when launching this source build so Sona finds these
assets. New profiles use `%LOCALAPPDATA%\Sona`; `SONA_DATA` selects an isolated
test profile. If a preview window has an empty client area, launch
`Sona.exe --software-rendering`. The microphone-disabled `--test-ui` mode
requires a separate `SONA_DATA` directory and opens its window offscreen without
activation.

In **Dictation Models**, choose **Download** for Parakeet v3, then **Use model**.
For CPU execution choose **CPU only** and save model preferences before
downloading. CUDA requires a compatible NVIDIA driver; Sona does not install a
driver or a global CUDA toolkit. Whisper CUDA uses a separate setup script:

```powershell
.\tools\setup-cuda-runtime.ps1 -RuntimeRoot $env:SONA_RUNTIME
```

In **Settings → Text cleanup**, set up the selected backend, enable cleanup and
save preferences. See [cleanup setup](docs/LOCAL-CLEANUP.md) and
[model details](docs/PARAKEET.md).

## CLI and MCP

With an installed Sona, `sona-agent.exe` is beside `Sona.exe`. With a source build,
use the CLI built above:

```powershell
$sonaAgent = '.\src\Sona.Agent\bin\Release\net8.0-windows\sona-agent.exe'
& $sonaAgent status
& $sonaAgent models list
& $sonaAgent cleanup status
& $sonaAgent protection status
```

Use the absolute path of `sona-agent.exe` with `--mcp` in an MCP-capable client.
The desktop connection is a current-user-only named pipe; MCP runs over stdio.
The interface does not expose credentials, transcript export or microphone-start
commands. [Commands and MCP configuration](docs/AGENT-INTERFACE.md).

## Privacy and network calls

Speech recognition, live preview, cleanup, history and drafts run locally. Sona
has no account, cloud speech, sync or analytics. It uses the network only in
these cases:

| Action | Endpoint | When |
| --- | --- | --- |
| Speech model download | Hugging Face model files | When you press Download |
| Parakeet engine setup | GitHub release assets | When you first use Parakeet |
| Cleanup model setup | Pinned model and runtime download | When you set up cleanup |
| Update check | GitHub public release metadata | Only when enabled in Settings |
| Discord protection | Discord voice gateway | Only after you connect it |

Startup, saved transcript history, clipboard recovery, local cleanup, Discord
protection and update checks all start disabled on a new profile. Optional local
history is capped at 200 text entries and stores no audio. Recordings are deleted
after transcription.

To keep drafts out of other chats, Sona reads the address and title of the page around
your text box and the name of that box. It does this at the start and the end of every
dictation that it may insert or send. If you let drafts wait for their text box, it also
looks about once a second in between. It keeps them only as a one-way code in memory.
Nothing of this is saved, logged or sent.
[Details](docs/ENTER-DELIVERY.md#what-sona-looks-at).

## Measured performance

On one RTX 4080 SUPER across 8 English and 8 French clips:

- **Qwen3-ASR 1.7B (`transcribe.cpp v0.6.0` CUDA):** 0.46% EN WER (340 ms median), 5.97% FR WER (694 ms median), ~2.5 GiB VRAM delta.
- **Parakeet v3 (`NeMo-Speech.cpp v0.3.1` CUDA):** 0.46% EN WER (41 ms median), 8.66% FR WER (67 ms median), ~984 MiB VRAM delta.
- **Nemotron 3.5 ASR 0.6B (`NeMo-Speech.cpp v0.3.1` CUDA):** 1.85% EN WER (77 ms median), 7.76% FR WER (156 ms median), ~998 MiB VRAM delta.
- **Whisper Large v3 Turbo (`whisper.cpp b5907` CUDA):** 0.46% EN WER (367 ms median), 8.96% FR WER (595 ms median), ~995 MiB VRAM delta.

This small licensed fixture excludes recording, cleanup and insertion; it does
not predict your voice or end-to-end delay. [Model details](docs/PARAKEET.md).

## Known limitations

- The installers are not signed yet, so Windows SmartScreen and macOS warn before the
  first start. On a Mac, every update also needs its permissions again.
- The Mac version is new. It is tested on GitHub's Macs with recorded speech, but not yet
  with many real microphones and apps.
- No Linux build.
- Sona can tell two chats in the same text box apart only by their page address. That
  works on websites and in apps built on them, if every chat has its own address. Only
  there can a draft wait for its text box. If an app changes the address by itself while
  you speak, the draft stays in Sona.
  [All limits](docs/ENTER-DELIVERY.md#only-the-chat-where-you-started).
- Automatic insertion while a browser suggestion or list item has accessibility
  focus is unsupported, and Windows UIPI prevents standard-privilege apps from
  sending input into an Administrator-elevated window unless Sona matches its
  elevation. Sona keeps the draft and offers copy/paste guidance.
- Recordings and decoded local audio files are bounded to five minutes, and
  recognition to 90 seconds plus two for every second of audio. A duration-limit
  stop keeps a draft without automatically copying or sending it. If recognition
  fails, the recording stays in memory for **Try again** until the next dictation
  or Quit.
- Medium, Turbo and Large Whisper models require the separately installed CUDA
  engine. Personal microphone, accent, screen-reader and real-call acceptance
  remain open owner checks.
- Discord protection supports Discord only and needs your own developer setup.

## Roadmap

Planned work, not current behavior: code signing, a stable installer release and
portable build with checksums, a guided first-run onboarding tour, voice
command mode for editing selected text, saved-draft reprocessing, and broader
language coverage. No cloud model, account or telemetry plans.

## Contributing

Try it on your hardware and tell us what works, what fails, and what would make
dictation more useful. Copy your content-free summary from **Settings → About →
Diagnostics** and include steps to reproduce a bug. Keep private transcripts and
credentials out of reports. Security reports: see [SECURITY.md](SECURITY.md).

For the maintained regression checks, from the same PowerShell session (`tools/build.ps1`,
`tools/prepare-release.ps1` and `tools/installer/build-installer.ps1` also honor
`SONA_RUNTIME`, `NUGET_PACKAGES` and `dotnet` on `PATH`):

```powershell
& $sonaDotnet run --project .\tests\Sona.Tests -c Release --disable-build-servers -p:UseSharedCompilation=false
& $sonaDotnet run --project .\tests\Sona.WindowsTests -c Release --disable-build-servers -p:UseSharedCompilation=false
.\tools\build.ps1
```

`tools/build.ps1` runs the consolidated local gate: warning-free Release builds,
Core and Windows regression checks, isolated native fixtures (including
model-loading, professional polish, setup guidance and residency checks),
updater checks, and NuGet vulnerability auditing. Hands-free Enter-to-send has
been smoke-tested in real desktop editing; automated checks do not establish
broad microphone, target-app, or live-call acceptance.

GitHub runs three workflows on pull requests into `main`: `clipboard` (Windows
clipboard regression coverage), `build-and-test` (full Release build,
`Sona.Tests`, deterministic `Sona.WindowsTests` suites, and NuGet vulnerability
audit), and `Mac` (the shared text rules, the Mac app and its installer, a real
install with a spoken test on Apple silicon and Intel, and Parakeet recognition). Use the preview validation guide for target-app acceptance.

[Preview validation](docs/PREVIEW-VALIDATION.md) · [Contributing](CONTRIBUTING.md)
· [Verification](docs/VERIFICATION.md) · [Design](docs/DESIGN.md) ·
[Implementation](docs/IMPLEMENTATION.md) · [Alternatives](docs/ALTERNATIVES.md)

## License

Sona's original source is [MIT licensed](LICENSE). Engines, models, fonts and
redistributables retain their own terms, including Parakeet's CC-BY-4.0 weights,
Nemotron 3.5's OpenMDW-1.1 weights, and Apache-2.0 weights for Qwen3-ASR 1.7B,
Qwen3.5 4B, Gemma 4 E2B, and Spokenly Cleanup 1. [Third-party notices](THIRD-PARTY-NOTICES.md).
