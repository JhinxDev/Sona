## Page check and waiting drafts

- Sona keeps every draft out of [another chat in the same text
  box](ENTER-DELIVERY.md#only-the-chat-where-you-started). `lastDelivery` and
  `lastRetainedDelivery` then report `PageChanged` (another page at the end),
  `PageUnclear` (Sona could not tell on which page the dictation started) or
  `MaybePasted` (a key was pressed after the draft had been copied, so it may already
  be in the box). There is no setting for this.
- `settings.patch` and MCP `sona_settings_patch` accept `insertOnReturn` (boolean,
  default false). It has an effect only while `autoInsert` is on.
- `status` adds `waitingForReturn`. While a draft waits, `state` is `busy`, so an
  upgrade does not restart Sona and lose the wait.
- `lastDelivery` and `lastRetainedDelivery` add `onReturn`, true for an insertion after
  a wait. New outcomes are `WaitingForReturn`, `ReturnTimedOut`, `ReturnWindowClosed`,
  `ReturnMaybePasted` (the owner may have pasted it by hand), `ReturnReplaced` (another
  recording took its place) and `ReturnStopped`. Page addresses and titles are never
  part of a status.
- Agents can neither start nor end a wait, except by turning `insertOnReturn` or
  `autoInsert` off.

## 0.7.0 agent and diagnostic updates

- `settings.patch` and MCP `sona_settings_patch` add `cleanupMode` (`Always` or
  `Auto`) and `copyOnInsertionFailure` (boolean) for full 27-setting parity
  with `AgentSettings.View`.
- `lastDelivery` and `lastRetainedDelivery` add nullable
  `clipboardUnsupportedFormat`, recording only a sanitized format label when
  clipboard capture rejects an unsafe format without exposing clipboard bytes.
- `AgentServer` services up to four concurrent local current-user named-pipe
  connections (`ListenerPoolSize = 4`).
- Automation scripts use `tools/resolve-sona-window.ps1` to bind the visible
  `Sona` WPF window directly when Windows 11 text-input overlay windows are
  present on the UI thread.

## 0.6.2 delivery diagnostics

`deliveryRoute` distinguishes `None`, `ClipboardPaste` and `UnicodeBatch`.
`unicodeAttempted` records any direct-input attempt; `unicodeConfirmed` requires
full input acceptance and complete text readback. `deliveryReadback` describes
readback for either route. `pasteRequested`, `pasteConfirmed` and `pasteReadback`
describe actual clipboard paste only. `clipboardFailureCode` is a bounded,
content-free classification of capture failure. No clipboard contents are exposed.

Direct insertion can report `UnicodeConfirmed`, `UnicodeConfirmedSendWithheld` or
`UnicodeUnconfirmed`. `Sent` requires an accepted Enter after verified insertion.
No automatic clipboard recovery or second insertion follows a Unicode attempt.

## 0.6.1 diagnostics

`lastDelivery.clipboardStatus` and `lastRetainedDelivery.clipboardStatus` identify
the clipboard stage, including `CaptureFailed`, staging failures, `Returning`
(an unconfirmed paste ended and the old clipboard comes back within seconds),
`Restored` and `RestorationFailed`. They contain no copied data. This distinguishes a
pre-paste clipboard refusal from target capture or paste readback failures.

`destinationCapture.windowStable` reports whether capture proved the same native
window throughout its inspection. Delivery can report `InterruptedRetained`
and `clipboardRestorationFailed`. These remain in-memory classifications without
transcript, clipboard content, field label or window title. Reading status never
starts recording or output.

# Sona agent interface

0.5.7 adds `enterTargetReconfirmed` to delivery status. It records whether an
explicit Enter ending hands-free recording confirmed the original composer at a
new focus epoch. `capturedFocusEpoch` still describes the recording start.

0.5.5 adds pasteCaptureRejection and pasteCaptureGaps to delivery status. They
describe the most recent failed capture check on the paste route and the count
of gaps that used a bounded recheck. A Ready rejection means Windows returned
an editor that failed the exact original-field identity check. TargetUnavailable
means the original field could not be re-identified during the readback window.

0.5.4 adds nullable lastRetainedDelivery, the latest automatic delivery issue.
It survives successful dictations in the same process and is cleared on exit.
Both observations include pasteRequested (Sona invoked the paste transport),
pasteReadback (not requested, gesture rejected, cancelled, focus changed,
unavailable, unchanged, mismatch, or which representation verified the draft),
and the original capture's control type and attempt count when available.
The existing pasteAttempted flag still identifies selection of the paste route,
even when its safety checks prevented the paste gesture. All fields are text-free
with respect to the user's draft, composer, and clipboard.

0.4.9 adds nullable `lastDelivery` to `status`: the last completed stop's outcome,
stop/send intent, initial capture status, captured/final focus epochs and
destination-change, paste-attempt, confirmed-paste, accepted-send and clipboard-
recovery flags. It is one memory-only snapshot, cleared on exit. No transcript,
field text, labels, titles or clipboard content is exposed. Status neither
recaptures focus nor changes recording. See [delivery qualification](ENTER-DELIVERY.md).

0.4.4 adds nullable `destinationCapture` to `status`. It is a snapshot of the last
intentional recording, Test shortcut or ready-draft capture, not a fresh focus
inspection. `attempt`, `observedAt`, `status`, control type, process identities,
exact foreground HWND, start/end focus epochs, `stable`, nullable containment,
calling apartment and a transient runtime-identity hash support diagnosis. No
field text, labels, window titles, raw runtime IDs or draft are exposed. The
snapshot is memory-only, overwritten by the next capture and cleared on exit.
Null means no attempt has been captured this run. Unknown metadata stays null or
unverified; a stable rejection is not permission to insert. No new command starts
a capture, recording or submission.

0.4.3 adds `unsavedSettings` to status. `settings.patch` rejects while the native
general or Discord-protection form already has unsaved edits, before validation
or side effects. Edits made while protection configuration is awaiting also
reject the patch before saving or refreshing the form, restoring the committed
protection configuration. Save or revert those edits in Sona, then retry.
Status returns only the boolean, not the pending values. Clean patches retain
the existing validated commit behavior.

0.4.2 adds `pasteCompletedDraft` (default true) and `enterToSend` (default false)
boolean settings, plus `soundEffects` (default true). Enter-to-send still requires the owner's physical Enter gesture
during an admitted hands-free recording and verified insertion into the same field.
The agent API cannot start a recording or submit a draft. `liveTranscription` is
also a validated boolean (default false).

0.3.2 adds optional local cleanup controls: `cleanupEnabled` (boolean),
`cleanupTone` (`formal`, `casual`, `very casual`), `cleanupEngine` (`Auto`, `Cpu`),
and `cleanupIdleMinutes` (integer 0..240, zero Keep until quit). Defaults are
off, formal, GPU preferred and 10 minutes. `Auto` prefers the installed CUDA
runtime; with only a CPU runtime installed, it uses CPU. A failed CUDA worker
does not silently fall back to CPU. Choose `Cpu` explicitly when needed.

0.3.0 added `theme` (eight catalog IDs), `recordingDisplay` (Panel/Capsule), and
`modelIdleMinutes` (integer 0..240, zero Keep until quit) to validated patches.
`sona-agent models load` prepares the selected model asynchronously; poll status.
`sona-agent models unload` releases it while idle without deleting its files.
Status exposes `loadedModel`, `residentProcessId`, and the selected next-use model.
MCP exposes 18 named tools, including separate speech and cleanup management.
No microphone-start,
credential or transcript-export capability is added. A bounded internal resident
worker uses a private randomized loopback route; it is not the agent API.

`sona-agent` is a Windows console binary beside Sona. A current-user-only named
pipe connects it to the running desktop app. It requires no network listener,
account or API key. All commands return `{ "ok": true, "data": ... }`, or
`{ "ok": false, "error": "..." }` with a nonzero exit status. Error messages do
not echo arbitrary user input. The service is available while Sona lives in tray.

```powershell
sona-agent status
sona-agent doctor
sona-agent settings get
sona-agent settings patch '{"language":"fr","shortcutMode":"Toggle"}'
sona-agent models list
sona-agent models info tiny
sona-agent models install tiny
sona-agent status
sona-agent models verify tiny
sona-agent settings patch '{"model":"tiny","engine":"FastCpu"}'
sona-agent models cancel
sona-agent cleanup status
sona-agent settings patch '{"cleanupEnabled":true,"cleanupEngine":"Auto","cleanupTone":"formal","cleanupIdleMinutes":10}'
sona-agent cleanup install
sona-agent cleanup load
sona-agent cleanup unload
sona-agent cleanup cancel
sona-agent protection status
sona-agent protection pause
sona-agent protection resume
```

Installation is an explicit network operation. It returns acceptance immediately;
`status` reports `downloadingModel`, `downloadPercent`, and `downloadOutcome`.
Existing differing files are preserved. Selecting a model requires compatible
installed model/engine. Unknown settings, duplicate keys, unavailable microphones
and busy dictation are rejected. Settings commits preserve active values if saving
fails. Protection uses the same controller as the UI. Pausing restores only owned
voice changes; resuming reconciles current watched microphone activity.

Cleanup installation downloads the pinned model and selected portable runtime;
poll `cleanup status` for `installing`, `percent` and `outcome`. Status also
reports the confirmed resident `backend`, `processId`, `modelVramMiB` (GPU model
weights only), worker release state and retained setup cleanup state. Cancel
stops an active setup, or retries retained partial cleanup while idle. Load
requires cleanup to be enabled; unload preserves downloaded files. Disabled
cleanup and Verbatim release its worker. There is no transcript cleanup/export
endpoint. [Local cleanup details](LOCAL-CLEANUP.md).

Version 0.3.1 adds `copyToClipboard` as a validated boolean. It copies a
completed dictation, including when focus changes, without pressing Enter.
It defaults off for new installations and is enabled for the owner on request.

Supported settings: `language`, `engine`, `model`, `modelIdleMinutes`, `theme`,
`recordingDisplay`, `shortcutMode`, `style`, `cleanupEnabled`, `cleanupMode`, `cleanupTone`,
`cleanupEngine`, `cleanupIdleMinutes`,
`device`, `soundEffects`, `liveTranscription`, `pasteCompletedDraft`, `enterToSend`, `autoInsert`, `insertOnReturn`, `copyOnInsertionFailure`, `copyToClipboard`, `closeToTray`, `protectionEnabled`, `silenceIncoming`,
`protectionReleaseDelayMs`, `protectionShortcut`, `watchedApps`. Credential setup, transcript/history
export and microphone capture are intentionally outside this API. A same-user
agent is trusted to make the requested local settings changes; this interface
does not isolate software already running as that Windows user.

Send only the settings you want to change. `device` is a position in the list of
microphones. While the saved microphone is unplugged, sending `device` picks whatever
is at that position now.

For discovery, use `--help`, `models list` and `models info <id>`. The bounded
`request <method> [JSON]` command exposes only the same named operations. It does
not run shell commands or accept arbitrary paths/URLs. `--json` is accepted as a
compatibility flag; JSON is always the command result format.

## MCP stdio

Add the installed full path of `sona-agent.exe` to any MCP-capable client:

```json
{
  "mcpServers": {
    "sona": {
      "command": "C:\\path\\to\\sona-agent.exe",
      "args": ["--mcp"]
    }
  }
}
```

Negotiated protocol versions: 2025-11-25, 2025-06-18 and 2025-03-26. Named tools
expose status, settings get/patch, model list/info/install/verify/cancel/load/unload,
cleanup status/install/cancel/load/unload and protection status/pause/resume.
Responses include structured JSON and compatible
text content. Logs and errors must never pollute protocol stdout. Unknown methods
and malformed/oversized messages receive JSON-RPC errors. This bounded server
implements tools and ping, not resources, sampling or remote HTTP transport.

`tools/agent-smoke.ps1` verifies the actual CLI and MCP against an isolated app
instance without a microphone, global input or actual Discord connection.
`-DownloadTiny` adds one explicit pinned download and selection pilot. Isolation
uses `SONA_DATA`; normal clients must omit that test-only override.

The settings interface also accepts `liveTranscription` (boolean, default false).

Per-app modes (`AppModes`) and first-run welcome dismissal (`OnboardingDismissed`) are native UI settings in 0.5.0 and are intentionally absent from this bounded patch surface. They remain in preferences.json and survive CLI-driven saves.
Status includes the running module `buildId` and `preferencesLoad` result. These
contain no transcript or filesystem path. Live text remains local to the UI.

History pause is reported as the boolean `status.historyPaused`. This is read-only
metadata; reading status does not collect history, inspect field text or change
the pause preference. Use History's Pause history / Resume history control.
