using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Sona.App;
using Sona.App.Audio;
using Sona.App.Windows;
using Sona.Core;

/// <summary>
/// A finished draft waits for the text box where the dictation started. Everything
/// around Sona is pretend: microphone, speech engine, clipboard, windows and pages.
/// </summary>
internal static partial class InsertOnReturnFixture
{
    private const string Text = "The waiting fixture draft.";
    private const string ChatA = "https://chat.example.com/c/1f0c6f2e-aaaa-4a5b", ChatB = "https://chat.example.com/c/1f0c6f2e-bbbb-4a5b";

    public static object Run(string output)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output)) throw new IOException("Use fresh fixture output.");
        Directory.CreateDirectory(output);
        var before = new[] { "SONA_DATA", "SONA_RUNTIME" }.Select(name => (Name: name, Value: Environment.GetEnvironmentVariable(name))).ToList();
        Environment.SetEnvironmentVariable("SONA_DATA", Path.Combine(output, "profile"));
        Environment.SetEnvironmentVariable("SONA_RUNTIME", PretendEngine(Path.Combine(output, "runtime")));
        new Preferences { Model = "tiny", Engine = "FastCpu", SoundEffects = false, EnterToSend = true, InsertOnReturn = true, CopyOnInsertionFailure = true, CleanupMode = "Off" }
            .Save(Path.Combine(output, "profile", "preferences.json"));
        var checks = new List<string>(); var failures = new List<string>();
        var thread = new Thread(() =>
        {
            var app = new ThemeResourceTestApplication(); app.InitializeComponent(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                World? world = null;
                try { world = new World((ok, name) => (ok ? checks : failures).Add(name)); await RunScenariosAsync(world); }
                catch (Exception error) { failures.Add(error.ToString()); }
                finally { world?.Dispose(); app.Shutdown(); }
            }));
            app.Run();
        }) { IsBackground = true };
        try
        {
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
            if (!thread.Join(TimeSpan.FromSeconds(90))) throw new TimeoutException("The return fixture exceeded its bound.");
        }
        finally
        {
            foreach (var (name, value) in before) Environment.SetEnvironmentVariable(name, value);
            Directory.Delete(Path.Combine(output, "runtime"), true);
        }
        var report = new { Version = AppVersion.Number, AppVersion.BuildId, Checks = checks, Failures = failures, MicrophoneOpened = false, GlobalInputSent = false, ProductionProfileUsed = false };
        File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return report;
    }

    // Recording needs an installed engine. Empty files of the right size are enough,
    // because recognition is pretend too. This also runs where no model exists.
    private static string PretendEngine(string root)
    {
        var engine = Path.Combine(root, "whisper", "Release"); var models = Path.Combine(root, "models");
        Directory.CreateDirectory(engine); Directory.CreateDirectory(models);
        File.WriteAllBytes(Path.Combine(engine, "whisper-server.exe"), []);
        var model = ModelCatalog.Get("tiny");
        using var file = File.Create(Path.Combine(models, model.File)); file.SetLength(model.Bytes);
        return root;
    }

    private static async Task RunScenariosAsync(World world)
    {
        await SameBoxAsync(world);
        await OtherPlacesAsync(world);
        await EndsAsync(world);
        await NewerCopyAsync(world);
        await OwnerFirstAsync(world);
        await OwnerTakesOverAsync(world);
        await PastedByHandAsync(world);
        await NextRecordingAsync(world);
        await LastMomentAsync(world);
        await TodayAsync(world);
        await EveryDictationAsync(world);
        await FirstLooksAsync(world);
        world.Check(world.NeverShown, "No window, notice or recording display was ever shown");
        world.Check(!world.TimerRuns, "Between two dictations Sona does not ask about clicks");
    }

    private static async Task SameBoxAsync(World world)
    {
        // This one comes first, because pretend time runs ahead of the real clock from then on.
        var name = "Real clock";
        var paste = await world.DictateAsync(world.Leave, realClock: true);
        var waited = System.Diagnostics.Stopwatch.StartNew(); paste.OnSave = waited.Stop;
        world.Return();
        for (var i = 0; i < 200 && paste.Pastes == 0; i++) await Task.Delay(50);
        await world.OperationAsync();
        world.Check(paste is { Pastes: 1, Enters: 0 } && world.Session == SessionState.Inserted, name + ": Sona's own timer finds the box");
        world.Check(waited.ElapsedMilliseconds >= ReturnWait.SettleMilliseconds - 50, name + ": not before the window has settled");

        name = "Other window";
        paste = await world.DictateAsync(() =>
        {
            world.Leave();
            world.Check(world.Label.StartsWith("Draft waits for "), name + ": the recording display says that the draft waits");
        });
        world.Check(paste.Pastes == 0 && world.Session == SessionState.Ready && await world.WaitingAsync() && world.Copied == "", name + ": the finished draft waits, without a clipboard copy");
        await world.LookAsync(5_000);
        world.Check(paste.Pastes == 0 && world.Notice == ("Draft waiting", "Go back to your text box. Waits up to 3 minutes."), name + ": nothing goes into the other app, and a notice explains it");
        world.Return(); await world.LookAsync(0);
        world.Check(paste.Pastes == 0, name + ": the window has to settle first");
        await world.LookAsync(2_000);
        world.Check(paste is { Pastes: 1, Enters: 0, Payload: Text, Clipboard: "fixture prior clipboard" } && world.Session == SessionState.Inserted && !await world.WaitingAsync(),
            name + ": back in the box, the whole draft goes in once, without Enter, and the clipboard is as before");
        var facts = world.Delivery; var written = facts.GetRawText();
        world.Check(facts.GetProperty("OnReturn").GetBoolean() && facts.GetProperty("Outcome").GetString() == "PasteConfirmed" && !written.Contains("fixture draft") && !written.Contains("example.com"),
            name + ": diagnostics know what happened, without text or addresses");
        await world.LookAsync(60_000); world.Leave(); world.Return(); await world.LookAsync(60_000);
        world.Check(paste.Pastes == 1, name + ": it never goes in a second time");

        name = "Settings in the same window";
        paste = await world.DictateAsync(world.OpenPanel);
        await world.LookAsync(5_000);
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": waits while the box is covered");
        world.FocusBox(); await world.LookAsync(2_000);
        world.Check(paste is { Pastes: 1, Enters: 0, Payload: Text }, name + ": goes in once the box has focus again");

        name = "Back before the end";
        paste = await world.DictateAsync(() => { world.Leave(); world.Return(); });
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": a window that was left needs a fresh look");
        await world.LookAsync(2_000);
        world.Check(paste is { Pastes: 1, Enters: 0 }, name + ": goes in right after that look");

        name = "Settings closed before the end";
        paste = await world.DictateAsync(() => { world.OpenPanel(); world.FocusBox(); });
        world.Check(paste is { Pastes: 1, Enters: 0 } && !await world.WaitingAsync(), name + ": goes in at once, like before");

        name = "Never left";
        paste = await world.DictateAsync(() => { }, enter: true);
        world.Check(paste is { Pastes: 1, Enters: 1 } && !await world.WaitingAsync(), name + ": Enter still sends when nothing moved");
        world.Check(world.PauseBeforePaste == 0, name + ": there is no extra pause");

        name = "Click into the same box";
        paste = await world.DictateAsync(() => { world.Click(ChatA); world.Call("RecordingTick"); world.Pass(5_000); });
        world.Check(paste.Pastes == 1 && world.PauseBeforePaste == 0, name + ": an earlier one costs no time");
        paste = await world.DictateAsync(() => world.Click(ChatA));
        world.Check(paste.Pastes == 1 && world.PauseBeforePaste == 500, name + ": right before the end it gets half a second to take effect");
        paste = await world.DictateAsync(() => world.Click(ChatA), transcribing: async () => { await world.ClickNoticedAsync(); world.Pass(2_000); });
        world.Check(paste.Pastes == 1 && world.PauseBeforePaste == 0, name + ": one that ended the recording, such as Stop, costs no time");

        name = "Enter finished the recording";
        paste = await world.DictateAsync(world.OpenPanel, enter: true);
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": waits while the box is covered");
        world.FocusBox(); await world.LookAsync(2_000);
        world.Check(paste is { Pastes: 1, Enters: 0 } && world.Notice == ("Draft pasted", "Check the chat before sending."), name + ": the draft goes in, but sending stays with the owner");

        name = "Typing instead of pasting";
        world.Settings.PasteCompletedDraft = false;
        paste = await world.DictateAsync(world.Leave);
        world.Return(ChatB); await world.LookAsync(2_000);
        world.Check(world.Typed.Count == 0, name + ": nothing is typed into another chat");
        world.Page = ChatA; await world.LookAsync(10_000);
        world.Check(world.Typed.SequenceEqual([Text]) && paste is { Pastes: 0, Enters: 0 } && world.Session == SessionState.Inserted, name + ": works in the right one");
        world.Settings.PasteCompletedDraft = true;
    }

    private static async Task OtherPlacesAsync(World world)
    {
        var name = "Another box";
        var paste = await world.DictateAsync(world.Leave);
        world.Return(box: 8); await world.LookAsync(2_000); await world.LookAsync(10_000);
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft never goes into it");
        world.FocusBox(); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 1, name + ": the right one still gets it");

        // One and the same box serves every chat in the Claude app.
        name = "Another chat in the same box";
        paste = await world.DictateAsync(world.Leave);
        world.Return(ChatB);
        for (var i = 0; i < 6; i++) await world.LookAsync(10_000);
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft never goes into it, and a longer stay there does not end the wait");
        world.Click(ChatA); await world.LookAsync(200);
        world.Check(paste.Pastes == 0, name + ": a click has time to take effect");
        await world.LookAsync(1_000);
        world.Check(paste.Pastes == 1, name + ": back in the first chat it goes in, although no focus moved");

        name = "Chat changed while speaking";
        paste = await world.DictateAsync(() => world.Click(ChatB), enter: true);
        world.Check(paste is { Pastes: 0, Enters: 0, Stages: 0, Clipboard: "fixture prior clipboard" } && await world.WaitingAsync(), name + ": the draft neither goes in nor out, although no focus moved");
        world.Page = ChatA; await world.LookAsync(2_000);
        world.Check(paste is { Pastes: 1, Enters: 0 }, name + ": it goes into the first chat, without Enter");

        foreach (var enter in new[] { false, true })
        {
            name = "Chat and focus changed while speaking" + (enter ? ", then Enter" : "");
            paste = await world.DictateAsync(() => { world.OpenPanel(); world.Click(ChatB); world.FocusBox(); }, enter: enter);
            world.Check(paste is { Pastes: 0, Enters: 0 } && await world.WaitingAsync(), name + ": the same box is not enough");
            world.Check(enter || world.LabelWhileWorking.StartsWith("Draft waits for "), name + ": the recording display keeps saying that the draft waits");
            world.Click(ChatA); await world.LookAsync(200); await world.LookAsync(1_000);
            world.Check(paste is { Pastes: 1, Enters: 0 }, name + ": it goes into the first chat");
        }

        // The other chat opens a moment after the click or key, again without moving focus.
        foreach (var byKey in new[] { false, true })
            foreach (var enter in new[] { false, true })
            {
                name = "Another chat picked by " + (byKey ? "key" : "click") + " right before the end" + (enter ? ", then Enter" : "");
                paste = await world.DictateAsync(() => { if (byKey) world.PressKey(ChatB, opensAfter: 250); else world.Click(ChatB, opensAfter: 250); }, enter: enter);
                world.Check(paste is { Pastes: 0, Enters: 0 } && world.Page == ChatB && await world.WaitingAsync(), name + ": the draft neither goes into it nor gets sent");
                world.Click(ChatA); await world.LookAsync(200); await world.LookAsync(1_000);
                world.Check(paste is { Pastes: 1, Enters: 0 }, name + ": it goes into the first chat");
            }

        name = "Back in the same chat, then Enter";
        paste = await world.DictateAsync(() => { world.Leave(); world.Return(); }, enter: true);
        world.Check(paste is { Pastes: 1, Enters: 1 } && !await world.WaitingAsync(), name + ": the owner's own Enter works as before");

        name = "Chat still opening at the start";
        paste = await world.DictateAsync(() => { }, onPageRead: count => { if (count == 1) world.Page = ChatB; });
        world.Check(paste.Pastes == 1 && !await world.WaitingAsync(), name + ": the chat that was clicked right before counts, so the draft goes in at once");

        foreach (var byKey in new[] { false, true })
        {
            name = "Another chat picked by " + (byKey ? "key" : "click") + " soon after the start";
            paste = await world.DictateAsync(() => { }, laterInTheFirstSecond: () => { if (byKey) world.PressKey(ChatB); else world.Click(ChatB); });
            world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft still belongs to the first one");
            world.Click(ChatA); await world.LookAsync(200); await world.LookAsync(1_000);
            world.Check(paste.Pastes == 1, name + ": it goes in there");
        }

        name = "Left while Sona still looked at the page";
        var early = "";
        paste = await world.DictateAsync(() =>
        {
            world.Call("RecordingTick");
            world.Check(early.StartsWith("Draft stays in Sona") && world.Label.StartsWith("Draft waits for "), name + ": the recording display catches up");
        }, onPageRead: count => { if (count == 1) world.OnScreen(() => { world.Leave(); early = world.Label; }); });
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft waits");
        world.Return(); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 1, name + ": it goes in after the return");

        name = "Another program owns the window";
        paste = await world.DictateAsync(world.Leave);
        world.Return(owner: 1); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0, name + ": the draft stays out");
        world.Lock();
    }

    private static async Task EndsAsync(World world)
    {
        var name = "Box gone";
        var paste = await world.DictateAsync(world.Leave);
        world.Return(box: null); await world.LookAsync(2_000); await world.LookAsync(120_000);
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": keeps waiting, in case it comes back");
        await world.LookAsync(60_000);
        world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Session == SessionState.Ready && world.Draft == Text, name + ": after three minutes the draft stays in Sona");
        world.Check(world.Copied == Text && world.Notice == ("Draft copied", "Stopped waiting. Ctrl+V to paste.") && world.Outcome == "ReturnTimedOut", name + ": the usual recovery copy and a clear notice follow");
        world.FocusBox(); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0, name + ": a box that returns later stays untouched");

        name = "Never came back";
        paste = await world.DictateAsync(world.Leave);
        await world.LookAsync(179_000);
        world.Check(await world.WaitingAsync(), name + ": still waiting just before the limit");
        await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Outcome == "ReturnTimedOut" && world.Copied == Text, name + ": three minutes are the limit");

        name = "Window closed";
        paste = await world.DictateAsync(world.Leave);
        world.WindowOpen = false; await world.LookAsync(200);
        world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Session == SessionState.Ready && world.Draft == Text, name + ": waiting ends at once and the draft stays");
        world.Check(world.Copied == Text && world.Notice == ("Draft copied", "Window closed. Ctrl+V to paste.") && world.Outcome == "ReturnWindowClosed", name + ": the notice says why");

        world.Settings.CopyOnInsertionFailure = false;
        await world.DictateAsync(world.Leave); await world.LookAsync(181_000);
        world.Check(world.Copied == "" && world.Notice == ("Draft ready", "Stopped waiting. Open to review."), "Without a recovery copy the notice still says that Sona stopped waiting");
        await world.DictateAsync(world.Leave); world.WindowOpen = false; await world.LookAsync(200);
        world.Check(world.Copied == "" && world.Notice == ("Draft ready", "Window closed. Open to review."), "Without a recovery copy the notice still says that the window was closed");
        world.Settings.CopyOnInsertionFailure = true;
    }

    // A stopped attempt changes the clipboard number too. That must not hide the owner's own copy.
    private static async Task NewerCopyAsync(World world)
    {
        const string copy = "The owner's newer copy.";
        async Task StaysAsync(string name, Func<EnterDeliveryFixture.FakeDelivery, Task> end, int stages)
        {
            var paste = await world.DictateAsync(world.Leave);
            world.OwnerCopies(copy); await end(paste);
            world.Check(paste.Pastes == 0 && paste.Stages == stages && !await world.WaitingAsync() && world.Copied == "" && paste.Clipboard == copy, "Newer copy, " + name + ": the owner's own clipboard always wins");
        }
        async Task StopOnceAsync(EnterDeliveryFixture.FakeDelivery paste, Action how)
        { paste.OnStage = () => { paste.OnStage = null; how(); }; world.Return(); await world.LookAsync(2_000); }

        await StaysAsync("then the time limit", _ => world.LookAsync(181_000), stages: 0);
        await StaysAsync("then a stopped attempt and the time limit", async paste => { await StopOnceAsync(paste, world.Leave); await world.LookAsync(181_000); }, stages: 1);
        await StaysAsync("then a stopped attempt and a lock", async paste => { await StopOnceAsync(paste, () => world.Click(ChatA)); world.Lock(); }, stages: 1);
        await StaysAsync("then three stopped attempts", async paste =>
        {
            paste.OnStage = () => world.Click(ChatA); world.Return();
            for (var i = 0; i < 6; i++) { await world.LookAsync(200); await world.LookAsync(10_000); }
        }, stages: 3);

        foreach (var newer in new[] { true, false })
        {
            var early = await world.DictateAsync(() =>
            {
                if (newer) world.Paste.OnSave = () => { world.Paste.OnSave = null; world.OwnerCopies(copy); };
                world.Paste.OnStage = () => { world.Paste.OnStage = null; world.Leave(); };
            });
            var waited = await world.WaitingAsync(); await world.LookAsync(181_000);
            world.Check(waited && early is { Pastes: 0, Stages: 1 } && world.Copied == (newer ? "" : Text) && early.Clipboard == (newer ? copy : Text),
                newer ? "Newer copy while Sona transcribes, then a stopped delivery: the owner's own clipboard wins there too" : "Stopped delivery without a newer copy: the recovery copy still follows");
        }
    }

    private static async Task OwnerFirstAsync(World world)
    {
        var name = "Typing in the box";
        var paste = await world.DictateAsync(world.Leave);
        world.Return(); await world.LookAsync(500);
        for (var i = 0; i < 5; i++) { world.PressKey(); await world.LookAsync(900); }
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft holds back");
        await world.LookAsync(200);
        world.Check(paste.Pastes == 1, name + ": it goes in after a second of quiet");

        name = "Typing in the box when the draft gets ready";
        paste = await world.DictateAsync(() => { world.Type(); world.Paste.OnSave = world.Type; });
        world.Check(paste.Pastes == 1 && world.PauseBeforePaste == 0, name + ": it goes in at once, like without the setting");

        name = "Command keys in the box when the draft gets ready";
        paste = await world.DictateAsync(() => { var pause = world.Paste.OnDelay!; world.Paste.OnDelay = milliseconds => { pause(milliseconds); world.PressKey(); }; world.PressKey(); });
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft holds back");
        await world.LookAsync(900);
        world.Check(paste.Pastes == 0, name + ": also during a short break");
        await world.LookAsync(200);
        world.Check(paste.Pastes == 1, name + ": it goes in after a second of quiet");

        name = "Held key";
        paste = await world.DictateAsync(world.Leave);
        world.Return(); world.Pressed = true; await world.LookAsync(2_000); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0, name + ": the draft holds back");
        world.Pressed = false; await world.LookAsync(500);
        world.Check(paste.Pastes == 0, name + ": also right after the key is let go");
        await world.LookAsync(600);
        world.Check(paste.Pastes == 1, name + ": then it goes in");

        name = "Selected text";
        paste = await world.DictateAsync(world.Leave);
        world.Return(); world.Selected = true; await world.LookAsync(2_000); await world.LookAsync(10_000);
        world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": a selection is never overwritten");
        world.Selected = false; await world.LookAsync(10_000);
        world.Check(paste.Pastes == 1, name + ": the draft goes in once nothing is selected");
    }

    private static async Task OwnerTakesOverAsync(World world)
    {
        async Task EndsWait(string name, Func<Task> act, string copied, SessionState? state = SessionState.Ready)
        {
            var paste = await world.DictateAsync(world.Leave);
            await world.LookAsync(1_000);
            var waited = await world.WaitingAsync();
            await act(); await world.LookAsync(200);
            world.Check(waited && !await world.WaitingAsync() && world.Session == state && world.Copied == copied, name + " ends the wait");
            world.Return(); await world.LookAsync(2_000); await world.LookAsync(10_000);
            world.Check(paste.Pastes == 0, name + ": the draft does not go in later");
        }
        Task Do(Action act) { act(); return Task.CompletedTask; }

        await EndsWait("The X on the notice", () => Do(() => world.OverlayButton("NoticeDismiss").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))), copied: "");
        world.Check(world.Draft == Text && world.Outcome == "ReturnStopped" && world.StatusText == "Draft ready", "The X on the notice keeps the draft in Sona");
        await EndsWait("Editing the draft in Sona", () => Do(() => world.DraftBox.Text = "My own version."), copied: "");
        world.Check(world.Draft == "My own version.", "The owner's edit stays");
        await EndsWait("Copying text by hand", () => Do(() => world.DraftBox.RaiseEvent(new DataObjectCopyingEventArgs(new DataObject("fixture"), false))), copied: "");
        await EndsWait("Copy draft on Home", () => Do(() => world.Call("Copy_Click", world, new RoutedEventArgs())), copied: Text);
        await EndsWait("Copying it from History", () => Do(() => world.CopyFromHistory(Text)), copied: Text);
        await EndsWait("Turning the setting off", () => Do(() => world.Settings.InsertOnReturn = false), copied: "");
        world.Settings.InsertOnReturn = true;
        await EndsWait("Turning automatic insertion off", () => Do(() => world.Settings.AutoInsert = false), copied: "");
        world.Settings.AutoInsert = true;
        await EndsWait("Clear", () => Do(() => world.Call("Clear_Click", world, new RoutedEventArgs())), copied: "", state: null);
        await EndsWait("Locking or sleep", () => Do(world.Lock), copied: Text, state: SessionState.Cancelled);

        var name = "Copying something else from History";
        var first = await world.DictateAsync(world.Leave);
        world.CopyFromHistory("An older fixture draft."); await world.LookAsync(200);
        world.Check(await world.WaitingAsync(), name + ": the draft still waits");
        world.Lock();

        name = "The X on another message";
        first = await world.DictateAsync(world.Leave); await world.LookAsync(200);
        world.Call("ShowShortcutNotice", "Dictation failed", "Something about another recording.");
        await world.CloseMessageAsync();
        world.Check(!world.MessageShown && await world.WaitingAsync(), name + ": it closes that message at once, and the draft still waits");
        await world.LookAsync(200);
        world.Check(world.Notice.Title == "Draft waiting", name + ": the waiting notice comes back");
        world.Return(); await world.LookAsync(2_000);
        world.Check(first.Pastes == 1, name + ": the draft goes in after the return");

        name = "Insert shortcut";
        first = await world.DictateAsync(world.Leave);
        await (Task)world.Call("InsertReadyAsync", world.Focused)!;
        world.Check(first.Pastes == 1 && !await world.WaitingAsync(), name + ": the owner puts the draft where they want");
        world.Return(); await world.LookAsync(2_000);
        world.Check(first.Pastes == 1, name + ": it does not go in twice");
    }

    // With "Always replace the clipboard" on, the owner can paste a waiting draft first.
    private static async Task PastedByHandAsync(World world)
    {
        world.Settings.CopyToClipboard = true;
        async Task<EnterDeliveryFixture.FakeDelivery> ComeBackAsync(Func<EnterDeliveryFixture.FakeDelivery, Task> act, string text = Text)
        {
            var paste = await world.DictateAsync(world.Leave, text);
            world.Check(world.Copied == text && await world.WaitingAsync(), "The draft waits and is on the clipboard too");
            world.Pass(1_000); world.PressKey(); world.Pass(100); world.Return(); await world.LookAsync(200);
            await act(paste); await world.LookAsync(2_000); await world.LookAsync(10_000);
            return paste;
        }
        async Task KeepsOutAsync(string name, Func<EnterDeliveryFixture.FakeDelivery, Task> act, string text = Text)
        {
            var paste = await ComeBackAsync(act, text);
            world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Draft == text && world.Outcome == "ReturnMaybePasted" && world.Notice == ("Check the draft", "Look before pasting again."), name + ": it does not go in twice, and a notice says so");
        }
        async Task TypeAsync(EnterDeliveryFixture.FakeDelivery paste, string content) { world.PressKey(); paste.Content = content; await world.LookAsync(300); }

        await KeepsOutAsync("Pasted by hand from a menu", paste => { paste.Content = "Hello.\n\nThe waiting\u00A0fixture\n\uFEFF\ndraft. And more."; return Task.CompletedTask; });
        await KeepsOutAsync("Pasted and sent by hand", async paste => { await TypeAsync(paste, Text); await TypeAsync(paste, ""); });
        await KeepsOutAsync("Pasted and sent by hand before Sona looked", paste => TypeAsync(paste, ""));
        await KeepsOutAsync("Pasted by hand and changed", async paste => { await TypeAsync(paste, Text); await TypeAsync(paste, "The waiting fixture draft, with one more word."); });
        await KeepsOutAsync("Short draft that the box already contains", paste => { paste.Content = "Yes. The rest follows tomorrow."; return Task.CompletedTask; }, "Yes.");
        await KeepsOutAsync("Pasted and sent by hand, then away within a second", async paste =>
        {
            await TypeAsync(paste, Text); await TypeAsync(paste, ""); world.Leave(); await world.LookAsync(20_000); world.Return();
        });
        await KeepsOutAsync("Pasted over selected text and sent by hand", async paste =>
        {
            world.Selected = true; world.PressKey(); await world.LookAsync(20); await TypeAsync(paste, Text); world.Selected = false; await TypeAsync(paste, ""); world.OpenPanel(); world.FocusBox();
        });
        foreach (var (next, act, expected) in new (string, Action, (string, string))[]
        {
            ("", () => { }, ("Check the draft", "Look before pasting again.")), (", then another chat", () => world.Click(ChatB), ("Draft ready", "Page changed. Open to review.")),
            (", then another app", world.Leave, ("Draft ready", "Open to review or copy."))
        })
        {
            var paste = await world.DictateAsync(() =>
            {
                var pause = world.Paste.OnDelay!; var pauses = 0; world.PressKey();
                // Sent with the mouse, the draft leaves no trace.
                world.Paste.OnDelay = milliseconds => { pause(milliseconds); if (++pauses == 5) world.PressKey(); if (pauses == 8) act(); };
            });
            var waited = await world.WaitingAsync(); var notice = world.Notice; world.Return(); await world.LookAsync(2_000); await world.LookAsync(10_000);
            world.Check(!waited && paste.Pastes == 0 && world.Draft == Text && notice == expected, "Pasted by hand while Sona still held back" + next + ": it does not wait to go in a second time, and a notice says so");
        }
        var other = await ComeBackAsync(paste => { paste.Content = "Hello. The waiting"; return Task.CompletedTask; });
        world.Check(other.Pastes == 1 && !await world.WaitingAsync(), "Something else in the box, and keys pressed only before the return: the draft goes in");
        other = await world.DictateAsync(() => { world.Pass(1_000); world.PressKey(); world.Pass(5_000); world.Page = ChatB; });
        world.Page = ChatA; await world.LookAsync(10_000);
        world.Check(other.Pastes == 1 && !await world.WaitingAsync(), "Keys pressed in the box before the draft was there: the draft goes in");
        other = await world.DictateAsync(world.Leave);
        world.Return(ChatB); await world.LookAsync(2_000);
        world.PressKey(ChatA, opensAfter: 250); await world.LookAsync(50); await world.LookAsync(300);
        world.Check(other.Pastes == 0 && await world.WaitingAsync(), "The key that opened the right chat did not paste anything: the draft still waits");
        await world.LookAsync(1_000);
        world.Check(other.Pastes == 1, "The key that opened the right chat did not paste anything: the draft goes in");
        other = await ComeBackAsync(_ => { world.Type(); return Task.CompletedTask; });
        world.Check(other.Pastes == 1, "Plain typing after the return cannot paste, so the draft goes in after a pause");
        world.Settings.CopyToClipboard = false;
    }

    // Only a dictation that brings text of its own replaces a waiting draft.
    private static async Task NextRecordingAsync(World world)
    {
        const string next = "The second fixture draft.";
        async Task GoesOnAsync(string name, string status, Func<Task> act)
        {
            await world.DictateAsync(world.Leave); await act();
            world.Check(world.Session == SessionState.Ready && await world.WaitingAsync() && world.Draft == Text && world.Copied == "" && world.StatusText == status, name + ": the earlier draft goes on waiting");
            await world.LookAsync(1_000);
            world.Check(world.Notice.Title == "Draft waiting", name + ": and the notice comes back");
            world.Return(); await world.LookAsync(2_000);
            world.Check(world.Paste is { Pastes: 1, Enters: 0, Payload: Text } && world.Session == SessionState.Inserted, name + ": it goes in after the return");
        }
        await GoesOnAsync("Shortcut only touched", "Draft waiting", async () => world.Check(!await world.TouchShortcutAsync(), "A touched shortcut starts no recording"));
        await GoesOnAsync("Next recording refused", "Something needs attention", async () =>
        {
            var model = world.Settings.Model; world.Settings.Model = "base";
            world.Check(!await world.StartAsync(), "Without its speech model Sona starts no recording"); world.Settings.Model = model;
        });
        await GoesOnAsync("Next recording cancelled twice", "Draft waiting", async () => { await world.StartAndCancelAsync(); await world.CancelAsync(); });
        await GoesOnAsync("Next recording cancelled while Sona transcribes", "Draft waiting", () => world.DictateAsync(world.Leave, next, whileTranscribing: world.RequestCancel));
        await GoesOnAsync("Next recording without words", "No draft to insert", () => world.DictateAsync(() =>
        {
            world.Leave();
            world.Check(world.ShownTarget.StartsWith("Draft waits for "), "The display of the next recording follows that recording");
        }, text: ""));

        var name = "Next recording cancelled, but its words stay on Home";
        var first = await world.DictateAsync(world.Leave);
        await world.StartAndCancelAsync(() =>
        {
            world.DraftBox.Text = "Words of the next recording."; world.Call("Copy_Click", world, new RoutedEventArgs());
            world.Check(world.Waits, name + ": copying them has nothing to do with the earlier draft");
            world.OwnerCopies("fixture prior clipboard");
        });
        world.Check(!await world.WaitingAsync() && world.Draft == "Words of the next recording." && world.Outcome == "ReturnReplaced", name + ": they are not overwritten, so the earlier draft stops waiting");

        name = "Next recording cancelled, with the earlier draft copied by hand";
        await world.DictateAsync(world.Leave);
        await world.StartAndCancelAsync(() => world.Call("Copy_Click", world, new RoutedEventArgs()));
        world.Check(!await world.WaitingAsync() && world.Copied == Text, name + ": it does not come back");

        name = "Next dictation";
        first = await world.DictateAsync(world.Leave);
        var second = await world.DictateAsync(() => world.Check(world.Waits && world.Copied == "", name + ": the first draft waits until the second one is there"), next);
        world.Check(world.Copied == Text && first.Pastes == 0 && second is { Pastes: 1, Payload: next, Clipboard: Text } && !await world.WaitingAsync(), name + ": the first draft gets a recovery copy, the second one goes in");
        world.Check(world.Notice == ("Draft copied", "The earlier one. Ctrl+V to paste.") && world.Detail.EndsWith("Your earlier draft stopped waiting. It is on the clipboard now."), name + ": a notice says where the first one is");
        await world.LookAsync(10_000);
        world.Check(first.Pastes == 0 && second.Pastes == 1, name + ": the first draft does not follow later");

        name = "Next dictation, without a recovery copy";
        world.Settings.CopyOnInsertionFailure = false;
        await world.DictateAsync(world.Leave); second = await world.DictateAsync(() => { }, next);
        world.Check(second.Pastes == 1 && world.Copied == "" && world.Notice == ("Stopped waiting", "Another recording took its place."), name + ": the notice does not promise one");
        world.Settings.CopyOnInsertionFailure = true;

        name = "Next dictation, copied by the owner's own rule";
        world.Settings.CopyToClipboard = true;
        await world.DictateAsync(world.Leave); second = await world.DictateAsync(() => { }, next);
        world.Check(second.Pastes == 1 && world.Copied == next && world.Notice == ("Stopped waiting", "Another recording took its place."), name + ": the notice does not call that the earlier draft");
        world.Settings.CopyToClipboard = false;

        name = "Next dictation waits too";
        await world.DictateAsync(world.Leave);
        second = await world.DictateAsync(world.Leave, next);
        world.Check(world.Copied == Text && await world.WaitingAsync() && world.Draft == next, name + ": it takes the place of the first one");
        world.Check(world.StatusText == "Draft waiting" && world.Detail.EndsWith("Your earlier draft stopped waiting. It is on the clipboard now."), name + ": Home says where the first one is");
        await world.LookAsync(181_000);
        world.Check(world.Copied == next && world.Notice == ("Draft copied", "Stopped waiting. Ctrl+V to paste."), name + ": it gets a recovery copy of its own");

        name = "Next dictation stays in Sona";
        await world.DictateAsync(world.Leave); world.Page = null;
        second = await world.DictateAsync(world.Leave, next, keepPage: true);
        world.Check(second.Pastes == 0 && world.Copied == next && !await world.WaitingAsync() && world.Notice == ("Draft copied", "Focus changed. Ctrl+V to paste."), name + ": the notice is about the new draft");
        world.Check(world.Detail.EndsWith("Your earlier draft stopped waiting. History has it, unless history was paused."), name + ": Home says where the first one is");

        name = "Locked during the next recording";
        first = await world.DictateAsync(world.Leave);
        second = await world.DictateAsync(world.Lock, next); await world.OperationAsync();
        world.Check(!await world.WaitingAsync() && first.Pastes == 0 && world.Copied == Text, name + ": the earlier draft stops waiting and gets its recovery copy");
        world.Check(second.Pastes == 0 && world.Session == SessionState.Ready && world.Draft == next && world.Detail.StartsWith("The PC was locked"), name + ": the words of this recording are kept for review");

        name = "Locked while Sona transcribes";
        var locked = await world.DictateAsync(() => { }, whileTranscribing: world.Lock);
        world.Check(locked.Pastes == 0 && !await world.WaitingAsync() && world.Session == SessionState.Ready && world.Draft == Text && world.Detail.StartsWith("The PC was locked"), name + ": the words are kept and nothing is pasted");
    }

    private static async Task LastMomentAsync(World world)
    {
        var name = "Click right before the paste";
        var paste = await world.DictateAsync(world.Leave);
        paste.OnStage = () => { paste.OnStage = null; world.Click(ChatB); };
        world.Return(); await world.LookAsync(2_000);
        world.Check(paste is { Pastes: 0, Stages: 1, Clipboard: "fixture prior clipboard" } && await world.WaitingAsync(), name + ": nothing is pasted and the clipboard is as before");
        await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0, name + ": the newly opened chat stays empty");
        world.Click(ChatA); await world.LookAsync(200); await world.LookAsync(1_000);
        world.Check(paste is { Pastes: 1, Enters: 0 }, name + ": the first chat still gets the draft");

        foreach (var staged in new[] { false, true })
        {
            name = "Chat changes right before the paste" + (staged ? ", with the draft already on the clipboard" : "");
            paste = await world.DictateAsync(world.Leave);
            if (staged) paste.OnStage = () => world.Page = ChatB; else paste.OnSave = () => world.Page = ChatB;
            world.Return(); await world.LookAsync(2_000);
            world.Check(paste is { Pastes: 0, Clipboard: "fixture prior clipboard" } && paste.Stages == (staged ? 1 : 0) && await world.WaitingAsync(), name + ": the page is read again at the last moment");
            world.Lock();
        }

        foreach (var readable in new[] { true, false })
        {
            name = "Chat changes between paste and Enter" + (readable ? "" : ", in a box that cannot be read");
            paste = await world.DictateAsync(() => { world.Paste.Unreadable = !readable; world.Paste.AfterPaste = () => world.Page = ChatB; }, enter: true);
            world.Check(paste is { Pastes: 1, Enters: 0 } && !await world.WaitingAsync() && world.Session == SessionState.Inserted, name + ": Enter is held back");
        }

        name = "Three interrupted attempts";
        paste = await world.DictateAsync(world.Leave);
        paste.OnStage = () => world.Click(ChatA);
        world.Return();
        for (var i = 0; i < 6; i++) { await world.LookAsync(200); await world.LookAsync(10_000); }
        world.Check(paste is { Pastes: 0, Stages: 3 } && !await world.WaitingAsync() && world.Session == SessionState.Ready && world.Copied == Text, name + ": Sona gives up and keeps the draft");

        name = "Stopped during the paste";
        paste = await world.DictateAsync(world.Leave);
        paste.OnSave = () => world.OverlayButton("NoticeDismiss").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        world.Return(); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Session == SessionState.Ready && world.Outcome == "ReturnStopped", name + ": the X still counts");

        name = "Unclear paste";
        paste = await world.DictateAsync(world.Leave);
        paste.Partial = true;
        world.Return(); await world.LookAsync(2_000); await world.LookAsync(10_000);
        world.Check(paste is { Pastes: 1, Enters: 0 } && !await world.WaitingAsync() && world.Notice == ("Check the draft", "Look before pasting again."), name + ": no second attempt, but a warning");
    }

    /// <summary>What happens while Sona looks for the box at the start, up to the end of the dictation.</summary>
    private static async Task FirstLooksAsync(World world)
    {
        const int other = 9;
        foreach (var enter in new[] { false, true })
            foreach (var hasPage in new[] { true, false })
            {
                var with = (enter ? ", stopped with Enter" : "") + (hasPage ? "" : ", in an app without a page");
                async Task Play(bool goesIn, string name, Func<int, TargetCaptureResult?> looks, Action? whileSpeaking = null)
                {
                    world.Page = hasPage ? ChatA : null;
                    var paste = await world.DictateAsync(whileSpeaking ?? (() => { }), enter: enter, keepPage: true, settled: true, looks: looks);
                    world.Check(goesIn ? paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0) && world.Session == SessionState.Inserted
                        : paste is { Pastes: 0, Enters: 0 } && world.Copied == Text && world.Session == SessionState.Ready && !await world.WaitingAsync(), name + with);
                    world.Lock();
                }
                await Play(true, "The app reports its focus during the first look: the draft goes in", look => look == 1 ? world.BoxDuringFocusChange() : null);
                await Play(true, "Frame first, then the box: the draft goes in", look => { if (look == 1) return world.Frame(); if (look == 2) world.FocusBox(); return null; });
                if (hasPage)
                {
                    await Play(false, "A click on another chat during the first look: the draft stays in Sona", look => { if (look != 1) return null; world.Click(ChatB); return world.BoxDuringFocusChange(); });
                    await Play(false, "Frame, then a click on another chat: the draft stays in Sona", look => { if (look == 1) return world.Frame(); if (look == 2) world.Click(ChatB); return null; });
                    await Play(false, "Frame, a focus change by the app, then a click on another chat: the draft stays in Sona", look => { if (look == 2) world.ReportFocus(); if (look == 3) world.Click(ChatB); return look < 3 ? world.Frame() : null; });
                    await Play(false, "A click opens a document in another chat, and it settles: the draft stays in Sona", look => { if (look == 1) return world.Frame(); if (look != 2) return world.Document(); world.Click(ChatB); return world.DuringFocusChange(world.Document()); });
                    await Play(false, "Page first, then a key opens a box in another chat: the draft stays in Sona", look => { if (look == 1) return world.PageItself(); if (look == 2) { world.PressKey(ChatB); world.ReportFocus(); } return null; });
                    await Play(true, "Page first, then the box: the draft goes in", look => { if (look == 1) return world.PageItself(); if (look == 2) world.ReportFocus(); return null; });
                    await Play(false, "Frame, box, then a click on another chat: the draft stays in Sona", look => { if (look == 3) world.Click(ChatB); return look == 1 ? world.Frame() : look == 2 ? world.BoxDuringFocusChange() : null; });
                }
                await Play(false, "The box goes away and another one has the focus at the end: the draft stays in Sona", look => look == 1 ? world.BoxDuringFocusChange() : look == 2 ? world.Frame() : null, () => world.Return(world.Page, other));
                await Play(false, "A click opens a document, and another box has the focus at the end: the draft stays in Sona", look => { if (look == 1) return world.Frame(); if (look == 2) { world.Click(world.Page); world.FocusBox(); return world.Document(); } return null; }, () => world.Return(world.Page, other));
                await Play(false, "A typed sign opens another box during the looks: the draft stays in Sona", look => { if (look == 1) return world.Frame(); if (look == 2) { world.Type(); world.Return(world.Page, other); } return null; });
            }
        world.Page = ChatA;
    }

    private static async Task TodayAsync(World world)
    {
        var name = "Unknown page";
        world.Page = null;
        var paste = await world.DictateAsync(world.Leave, keepPage: true);
        world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Copied == Text && world.Notice == ("Draft copied", "Focus changed. Ctrl+V to paste."), name + ": nothing to prove later, so the draft stays in Sona");
        world.Return(); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0, name + ": and nothing goes in later");

        name = "Setting off";
        world.Settings.InsertOnReturn = false;
        paste = await world.DictateAsync(() =>
        {
            world.Leave();
            world.Check(world.Label.StartsWith("Draft stays in Sona"), name + ": the recording display is as before");
        });
        world.Check(paste.Pastes == 0 && !await world.WaitingAsync() && world.Copied == Text && world.Notice == ("Draft copied", "Focus changed. Ctrl+V to paste."), name + ": the draft stays in Sona");
        world.Return(); await world.LookAsync(2_000);
        world.Check(paste.Pastes == 0, name + ": and nothing goes in later");
        world.Settings.InsertOnReturn = true;
    }

    /// <summary>The pretend desktop: one app with a text box, and everything else.</summary>
    private sealed class World : IDisposable
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly DraftTarget original = new(12345, Environment.ProcessId, [1, 2, 3], 0);
        private readonly MainWindow window;
        private readonly Insertion insertion;
        private readonly byte[] sound = new byte[64000];
        private (nint Window, int Owner) front;
        private DraftTarget? focused;
        private long skipped, keyAt, commandAt;
        private (string? Page, long At)? opening;
        public readonly Action<bool, string> Check;
        public Preferences Settings { get; }
        public EnterDeliveryFixture.FakeDelivery Paste { get; private set; } = new();
        public List<string> Typed { get; } = [];
        public string? Page { get; set; } = ChatA;
        public int PagesRead { get; private set; }
        /// <summary>Looks that came back to the box where the dictation started.</summary>
        public int LaterLooks { get; private set; }
        public Action<int>? OnPageRead { get; set; }
        /// <summary>This many looks at the page fail from now on, like in a busy app.</summary>
        public int FailingLooks { get; set; }
        /// <summary>Set to stop Sona before its next look at the page.</summary>
        public Task? HoldLooks { get; set; }
        /// <summary>The focus is on the window frame until the owner clicks into the box. No page shows from there.</summary>
        public bool OnTheFrame { get; set; }
        public bool WindowOpen { get; set; } = true;
        public bool Pressed { get; set; }
        public bool Selected { get; set; }
        public string Copied { get; private set; } = "";
        /// <summary>How long Sona let the page settle before it touched the clipboard.</summary>
        public int PauseBeforePaste { get; private set; }
        public string LabelWhileWorking { get; private set; } = "";

        public World(Action<bool, string> check)
        {
            Check = check;
            front = (original.Window, original.OwnerProcessId); focused = original;
            Insertion? self = null;
            insertion = self = new Insertion(() => focused is { } box ? box with { FocusEpoch = self!.FocusEpoch } : null, () => false,
                text => { Typed.Add(text); return (uint)text.Length * 2; })
            {
                ForegroundForTests = () => front, WindowOpenForTests = () => WindowOpen, SelectionForTests = () => Selected,
                // Sona follows its box without the focus. Outside any box, it looks at the page in front.
                PlaceForTests = (box, needsFocus) =>
                {
                    var place = FailingLooks > 0 || OnTheFrame && focused == null ? null : box == null ? FieldPlace.FromPage([new(Page, "Chat")])
                        : !needsFocus || Insertion.SameFieldIdentity(box, focused) ? FieldPlace.From([new(Page, "Chat")], "Message") : null;
                    if (FailingLooks > 0) FailingLooks--;
                    if (!needsFocus) LaterLooks++;
                    PagesRead++; OnPageRead?.Invoke(PagesRead); return place;
                },
                PauseForTests = async milliseconds =>
                {
                    if (self!.ClockForTests == null) { await Task.Delay(milliseconds); return; }
                    if (HoldLooks is { } hold) await hold;
                    betweenLooks?.Invoke();
                    Pass(milliseconds);
                },
                // A click stays noticeable until someone asks, like in Windows.
                ClickedForTests = () => (Interlocked.Exchange(ref clicks, 0) > 0, Pressed),
                KeyPressedAt = () => keyAt, CommandPressedAt = () => commandAt
            };
            window = new MainWindow(["--test-ui"], insertion)
            {
                PreparationForTests = _ => Task.CompletedTask, ClipboardForTests = text => { Copied = text; OwnerCopies(text); }, PageReadLimit = 10_000
            };
            Settings = (Preferences)Field("preferences")!;
            for (var i = 1; i < sound.Length; i += 2) sound[i] = 8;
        }
        private int clicks;
        /// <summary>Sona's own timer asks about clicks. This waits until it has asked about the last one.</summary>
        public async Task ClickNoticedAsync() { for (var i = 0; i < 200 && clicks > 0; i++) await Task.Delay(20); }
        private Action? betweenLooks;
        // Only the pauses and waits of a test move this clock, so a busy computer changes no result.
        private readonly long began = Environment.TickCount64;
        public long Now => insertion.ClockForTests == null ? Environment.TickCount64 : began + skipped;
        private object? Field(string name) => typeof(MainWindow).GetField(name, Hidden)!.GetValue(window);
        public object? Call(string name, params object?[] arguments) => typeof(MainWindow).GetMethod(name, Hidden)!.Invoke(window, arguments);
        private T Part<T>(string name) where T : class => (T)window.FindName(name);
        private T OverlayPart<T>(string name) where T : class => (T)window.OverlayForTests.FindName(name);

        public DraftTarget Focused => focused! with { FocusEpoch = insertion.FocusEpoch };
        public SessionState? Session => window.SessionForTests;
        public TextBox DraftBox => Part<TextBox>("Draft");
        public string Draft => DraftBox.Text;
        public string StatusText => Part<TextBlock>("Status").Text;
        public string Detail => Part<TextBlock>("StatusDetail").Text;
        public string Label => ((RecordingDestinationContext)Field("destinationContext")!).Label;
        public JsonElement Delivery => JsonSerializer.SerializeToElement(Field("lastDelivery"));
        public string? Outcome => Delivery.GetProperty("Outcome").GetString();
        /// <summary>The last draft that stayed in Sona, as the status reports it.</summary>
        public string? Retained => JsonSerializer.SerializeToElement(Field("lastRetainedDelivery")).GetProperty("Outcome").GetString();
        public void CopyFromHistory(string draft) =>
            Call("CopyHistoryDraft_Click", new Button { Tag = new HistoryItem(Guid.NewGuid(), DateTimeOffset.Now, draft, draft) }, new RoutedEventArgs());
        public Button OverlayButton(string name) => OverlayPart<Button>(name);
        public (string Title, string Hint) Notice => OverlayPart<FrameworkElement>("NoticeDisplay").Visibility == Visibility.Visible
            ? (OverlayPart<TextBlock>("NoticeTitle").Text, OverlayPart<TextBlock>("NoticeHint").Text) : ("", "");
        public int PageReadLimit { set => window.PageReadLimit = value; }
        public Task PageReadAsync() => window.StartPageForTests;
        public bool MessageShown => ((DispatcherTimer)Field("barPreview")!).IsEnabled;
        /// <summary>The X on a message that is not about a waiting draft.</summary>
        public async Task CloseMessageAsync()
        {
            typeof(Overlay).GetMethod("Cancel_Click", Hidden)!.Invoke(window.OverlayForTests, [window, new RoutedEventArgs()]);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
        public string ShownTarget => OverlayPart<TextBlock>("PanelTarget").Text;
        public bool TimerRuns => ((DispatcherTimer)Field("timer")!).IsEnabled;
        public bool NeverShown => !window.IsVisible && !window.OverlayForTests.IsVisible;
        public bool Waits => Field("waitingDraft") != null;
        /// <summary>The owner locks the PC.</summary>
        public void Lock() => window.OnSessionSwitch(Microsoft.Win32.SessionSwitchReason.SessionLock);
        /// <summary>Esc, or the X on the recording display.</summary>
        public void RequestCancel() => window.CancelForTests();
        public async Task CancelAsync() { RequestCancel(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
        public Task<bool> StartAsync() => window.BeginForTestsAsync();
        public async Task StartAndCancelAsync(Action? whileSpeaking = null) { await StartAsync(); whileSpeaking?.Invoke(); await CancelAsync(); }
        /// <summary>Ctrl+Win pressed for something else, such as Ctrl+Win+Arrow.</summary>
        public Task<bool> TouchShortcutAsync() => window.BeginShortcutForTestsAsync(hold: true);
        public void OwnerCopies(string text) { Paste.Clipboard = text; Paste.Sequence++; }
        public void OnScreen(Action act) => window.Dispatcher.Invoke(act);
        public Task OperationAsync() => (Task)Field("operation")!;

        public async Task<bool> WaitingAsync()
        {
            var reply = await (Task<AgentReply>)Call("HandleAgentAsync", new AgentRequest("status", default), CancellationToken.None)!;
            var status = JsonSerializer.SerializeToElement(reply.Data, AgentProtocol.Json);
            var waiting = status.GetProperty("waitingForReturn").GetBoolean();
            if (waiting && status.GetProperty("state").GetString() != "busy") Check(false, "A waiting draft has to keep updates away");
            return waiting;
        }

        /// <summary>One whole dictation that starts in the box of the first chat.</summary>
        public async Task<EnterDeliveryFixture.FakeDelivery> DictateAsync(Action whileSpeaking, string text = Text, bool enter = false, bool realClock = false, bool keepPage = false, bool waitForPage = true, int afterLooks = 0, Action<int>? onPageRead = null, Action? inTheFirstHalfSecond = null, Action? laterInTheFirstSecond = null, Action? whileTranscribing = null, Func<Task>? transcribing = null, int failingLooks = 0, bool settled = false, bool outside = false, bool held = false, Func<int, TargetCaptureResult?>? looks = null)
        {
            skipped = Math.Max(skipped, Environment.TickCount64 - began);
            insertion.ClockForTests = realClock ? null : () => Now;
            Move(outside ? null : original, (original.Window, original.OwnerProcessId), "Chat app");
            window.TargetCaptureForTests = outside ? () => focused == null ? OnThePage() : Ready() : null;
            if (looks != null) { var look = 0; window.TargetCaptureForTests = () => looks(++look) ?? Ready(); }
            if (settled) Pass(1_000);
            if (!keepPage) Page = ChatA;
            FailingLooks = failingLooks;
            WindowOpen = true; Pressed = held; Selected = false; clicks = 0; keyAt = commandAt = 0; opening = null; Typed.Clear(); PagesRead = LaterLooks = 0; OnPageRead = onPageRead;
            // The pauses during the start are 50 ms long. So the fifth ends after 250 ms and the fifteenth after 750 ms.
            var pauses = 0; betweenLooks = () => { pauses++; if (pauses == 5) inTheFirstHalfSecond?.Invoke(); if (pauses == 15) laterInTheFirstSecond?.Invoke(); };
            var paste = Paste = new(); insertion.PasteTransportForTests = paste; PauseBeforePaste = 0;
            paste.OnDelay = milliseconds => { Pass(milliseconds); if (paste.Pastes == 0) PauseBeforePaste += milliseconds; };
            window.ClipboardSequenceForTests = () => paste.Sequence;
            window.RecognitionForTests = async (_, _) =>
            {
                LabelWhileWorking = Label; whileTranscribing?.Invoke();
                if (transcribing != null) await transcribing();
                return text;
            };
            var microphone = new EnterDeliveryFixture.Capture(); window.RecorderForTests = () => new Recorder(_ => microphone);
            Copied = "";
            if (!await window.BeginForTestsAsync()) throw new InvalidOperationException("The pretend recording did not start.");
            microphone.Emit(sound);
            if (waitForPage) await PageReadAsync();
            if (afterLooks > 0)
            {
                while (PagesRead < afterLooks) await Task.Delay(5);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            whileSpeaking();
            if (!enter) await window.StopForTestsAsync();
            else { Call("FinishAndSendShortcut", Call("ReadSubmitFocusEpoch") as long? ?? -1); await OperationAsync(); }
            return paste;
        }

        // The focus is on the page itself, not in a text box.
        private TargetCaptureResult OnThePage() => OnTheFrame ? OnThePageItself() with { Status = TargetCaptureStatus.UnsupportedControl, ControlTypeId = 50033, ReadOnly = null } : OnThePageItself();
        private TargetCaptureResult OnThePageItself() => new(null, TargetCaptureStatus.ReadOnlyField)
        { ForegroundWindow = original.Window, WindowProcessId = original.OwnerProcessId, ProviderProcessId = original.ProcessId, ControlTypeId = 50030, ReadOnly = true, Stable = true, WindowStable = true, FieldInForegroundWindow = true, RuntimeIdentityHash = TargetCaptureResult.HashRuntimeId([5, 5]), FocusEpochBefore = insertion.FocusEpoch, FocusEpochAfter = insertion.FocusEpoch };
        private TargetCaptureResult Ready() => new(Focused, TargetCaptureStatus.Ready)
        { ForegroundWindow = original.Window, WindowProcessId = original.OwnerProcessId, ProviderProcessId = original.ProcessId, ControlTypeId = 50004, Stable = true, WindowStable = true, FieldInForegroundWindow = true, RuntimeIdentityHash = TargetCaptureResult.HashRuntimeId(Focused.RuntimeId), FocusEpochBefore = insertion.FocusEpoch, FocusEpochAfter = insertion.FocusEpoch };

        /// <summary>The app reports its focus while Sona looks at the box.</summary>
        public TargetCaptureResult BoxDuringFocusChange() => DuringFocusChange(Ready());
        public TargetCaptureResult DuringFocusChange(TargetCaptureResult box)
        {
            ReportFocus();
            return box with { Target = null, Status = TargetCaptureStatus.FocusChanged, Stable = false, Password = false, Enabled = true, FocusEpochBefore = insertion.FocusEpoch - 1, FocusEpochAfter = insertion.FocusEpoch };
        }
        /// <summary>The app tells Windows about a focus. The same box keeps it.</summary>
        public void ReportFocus() => insertion.ObserveFocusEvent(0, 0);
        public TargetCaptureResult PageItself() => OnThePageItself();
        /// <summary>A document that can be written in, like in Word.</summary>
        public TargetCaptureResult Document() => Ready() with { ControlTypeId = 50030, ReadOnly = false, Password = false, Enabled = true };
        /// <summary>Sona sees the window frame only.</summary>
        public TargetCaptureResult Frame() => OnThePageItself() with { Status = TargetCaptureStatus.UnsupportedControl, ControlTypeId = 50033, ReadOnly = null };

        /// <summary>Time passes, then Sona's timer looks once.</summary>
        public Task LookAsync(int milliseconds) { Pass(milliseconds); return window.LookForReturnForTestsAsync(); }
        public void Pass(int milliseconds)
        {
            Interlocked.Add(ref skipped, milliseconds);
            if (opening is { } chat && Now >= chat.At) { Page = chat.Page; opening = null; }
        }
        public void Leave() => Move(new(67890, Environment.ProcessId, [7], 0), (67890, original.OwnerProcessId + 1), "Other app");
        public void OpenPanel() => Move(null, (original.Window, original.OwnerProcessId), "Chat app");
        public void FocusBox() => Move(original, (original.Window, original.OwnerProcessId), "Chat app");
        public void Return(string? page = ChatA, int? box = 1, int owner = 0)
        {
            Page = page;
            Move(box == null ? null : box == 1 ? original : original with { RuntimeId = [box.Value] }, (original.Window, original.OwnerProcessId + owner), "Chat app");
        }
        /// <summary>Another chat opens in the same box, at once or a moment later. Nothing tells Windows about it.</summary>
        public void Click(string? page, int opensAfter = 0) { Interlocked.Increment(ref clicks); opening = (page, Now + opensAfter); Pass(0); }
        public void PressKey(string? page = null, int opensAfter = 0) { keyAt = commandAt = Now; if (page != null) { opening = (page, Now + opensAfter); Pass(0); } }
        /// <summary>Letters and words. They cannot open another chat.</summary>
        public void Type() => keyAt = Now;
        private void Move(DraftTarget? box, (nint Window, int Owner) window, string app)
        {
            focused = box; front = window; insertion.ObserveFocusEvent(0, 0);
            if (this.window != null) Call("ApplyActiveApplication", new ActiveApplication(window.Window, window.Owner, app, insertion.FocusEpoch));
        }
        public void Dispose() { window.CancelForTests(); window.RequestQuit(); }
    }
}
