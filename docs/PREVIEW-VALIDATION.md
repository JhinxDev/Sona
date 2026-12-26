## December 25 first dictation after a pause, 0.9.1

The first three real dictations with 0.9.0 were made in the Claude desktop app. Only the
outcomes were read, never the text. The first one stayed in Sona and asked for Ctrl+V.
The second waited and went in when the owner came back to the box. The third went in
directly. 0.8.3 had kept a dictation back the same way an hour and a half earlier.
[What happened and what changed](CAPTURE-READINESS.md#an-app-that-wakes-up-while-sona-looks-091).

| Check | Result |
| --- | --- |
| `--capture-readiness-fixture`: both real cases and the rules around them, with pretend looks | 104 checks passed |
| `--insert-on-return-fixture`: the same up to the end of a dictation, with and without Enter, with and without a page address | 831 checks passed |

An independent review of the first version of this fix found two ways into a wrong chat or
box: a click while Sona looked, and another box at the end of the dictation. An automated
review found a third, older one: a document that shows up after a click. All three are
closed, and the new checks fail without the corrections. The fix was not tried by voice
before the release.

## December 25 page check and waiting drafts, 0.9.0

Nobody had tried these changes by voice before the release. The first real check is the
owner's normal use of 0.9.0. The steps in
[the owner test](../tools/owner-test.md#short-check-of-the-right-chat) are optional.

What the Claude desktop app does was observed for about an hour of the owner's normal
use. A read-only probe noted control identities, focus and page addresses, never text:

- All chats share one text box. Only the page address differs. The app often opens
  another chat without any focus event, about 0.2 to 0.3 seconds after the click.
- A new chat gets its own address by itself, a few seconds after the first message.
- Another window in front and back again: the chat box keeps its identity and page.
- Settings open in the same window and add `#settings/` to the page address. After
  closing them, the focus is on the account button. The chat box is the same one.
- Reading the page once took 11 to 14 ms in the middle and about 17 ms at most in nine
  of ten cases. A dictation reads it twice at the end, and three times with Enter. Only
  with the waiting option on does it also read it about once a second.
- A browser window that nobody can see keeps its old page address. In a real Chrome 150 it
  was current again within 30 ms after the window came back, in 24 of 24 tries. Sona waits
  500 ms after such a change of focus.

Released versions up to 0.8.3 compare the text box but not the page. That a draft could
land in another chat follows from these observations and the code. It was not reproduced
with a live dictation. Discord and Edge were only checked for a readable page address.
Whether Discord keeps its text box after its settings close is not known.

| Check | Result |
| --- | --- |
| `--insert-on-return-fixture`: the whole flow with pretend microphone, clipboard and windows, with the waiting option on and off | 807 checks passed, also with three runs sharing one processor core |
| `--return-reader-checks`: the real readers with a window that is never shown, pretend mouse buttons and keys handed over directly | 38 checks passed |
| Core timing, page and settings rules | Part of the 516 passing Core checks |
| Random clicks, keys, chat changes, focus moves, copies, slow and missing answers, bare start pages and pages that change by themselves, outside the repository | 44,697 dictations. Apart from the documented limits, none in a wrong chat, twice, lost or sent by mistake |
| The same pretend dictations in 0.8.3 and in this version, outside the repository | Of 1,400 that started in a text box of an app with an address for each chat, 0.8.3 inserted 159 and sent 237 in a wrong chat. This version did neither. In 850 others, where the documented limits can apply, wrong chats went from 108 to 53 |
| Reading the page, the selection and a draft pasted by hand in a real Chrome 150 on a hidden desktop, outside the repository | 28 checks passed |
| 176 rules broken one at a time in a copy | Every one was noticed by a test in this repository |
| `tools/agent-smoke.ps1`: the real CLI and MCP server with an isolated copy of the app | 22 checks passed |
| `tools/build.ps1` | Passed without warnings |

These checks sent no real keys, opened no microphone and touched no clipboard. They do
not prove a physical dictation into the Claude app. Only such a dictation shows that
Windows reports a real click, that Sona tells its own Ctrl+V from yours before it presses
Enter, and that the box in front in another program is read.

## November 13 successful owner 0.6.2 test

The owner reported that 0.6.2 worked in Codex and repeated the test. Read-only
status at 2026-11-13T21:59:23.6815493-05:00 recorded `Sent`, complete value readback,
unchanged field/focus, accepted Enter and `clipboardStatus=Restored`, with no
clipboard recovery or restoration failure. This and the earlier 21:58:47 successful delivery used
`ClipboardPaste`; the Unicode fallback was not exercised. Repeated-use reliability
and an owner Ctrl+V check of the earlier clipboard remain open.

## November 13 physical 0.6.1 failure and 0.6.2 correction

The owner tested installed 0.6.1 in Codex and again received a retained draft.
Content-free diagnostics showed accepted Enter, a stable editable target and
`CaptureFailed` before any paste request. Copy draft subsequently replaced the
original clipboard, so its payload and exact capture-failure cause are unknown.
A read-only capture of the later ordinary-text clipboard succeeded; this does
not establish what failed during the recording. Prior hosted native results
remain valid for their fixtures and do not establish physical Codex acceptance.

0.6.2 adds direct Unicode insertion only after capture fails before clipboard
mutation. Bounded single-line text, full accepted input count, exact target/epoch,
released keys and complete readback guard one Enter. Every direct-input attempt
suppresses automatic clipboard recovery and retries. Pure transport fixtures use
fake fields and keys; no unattended real microphone or message submission occurs.
Live installation identity and owner physical acceptance are separate evidence.

## November 13 owner-found clipboard regression, 0.6.1

The owner's first 0.6.0 hands-free Codex attempt accepted Enter and retained an
exact stable editable field, but refused before any paste gesture or clipboard
recovery. Read-only format inspection after Copy draft found ordinary WPF
DataObject/Ole Private Data bookkeeping beside Unicode/text/locale payloads.
The strict 0.6.0 snapshot policy rejected that bookkeeping. A maintained regression
reproduced the rejection; 0.6.1 excludes only those two transport records and
preserves supported content formats. Unknown real OLE payloads still refuse.

The real Windows regression also exposed sequence changes on CloseClipboard:
the staging generation advanced from13 to16 while the owner window stayed the
same, then remained16 through WPF text readback. Requesting conversions before
close was unavailable and rolled back safely. Sona now prepares Unicode, locale,
ANSI and OEM representations before staging them together under the original
lock. Strict sequence comparisons remain; no post-close counter is blindly adopted.

The `--native-clipboard-hosted-checks` fixture runs only on the repository's
disposable GitHub-hosted Windows VM. It verifies the hosted environment before
WPF/clipboard access and exercises synthetic text, HTML, bitmap pixels and full
paste transactions with fake keys. No owner's clipboard, microphone or chat is
involved. Do not manufacture hosted environment flags or invoke this mode locally.
These flags prevent accidental use; they are not a security boundary.

The separate local private-station fixture remains fail-closed. Local station
creation was unavailable, and hosted station/STA initialization also refused
before any clipboard write. The hosted VM itself supplies the isolation used for
native qualification. Simulated checks alone do not qualify this clipboard change.

## November 13 recording and delivery rework, 0.6.0

The initial failure was reproduced with a noneditable Codex-style pane whose
focus changed while the foreground window remained stable. The fixture proves
that Enter can stop hands-free recording even without a captured field, while
paste and send remain restricted to the exact verified composer. It also tests
different windows/owners, clipboard preservation when sending is withheld,
interrupted microphones and the order of history persistence after delivery.

Qualification includes 446 Core checks, 60 Windows lifecycle checks,
capture-readiness 65, Enter delivery 95, responsiveness 56, live preview 33,
history controls 24 each with retention on and off, model loading 40 and native
layout 18. The consolidated gate and affected follow-up checks cover the
clipboard ownership 48, completed-paste 40, per-app delivery 22 and saved-draft
reopen 9 checks, alongside the
remaining capture, protection, startup, update and presentation paths. Release
builds have zero warnings/errors and the dependency audit found no known
vulnerable packages in the configured feed.

Clipboard ownership checks use a fake native boundary; they never read or write
the user's clipboard. They exercise format preservation, copies made while a
write is waiting, rollback after partial staging, partial restoration, resource
ownership and bounded refusals. The 17 installer staging checks use a separate
rehearsal root and leave the installed app/profile untouched.

These are source and isolated fixture qualifications. Live version/hash and
data-preservation checks, installer rehearsal and public-download verification
are recorded separately in the release receipt. Real microphone use and
hands-free Enter in the owner's Codex composer remain an owner-started check.

## November 10 clean prose layout, 0.5.8

The local cleanup model reproduced the reported sentence-per-line output on
synthetic print/measurement dictation. The shared final formatter now joins
those lines into prose, preserves intentional paragraphs/lists/code, and groups
long prose at sentence boundaries. Over-limit or rejected model output uses
safe basic formatting. Numeric values and complete code blocks are protected.

Qualification passed 440 Core checks, the complete build/native gate with zero
warnings/errors and no vulnerable packages, and 55 actual-runtime cleanup checks.
Five new GPU cases covered English prose, rambling print/measurement speech,
numbered steps, French prose and literal code. All five model results were
accepted. The measurements 15, 20 and 19.41 survived exactly. The existing long
Enter fixture now compares the full wording while allowing paragraph breaks.
The initial failing regression and before/after synthetic model results are
retained in the Vault's November 10 clean-paragraph evidence.

These checks use synthetic text and isolated UI fixtures. They establish layout
and preservation behavior, not owner microphone accuracy or equivalence to a
cloud dictation service. The original transcript remains recoverable.

## November 10 Enter after returning to the composer, 0.5.7

During a long owner test, Windows moved the foreground from Codex to Edge.
The user returned to Codex and pressed Enter. Sona 0.5.6 accepted Enter but
retained the draft because focus had moved since recording began. The refusal
occurred before the paste size check. The native fixture now covers explicit
Enter after a return, a different or unavailable field, focus movement after
Enter and ordinary Hold release after a window switch.

## November 9 native window ancestry, 0.5.6

A live Hold attempt rejected the focused Codex editor as outside the active
window. A separate read-only probe found that the same window could be proved
well before the top of the editor's deep accessibility tree. The new native
fixture tests a 36-level embedded window and verifies rejection for a different
top-level window owned by the same process. It uses hidden windows and sends no
input. The physical Hold gesture remains a separate check.

## November 9 composer rechecks, 0.5.5

After the 0.5.4 live upgrade, the owner reproduced a paste warning in Codex.
The agent recorded a paste request followed by failure to re-identify the field
during readback with no focus-epoch change. A following Hold recording confirmed
paste. Fixtures exercise a pre-paste availability gap, an interrupted readback,
and continued rejection after a different editor or foreground window.

## November 9 paste verification and recovery, 0.5.4

The installed 0.5.3 app reported two recent unconfirmed Codex paste requests
with a captured editor and no focus-epoch change. Neither recorded an Enter
send request. Those snapshots did not distinguish unavailable, unchanged or
mismatched accessibility text. The exact cause of the owner's intermittent
readback remains to be confirmed on the replacement build.

The maintained fixtures reproduce stale value text alongside an exact document
read, reject mixed before/after representations and contradictory changed values,
and withhold Enter after a changed final read. They also cover no-paste copy
guidance, warnings with clipboard recovery disabled and a text-free retained
issue surviving a successful send. No real microphone or global keys are used.

## November 8 truthful model-loading information, 0.5.3

The 0.5.3 candidate makes every loading message come from the real loader state
and a real stopwatch: the model's catalog name, the actual verification or memory
stage and measured seconds. Warm runs stay silent, and a completed cold load
reports its measured duration once. Loader timing is exposed to the model pages
and agent status, and Keep until quit is now set for both workers on the owner
profile. The model-loading fixture passed 40 checks with no failures, and the
consolidated gate including that fixture passed. No microphone or global input was
used.

## November 8 Windows installer, 0.5.3

A per-user Windows installer was built from the same accepted 0.5.3 source and
rehearsed end to end: self-contained app and CLI, pinned Whisper CPU engine
verified against the runtime manifest, installation receipt, Start Menu shortcut,
silent install and uninstall, with profile data preserved and no microphone or
global input. See [verification](VERIFICATION.md#windows-installer-rehearsal-november-8)
and [installation guide](INSTALL.md). The installer was then published as
pre-release [`v0.5.3`](https://github.com/JhinxDev/Sona/releases/tag/v0.5.3) on the
public repository; a fresh public download was hashed and matched the published
asset digest. The artifact is unsigned, and macOS is not supported by this native
Windows codebase.

## November 7 recognizable worker names, 0.5.2

The 0.5.2 candidate brands the background workers for Task Manager and Process
Explorer without touching the verified engines: byte-identical copies are launched
as **Sona Speech Engine**, **Sona Transcription** and **Sona Text Polish**. The
cleanup copy lives outside the hash-verified runtime directory and runs with that
directory as its working directory so its DLLs load. Windows checks grew to 60
with coverage for the copy name and bytes, reuse, refresh and fallback, and the
cleanup copy location. The full gate passed with no failures. No microphone or
global input was used; startup warming produced the renamed workers for live
readback.

## November 7 Discord deafened support, 0.5.1

The reported "pill pops up and goes away" failure was reproduced from state: the
user was deafened in a Discord voice channel, and Discord refused the separate
mute command Sona waits for. Direct authorized local RPC inspection showed
`SET_VOICE_SETTINGS mute=true` returning the unchanged state twice while the same
command succeeded on a clean connection; Discord couples deafen and mute, and an
un-mute can clear the deafen. Sona now treats a deafened call as microphone
protection, sends no voice command, and never un-mutes while the user's own deafen
is active.

The frozen candidate passed the consolidated gate (421 Core, 55 Windows,
protection 19, completed paste 25, professional polish 17, setup guidance 4 and
the remaining maintained fixtures, no vulnerable packages). The five new Core
checks cover deafened acquisition and release, stale acknowledgements and retry,
persistent-refusal guidance and preserving manual deafen. The two new Windows
checks exercise the same behavior through the fake Discord transport. No real
microphone or global input was used; the user's Discord deafen state was restored
and confirmed after diagnosis.

## November 6 professional polish and reliability, 0.5.0

The 0.5.0 source candidate adds per-app modes, first-run Home guidance, a draft
word count and the reliability repairs described in
[the daily-use audit](DAILY-USE-AUDIT.md). The consolidated `tools/build.ps1` gate
builds App, Agent and both test projects in Release with zero warnings and errors,
then runs 414 Core checks, 53 Windows checks, the capture-policy and capture-status
fixtures, capture-readiness and retained-notice fixtures, both History retention
fixtures, the protection switch fixture, the responsiveness fixture, the Enter
delivery fixture, completed-paste checks, the two new professional polish fixtures
(17 and 4 checks), session readiness, owned startup readiness and the dependency
audit.

New maintained coverage:

- `--professional-polish-fixture` runs the actual MainWindow from a fresh isolated
  profile: welcome card visibility and copy against the real model state, both
  navigation actions, live word count, dismissal persistence, per-app rule
  add/save/removal state, the unsaved preferences bar, session resolution from an
  actual captured process identity, session reset and setup callout suppression.
  It renders the two documented 0.5.0 captures with the real appearance control.
- `--professional-polish-setup-fixture` runs a loaded profile with `SONA_RUNTIME`
  pointed at an empty directory: no welcome card, visible setup callout with the
  runtime-specific explanation and a working Dictation Models action.
- Default Windows checks add Esc-guard lifecycle (armed on its own listener
  thread, disarmed without a suppressing hook, disposed cleanly) and a stalled
  microphone stop that reuses captured audio after the bounded wait.
- Core checks add app identity resolution, normalization and persistence,
  onboarding state, word count and atomic-file rejection/safety.

No real microphone, owner profile, clipboard, target app, Discord session or
global input was used. The captures are offscreen WPF renders. Physical key,
microphone, target-composer and call acceptance remain owner checks.

## October 23 model-loading feedback, 0.4.11

The new isolated native fixture passed 36 checks. It covers actual gated speech
and cleanup verification, worker-free cancellation/failure state reset, cold/warm
processing labels, full-draft completion, cancelled status suppression, readable
capsule/panel layout, and recording controls with a secondary loading hint.
The original regression failed on both absent busy indicators and both absent
loader-state properties before implementation. Offscreen renders were visually
inspected. A read-only independent review found no important issues.

Affected recording/responsiveness50, Enter49 and speech-preflight35 checks passed.
All captures and deliveries were fake and isolated; no live microphone, system
input, native test popup or Discord session was used. Existing target insertion,
notice, model health/deadline and updater acceptance limits remain unchanged.
Exact published modules repeated these affected checks and passed overlay51,
retained-notice92, Core388 and completed-paste25. Actual installed **0.4.11** build
`204a6c75342a` matched all 36 package-file hashes. Guarded normal Quit and minimized
Explorer-owned launch preserved the current draft/original, all 36 session History
entries and settings. The first attempt safely stopped before Quit while the app
was closed to its tray; activation completed after the owner opened the native
window. Physical microphone/composer acceptance remains distinct.

# Preview validation

## October 22 capture readiness and retained notice, 0.4.10

Exact published 0.4.10 modules passed 59 initial-capture readiness checks and
92 centered-notice checks. Existing overlay51, capture-status10, Quit5, Core388,
Enter49, responsiveness50, completed-paste25, Windows49, capture-policy11,
insertion24 and active-target34 also passed. The package passed the offscreen
18-check finite encrypted upgrade rehearsal, preserving the owner process.
Builds had zero warnings/errors. Independent review findings were repaired with
regressions before qualification. Dependencies and speech/cleanup engines did not
change; their unchanged prior evidence is retained.

This qualifies the bounded initial capture retry and real WPF notice controls,
without microphone, global input, production profile or Discord behavior tests.
The reported Codex attempt had no eligible captured editor and no paste request;
its initial focus state is unknown. Normal Codex insertion and physical notice
acceptance remain separate. [Behavior and limits](CAPTURE-READINESS.md).

## October 16 History controls, 0.4.5

The owner's disabled Clear recent button was observed on the actual idle0.4.4
app. The regression reproduced the stale busy-state UI before repair.0.4.5 adds
the idle action refresh, individual recent-row deletion and persistent history
pause/resume. The independent review's pending-completion privacy leak and
unrelated-draft edit-loss findings were reproduced, repaired and cleared in a
bounded follow-up. No remaining scoped finding.

The maintained unshown native History fixture passes23checks with automatic disk
retention on and23off. Core350/defaultWindows49/capture-policy11/status10 also
pass, builds have0warnings/errors, and the dependency audit has no known vulnerable
packages. Existing calendar/filter, retention-off layout and pending-settings
checks passed. These use synthetic profiles without microphone/global input;
they do not establish physical speech or Homepage suggestion insertion acceptance.
[Full History behavior and tests](HISTORY-CONTROLS.md).

## October 16 live delivery and recovery, 0.4.4

Live readback at 16:26 Toronto verified the installed and running Sona `0.4.4`, build
`0257d73b4eed`, PID `42712`, with exact executable
`%LOCALAPPDATA%/Programs/Sona/0.4.4-468a17fa/Sona.exe`. All 36
installed files matched their receipt hashes. Restored draft and original hashes
matched the encrypted checkpoint; the preferences file remained unchanged.

The first qualified upgrader had quit old PID `52924` normally, but its desktop
launch request remained unclaimed. Windows `GetFinalPathNameByHandle` resolved
the requested `%LOCALAPPDATA%/Sona/recovery` directory into the
Codex MSIX package's `LocalCache/Local/Sona/recovery`. Explorer saw the literal
requested path as `DirectoryNotFound`. The observed cause was path virtualization,
not an ACL or DPAPI policy failure. A fresh physical-path request through the
same canonical Explorer desktop bootstrap restored the live app with draft and
original intact. The original failed launch evidence is retained.

A separate maintained `tools/launch-path-checks.ps1` regression recorded two
baseline failures for Explorer visibility/readback of the logical virtual path,
then eight passing checks with the production physical-file resolver. It used no
app, profile, microphone or input. The same eight checks also passed under Windows PowerShell 5.1, including
the actual handle-based resolver and independent Explorer byte match.
A narrow independent review found no actionable issue; DPAPI, atomic claim,
expiry and ambiguous-launch guards remain intact. The launcher/tooling repair changes no app binary; the verified live
0.4.4 runtime remains current without rebuilding it.
The owner now requires qualified versions and functional updates to reach the
live app as part of delivery, with routine guarded upgrades already authorized.
See [the delivery contract](IMPLEMENTATION.md#live-upgrade-delivery-rule).
This recovery used no microphone, global input or submission. It adds no
physical-key acceptance claim: automatic insertion in Homepage Search while
suggestions are active remains unresolved.

## October 16 daily-use candidate, 0.4.3

The consolidated Release build passed with zero warnings/errors. The current
dependency audit reported no known vulnerable packages. Verification includes:

- 350 Core checks, including malformed and semantically invalid persisted-history
  preservation, valid updates and temporary-file cleanup.
- 49 default Windows lifecycle/transport checks; 24 focused insertion checks,
  14 completed-paste checks and 17 active-app state checks.
- 35 model preflight failure/deadline/cancellation checks with no worker started.
- Five native Quit checks, including real UIA containment between two windows
  in one process and actual Close after faulted model/cleanup preparation.
- 88 native pending-settings checks, including edits during actual protection
  configuration, exact persisted-byte preservation, protection rollback and a
  later clean patch. The independent review's async-conflict finding was
  reproduced before repair and passed afterward.
- 27 fake-capture/recognition native pipeline checks, 22 draft-personalization
  checks plus nine reopen checks, 22 retention-off checks, and 18 layout checks.
- 22 actual local CLI/MCP checks against an isolated app/profile.

The first consolidated live-draft fixture timed out waiting for cleanup to start.
Its original receipt is retained. The fixture now also observes an unexpectedly
completed stop task and reports the actual terminal state instead of an opaque
wait. A bounded diagnostic rerun passed all 27 checks. The initial cause was not
established; this is not evidence of a repaired production regression.

These native fixtures use synthetic text, fake audio/recognition or fake external
boundaries and isolated profiles. They do not open a microphone, inject global
input, change the production profile or qualify a real Discord call. The hosted
provider policy has independent safety coverage; Homepage Search still needs an
owner-started check on the exact candidate. [Audit](DAILY-USE-AUDIT.md).

Maintained affected commands after `tools/build.ps1`:

```powershell
$tests = '.\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe'
& $tests --insertion-fixture
& $tests --completed-paste-fixture
& $tests --active-app-state-fixture
& $tests --speech-preflight-checks
& $tests --quit-preparation-fixture <fresh-directory>
& $tests --agent-settings-conflict-fixture <fresh-directory>
& $tests --live-draft-fixture <fresh-directory>
& $tests --personalization-fixture <fresh-directory>
& $tests --personalization-reopen <same-personalization-directory>
& $tests --history-retention-off-fixture <fresh-directory>
& $tests --layout-polish-fixture <fresh-directory>
.\tools\agent-smoke.ps1 -OutputDirectory <fresh-directory>
```

Earlier qualified speech benchmarks, media and launcher/upgrade evidence below
remain tied to their original source candidates. The engines, dependencies,
inference flags and desktop launcher did not change in this pass. No new live
latency, WER, hardware, call or visual-acceptance claim is made.

## October 15 daily-use candidate, 0.4.1

The affected pass has 311 core checks, 8 focused insertion checks, 27 isolated
native live-draft pipeline checks, 12 native theme save/relaunch checks, six
profile-recovery checks, 19 agent-interface checks, 31 active-target checks and a
four-check actual Parakeet audio-snapshot replay. The native pipeline uses fake
capture and recognition, with delayed cleanup and cancellation. The real engine
replay uses an existing licensed WAV and fake capture; it returns provisional
text before stopping, then final text, clears audio copies and unloads its worker.
These are separate forms of evidence, not physical microphone or Discord proof.

Two initial native live-fixture runs reached their functional assertions but
timed out because the custom test application's Dispatcher.Run loop was not
explicitly stopped after Application.Exit. The repaired fixture exits cleanly.
No production process was closed, input injected, clipboard changed or microphone
started. The first focus regression failed before the filter repair and passed
afterward. The owner's exact earlier Charcoal reset remains unproven; failed
settings-load overwrite is a repaired independently reproduced failure mode.

[Daily-use behavior and remaining acceptance](DAILY-USE.md).


Sona 0.4.0 is an early source preview. The implementation was independently
reviewed on October 13, 2026. Publishing the source does not turn fixture results
into personal microphone or target-app acceptance.

## What the evidence covers

- 277 core checks and 47 Windows integration checks passed in the retained
  qualification receipts. The Windows set includes fake Discord behavior; it
  does not open a physical microphone or inject the global shortcut.
- 19 native speech checks cover verified CPU/CUDA assets, model lifecycle and a
  restored 80.88-second synthetic long-tail sentinel. Exact chunk coverage is
  separate from recognition quality across natural speech boundaries.
- 19 agent-interface checks cover the JSON CLI and its 18 MCP tools. Normal and
  compact model UI checks passed; prior theme/cleanup checks were reused where
  their implementation stayed unchanged.
- Retained initial trailer/screenshots used the original 0.4.0 application assembly, a
  separate demo profile and synthetic text. The supplied generated narration was
  transcribed through the real local-model path. No live microphone, clipboard
  insertion or Discord call was recorded. The demo's disconnected Discord state
  is expected when Discord is closed.

The shared glass style and recording display changes were checked separately on
October 14. All eight themes use palette-derived materials. The former
amethyst-glass setting resolves to Amethyst, preserving existing preferences.
280 core checks passed. The current Release candidate passed 31 focused active-app,
destination and installed-icon checks, plus 76 isolated material/contrast checks.
A separate startup check loads the actual App.xaml resources while intercepting
production startup, so resource tests cannot accidentally open the app or its
services. This pass did not rerun the entire earlier Windows suite.

Native checks cover all eight palettes, the real appearance selector, guarded Mica,
opaque fallback and both recording display sizes. A later 22-check capture pass
verifies the actual installed Codex icon and its dark plate on light themes,
normal Sona title, long labels and retained-draft warnings. Captures use separate
synthetic profiles. Foreground, owner preferences and the installed app are
preserved. The source keeps Charcoal as the default palette; glass is now the
shared material rather than a separate optional theme. The source title remains
Sona in both normal and microphone-disabled previews.

The current host is Windows 11 x64. Other Windows versions and an actual
high-contrast policy change were not physically tested. Source guards provide
opaque/system-color fallbacks; this does not claim every Windows configuration
passed. macOS and Linux desktop builds are not implemented.

Run `tools/theme-material-smoke.ps1` with explicit candidate, output and SDK paths
for a bounded native material check. It requires the existing `winapp` capture CLI
and uses a microphone-disabled test profile.

The public README screenshots show real native controls and actual Parakeet /
cleanup residency. They are demonstrations, not an accuracy or latency promise.

## October 14 presentation qualification

The final October 14 candidate passed a Release build with zero warnings/errors,
31 isolated presentation/settings checks and 76 material/contrast checks. Earlier
280 core and 31 active-target/icon checks retain their original provenance because
their covered behavior did not change. New presentation checks cover neutral
disabled actions and readable labels across all eight palettes. Unknown or
malformed fixture arguments now stop before the broader Windows suite; an earlier
mistyped invocation and worker-start timeout are retained as failed harness
evidence, not a full-suite pass.

Fresh native captures cover all eight palettes, fixed headings, contextual actions,
compact unsaved settings, History Open draft, actual Parakeet/cleanup residency,
and both popup sizes with retained-target warnings. They use isolated synthetic
profiles and the software renderer with the native Mica path retained. The default
hardware helper produced a blank WGC main-client capture despite valid WPF
content; software rendering repaired that capture. Hardware presentation on the
unlocked owner desktop remains unverified. Foreground APIs returned zero in this
capture session, so this later pass claims no foreground-preservation acceptance.
Owner preferences and installed app bytes were checked unchanged and all owned
helper/worker processes exited. The normal title is Sona without a test suffix.

The private Google design review scored the final application 9.1/10 across
29 screenshot contexts, including reused unchanged page captures. This is a
design critique, separate from functional, accessibility and owner acceptance.
Public screenshots use the same dark Amethyst palette, size and normal title.

## Open checks and known limits

1. Personal microphone, accent, focus/clipboard handling and insertion into the
   intended text field still need an owner-started test of the new Parakeet path.
   Follow [the owner test](../tools/owner-test.md); leave test messages unsubmitted.
2. The pinned Whisper b5454 CUDA engine crashed in a mixed English/French
   resident sequence. Disabling CUDA graphs did not resolve that recorded case.
   This is a known runtime issue, not a claim that every Whisper request fails.
3. Automatic model integrity hashing happens before the worker's 60-second
   startup deadline. A bounded verification deadline and a focused regression
   are appropriate follow-up work; a slow-disk stall was not observed here.
4. The cancellation fixture uses an already-cancelled token. Actual queued
   cancellation and forced readiness/request timeout expiry need stronger native
   receipts. Source deadlines already exist.
5. Natural continuous speech across the independent long-recording chunks needs
   a licensed 60–120-second fixture with per-boundary omissions/duplications
   before changing chunking or selecting models from the small benchmark alone.

See [verification](VERIFICATION.md), [Parakeet](PARAKEET.md) and
[cleanup](LOCAL-CLEANUP.md) for retained methodology and runtime provenance.
There is no published binary release yet. Contributions and feature suggestions
are welcome; the main README links to the current build instructions.


## October 15, 0.4.2 qualification

The 0.4.2 wave adds explicit saved-draft review, approved correction learning,
whole-draft paste, opt-in physical Enter-to-send, compact model families,
sectioned Settings, persistent Discord connection controls and calendar History.
Production microphone, actual chat submission and live-call acceptance are
separate owner-started checks; no automated test sends a real message.

Affected checks passed: 336 core checks, 14 completed-paste checks, 23 native
personalization checks plus ten checks in a fresh native process, and 22 CLI/MCP
checks. Native display evidence covers 17 icon checks, 17 active-app state checks,
33 overlay/switch checks and four shared button-content checks. Discord passed
ten fake transport/service checks and 23 native Settings checks. History's
calendar checks passed 17 cases and its final retention-off native fixture passed
22 cases; see [Personalization](PERSONALIZATION.md). Sound feedback passed 22
silent PCM/concurrency checks, and native integration verified capture waits for
the start cue and the off setting survives relaunch. No automated test played
audible audio; listening quality remains an owner check. The guarded upgrade
rehearsal passed 14 checks without touching the installed production profile.
The previous 27 live-draft checks passed earlier in this wave and retain their
provenance; unchanged speech-engine qualification was not replayed.

Native screenshots were visually inspected for section navigation, description
spacing, round switches, compact Whisper/Parakeet cards, connected Discord and
bounded recording tails. These use isolated synthetic profiles and fake input
boundaries. Actual installed Codex, Discord and Edge icon metadata was separately
read without foreground changes. No claim of browser-tab favicon extraction is made.

Review fixes include preventing an existing matching composer substring from
authorizing a partial paste, preserving a copy made before the clipboard write,
explicit uncertainty after partial Enter input, preventing deleted saved drafts
from reappearing through a stale recent-history copy, and avoiding automatic
History selection during refresh. Readback ambiguity withholds submission.

`tools/package-smoke.ps1` verifies every packaged file against its receipt,
launches the exact package with an isolated profile, checks native version/build
and saved preferences across relaunch, then quits through About. The guarded
upgrader retains an encrypted draft checkpoint, refuses busy dictation/owned
voice changes, and keeps the prior installed version. Installation and source
convergence receipts belong to the private candidate checkpoint.

See [Discord setup](DISCORD-SETUP.md), [recording display](RECORDING-DISPLAY.md),
[cleanup evaluation](CLEANUP-MODEL-EVALUATION.md) and [owner checks](../tools/owner-test.md).

## Final 0.4.2 owner check and documentation capture

On October 15, the owner confirmed real hands-free Enter-to-send in Codex on
installed build `aa8b429e480b`, source `05f838c87641507d7eb7f81e755559de7bd3627f`.
The final capsule removes Open draft and the provisional stage label, while
retaining its enlarged waveform and bounded recent text. The affected final
recording-display fixture passed 35 checks. This supplements the earlier
qualification above; other composers, Parakeet-specific microphone coverage and
live Discord calls are not implied by this one successful send.

The README now uses current native WPF client captures from isolated profiles.
See [image provenance](images/README.md). No live microphone, private transcript,
foreground change or real message submission was used to produce those images.


## Recording refinement from trailer review

The affected native display fixture passes 51 checks, including distinct speech
amplitudes, silence, explicit recording state, Stop invocation, bounded inset text,
and no empty completion inset. A new maintained real-audio fixture passes 11
checks through Recorder, the real MainWindow live polling and Whisper Turbo,
using the accepted prerecorded phrase “Let's review the design tomorrow.”
It records actual provisional/final text and timestamps, level/frame histories,
input/module hashes and confirmed worker exit. No live microphone, audible
playback, global input, clipboard change or production profile is involved.

The earlier staged waveform screenshots were layout evidence. They do not prove
speech responsiveness. The new real-audio receipt supplies that separate proof;
media may replay its measured events through the production animation step for
smooth high-resolution capture, with that replay clearly identified.

## Settings and Models layout follow-up

The native layout fixture (`--layout-polish-fixture <fresh-output>`) checks the
microphone label against the actual selector center at normal and minimum window
sizes. It also measures Models extent/viewport and automatic scrollbar state at
1280 x 900, 1280 x 1100 and 740 x 530, and verifies nonempty feedback remains
visible and reachable. Eighteen checks pass without microphone input or changing
the foreground application; captures use an isolated profile and real WPF controls.

The original 900-DIP view really overflowed by 51.46 DIP: the runtime status and
an empty feedback line extended below the visible engine selector. Pairing the
runtime status with that selector and collapsing empty feedback gives a measured
668.85-DIP extent in a 672.43-DIP viewport on the capture machine. Smaller windows
still scroll, and longer feedback can legitimately restore the scrollbar. The
microphone label's former 21.47-DIP center offset is now below 0.5 DIP.

Recognition timing is unchanged; fast completions are not artificially delayed.

## Public trailer replacement — October 16, 2026

The updated [0.4.2 trailer](https://www.youtube.com/watch?v=Xyz4TkNP58w) is public
on Jhinx Dev, with the approved 4K cover, completed 4K processing and saved English
captions. Native publication readback and anonymous metadata confirmed the exact
video and channel. The README, repository homepage and social preview now point
to the replacement. The public cover bytes match the SHA-256 recorded in
[image provenance](images/README.md).

The previous trailer was deleted after the replacement was public and the
repository links were verified. Native channel content and anonymous metadata
confirmed the old video was unavailable while the replacement remained public.
Local original media and the verified editable release archive were retained.

This completes the media replacement, not a public binary release. The trailer
uses the documented prerecorded recognition and measured-event replay; it does
not establish physical shortcut, live microphone or receiving-field acceptance.

## Desktop launch lifetime — October 16, 2026

A native isolated test confirms Sona launched directly by a contained terminal
belongs to that terminal's cleanup job and exits with it. The repaired desktop
bootstrap launches outside that job and survives its closure with the synthetic
draft intact. Thirteen checks cover the two launch routes, private transfer,
request expiry/replay, exact test cleanup and production preservation. Eighteen
upgrade-rehearsal checks cover the successful and fallback restoration paths.

The first rehearsal exposed timestamp conversion between Windows PowerShell and
PowerShell 7; identity checking now compares UTC ticks. A separate harness issue
inherited PowerShell 7's module path into Windows PowerShell; the test launcher
now lets Windows PowerShell resolve its own modules. Failed receipts were retained.
No production process was restarted and no model, microphone or external input
was used. Existing speech-worker job containment is unchanged. See
[desktop launch implementation](IMPLEMENTATION.md#desktop-owned-installation-and-upgrade-launches).

## Destination capture follow-up, 0.4.4

The new capture policy first reproduced nine failed assertions; the actual
unshown MainWindow/status fixture reproduced two. After repair, 11 policy and
10 status checks pass. Status reads neither inspect focus nor start services.
The affected insertion (24), completed-paste (14), active-app state (17), and
default Windows (49) suites also pass. Build completed without warnings/errors.
An independent source/fixture review found no actionable issue in the bounded
patch. Existing 0.4.3 Core 350, speech-preflight, settings, history and shutdown
evidence remains applicable; these unchanged paths were not needlessly replayed.

Under a separate, explicitly authorized desktop window, actual installed 0.4.3
alternate paste inserted the full synthetic sentence into empty Homepage Search,
without Enter or microphone. The query lowercased it, so exact-case readback was
unconfirmed. Selected suggestions report ListItem accessibility focus despite
the input caret. Synthetic Ctrl+Windows modifiers left that identity unchanged;
the recording listener ignores injected events. This is a compatibility finding,
not a successful physical-shortcut test or live-speech proof.

Version 0.4.4 improves guidance and captures actual-attempt metadata. It does not
authorize suggestion controllers as text destinations. Automatic insertion with
active suggestions remains unresolved. See [audit](DAILY-USE-AUDIT.md) and the
[read-only status contract](AGENT-INTERFACE.md).

## October 18 Discord settings candidate, 0.4.7

The Off-versus-saved-policy mismatch was reproduced in the native isolated
fixture before repair. A Core regression separately reproduced incoming silencing
not applying to an unchanged active source. Source review caught import applying
before review, paused rollback acquiring transiently, and manual unmute during an
awaited retry. Their regressions failed before correction and then passed.

Core362, new native19, default Windows49, fake Disconnect10, closed Discord11,
Settings23 and agent pending-settings88 passed. Normal/minimum-size synthetic
captures were inspected. The maintained build now includes the new native mode.
All Discord calls in these tests target unique fake pipes and fixture credentials.
No real microphone, Discord account/session action or global input was used.

The owner is in a public call and prohibited actions affecting that session.
The qualified candidate must remain unactivated until that constraint is cleared.
A local build/package is not proof of a live0.4.7 upgrade or owner-call acceptance.


## Session History across guarded updates (October 18)

The isolated four-entry restart and failure fixtures cover recent classification,
exact preferences/working draft/original, finite plaintext and DPAPI cleanup,
changed-history refusal, and uncertain-Quit recovery retention. The original
18-check upgrade rehearsal remains applicable. Run the session fixture against
the qualified package with the documented failure modes before changing this
transfer. A fixture marker proves the intended fault occurred after staging;
an earlier failure is not evidence that this fault path passed. Test windows stay
offscreen and never activate; no production microphone or Discord test is implied.

## October 20 responsiveness and delivery candidate, 0.4.8

Core388, native responsiveness/delivery50 and completed-paste21 checks pass on the
candidate. New checks first reproduced missing Auto bypass, old timer/layout/help,
native/agent mode activation and missing pending-send intent. Final review also
reproduced Enter after pill Stop, a manual stop before the limit timer, and a newer
copy during recognition; their regressions now pass. Enter remains intercepted
through full-paste verification, with late intent still requiring every send guard.
Tests use isolated
profiles, fake audio and paste transport, no global input and no owner clipboard.
The pill and both tooltip palettes were rendered and visually inspected offscreen.
See [the scope and explicit limits](RESPONSIVENESS.md). Exact published-module,
guarded live activation and physical owner acceptance remain separate gates.

The live-update preparation also exposed a pending-retention save defect before
Quit. Both interrupted-save directions were reproduced against the old helper.
The repaired native helper passed the 18-check successful session upgrade and
15-check pre-Quit failure fixture against the exact 0.4.8 package. These tooling
changes reuse the unchanged published app modules from source `ff6a72a7`.

The actual new process could precede its protection status interface during startup.
Current encrypted recovery was retained, then exact native draft/original and all
11 History entries were verified and finite cleanup completed without another
restart. The status helper now retries only unavailable new-session reads; known
busy/owned state refuses immediately. Its eight pure readiness checks include mixed endpoint availability and use no owner
process or profile. The already-qualified app modules remain unchanged.

## October 20 Enter completion repair, 0.4.9

The actual stop handler was exercised with fake capture and delayed recognition.
Before repair, epoch drift, field changes and the hook/UI race left capture active.
A separate red regression caught misleading Ctrl+V feedback after full-paste
confirmation and later focus movement. The corrected fixture passes49; complete
paste passes25, including28,644 exhaustive pure-insertion/adversarial examples.
Core388, default Windows49, capture11, insertion24, active-target34 and native
responsiveness50 also pass. Independent source/report review found no remaining
release-blocking issue. Tests open no microphone, send no global input and use no
owner profile or Discord session. See [scope and limits](ENTER-DELIVERY.md).
Exact published-module proof, live activation and physical-owner acceptance are
separate results; do not infer them from source tests.

A guarded upgrade exposed a separate tooling issue: native retention Save can
warm models and briefly report busy. Its post-Save polling now has a bounded
progress wait; normal preflight remains strict. The fake status regression failed
before correction, then all15 status checks passed. The exact0.4.9 package also
passed the offscreen transfer success18 and pre-Quit failure15 cases. Owner
processes were preserved. These helper changes reuse the unchanged published
app modules from source `6cd8e8e7`.
Exact published 0.4.9 modules from app source `6cd8e8e7` passed Core388,
Enter49, responsiveness50, completed-paste25, default Windows49, capture11,
insertion24 and active-target34. Private guarded activation verified running
version0.4.9/build07731528a9a9, all36 installed hashes, the working draft/original,
complete recent history and saved preferences. Auto cleanup and the existing
protection policy were retained. Startup warming initially withheld final
verification; encrypted recovery stayed intact until idle exact-content readback
and finite cleanup succeeded without another restart. Physical Enter in the
owner's receiving app remains separate acceptance; no microphone, global input
or real Discord behavior was tested.
