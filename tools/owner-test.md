# Owner-started Sona test

These checks are optional and do not hold up a release. They show what automated tests
cannot: your voice, your keys and your apps. New versions are not tried by voice before
their release, so your normal dictations are the first real check.

## Short check of the right chat

Leave **If I left the field, insert when I come back** off. Use two Claude chats where a
test sentence does no harm.

1. **Same chat.** Dictate and stay in the chat. The draft should appear as fast as before.
   With Enter-to-send on, stop a second dictation with Enter. It should be sent as before.
2. **Another chat.** Click into the first chat, double-tap Ctrl+Windows and start
   speaking. Open the second chat while you speak, then tap Ctrl+Windows to stop. The
   second chat must stay empty. Expect the notice **Page changed. Ctrl+V to paste.** Go
   back to the first chat and press Ctrl+V.
3. **Another chat with Enter.** With Enter-to-send on, repeat step 2, but press Enter to
   stop. Nothing may be sent in either chat.
4. **A chat you just opened.** Click a chat and start speaking at once. The draft should
   appear in that chat.

## Short waiting draft check

Turn on **Settings → Audio & typing → If I left the field, insert when I come back**
and save. Use chats where an unsent test sentence does no harm.

1. **Settings in the same app.** Click into a Claude chat, double-tap Ctrl+Windows and
   start speaking. Open Claude's settings while you speak, then tap Ctrl+Windows to
   stop. Expect the small notice **Draft waiting** and no text anywhere. Close the
   settings and click into the chat box once. After about a second the whole draft
   should appear there, once and unsent.
2. **Another window.** Start in the same way, switch to another app, stop there and wait
   for the notice. Go back to the chat. The draft should appear there.
3. **Another chat.** Start in one chat, open a second chat while you speak, then stop.
   The second chat must stay empty. Go back to the first chat. The draft should appear
   there.
4. **Stop it yourself.** Repeat step 2, but press the X on the notice. Nothing may appear
   when you go back. The draft is still on Home in Sona.

Report the step, the app and the text of the notice if something differs. `sona-agent
status` shows the outcome without the text of the draft.

## Short 0.5.7 paste and Enter check

1. With an empty composer focused, hold Ctrl+Windows, dictate a short phrase and
   release. Expect one unsent draft. Repeat with another receiving app.
2. In a safe test conversation, enable Enter-to-send, double-tap Ctrl+Windows
   for hands-free dictation and press Enter while Sona is listening. Check for
   one complete submission.
3. Repeat hands-free in the same field. Switch to another window, return to
   the original field while recording, then press Enter. Check for one complete
   submission.
4. If **Draft copied** appears, focus the intended text field before Ctrl+V.
   If **Check the draft** appears, inspect the field before pasting again.
   Report the app and whether you used Hold or hands-free. A local
   sona-agent status read can check lastRetainedDelivery without sharing the
   draft. The next successful dictation does not overwrite the issue.

## Short 0.5.3 loading and residency check

1. In Dictation Models, press **Unload now**, then start a real dictation. The
   pill should name the selected model and a ticking measured time, for example
   "Loading Whisper Large v3 Turbo · 2.8 s · Esc cancels". It must not show generic
   or random preparation text.
2. Start another dictation immediately. No loading label should appear because the
   model is warm.
3. Set **Unload after inactivity → Keep until quit** for both Dictation Models and
   Text cleanup, save, and confirm each page says the model stays loaded until
   Sona quits and shows the last measured load time.
4. Quit Sona normally and reopen it; both models should warm on their own and the
   first dictation should not wait for a reload.

## Short 0.5.2 process name check

Open Task Manager (Details or Processes) while Sona is running and warming a
model. The background workers should read **Sona Speech Engine** and **Sona Text
Polish**, not `whisper-server.exe` or `llama-server.exe`. Ending those processes
from Task Manager is still wrong; use Sona's Unload actions or quit Sona.

## Short 0.5.1 deafened Discord check

Keep your Discord deafen on. Focus an editable field and use your normal Ctrl +
Windows dictation. The recording pill must stay, a draft must appear, and your
Discord must stay deafened. Sona must not mute or un-mute you in this state.

Then undeafen and dictate once more: Sona should mute you for the recording and
restore your microphone afterward. If a failure appears, report its exact status
text; it now names the next step.

## Short 0.5.0 onboarding and per-app modes check

Read the version/build in Settings → About first. This is the owner's own
gesture-based acceptance, not an unattended test.

1. **Welcome card.** Use a spare profile only if you want to see it again
   (`SONA_DATA` set to a new directory, `--test-ui` keeps the microphone closed).
   A real new profile shows Welcome to Sona with the actual local-model line,
   working model and settings actions and a Dismiss button that stays dismissed
   after a normal restart. An existing profile must never show the card.
2. **Modes.** Open Modes, add a rule for an app you use (for example `Codex` with
   Verbatim and Casual), Save preferences, then dictate a short sentence there.
   The finished status should say the style and tone were applied for that app.
   Dictate into an unmatched app and confirm the default mode is used. Remove the
   rule and save when finished.
3. **Esc during preparation.** Start a hands-free recording and press Esc while
   the pill still says Preparing. Recording must not start. Repeat a few times,
   including while the app window is busy. This exercises the dedicated Esc
   hook path; physical timing is the point of the check.
4. **Stalled stop is not expected in normal use.** Only report this if a
   dictation ends with the "microphone did not confirm its stop" note: keep the
   produced draft and the exact device/driver name.

## Short 0.4.4 Homepage check

Read the version/build in Settings → About first. This candidate explains the
suggestion-focus limitation; automatic insertion through active suggestions is
still unsupported. Preserve your current draft.

1. If Windows reports a suggestion or list item, use **Copy draft**, return to
   the Search input and paste manually. Keep it unsent.
2. To compare the empty-input path without microphone capture, use Settings →
   Audio & typing → **Test shortcut**. Return to empty Homepage Search, hold
   physical Ctrl+Windows for at least 250 ms and release. Do not press Enter.
3. The read-only `sona-agent status` now includes `destinationCapture` from the
   actual attempt. An agent can inspect it after the attempt without asking you
   to keep focus in Search for a timed capture. No draft contents need sharing.

The observed complete alternate paste into an empty field is distinct from this
still-pending physical shortcut check. Do not treat synthetic modifier injection
as a recording test; Sona ignores injected recording gestures.

## Short 0.4.3 Homepage check

Record the version/build from About first. Keep the existing retained draft.

1. Focus an empty Search field on Homepage and use Ctrl+Alt+Shift+V to retry
   the ready draft. This shortcut inserts once and does not request Enter.
   Review the result without submitting. If Sona withholds insertion, report
   its specific status and keep the draft.
2. For a synthetic check without microphone capture, prepare Settings → Audio & typing → Test
   shortcut, then return to empty Homepage Search and hold Ctrl+Win for at
   least 250 ms before releasing. Expect one fixed test sentence, no Enter.
3. In a separate attempt, change field or app after the test starts. The draft
   must remain in Sona rather than reaching the new field.

The agent does not press these keys. Actual voice and call checks below remain
separate, deliberate owner gestures.

## Short 0.4.2 acceptance run

Use the coordinated private candidate. Settings → About shows the exact build
and existing profile path. These are owner-started checks; automated fixtures do
not record your microphone, change a real Discord call or send test messages.

1. In an empty unsent composer, dictate a longer paragraph and stop normally.
   Expect a compact processing display and one complete paste. Change focus in a
   separate attempt: the draft must stay in Sona. Confirm Discord's app icon and
   the quiet display outside a text field.
2. Enable Enter to finish and send under Audio & typing and save. First use a
   disposable text-editor document: double-tap Ctrl+Win, speak, then press Enter.
   Expect the completed draft followed by one Enter when readback is supported.
   Repeat using configured Toggle. Missing/ambiguous readback must withhold Enter
   and tell you to review manually. Only use a real chat send for a message you
   deliberately intend to send; there is no automatic test submission.
3. Save an edited draft, approve a short correction, and reopen it from History.
   Verify original/generated/edited text and the removable Vocabulary rule.
   With disposable recent entries, preview a date-range clear and cancel once,
   then confirm. Saved drafts and the current editable text must remain.
4. Review the compact model cards, green selected-family marker, Settings sections,
   toggle geometry and recording tail. Switch to Parakeet's page without selecting
   its model: the selected family must remain unchanged.
5. When using a real Discord call intentionally, verify Connected, Disconnect
   restoration and later Connect. Restart once while disconnected to confirm it
   stays disconnected. A successful fake transport test is not real-call acceptance.

6. In General, try Sound effects on and off. Listen for a soft start cue before
   capture, a ready cue after processing, and a distinct cue after an intentional
   Enter submission. Confirm the sidebar GitHub link opens Sona’s repo.

Report the first failed step and visible status. No private draft or recording
needs to be shared. Existing theme persistence, cancellation and microphone
acceptance checks below remain available for targeted follow-up.

## Extended checks

The agent does not start a live microphone or inject global key/input tests. Open **Sona 0.4.2** intentionally and record the exact version/build you use. Close competing dictation tools while testing the shared Ctrl+Win shortcut. These owner-started checks remain open for the new Parakeet integration.

1. In Settings choose **Test shortcut**. Focus an empty unsent Codex composer, hold **Ctrl + Windows** for at least 250 ms, then release. The capsule says Test shortcut/No microphone and the fixed Sona test sentence should appear once. Do not submit. Check no duplicate on a second attempt and clipboard preservation. The prepared test deliberately uses Hold even if normal recording is configured as Toggle.
2. Cancel/clear the test. Focus an empty composer, hold Ctrl+Win and speak, then release both keys. The capsule should show measured audio level, then transcription. Keep focus until the result. Review before sending. Test a short English, French and mixed technical utterance.

When the popup appears, confirm that it names the original app and uses its
installed icon where available. Codex should read Codex; Discord should read
Discord. Browsers identify the browser process rather than guessing the website.
Change field or app during a recording and check that the original target stays
fixed and the display says the draft will stay in Sona. Test both Panel and Capsule
under a dark and a light theme. These are owner-started checks, not fixture claims.

3. In **Hold / double-tap** mode, tap Ctrl+Win twice quickly to start hands-free, then tap once to finish. To test legacy tapping, select **Toggle** in Settings and Save preferences. Press Ctrl+Win once to start and again to finish. Esc must cancel either mode, including while modifiers are held. Alternate Ctrl+Alt+Shift+Space/V shortcuts are available only when individually registered.
4. Change focus during an intentional recording. Expect a retained Sona draft rather than insertion into the other field. Test selected microphone switch/unplug and sleep/resume when convenient; no surprise resumed recording or delayed insertion should occur.
5. Review the native UI, minimum-size scrolling, vocabulary/snippet forms and History search/clear. Text history stays in memory unless explicitly enabled; disabling saving leaves earlier saved text until Clear history. If you enable close-to-tray, closing hides the app without discarding an idle draft and reopening restores it; new profiles start with close-to-tray enabled.
6. Start Discord, complete your own application connection setup and enable call protection in Sona Settings. Verify mute and restoration in an owner-started real call. Sona protects its own recordings directly; add external apps to the watched list only if you want their dictation protected. Disconnected status is expected when Discord is closed.
7. Enable clipboard backup, change focus during intentional dictation, and paste manually into an empty draft. Test update checks in Settings; until a public GitHub release exists, the correct result is that no public release is available.
8. Under Settings → Text cleanup, choose Polished and GPU / VRAM, enable cleanup
   and save. Fresh installations start with cleanup disabled.
   Check the confirmed GPU memory status. Dictate a spoken correction and a
   French/English project-name sentence, then compare Latest draft with Original
   transcript and try Use original. Repeat with Casual, Lowercase and Verbatim
   when useful. These owner recordings establish subjective formatting and live
   end-to-end delay; synthetic text tests only measured the cleanup stage.

Record the installed version and observed result. Build, fixture replay and listener initialization do not prove real key/mic/Codex behavior. Keep all test drafts unsent.
