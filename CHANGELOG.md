# Changelog

## Unreleased

- **Changing versions with `tools/upgrade.ps1`**: the tool reads the shorter History counter of 0.10.0. Before, it installed 0.10.0 but stopped at its last step and left the temporary History copy on disk. The Windows installer was not affected.

## 0.10.0 - Sona for the Mac, and a Windows check-up

- **Sona for the Mac** (new):
  - A native app for macOS 14 or newer, on Apple silicon and Intel, with its own installer (`Sona-0.10.0-mac.dmg`) and [guide](docs/MAC.md). Hold Right Command, speak, let go, and the text appears where you were typing. Speech recognition runs on the Mac, with Parakeet or Whisper.
  - It has the same text rules as Windows, a vocabulary, snippets, history, file transcription, a command line tool and an MCP server.
  - Without extra permission, Control + Shift + Space records and leaves the text on the clipboard.
  - Not in this version: Discord protection, local wording cleanup, rules per app, live text and themes.
- **Your words are kept**:
  - When speech recognition fails, the recording stays in memory and **Try again** makes a draft from it. Before, the words were lost. A recognition that takes far too long is stopped, and one that crashes is tried once more by itself.
  - Locking the PC, sleep or a lost remote session while you speak now makes a draft from what you said, without pasting it. Before, it was thrown away.
  - Closing the window to the tray no longer cancels a dictation that is being written.
  - Edits in the current draft are saved when you quit.
  - If History cannot be written once, for example because the file is locked, Sona tries again at the next change and when you quit.
- **Text rules**:
  - "Correction:" takes back only the sentence before it, not everything you said before.
  - "New line" and "new paragraph" stay as words in sentences such as "add a new line of code".
  - Hesitations such as "um" are removed without damaging the words and marks around them. When a sentence starts with one, its capital moves to the next word. "Um" stays where it is a word, as in Portuguese "um carro" and German "um acht Uhr".
  - Vocabulary and snippets work with names such as "node.js", and vocabulary leaves contractions such as "it's" alone.
  - Text cleanup no longer drops or changes words in more cases, and falls back to your own words when it does.
- **Microphone and Discord**:
  - The microphone is remembered by name. Plugging in another device no longer makes Sona record from the wrong one. If yours is missing, Sona says so and uses the Windows default.
  - Closing Discord while it is muted by Sona no longer blocks the next dictation or quitting.
  - Pressing Esc while Sona mutes Discord no longer leaves you muted.
  - If Discord runs as administrator, Sona says so instead of waiting.
- **Pasting**: in slow apps, Sona waits longer before it puts your old clipboard back, so the old content is not pasted by accident. This runs in the background, so Enter and the next dictation work at once.
- **Easier to use**:
  - Home has one row of actions. Models fill the window, History shows one line of actions per entry when you need it, and you can drop an audio file on Transcribe File.
  - Main buttons are readable in light themes, and switched-off buttons look switched off. Small text is larger.
  - Problems appear on the recording display even when Sona's window is open behind another one.
  - The window fits on small screens.
- **Downloads and updates**: a stalled model download stops after a minute with a clear reason and can be started again. The update check finds new versions again.
- **Installer**: setup and uninstall ask you to quit a running Sona first, and uninstalling removes its startup entry.
- **Upgrade tool**: `tools/upgrade.ps1` waits up to three minutes for the new version to load its models, for example while a game is running. Before, it stopped after 30 seconds, although the new version was fine.
- **Tests**: Windows and Mac check their text rules against the same list of examples in `tests/shared`. The local gate runs eight more page tests.

## 0.9.1 - The first dictation after a pause goes straight into the text box

- **First dictation after a pause**: Some apps, such as Claude, only show their text box to Sona once it looks for it, and report a change of focus while doing so. Sona took that for a change by you, so the draft stayed in Sona and asked for Ctrl+V. Now it looks again within 0.12 seconds, as it already did for some apps, and uses the text box. It only does so in the same window, with the text box that it saw first, and if you clicked or pressed nothing in that moment.
- **Upgrade tool**: `tools/upgrade.ps1` works while Sona is closed to the tray, never brings Sona to the front, and puts the new version back in the tray. If you start a dictation or close the window during the upgrade, it waits, turns History saving off again and leaves no readable History copy behind.

## 0.9.0 - No draft in another chat, and drafts that wait for their text box

- **No draft in another chat**:
  - Compare the page at the start and the end of every dictation. Some apps, such as Claude, use one text box for every chat, so a draft could land in a chat that you opened while speaking, and Enter could send it there. Now nothing is inserted or sent. The draft stays in Sona with the usual recovery copy, and the notice says **Page changed**.
  - Check the page again right before the paste and before Enter. After a click or shortcut, wait half a second first, because the app may still be opening a chat. A click or shortcut between the paste and Enter keeps Enter back.
  - Leave apps without a page address as they were. Comparing takes about 0.03 seconds.
  - Add the delivery outcomes `PageChanged`, `PageUnclear` and `MaybePasted` to status.
- **Drafts that wait for their text box** (optional, off by default):
  - Add **If I left the field, insert when I come back** under Settings → Audio & typing. Open something else while you dictate, such as your chat app's settings. The finished draft waits up to 3 minutes and goes in once you are back in the box where you started.
  - Prove the window, program, text box and page first, so the draft does not land in another box or chat. Sona never presses Enter for a waiting draft, never moves a window and never replaces selected text. The X on the notice stops the wait and keeps the draft in Sona. Another dictation takes its place only once it has text.
  - Works on websites and in apps built on them, such as Claude, if every chat has its own page address.
  - Add `insertOnReturn` to the CLI and MCP settings, and `waitingForReturn` to status.
- **Not tried by voice before the release**: Automated tests cover both changes with a pretend microphone, clipboard and windows. Nobody had dictated with this version when it was released. A draft that is held back stays in Sona, and 0.8.3 is still on the releases page.
- **Documentation**: move the `README.md` header to the shared centered layout with a live latest-release badge and a short project summary, and correct the note that called the current release a pre-release.

## 0.8.3 - Tray error surfacing, MCP elevation safety, idle efficiency, and cleanup

- **Dictation error surfacing and overlay feedback**:
  - Surface stop-path errors and empty-transcript results on the floating overlay when Sona is hidden in the tray instead of silently hiding the overlay with no explanation.
  - Reset the overlay notice timer back to 5 seconds in `ShowShortcutNotice` after a 12-second retained-draft notice.
  - Show non-busy error notice detail text in `Island` and `Wavebar` overlays while keeping busy and listening hints compact with unchanged overlay dimensions.
- **Agent MCP reliability**:
  - Catch `UnauthorizedAccessException` in `sona-agent --mcp` tool calls and return a clean elevation-mismatch JSON error matching the CLI.
- **Idle CPU efficiency and tooling hygiene**:
  - Short-circuit `MicrophoneSources.Scan` for empty watched lists and use a case-insensitive `HashSet` with `LastIndexOf('#')` leaf extraction to cut per-poll allocations.
  - Skip redundant `Process` queries and icon cache lookups in `ActiveApplicationObserver` when the foreground window, process ID, and focus epoch are unchanged.
  - Clean up temporary `sona-*` evidence directories at the end of `tools/build.ps1`.
  - Warn in `tools/install.ps1` when a conflicting or elevated `\Sona` Windows Scheduled Task points at an older or mismatched executable.
  - Refresh `docs/INSTALL.md` release links to `v0.8.3`.

## 0.8.2 - Web search bar, hotkey self-healing, and Discord delivery fix

- **Web input and Discord delivery reliability**:
  - Self-heal stale key-up state in `HoldGesture` and `Hotkeys` on fresh `Ctrl+Win` presses so missed key-up events (such as `Win+Left`/`Win+Right` window snapping) no longer stop dictation from starting.
  - Surface hidden tray start/device errors on the floating overlay instead of silently hiding failures.
  - Increase Chromium/Edge UIA containment depth (`32` to `64`) and allow read-only `RootWebArea` `Document (50030)` and `Window (50032)` containers to wake UIA and resolve focused web inputs within the same window, plus safe same-window `RuntimeId` reconfirmation in Hold mode so Discord call protection and focus-epoch jitter paste directly without spurious `Ctrl+V` prompts.
- **CLI diagnostics**:
  - Return a clean JSON elevation message from `sona-agent.exe` when connecting across privilege boundaries instead of crashing with an unhandled `UnauthorizedAccessException`.

## 0.8.1 - Qwen3-ASR worker readiness and vocabulary fix

- **Qwen3-ASR worker handshake (`Sona.SpeechWorker` + `SpeechProtocol`)**:
  - Fix `SpeechProtocol.TranscribeWorkerReady` to match `Sona.SpeechWorker`'s `/ready` JSON schema (`"ready": true` and `"model"`), resolving the startup polling timeout that stopped `qwen3-asr-1.7b` from finishing warmup.
  - Fix `Sona.SpeechWorker` transcription form parsing to read both `vocabulary` and `prompt` multipart fields so custom Sona terms and vocabulary hints reach `transcribe.cpp`.

## 0.8.0 - new local models, harness-grade cleanup, overlay styles, and Electron delivery reliability

- **New local ASR models and runtimes**:
  - Add **Qwen3-ASR 1.7B** (`Qwen3-ASR-1.7B-Q8_0.gguf`) backed by pinned `transcribe.cpp 0.6.0` and a new `Sona.SpeechWorker` native worker process, giving 0.46% English WER and 5.97% French WER on 8+8 FLEURS/MLS clips.
  - Add **NVIDIA Nemotron 3.5 ASR 0.6B** alongside **Parakeet v3** on stock unmodified `NeMo-Speech.cpp 0.3.1` (removing the legacy custom `ggml-base.dll` scheduler patch).
  - Upgrade `whisper.cpp` to `b5907` (CPU and CUDA 12.4), resolving the previous mixed English/French CUDA crash.
- **Harness-grade local cleanup**:
  - Upgrade `llama.cpp` to `b13171` (CPU and CUDA 12.4) and add selectable cleanup models in Settings: **Qwen3.5 4B** (`qwen3.5-4b`), **Gemma 4 E2B** (`gemma-4-e2b`), and **Spokenly Cleanup 1** (`spokenly-cleanup-1`).
  - Add **AI Prompt** (`prompt`) formatting tone, spoken numbered list structuring, self-correction subsequence and positive-retraction handling, `<transcript>` delimiter injection isolation, global and per-app custom cleanup instructions (up to 500 characters), a Home **Re-polish** button, and stricter `Auto` skip detection.
- **Antigravity and Electron delivery reliability**:
  - Fix multi-tick Chromium `Pane (50033)` focus settling and accept explicitly writable `Custom` and `Group` composers at recording capture time, with same-window recovery if Chromium resolves its inner editor while speaking.
  - Support verified same-field paste and Enter delivery after a bounded 180 ms settle for unreadable Electron composers (`before == null && documentBefore == null`) while keeping cross-window, different-field, read-only, partial/mixed readback, and modifier guards strict.
  - Detect Windows UIPI elevation mismatches when the destination app runs as Administrator and surface actionable status/diagnostics (`elevated` in `status` and About Diagnostics).
- **Four selectable recording displays and audio file decoding**:
  - Add **Dynamic Pill** (`Island`) and **Minimal Wave** (`Wavebar`) alongside reworked **Capsule** and **Panel** overlays.
  - Expand **Transcribe File** from strict 16 kHz mono WAV to multi-format local decoding (`.wav`, `.mp3`, `.m4a`, `.flac`, `.wma`, `.aac`, `.mp4`, up to 5 minutes) with automatic resampling to 16 kHz mono PCM.
- **Documentation and status**:
  - Mark Sona as Beta in `README.md` and use evergreen `/releases/latest` download links.

## 0.7.2 - CI installer portability fix

- **Installer build portability**: use drive-safe `[IO.Path]::Combine` checks in
  `tools/installer/build-installer.ps1` so builds on runners without an `E:`
  drive fall back cleanly to `dotnet` on `PATH`.

## 0.7.1 - CI stability, NAudio 2.4.0, and automated installer releases

- **CI and test stability**: fix a timing race in `DiscordClosedChecks` where
  polling exited once the fake Discord server muted before `ProtectionService`
  finished recording `OwnsChanges`, and make cross-thread process state reads
  volatile.
- **Dependencies**: upgrade `NAudio` to `2.4.0` and refresh third-party notices.
- **Automated release packaging**: add `.github/workflows/release.yml` and
  `tools/release-notes.ps1` so every `vX.Y.Z` tag validates `Directory.Build.props`
  and `CHANGELOG.md`, builds and rehearses the self-contained Windows x64 Inno
  Setup installer, generates `SHA256SUMS.txt`, and publishes the GitHub
  Release automatically.
- **Documentation**: add CI and platform status badges in `README.md`.

## 0.7.0 - reliability, UX polish, integrity, performance and CI overhaul

- **Portable clipboard restoration**: allow safe non-control `HGLOBAL`
  registered formats up to 64 MiB while explicitly blocking unsafe
  OLE/COM/pointer/GDI/metafile and serialized `.NET`/`WPF` formats, avoid
  redundant fallback captures on `CaptureFailed`, and record the sanitized
  rejected format name in `clipboardUnsupportedFormat`.
- **Concurrency and handle lifecycle**: synchronize live-inference cancellation on
  Stop timeout, offload synchronous Esc cancellation off `WH_KEYBOARD_LL`, add
  process-tree kill fallback on worker disposal timeout, contain `Hotkeys`
  dispatch faults, replace recursive Discord auth refresh with a bounded loop,
  zero temporary WAV `MemoryStream` buffers on exit, and dispose `AgentServer`
  and `protectionTimer` on window close.
- **Engine integrity and worker branding**: add pinned SHA-256 verification for
  both CPU and CUDA `whisper-server.exe` runtimes (`WhisperAssets` and
  `tools/cuda-manifest.json`), map `nemo-speech.exe` to
  `Sona Speech Engine.exe`, harden `WorkerBranding` with reparse-point and
  SHA-256 checks, run both speech backends via clean staged paths, asynchronously
  hash cleanup Zip updates while validating entry lengths, warm speech and
  cleanup models in parallel, serve 4 concurrent `AgentServer` pipe listeners,
  and add `cleanupMode` and `copyOnInsertionFailure` to MCP `settings.patch`.
- **Frontend performance and WPF polish**: replace periodic 500 ms settings
  polling and JSON diffing with native `Preferences.Clone()` and
  `GeneralSettingsEqual()` plus event-driven button refreshes, cache Discord
  badges and `ModelWaveGeometry`, skip hidden `protectionTimer` UI work, clean up
  merged `ThemeManager` hooks and filter `WM_SETTINGCHANGE`, add `ShellBorder`
  UIA peer and `BusyLine` template, fix capsule waveform aspect ratio, theme
  `PasswordBox`, `DatePicker`/`Calendar` and horizontal `ScrollBar`, and fix
  `TabItem`/`SettingsCategory` hover vs selected trigger priority.
- **New user capabilities**: add a content-free local diagnostics summary and
  copy action in Settings → About, an opt-in 30-second microphone input level
  test in Settings → Audio & typing, per-row Copy plus clear-search (`×`),
  filtered Markdown export (`Export (.md)`), and non-hijacking double-click /
  Enter open in History, multi-format draft export (`.md`, `.txt`, `.json`) on
  Home, recent-app quick-pick chips on Modes, and empty-state hints in
  Vocabulary and Snippets.
- **Build, release and CI tooling**: make `tools/build.ps1`,
  `tools/prepare-release.ps1` and `tools/installer/build-installer.ps1` honor
  `SONA_RUNTIME`, `NUGET_PACKAGES` and `PATH` `dotnet`, add
  `tools/resolve-sona-window.ps1` so Windows 11 text-input overlay windows never
  hijack UI/upgrade window discovery, and add `.github/workflows/ci.yml` plus
  `.github/dependabot.yml`.

## 0.6.2 - insert and send when the clipboard cannot be captured

- When clipboard capture fails before any write or paste, insert a bounded
  single-line draft directly as Unicode without changing the clipboard.
- Require full input acceptance and complete field readback before one Enter.
  Partial input, focus changes, held keys or cancellation withhold send and retry.
- Keep clipboard recovery off after any direct-input attempt so the earlier copy
  remains available. Long or multiline text retains the guarded paste path.
- Distinguish direct insertion, actual paste and clipboard capture failure codes
  in content-free diagnostics.

## 0.6.1 - ordinary Windows clipboard compatibility

- Fix 0.6.0 refusing copied text from WPF apps, including Sona's Copy draft.
  Exclude only Windows' DataObject/Ole Private Data transport bookkeeping from
  snapshots; preserve actual text, HTML and other supported payload formats.
- Use the sequence captured after delayed rendering for paste ownership, while
  recovery still checks for a newer owner copy before capture.
- Prepare all standard Windows text formats before staging them under the lock,
  so close-time synthesis cannot invalidate Sona's own staging sequence.
- Expose a content-free clipboard stage in delivery diagnostics.
- Add actual Windows/WPF clipboard regression coverage on the repository's
  disposable GitHub-hosted Windows runner, using synthetic content and fake keys.

## 0.6.0 - recording, delivery and recovery rework

- Separate hands-free Enter stopping from text-field capture, and recheck an
  initial same-window pane-to-editor focus race. Show draft-only capture early.
- Preserve the previous clipboard after attempted paste, including withheld
  Enter and uncertain readback. Use optional recovery only before a paste attempt;
  retry temporary restoration locks without overwriting a newer owner copy.
  Preserve browser/image formats and exclude temporary text from Windows
  clipboard history and cloud sync.
- Keep final microphone buffers and recover interrupted audio as a review-only
  draft. A healthy in-flight preview can complete without an avoidable reload.
- Support 32,000-character paste, history and saved-draft fields, retain explicit
  file-size limits, and keep older-binary rollback within its supported limits.
- Save recent history once after delivery and avoid unchanged saved-draft writes.
- Stage and verify private installations before activation, and recover aliases
  after caught publication failures so same-package retry remains safe.
- Find uploaded public preview installers during optional update checks.

## 0.5.8 - clean dictation paragraphs

- Clean joins sentence-by-sentence transcript and model lines into paragraphs,
  with sentence-boundary breaks for long prose. Existing lists, blank-line
  paragraphs, code blocks and exact snippets keep their structure.
- Clean and Notes honor English and French new-line/paragraph commands.
  Verbatim retains the original layout.
- Safe basic formatting also runs when model cleanup is rejected or over limit.
- Written numeric values and complete code blocks are protected during cleanup.

## 0.5.7 - finish hands-free dictation after returning to the composer

- Enter can reconfirm the original focused field after a switch during
  recording. Sona withholds output if the field differs or focus moves again.
- Delivery status records when Enter reconfirmed the original target.

## 0.5.6 - paste into deeply embedded editors

- Use a hosted editor's exact native window ancestry to avoid rejecting the
  foreground composer when the accessibility tree is deeply nested.
- Clarify the warning after a paste whose result could not be verified.
- Put the verified public installer and checksum links at the top of the
  README and spell out hold-to-talk review and manual send.

## 0.5.5 - tolerate temporary composer readback gaps

- Recheck a temporarily unavailable captured editor before staging the clipboard.
  After one paste, allow the original field to become readable within the
  existing verification budget. A different editable field or foreground window
  ends the attempt, and an interruption after paste withholds automatic Enter.
- Include capture rejection and gap information in text-free delivery status.

## 0.5.4 - safer paste verification and clearer recovery

- Verify a completed paste through the same field's document text when the
  value text is missing or unchanged. Require a complete change in a single
  representation and recheck that representation before Enter.
- Give manual paste guidance when no paste was requested. Show a check-first
  warning for unverified pastes even with clipboard recovery disabled.
- Keep the most recent delivery issue in text-free, in-memory agent status
  until another delivery issue or a restart.

## 0.5.3 - real model-loading information and always-resident models

- Loading feedback is now exact instead of generic. While a model really loads,
  Sona names the actual model ("Whisper Large v3 Turbo", "Spokenly Cleanup 1"),
  the actual stage ("Checking ... files" then "Loading ...") and the measured
  elapsed seconds, for example "Loading Whisper Large v3 Turbo · 2.8 s · Esc
  cancels". Warm runs show no preparation text at all. A completed cold load adds
  one measured note with its real duration.
- The engine loaders measure the real cold-load duration. Models and Text cleanup
  now show "Last load took X s" and, when Keep until quit is selected, "Keeps this
  model loaded until you quit Sona". The agent status exposes the measured
  `speechLastLoadSeconds` and `cleanupLastLoadSeconds` for diagnostics.
- Keep until quit now works for both workers. This pass sets the live profile to
  keep the speech model and the text-polish model resident, so dictation does not
  wait for a reload after an idle period; normal Quit still releases them.
- **Memory residency preference now saves during warm-up.** Choosing Keep until
  quit (or another idle time) in Dictation Models while a model is warming is no
  longer rejected: it saves, applies immediately and explains that the model stays
  loaded. Two maintained checks cover the warm-time save and its copy.
- New regressions: the model-loading fixture checks the exact copy, measurement
  formatting, no hint on warm runs and the recording-path hint, 40 checks total.

## 0.5.2 - recognizable background workers

- Windows Task Manager and Process Explorer now show **Sona Speech Engine** for the
  speech worker and **Sona Text Polish** for the optional local cleanup worker,
  instead of the upstream `whisper-server.exe` and `llama-server.exe` names (and
  **Sona Transcription** for the one-shot WAV worker). Sona launches byte-identical
  copies under those names; the hash-pinned originals stay in place and keep their
  integrity checks. Cleanup's copy lives outside the hash-verified runtime
  directory, and its working directory keeps the adjacent ggml/CUDA libraries on
  the loader path.
- Copies refresh automatically when an engine is updated, and a read-only or
  missing runtime falls back to the original binary rather than failing dictation.

## 0.5.1 - Discord deafened support

- Fix: dictation now starts when Discord is deafened. Discord already has the
  microphone off when you are deafened and refuses a separate mute command, so
  Sona now treats a deafened call as microphone protection and leaves your deafen
  choice untouched. Previously the protection preparation aborted the recording
  with "Discord did not acknowledge microphone protection."
- Harden the mute and deafen acknowledgements: if Discord replies with stale
  voice settings, Sona confirms the actual state and retries once before failing.
  Missing confirmation now explains the undeafen, reconnect and disable options.
- Never send an un-mute while your own deafen is active, so protection release
  cannot clear your deafen.
- New regressions cover the deafened path in Core and in the fake Discord
  transport fixture.

## 0.5.0 - per-app modes and first-run guidance

- Add ordered **per-app modes**. A captured app identity can select its own draft
  style and local cleanup tone. Matching uses process, friendly and executable
  identities only; unmatched apps use the default mode. Managed on Modes and
  saved with preferences. See docs/MODES.md.
- Add a first-run welcome card and a separate **local speech model needed**
  callout. The card links to model, settings and recording-display setup, reports
  the actual model state, and remembers dismissal. Record is disabled until a
  usable model exists.
- Add a live draft word count on Home.
- Move Esc cancellation onto its own listener thread so a busy WPF dispatcher
  cannot delay the low-level hook past the Windows hook timeout. Disarm clears
  the armed flag before unhooking, so an orphaned hook never suppresses Esc.
- A microphone that stalls while stopping now keeps the audio captured before
  the stall instead of throwing it away, and the result explains the incomplete
  stop. A failed optional live preview no longer discards recorded audio, and an
  unexpected stop-path fault resets the session instead of stranding it.
- Harden Quit: agent and Discord cleanup faults surface retry guidance instead of
  leaving the window disabled, and an unexpected quit fault keeps the app usable.
- Windows startup registration can only be written from an installed build, so a
  source build can no longer repoint the user's Run entry.
- Flush preferences, history and encrypted Discord setup to disk before atomic
  replacement (docs/VERIFICATION.md).
- Centralize the product version so the app, agent and MCP server report the same
  version.

## 0.4.11 - model loading feedback

- The recording pill distinguishes **Checking model**, **Loading model** and
  recognition or cleanup. Warm runs skip preparation feedback; live preview keeps
  the timer and Stop visible while explaining a model-loading wait.

## 0.4.10 - capture readiness and retained notices

- Guarded start retry when Windows reports a container before the editable field
  is ready. Compact centered draft notices distinguish copied, unconfirmed and
  confirmed pastes.

## 0.4.9 - Enter completion

- Enter reliably finishes an admitted recording even if the field identity
  changes, while destination, epoch and readback guards remain mandatory.
  Full-paste verification accepts overlapping complete insertions and withholds
  a misleading second-paste suggestion.

## 0.4.8 - responsiveness and delivery

- Earlier preparation feedback, narrower capsule with quick cleanup cycling,
  five-minute recording bound that retains a draft, queued Enter during
  processing, optional clipboard recovery and live-preview reuse only for
  unchanged audio.
## 0.4.7

- Discord mute and incoming-audio switches apply/save immediately and show their saved policy beside the controls. Advanced edits retain their separate Save action.
- Changing incoming silencing applies to active recordings; rollback preserves explicit pause and manual overrides without transient voice acquisition.
- Failed acquisition/restoration remains retryable, including manual overrides during awaited retries. Imported settings remain pending for review.
- Added isolated native switch/failure/persistence regressions to the maintained build checks. Real Discord call acceptance remains separate.

- Guard upgrades against losing session-only History. The explicit finite transfer preserves recent entries with History storage Off and retains recovery after an uncertain Quit.
- Keep isolated UI tests offscreen without activation; start updated apps minimized and retain the older hidden rollback route.

## 0.4.6 - full History action label

- Show Clear recent history in full, without an ellipsis or a changing count in
  the button. The exact count remains immediately below the controls and in the
  confirmation. Existing deletion and pause behavior is unchanged.

## 0.4.5 - History deletion and pause

- Re-enable Clear recent automatically when dictation returns to idle. The
  confirmation still removes only the previewed range/search records and keeps
  saved drafts plus the current editor.
- Add Delete draft to individual recent rows, alongside saved-draft deletion.
  Cleared current drafts do not silently reappear at the next dictation.
- Add persistent Pause history / Resume history on History. Pausing stops new
  session and saved automatic entries while dictation and explicit Save draft
  remain available. Resume never collects a paused recording that is still
  transcribing, or a draft made while paused.
- Keep unrelated unsaved settings and edits to another opened history draft.

[History controls and qualification](docs/HISTORY-CONTROLS.md).

## 0.4.4 - destination capture guidance

- Explain when Windows reports a selected suggestion or list item rather than
  the editable field. Offer Copy draft and manual paste without repeating the
  misleading request to reposition an already visible caret.
- Verify exact-window containment, current focused identity and focus epoch
  before classifying rejected controls as well as accepted fields.
- Report the last intentional capture as bounded, in-memory metadata through
  `status.destinationCapture`. Status reads do not inspect focus or export text.

An observed browser integration uses ARIA active descendants, so accessibility
focus can land on a suggestion while DOM input focus remains on Search. A
controller relationship alone cannot establish keyboard ownership. This version
keeps that case blocked; it does not repair automatic insertion through active
suggestions. Empty-field alternate paste was observed separately, without Enter.
[Audit and limits](docs/DAILY-USE-AUDIT.md).

## 0.4.3 — daily-use reliability

- Prove focused fields belong to the exact foreground window even when UIA is
  hosted by another process; keep separate provider and window identities.
  Accept writable-value comboboxes with the same focus and safety guards.
- Explain capture failures without logging field contents. Retained drafts stay
  available for an intentional retry.
- Include model/runtime integrity verification in the startup deadline and
  normalize access errors without changing owner cancellation.
- Continue Quit cleanup after completed preparation faults; pending operations
  retain bounded waits and retry guidance.
- Preserve history files damaged since startup, including invalid saved records.
- Reject agent settings patches while native settings have unsaved edits;
  expose `unsavedSettings` in status.

The owner-reported Homepage Search failure still needs exact-candidate acceptance.
The capture changes are independently tested compatibility repairs, not a proven
diagnosis. [Audit](docs/DAILY-USE-AUDIT.md).

## 0.4.2 — October 15, 2026

Source preview; no public binary release yet.

### Dictation and drafts

- Paste the completed draft once after recognition and optional cleanup.
- Opt-in physical Enter finishes hands-free recording and sends only after
  complete insertion readback in the original focused composer. Stop and ordinary
  hold/release do not submit; ambiguous readback withholds Enter.
- Save original, generated and edited draft text locally; reopen or export it.
- Approve short corrections as removable Vocabulary rules. No acoustic-model
  training or automatic inference of missing facts is performed.
- Group recent history by local day; filter and clear a confirmed date range
  without clearing explicitly saved drafts or the current editable draft.

### Interface

- Compact Whisper and Parakeet model families with a green selected-family marker.
- Seven settings sections, improved description spacing and round toggle thumbs.
- Microphone label aligned with its selector; compact Models footer hides empty
  feedback and keeps automatic scrolling only when the content overflows.
- Smaller translucent recording displays with bounded recent phrases, installed
  app icons and quiet unknown-focus states. The capsule retains a readable
  waveform and removes the Open draft button and provisional-text label.
- Recording indicator and neutral square Stop, integrated padded transcript inset,
  and a decibel waveform scale that preserves speech dynamics instead of
  saturating early. Verified with prerecorded speech through the real recognizer.
- More translucent recording surfaces independent of main-window Mica, with
  opaque text/controls and Windows transparency-off/high-contrast fallbacks.
- Softer original cues for opening, recording, draft readiness and explicit Enter,
  with a Sound effects setting. Sent feedback denotes input, not server delivery.
- One GitHub link in the sidebar.
- Clear Discord connection status and Connect/Disconnect controls, preserving
  credentials and restoring owned voice changes before disconnecting.

### Daily-use repair

- Installer and guarded upgrade launches now belong to the Windows desktop,
  so closing their launching terminal does not close Sona. Encrypted draft
  recovery and private transfer remain intact; speech-worker jobs are unchanged.

- Fixed Ctrl + Windows appearing to do nothing when Discord was closed and call
  protection was enabled: the protection preparation step had rejected recording
  before the capsule appeared. Closed desktop Discord now permits dictation;
  an open but unprotectable Discord connection still blocks protected recording.

### Qualification and limits

The owner confirmed Enter-to-send in Codex on build `aa8b429e480b`, source
`05f838c87641507d7eb7f81e755559de7bd3627f`. Synthetic and native isolated checks
cover insertion guards, clipboard/focus changes, drafts, history, settings, icons,
sounds and upgrade recovery. Other apps, accents and live calls need their own
acceptance. [Verification details](docs/PREVIEW-VALIDATION.md).

Spokenly Cleanup 1 remains the cleanup model after a bounded comparison with two
alternatives; this is not a universal best-model claim.
[Evaluation](docs/CLEANUP-MODEL-EVALUATION.md).
