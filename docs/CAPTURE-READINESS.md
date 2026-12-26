# Initial field readiness and retained-draft notices, 0.4.10

The owner reported an empty Codex composer and a retained-draft notice asking for
Ctrl+V. The last intentional recording observation showed a stable unsupported
Windows Pane, followed by NoCapturedField with no paste attempted and clipboard
recovery available. It did not show a partial or failed paste. Whether the text
box was already focused is unknown; a transient accessibility container remains
a hypothesis, not an established explanation for that attempt.

At recording start, Sona can recheck the directly focused element after a stable
unsupported Pane. Three cancellable 40 ms waits allow at most four total captures.
An immediately ready field incurs no wait. This is 120 ms of scheduled delay at
most, not a deadline on synchronous Windows accessibility calls.

Every retry stays within the initial exact HWND, HWND owner and focus epoch.
Repeated Pane samples must retain their provider and runtime identity. Missing
scope metadata, a known read-only Pane, password, disabled, suggestion or other
ineligible controls cannot enable more retries. A later editor must pass the
existing direct-field policy. Sona never guesses a child or accepts a container
as writable, rebases an epoch, acquires another destination after recording starts,
or retries paste/send. A cancelled or released gesture cannot open the microphone.
Preparation owns its session before its first asynchronous wait, and queued
cancellation must finish before another start can take ownership.

### An app that wakes up while Sona looks, 0.9.1

On December 25 two dictations into Claude stayed in Sona, although Sona had already seen
the text box. Status showed `FocusChanged` with an Edit control both times:

- With 0.8.3, one look. The focus number went from 4756 to 4757 during that look.
- With 0.9.0, two looks. It was the first focus event since Sona had started, and it came
  between the looks. The next dictations into the same app went in.

Chromium turns its accessibility tree on when a program asks for it, and then reports the
focus. That this is the reason for the event is an inference. The numbers do not show who
moved the focus.

So the focus number may now change during these looks, but only while nothing was clicked
and no key was pressed since the first look. The window and its program must stay the
same, and the last look must find a stable text box. There are still four looks at most,
40 ms apart.

- After a click or key press, no text box that shows up during these looks is used. The app
  may have opened another chat in the same box. This is stricter than before 0.9.1.
- Once a look has seen a text box during a change of focus, only that same box counts.
- If one of these rules keeps the draft in Sona, no other box takes its place when the
  dictation ends.

A dictation that starts on a window frame or page, where no look finds any box, can still
use the box that has the focus at the end, as before. If you click a chat while Sona looks
and no box was seen, the draft and Enter go to that chat, just like after a click right
before the start.

The retained notice now uses a centered 228 DIP layout with no recording controls,
cleanup button or waveform. It shows a real app icon when one is available. Clicking
its text opens the draft explicitly; X only dismisses the notice. New recording
restores the chosen display and existing translucent material.

| Delivery facts | Notice |
| --- | --- |
| Recovery copy, no paste request | Draft copied / Ctrl+V to paste. |
| Unconfirmed paste request | Check the chat / Check before pasting again. |
| Confirmed paste, send not accepted | Draft pasted / Check the chat before sending. |
| No recovery copy | Draft ready / Open to review or copy. |
| Recording limit | Draft ready / Recording limit reached. |

`sona-agent status` adds initialStatus, captureAttempts and nullable readOnly to
its existing single capture observation. It still contains no transcript, field
text, labels, titles, clipboard contents or raw runtime IDs. Reading status never
performs a focus capture or starts recording.

For current notice wording and the difference between a delivery route and a
paste request, see [0.5.4 paste verification](ENTER-DELIVERY.md#054-paste-verification-and-recovery).

## Verification and limits

The maintained offscreen native fixtures cover readiness exhaustion and success
on every allowed capture, original-scope drift, missing metadata, read-only and
terminal rejection, cancellation, released admission, overlapping starts, clearing,
shutdown and stale diagnostics. Notice checks cover delivery facts, theme/layout
reset, centered sizing, explicit review and dismissal without cancellation. They
render the real WPF controls at 96, 144 and 192 DPI without showing a window.
The build entrypoint includes both fixtures. The exact private 0.4.10 package
passed 59 readiness checks, 92 notice checks, 51 existing overlay checks, 10 capture
status checks and five Quit-preparation checks. Core388, Enter49, responsiveness50,
completed-paste25, default Windows49, capture-policy11, insertion24 and active-target34
also passed against its published modules. Builds had zero warnings/errors.
The same package passed the offscreen 18-check encrypted draft/session-history
upgrade rehearsal. Unchanged updater status15 and abort15 evidence was reused
from October20 after verifying those tool paths were byte-identical.

An independent source review found and closed the queued-cancellation recorder
cleanup race and an initial-status diagnostic mismatch. A final admission-boundary
regression also reproduced and repaired preparation remaining active after a
released gesture. No remaining scoped review finding was reported.

These tests use fake capture/recognition and isolated profiles. No live microphone,
global input, owner composer or Discord behavior is exercised. Normal Codex insertion
and the owner's physical notice acceptance remain unverified. If Windows still
cannot prove a focused editor, the safe draft-only result is intentional. Focus
the message box before starting dictation; the retry cannot replace that gesture.
Private guarded activation verified running version0.4.10/buildd7041c37462a,
all36installed receipt hashes, the draft/original, complete session History and
saved/active preferences. The replacement stayed minimized. Startup model warming
initially retained recovery; exact draft and native History serialization matched
the protected checkpoints after idle, and only this update's proven-owned temporary
files were removed without another restart. OLED, enabled Auto cleanup, Enter and
clipboard recovery were retained; History storage and incoming silencing remain Off.
This installation proof does not qualify physical keyboard or real-composer input.

The updater-only follow-up now waits for its own exact replacement process to
finish model warming before final verification. Normal busy/recording/voice and
pending-edit safeguards remain. It passed22fake startup cases,15ordinary/native-Save
cases and the18-check offscreen upgrade rehearsal without touching the running
owner app. Its30-second readiness deadline is soft around bounded synchronous
status polls, not a hard return-time guarantee. The accepted0.4.10app binaries and
live process were reused unchanged. [Updater contract](IMPLEMENTATION.md#live-upgrade-delivery-rule).