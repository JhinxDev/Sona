# Changelog & Architecture Notes

## December 25 page check

An app can use one text box for all chats. The Claude app does, and it often switches
chats without a focus event, so `Insertion.Same` cannot tell them apart. Every dictation
that may be inserted or sent therefore compares the page as well.
[What the user sees](ENTER-DELIVERY.md#only-the-chat-where-you-started).

- `Sona.Core/FieldPlace.cs` turns the page addresses around a box into an HMAC code
  with a key that dies with the process. An address that ends in an ID is enough.
  Otherwise the title and the name of the box are part of the code, because an ID
  further ahead may name a workspace or an account. A bare start page, or a plain address
  without a title, gets a code of the address alone and is no proof (`IsProof`): another
  address still counts as another page, but chats that share it cannot be told apart. A
  page without a web address gives no code, and then delivery works as before. No page
  ever equals `FieldPlace.Unclear`.
- `Windows/FieldPlaceReader.cs` reads those addresses, selections, clicks and the times
  of the last key and the last command key from `Hotkeys`. A failed look is repeated once.
- A command key is any key that can open another chat or paste. Letters, digits, signs,
  Space, Backspace, Delete and the caret keys are none, unless Ctrl, Alt or Windows is
  down. Modifiers alone, an Enter that Sona keeps, Sona's own registered shortcuts and the
  keys that it presses itself do not count at all.
- `StartPage.cs` (part of `MainWindow`) looks at the page at 0, 500 and 1,000 ms while
  the owner speaks, off the UI thread. An app can still be opening the chat that was
  clicked just before, and that one counts. So after such a click, or any other in the
  meantime, it looks every 100 ms in the first half second. An app that needs longer than
  that for one answer gets no extra looks, so that a short dictation is not held up.
- After a click or command key during that time, only the page seen before it counts. The
  page is `Unclear` if there was none, or if the start was not calm and the page then
  still changes or the last look before the press is more than 200 ms old.
- A dictation that ends before its page is known waits for that, for one second at most.
  An app that has not answered by then may show any page, so its draft stays in Sona. If
  the looks so far found no page, nothing is left to wait for.
- A dictation that starts outside a text box compares only the outermost web page. On the
  window frame no page shows until the owner clicks into a box, so then the first page
  counts. If none shows in the first second, delivery works as in an app without a page.
- Windows tells about a click only when asked. The recording timer asks and keeps running
  until the draft is delivered, so a click during the transcription is old by then. A
  button that is still down belongs to the same click.
- `PasteAsync` and `InsertAsync` take the check as `samePage`. It runs before the
  clipboard is staged, right before the paste and before a requested Enter. A click,
  command key or change of focus in the last half second first gets time to open another
  chat. A new one stops the attempt, and so does pressing on for a whole second. Plain
  typing neither delays nor stops it. After the paste, a click or command key keeps Enter
  back.
- `Hotkeys.OwnKey` marks every key that Sona sends, so the listener does not take them for
  the owner's. Some programs turn keys into other ones and drop the mark. So the time of
  the last command key is read again right after the paste.
- `copiedAt` tells when the draft also went to the clipboard because every draft does. A
  command key after that may be a paste by hand, so nothing goes in (`MaybePasted`), and
  such a draft does not wait either.
- Reconfirming the same field after a detour compares the page too.

## December 25 waiting drafts

The optional `InsertOnReturn` setting lets a finished draft wait for the text box
where the dictation started.
[What the user sees](ENTER-DELIVERY.md#a-draft-that-waits-for-its-text-box).

- `Sona.Core/ReturnWait.cs` decides when a look is allowed: window open and in front,
  focus settled for 600 ms, no key or click for one second, at most three minutes and
  three refused attempts. It reads no clock and no window, so tests cover it fully.
- `InsertOnReturn.cs` (part of `MainWindow`) owns the waiting draft. A 50 ms timer
  reads cheap window states. The look at the box runs off the UI thread. It requires
  `SameFieldIdentity`, the same `FieldPlace`, no selection and an unchanged focus epoch.
  Without a certain page there is no proof, so such a draft does not wait.
- An app can go to another page by itself. A new chat gets its own address, or a chat
  clicked before the start opens late. Nobody comes back to the old page, so no draft may
  wait for it. Only the time tells whether it was the app or the owner. So while a draft
  may wait, `WatchStartPage` looks about once a second until the draft is ready. If the
  page changed and nothing was clicked or pressed since the start page was last seen, it
  was the app. A click or key that opened nothing within a second is no reason for a later
  change. `PageChangedByItself` asks the same once more when the draft is ready.
- `LastRefusedBeforeInput` marks refusals where nothing was sent, because only those
  may be tried again without risking a duplicate. `LastClipboardRestored` tells Sona's
  own clipboard changes from a copy by the owner.
- Another recording sets the waiting draft aside. If that recording is cancelled, fails
  or brings no text, the draft goes on waiting. Only a finished dictation replaces it,
  or words of a cancelled one that stay on Home. Then Sona says so. With history paused
  and the recovery copy off, nothing else holds the earlier draft.

`--insert-on-return-fixture <fresh directory>` runs the whole flow with a pretend
microphone, speech engine, clipboard, window and page. `--return-reader-checks` runs
the real readers against real controls in a window that is never shown. Neither needs
an installed model, so both run in CI too.

## November 24 overhaul, 0.7.0

Sona 0.7.0 completes a full reliability, security, performance, UX, and CI
overhaul while preserving single-writer profile ownership and existing safety
guarantees:

- **Clipboard ownership and diagnostics**: `OwnedClipboard` captures portable
  non-control `HGLOBAL`-backed registered formats within 64 MiB while explicitly
  blocking unsafe OLE/COM/object/pointer/GDI/metafile and serialized `.NET`/`WPF`
  formats (`System.*`, `Windows.*`, `Microsoft.VisualStudio.*`). `ClipboardRecovery`
  returns cleanly on `CaptureFailed`, and `DeliveryDiagnostics` records any
  content-free rejected format label in `ClipboardUnsupportedFormat`.
- **Concurrency, worker integrity, and warm-up**: `LiveTranscription` synchronizes
  in-flight cancellation (`liveInferenceGate`), `EscapeGuard` dispatches `cancelImmediately`
  via `ThreadPool` off the `WH_KEYBOARD_LL` hook thread, `Recorder` zeroes
  temporary WAV arrays in `finally`, `WhisperAssets` verifies both CPU and CUDA
  `whisper-server.exe` hashes against pinned manifests, `WorkerBranding` maps
  `nemo-speech.exe` to `Sona Speech Engine.exe` with reparse-point and SHA-256
  validation, `WarmAllSelectedAsync` warms speech and cleanup workers in
  parallel, `AgentServer` serves four concurrent pipe instances, and `Mcp.cs`
  reaches 27/27 `settings.patch` schema parity with `AgentSettings`.
- **Event-driven UI and new capabilities**: `Preferences.Clone()` and
  `GeneralSettingsEqual()` replace JSON cloning/polling (`settingsActionTimer`
  removed), `DiagnosticsUi` surfaces content-free health telemetry, `MicTestUi`
  provides an opt-in auto-stopping 30-second microphone level test, `HistoryPage`
  adds per-row `Copy`, double-click/`Enter` opening, search clear (`×`), and
  Markdown export, `DraftReview` exports `.md`/`.txt`/`.json`, and `AppModesUi`
  tracks up to eight recent foreground apps as quick-pick chips.

## November 13 reliability rework, 0.6.0

RecordingWindow owns the stop gesture independently of DraftTarget, which owns
output permission. Both bind an exact HWND and process. Initial pane readiness
can settle one observed focus transition inside its proven window, and more while
nothing is clicked or pressed ([details](CAPTURE-READINESS.md#an-app-that-wakes-up-while-sona-looks-091)); an existing
editable identity is never rebased by readiness. No field is invented at Stop.

Recorder keeps final device buffers through the stop acknowledgement. Faults
and timeouts return useful PCM with interruption flags; the app retains the
result without output. Live polling and its current inference have separate
cancellation: Stop drains a healthy request for at most four seconds, then
cancels a stall before final recognition. Exact final byte count and session
identity are required for preview reuse. Cancel and Quit still cancel inference.

History updates in memory before delivery and persists once afterward. Saved
drafts are written only when changed. Shared DraftLimits permits 32,000 characters
per field; serialized history stays below 16 MiB and failed writes preserve the
previous file. Draft recovery accepts the same text bound. The updater keeps a
6,000-character limit when the old binary predates 0.6.0 so rollback can restore
that binary's supported draft size.

Completed paste restores prior clipboard contents after every attempted paste,
regardless of send verification. Only a refusal before a paste can retain an
opted-in recovery copy. New clipboard ownership always wins. Clipboard locks
receive two bounded restoration retries and expose a failure flag if unresolved.

Private installation verifies a GUID-named sibling directory and receipt before
a same-volume rename. Existing mismatched version folders remain refused. The
current junction changes before the shortcut, with old-junction rollback on a
caught alias failure. Separate alias writes are not a single atomic operation;
an abrupt termination may require a safe same-package retry.

Preview update discovery uses the bounded public release list and requires an
uploaded installer with the exact Sona download URL. Stable versions exclude
previews. No authenticated request, download or automatic installation is added.

# Local dictation implementation gates

Reliability repairs and acceptance limits: [DAILY-USE-AUDIT.md](DAILY-USE-AUDIT.md). Current draft, insertion and history behavior: [PERSONALIZATION.md](PERSONALIZATION.md). Earlier daily-use repair and live-draft behavior: [DAILY-USE.md](DAILY-USE.md).

The primary owner integrates the app changes and a scoped independent review. Existing owners retain standalone Hush, media, shared catalogs and Vault Git control.

1. Build `Sona.Core` for text transformation, original preservation and a single session state machine. Run the executable regression harness in `tests/Sona.Tests`.
2. Build `Sona.App` for native recording, nonactivating overlay, shortcut registration, reference-based sidebar/settings/history UI, safe focus-bound insertion and bounded worker lifecycle. Keep all runtime/download/build output outside the synced Vault.
3. Qualify the frozen CPU and explicitly installed CUDA engine/model candidates. Use `tools/benchmark.py` with a caller-owned synthetic/licensed corpus. Record hashes, WER limitations, latency, peak worker RAM and process exit. Rerun only affected cases or missing proof.
4. Use the task-owned native UI for saved settings/readback, narrow layout, cancellation and clean quit. Add test lifecycle bounds so verification never leaves a worker or hidden test window.
5. Prepare a safe owner-triggered insertion/voice exercise in an empty Codex draft. Verify opt-in clipboard backup or preservation when disabled, focus drift, no duplicate text, no submission without explicit opt-in Enter intent, and call-protection restoration. No background microphone test is permitted.
6. Freeze the candidate, obtain one integrated correctness/security review, fix actual findings, audit dependencies, install the exact private candidate and compare artifact/source identities. Startup remains opt in.
7. Keep reviewed source history, compare local/remote heads, update `Projects/local-dictation/current-state.json`, generate/validate projections, and coordinate the shared documentation packet through Tool Shed. Report any actual enforcement blocker.

The current source candidate identity is Sona 0.7.0; source projects and namespaces use Sona. Existing private profiles and single-instance signals have narrow compatibility handling. Ordinary private installation follows qualified source/package identity and a current-user encrypted pre-quit draft checkpoint with verified recovery.

0.5.0 adds native per-app modes (ordered app identity to draft style and cleanup
tone rules applied only to the captured session) and first-run Home guidance with
a dismissible welcome card and a model setup callout. Both are native UI settings;
the bounded CLI/MCP patch surface is unchanged. Word count uses shared Core logic.
The reliability wave moves Esc to its own listener thread, keeps audio captured
before a stalled microphone stop, tolerates a failed optional live preview, resets
a stranded session after an unexpected stop fault, guards Quit finalizers, limits
startup Run registration to installed builds and flushes atomic local state writes.
The consolidated gate runs the two new isolated native fixtures
(`--professional-polish-fixture`, `--professional-polish-setup-fixture`).

Parakeet qualification uses `Sona.WindowsTests --speech-fixture <corpus> <fresh
JSON> <pinned CUDA ZIP> <pinned CPU ZIP>` and `--speech-memory-fixture <fresh JSON>`.
The licensed corpus stays outside Git. The fixture retains completed short-clip
measurements when only the lifecycle harness changes; it never opens a microphone.
`tools/models-ui-smoke.ps1` checks provider/license/status and real model actions
at normal and compact sizes. See PARAKEET.md for pins, native compatibility
source, the long-recording repair and the existing Whisper mixed-language limit.

Clean layout is shared by basic formatting and accepted local cleanup. Rejected
or oversized model input also returns the safe basic draft, with the original
retained separately. DictationLayout folds prose lines, preserves structural
lines and inserts word-bounded sentence breaks for long prose. Literal masks
protect code blocks and numeric values before model inference.

Optional cleanup uses shared Core preservation rules and processing orchestration,
one contained llama.cpp worker, pinned separately downloaded assets, and the same
validated Settings/CLI/MCP layer. Qualification runs `--cleanup-fixture <fresh JSON>`
from the Windows test executable against caller-provisioned verified runtimes.
`tools/cleanup-ui-smoke.ps1` checks affected native controls at normal and compact
sizes; `tools/agent-smoke.ps1` checks the live CLI/MCP tool and settings contract. Reuse
unchanged speech, theme and update-recovery evidence rather than repeating it.

`tools/theme-persistence-smoke.ps1` owns immediate appearance saves, relaunch,
failed general/theme-save recovery, and preservation of unrelated unsaved form
values. It uses a separate profile and disables microphone/startup control.

Remaining strategic boundaries are optional cloud authentication/spend and owner live microphone/real-call/creative acceptance. A build or synthetic replay is not completion of those gates.


## Live upgrade delivery rule

The owner's October 16 standing instruction requires qualified new app versions
and functional updates to reach the installed, currently running app. Routine
private live upgrades do not need renewed permission. Complete the guarded
`tools/upgrade.ps1` path: preserve a current-user encrypted recovery checkpoint,
quit normally when safe, launch through the Explorer-owned desktop bootstrap,
and read back the live version/build and exact EXE, package hashes, draft,
original and settings. Keep recovery until that readback succeeds.

Before normal Quit, the upgrader now performs the launcher's read-only desktop
profile preflight. If the caller can see retained Discord setup but Explorer
cannot, it stops while the current app is still running. Resolve the verified
profile split with the no-overwrite encrypted recovery procedure in
[Discord setup](DISCORD-SETUP.md#retained-setup-missing-after-a-desktop-handoff).
Terminal-side file existence alone does not prove desktop profile visibility.

The upgrader works while Sona is closed to the tray, and it never brings Sona to
the front. It shows a hidden window minimized for as long as it needs to read it.
The new version then goes back to the tray, and so does the old one if the upgrade
stops before Quit. If it stops, a window the owner opened in the meantime stays open.
`tools/quiet-sona-window.ps1` owns this. Two things would activate the window:

- WPF does so when a page is chosen. A Windows style prevents that while a tool works.
- The `System.Windows.Automation` classes put the focus on a control before they use
  it. They have no switch for that, so tools only read with them. `Use-SonaControl`
  goes through `IUIAutomation2` with `AutoSetFocus` off.

Session-only History must also survive the restart. The upgrader refuses normal
Quit when recent entries exist with History storage Off unless the operator uses
`-PreserveSessionHistory`. The finite transfer requires clean, unpaused preferences,
unfiltered All recent history and no preexisting history.json. It uses the native
save path to stage the complete recent list, verifies current-user DPAPI recovery,
and immediately restores storage Off with byte-identical preferences. Before Quit
it rechecks counts and native serialization; changed content aborts the upgrade.
After the new session loads every row, it removes only its exact-owned staging
file and recovery. Failures strictly before Quit clean up while the original
session remains alive. Once Quit may be in flight, recovery stays available until
the running version has every entry.

The owner can start a dictation at any moment of this. While storage is On, the tool
waits up to 15 minutes for Sona to be idle, reopens a closed window and turns storage
Off again. After Quit, a dictation in the new version stops the checks, not the app,
and the readable History copy is removed as soon as Sona is idle. If something is
left behind, the message names it instead of calling the session preserved.
`tools/session-history-transfer-checks.ps1` covers this with a pretend Sona. Run the
upgrade without a time limit: a tool that is cut off cannot clean up.

The session transfer must run in the actual desktop profile context, not an MSIX
redirected alias. Existing retained history, explicit pause, pending edits or
changed files stop this finite route rather than overwriting owner state.
The native retention helper waits for both pending edits and the checkbox to settle.
A matching Off checkbox is not proof of a saved Off value; reverting a pending On
edit to its already-saved Off value needs no additional Save. Both interrupted-save
cases are covered by the maintained offscreen session-upgrade fixture.

Immediately after its own native Save, the helper uses a separate bounded wait
for model warming to finish: idle, no pending edit and the expected checkbox must
all be observed. It still refuses recording, owned voice changes or unavailable
status. Ordinary preflight and independent session checks retain strict busy refusal.
This distinction is covered by `tools/session-readiness-checks.ps1` with fake
status replies and no owner process.
Run the next rehearsal before every live upgrade, from the installed package to the new
one (`-NextPackageDirectory`) and back. It is the only check that reads the real History
page of both versions.
`tools/session-history-upgrade-checks.ps1 -PackageDirectory <qualified-package>
-OutputRoot <fresh-sona-upgrade-rehearsal-guid>` covers success; `-FailurePoint
AfterStage`, `HistoryChanged`, `QuitInFlight`, `DictationWhileSaving`,
`DictationInNewVersion`, and `-WithoutTransfer` cover the
failure boundaries. `-ClosedToTray` runs any of them with Sona closed to the tray.
Each run uses its own marked profile and disables microphone and Discord. Test UI
windows start offscreen, and the checks fail if one ever comes to the front.

The exact candidate just launched by the guarded updater now has a separate
read-only startup wait. It rechecks PID, executable path and process start time
before and after each status poll, requires the receipt version and readable
preferences, and permits temporary busy model warming. A prior Loaded profile must
remain Loaded; a prior Missing profile may remain Missing or become Loaded after
its first Save. Unavailable preferences always refuse. Recording, owned voice
changes, pending edits, explicit History pause or identity drift refuse safely.
No setting or input changes occur during this wait. It does not relax ordinary
preflight, native-Save or final transfer checks.

The wait allows at most 1,800 polls and uses a three-minute soft readiness deadline. It
was 30 seconds until the live upgrade to 0.9.1, when a game was running and loading both
models took about 50 seconds. The new version ran and nothing was lost, but the tool
stopped before it compared the draft and closed Sona back to the tray.
The deadline is checked around synchronous status polls; each of the two local
CLI calls has its own 16-second cancellation limit, so an in-flight poll can
extend return beyond three minutes. A late ready reply is rejected. This is not a
hard three-minute completion bound. `tools/owned-startup-checks.ps1` covers 24 synthetic
cases, alongside 15 existing ordinary/native-Save checks. The offscreen 18-check
upgrade rehearsal passed with the actual package version preserved in synthetic
receipts. This tool-only repair reuses accepted app binaries without another
production restart.

Candidate activation uses the protected launcher's `-Minimized` mode. Recovery
of an older binary uses its existing `-Hidden` mode, so rollback does not require
new command-line support from that older app. Ordinary direct launch is unchanged.

The same script goes back to an older package and keeps the draft, History and
settings. An older version drops settings it does not know as soon as it saves. So
the next upgrade after a way back can stop once before Quit because the preferences
changed. Nothing is lost: run it again, then turn the newer setting on again.

Documentation-only commits do not trigger app activation. Separately qualified
launcher/tooling changes can reuse the accepted app binaries without rebuilding
them; retain their tooling checks and the current live identity.

Busy recording, owned voice changes and unsaved edits must be preserved until
activation is safe. Record any pending live step honestly. Source-only changes
and `-NextLaunch` staging remain incomplete delivery; staging is an interim or
explicitly requested mode, followed by the guarded live upgrade when safe.

## Stage an already-qualified package for the next launch

`tools/install.ps1 -PackageDirectory <verified-package> -NextLaunch` copies and
hash-verifies a separate version directory, then updates the owned Start Menu
shortcut and current junction. It never quits or launches Sona, reads a live
draft, or changes the profile. The running executable must match its installation
receipt; the destination cannot be a running version directory. `-Launch` and
`-NextLaunch` are mutually exclusive. The ordinary installer still refuses a
running instance without this explicit mode.

The running copy remains the current session until a normal Quit; `-NextLaunch`
alone never replaces it.
Opening Sona again while it is running still signals that existing instance.
Startup registration is not changed; this operation controls Start Menu and the
current-path launcher, not an independently pinned old executable or Run entry.
The isolated upgrade rehearsal covers staging, unchanged live synthetic drafts,
invalid combinations, running-directory rejection and existing upgrade recovery
(18 checks). No production restart is part of that rehearsal.

## Desktop-owned installation and upgrade launches

`install.ps1 -Launch` and both the candidate and recovery launches in
`upgrade.ps1` now use `start-sona.ps1`. It delegates a hidden bootstrap to the
actual Explorer desktop through `start-desktop-app.ps1`. Starting a fresh
`Shell.Application` object alone or using `Start-Process` does not establish
independence from an agent terminal's Windows cleanup job.

The bootstrap receives only a short-lived, current-user DPAPI request path on
its command line. It validates the installed target, atomically claims the
request, reads the existing encrypted draft checkpoint and passes its contents
through `SONA_DRAFT_TRANSFER` in the child's private environment. Supported
profile/runtime overrides are transferred explicitly. No draft enters command
arguments, logs or a plaintext handoff file. The updater still verifies the live
draft before removing its own recovery checkpoint. Failed or uncertain launches
retain recovery; an ambiguous acknowledgement never triggers a second launch.
Expired and consumed requests cannot launch another instance. An interactive
Explorer desktop is required; there is no terminal-child fallback.

This changes installation tooling, not Sona's speech-worker containment. The
app still owns its worker jobs and releases them on exit. Existing app packages
can use the repaired scripts; no new app build or user restart is required to
install this tooling repair. `-NextLaunch` remains non-launching.

The Windows implementation follows the actual-desktop dispatch pattern described
by [Microsoft](https://devblogs.microsoft.com/oldnewthing/20131118-00/?p=2643).
A bounded native regression launches isolated Sona instances, closes the launcher's
kill-on-close job and verifies the direct control dies while the desktop-launched
instance survives, restores its synthetic draft and then quits normally:

```powershell
.\tools\desktop-launch-rehearsal.ps1 -PackageDirectory <verified-package> `
  -OutputRoot <fresh-path-ending-in-sona-upgrade-rehearsal-and-32-hex-digits> `
  -TestExecutable .\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe
```

The 13 checks include private transfer, request cleanup/expiry/replay rejection,
and preservation of the running owner instance and preferences. The existing
18-check `upgrade-rehearsal.ps1` separately exercises installer failure, fallback,
retry and draft/original restoration. Neither test closes the owner's app or opens
a microphone. These reproduce a launch-lifetime risk; they do not establish the
historical cause of any particular Codex shutdown incident.

## Physical recovery paths and verified live 0.4.4

The first qualified upgrade quit the old process, PID `52924`, normally, but
Explorer never claimed its launch request. `GetFinalPathNameByHandle` showed that
`%LOCALAPPDATA%/Sona/recovery` was virtualized into the Codex MSIX
package's `LocalCache/Local/Sona/recovery`. Explorer reported `DirectoryNotFound`
for the literal requested path. This was a cross-process path-identity failure;
the evidence did not indicate an ACL or DPAPI policy failure.

Checkpoint and launch-request handoffs must use canonical physical file paths
resolved from open file handles before passing them to Explorer. A fresh request
using the physical path and the same canonical desktop bootstrap restored Sona;
there was no terminal-child fallback. Tooling regression results are separate
from this verified live recovery.

The maintained `tools/launch-path-checks.ps1` regression first reproduced two
baseline failures: Explorer could not see the logical virtual path or read its
bytes. Eight checks then passed using the production
`tools/resolve-physical-file.ps1` resolver. `tools/start-sona.ps1` resolves the
existing recovery file before embedding its path and the actual request file
before desktop handoff. This regression used no app, profile, microphone or
input. The same eight checks also passed under Windows PowerShell 5.1, including
the actual handle-based resolver and independent Explorer byte match.
A narrow independent review found no actionable issue; DPAPI, atomic claim,
expiry and ambiguous-launch guards remain intact.
October 16 live readback at 16:26 Toronto verified Sona `0.4.4`, build
`0257d73b4eed`, PID `42712`,
at `%LOCALAPPDATA%/Programs/Sona/0.4.4-468a17fa/Sona.exe`. All 36
installed files matched their receipt hashes; draft and original hashes matched
the encrypted checkpoint after restoration,
and the preferences file was unchanged. See [live validation](PREVIEW-VALIDATION.md#october-16-live-delivery-and-recovery-044).
No microphone, global input or submission was used. This recovery supplies no
new physical-key evidence. Homepage Search automatic insertion with active
suggestions remains unresolved.

## Capture observations and browser suggestions, 0.4.4

Capture inspects a single focused element, proves exact HWND ancestry and then
rechecks foreground HWND/owner, focused provider/runtime identity and focus epoch.
Rejected controls undergo the same scope checks before receiving a specific
reason. A ListItem returns `SuggestionFocused` with copy/paste guidance; it never
becomes a destination. In particular, ARIA `aria-activedescendant` can move the
accessible focus while DOM keyboard focus stays on a combobox. A `ControllerFor`
relationship does not independently prove the editable input still owns typing.

The three intentional admission paths retain a `CaptureObservation` in memory.
Agent status returns that existing snapshot without invoking UIA. It exports
bounded classification and identity metadata, not text, labels, titles, raw
runtime IDs or transcripts. Routine insertion safety rechecks do not replace the
original attempt. No history or file is written. The passive test diagnostic can
record these observations only when explicitly run, with a 20-second bound and
optional exact HWND filter. The current API still cannot start a recording,
capture a new destination, export transcripts or submit a message.

The new-session History completion opts into a bounded read-only status-availability
retry. Known recording/busy state or owned voice changes still refuses immediately;
ordinary transfer checks never wait. `tools/session-readiness-checks.ps1` covers
ready, transient, exhausted, busy, owned-voice and default nonretry cases.

## Windows installer distribution, 0.5.3

The per-user installer is a distribution wrapper around an accepted app build; it
does not change the app, its source, or the live-upgrade contract above. Build it
with `tools/installer/build-installer.ps1` (append `-Rehearsal` to install a
throwaway copy, verify it and uninstall it before producing the real artifact).
The payload is a self-contained `win-x64` publish of `Sona.App` plus
`Sona.Agent` in the same folder, so installed users need no separate .NET
runtime. The pinned Whisper CPU engine from whisper.cpp `b5454` is downloaded by
the build, verified against every file hash in `tools/runtime-manifest.json`, and
installed to `%LOCALAPPDATA%\Sona\runtime\whisper\Release` only when the optional
engine task is selected. Model weights are intentionally not bundled; Sona's
existing in-app model download keeps the app's asset and license boundaries.

The installer is Inno Setup 7 (`installer/Sona.iss`), per-user
(`PrivilegesRequired=lowest`) with no elevation. It writes
`installation.json` with the exact executable `Path` and lowercase `SHA256` that
`Windows/Startup.cs` already requires for owned startup registration. This is what
keeps an installed build eligible for the in-app startup toggle. The receipt also
carries the app version and source head; it is not a package receipt and is not
used by the guarded live-upgrade tooling.

Setup and Uninstall check the app's single-instance mutex (`AppMutex`) and ask
for a running Sona to be quit; a silent run with suppressed messages stops
instead. The guarded script upgrade quits Sona itself and does not use Setup.

Uninstall removes the app, its shortcuts, its uninstall registration,
`installation.json`, the `Sona` startup entry when it starts the uninstalled
copy, and the
engine files the installer placed under the runtime root. It preserves the user
profile, drafts, history and downloaded model weights under
`%LOCALAPPDATA%\Sona` (or a legacy `%LOCALAPPDATA%\Murmur` profile). A newer
installer upgrades in place; Sona itself does not auto-install updates. CUDA
remains a separate developer setup step. The installer is unsigned in the current
preview: code signing and a hosted binary release are separate actions that need
explicit authorization. The rehearsal uses an isolated app id, install folder and
`SONA_DATA` profile, verifies receipt/files/engine pinning/app and CLI start and
silent uninstall, and never touches the owner installation.
