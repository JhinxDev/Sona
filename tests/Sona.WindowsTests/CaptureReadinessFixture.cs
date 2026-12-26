using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
using Sona.App;
using Sona.App.Audio;
using Sona.App.Windows;
using Sona.Core;

internal static class CaptureReadinessFixture
{
    public static object Run(string output)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output)) throw new IOException("Use a fresh capture-readiness evidence path.");
        Directory.CreateDirectory(output);
        var previousData = Environment.GetEnvironmentVariable("SONA_DATA");
        var previousTransfer = Environment.GetEnvironmentVariable("SONA_DRAFT_TRANSFER");
        Environment.SetEnvironmentVariable("SONA_DATA", Path.Combine(output, "profile"));
        Environment.SetEnvironmentVariable("SONA_DRAFT_TRANSFER", null);
        new Preferences { SoundEffects = false, AutoInsert = false, LiveTranscription = false }.Save(Path.Combine(output, "profile", "preferences.json"));
        var checks = new List<string>(); var failures = new List<string>();
        void Check(bool value, string label) => (value ? checks : failures).Add(label);
        var thread = new Thread(() =>
        {
            var app = new ThemeResourceTestApplication(); app.InitializeComponent(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                MainWindow? window = null;
                try
                {
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    var field = new TargetFieldMetadata(31001, ControlType.Pane.Id, true, false, false, [1, 2, 3]);
                    TargetCaptureResult Pane() => Insertion.EvaluateCapture(field, 101, 31001, true, 4, 4);
                    TargetCaptureResult Ready() => Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Edit.Id, RuntimeId = [4, 5, 6] }, 101, 31001, true, 4, 4);
                    var raced = Ready() with { Target = null, Status = TargetCaptureStatus.FocusChanged, Stable = false };
                    Check(raced.InitialStatus == TargetCaptureStatus.FocusChanged, "A finalized first-capture race reports its actual rejection rather than an intermediate Ready status");
                    var helper = typeof(Insertion).Assembly.GetType("Sona.App.Windows.TargetCaptureReadiness");
                    var method = helper?.GetMethod("CaptureAsync", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    Check(method != null, "Recording has a bounded direct-field readiness acquisition boundary");
                    if (method == null) return;
                    async Task<TargetCaptureResult> Acquire(Func<TargetCaptureResult> capture, Func<bool>? admission = null, Func<CancellationToken, Task>? wait = null, CancellationToken token = default, Func<bool>? untouched = null)
                        => await (Task<TargetCaptureResult>)method.Invoke(null, [capture, admission ?? (() => true), wait ?? (_ => Task.CompletedTask), token, untouched])!;
                    int calls = 0, waits = 0;
                    var ready = await Acquire(() => { calls++; return Ready(); }, wait: _ => { waits++; return Task.CompletedTask; });
                    Check(ready.Target != null && calls == 1 && waits == 0, "An immediately ready field has no readiness delay or duplicate capture");
                    var settlingPane = Insertion.EvaluateCapture(field, 101, 31001, true, 3, 4);
                    calls = 0;
                    ready = await Acquire(() => ++calls == 1 ? settlingPane : Ready());
                    Check(ready.Target != null && calls == 2 && ready.InitialStatus == TargetCaptureStatus.FocusChanged,
                        "An initial pane-to-editor focus race can settle once inside the same proven window");
                    foreach (var unsafePane in new[] {
                        settlingPane with { WindowStable = false }, settlingPane with { Password = true },
                        settlingPane with { Enabled = false }, settlingPane with { ReadOnly = true },
                        settlingPane with { ControlTypeId = ControlType.Edit.Id }
                    })
                    {
                        calls = 0; var result = await Acquire(() => ++calls == 1 ? unsafePane : Ready());
                        Check(result.Target == null && calls == 1, "Protected fields, changed windows and uncertain editable identities cannot be re-acquired");
                    }
                    for (var at = 2; at <= 4; at++)
                    {
                        calls = waits = 0; var eligibleAt = at;
                        ready = await Acquire(() => ++calls == eligibleAt ? Ready() : Pane(), wait: _ => { waits++; return Task.CompletedTask; });
                        Check(ready.Target != null && calls == at && waits == at - 1, $"A directly focused editor can become ready on capture {at} within the original scope");
                        var attempts = ready.GetType().GetProperty("CaptureAttempts")?.GetValue(ready);
                        var initial = ready.GetType().GetProperty("InitialStatus")?.GetValue(ready);
                        Check(attempts is int count && count == at && initial?.ToString() == "UnsupportedControl", $"Capture {at} records its initial rejection and attempt count");
                    }
                    foreach (var status in terminalAtSecond())
                    {
                        calls = 0;
                        var result = await Acquire(() => ++calls == 1 ? Pane() : Pane() with { Status = status });
                        Check(result.Target == null && result.Status == status && calls == 2, status + " ends readiness immediately on a later capture");
                    }
                    TargetCaptureStatus[] terminalAtSecond() => [TargetCaptureStatus.PasswordField, TargetCaptureStatus.DisabledField, TargetCaptureStatus.ReadOnlyField, TargetCaptureStatus.SuggestionFocused];
                    calls = 0;
                    var unknownPane = Insertion.EvaluateCapture(field with { ReadOnly = null }, 101, 31001, true, 4, 4);
                    ready = await Acquire(() => ++calls == 1 ? unknownPane : Ready());
                    Check(calls == 2 && ready.Target != null, "A pane with unknown writability can wait, but only a later direct editor can authorize output");
                    calls = waits = 0;
                    var exhausted = await Acquire(() => { calls++; return Pane(); }, wait: _ => { waits++; return Task.CompletedTask; });
                    Check(exhausted.Target == null && calls == 4 && waits == 3, "An unavailable field stops after four total direct captures");
                    var terminal = new[] { TargetCaptureStatus.PasswordField, TargetCaptureStatus.DisabledField, TargetCaptureStatus.ReadOnlyField, TargetCaptureStatus.SonaFocused, TargetCaptureStatus.SuggestionFocused, TargetCaptureStatus.NoFocusedControl, TargetCaptureStatus.ProviderUnavailable, TargetCaptureStatus.TrackingUnavailable };
                    foreach (var status in terminal)
                    {
                        calls = 0; var rejected = await Acquire(() => { calls++; return Pane() with { Status = status }; });
                        Check(rejected.Target == null && calls == 1, status + " is terminal and never polled toward an editor");
                    }
                    var readOnly = Insertion.EvaluateCapture(field with { ReadOnly = true }, 101, 31001, true, 4, 4);
                    calls = 0; await Acquire(() => { calls++; return readOnly; });
                    Check(calls == 1, "A known read-only pane is never a readiness candidate");
                    foreach (var changed in new[] {
                        Pane() with { ForegroundWindow = 102 }, Pane() with { WindowProcessId = 31002 },
                        Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 }, Pane() with { RuntimeIdentityHash = "DIFFERENT" },
                        Pane() with { ProviderProcessId = 31002 }, Pane() with { Stable = false }, Pane() with { FieldInForegroundWindow = false }
                    })
                    {
                        calls = 0; var result = await Acquire(() => ++calls == 1 ? Pane() : changed);
                        Check(result.Target == null && calls == 2, "Changed scope or intermediate container identity ends acquisition without rebasing");
                    }
                    foreach (var incomplete in new[] {
                        Pane() with { ForegroundWindow = 0 }, Pane() with { WindowProcessId = null }, Pane() with { ProviderProcessId = null },
                        Pane() with { RuntimeIdentityHash = null }, Pane() with { Stable = false }, Pane() with { FieldInForegroundWindow = null },
                        Pane() with { ControlTypeId = ControlType.Button.Id }, Pane() with { FocusEpochAfter = 5 }
                    })
                    {
                        calls = 0; await Acquire(() => { calls++; return incomplete; });
                        Check(calls == 1, "Missing or ineligible initial container metadata cannot enable a retry");
                    }
                    foreach (var changedReady in new[] {
                        Ready() with { ForegroundWindow = 102 }, Ready() with { WindowProcessId = 31002 },
                        Ready() with { FocusEpochBefore = 5, FocusEpochAfter = 5 }
                    })
                    {
                        calls = 0; var result = await Acquire(() => ++calls == 1 ? Pane() : changedReady);
                        Check(result.Target == null && result.Status == TargetCaptureStatus.FocusChanged && calls == 2, "A ready field in a later focus scope cannot replace the original gesture destination");
                    }
                    // Two dictations into Claude stayed in Sona on December 25, although Sona had already seen the text box.
                    // The app reported its focus while Sona looked for the first time: during the look, or between two looks.
                    TargetCaptureResult Editor(long before, long after, int id = 4) => Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Edit.Id, RuntimeId = [id, 5, 6] }, 101, 31001, true, before, after);
                    async Task<TargetCaptureResult> Play(bool calm, params TargetCaptureResult[] looks)
                    { calls = 0; return await Acquire(() => looks[Math.Min(calls++, looks.Length - 1)], untouched: () => calm); }
                    var duringLook = await Play(true, Editor(4756, 4757), Editor(4757, 4757));
                    Check(duringLook.Target != null && calls == 2 && duringLook.InitialStatus == TargetCaptureStatus.FocusChanged,
                        "A focus report during the first look does not lose the text box that is still there");
                    var betweenLooks = await Play(true, Insertion.EvaluateCapture(field, 101, 31001, true, 0, 0), Editor(1, 1));
                    Check(betweenLooks.Target is { FocusEpoch: 1 } && calls == 2, "A focus report between two looks does not lose the text box that appeared");
                    var secondLook = await Play(true, Insertion.EvaluateCapture(field, 101, 31001, true, 0, 0), Editor(0, 1), Editor(1, 1));
                    Check(secondLook.Target != null && calls == 3, "A focus report during the second look costs one more look");
                    var rootDocument = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Document.Id, ReadOnly = true, RuntimeId = [7] }, 101, 31001, true, 1, 1);
                    var stages = await Play(true, Insertion.EvaluateCapture(field, 101, 31001, true, 0, 0), rootDocument, rootDocument, Editor(2, 2));
                    Check(stages.Target != null && calls == 4, "Frame, page and text box may appear one after the other");
                    Check((await Play(true, Editor(4, 5), Editor(5, 5, id: 9))).Target == null && calls == 2, "Once a text box was seen, no other box takes its place");
                    Check((await Play(true, Pane(), Editor(4, 5), Editor(5, 5, id: 9))).Target == null && calls == 3, "The same holds for a box that was seen by the second look");
                    var editableDocument = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Document.Id, ReadOnly = false, RuntimeId = [8] }, 101, 31001, true, 4, 5);
                    Check((await Play(true, editableDocument, Editor(5, 5))).Target == null && calls == 2, "A document that can be written in counts as a text box too");
                    Check((await Play(true, editableDocument, Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Document.Id, ReadOnly = false, RuntimeId = [8] }, 101, 31001, true, 5, 5))).Target != null && calls == 2, "The same document is used once the focus is quiet");
                    Check((await Play(true, Editor(4, 5), Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 })).Target == null && calls == 2, "A text box that goes away again is not waited for");
                    Check((await Play(true, Editor(4, 5), Editor(5, 6), Editor(6, 7), Editor(7, 8), Editor(8, 8))).Target == null && calls == 4, "An app that never settles ends after four looks");
                    foreach (var touched in new[] { new[] { Pane(), Editor(5, 5) }, [Pane(), Editor(4, 5), Editor(5, 5)], [Pane(), Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 }, Editor(5, 5)], [Editor(4, 5), Editor(5, 5)] })
                        Check((await Play(false, touched)).Target == null && calls == 2, "After a click or shortcut, a later focus change still ends the search");
                    var asked = 0; calls = 0;
                    var clickedLate = await Acquire(() => new[] { Pane(), Editor(4, 5), Editor(5, 5) }[calls++], untouched: () => ++asked < 2);
                    Check(clickedLate.Target == null && calls == 3, "A click after a box was seen ends the search, also without a change of focus");
                    asked = 0; calls = 0;
                    var clickedAfterFrames = await Acquire(() => new[] { Pane(), Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 }, Editor(5, 5) }[calls++], untouched: () => ++asked < 2);
                    Check(clickedAfterFrames is { Target: null, BoxSeen: true } && calls == 3, "The same holds when only the frame was seen before the click");
                    Check((await Play(false, Pane(), Editor(4, 4))).Target == null && calls == 2, "A box that shows up after a click is not used, even if the focus never changed");
                    Check((await Play(true, Pane(), Editor(4, 4))).Target != null && calls == 2, "Without a click, it is used");
                    Check((await Play(false, rootDocument, Editor(2, 2))).Target == null && calls == 2, "A box that a click or key opens on a page is not used");
                    Check((await Play(true, rootDocument, Editor(2, 2))).Target != null && calls == 2, "A box that the page shows by itself is used");
                    foreach (var looks in new[] { new[] { Editor(4, 5), Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 } }, [Pane(), Editor(4, 5), Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 }], [Pane(), Pane(), Pane(), editableDocument] })
                    { var ended = await Play(true, looks); Check(ended is { Target: null, BoxSeen: true }, "The result says that a box was seen, so no other one is taken at the end"); }
                    var quietDocument = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Document.Id, ReadOnly = false, RuntimeId = [8] }, 101, 31001, true, 5, 5);
                    foreach (var looks in new[] { new[] { Pane(), quietDocument }, [Pane(), editableDocument, Pane() with { FocusEpochBefore = 5, FocusEpochAfter = 5 }], [Pane(), editableDocument, editableDocument, editableDocument], [Pane(), editableDocument, quietDocument] })
                    { var ended = await Play(false, looks); Check(ended is { Target: null, BoxSeen: true }, "A document that shows up after a click is not used, and no other box is either"); }
                    Check(!(await Play(true, Pane())).BoxSeen && !(await Play(true, rootDocument)).BoxSeen, "Without any box, one may still show up later");
                    foreach (var elsewhere in new[] { Editor(5, 5) with { ForegroundWindow = 102 }, Editor(5, 5) with { WindowProcessId = 31002 }, Editor(5, 5) with { FieldInForegroundWindow = false }, Editor(5, 5) with { Stable = false } })
                        Check((await Play(true, Pane(), elsewhere)).Target == null && calls == 2, "Another window or an unproven box is never accepted");
                    foreach (var refused in new[] { Editor(4, 5) with { Password = true }, Editor(4, 5) with { Enabled = false }, Editor(4, 5) with { ReadOnly = true }, Editor(4, 5) with { WindowStable = false }, Editor(4, 5) with { FocusEpochAfter = 4 } })
                        Check((await Play(true, refused, Editor(5, 5))).Target == null && calls == 1, "Protected or unclear boxes get no second look");
                    using (var cancelled = new CancellationTokenSource())
                    {
                        calls = 0; var threw = false;
                        try { await Acquire(() => { calls++; return Pane(); }, wait: _ => { cancelled.Cancel(); return Task.CompletedTask; }, token: cancelled.Token); }
                        catch (OperationCanceledException) { threw = true; }
                        Check(threw && calls == 1, "Cancellation during the readiness wait prevents another capture");
                    }
                    var admitted = true; calls = 0;
                    try { await Acquire(() => { calls++; return Pane(); }, () => admitted, _ => { admitted = false; return Task.CompletedTask; }); Check(false, "Released shortcut cancels readiness"); }
                    catch (OperationCanceledException) { Check(calls == 1, "Released shortcut prevents another capture"); }
                    admitted = true; calls = 0;
                    try { await Acquire(() => { if (++calls == 2) admitted = false; return calls == 1 ? Pane() : Ready(); }, () => admitted); Check(false, "Admission must survive the final capture"); }
                    catch (OperationCanceledException) { Check(calls == 2, "Admission revoked inside capture cannot authorize a recorder start"); }

                    calls = 0;
                    var paneTick1 = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Pane.Id }, 101, 31001, true, 4, 5);
                    var paneTick2 = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Pane.Id }, 101, 31001, true, 5, 6);
                    var settledReady = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Edit.Id }, 101, 31001, true, 6, 6);
                    var settledResult = await Acquire(() => ++calls switch { 1 => paneTick1, 2 => paneTick2, _ => settledReady });
                    Check(settledResult.Status == TargetCaptureStatus.Ready && settledResult.Target != null && calls == 3,
                        "Multi-tick Chromium Pane settling within the same window resolves to Ready");
                    var customWritable = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Custom.Id, ReadOnly = false }, 101, 31001, true, 7, 7);
                    Check(customWritable.Status == TargetCaptureStatus.Ready && customWritable.Target != null,
                        "Explicitly writable Custom composer is accepted directly without Pane polling");

                    calls = 0;
                    var readOnlyDoc = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Document.Id, ReadOnly = true }, 101, 31001, true, 8, 8);
                    var docSettledEdit = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Edit.Id, RuntimeId = [9, 9] }, 101, 31001, true, 9, 9);
                    var docToEdit = await Acquire(() => ++calls switch { 1 => readOnlyDoc, 2 => readOnlyDoc, _ => docSettledEdit });
                    Check(docToEdit.Status == TargetCaptureStatus.Ready && docToEdit.Target != null && calls == 3,
                        "Read-only RootWebArea Document waking web UIA inside the same window resolves to Ready Edit");

                    calls = 0;
                    var docSettledCombo = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.ComboBox.Id, ReadOnly = false, RuntimeId = [10, 10] }, 101, 31001, true, 9, 9);
                    var docToCombo = await Acquire(() => ++calls == 1 ? readOnlyDoc : docSettledCombo);
                    Check(docToCombo.Status == TargetCaptureStatus.Ready && docToCombo.Target != null && calls == 2,
                        "Read-only RootWebArea Document waking web UIA resolves to writable ComboBox search input");

                    calls = 0;
                    var stuckDoc = await Acquire(() => { calls++; return readOnlyDoc; });
                    Check(stuckDoc.Target == null && stuckDoc.Status == TargetCaptureStatus.ReadOnlyField && calls == 4,
                        "A RootWebArea Document that remains read-only after 4 checks returns ReadOnlyField");

                    calls = 0;
                    var winContainer = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Window.Id, ReadOnly = null }, 101, 31001, true, 10, 10);
                    var winSettled = Insertion.EvaluateCapture(field with { ControlTypeId = ControlType.Edit.Id, RuntimeId = [11, 11] }, 101, 31001, true, 10, 10);
                    var winResult = await Acquire(() => ++calls == 1 ? winContainer : winSettled);
                    Check(winResult.Status == TargetCaptureStatus.Ready && winResult.Target != null && calls == 2,
                        "Chromium Window container settling in the same scope resolves to Ready");

                    using var insertion = new Insertion(() => Ready().Target, () => false, _ => throw new Exception("No output expected during acquisition"));
                    window = new MainWindow(["--test-ui"], insertion);
                    var captureProperty = typeof(MainWindow).GetProperty("TargetCaptureForTests", flags);
                    var delayProperty = typeof(MainWindow).GetProperty("CaptureDelayForTests", flags);
                    Check(captureProperty != null && delayProperty != null, "Native recording lifecycle exposes only isolated capture and delay boundaries");
                    if (captureProperty == null || delayProperty == null) return;
                    var input = new FakeCapture(); var starts = 0;
                    window.RecorderForTests = () => { starts++; return new Recorder(_ => input); };
                    window.PreparationForTests = _ => Task.CompletedTask;
                    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    calls = 0; captureProperty.SetValue(window, (Func<TargetCaptureResult>)(() => ++calls == 1 ? Pane() : Ready()));
                    delayProperty.SetValue(window, (Func<CancellationToken, Task>)(token => gate.Task.WaitAsync(token)));
                    var beginning = window.BeginForTestsAsync();
                    Check(!beginning.IsCompleted && starts == 0 && window.SessionForTests == SessionState.Recording, "Preparation owns a cancellable session before readiness first yields");
                    Check(!await window.BeginForTestsAsync() && starts == 0, "Overlapping starts are refused while initial field capture is pending");
                    gate.SetResult(); Check(await beginning && starts == 1 && input.Started && calls == 2, "The real MainWindow starts exactly one fake recorder after admitted field readiness");
                    var target = (DraftTarget?)typeof(MainWindow).GetField("target", flags)!.GetValue(window);
                    Check(Insertion.Same(target, Ready().Target), "The admitted direct field becomes the actual recording destination");
                    window.CancelForTests();
                    Check(!await window.BeginForTestsAsync(), "A new start waits for queued cancellation to release the old recorder");
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    input = new FakeCapture(); gate = new(TaskCreationOptions.RunContinuationsAsynchronously); calls = 0;
                    captureProperty.SetValue(window, (Func<TargetCaptureResult>)(() => { calls++; return Pane(); }));
                    beginning = window.BeginForTestsAsync(); window.CancelForTests(); gate.TrySetResult();
                    Check(!await beginning && !input.Started && starts == 1 && calls == 1, "Escape during native readiness never opens the fake microphone or retries capture");
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    gate = new(TaskCreationOptions.RunContinuationsAsynchronously); calls = 0;
                    beginning = window.BeginForTestsAsync();
                    typeof(MainWindow).GetMethod("Clear_Click", flags)!.Invoke(window, [window, new RoutedEventArgs()]); gate.TrySetResult();
                    Check(!await beginning && window.SessionForTests == null && starts == 1, "Clearing a pending recording invalidates its late capture");
                    captureProperty.SetValue(window, (Func<TargetCaptureResult>)Ready); delayProperty.SetValue(window, (Func<CancellationToken, Task>)(_ => Task.CompletedTask));
                    input = new FakeCapture(); Check(await window.BeginForTestsAsync() && starts == 2, "Clearing an old attempt does not leave future recording permanently busy");
                    window.CancelForTests(); await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    gate = new(TaskCreationOptions.RunContinuationsAsynchronously); calls = 0; captureProperty.SetValue(window, (Func<TargetCaptureResult>)(() => { calls++; return Pane(); }));
                    delayProperty.SetValue(window, (Func<CancellationToken, Task>)(token => gate.Task.WaitAsync(token)));
                    var holdAdmitted = true;
                    var privateBegin = typeof(MainWindow).GetMethod("BeginRecordingAsync", flags)!;
                    beginning = (Task<bool>)privateBegin.Invoke(window, [(Func<bool>)(() => holdAdmitted)])!;
                    holdAdmitted = false; gate.TrySetResult();
                    Check(!await beginning && starts == 2 && calls == 1, "Releasing the admitted chord during native readiness never starts capture");
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    captureProperty.SetValue(window, (Func<TargetCaptureResult>)Ready);
                    var admissionReads = 0;
                    beginning = (Task<bool>)privateBegin.Invoke(window, [(Func<bool>)(() => ++admissionReads < 5)])!;
                    Check(!await beginning && starts == 2 && window.SessionForTests == SessionState.Cancelled,
                        "Losing admission immediately after capture retires preparation rather than leaving a recording session without a recorder");
                    captureProperty.SetValue(window, (Func<TargetCaptureResult>)(() => { calls++; return Pane(); }));
                    input = new FakeCapture(); calls = 0;
                    delayProperty.SetValue(window, (Func<CancellationToken, Task>)(_ => Task.CompletedTask));
                    Check(await window.BeginForTestsAsync() && starts == 3 && calls == 4 && typeof(MainWindow).GetField("target", flags)!.GetValue(window) == null,
                        "Exhausted readiness keeps intentional recording available as draft-only without an invented target");
                    foreach (var clicked in new[] { false, true })
                    {
                        window.CancelForTests(); await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                        input = new FakeCapture(); calls = 0; var click = false;
                        insertion.ClickedForTests = () => { var now = click; click = false; return (now, false); };
                        captureProperty.SetValue(window, (Func<TargetCaptureResult>)(() => { if (++calls == 1) return Pane(); click = clicked; return Editor(5, 5); }));
                        Check(await window.BeginForTestsAsync() && calls == 2 && typeof(MainWindow).GetField("target", flags)!.GetValue(window) == null == clicked,
                            clicked ? "A click during the first looks keeps the draft in Sona" : "The app's own focus change at the start does not keep the draft in Sona");
                    }
                    insertion.ClickedForTests = null; starts = 3;
                    window.CancelForTests(); await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    gate = new(TaskCreationOptions.RunContinuationsAsynchronously); calls = 0;
                    delayProperty.SetValue(window, (Func<CancellationToken, Task>)(token => gate.Task.WaitAsync(token)));
                    var beforeObservation = typeof(MainWindow).GetField("lastDestinationCapture", flags)!.GetValue(window);
                    beginning = window.BeginForTestsAsync();
                    typeof(MainWindow).GetField("shutdownPending", flags)!.SetValue(window, true); gate.TrySetResult();
                    Check(!await beginning && starts == 3 && ReferenceEquals(beforeObservation, typeof(MainWindow).GetField("lastDestinationCapture", flags)!.GetValue(window)), "Shutdown invalidates pending capture without publishing stale diagnostics");
                    Check(!window.IsVisible && !window.OverlayForTests.IsVisible, "All readiness lifecycle tests remain unshown and send no input");
                }
                catch (Exception error) { failures.Add(error.ToString()); }
                finally { window?.RequestQuit(); app.Shutdown(); }
            }));
            app.Run();
        }) { IsBackground = true, Name = "Sona bounded capture-readiness fixture" };
        try { thread.SetApartmentState(ApartmentState.STA); thread.Start(); if (!thread.Join(TimeSpan.FromSeconds(30))) throw new TimeoutException("Capture-readiness fixture exceeded its bound."); }
        finally { Environment.SetEnvironmentVariable("SONA_DATA", previousData); Environment.SetEnvironmentVariable("SONA_DRAFT_TRANSFER", previousTransfer); }
        var report = new { Version = AppVersion.Number, BuildId = AppVersion.BuildId, Checks = checks, Failures = failures, MicrophoneOpened = false, GlobalInputSent = false, ProductionProfileUsed = false };
        File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return report;
    }
    private sealed class FakeCapture : IWaveIn
    {
        public bool Started; public WaveFormat WaveFormat { get; set; } = new(16000, 16, 1);
        public event EventHandler<WaveInEventArgs>? DataAvailable { add { } remove { } }
        public event EventHandler<StoppedEventArgs>? RecordingStopped;
        public void StartRecording() => Started = true;
        public void StopRecording() => RecordingStopped?.Invoke(this, new StoppedEventArgs());
        public void Dispose() { }
    }
}
