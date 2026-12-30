using Sona.App.Windows;
internal static class CompletedDraftPasteChecks
{
    public static async Task<int> RunAsync()
    {
        int count = 0; void Check(bool ok, string name) { if (!ok) throw new Exception(name); count++; }
        Check(!Insertion.ConfirmsCompleteInsertion("Complete draft", "Complete draftCom", "Complete draft"), "Preexisting full text plus partial paste cannot authorize send");
        Check(Insertion.ConfirmsCompleteInsertion("Prior: ", "Prior: Complete draft", "Complete draft"), "A newly appended complete payload verifies exactly");
        Check(!Insertion.ConfirmsCompleteInsertion("Prior: ", "Prior: Complete draft plus", "Complete draft"), "Extra unrequested changes revoke confirmation");
        Check(Insertion.ConfirmsCompleteInsertion("ab", "abab", "ba"), "A complete middle insertion with overlapping neighbors verifies without truncating the proof");
        Check(!Insertion.ConfirmsCompleteInsertion("ab", "abzz", "ba"), "Equal length growth without the complete inserted payload still refuses");
        Check(Insertion.ConfirmsCompleteInsertion("aaa", "aaaaa", "aa"), "Repeated adjacent text can still prove a complete pure insertion");
        static IEnumerable<string> Words(int length)
        {
            for(var value=0;value<(1<<length);value++)yield return new string(Enumerable.Range(0,length).Select(bit=>(value&(1<<bit))==0?'a':'b').ToArray());
        }
        var exact=true;
        for(var oldLength=0;oldLength<=4;oldLength++)foreach(var before in Words(oldLength))
        for(var size=1;size<=3;size++)foreach(var payload in Words(size))foreach(var after in Words(oldLength+size))
        {
            var expected=Enumerable.Range(0,before.Length+1).Any(index=>after==before.Insert(index,payload));
            if(Insertion.ConfirmsCompleteInsertion(before,after,payload)!=expected)exact=false;
        }
        Check(exact,"Complete-paste proof agrees with every possible exact pure insertion across 28,644 overlap/adversarial cases");
        var target = new DraftTarget(1, 10, [1, 2], 0); DraftTarget? current = target; bool modifiers = false;
        using var insertion = new Insertion(() => current, () => modifiers, _ => throw new Exception("Unicode fallback must not run"));
        var transport = new FakePaste(); insertion.PasteTransportForTests = transport;
        var longDraft = string.Join("\n", Enumerable.Repeat("Bonjour Codex, keep every word of this complete draft.", 180));
        var result = await insertion.PasteAsync(target, longDraft, true);
        Check(result.Inserted && transport.Pastes == 1 && transport.Enters == 1 && transport.Restores == 1 && transport.Payload == longDraft, "Long multiline draft pastes exactly once, confirms full text, sends one Enter and restores clipboard");
        transport = new() { UnsupportedReadback = true }; insertion.PasteTransportForTests = transport;
        result = await insertion.PasteAsync(target, "hello", true);
        Check(result.Inserted && transport.Pastes == 1 && transport.Enters == 1 && !insertion.LastPasteConfirmed && insertion.LastSubmissionAccepted, "Verified same-field unreadable composer sends once after settle while reporting unconfirmed readback");
        transport = new() { StaleValue = true, DocumentBefore = "before", DocumentAfter = "beforehello" };
        insertion.PasteTransportForTests = transport;
        result = await insertion.PasteAsync(target, "hello", true);
        Check(result.Inserted && transport.Pastes == 1 && transport.Enters == 1 && insertion.LastPasteConfirmed,
            "A stale ValuePattern can use exact before, after and final proof from the same TextPattern");
        transport = new() { UnsupportedReadback = true, DocumentAfter = "beforehello" };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(transport.Pastes == 1 && transport.Enters == 0, "Never mix the value baseline with a document read after paste");
        transport = new() { StaleValue = true, DocumentBefore = "before", DocumentAfter = "beforehello", DocumentFinal = "beforehell" };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(transport.Pastes == 1 && transport.Enters == 0, "Changed document text at the final guard withholds Enter");
        transport = new() { Partial = true, DocumentBefore = "before", DocumentAfter = "beforehello" };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(transport.Pastes == 1 && transport.Enters == 0, "A changed value that disagrees with the document cannot authorize Enter");
        transport = new() { Partial = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete message", true);
        Check(transport.Enters == 0 && transport.Pastes == 1, "Partial destination content cannot submit or trigger a second paste");
        insertion.ForegroundForTests = () => (target.Window, target.OwnerProcessId);
        current = null;
        transport = new() { OnDelay = _ => current = target };
        insertion.PasteTransportForTests = transport;
        result = await insertion.PasteAsync(target, "hello", false);
        Check(result.Inserted && transport.Pastes == 1 && insertion.LastPasteConfirmed, "A temporary pre-paste provider gap can recheck the exact original field");
        foreach (var requestEnter in new[] { false, true })
        {
            var checksAfterPaste = 0;
            transport = new()
            {
                AfterPaste = () => current = null,
                OnDelay = _ => { if (++checksAfterPaste == 2) current = target; }
            };
            insertion.PasteTransportForTests = transport;
            result = await insertion.PasteAsync(target, "hello", requestEnter);
            Check(result.Inserted && transport.Pastes == 1 && insertion.LastPasteConfirmed && transport.Enters == 0,
                "A post-paste provider gap can confirm the same field later without retrying paste or sending Enter");
            current = target;
        }
        transport = new()
        {
            AfterPaste = () => current = target with { RuntimeId = [3] },
            OnDelay = _ => { }
        };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(!insertion.LastPasteConfirmed && transport.Enters == 0, "A different editable field remains terminal even within the same foreground window");
        current = target;
        insertion.ForegroundForTests = () => ((nint)2, target.OwnerProcessId);
        var foregroundPolls = 0;
        transport = new()
        {
            AfterPaste = () => current = null,
            OnDelay = _ => { if (++foregroundPolls == 2) current = target; }
        };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        // Later delays only keep the unconfirmed draft on the clipboard; verification itself is over.
        Check(!insertion.LastPasteConfirmed && transport.Enters == 0 && insertion.LastPasteReadback == PasteReadback.FocusChanged && insertion.LastPasteCaptureGaps == 0,
            "An unavailable field in a changed foreground window ends verification immediately");
        insertion.ForegroundForTests = null;
        current = target;
        transport = new() { AfterPaste = () => current = target with { FocusEpoch = 1 } }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(transport.Enters == 0, "Focus change after paste prevents Enter"); current = target;
        transport = new(); transport.AfterPaste = () => transport.Sequence++; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(transport.Restores == 0 && transport.Enters == 0, "Owner copying new content wins and revokes pending send");
        using var cancel = new CancellationTokenSource(); transport = new() { AfterPaste = cancel.Cancel }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true, cancel.Token);
        Check(transport.Enters == 0 && transport.Restores == 1, "Cancellation after paste does not send and restores owned clipboard");
        transport = new(); insertion.PasteTransportForTests = transport; current = target with { RuntimeId = [4] };
        Check(!(await insertion.PasteAsync(target, "hello", true)).Inserted && transport.Saves == 0, "Wrong field refuses even a clipboard write"); current = target;
        transport = new(); insertion.PasteTransportForTests = transport;
        Check(!(await insertion.PasteAsync(target, new string('x', Sona.Core.DraftLimits.MaximumCharacters + 1), true)).Inserted && transport.Saves == 0, "Oversize paste has no side effects");
        transport = new() { AfterPaste = () => modifiers = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", true);
        Check(transport.Enters == 0, "Modifier change before final Enter prevents submission"); modifiers = false;
        transport = new(); insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "hello", false);
        Check(transport.Pastes == 1 && transport.Enters == 0, "Ordinary completed draft never submits");
        transport = new(); transport.BeforePasteRead = () => transport.Sequence++; insertion.PasteTransportForTests = transport;
        result = await insertion.PasteAsync(target, "hello", true);
        Check(!result.Inserted && transport.Payload == "" && transport.Restores == 0, "Copy during destination readback is preserved before any Sona clipboard write");
        transport = new() { UnsupportedReadback = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "finished draft", true, keepOnFailure: true);
        Check(transport.Enters == 1 && transport.Restores == 1 && !insertion.LastDraftOnClipboard, "Unreadable same-field paste sends and restores prior clipboard cleanly");
        transport = new() { Partial = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "finished draft", true, keepOnFailure: true);
        Check(transport.Enters == 0 && transport.Restores == 1 && !insertion.LastDraftOnClipboard, "Unconfirmed partial paste restores prior clipboard instead of replacing it with a speculative recovery copy");
        transport = new(); transport.AfterPaste = () => modifiers = true; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "pasted but not sent", true, keepOnFailure: true);
        Check(insertion.LastPasteConfirmed && transport.Enters == 0 && transport.Restores == 1 && !insertion.LastDraftOnClipboard,
            "Confirmed paste restores prior clipboard even when sending is withheld and recovery is enabled"); modifiers = false;
        transport=new();transport.AfterPaste=()=>transport.Sequence++;insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"finished draft",true,keepOnFailure:true);
        Check(transport.Restores==0 && !insertion.LastDraftOnClipboard,"New owner clipboard content wins over opted-in recovery");
        using var recoverCancel=new CancellationTokenSource();transport=new(){AfterPaste=recoverCancel.Cancel};insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"cancelled draft",true,recoverCancel.Token,keepOnFailure:true);
        Check(transport.Restores==1 && !insertion.LastDraftOnClipboard,"Cancellation restores prior clipboard even when recovery is enabled");
        transport=new();insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"complete draft",true,keepOnFailure:true);
        Check(transport.Enters==1 && transport.Restores==1 && !insertion.LastDraftOnClipboard && insertion.LastPasteConfirmed,"Verified successful send restores the prior clipboard");
        transport = new() { RestoreErrors = 2 }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete draft", false, keepOnFailure: true);
        Check(transport.Restores == 1 && transport.RestoreAttempts == 3 && !insertion.LastClipboardRestorationFailed,
            "A briefly busy clipboard is restored within the bounded retry budget");
        transport = new() { RestoreErrors = 3 }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete draft", false, keepOnFailure: true);
        Check(transport.Restores == 0 && transport.RestoreAttempts == 3 && insertion.LastClipboardRestorationFailed,
            "Persistent clipboard restoration failure is reported instead of silently claimed successful");
        transport = new() { NewCopyAtRestore = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete draft", false);
        Check(transport.Restores == 0 && transport.RestoreAttempts == 1 && !insertion.LastClipboardRestorationFailed,
            "A copy made inside the restoration boundary is preserved without a retry");
        transport = new() { StagePartial = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete draft", true, keepOnFailure: true);
        Check(transport.Pastes == 0 && transport.Enters == 0 && transport.Restores == 1 && !insertion.LastDraftOnClipboard,
            "Partial staging is restored and never mistaken for a ready recovery draft");
        transport = new() { RestorePartial = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete draft", false);
        Check(transport.Restores == 1 && transport.RestoreAttempts == 2 && !insertion.LastClipboardRestorationFailed,
            "Partial restoration retries only with its new owned sequence");
        transport=new(){Sequence=2,Partial=true};insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"finished draft",true,keepOnFailure:true,recoverySequence:1);
        Check(transport.Enters==0 && transport.Restores==1 && !insertion.LastDraftOnClipboard,"A newer copy before unconfirmed paste is restored instead of retained over by recovery");
        transport=new();insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"finished draft",false,requestSubmission:()=>true);
        Check(transport.Enters==1 && transport.Pastes==1,"Enter arriving during complete-paste verification sends once after proof");
        transport=new(){UnsupportedReadback=true};insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"finished draft",false,requestSubmission:()=>true);
        Check(transport.Enters==1,"Late queued Enter sends on verified same-field unreadable composer");
        transport=new(){Partial=true};insertion.PasteTransportForTests=transport;
        await insertion.PasteAsync(target,"finished draft",false,requestSubmission:()=>true);
        Check(transport.Enters==0,"Late queued Enter still cannot send on partial or unconfirmed readback");
        transport = new() { MaterializeOnCapture = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "delayed rendered copy", false);
        Check(transport.Pastes == 1 && transport.Restores == 1 && insertion.LastClipboardStatus == "Restored",
            "Materializing delayed clipboard data uses the captured sequence, then restores the original");
        transport = new() { RejectCapture = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "retained draft", true);
        Check(transport.Pastes == 0 && transport.Enters == 0 && insertion.LastClipboardStatus == "CaptureFailed",
            "Clipboard capture refusal is visible in content-free delivery diagnostics");
        transport = new() { RejectCapture = true, RejectUnsupportedFormat = "0xC999:Embedded Object", UnicodeAccepted = uint.MaxValue }; insertion.PasteTransportForTests = transport;
        result = await insertion.PasteAsync(target, "Complete fallback draft", true, keepOnFailure: true);
        Check(result.Inserted && transport.UnicodeCalls == 1 && transport.Pastes == 0 && transport.Sets == 0 && transport.RestoreAttempts == 0 && transport.Enters == 1,
            "Capture failure sends one complete Unicode batch and one verified Enter without clipboard mutation");
        Check(insertion.LastDeliveryRoute == "UnicodeBatch" && insertion.LastUnicodeAttempted && insertion.LastUnicodeConfirmed && !insertion.LastPasteRequested && !insertion.LastPasteConfirmed && !insertion.LastDraftOnClipboard && insertion.LastClipboardFailureCode == "UnsupportedFormat" && insertion.LastClipboardUnsupportedFormat == "0xC999:Embedded Object",
            "Unicode route, confirmation and bounded capture reason do not claim clipboard paste and preserve unsupported format label");
        foreach (uint accepted in new uint[] { 0, 1, 6 })
        {
            transport = new() { RejectCapture = true, UnicodeAccepted = accepted }; insertion.PasteTransportForTests = transport;
            result = await insertion.PasteAsync(target, "Complete fallback draft", true, keepOnFailure: true);
            Check(transport.UnicodeCalls == 1 && transport.Enters == 0 && transport.Pastes == 0 && transport.Sets == 0 && transport.RestoreAttempts == 0 && insertion.LastUnicodeAttempted && !insertion.LastUnicodeConfirmed && !insertion.LastDraftOnClipboard && result.Inserted == (accepted != 0),
                "Zero or partial Unicode acceptance permanently withholds Enter, retry and recovery");
        }
        transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue, UnsupportedReadback = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Unconfirmed fallback draft", true, keepOnFailure: true);
        Check(transport.UnicodeCalls == 1 && transport.Enters == 0 && transport.Sets == 0 && !insertion.LastUnicodeConfirmed && !insertion.LastPasteRequested,
            "Missing Unicode readback never sends or copies a recovery draft");
        transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue, OnCaptureFailure = () => current = target with { RuntimeId = [77] } }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Wrong target fallback", true);
        Check(transport.UnicodeCalls == 0 && transport.Enters == 0, "Capture exception reentrancy cannot send Unicode to a different field"); current = target;
        transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue, OnCaptureFailure = () => modifiers = true }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Held modifier fallback", true);
        Check(transport.UnicodeCalls == 0 && transport.Enters == 0, "Changed modifiers after capture refusal prevent Unicode output"); modifiers = false;
        transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue }; transport.OnCaptureFailure = () => transport.HeldEnter = true; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Held Enter fallback", true);
        Check(transport.UnicodeCalls == 0 && transport.Enters == 0, "Held Enter after capture refusal prevents Unicode output");
        using (var fallbackCancel = new CancellationTokenSource())
        {
            transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue, OnCaptureFailure = fallbackCancel.Cancel }; insertion.PasteTransportForTests = transport;
            bool cancelled = false; try { await insertion.PasteAsync(target, "Cancelled fallback", true, fallbackCancel.Token); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && transport.UnicodeCalls == 0 && transport.Enters == 0 && transport.Sets == 0, "Cancellation after capture failure prevents all output");
        }
        foreach (string guarded in new[] { "first\nsecond", "first\tsecond", new string('x', 6001) })
        {
            transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue }; insertion.PasteTransportForTests = transport;
            await insertion.PasteAsync(target, guarded, true);
            Check(transport.UnicodeCalls == 0 && transport.Enters == 0 && transport.Sets == 0, "Multiline, control and overlong drafts cannot use Unicode fallback");
        }
        transport = new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue, AfterUnicode = () => current = target with { RuntimeId = [88] } }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Focus moves after Unicode", true);
        Check(transport.UnicodeCalls == 1 && transport.Enters == 0, "Focus change after Unicode prevents Enter without retry"); current = target;
        transport = new() { StagePartial = true, UnicodeAccepted = uint.MaxValue }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Never switch after mutation", true);
        Check(transport.UnicodeCalls == 0 && transport.Enters == 0 && transport.RestoreAttempts > 0, "A partially mutated clipboard can only restore, never switch to Unicode input");
        transport = new() { UnicodeAccepted = uint.MaxValue, BeforePasteRead = () => throw new System.Runtime.InteropServices.ExternalException("Synthetic provider failure") }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "Never switch after successful capture", true);
        Check(transport.UnicodeCalls == 0 && transport.Pastes == 0 && transport.Enters == 0, "Only capture failure qualifies fallback, not later readback/preparation errors");
        var packetText = "\u00e9\u6c34\U0001F600";
        var packets = Insertion.UnicodePacketsForTests(packetText);
        Check(packets.Length == packetText.Length * 2 && packets.Select((packet, index) => packet.Key == 0 && packet.Scan == packetText[index / 2] && packet.Flags == (index % 2 == 0 ? 4u : 6u)).All(value => value),
            "Unicode fallback constructs one exact UTF-16 down/up batch with no virtual navigation or Enter keys");
        Check(Insertion.PasteKeysForTests().Select(key => (key.Key, key.Flags)).SequenceEqual(new (ushort, uint)[] { (0x11, 0), (0x56, 0), (0x56, 2), (0x11, 2) }) && Insertion.PasteKeysForTests().Concat(packets).All(key => key.Extra == Hotkeys.OwnKey),
            "Sona presses Ctrl+V once and marks every key of its own");
        current = target with { FocusEpoch = 99 };
        transport = new() { UnsupportedReadback = true }; insertion.PasteTransportForTests = transport;
        result = await insertion.PasteAsync(target, "focus epoch guard", true);
        Check(!result.Inserted && transport.Pastes == 0 && transport.Enters == 0, "Pre-paste focus epoch drift withholds paste even on same runtime identity");
        current = target;
        transport = new() { UnsupportedReadback = true, OnDelay = ms => { if (ms == 180) current = target with { FocusEpoch = 100 }; } };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "epoch during settle", true);
        Check(transport.Pastes == 1 && transport.Enters == 0, "Focus epoch change during unreadable settle withholds Enter");
        current = target;
        transport = new() { UnsupportedReadback = true, OnDelay = ms => { if (ms == 180) modifiers = true; } };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "held mod during settle", true);
        Check(transport.Pastes == 1 && transport.Enters == 0, "Modifier held during unreadable settle still withholds Enter");
        modifiers = false;
        transport = new() { UnsupportedReadback = true, OnDelay = ms => { if (ms == 180) current = target with { RuntimeId = [99] }; } };
        insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "different field during settle", true);
        Check(transport.Pastes == 1 && transport.Enters == 0, "Moving to a different field during unreadable settle withholds Enter");
        current = target;

        // An app can open another chat in the same box without moving focus, a moment
        // after a click or key. Here time only passes while Sona itself pauses.
        bool clicked = false, page = true; long now = 1_000_000, keyAt = 0; var paused = 0; var looks = 0;
        insertion.ClickedForTests = () => { var was = clicked; clicked = false; return (was, false); };
        insertion.CommandPressedAt = () => keyAt; insertion.ClockForTests = () => now;
        async Task<bool> PasteOnPage(FakePaste next, bool submit = false, Func<bool>? samePage = null, long? copiedAt = null)
        {
            page = true; paused = looks = 0; insertion.PasteTransportForTests = transport = next;
            var also = next.OnDelay; next.OnDelay = ms => { now += ms; if (next.Saves == 0) paused += ms; also?.Invoke(ms); };
            return (await insertion.PasteAsync(target, "complete draft", submit, samePage: samePage ?? (() => page), copiedAt: copiedAt)).Inserted;
        }
        Check(await PasteOnPage(new(), submit: true) && transport.Pastes == 1 && transport.Enters == 1 && paused == 0 && !insertion.LastRefusedBeforeInput, "On the right page the paste starts at once");
        clicked = true;
        Check(await PasteOnPage(new(), submit: true) && transport.Pastes == 1 && transport.Enters == 1 && paused == 500, "A click gets half a second to take effect, then the draft goes in");
        keyAt = now - 200;
        Check(await PasteOnPage(new()) && transport.Pastes == 1 && paused == 300, "A key gets the same time, counted from when it was pressed");
        clicked = true;
        Check(!await PasteOnPage(new() { OnDelay = _ => page = false }) && transport.Sets == 0 && transport.Pastes == 0 && insertion.LastRefusedBeforeInput && insertion.LastPageChanged, "Another page that opens during this pause refuses the paste, and Sona knows why");
        keyAt = now - 200;
        Check(await PasteOnPage(new(), submit: true, copiedAt: now - 100) && transport.Pastes == 1 && transport.Enters == 1, "A key from before the draft was copied does not matter");
        clicked = true;
        Check(!await PasteOnPage(new() { OnDelay = _ => { if (paused == 250) keyAt = now; } }, copiedAt: now) && transport.Sets == 0 && transport.Pastes == 0 && insertion.LastRefusedBeforeInput && !insertion.LastPageChanged, "A key after the draft was copied may have pasted it, so it does not go in again");
        now += 5_000;
        insertion.ClickedForTests = () => (true, false);
        Check(!await PasteOnPage(new()) && transport.Pastes == 0 && paused == 1_000 && insertion.LastRefusedBeforeInput, "A mouse button that stays down refuses the paste after a second");
        insertion.ClickedForTests = null;
        Check(!await PasteOnPage(new() { OnDelay = _ => keyAt = now }) && transport.Pastes == 0 && paused == 1_000 && insertion.LastRefusedBeforeInput, "Typing that goes on for a second refuses the paste too");
        now += 5_000;
        insertion.ClickedForTests = () => { var was = clicked; clicked = false; return (was, false); };
        current = target with { RuntimeId = [99] };
        Check(!await PasteOnPage(new(), samePage: () => false) && !insertion.LastPageChanged, "Without the focus in the box, it is the focus that changed and not the page");
        current = target;
        Check(!await PasteOnPage(new() { BeforePasteRead = () => page = false }, submit: true) && transport.Sets == 0 && transport.Pastes == 0 && transport.Enters == 0 && insertion.LastRefusedBeforeInput, "Another page in the same box refuses before the clipboard is touched");
        foreach (var press in new Action[] { () => clicked = true, () => keyAt = ++now })
        {
            Check(!await PasteOnPage(new() { BeforePasteRead = press }) && transport.Sets == 0 && transport.Pastes == 0 && insertion.LastRefusedBeforeInput, "A click or key while Sona prepares the paste refuses it");
            Check(!await PasteOnPage(new() { OnStage = press }) && transport.Sets == 1 && transport.Pastes == 0 && transport.Restores == 1 && insertion.LastRefusedBeforeInput && insertion.LastClipboardStatus == "Restored", "A click or key right before the paste refuses it and restores the clipboard");
        }
        Check(insertion.LastClipboardRestored == (1u, transport.Sequence), "A stopped attempt tells which clipboard numbers are its own");
        Check(!await PasteOnPage(new() { OnStage = () => clicked = true, NewCopyAtRestore = true }) && insertion.LastClipboardRestored == null, "A copy that the owner makes during the attempt is not one of them");
        modifiers = true;
        Check(!await PasteOnPage(new() { OnDelay = _ => { if (modifiers) clicked = true; else page = false; modifiers = false; } }) && transport.Pastes == 0 && insertion.LastRefusedBeforeInput, "A click while a key is still held gets the same time");
        foreach (var direct in new[] { false, true })
            Check(!await PasteOnPage(direct ? new() { RejectCapture = true, UnicodeAccepted = uint.MaxValue } : new(), samePage: () => ++looks < 2) && looks == 2 && transport.Pastes == 0 && transport.UnicodeCalls == 0 && insertion.LastRefusedBeforeInput, "The page is read once more right before the text goes in");
        Check(insertion.LastClipboardRestored == null, "Without a clipboard change there are no such numbers");
        Check(await PasteOnPage(new() { AfterPaste = () => keyAt = ++now }, submit: true) && transport.Pastes == 1 && transport.Enters == 1, "Keys that another program makes of Sona's Ctrl+V are not the owner's");
        foreach (var (unreadable, direct) in new[] { (false, false), (true, false), (false, true) })
        {
            Action? after = null;
            FakePaste Next(Action? press = null) { after = press; return new() { UnsupportedReadback = unreadable, RejectCapture = direct, UnicodeAccepted = uint.MaxValue, OnDelay = _ => { if (transport.Pastes + transport.UnicodeCalls > 0) after?.Invoke(); } }; }
            Check(await PasteOnPage(Next(), submit: true) && transport.Pastes + transport.UnicodeCalls == 1 && transport.Enters == 1, "With no other key or click, Enter follows");
            Check(await PasteOnPage(Next(() => keyAt = now), submit: true) && transport.Pastes + transport.UnicodeCalls == 1 && transport.Enters == 0, "A shortcut after the draft went in withholds Enter, because it can open another chat a moment later");
        }
        foreach (var unreadable in new[] { false, true })
        {
            Check(await PasteOnPage(new() { UnsupportedReadback = unreadable, AfterPaste = () => page = false }, submit: true) && transport.Pastes == 1 && transport.Enters == 0 && !insertion.LastRefusedBeforeInput, "Another page after the paste withholds Enter");
            Check(await PasteOnPage(new() { UnsupportedReadback = unreadable, AfterPaste = () => clicked = true }, submit: true) && transport.Pastes == 1 && transport.Enters == 0, "A click after the paste withholds Enter");
        }
        clicked = true; keyAt = now; paused = 0;
        transport = new() { OnStage = () => { clicked = true; keyAt = ++now; }, OnDelay = ms => { now += ms; if (transport.Saves == 0) paused += ms; } }; insertion.PasteTransportForTests = transport;
        await insertion.PasteAsync(target, "complete draft", true);
        Check(transport.Pastes == 1 && transport.Enters == 1 && paused == 0 && clicked, "Without a known page nothing changes, nothing pauses and no mouse button is read");
        insertion.ClickedForTests = null; insertion.CommandPressedAt = null; insertion.ClockForTests = null;

        // A slow app reads the clipboard late, so an unconfirmed paste keeps the draft there.
        current = target;
        async Task<FakePaste> Held(FakePaste next, bool enter, CancellationToken token = default) { current = target; insertion.PasteTransportForTests = next; await insertion.PasteAsync(target, "complete draft", enter, token); return next; }
        var held = await Held(new() { UnsupportedReadback = true }, false);
        Check(held.Restores == 1 && held.WaitedAtRestore >= 2500, "An unconfirmed paste keeps the draft on the clipboard for at least 2.5 seconds");
        var moved = new FakePaste(); moved.AfterPaste = () => current = target with { RuntimeId = [3] }; held = await Held(moved, true);
        Check(held.Restores == 1 && held.Enters == 0 && held.WaitedAtRestore >= 2500, "A focus change right after Ctrl+V does not bring the old clipboard back early");
        using (var escape = new CancellationTokenSource())
        {
            var pressed = new FakePaste(); pressed.AfterPaste = () => escape.Cancel(); held = await Held(pressed, false, escape.Token);
            Check(held.Restores == 1 && held.WaitedAtRestore >= 2500, "Esc right after Ctrl+V does not bring the old clipboard back early");
        }
        held = await Held(new() { UnsupportedReadback = true }, true);
        Check(held.Enters == 1 && held.WaitedAtEnter == 1380 && held.Restores == 1 && held.WaitedAtRestore >= 2500, "Enter in an unreadable box keeps its time, and the old clipboard comes back only later");
        held = await Held(new(), true);
        Check(held.Enters == 1 && held.WaitedAtRestore == 100, "A confirmed paste restores the clipboard as early as before");
        var copied = new FakePaste { UnsupportedReadback = true }; copied.OnDelay = _ => { if (copied.Waited == 400) copied.Sequence++; }; held = await Held(copied, false);
        Check(held.Restores == 0 && held.RestoreAttempts == 0 && held.Waited == 1200, "A copy by the owner ends the wait and stays on the clipboard");
        // The old clipboard of an unconfirmed paste comes back later, so the paste itself is over at once.
        var slowApp = new TaskCompletionSource();
        var slow = new FakePaste { UnsupportedReadback = true, HeldBack = slowApp.Task };
        var pasting = Held(slow, false);
        Check(pasting.IsCompleted && slow.Restores == 0 && !insertion.ClipboardReturn.IsCompleted && insertion.OwnersSequence(slow.Sequence) == 1,
            "An unconfirmed paste returns while the draft stays on the clipboard, which still counts as the owner's");
        var following = new FakePaste();
        var next = Held(following, false);
        Check(!next.IsCompleted && following.Saves == 0, "The next paste waits, so it never keeps the earlier draft as the old clipboard");
        slowApp.SetResult(); await pasting; await next;
        Check(slow.Restores == 1 && following is { Saves: 1, Pastes: 1, Restores: 1 } && insertion.ClipboardReturn.IsCompleted, "The next paste starts once the old clipboard is back");
        slowApp = new(); slow = new() { UnsupportedReadback = true, HeldBack = slowApp.Task };
        pasting = Held(slow, false);
        slow.Sequence++; slowApp.SetResult(); await pasting; await insertion.ClipboardReturn;
        Check(slow.RestoreAttempts == 0, "A copy by the owner while the old clipboard waits stays on the clipboard");
        var told = 0; insertion.LateRestoreFailed = () => told++;
        var busy = new FakePaste { UnsupportedReadback = true, RestoreErrors = 3 };
        await Held(busy, false); await insertion.ClipboardReturn;
        Check(told == 0 && busy.Restores == 1 && !insertion.LastClipboardRestorationFailed, "An app that holds the clipboard for a moment does not cost the owner's old content");
        await Held(new() { UnsupportedReadback = true, RestoreErrors = 100 }, false); await insertion.ClipboardReturn;
        Check(told == 1 && insertion.LastClipboardRestorationFailed, "A restore that fails after the paste returned is still reported");
        return count;
    }
    private sealed class FakePaste : ICompletedDraftTransport
    {
        public int Saves, Pastes, Enters, Restores, RestoreErrors, RestoreAttempts, Sets, UnicodeCalls; public uint Sequence = 1;
        public uint? UnicodeAccepted;
        public int Waited, WaitedAtEnter = -1, WaitedAtRestore = -1;
        public bool HeldEnter;
        public Task? HeldBack;
        public string Payload = ""; public bool UnsupportedReadback, Partial, StaleValue, NewCopyAtRestore, StagePartial, RestorePartial, MaterializeOnCapture, RejectCapture;
        public string? DocumentBefore, DocumentAfter, DocumentFinal, RejectUnsupportedFormat;
        private int documentReadsAfterPaste;
        public Action? AfterPaste, BeforePasteRead, OnCaptureFailure, AfterUnicode, OnStage;
        public Action<int>? OnDelay;
        public string? LastClipboardUnsupportedFormat => RejectCapture ? RejectUnsupportedFormat : null;
        public object SaveClipboard() { Saves++; if (RejectCapture) { OnCaptureFailure?.Invoke(); throw new System.Runtime.InteropServices.ExternalException("Clipboard contains a format that cannot be safely preserved."); } if (MaterializeOnCapture) Sequence++; return "private prior formats"; }
        public ClipboardChange SetClipboard(object? previous, string text) { Sets++; OnStage?.Invoke(); Payload = text; return new(StagePartial ? ClipboardChangeStatus.FailedOwnedPartial : ClipboardChangeStatus.Staged, ++Sequence); }
        public uint ClipboardSequence => Sequence;
        public ClipboardChange RestoreClipboard(object? previous, uint expectedSequence)
        {
            RestoreAttempts++; WaitedAtRestore = Waited;
            if (expectedSequence != Sequence) throw new Exception("Stale restore sequence");
            if (NewCopyAtRestore) return new(ClipboardChangeStatus.OwnershipChanged, ++Sequence);
            if (RestorePartial) { RestorePartial = false; return new(ClipboardChangeStatus.FailedOwnedPartial, ++Sequence); }
            if (RestoreErrors-- > 0) throw new System.Runtime.InteropServices.COMException("Synthetic clipboard lock");
            if ((string?)previous != "private prior formats") throw new Exception("Clipboard snapshot changed");
            Restores++; return new(ClipboardChangeStatus.Restored, Sequence);
        }
        public bool Paste() { Pastes++; AfterPaste?.Invoke(); return true; }
        public uint Unicode(string text) { UnicodeCalls++; Payload = text; AfterUnicode?.Invoke(); return UnicodeAccepted == uint.MaxValue ? (uint)text.Length * 2 : UnicodeAccepted ?? 0; }
        public bool Enter() { Enters++; WaitedAtEnter = Waited; return true; }
        public bool EnterHeld => HeldEnter;
        public string? ReadText(DraftTarget target) { if (Pastes == 0 && UnicodeCalls == 0) BeforePasteRead?.Invoke(); return UnsupportedReadback ? null : Pastes == 0 && UnicodeCalls == 0 || StaleValue ? "before" : Partial ? "partial" : Payload; }
        public string? ReadDocumentText(DraftTarget target) => Pastes == 0 ? DocumentBefore
            : ++documentReadsAfterPaste == 1 ? DocumentAfter : DocumentFinal ?? DocumentAfter;
        public Task Delay(int milliseconds) { if (Pastes > 0) Waited += milliseconds; OnDelay?.Invoke(milliseconds); return Waited > 1200 && HeldBack != null ? HeldBack : Task.CompletedTask; }
    }
}
