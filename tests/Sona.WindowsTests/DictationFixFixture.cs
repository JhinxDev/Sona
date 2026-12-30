using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Sona.App;
using Sona.App.Audio;
using Sona.App.Windows;
using Sona.Core;

/// <summary>
/// Regressions for microphone choice, kept recordings, start failures, lock and sleep,
/// History edits and busy agent commands. The window is never shown, the microphone,
/// recognition and paste are pretend, and the profile is a throwaway folder.
/// </summary>
internal static class DictationFixFixture
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    public static object Run(string output)
    {
        output = Path.GetFullPath(output); if (Directory.Exists(output)) throw new IOException("Use fresh fixture output."); Directory.CreateDirectory(output);
        var profile = Path.Combine(output, "profile");
        var prior = Environment.GetEnvironmentVariable("SONA_DATA"); Environment.SetEnvironmentVariable("SONA_DATA", profile);
        var checks = new List<string>(); var failures = new List<string>();
        void Check(bool ok, string name) { (ok ? checks : failures).Add(name); }
        try
        {
            RecognitionWorkerAsync(Check).GetAwaiter().GetResult();
            new Preferences { SoundEffects = false, AutoInsert = true, PasteCompletedDraft = true, CopyOnInsertionFailure = false, KeepHistory = true }
                .Save(Path.Combine(profile, "preferences.json"));
            Window(profile, Check, failures);
        }
        finally { Environment.SetEnvironmentVariable("SONA_DATA", prior); }
        return new { Checks = checks, Failures = failures, MicrophoneOpened = false, GlobalInputSent = false, ProductionProfileUsed = false };
    }

    private static async Task RecognitionWorkerAsync(Action<bool, string> check)
    {
        var preferences = new Preferences { Model = "tiny", Engine = "FastCpu" };
        int runs = 0, releases = 0;
        ResidentModel Model(Func<CancellationToken, Task<string>> infer)
        {
            runs = releases = 0;
            return new()
            {
                LoadForTests = _ => Task.CompletedTask,
                InferForTests = (_, token) => { runs++; return infer(token); },
                ReleasedForTests = () => releases++
            };
        }
        static byte[] Audio() => Enumerable.Repeat((byte)7, 32_044).ToArray();
        static async Task<Exception?> FailureAsync(Task task) { try { await task; return null; } catch (Exception error) { return error; } }

        check(ResidentModel.InferenceLimit(44) == TimeSpan.FromSeconds(90) && ResidentModel.InferenceLimit(44 + 600 * 32_000) == TimeSpan.FromSeconds(1290),
            "The time limit of recognition grows with the length of the recording");

        var model = Model(_ => runs == 1 ? Task.FromException<string>(new HttpRequestException("Pretend crash")) : Task.FromResult("Second try."));
        var audio = Audio();
        var text = await model.RunAsync(audio, preferences, CancellationToken.None);
        check(text == "Second try." && runs == 2 && releases == 1 && audio.All(x => x == 0), "A crashed worker is replaced once and the recording is recognized");

        model = Model(_ => Task.FromException<string>(new HttpRequestException("Pretend crash")));
        var error = await FailureAsync(model.RunAsync(Audio(), preferences, CancellationToken.None));
        check(error is IOException && runs == 2, "A second crash ends the recognition with an error");

        model = Model(_ => Task.FromException<string>(new IOException("Local transcription failed.")));
        error = await FailureAsync(model.RunAsync(Audio(), preferences, CancellationToken.None));
        check(error is IOException && runs == 1, "An error answer of a running worker is not retried");

        using var session = new CancellationTokenSource();
        model = Model(async token => { await Task.Delay(Timeout.Infinite, token); return ""; });
        using (var preview = new CancellationTokenSource(50))
        {
            error = await FailureAsync(model.RunAsync(Audio(), preferences, preview.Token, session.Token));
            check(error is OperationCanceledException && releases == 0, "A cancelled live preview leaves the worker for the final pass");
        }
        using (var final = new CancellationTokenSource(50))
        {
            error = await FailureAsync(model.RunAsync(Audio(), preferences, final.Token));
            check(error is OperationCanceledException && releases == 1 && runs == 2, "A cancelled final recognition still releases the worker and is not retried");
        }
    }

    private static void Window(string profile, Action<bool, string> check, List<string> failures)
    {
        var thread = new Thread(() =>
        {
            var app = new ThemeResourceTestApplication(); app.InitializeComponent(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                MainWindow? window = null;
                try
                {
                    var original = new DraftTarget(12345, Environment.ProcessId, [1, 2, 3], 0); DraftTarget? current = original;
                    using var insertion = new Insertion(() => current, () => false, _ => throw new Exception("Unicode input must never run"));
                    insertion.ForegroundForTests = () => (original.Window, original.OwnerProcessId);
                    window = new MainWindow(["--test-ui"], insertion);
                    var paste = new EnterDeliveryFixture.FakeDelivery(); insertion.PasteTransportForTests = paste;
                    window.ClipboardSequenceForTests = () => paste.Sequence;
                    window.ClipboardForTests = _ => { };
                    var device = int.MinValue; var microphone = new EnterDeliveryFixture.Capture();
                    window.RecorderForTests = () => new Recorder(number => { device = number; return microphone; });
                    window.PreparationForTests = _ => Task.CompletedTask;
                    var heard = "Fixture words.";
                    window.RecognitionForTests = (_, _) => Task.FromResult(heard);
                    var names = new List<string> { "Desk", "Headset", "Webcam" };
                    window.MicrophonesForTests = () => names;

                    object? Call(string method, params object?[] arguments) => typeof(MainWindow).GetMethod(method, Hidden)!.Invoke(window, arguments);
                    T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Hidden)!.GetValue(window)!;
                    T Part<T>(string name) => (T)window.FindName(name);
                    T Shown<T>(string name) => (T)window.OverlayForTests.FindName(name);
                    var settings = Field<Preferences>("preferences");
                    string Detail() => Part<TextBlock>("StatusDetail").Text;
                    string Status() => Part<TextBlock>("Status").Text;
                    string Draft() => Part<TextBox>("Draft").Text;
                    bool Noticed(string title) => Shown<FrameworkElement>("NoticeDisplay").Visibility == Visibility.Visible && Shown<TextBlock>("NoticeTitle").Text == title;
                    Task Operation() => Field<Task>("operation");
                    async Task Idle() => await window!.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var pcm = new byte[64_000]; for (var i = 1; i < pcm.Length; i += 2) pcm[i] = 8;
                    async Task<bool> Begin()
                    {
                        microphone = new(); paste = new(); insertion.PasteTransportForTests = paste; current = original;
                        var started = await window!.BeginForTestsAsync();
                        if (started) microphone.Emit(pcm);
                        return started;
                    }
                    async Task Cancel() { window!.CancelForTests(); await Idle(); }
                    Preferences Saved() => Preferences.Load(Path.Combine(profile, "preferences.json"));

                    // The microphone is remembered by name.
                    void Refresh() => Call("Refresh_Click", window, new RoutedEventArgs());
                    string Selected() => Part<ComboBox>("Device").SelectedItem.ToString()!;
                    settings.Device = 1; settings.DeviceName = ""; Refresh();
                    check(settings.DeviceName == "Headset" && Saved().DeviceName == "Headset", "An older numbered choice is written down by name");
                    names = ["Headset", "Webcam"]; Refresh();
                    check(Selected() == "Headset" && settings.Device == 0, "Unplugging another microphone keeps the chosen one");
                    names = ["Desk", "Webcam"]; Refresh();
                    check(Selected() == "Headset (not connected)" && settings.DeviceName == "Headset", "A missing microphone stays chosen and says so");
                    Part<CheckBox>("CloseToTray").IsChecked = !settings.CloseToTray;
                    Call("Preferences_Click", window, new RoutedEventArgs());
                    check(Saved().DeviceName == "Headset", "Saving another preference keeps the missing microphone");
                    check(await Begin() && device == -1 && Detail().StartsWith("Headset is not connected, so Sona uses the Windows default microphone."),
                        "A dictation without the chosen microphone uses the default and says so");
                    await Cancel();
                    names = ["Webcam", "Headset"];
                    check(await Begin() && device == 1 && !Detail().Contains("not connected"), "The position of the chosen microphone is found when recording starts");
                    var reply = await (Task<AgentReply>)Call("HandleAgentAsync", new AgentRequest("settings.get", default), CancellationToken.None)!;
                    check(reply.Ok && JsonSerializer.SerializeToElement(reply.Data, AgentProtocol.Json).GetProperty("device").GetInt32() == 1, "The agent sees the current position of the microphone");

                    // Commands and model cards while Sona is busy.
                    using (var request = JsonDocument.Parse("{\"id\":\"tiny\"}"))
                    {
                        reply = await (Task<AgentReply>)Call("HandleAgentAsync", new AgentRequest("models.install", request.RootElement), CancellationToken.None)!;
                        check(!reply.Ok && reply.Error == "Finish the current operation first.", "models.install during a dictation reports that Sona is busy");
                    }
                    Call("RefreshModelCards");
                    var cards = Field<List<Button>>("modelActions");
                    check(cards.Count > 0 && cards.All(x => !x.IsEnabled), "Model cards built during a dictation are disabled");
                    await Cancel();
                    check(cards.All(x => x.IsEnabled), "Model cards work again when the dictation ends");
                    typeof(MainWindow).GetField("cleanupInstalling", Hidden)!.SetValue(window, true);
                    Call("RefreshSettingsActions");
                    check(Part<Button>("SavePreferencesButton").IsEnabled && cards.All(x => x.IsEnabled), "A cleanup model download leaves settings usable");
                    typeof(MainWindow).GetField("cleanupInstalling", Hidden)!.SetValue(window, false);
                    Call("RefreshSettingsActions");

                    names = ["Desk", "Webcam"]; settings.Device = 1; Refresh();
                    using (var choose = JsonDocument.Parse("{\"device\":1}"))
                        reply = await (Task<AgentReply>)Call("HandleAgentAsync", new AgentRequest("settings.patch", choose.RootElement), CancellationToken.None)!;
                    check(reply.Ok && Saved().DeviceName == "Webcam" && Selected() == "Webcam", "An agent that asks for the position of a missing microphone gets the one that is there now");

                    // A failed recognition keeps the recording in memory.
                    window.RecognitionForTests = (wav, _) => { Array.Clear(wav); return Task.FromException<string>(new IOException("Local transcription failed.")); };
                    var retry = Part<Button>("RetryButton");
                    await Begin(); await window.StopForTestsAsync();
                    var kept = window.KeptAudioForTests;
                    check(window.SessionForTests == SessionState.Failed && kept != null && kept.Any(x => x != 0), "A failed recognition keeps the recording");
                    check(retry.Visibility == Visibility.Visible && retry.IsEnabled && Detail().Contains("kept in memory") && Noticed("Dictation failed")
                        && Shown<Button>("NoticeReview").ToolTip?.ToString() == "Try again", "Home and the overlay offer Try again");
                    check(Directory.GetFiles(profile, "*.wav", SearchOption.AllDirectories).Length == 0, "The kept recording is not written to disk");
                    await window.RetryForTestsAsync();
                    check(ReferenceEquals(window.KeptAudioForTests, kept) && kept!.Any(x => x != 0) && Status() == "Recognition failed again", "A second failure keeps it for another try");
                    window.RecognitionForTests = (_, _) => Task.FromResult("Recovered words.");
                    Shown<Button>("NoticeReview").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Operation(); await Idle();
                    check(Draft() == "Recovered words." && window.SessionForTests == SessionState.Ready && paste.Pastes == 0, "Try again on the overlay makes a draft and pastes nothing");
                    check(window.KeptAudioForTests == null && kept!.All(x => x == 0) && retry.Visibility == Visibility.Collapsed, "The recording is wiped once its words exist");

                    window.RecognitionForTests = (_, _) => Task.FromException<string>(new IOException("Local transcription failed."));
                    await Begin(); await window.StopForTestsAsync();
                    kept = window.KeptAudioForTests;
                    await Begin();
                    check(kept != null && kept.All(x => x == 0) && window.KeptAudioForTests == null && retry.Visibility == Visibility.Collapsed, "The next dictation wipes the kept recording");
                    await Cancel();

                    // A start that fails leaves the kept recording for Try again.
                    window.RecognitionForTests = (_, _) => Task.FromException<string>(new IOException("Local transcription failed."));
                    await Begin(); await window.StopForTestsAsync();
                    kept = window.KeptAudioForTests;
                    var recorders = window.RecorderForTests;
                    window.RecorderForTests = () => new Recorder(_ => throw new ArgumentException("Pretend device refusal."));
                    check(!await Begin() && kept != null && ReferenceEquals(window.KeptAudioForTests, kept) && kept.Any(x => x != 0) && retry.Visibility == Visibility.Visible && retry.IsEnabled,
                        "A dictation that cannot start keeps the recording and offers Try again");
                    window.RecorderForTests = recorders;
                    window.RecognitionForTests = (_, _) => Task.FromResult("Words after all.");
                    await window.RetryForTestsAsync();
                    check(Draft() == "Words after all." && window.KeptAudioForTests == null, "Try again works after a start that failed");
                    var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.RecognitionForTests = (_, token) => pending.Task.WaitAsync(token);
                    await Begin(); var stopping = window.StopForTestsAsync(); await Task.Delay(20);
                    await Cancel(); await stopping;
                    check(window.SessionForTests == SessionState.Cancelled && window.KeptAudioForTests == null, "A dictation the owner cancels is not kept");

                    // A start that fails ends the session with a message.
                    window.RecognitionForTests = (_, _) => Task.FromResult(heard);
                    window.PreparationForTests = _ => Task.FromException(new OperationCanceledException());
                    check(!await Begin() && window.SessionForTests == SessionState.Failed && Detail().Contains("Discord did not answer"), "A Discord that does not answer is reported as that");
                    window.NotifyErrorsForTests = true;
                    window.PreparationForTests = _ => Task.FromException(new UnauthorizedAccessException("Pretend access refusal."));
                    check(!await Begin() && window.SessionForTests == SessionState.Failed && Detail().Contains("Pretend access refusal.") && Status() == "Sona needs attention",
                        "An unexpected error before recording ends the session and shows while Sona is not the active window");
                    window.NotifyErrorsForTests = false;
                    window.PreparationForTests = _ => Task.CompletedTask;
                    var usual = window.RecorderForTests;
                    window.RecorderForTests = () => new Recorder(_ => throw new ArgumentException("Pretend device refusal."));
                    check(!await Begin() && window.SessionForTests == SessionState.Failed, "An unexpected microphone error does not leave the session recording");
                    window.RecorderForTests = usual;

                    // Power and session events.
                    var resets = 0; window.ShortcutResetForTests = () => resets++;
                    await Begin();
                    window.OnPowerChange(PowerModes.StatusChange); window.OnPowerChange(PowerModes.Resume); window.OnSessionSwitch(SessionSwitchReason.SessionUnlock);
                    check(resets == 0 && window.SessionForTests == SessionState.Recording, "Charger reports and resume leave the shortcut of a running recording alone");
                    await Cancel(); resets = 0;
                    window.OnPowerChange(PowerModes.StatusChange);
                    check(resets == 0, "A charger report changes nothing");
                    window.OnPowerChange(PowerModes.Resume);
                    check(resets == 1, "Resume forgets held keys while nothing records");
                    foreach (var (name, leave) in new (string, Action)[] {
                        ("Sleep", () => window.OnPowerChange(PowerModes.Suspend)),
                        ("Lock", () => window.OnSessionSwitch(SessionSwitchReason.SessionLock)),
                        ("Remote disconnect", () => window.OnSessionSwitch(SessionSwitchReason.RemoteDisconnect)) })
                    {
                        heard = name + " words.";
                        await Begin(); leave(); await Operation(); await Idle();
                        check(window.SessionForTests == SessionState.Ready && Draft() == heard && paste.Pastes == 0 && Detail().StartsWith("The PC was locked"),
                            name + " while recording keeps the words and pastes nothing");
                        leave();
                        check(window.SessionForTests == SessionState.Ready && Draft() == heard, name + " does not mark a finished draft as cancelled");
                    }

                    // Locking the PC while the draft goes in stops the paste.
                    heard = "Words on the way.";
                    await Begin(); paste.OnStage = () => window.OnSessionSwitch(SessionSwitchReason.SessionLock);
                    await window.StopForTestsAsync(); await Idle();
                    check(paste is { Stages: 1, Pastes: 0, Enters: 0, Clipboard: "fixture prior clipboard" } && window.SessionForTests == SessionState.Ready && Draft() == heard,
                        "Locking the PC during a paste cancels it and keeps the draft");

                    // A later message about something else.
                    window.OverlayForTests.UpdateTranscript("Live words of the last dictation.", "Live");
                    Call("ShowShortcutNotice", "Something else", "About something else.");
                    check(Shown<FrameworkElement>("LiveTranscript").Visibility == Visibility.Collapsed, "A later notice does not show old live text");
                    await Cancel();
                    check(window.SessionForTests == SessionState.Ready, "The X on another message does not cancel the finished draft");

                    // Closing to the tray while Sona transcribes.
                    pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.RecognitionForTests = (_, token) => pending.Task.WaitAsync(token);
                    await Begin(); stopping = window.StopForTestsAsync(); await Task.Delay(20);
                    Call("HideToTray"); await Idle();
                    pending.SetResult("Words spoken before closing."); await stopping;
                    check(Draft() == "Words spoken before closing." && window.SessionForTests != SessionState.Cancelled, "Closing to the tray keeps a dictation that is being transcribed");
                    window.RecognitionForTests = (_, _) => Task.FromResult(heard);

                    // History.
                    var history = Part<ListBox>("History");
                    var older = history.Items.Cast<HistoryItem>().First(x => x.Draft == "Sleep words.");
                    var newer = history.Items.Cast<HistoryItem>().First(x => x.Draft == "Lock words.");
                    Call("RestoreHistoryDraft", newer);
                    Part<TextBox>("Draft").Text = "Lock words, edited.";
                    Call("RestoreHistoryDraft", older);
                    check(Draft() == "Sleep words." && history.Items.Cast<HistoryItem>().Any(x => x.Id == newer.Id && x.Draft == "Lock words, edited."),
                        "Opening an older draft keeps the edits of the current one");
                    using (var host = new HwndSource(new HwndSourceParameters("Sona history key test") { WindowStyle = 0, Width = 1, Height = 1 }))
                    {
                        KeyEventArgs Enter(UIElement from)
                        {
                            var args = new KeyEventArgs(Keyboard.PrimaryDevice, host, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                            from.RaiseEvent(args); return args;
                        }
                        history.SelectedItem = history.Items.Cast<HistoryItem>().First(x => x.Draft == "Remote disconnect words.");
                        var pressed = Enter(new Button()); Call("History_KeyDown", history, pressed);
                        check(!pressed.Handled && Draft() == "Sleep words.", "Enter on a row button is left to the button");
                        pressed = Enter(new Border()); Call("History_KeyDown", history, pressed);
                        check(pressed.Handled && Draft() == "Remote disconnect words.", "Enter on the row still opens the draft");
                    }

                    // Quit saves the edits of the current draft, and waits for the owner's old clipboard.
                    heard = "Words for a slow app.";
                    await Begin();
                    var slow = paste; var oldClipboard = new TaskCompletionSource(); var waits = 0;
                    slow.Unreadable = true;
                    slow.Later = () => slow.Pastes > 0 && ++waits > 12 ? oldClipboard.Task : Task.CompletedTask;
                    await Task.WhenAny(window.StopForTestsAsync(), Task.Delay(2000));
                    check(slow.Clipboard == heard, "The slow app still finds the draft on the clipboard");
                    Part<TextBox>("Draft").Text = "Edited just before quitting.";
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) =>
                    {
                        check(File.ReadAllText(Path.Combine(profile, "history.json")).Contains("Edited just before quitting."), "Quit keeps the edits of the current draft");
                        check(slow.Clipboard == "fixture prior clipboard", "Quit waits until the old clipboard is back");
                        closed.TrySetResult();
                    };
                    _ = Task.Delay(500).ContinueWith(_ => oldClipboard.TrySetResult(), TaskScheduler.FromCurrentSynchronizationContext());
                    window.RequestQuit();
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(15));
                }
                catch (Exception error) { failures.Add(error.ToString()); window?.RequestQuit(); }
                finally { app.Shutdown(); }
            }));
            app.Run();
        })
        { IsBackground = true, Name = "Sona dictation fix fixture" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(60))) throw new TimeoutException("Dictation fix fixture exceeded its bound.");
    }
}
