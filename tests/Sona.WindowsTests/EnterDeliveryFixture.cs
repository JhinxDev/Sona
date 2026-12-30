using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using NAudio.Wave;
using Sona.App;
using Sona.App.Audio;
using Sona.App.Windows;
using Sona.Core;

internal static class EnterDeliveryFixture
{
    public static object Run(string output)
    {
        output=Path.GetFullPath(output);if(Directory.Exists(output))throw new IOException("Use fresh fixture output.");Directory.CreateDirectory(output);
        var prior=Environment.GetEnvironmentVariable("SONA_DATA");Environment.SetEnvironmentVariable("SONA_DATA",Path.Combine(output,"profile"));
        new Preferences{SoundEffects=false,EnterToSend=true,AutoInsert=true,PasteCompletedDraft=true,CopyOnInsertionFailure=true}.Save(Path.Combine(output,"profile","preferences.json"));
        var checks=new List<string>();var failures=new List<string>();
        void Check(bool ok,string name){(ok?checks:failures).Add(name);}
        var thread=new Thread(()=>{
            var app=new ThemeResourceTestApplication();app.InitializeComponent();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async()=>{
                MainWindow? window=null;
                try{
                    var original=new DraftTarget(12345,Environment.ProcessId,[1,2,3],0);DraftTarget? current=original;
                    (nint Window,int Owner) foreground=(original.Window,original.OwnerProcessId);
                    Action? captureSideEffect = null;
                    using var insertion=new Insertion(() => { captureSideEffect?.Invoke(); return current; },()=>false,_=>throw new Exception("Unicode input must never run"));
                    typeof(Insertion).GetProperty("ForegroundForTests",BindingFlags.Instance|BindingFlags.NonPublic)?.SetValue(insertion,(Func<(nint Window,int Owner)>)(()=>foreground));
                    window=new MainWindow(["--test-ui"],insertion);window.PreparationForTests=_=>Task.CompletedTask;
                    var input=new Capture();window.RecorderForTests=()=>new Recorder(_=>input);
                    var copied="";window.ClipboardForTests=text=>copied=text;
                    window.ClipboardSequenceForTests=()=>1;
                    var finish=typeof(MainWindow).GetMethod("FinishAndSendShortcut",BindingFlags.Instance|BindingFlags.NonPublic)!;
                    var admission=typeof(MainWindow).GetMethod("ReadSubmitFocusEpoch",BindingFlags.Instance|BindingFlags.NonPublic);
                    var operation=typeof(MainWindow).GetField("operation",BindingFlags.Instance|BindingFlags.NonPublic)!;
                    var pending=(PendingSubmission)typeof(MainWindow).GetField("pendingSubmission",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
                    var context=(RecordingDestinationContext)typeof(MainWindow).GetField("destinationContext",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
                    var settings=(Preferences)typeof(MainWindow).GetField("preferences",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
                    bool ShowsNotice(string title) =>
                        ((FrameworkElement)window.OverlayForTests.FindName("NoticeDisplay")).Visibility == Visibility.Visible &&
                        ((System.Windows.Controls.TextBlock)window.OverlayForTests.FindName("NoticeTitle")).Text == title;
                    var pcm=new byte[64000];for(var i=1;i<pcm.Length;i+=2)pcm[i]=8;
                    foreach(var change in new[]{"epoch","field","unavailable","departure-return","between-hook-and-ui","unreadable-composer","unconfirmed-no-backup","valid","pasted-send-held","pasted-focus-changed","unicode-valid","unicode-zero","unicode-partial","unicode-unconfirmed","unicode-send-held"}){
                        current=original;foreground=(original.Window,original.OwnerProcessId);copied="";input=new Capture();
                        settings.CopyOnInsertionFailure = change is not ("unconfirmed-no-backup" or "unreadable-composer");
                        var paste=new FakeDelivery{CaptureFails=change.StartsWith("unicode-"), UnicodeResult=change=="unicode-zero"?0u:change=="unicode-partial"?2u:null, HoldAfterPaste=change is "pasted-send-held" or "unicode-send-held", Unreadable=change is "unreadable-composer" or "unicode-unconfirmed", Partial=change=="unconfirmed-no-backup"};insertion.PasteTransportForTests=paste;window.ClipboardSequenceForTests=()=>paste.Sequence;
                        if(change=="pasted-focus-changed")paste.AfterPastedRead=()=>{current=original with{FocusEpoch=1};context.Observe(new ActiveApplication(original.Window,original.OwnerProcessId,"Original",1));};
                        var recognition=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                        window.RecognitionForTests=(_,token)=>recognition.Task.WaitAsync(token);
                        Check(await window.BeginForTestsAsync(),change+": begins only fake capture");input.Emit(pcm);
                        var historyWrites = 0; var historyBeforeSend = false;
                        settings.KeepHistory = change == "valid";
                        window.HistorySaveForTests = () => { historyWrites++; historyBeforeSend |= paste.Enters == 0; };
                        if(change=="epoch")current=original with{FocusEpoch=1};
                        if(change=="field")current=original with{RuntimeId=[7]};
                        if(change=="unavailable")current=null;
                        if(change=="departure-return"){
                            context.Observe(new ActiveApplication(67890,Environment.ProcessId,"Other",1));
                            context.Observe(new ActiveApplication(original.Window,original.OwnerProcessId,"Original",2));
                        }
                        var enterStamp = admission?.Invoke(window, null) as long?;
                        Check(enterStamp.HasValue,change+": exact foreground window admits Enter without granting insertion");
                        if(change=="between-hook-and-ui")current=original with{FocusEpoch=1};
                        finish.Invoke(window, [enterStamp ?? -1]);await Task.Delay(10);
                        Check(window.SessionForTests==SessionState.Transcribing&&input.Disposed,change+": Enter stops capture before recognition completes");
                        Check(paste.Pastes==0&&paste.Enters==0,change+": no partial result reaches the composer");
                        if(window.SessionForTests==SessionState.Recording){window.CancelForTests();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);recognition.TrySetResult("Fixture final text.");continue;}
                        recognition.SetResult("The complete final fixture draft.");await ((Task)operation.GetValue(window)!);
                        if(change.StartsWith("unicode-"))
                        {
                            Check(paste.Unicodes==1 && paste.Pastes==0 && copied=="" && paste.Clipboard=="fixture prior clipboard" && paste.Sequence==1,
                                change+": direct insertion never pastes, copies recovery or changes clipboard");
                            var delivery=typeof(MainWindow).GetField("lastDelivery",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
                            using var json=JsonDocument.Parse(JsonSerializer.Serialize(delivery));
                            var facts=json.RootElement;
                            Check(facts.GetProperty("UnicodeAttempted").GetBoolean() && !facts.GetProperty("PasteRequested").GetBoolean() && facts.GetProperty("PasteReadback").GetString()=="NotRequested" && facts.GetProperty("DeliveryRoute").GetString()=="UnicodeBatch",
                                change+": diagnostics distinguish direct input from clipboard paste");
                            var confirmed=change is "unicode-valid" or "unicode-send-held";
                            Check(facts.GetProperty("UnicodeConfirmed").GetBoolean()==confirmed && !facts.GetProperty("ClipboardRecovery").GetBoolean(),
                                change+": confirmation and recovery reflect actual delivery");
                            if(change=="unicode-valid")
                                Check(paste.Enters==1 && facts.GetProperty("Outcome").GetString()=="Sent" && window.SessionForTests==SessionState.Inserted,
                                    "Clipboard capture refusal still delivers one complete draft and one Enter");
                            else
                                Check(paste.Enters==0 && ShowsNotice(confirmed?"Draft inserted":"Check the draft"),
                                    change+": no send and clear review guidance after incomplete or withheld delivery");
                        }
                        else if(change is "pasted-send-held" or "pasted-focus-changed")
                        {
                            Check(paste.Pastes==1&&paste.Enters==0&&insertion.LastPasteConfirmed,"Full paste is distinct from withheld send");
                            Check(paste.Clipboard == "fixture prior clipboard", "A completed paste preserves the previous clipboard even if Enter is withheld");
                            Check(((System.Windows.Controls.TextBlock)window.OverlayForTests.FindName("CapsuleLabel")).Text=="Draft pasted"&& !((System.Windows.Controls.TextBlock)window.FindName("StatusDetail")).Text.Contains("Ctrl+V")&& !((System.Windows.Controls.TextBlock)window.OverlayForTests.FindName("CapsuleHint")).Text.Contains("Ctrl+V"),"Confirmed pasted draft never tells the owner to paste it a second time");
                        }
                        else if(change=="unreadable-composer")
                        {
                            Check(paste.Pastes==1&&paste.Enters==1&&paste.Clipboard=="fixture prior clipboard"&&window.SessionForTests==SessionState.Inserted,"Verified same-field unreadable composer sends once and restores prior clipboard");
                        }
                        else if(change=="unconfirmed-no-backup")
                        {
                            Check(paste.Pastes==1&&paste.Enters==0&&ShowsNotice("Check the draft"),"Unconfirmed partial paste warns even when clipboard recovery is off");
                            Check(paste.Clipboard=="fixture prior clipboard","A warning does not require leaving the draft on the clipboard");
                        }
                        else if(change=="valid")
                        {
                            Check(paste.Pastes==1&&paste.Enters==1&&paste.Payload=="The complete final fixture draft.","Unchanged field receives one complete draft and one send");
                            Check(historyWrites == 1 && !historyBeforeSend, "History persists once after paste and Enter instead of delaying delivery");
                            var lastIssue=typeof(MainWindow).GetField("lastRetainedDelivery",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(window);
                            Check(JsonSerializer.Serialize(lastIssue).Contains("PasteUnconfirmed"),"A successful send preserves the previous failed delivery classification");
                        }
                        else
                        {
                            Check(paste.Pastes==0&&paste.Enters==0&&window.SessionForTests==SessionState.Ready,"Changed or unavailable destination retains complete text with zero output: "+change);
                            Check(ShowsNotice("Draft copied"),"A refusal before any paste gives copy guidance without a duplicate-paste warning: "+change);
                        }
                    }
                    window.HistorySaveForTests = null; settings.KeepHistory = false;
                    current=original;foreground=(67890,original.OwnerProcessId);
                    Check(admission?.Invoke(window,null) == null,"Different foreground HWND leaves native Enter alone");
                    foreground=(original.Window,original.OwnerProcessId+1);
                    Check(admission?.Invoke(window,null) == null,"Different HWND owner leaves native Enter alone");
                    var gesture=new HoldGesture();gesture.Key(0xA2,true,0,toggle:true);var admitted=gesture.Key(0x5B,true,1,toggle:true);gesture.ConsumeToggle(admitted.Generation);gesture.Key(0x5B,false,2);gesture.Key(0xA2,false,3);
                    var enter=gesture.Key(13,true,4,finishOnEnter:true);
                    Check(enter.Suppress&&enter.Submit&&gesture.Key(13,true,5,finishOnEnter:false).Suppress&&gesture.Key(13,false,6,finishOnEnter:false).Suppress,"Consumed Enter repeats/up stay swallowed after destination movement");
                    current=original;foreground=(original.Window,original.OwnerProcessId);input=new Capture();
                    var pendingRecognition=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.RecognitionForTests=(_,token)=>pendingRecognition.Task.WaitAsync(token);await window.BeginForTestsAsync();input.Emit(pcm);
                    var pendingPaste=new FakeDelivery();insertion.PasteTransportForTests=pendingPaste;
                    var stopping=window.StopForTestsAsync();finish.Invoke(window,[insertion.FocusEpoch]);
                    Check(pending.IsRequested,"Enter dispatched after capture stopped attaches to the pending complete result");
                    pendingRecognition.SetResult("The complete queued fixture draft.");await stopping;
                    Check(pendingPaste.Pastes==1&&pendingPaste.Enters==1,"Raced Enter is sent once only after the final result");
                    var observation=typeof(MainWindow).GetField("lastDelivery",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(window);
                    var metadata=JsonSerializer.Serialize(observation);
                    Check(observation!=null&&!metadata.Contains("fixture draft",StringComparison.OrdinalIgnoreCase),"Last delivery diagnostics contain classification without transcript text");
                    foreach (var change in new[] { "original-field", "different-field", "unavailable-at-enter", "after-enter", "during-recognition", "hold-release", "cancel-during-capture" })
                    {
                        original = original with { FocusEpoch = insertion.FocusEpoch };
                        current = original;
                        foreground = (original.Window, original.OwnerProcessId);
                        input = new Capture();
                        var draft = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                        window.RecognitionForTests = (_, token) => draft.Task.WaitAsync(token);
                        var paste = new FakeDelivery();
                        insertion.PasteTransportForTests = paste;
                        window.ClipboardSequenceForTests = () => paste.Sequence;
                        Check(await window.BeginForTestsAsync(), change + ": begins only fake capture");
                        input.Emit(pcm);

                        // Leave the original top-level window, then return while
                        // hands-free recording is still running.
                        insertion.ObserveFocusEvent(0, 0);
                        context.Observe(new ActiveApplication(67890, original.OwnerProcessId + 1, "Other", insertion.FocusEpoch));
                        insertion.ObserveFocusEvent(0, 0);
                        current = original with { FocusEpoch = insertion.FocusEpoch };
                        if (change == "different-field") current = current with { RuntimeId = [8] };
                        context.Observe(new ActiveApplication(original.Window, original.OwnerProcessId, "Original", insertion.FocusEpoch));
                        var enterEpoch = admission?.Invoke(window, null) as long?;
                        Check(enterEpoch == insertion.FocusEpoch, change + ": Enter carries the focus stamp from the gesture");
                        if (change == "after-enter")
                        {
                            insertion.ObserveFocusEvent(0, 0);
                            current = current with { FocusEpoch = insertion.FocusEpoch };
                        }
                        if (change == "unavailable-at-enter") current = null;
                        if (change == "cancel-during-capture")
                            captureSideEffect = () =>
                            {
                                captureSideEffect = null;
                                typeof(MainWindow).GetMethod("Cancel", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                            };
                        Task completed;
                        if (change == "hold-release") completed = window.StopForTestsAsync();
                        else
                        {
                            finish.Invoke(window, [enterEpoch ?? -1]);
                            completed = (Task)operation.GetValue(window)!;
                        }
                        if (change == "unavailable-at-enter") current = original with { FocusEpoch = insertion.FocusEpoch };
                        if (change == "during-recognition")
                        {
                            insertion.ObserveFocusEvent(0, 0);
                            current = original with { FocusEpoch = insertion.FocusEpoch };
                        }
                        var fullDraft = string.Join(" ", Enumerable.Repeat("The complete original composer fixture draft.", 30));
                        draft.SetResult(fullDraft);
                        await completed;

                        if (change == "original-field")
                        {
                            Check(paste.Pastes == 1 && paste.Enters == 1 && paste.Payload.Replace("\n\n", " ", StringComparison.Ordinal) == fullDraft,
                                "Explicit Enter can confirm the exact original field after returning to its window");
                            var delivery = JsonSerializer.SerializeToElement(
                                typeof(MainWindow).GetField("lastDelivery", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(window));
                            Check(delivery.GetProperty("EnterTargetReconfirmed").GetBoolean() &&
                                delivery.GetProperty("CapturedFocusEpoch").GetInt64() == original.FocusEpoch,
                                "Diagnostics preserve the original focus stamp and record that Enter reconfirmed the target");
                        }
                        else if (change == "cancel-during-capture")
                            Check(paste.Pastes == 0 && paste.Enters == 0 && window.SessionForTests == SessionState.Cancelled && !context.IsRecordingContext,
                                "Cancellation during the accessibility check cannot restore a recording destination");
                        else
                            Check(paste.Pastes == 0 && paste.Enters == 0 && window.SessionForTests == SessionState.Ready,
                                change + ": no automatic delivery after losing the recording destination");
                    }
                    // The real failure starts with an unavailable field, not a
                    // captured field that disappears later. Stopping belongs to
                    // the recording window; output still needs a proven editor.
                    original = original with { FocusEpoch = insertion.FocusEpoch };
                    current = original; foreground = (original.Window, original.OwnerProcessId);
                    window.TargetCaptureForTests = () => new(null, TargetCaptureStatus.FocusChanged)
                    {
                        ForegroundWindow = original.Window.ToInt64(), WindowProcessId = original.OwnerProcessId,
                        ControlTypeId = 50033, FocusEpochBefore = insertion.FocusEpoch - 1,
                        FocusEpochAfter = insertion.FocusEpoch
                    };
                    input = new Capture();
                    var missingTargetResult = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.RecognitionForTests = (_, token) => missingTargetResult.Task.WaitAsync(token);
                    var missingTargetPaste = new FakeDelivery(); insertion.PasteTransportForTests = missingTargetPaste;
                    Check(await window.BeginForTestsAsync(), "Initial capture failure still starts intentional draft-only recording");
                    input.Emit(pcm);
                    var missingTargetEpoch = admission?.Invoke(window, null) as long?;
                    Check(missingTargetEpoch.HasValue, "Enter can stop hands-free recording when the initial editor capture failed");
                    foreground = (67890, original.OwnerProcessId);
                    Check(admission?.Invoke(window, null) == null, "Draft-only recording never consumes Enter in a different window");
                    foreground = (original.Window, original.OwnerProcessId + 1);
                    Check(admission?.Invoke(window, null) == null, "Draft-only recording requires the original window owner");
                    foreground = (original.Window, original.OwnerProcessId);
                    finish.Invoke(window, [missingTargetEpoch ?? -1]);
                    missingTargetResult.SetResult("The safely retained complete draft.");
                    await ((Task)operation.GetValue(window)!);
                    Check(input.Disposed && window.SessionForTests == SessionState.Ready && missingTargetPaste.Pastes == 0 && missingTargetPaste.Enters == 0,
                        "Missing initial field stops capture and retains text without inventing a paste destination");
                    window.TargetCaptureForTests = null;
                    foreach (var unsolicited in new[] { false, true })
                    {
                        input = new Capture { StopError = new IOException("Synthetic device disconnect") };
                        current = original; foreground = (original.Window, original.OwnerProcessId); copied = "";
                        var recoveredPaste = new FakeDelivery(); insertion.PasteTransportForTests = recoveredPaste;
                        window.RecognitionForTests = (_, _) => Task.FromResult("Audio captured before the device stopped.");
                        Check(await window.BeginForTestsAsync(), "Device-interruption scenario starts only fake capture");
                        input.Emit(pcm);
                        if (unsolicited)
                        {
                            input.Disconnect();
                            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                            await ((Task)operation.GetValue(window)!);
                        }
                        else
                        {
                            finish.Invoke(window, [admission?.Invoke(window, null) as long? ?? -1]);
                            await ((Task)operation.GetValue(window)!);
                        }
                        Check(window.SessionForTests == SessionState.Ready && input.Disposed && recoveredPaste.Pastes == 0 && recoveredPaste.Enters == 0 && copied == "" && ShowsNotice("Draft recovered"),
                            "A device error recovers audio for review without paste, clipboard overwrite or send, including an unsolicited disconnect");
                    }
                    // Hold-mode same-window FocusEpoch drift with identical RuntimeId reconfirms and pastes cleanly;
                    // a different RuntimeId in the same window refuses paste.
                    input = new Capture();
                    original = original with { FocusEpoch = insertion.FocusEpoch };
                    current = original; foreground = (original.Window, original.OwnerProcessId);
                    var holdPaste = new FakeDelivery(); insertion.PasteTransportForTests = holdPaste;
                    window.ClipboardSequenceForTests = () => holdPaste.Sequence;
                    window.RecognitionForTests = (_, _) => Task.FromResult("Same Discord composer draft.");
                    Check(await window.BeginForTestsAsync(), "Hold same-field reconfirm begins fake capture");
                    input.Emit(pcm);
                    insertion.ObserveFocusEvent(0, 0);
                    current = original with { FocusEpoch = insertion.FocusEpoch };
                    context.Observe(new ActiveApplication(original.Window, original.OwnerProcessId, "Discord", insertion.FocusEpoch));
                    await window.StopForTestsAsync();
                    Check(holdPaste.Pastes == 1 && holdPaste.Enters == 0 && holdPaste.Payload == "Same Discord composer draft." && !ShowsNotice("Draft copied"),
                        "Hold mode reconfirms identical RuntimeId after same-window FocusEpoch drift and pastes cleanly");

                    input = new Capture();
                    original = original with { FocusEpoch = insertion.FocusEpoch };
                    current = original; foreground = (original.Window, original.OwnerProcessId);
                    var diffFieldPaste = new FakeDelivery(); insertion.PasteTransportForTests = diffFieldPaste;
                    window.ClipboardSequenceForTests = () => diffFieldPaste.Sequence;
                    window.RecognitionForTests = (_, _) => Task.FromResult("Different field draft.");
                    Check(await window.BeginForTestsAsync(), "Hold different-field refusal begins fake capture");
                    input.Emit(pcm);
                    insertion.ObserveFocusEvent(0, 0);
                    current = original with { FocusEpoch = insertion.FocusEpoch, RuntimeId = [99, 100] };
                    context.Observe(new ActiveApplication(original.Window, original.OwnerProcessId, "Discord", insertion.FocusEpoch));
                    await window.StopForTestsAsync();
                    Check(diffFieldPaste.Pastes == 0 && ShowsNotice("Draft copied"),
                        "Hold mode with a different RuntimeId in the same window still refuses paste and retains Draft copied");

                    // Draft-only RootWebArea Document (50030) settling to ready Edit in the same window succeeds at Stop time;
                    // leaving the window before returning refuses late capture.
                    input = new Capture();
                    original = original with { FocusEpoch = insertion.FocusEpoch };
                    current = original; foreground = (original.Window, original.OwnerProcessId);
                    var docStage = 0;
                    window.TargetCaptureForTests = () => ++docStage <= 4
                        ? new(null, TargetCaptureStatus.ReadOnlyField)
                        {
                            ForegroundWindow = original.Window.ToInt64(), WindowProcessId = original.OwnerProcessId,
                            ProviderProcessId = original.ProcessId, ControlTypeId = 50030, ReadOnly = true,
                            Stable = true, WindowStable = true, FieldInForegroundWindow = true,
                            RuntimeIdentityHash = TargetCaptureResult.HashRuntimeId([5, 5]),
                            FocusEpochBefore = original.FocusEpoch, FocusEpochAfter = original.FocusEpoch
                        }
                        : new(original with { FocusEpoch = original.FocusEpoch + 1 }, TargetCaptureStatus.Ready)
                        {
                            ForegroundWindow = original.Window.ToInt64(), WindowProcessId = original.OwnerProcessId,
                            ProviderProcessId = original.ProcessId, ControlTypeId = 50004, ReadOnly = false,
                            Stable = true, WindowStable = true, FieldInForegroundWindow = true,
                            RuntimeIdentityHash = TargetCaptureResult.HashRuntimeId(original.RuntimeId),
                            FocusEpochBefore = original.FocusEpoch + 1, FocusEpochAfter = original.FocusEpoch + 1
                        };
                    var docPaste = new FakeDelivery(); insertion.PasteTransportForTests = docPaste;
                    window.ClipboardSequenceForTests = () => docPaste.Sequence;
                    window.RecognitionForTests = (_, _) => Task.FromResult("Web search query.");
                    Check(await window.BeginForTestsAsync(), "RootWebArea late recovery begins fake capture");
                    input.Emit(pcm);
                    insertion.ObserveFocusEvent(0, 0);
                    current = original with { FocusEpoch = original.FocusEpoch + 1 };
                    await window.StopForTestsAsync();
                    Check(docPaste.Pastes == 1 && docPaste.Payload == "Web search query.",
                        "RootWebArea Document settling in the same un-departed window delivers via late capture");

                    input = new Capture();
                    docStage = 0;
                    var docDepartedPaste = new FakeDelivery(); insertion.PasteTransportForTests = docDepartedPaste;
                    window.ClipboardSequenceForTests = () => docDepartedPaste.Sequence;
                    window.RecognitionForTests = (_, _) => Task.FromResult("Departed window query.");
                    Check(await window.BeginForTestsAsync(), "RootWebArea departed-window check begins fake capture");
                    input.Emit(pcm);
                    context.Observe(new ActiveApplication(67890, original.OwnerProcessId + 1, "Other", insertion.FocusEpoch));
                    context.Observe(new ActiveApplication(original.Window, original.OwnerProcessId, "Edge", insertion.FocusEpoch));
                    await window.StopForTestsAsync();
                    Check(docDepartedPaste.Pastes == 0,
                        "Departing a RootWebArea draft-only window permanently blocks late capture");
                    window.TargetCaptureForTests = null;

                    // A slow app reads the clipboard late, so the old clipboard comes back later.
                    // That holds up neither Enter nor the next dictation.
                    input = new Capture();
                    original = original with { FocusEpoch = insertion.FocusEpoch };
                    current = original; foreground = (original.Window, original.OwnerProcessId); copied = "";
                    var oldClipboard = new TaskCompletionSource(); var waits = 0;
                    var slow = new FakeDelivery { Unreadable = true };
                    slow.Later = () => slow.Pastes > 0 && ++waits > 12 ? oldClipboard.Task : Task.CompletedTask;
                    insertion.PasteTransportForTests = slow; window.ClipboardSequenceForTests = () => slow.Sequence;
                    window.RecognitionForTests = (_, _) => Task.FromResult("Slow app draft.");
                    Check(await window.BeginForTestsAsync(), "Slow app check begins fake capture");
                    input.Emit(pcm);
                    var slowStop = window.StopForTestsAsync();
                    await Task.WhenAny(slowStop, Task.Delay(2000));
                    Check(slowStop.IsCompleted && !pending.IsOpen && slow is { Enters: 0, Clipboard: "Slow app draft." },
                        "Enter after an unconfirmed paste reaches the app while the draft is still on the clipboard");
                    input = new Capture();
                    window.RecognitionForTests = (_, _) => Task.FromResult("Next draft.");
                    var startedAgain = await window.BeginShortcutForTestsAsync(hold: false);
                    Check(startedAgain, "A new dictation starts while the old clipboard is on its way back");
                    if (startedAgain)
                    {
                        input.Emit(pcm);
                        // The paste of this one is refused, so it gets a recovery copy.
                        current = original with { RuntimeId = [7] };
                        var nextStop = window.StopForTestsAsync();
                        await Task.Delay(200);
                        Check(!nextStop.IsCompleted, "The next delivery waits until the old clipboard is back");
                        oldClipboard.SetResult(); await nextStop;
                        Check(slow.Clipboard == "fixture prior clipboard" && copied == "Next draft.", "The old clipboard comes back and the next draft still gets its recovery copy");
                    }
                    oldClipboard.TrySetResult(); await slowStop;

                    // Sona's own Enter went out. The next Enter is the owner's.
                    input = new Capture();
                    original = original with { FocusEpoch = insertion.FocusEpoch };
                    current = original;
                    var later = new TaskCompletionSource();
                    var sending = new FakeDelivery { Unreadable = true };
                    sending.Later = () => sending.Enters > 0 ? later.Task : Task.CompletedTask;
                    insertion.PasteTransportForTests = sending; window.ClipboardSequenceForTests = () => sending.Sequence;
                    Check(await window.BeginForTestsAsync(), "Sent draft check begins fake capture");
                    input.Emit(pcm);
                    finish.Invoke(window, [admission?.Invoke(window, null) as long? ?? -1]);
                    var sendStop = (Task)operation.GetValue(window)!;
                    await Task.WhenAny(sendStop, Task.Delay(2000));
                    Check(sendStop.IsCompleted && !pending.IsOpen && !pending.TryRequest() && sending.Clipboard == sending.Payload,
                        "After Sona's own Enter the dictation is over, so the next Enter is not held back");
                    later.SetResult(); await sendStop; await insertion.ClipboardReturn;
                    Check(sending is { Enters: 1, Pastes: 1, Clipboard: "fixture prior clipboard" }, "Sona sends once and puts the old clipboard back");

                    Check(!window.IsVisible&&!window.OverlayForTests.IsVisible,"All Enter regression windows and pills stay suppressed");Array.Clear(pcm);
                }catch(Exception error){failures.Add(error.ToString());}
                finally{window?.CancelForTests();window?.RequestQuit();app.Shutdown();}
            }));app.Run();
        }){IsBackground=true};
        try{thread.SetApartmentState(ApartmentState.STA);thread.Start();if(!thread.Join(TimeSpan.FromSeconds(25)))throw new TimeoutException("Enter fixture exceeded its bound.");}
        finally{Environment.SetEnvironmentVariable("SONA_DATA",prior);}
        var report=new{Version=AppVersion.Number,BuildId=AppVersion.BuildId,Checks=checks,Failures=failures,MicrophoneOpened=false,GlobalInputSent=false,ProductionProfileUsed=false};
        File.WriteAllText(Path.Combine(output,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));return report;
    }
    private sealed class Clock:TimeProvider{long now;public override long TimestampFrequency=>1000;public override long GetTimestamp()=>now;public void Advance(double seconds)=>now+=(long)(seconds*1000);}
    internal sealed class FakeDelivery:ICompletedDraftTransport {
        public Action? OnSave,OnStage,AfterPaste;public Action<int>? OnDelay;public int Pastes,Enters,Unicodes,Stages;public bool CaptureFails;public uint? UnicodeResult;public uint Sequence=1;public string Clipboard="fixture prior clipboard",Payload="",Content="";
        public object SaveClipboard(){OnSave?.Invoke();return CaptureFails?throw new System.Runtime.InteropServices.ExternalException("Clipboard is unavailable."):Clipboard;}public ClipboardChange SetClipboard(object? previous,string text){Stages++;OnStage?.Invoke();Clipboard=Payload=text;return new(ClipboardChangeStatus.Staged,++Sequence);}public uint ClipboardSequence=>Sequence;
        public ClipboardChange RestoreClipboard(object? previous,uint expectedSequence){Clipboard=(string?)previous??"";return new(ClipboardChangeStatus.Restored,++Sequence);}
        public uint Unicode(string text){Unicodes++;Payload=text;return UnicodeResult??(uint)(text.Length*2);}
        public bool Paste(){Pastes++;AfterPaste?.Invoke();return true;}public bool Enter(){Enters++;return true;}public bool HoldAfterPaste{get;set;}public bool EnterHeld=>HoldAfterPaste&&(Pastes>0||Unicodes>0);
        public bool Unreadable{get;set;}
        public bool Partial{get;set;}
        public Func<Task>? Later;public Action? AfterPastedRead{get;set;}public string? ReadText(DraftTarget target){if(Pastes>0)AfterPastedRead?.Invoke();return Unreadable?null:Content+(Pastes>0||Unicodes>0?(Partial?Payload[..Math.Min(4,Payload.Length)]:Payload):"");}public Task Delay(int milliseconds){OnDelay?.Invoke(milliseconds);return Later?.Invoke()??Task.CompletedTask;}
    }
    internal sealed class Capture:IWaveIn{
        public bool Started,Disposed;public WaveFormat WaveFormat{get;set;}=new(16000,16,1);public event EventHandler<WaveInEventArgs>? DataAvailable;public event EventHandler<StoppedEventArgs>? RecordingStopped;
        public Exception? StopError { get; init; }
        public void StartRecording()=>Started=true;public void StopRecording()=>RecordingStopped?.Invoke(this,new StoppedEventArgs(StopError));public void Dispose()=>Disposed=true;public void Emit(byte[] bytes)=>DataAvailable?.Invoke(this,new WaveInEventArgs(bytes,bytes.Length));
        public void Disconnect() => RecordingStopped?.Invoke(this, new StoppedEventArgs(StopError));
    }
}
