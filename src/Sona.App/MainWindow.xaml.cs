using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Sona.App.Audio;
using Sona.App.Windows;
using Sona.Core;
namespace Sona.App;

public partial class MainWindow : Window
{
    private readonly string preferencesPath;
    private readonly Preferences preferences;
    private readonly PreferencesLoadResult preferencesLoad;
    internal bool PreferencesAvailable => preferencesLoad.CanSave;
    private readonly Transcriber transcriber = new();
    private volatile bool windowClosed;
    private readonly Insertion insertion;
    private ActiveApplicationObserver? activeApplication;
    private readonly RecordingDestinationContext destinationContext = new();
    private static readonly DependencyPropertyKey ActiveAppNamePropertyKey = DependencyProperty.RegisterReadOnly(nameof(ActiveAppName), typeof(string), typeof(MainWindow), new PropertyMetadata("No active app"));
    public static readonly DependencyProperty ActiveAppNameProperty = ActiveAppNamePropertyKey.DependencyProperty;
    public string ActiveAppName => (string)GetValue(ActiveAppNameProperty);
    private readonly EscapeGuard escape;
    private readonly Overlay overlay = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly DispatcherTimer barPreview = new() { Interval = TimeSpan.FromSeconds(5) };
    private Hotkeys? hotkeys;
    private Recorder? recorder;
    private CancellationTokenSource? cancellation;
    private DictationSession? session;
    private DraftTarget? target;
    private TargetCaptureResult? recordingCapture;
    private int shortcutToggleMode;
    private int enterToSendEnabled;
    private bool submitOnComplete;
    private RecordingWindow? recordingWindow;
    private bool recordingInterrupted;
    private readonly PendingSubmission pendingSubmission = new();
    private bool fallbackCopied;
    private System.Windows.Forms.NotifyIcon? tray;
    private bool quitting;
    private bool rendering;
    private bool processing;
    private bool shutdownPending;
    private bool preparedInsertionTest;
    private bool preparing;
    private int cancellationRequestsPending;
    private bool recordingLimitReached;
    // The dictation whose recording is over and whose draft is being made.
    private DictationSession? finishing;
    private bool leftDesktop;
    internal Action? ShortcutResetForTests { get; set; }
    internal bool NotifyErrorsForTests { get; set; }
    internal Func<CancellationToken, Task>? PreparationForTests { get; set; }
    internal Func<Recorder>? RecorderForTests { get; set; }
    internal Action<string>? ClipboardForTests { get; set; }
    internal Overlay OverlayForTests => overlay;
    internal Task<bool> BeginForTestsAsync() => arguments.Contains("--test-ui") ? BeginRecordingAsync() : Task.FromResult(false);
    internal Task<bool> BeginShortcutForTestsAsync(bool hold) => BeginShortcutAsync(hold);
    internal void PrepareShortcutForTests() => PrepareTest_Click(this, new RoutedEventArgs());
    internal void CancelForTests() => RequestCancel();
    internal SessionState? SessionForTests => session?.State;
    private bool insertionTestHolding;
    private Task operation = Task.CompletedTask;
    private readonly string[] arguments;
    public MainWindow(string[] arguments) : this(arguments, null) { }
    internal MainWindow(string[] arguments, Insertion? testInsertion)
    {
        this.arguments = arguments;
        // UI previews never observe system focus or dispatch text input.
        insertion = arguments.Contains("--test-ui") ? testInsertion ?? new Insertion(() => null, () => false, _ => 0) : new();
        preferencesPath = Path.Combine(AppPaths.DataRoot, "preferences.json");
        preferencesLoad = Preferences.LoadWithStatus(preferencesPath); preferences = preferencesLoad.Value;
        InitializeComponent();
        FitToScreen();
        CommandBindings.Add(new System.Windows.Input.CommandBinding(RepositoryLinks.Open, OpenRepository));
        escape = new EscapeGuard(RequestCancel);
        insertion.LateRestoreFailed = () => StatusDetail.Text += " Windows could not restore all previous clipboard content.";
        if (arguments.Contains("--test-ui")) { overlay.SuppressNativeDisplayForTests = true; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual; Left = -16000; Top = -16000; RecordButton.IsEnabled = false; StartWithWindows.IsEnabled = false; if (arguments.Contains("--compact")) { Width = 740; Height = 530; } }
        Vocabulary.Text = string.Join("\n", preferences.Terms.Concat(preferences.Vocabulary.Select(x => x.Spoken + " = " + x.Written)));
        Snippets.Text = SnippetRules.Format(preferences.Snippets);
        SpeechLanguage.SelectedIndex = preferences.Language == "en" ? 1 : preferences.Language == "fr" ? 2 : 0;
        TranscriptionEngine.SelectedIndex = preferences.Engine == "FastCpu" ? 1 : 0;
        DraftStyle.SelectedIndex = preferences.Style == "Verbatim" ? 1 : preferences.Style == "Notes" ? 2 : 0;
        SoundEffects.IsChecked = preferences.SoundEffects; PasteCompletedDraft.IsChecked = preferences.PasteCompletedDraft; EnterToSend.IsChecked = preferences.EnterToSend; enterToSendEnabled = preferences.EnterToSend ? 1 : 0;
        LiveTranscription.IsChecked = preferences.LiveTranscription; AutoInsert.IsChecked = preferences.AutoInsert; InsertOnReturn.IsChecked = preferences.InsertOnReturn; CopyToClipboard.IsChecked = preferences.CopyToClipboard; CopyOnInsertionFailure.IsChecked = preferences.CopyOnInsertionFailure; CheckUpdates.IsChecked = preferences.CheckForUpdates; CloseToTray.IsChecked = preferences.CloseToTray; StartWithWindows.IsChecked = preferences.Startup;
        ShortcutMode.SelectedIndex = preferences.ShortcutMode == "Toggle" ? 1 : 0; KeepHistory.IsChecked = preferences.KeepHistory;
        shortcutToggleMode = preferences.ShortcutMode == "Toggle" ? 1 : 0; LoadHistory();
        ModelStatus.Text = transcriber.Available ? "The Whisper engine is installed." : "Whisper needs its speech engine. Run the Sona installer again and tick Whisper CPU speech engine, or use Parakeet.";
        RefreshDevices();
        RefreshEditors(); RestoreTransferredDraft();
        RefreshModelCards();
        InitializeAppearance(); InitializeCleanup();
        InitializeAppModes(); InitializeOnboarding();
        overlay.QuickCleanupRequested += CycleQuickCleanup; RefreshQuickCleanup();
        overlay.ReviewRequested += OpenDraftFromOverlay; overlay.RetryRequested += StartRetry; overlay.StopRequested += StartStop; overlay.CancelRequested += RequestCancel; overlay.NoticeDismissed += () => StopWaiting();
        returnTimer.Tick += (_, _) => LookForReturn();
        foreach (var text in new[] { Draft, Original, CleanedSuggestion }) DataObject.AddCopyingHandler(text, (_, _) => OwnerCopies());
        barPreview.Tick += (_, _) => { barPreview.Stop(); if (recorder == null && !processing && !insertionTestHolding) overlay.Hide(); };
        if (!transcriber.Available) { Status.Text = "Finish setting up Sona"; StatusDetail.Text = "The local speech runtime is not installed. See Build and run in the README, then choose a model in Dictation Models."; }
        SourceInitialized += (_, _) => InitializeRuntime();
        timer.Tick += (_, _) => RecordingTick();
        SystemEvents.PowerModeChanged += PowerChanged;
        SystemEvents.SessionSwitch += SessionChanged;
        Closed += (_, _) => { StopMicTest(); SystemEvents.PowerModeChanged -= PowerChanged; SystemEvents.SessionSwitch -= SessionChanged; protectionTimer.Stop(); StopEverything(); DiscardKeptRecording(); windowClosed = true; _ = agentServer?.DisposeAsync(); agentServer = null; soundFeedback.Dispose(); activeApplication?.Dispose(); escape.Dispose(); hotkeys?.Dispose(); insertion.Dispose(); overlay.Close(); livePolling?.Dispose(); tray?.Dispose(); cancellation?.Dispose(); cancellation = null; };
        Loaded += (_, _) => { if (!arguments.Contains("--start-hidden") && !arguments.Contains("--start-minimized")) _ = PlayFeedbackAsync(FeedbackCue.Open); };
        Closing += ClosingWindow;
        Pages.SelectionChanged += Pages_SelectionChanged;
        Device.SelectionChanged += (_, _) => StopMicTest();
        InitializeSettingsActions();
        UpdateDraftButtons();
        RefreshDiagnostics();
        ProfileIdentity.Text = "Build " + AppVersion.BuildId + "\nPreferences: " + preferencesPath + "\n" + preferencesLoad.Status;
        if (!preferencesLoad.CanSave)
        {
            ProfileWarning.Text = preferencesLoad.Message; ProfileWarning.Visibility = Visibility.Visible;
            RecordButton.IsEnabled = false; StartWithWindows.IsEnabled = false;
        }
    }
    private void InitializeRuntime()
    {
        activeApplication = new ActiveApplicationObserver(Dispatcher, () => insertion.FocusEpoch);
        activeApplication.Changed += ApplyActiveApplication;
        activeApplication.Start();
        agentServer = new AgentServer(HandleAgentAsync); agentServer.Start();
        ThemeManager.ApplyTitleBar(this);
        InitializeUpdateChecks();
        if (!arguments.Contains("--test-ui") && preferencesLoad.CanSave)
        {
            try { Startup.MigrateLegacy(preferences.Startup); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { SettingsResult.Text = ex.Message; }
            InitializeProtection();
            modelIdleTimer.Start(); modelPreparation = WarmAllSelectedAsync();
            try { hotkeys = new Hotkeys(new WindowInteropHelper(this).Handle, BeginShortcutAsync, FinishShortcut, RequestCancel, () => { if (!processing) operation = InsertReadyAsync(); }, () => Volatile.Read(ref shortcutToggleMode) == 1 && !Volatile.Read(ref preparedInsertionTest), FinishAndSendShortcut, ReadSubmitFocusEpoch, () => pendingSubmission.IsOpen, () => pendingSubmission.TryRequest()); insertion.KeyPressedAt = () => hotkeys.LastPressAt; insertion.CommandPressedAt = () => hotkeys.LastCommandAt; ShortcutStatus.Text = "Ctrl + Win listener is ready. " + hotkeys.LegacyWarning; }
            catch (IOException ex) { Status.Text = "Shortcut unavailable"; StatusDetail.Text = ex.Message; ShortcutStatus.Text = ex.Message; }
            tray = new System.Windows.Forms.NotifyIcon { Text = "Sona local dictation", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application, Visible = true };
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open Sona", null, (_, _) => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); RefreshSettingsActions(); RefreshDiagnostics(); _ = PlayFeedbackAsync(FeedbackCue.Open); }));
            menu.Items.Add("Quit", null, (_, _) => Dispatcher.Invoke(RequestQuit)); tray.ContextMenuStrip = menu;
            tray.DoubleClick += (_, _) => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); RefreshSettingsActions(); RefreshDiagnostics(); _ = PlayFeedbackAsync(FeedbackCue.Open); });
        }
        var replayIndex = Array.IndexOf(arguments, "--replay");
        if (replayIndex >= 0 && replayIndex + 1 < arguments.Length) operation = ReplayAsync(arguments[replayIndex + 1]);
    }
    private void Pages_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, Pages)) return;
        if (!ReferenceEquals(Pages.SelectedItem, SettingsTabItem) || SettingsAudioNav?.IsChecked != true) StopMicTest();
        if (Pages.SelectedIndex == 2) RefreshRecentApps();
        if (ReferenceEquals(Pages.SelectedItem, SettingsTabItem) && SettingsAboutNav?.IsChecked == true) RefreshDiagnostics();
    }
    private void ApplyActiveApplication(ActiveApplication app)
    {
        destinationContext.Observe(app); ObserveRecentApp(app.Name); SetValue(ActiveAppNamePropertyKey, app.Name);
        if (waitingDraft is null or { BringBack: not null }) ShowDestination();
    }
    private async Task<bool> BeginShortcutAsync(bool hold)
    {
        if (preparedInsertionTest && !hold)
        {
            ShortcutStatus.Text = "Insertion test: hold Ctrl + Windows, then release. Double-tap does not use the microphone.";
            return false;
        }
        if (!hold && session?.State == SessionState.Recording) { StartStop(); return true; }
        if (processing || shutdownPending || session?.State == SessionState.Recording) return false;
        foreach (var name in new[] { "Wispr Flow", "WisprFlow", "Spokenly" })
        {
            var competitors = System.Diagnostics.Process.GetProcessesByName(name);
            var running = competitors.Length != 0;
            foreach (var process in competitors) process.Dispose();
            if (running) { ShowShortcutNotice("Shortcut conflict", "Quit " + name + " to use Sona"); return false; }
        }
        if (hold)
        {
            if (preparedInsertionTest && session?.State == SessionState.Ready)
            {
                var capture = CaptureDestination("test-shortcut");
                target = capture.Target;
                if (hotkeys?.CanBeginHold != true) return false;
                if (target == null) { ShowShortcutNotice("Test shortcut: field unavailable", capture.Detail); return false; }
                activeApplication?.Refresh(); destinationContext.Begin(target, Insertion.AppName(target), activeApplication?.Current?.Window == target.Window && activeApplication.Current.ProcessId == target.OwnerProcessId ? activeApplication.Current.Icon : null); overlay.UpdateTarget(destinationContext.Label); overlay.UpdateAppIcon(destinationContext.Icon);
                barPreview.Stop(); overlay.Update("Test shortcut", "No microphone"); overlay.ShowFor(target.Window);
                insertionTestHolding = true; return true;
            }
        }
        var begin = BeginRecordingAsync(hold ? () => hotkeys?.CanBeginHold == true : hotkeys?.IsToggleAdmission == true ? () => hotkeys?.CanBeginToggle == true : null);
        operation = begin; return await begin;
    }
    private long? ReadSubmitFocusEpoch()
    {
        var epoch = insertion.FocusEpoch;
        return Volatile.Read(ref enterToSendEnabled) == 1 && !Volatile.Read(ref preparedInsertionTest) &&
            insertion.IsRecordingWindowForeground(Volatile.Read(ref recordingWindow)) ? epoch : null;
    }
    private void FinishAndSendShortcut(long focusEpoch)
    {
        // Enter finishes recording even if the destination can no longer be proved.
        if (processing) { pendingSubmission.TryRequest(); return; }
        var recording = session;
        if (recorder is not { } active || recording?.State != SessionState.Recording) return;
        // An explicit Enter can reconfirm the original field after the owner
        // returns. Any later focus event still invalidates paste and submission.
        if (target is { } original && original.FocusEpoch != focusEpoch && insertion.FocusEpoch == focusEpoch)
        {
            var current = insertion.Capture();
            // The accessibility call can pump messages, including a Cancel.
            if (!ReferenceEquals(session, recording) || !ReferenceEquals(recorder, active) || recording.State != SessionState.Recording) return;
            if (current != null && insertion.FocusEpoch == focusEpoch && Insertion.Same(original with { FocusEpoch = focusEpoch }, current))
            {
                target = current;
                destinationContext.Begin(current, destinationContext.DestinationName, destinationContext.DestinationIcon);
            }
        }
        submitOnComplete = true; StartStop();
    }
    private void FinishShortcut()
    {
        if (insertionTestHolding)
        {
            insertionTestHolding = false;
            if (!processing && target != null) operation = InsertReadyAsync(target);
        }
        else StartStop();
    }
    private async Task<bool> BeginRecordingAsync(Func<bool>? admission = null)
    {
        if (!preferencesLoad.CanSave) { StatusDetail.Text = preferencesLoad.Message; return false; }
        if (arguments.Contains("--test-ui") && RecorderForTests == null) return false;
        if (processing || shutdownPending || preferencesApplying || preparing || Volatile.Read(ref cancellationRequestsPending) != 0) { StatusDetail.Text = "The previous operation is finishing. Try again in a moment."; return false; }
        if (session?.State is SessionState.Recording or SessionState.Transcribing) return false;
        if (transcriber.CleanupPending) { const string msg = "A temporary recording still needs cleanup. Use Quit to retry before recording again."; ReportError(msg); NotifyTrayErrorIfHidden("Sona needs attention", msg); return false; }
        if (transcriber.ResidentCleanupPending) { const string msg = "The previous model still needs cleanup. Use Unload now before recording again."; StatusDetail.Text = msg; NotifyTrayErrorIfHidden("Sona needs attention", msg); return false; }
        if (!transcriber.AvailableFor(preferences)) { const string msg = "Install the selected local engine before recording."; ReportError(msg); NotifyTrayErrorIfHidden("Sona needs attention", msg); return false; }
        SetWaitingAside();
        leftDesktop = false;
        cancellation?.Dispose(); cancellation = new(); submitOnComplete = false; recordingLimitReached = recordingInterrupted = false; fallbackCopied = false; pendingSubmission.Complete();
        // Own preparation before the first asynchronous readiness wait. A late
        // capture cannot install a destination into a cancelled or newer session.
        target = null; startPage = new(false); recordingCapture = null; recordingWindow = insertion.CaptureRecordingWindow(); destinationContext.End();
        ResetSessionMode();
        ResetModelLoadTracking();
        StopMicTest();
        barPreview.Stop();
        RetainCurrentDraft(); historySelection = null;
        preparedInsertionTest = insertionTestHolding = false;
        session = new(); session.Begin();
        var captureSession = session; var captureCancellation = cancellation;
        var captureToken = captureCancellation.Token;
        bool Admitted() => ReferenceEquals(session, captureSession) && ReferenceEquals(cancellation, captureCancellation) &&
            captureSession.State == SessionState.Recording && !shutdownPending && !windowClosed && (admission == null || admission());
        preparing = true;
        RefreshSettingsActions();
        try
        {
            if (!arguments.Contains("--test-ui")) escape.Arm(true);
            if (!Admitted()) { Cancel(); return false; }
            overlay.UpdateTarget("Checking destination"); overlay.UpdateAppIcon(ApplicationIconCache.DefaultIcon);
            overlay.Update("Preparing", "Getting ready · Esc cancels"); overlay.ShowFor(0);
            var acquired = await CaptureRecordingDestinationAsync(Admitted, captureToken);
            captureToken.ThrowIfCancellationRequested();
            if (!Admitted()) throw new OperationCanceledException(captureToken);
            recordingCapture = acquired; target = acquired.Target; ReadStartPage();
            ResolveSessionMode(target);
            activeApplication?.Refresh(); destinationContext.Begin(target, Insertion.AppName(target), target != null && activeApplication?.Current?.Window == target.Window && activeApplication.Current.ProcessId == target.OwnerProcessId ? activeApplication.Current.Icon : null, recordingWindow?.Window ?? 0, recordingWindow?.OwnerProcessId ?? 0);
            overlay.UpdateTarget(destinationContext.Label); overlay.UpdateAppIcon(destinationContext.Icon);
            // Let WPF paint feedback before waiting for call protection or the cue.
            await Dispatcher.Yield(DispatcherPriority.Background);
            captureCancellation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(session, captureSession) || captureSession.State != SessionState.Recording || shutdownPending) return false;
            if (admission != null && !admission()) { Cancel(); return false; }
            try
            {
                if (arguments.Contains("--test-ui") && PreparationForTests != null) await PreparationForTests(captureCancellation.Token);
                else if (protection != null)
                {
                    Status.Text = "Preparing call protection";
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(captureCancellation.Token); deadline.CancelAfter(TimeSpan.FromSeconds(12));
                    await protection.BeginOwnRecordingAsync(deadline.Token);
                }
            }
            // A time limit of the call protection, not a cancel by the owner.
            catch (OperationCanceledException) when (!captureToken.IsCancellationRequested)
            { throw new IOException("Discord did not answer in time. Check Discord, or turn call protection off to dictate."); }
            captureCancellation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(session, captureSession) || captureSession.State != SessionState.Recording || shutdownPending) return false;
            if (admission != null && !admission()) { Cancel(); return false; }
            await PlayFeedbackAsync(FeedbackCue.Start, captureCancellation.Token);
            captureCancellation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(session, captureSession) || captureSession.State != SessionState.Recording || shutdownPending) return false;
            if (admission != null && !admission()) { Cancel(); return false; }
            var capture = arguments.Contains("--test-ui") ? RecorderForTests!() : new Recorder(); recorder = capture;
            capture.UnexpectedStop += _ => Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(recorder, capture) && session?.State == SessionState.Recording && !processing)
                    operation = StopAsync(retainOnly: true);
            });
            if (admission != null && !admission()) { Cancel(); return false; }
            var microphone = ResolveMicrophone(preferences.DeviceName, preferences.Device);
            capture.Start(microphone.Device);
            if (admission != null && !admission()) { Cancel(); return false; }
            // Only a recording that really runs replaces the one kept for Try again.
            DiscardKeptRecording(); hotkeys?.Recording(true); timer.Start();
            Status.Text = "Listening"; StatusDetail.Text = target == null ? recordingCapture.Detail : "Destination: " + Insertion.AppName(target) + ". Keep that composer focused. Esc cancels."; RecordButton.Content = "Stop";
            if (microphone.Missing != null) StatusDetail.Text = microphone.Missing + " is not connected, so Sona uses the Windows default microphone. " + StatusDetail.Text;
            overlay.UpdateTarget(destinationContext.Label);
            overlay.UpdateAppIcon(destinationContext.Icon);
            overlay.Update("Listening", "Esc to cancel"); overlay.ShowFor(target?.Window ?? 0);
            BeginLiveDraft(capture, captureSession, captureCancellation.Token);
            return true;
        }
        catch (OperationCanceledException) { if (ReferenceEquals(session, captureSession)) Cancel(); return false; }
        // Any fault ends the session: it must never stay in Recording without a recorder.
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (ReferenceEquals(session, captureSession))
            {
                recorder?.Dispose(); recorder = null; captureSession.Fail(ex.Message);
                var detail = ex switch
                {
                    IOException => ex.Message,
                    NAudio.MmException or InvalidOperationException or System.Text.Json.JsonException => "Microphone or call protection unavailable. Check Settings and reconnect Discord.",
                    _ => "Dictation could not start. " + ex.Message
                };
                ReportError(detail);
                NotifyTrayErrorIfHidden("Sona needs attention", detail);
            }
            return false;
        }
        finally { if (ReferenceEquals(cancellation, captureCancellation)) { preparing = false; if (recorder == null) protectionReleaseOperation = ReleaseOwnProtectionAsync(); RefreshSettingsActions(); } }
    }
    private void StartStop() { if (!processing && session?.State == SessionState.Recording) { if (recorder == null) RequestCancel(); else operation = StopAsync(); } }
    private void RecordingTick()
    {
        // Windows tells about a click only when asked. Asking now keeps its time right, also while Sona works on the text.
        if (startPage.Place != null) insertion.CountClicks();
        WatchStartPage();
        if (recorder is not { } active || processing) return;
        if (active.Elapsed >= RecordingLimits.MaximumSeconds || active.LimitReached)
        { submitOnComplete = false; operation = StopAsync(retainOnly: true); return; }
        var remaining = RecordingLimits.MaximumSeconds - active.Elapsed;
        var hint = remaining <= 30 ? $"{Math.Ceiling(remaining):0}s left · limit keeps a draft · Esc cancels" : "Esc to cancel";
        var loadStage = preferences.LiveTranscription ? GetModelLoadStage(ModelPurpose.Speech) : ModelLoadStage.None;
        var loadHint = LoadingHint(ModelPurpose.Speech, loadStage, TrackModelLoad(ModelPurpose.Speech, loadStage));
        overlay.Update("Listening", loadHint ?? hint, active.Elapsed, active.Level, showRecordingHint: loadStage != ModelLoadStage.None);
        if (destinationContext.DraftWaits != DraftCanWait) ShowDestination();
        // Report a completed cold load once with its measured duration, then keep
        // the destination guidance for the rest of the recording.
        if (loadStage == ModelLoadStage.None && TakeLoadReadyNote(ModelPurpose.Speech) is { } ready)
            StatusDetail.Text = ready + " · " + (string.IsNullOrEmpty(StatusDetail.Text) ? "Esc cancels" : StatusDetail.Text);
        active.CheckHealth();
    }
    private async Task StopAsync(bool retainOnly = false)
    {
        var current = session; var active = recorder;
        if (current == null || active == null || !current.Stop()) return;
        finishing = current;
        var stoppedByEnter = submitOnComplete;
        recordingLimitReached = active.Elapsed >= RecordingLimits.MaximumSeconds || active.LimitReached;
        retainOnly |= recordingLimitReached;
        if (retainOnly) submitOnComplete = false;
        FeedbackCue? completedFeedback = null;
        string? stopFailureTitle = null, stopFailureDetail = null;
        recorder = null; livePolling?.Cancel();
        processing = true; pendingSubmission.Begin(!retainOnly && preferences.EnterToSend); RefreshQuickCleanup(); RefreshSettingsActions();
        var recoverySequence = ClipboardSequence(); var pasteAttempted = false; var historyAdded = false;
        FieldPlace? waitsAt = null; long? copiedAt = null; string? keptOut = null; bool? earlierCopied = null;
        // The recording, until its words exist.
        byte[]? unrecognized = null;
        RecordButton.Content = "Record";
        try
        {
            Status.Text = "Making your draft"; StatusDetail.Text = "Transcribing locally. Esc still cancels."; overlay.Update("Transcribing", "Esc cancels");
            var wav = await active.StopAsync();
            unrecognized = wav;
            var stopTimedOut = active.StopTimedOut;
            recordingInterrupted = active.StopInterrupted || stopTimedOut;
            if (recordingInterrupted) { retainOnly = true; submitOnComplete = false; pendingSubmission.Begin(false); }
            // Capture can reach its PCM bound on the last callback while Stop is entering.
            if (active.LimitReached) { retainOnly = recordingLimitReached = true; submitOnComplete = false; pendingSubmission.Begin(false); }
            active.Dispose();
            await ReleaseOwnProtectionAsync();
            if (!retainOnly && !leftDesktop && (!stoppedByEnter || protection != null))
            {
                TryReconfirmSameFieldTarget(current);
                if (!ReferenceEquals(current, session) || current.State == SessionState.Cancelled) return;
            }
            // Drain the one in-flight preview before final recognition. A failed or
            // stalled optional preview must never discard recorded audio; final
            // recognition is authoritative and still runs.
            try
            {
                if (!liveOperation.IsCompleted) await liveOperation.WaitAsync(TimeSpan.FromSeconds(4), cancellation!.Token);
                cancellation!.Token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) { throw; }
            catch (TimeoutException)
            {
                // A healthy pending preview finishes without tearing down the
                // resident worker. A stalled request is still cancelled before
                // final recognition, which keeps the existing worker cleanup.
                CancelLiveInference();
                _ = liveOperation.ContinueWith(task => _ = task.Exception, TaskScheduler.Default);
            }
            catch (Exception) { _ = liveOperation.Exception; }
            string original;
            if (previewOriginal != null && previewAudioBytes == active.CapturedBytes) original = previewOriginal;
            else original = await RecognizeAsync((byte[])wav.Clone(), cancellation!.Token);
            if (current.State == SessionState.Cancelled || !ReferenceEquals(current, session)) return;
            ShowFinalRaw(original);
            var cleanupResult = await PolishAsync(original, cancellation!.Token, settings: sessionDeliveryPreferences);
            // A very short dictation can end before Sona knows on which page it started.
            if (!startPage.Known) await Task.WhenAny(startPage.Reading, Task.Delay(PageReadLimit, cancellation.Token));
            recoverySequence = await ClipboardBackAsync(recoverySequence);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(current, session) || current.State == SessionState.Cancelled) return;
            submitOnComplete |= pendingSubmission.IsRequested;
            if (leftDesktop) { retainOnly = true; submitOnComplete = false; }
            var completed = current.Complete(original, CompleteLiveDraft(original, cleanupResult.Text, cleanupResult.Applied));
            Array.Clear(wav); unrecognized = null;
            if (!completed) { Render(current); Status.Text = "No draft to insert"; StatusDetail.Text = liveDraft?.ManuallyEdited == true ? "Your empty edit was kept. The original and cleanup suggestion remain available for review." : current.Error; stopFailureTitle = "No speech detected"; stopFailureDetail = StatusDetail.Text; return; }
            (recoverySequence, earlierCopied) = ReplaceWaiting(recoverySequence);
            Render(current); AddHistory(current, persist: false); historyAdded = true; completedFeedback = FeedbackCue.Ready;
            var clipboardDetail = cleanupResult.Applied ? " Polished locally." : "";
            if (preferences.CopyToClipboard && !retainOnly)
            {
                try { CopyText(current.Draft); copiedAt = insertion.Now; clipboardDetail += " Copied to clipboard."; }
                catch (COMException) { clipboardDetail += " Clipboard is busy; use Copy draft to retry."; }
            }
            activeApplication?.Refresh();
            if (!retainOnly && !leftDesktop && preferences.AutoInsert && !submitOnComplete && liveDraft?.ManuallyEdited != true)
            {
                TryReconfirmSameFieldTarget(current);
                if (!ReferenceEquals(current, session) || current.State == SessionState.Cancelled) return;
            }
            if (!retainOnly && (preferences.AutoInsert || submitOnComplete) && target == null && !destinationContext.WindowDeparted &&
                liveDraft?.ManuallyEdited != true && insertion.IsRecordingWindowForeground(recordingWindow) && BoxMayShowLater)
            {
                var lateCapture = ReadDestinationCapture();
                if (!ReferenceEquals(current, session) || current.State == SessionState.Cancelled) return;
                if (lateCapture.Target is { } lateTarget && lateCapture.Status == TargetCaptureStatus.Ready &&
                    recordingWindow != null && lateTarget.Window == recordingWindow.Window &&
                    lateTarget.OwnerProcessId == recordingWindow.OwnerProcessId &&
                    lateCapture.FocusEpochAfter >= recordingCapture!.FocusEpochAfter)
                {
                    target = lateTarget;
                    recordingCapture = lateCapture;
                    destinationContext.Begin(target, Insertion.AppName(target),
                        activeApplication?.Current?.Window == target.Window && activeApplication.Current.ProcessId == target.OwnerProcessId ? activeApplication.Current.Icon : null,
                        recordingWindow.Window, recordingWindow.OwnerProcessId);
                }
            }
            // One text box can serve several chats, so the page has to be the one where the dictation started.
            var place = retainOnly || leftDesktop || target == null || liveDraft?.ManuallyEdited == true ? null : startPage.Final;
            var mayWait = place != null && DraftCanWait;
            if (!retainOnly && !leftDesktop && (preferences.AutoInsert || submitOnComplete) && target != null && !destinationContext.DestinationChanged && liveDraft?.ManuallyEdited != true)
            {
                overlay.Update("Preparing your draft", submitOnComplete ? "Insert, then Enter in the captured composer" : "Inserting the complete draft");
                pasteAttempted = preferences.PasteCompletedDraft || submitOnComplete;
                var field = target;
                Func<bool>? samePage = place == null ? null : () => IsOnStartPage(field, place);
                var result = pasteAttempted
                    ? await insertion.PasteAsync(target, current.Draft, submitOnComplete, cancellation!.Token, keepOnFailure: preferences.CopyOnInsertionFailure && !mayWait, recoverySequence: recoverySequence, requestSubmission: () => { submitOnComplete |= pendingSubmission.IsRequested; return submitOnComplete; }, samePage: samePage, copiedAt: copiedAt)
                    : await insertion.InsertAsync(target, current.Draft, cancellation!.Token, samePage, copiedAt);
                if (result.Inserted) { current.MarkInserted(); MarkHistoryInserted(persist: false); }
                if (submitOnComplete && insertion.LastSubmissionAccepted) completedFeedback = FeedbackCue.Sent;
                keptOut = WhyKeptOut(place, copiedAt);
                Status.Text = result.Inserted ? "Draft inserted" : "Draft ready"; StatusDetail.Text = (ExplainKeptOut(keptOut) ?? result.Detail) + clipboardDetail;
                if (pasteAttempted && insertion.LastClipboardRestorationFailed)
                    StatusDetail.Text += " Windows could not restore all previous clipboard content.";
            }
            else { Status.Text = "Draft ready"; StatusDetail.Text = (leftDesktop ? LeftDesktopDetail : recordingInterrupted ? "The microphone was interrupted. Audio captured so far was recovered for review; nothing was pasted or sent." : retainOnly ? "The five-minute recording limit was reached. Your draft is ready for review; nothing was pasted or sent." : liveDraft?.ManuallyEdited == true ? "Your edits are protected. Review the final original and cleaned suggestion below." : target == null ? recordingCapture?.Detail ?? "The destination could not be captured. Your draft stays in Sona." : destinationContext.DestinationChanged ? "Focus changed. Your draft stayed in Sona instead of going into another field." : "Review it here, or copy it when you are ready.") + clipboardDetail; }
            DescribeSessionMode();
            if (mayWait && !leftDesktop && current.State == SessionState.Ready && (destinationContext.DestinationChanged || insertion.LastRefusedBeforeInput) && !MaybePasted(copiedAt) && !PageChangedByItself(target!, place!)) waitsAt = place;
            if (pasteAttempted && mayWait) recoverySequence = OwnersClipboard(recoverySequence);
            if (waitsAt == null && !retainOnly && !leftDesktop && !cancellation!.IsCancellationRequested && (preferences.AutoInsert || submitOnComplete) && liveDraft?.ManuallyEdited != true &&
                (current.State == SessionState.Ready || pasteAttempted && (!(insertion.LastPasteConfirmed || insertion.LastUnicodeConfirmed) || submitOnComplete && !insertion.LastSubmissionAccepted)))
                RecoverClipboard(current.Draft, recoverySequence, pasteAttempted, recordingCapture?.Status);
        }
        // Leaving the desktop stops a paste that is under way. The finished draft stays.
        catch (OperationCanceledException) when (leftDesktop && current.State == SessionState.Ready) { Status.Text = "Draft ready"; StatusDetail.Text = LeftDesktopDetail; }
        catch (OperationCanceledException) { current.Cancel(); Status.Text = "Cancelled"; StatusDetail.Text = "Nothing was inserted."; }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException or NAudio.MmException or TimeoutException) { current.Fail(ex.Message); Status.Text = "Your draft was left untouched"; StatusDetail.Text = ex.Message; stopFailureTitle = "Dictation failed"; stopFailureDetail = ex.Message; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Never strand the session in a recording/transcribing state after an
            // unexpected stop-path fault: the user must be able to dictate again.
            current.Fail(ex.Message);
            Status.Text = "The draft could not be finished";
            StatusDetail.Text = "Nothing was inserted. Your session was reset, so try recording again. " + ex.Message;
            stopFailureTitle = "Dictation failed";
            stopFailureDetail = StatusDetail.Text;
        }
        finally
        {
            if (historyAdded) SaveHistory();
            ObserveDelivery(current, retainOnly, pasteAttempted, stoppedByEnter, waits: waitsAt != null, keptOut: keptOut);
            // A failure keeps the audio for another try. A cancel drops it.
            if (unrecognized != null)
            {
                if (current.State == SessionState.Failed && !shutdownPending && ReferenceEquals(session, current)) KeepRecording(unrecognized);
                else Array.Clear(unrecognized);
            }
            var retryOffered = current.State == SessionState.Failed && keptRecording != null;
            if (retryOffered) { StatusDetail.Text += " The recording is kept in memory; choose Try again."; stopFailureDetail = StatusDetail.Text; }
            timer.Stop(); pendingSubmission.Complete(); active.Dispose(); await ReleaseOwnProtectionAsync(); finishing = null; processing = false; RefreshQuickCleanup(); escape.Arm(false); hotkeys?.Recording(false); overlay.Hide(); destinationContext.End(); RefreshSettingsActions();
            if (!shutdownPending && stopFailureDetail != null)
                NotifyTrayErrorIfHidden(stopFailureTitle ?? "Dictation failed", stopFailureDetail);
            if (retryOffered && !shutdownPending) OfferRetry(stopFailureTitle ?? "Dictation failed");
            // No text came out of this recording, so an earlier draft goes on waiting.
            if (BringWaitingBack() && current.State == SessionState.Cancelled) DescribeWaiting();
            if (waitsAt != null && !shutdownPending && ReferenceEquals(session, current) && current.State == SessionState.Ready)
                WaitForReturn(current, waitsAt, recoverySequence, copiedAt, stoppedByEnter);
            else if (NeedsDraftNotice(current)) ShowRetainedDraftNotice();
            if (earlierCopied is { } copied && !shutdownPending) TellAboutEarlierDraft(copied && ClipboardSequence() == OwnersClipboard(recoverySequence), notice: waitingDraft == null && !NeedsDraftNotice(current));
            if (completedFeedback.HasValue && current.State is SessionState.Ready or SessionState.Inserted) _ = PlayFeedbackAsync(completedFeedback.Value);
        }
    }
    private bool NeedsDraftNotice(DictationSession current) => !shutdownPending && current.State is SessionState.Ready or SessionState.Inserted &&
        (current.State == SessionState.Ready || fallbackCopied ||
         lastDelivery is { PasteRequested: true, PasteConfirmed: false } or { Outcome: "PasteConfirmedSendWithheld" or "UnicodeUnconfirmed" or "UnicodeConfirmedSendWithheld" });
    private async Task InsertReadyAsync(DraftTarget? suppliedTarget = null)
    {
        if (shutdownPending || processing || recorder != null || session?.State != SessionState.Ready) { StatusDetail.Text = "Choose a new ready draft first. Already inserted drafts cannot be inserted twice."; return; }
        StopWaiting();
        var current = session; var recoverySequence = ClipboardSequence();
        var capture = suppliedTarget == null ? CaptureDestination("ready-draft") : new TargetCaptureResult(suppliedTarget, TargetCaptureStatus.Ready);
        var destination = capture.Target;
        if (destination == null)
        {
            Status.Text = "Draft ready"; StatusDetail.Text = capture.Detail;
            recoverySequence = await ClipboardBackAsync(recoverySequence);
            if (ReferenceEquals(current, session) && !shutdownPending) RecoverClipboard(current.Draft, recoverySequence, false, capture.Status);
            return;
        }
        activeApplication?.Refresh();
        if (suppliedTarget != null && destinationContext.DestinationChanged) { Status.Text = "Draft ready"; StatusDetail.Text = "Focus changed. Your draft stayed in Sona."; overlay.Hide(); destinationContext.End(); return; }
        cancellation?.Dispose(); cancellation = new();
        try { escape.Arm(true); } catch (IOException ex) { StatusDetail.Text = ex.Message; return; }
        processing = true;
        RefreshSettingsActions();
        try
        {
            recoverySequence = await ClipboardBackAsync(recoverySequence);
            var result = preferences.PasteCompletedDraft ? await insertion.PasteAsync(destination, current.Draft, false, cancellation.Token, keepOnFailure: preferences.CopyOnInsertionFailure, recoverySequence: recoverySequence) : await insertion.InsertAsync(destination, current.Draft, cancellation.Token);
            if (result.Inserted) { current.MarkInserted(); MarkHistoryInserted(); preparedInsertionTest = false; }
            Status.Text = result.Inserted ? "Draft inserted" : "Draft ready"; StatusDetail.Text = result.Detail;
            if (preferences.PasteCompletedDraft && insertion.LastClipboardRestorationFailed)
                StatusDetail.Text += " Windows could not restore all previous clipboard content.";
            if (!cancellation.IsCancellationRequested && (!result.Inserted || preferences.PasteCompletedDraft && !(insertion.LastPasteConfirmed || insertion.LastUnicodeConfirmed))) RecoverClipboard(current.Draft, recoverySequence, preferences.PasteCompletedDraft);
        }
        catch (OperationCanceledException) { current.Cancel(); Status.Text = "Cancelled"; StatusDetail.Text = "Nothing was inserted."; }
        finally { processing = false; escape.Arm(false); hotkeys?.Recording(false); overlay.Hide(); destinationContext.End(); RefreshSettingsActions(); }
    }
    private void PrepareTest_Click(object sender, RoutedEventArgs e)
    {
        if (processing || recorder != null || preparing) return;
        RetainCurrentDraft(); historySelection = null;
        session = new(); session.Begin(); session.Stop();
        const string test = "Sona insertion test: bonjour Codex, foo_bar = 42. This is an unsent draft.";
        session.Complete(test, test); Render(session);
        ResetLiveReview(); preparedInsertionTest = true;
        Pages.SelectedIndex = 0;
        Status.Text = "Insertion test ready"; StatusDetail.Text = "Click an empty Discord or Codex composer, hold Ctrl + Windows briefly, then release. No microphone is used. Check the draft stays unsent.";
    }
    private async Task ReplayAsync(string path)
    {
        StopWaiting(recover: true); ResetLiveReview(); RetainCurrentDraft(); historySelection = null;
        // Deterministic file test. Never captures a microphone or inserts into any destination.
        processing = true;
        RefreshSettingsActions();
        cancellation = new(); var current = session = new(); current.Begin(); current.Stop();
        try
        {
            escape.Arm(true);
            Status.Text = "Testing local transcription";
            var audio = await Task.Run(() => AudioFileDecoder.DecodeTo16kMonoWav(path), cancellation.Token);
            var raw = await transcriber.RunAsync(audio, preferences, cancellation.Token);
            var polished = await PolishAsync(raw, cancellation.Token, "Sona");
            cancellation.Token.ThrowIfCancellationRequested();
            if (session != current || current.State == SessionState.Cancelled) return;
            current.Complete(raw, polished.Text); Render(current); AddHistory(current);
            Status.Text = "File test complete"; StatusDetail.Text = "No microphone was opened and nothing was inserted.";
            if (arguments.Contains("--test-ui"))
            {
                var output = Path.Combine(Path.GetDirectoryName(preferencesPath)!, "replay-result.json"); Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await File.WriteAllTextAsync(output, System.Text.Json.JsonSerializer.Serialize(new { session.Original, session.Draft, State = session.State.ToString() }));
            }
        }
        catch (OperationCanceledException) { session.Cancel(); Status.Text = "Cancelled"; StatusDetail.Text = "Nothing was inserted."; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { ReportError(ex.Message); }
        finally { processing = false; escape.Arm(false); RefreshSettingsActions(); }
    }
    private const string LeftDesktopDetail = "The PC was locked, went to sleep or lost its remote session. Your draft is kept for review; nothing was pasted or sent.";
    private bool AnythingRunning => recorder != null || processing || preparing || insertionTestHolding || preparedInsertionTest ||
        session?.State is SessionState.Recording or SessionState.Transcribing;
    /// <summary>For quitting and unexpected errors. A waiting draft stops waiting too.</summary>
    internal void StopEverything() { StopWaiting(recover: true); StopMicTest(); Cancel(); }
    /// <summary>For locking, sleep and a lost remote session. The words are kept, and nothing is pasted.</summary>
    internal void LeaveDesktop()
    {
        var waited = waitingDraft != null;
        StopWaiting(recover: true); StopMicTest();
        if (recorder != null && !processing && session?.State == SessionState.Recording)
        {
            leftDesktop = true; operation = StopAsync(retainOnly: true);
        }
        else if (finishing != null && ReferenceEquals(finishing, session))
        {
            // The words are there or on their way. Only their delivery stops.
            leftDesktop = true; submitOnComplete = false; pendingSubmission.Begin(false);
            if (finishing.State == SessionState.Ready) cancellation?.Cancel();
        }
        else if (waited || AnythingRunning) Cancel();
    }
    private void Cancel()
    {
        // While a draft only waits, nothing runs that could be cancelled.
        if (windowClosed || waitingDraft is { BringBack: null }) return;
        StopMicTest();
        barPreview.Stop();
        ResetSessionMode();
        preparedInsertionTest = insertionTestHolding = false;
        destinationContext.End();
        try { cancellation?.Cancel(); } catch (ObjectDisposedException) { }
        CancelLiveInference();
        session?.Cancel(); liveDraft?.Cancel(); livePolling?.Cancel(); timer.Stop(); recorder?.Dispose(); recorder = null;
        protectionReleaseOperation = ReleaseOwnProtectionAsync();
        escape.Arm(false); hotkeys?.Recording(false); overlay.Hide(); RecordButton.Content = "Record";
        Status.Text = "Cancelled"; StatusDetail.Text = "Nothing was inserted.";
        if (liveDraft != null) DraftStage.Text = "Cancelled · review text retained";
        if (!processing && BringWaitingBack()) DescribeWaiting();
        RefreshSettingsActions();
    }
    private void RequestCancel()
    {
        if (windowClosed) return;
        // Nothing is being recorded while a draft waits. The X on another message only closes that message.
        if (waitingDraft is { BringBack: null }) { Dispatcher.BeginInvoke(CloseMessage); return; }
        // Nor does the X on a message about something else cancel a finished draft.
        if (!AnythingRunning) { Dispatcher.BeginInvoke(() => { barPreview.Stop(); overlay.Hide(); }); return; }
        var cancelledSession = session; var cancelledSource = cancellation;
        Interlocked.Increment(ref cancellationRequestsPending);
        try { cancelledSource?.Cancel(); }
        catch (ObjectDisposedException) { Interlocked.Decrement(ref cancellationRequestsPending); return; }
        cancelledSession?.Cancel();
        if (windowClosed || Dispatcher.HasShutdownStarted) { Interlocked.Decrement(ref cancellationRequestsPending); return; }
        Dispatcher.BeginInvoke(() =>
        {
            try { if (ReferenceEquals(session, cancelledSession) && ReferenceEquals(cancellation, cancelledSource)) Cancel(); }
            finally { Interlocked.Decrement(ref cancellationRequestsPending); }
        });
    }
    public void ReportError(string detail) { if (AnythingRunning) Cancel(); Status.Text = "Something needs attention"; StatusDetail.Text = detail; }
    // On a small screen or with large scaling, the default size would reach under the taskbar.
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, area.Width); MinHeight = Math.Min(MinHeight, area.Height);
        Width = Math.Min(Width, area.Width); Height = Math.Min(Height, area.Height);
    }
    private void UpdateDraftButtons()
    {
        var hasDraft = !string.IsNullOrWhiteSpace(Draft?.Text);
        var hasAnyText = !string.IsNullOrEmpty(Draft?.Text) || !string.IsNullOrEmpty(Original?.Text);
        var hasDifferentOriginal = !string.IsNullOrEmpty(Original?.Text) && !string.Equals(Original.Text, Draft?.Text, StringComparison.Ordinal);
        if (CopyButton != null) CopyButton.IsEnabled = hasDraft;
        if (OriginalButton != null) OriginalButton.IsEnabled = hasDifferentOriginal;
        if (RePolishButton != null) RePolishButton.IsEnabled = !SettingsBusy && hasAnyText;
        if (ClearDraftButton != null) ClearDraftButton.IsEnabled = hasAnyText;
        if (SaveDraftButton != null) SaveDraftButton.IsEnabled = hasDraft;
        if (ExportDraftButton != null) ExportDraftButton.IsEnabled = hasDraft;
        if (ReviewCorrectionsButton != null) ReviewCorrectionsButton.IsEnabled = hasDraft && !string.IsNullOrEmpty(Original?.Text);
    }
    private void Render(DictationSession current) { reviewBaseline = CleanedSuggestion.Text.Length > 0 ? CleanedSuggestion.Text : current.Draft; CorrectionSuggestions.ItemsSource = null; rendering = true; Original.Text = current.Original; Draft.Text = current.Draft; rendering = false; UpdateDraftButtons(); UpdateDraftStats(); }
    private void Record_Click(object sender, RoutedEventArgs e) { if (session?.State == SessionState.Recording) StartStop(); else operation = BeginRecordingAsync(); }
    private void Draft_Changed(object sender, TextChangedEventArgs e) { if (!rendering)
        {
            session?.Edit(Draft.Text);
            if (liveDraft != null && session?.State is SessionState.Recording or SessionState.Transcribing)
            { liveDraft.Edit(Draft.Text); DraftStage.Text = "Your edits protected"; }
        } UpdateDraftButtons(); UpdateDraftStats(); }
    private void Copy_Click(object sender, RoutedEventArgs e) { OwnerCopies(); try { CopyText(Draft.Text); StatusDetail.Text = "Draft copied at your request."; } catch (System.Runtime.InteropServices.COMException) { StatusDetail.Text = "The clipboard is busy. Try again."; } }
    private void Original_Click(object sender, RoutedEventArgs e) { Draft.Text = Original.Text; }
    private void Clear_Click(object sender, RoutedEventArgs e) { StopWaiting(); Cancel(); ResetLiveReview(); session = null; historySelection = null; Draft.Clear(); Original.Clear(); UpdateDraftButtons(); UpdateDraftStats(); Status.Text = "Ready to dictate"; StatusDetail.Text = "Your draft was cleared. History is still available."; }
    private void NotifyTrayErrorIfHidden(string title, string detail)
    {
        // Also when Sona's window is open behind the one the owner works in.
        if ((!arguments.Contains("--test-ui") || NotifyErrorsForTests) && (!IsActive || !IsVisible || WindowState == WindowState.Minimized))
            ShowShortcutNotice(title, detail);
    }
    private bool TryReconfirmSameFieldTarget(DictationSession current)
    {
        if (target is not { } original || destinationContext.WindowDeparted || !insertion.IsForegroundWindow(original) ||
            !destinationContext.DestinationChanged && original.FocusEpoch == insertion.FocusEpoch)
            return false;
        var reconfirmed = ReadDestinationCapture();
        if (!ReferenceEquals(current, session) || current.State == SessionState.Cancelled) return false;
        // One box can serve several chats. Where Sona knows the page, the page has to match too.
        if (reconfirmed.Target is { } sameField && reconfirmed.Status == TargetCaptureStatus.Ready &&
            (!startPage.Known || startPage.Place is not { } place || IsOnStartPage(sameField, place)) && destinationContext.TryReconfirmSameField(sameField))
        {
            target = sameField;
            recordingCapture = reconfirmed;
            return true;
        }
        return false;
    }
    private void ShowShortcutNotice(string status, string detail) { Status.Text = status; StatusDetail.Text = detail; ShortcutStatus.Text = detail; barPreview.Stop(); barPreview.Interval = TimeSpan.FromSeconds(5); overlay.UpdateTranscript("", ""); overlay.Update(status, detail); overlay.ShowFor(0); barPreview.Start(); }
    private void Vocabulary_Click(object sender, RoutedEventArgs e) { if (processing || recorder != null) { VocabularyResult.Text = "Finish or cancel the current dictation before saving."; return; } try { SaveVocabulary(VocabularyRules.Parse(Vocabulary.Text)); VocabularyResult.Text = "Vocabulary saved on this device."; } catch (Exception ex) when (ex is FormatException or IOException) { VocabularyResult.Text = ex.Message; } }
    private void Snippets_Click(object sender, RoutedEventArgs e) { if (processing || recorder != null) { SnippetResult.Text = "Finish or cancel the current dictation before saving."; return; } try { SaveSnippets(SnippetRules.Parse(Snippets.Text)); SnippetResult.Text = "Snippets saved on this device."; } catch (Exception ex) when (ex is FormatException or IOException) { SnippetResult.Text = ex.Message; } }
    private void Preferences_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (SettingsBusy) { SettingsResult.Text = "Finish or cancel your current operation before changing preferences."; return; }
            var priorKeepHistory = preferences.KeepHistory;
            var next = ReadGeneralPreferences();
            var startupChanged = next.Startup != preferences.Startup;
            if (startupChanged) Startup.Set(next.Startup);
            try { next.Save(preferencesPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                if (startupChanged)
                {
                    try { Startup.Set(preferences.Startup); }
                    catch (Exception restore) when (restore is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    { throw new IOException("Preferences could not be saved, and Windows startup could not be restored. Check Launch at startup before trying again.", restore); }
                }
                throw;
            }
            // Keep active preferences committed: a failed Save must not leak
            // unsaved form values into a later theme-only save or dictation.
            preferences.Language = next.Language; preferences.Engine = next.Engine; preferences.Style = next.Style; preferences.Device = next.Device; preferences.DeviceName = next.DeviceName;
            preferences.SoundEffects = next.SoundEffects; preferences.PasteCompletedDraft = next.PasteCompletedDraft; preferences.EnterToSend = next.EnterToSend; Volatile.Write(ref enterToSendEnabled, next.EnterToSend ? 1 : 0);
            preferences.LiveTranscription = next.LiveTranscription; preferences.AutoInsert = next.AutoInsert; preferences.InsertOnReturn = next.InsertOnReturn; preferences.CopyToClipboard = next.CopyToClipboard; preferences.CopyOnInsertionFailure = next.CopyOnInsertionFailure; preferences.CheckForUpdates = next.CheckForUpdates; preferences.CloseToTray = next.CloseToTray; preferences.Startup = next.Startup;
            preferences.ShortcutMode = next.ShortcutMode; preferences.KeepHistory = next.KeepHistory; preferences.Theme = next.Theme; preferences.RecordingDisplay = next.RecordingDisplay; preferences.ModelIdleMinutes = next.ModelIdleMinutes;
            preferences.CleanupEnabled = next.CleanupEnabled; preferences.CleanupMode = next.CleanupMode; preferences.CleanupTone = next.CleanupTone; preferences.CleanupEngine = next.CleanupEngine; preferences.CleanupIdleMinutes = next.CleanupIdleMinutes;
            preferences.CleanupModel = next.CleanupModel; preferences.CleanupInstructions = next.CleanupInstructions;
            preferences.AppModes = next.AppModes; preferences.OnboardingDismissed = next.OnboardingDismissed;
            ResetAppModes();
            ThemeManager.Apply(preferences.Theme); overlay.SetDisplay(preferences.RecordingDisplay);
            transcriber.UpdateModelIdle(preferences.ModelIdleMinutes); cleanupModel.UpdateIdleMinutes(preferences.CleanupIdleMinutes);
            RefreshModelCards(); modelPreparation = WarmAllSelectedAsync();
            Volatile.Write(ref shortcutToggleMode, preferences.ShortcutMode == "Toggle" ? 1 : 0); ResetShortcut();
            if (!priorKeepHistory && preferences.KeepHistory)
            {
                try { var saved = HistoryStore.Load(HistoryPath); var combined = historyEntries.Where(x => x.Saved).Concat(HistoryStore.Bounded(historyEntries.Where(x => !x.Saved).Concat(saved).Where(x => !historyEntries.Any(p => p.Saved && p.Id == x.Id)))).ToList(); historyEntries.Clear(); historyEntries.AddRange(combined); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { historyStorageFailed = true; HistoryResult.Text = "Existing history could not be read and was preserved."; }
            }
            SaveHistory(); RefreshHistory();
            SettingsResult.Text = ModeResult.Text = ModelResult.Text = "Preferences saved.";
            if (!preferences.KeepHistory && File.Exists(HistoryPath)) HistoryResult.Text = "Saving is off. Use Clear history to remove previously saved text.";
            StatusDetail.Text = preferences.ShortcutMode == "Toggle" ? "Press Ctrl + Windows to start, then press it again to finish. Esc cancels." : "Hold Ctrl + Windows while you speak. Release to finish. Double-tap for hands-free; tap again to finish.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { SettingsResult.Text = ex.Message; }
        finally { RefreshSettingsActions(); }
    }
    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshDevices();
    private void PreviewBar_Click(object sender, RoutedEventArgs e) { if (recorder != null || processing || insertionTestHolding) return; barPreview.Stop(); barPreview.Interval = TimeSpan.FromSeconds(5); overlay.UpdateTranscript("", ""); overlay.UpdateTarget("Preview"); overlay.Update("Voice bar preview", "No microphone"); overlay.ShowFor(new WindowInteropHelper(this).Handle); barPreview.Start(); }
    private void Quit_Click(object sender, RoutedEventArgs e) => RequestQuit();
    public void RequestQuit() => Dispatcher.BeginInvoke(() => _ = QuitAsync());
    // A failed preparation task is already finished. Observe its error, then
    // still run the owning resource cleanup below. A genuinely pending task
    // retains the bounded wait and keeps Quit retryable instead of hiding it.
    private static async Task DrainForQuitAsync(Task pending)
    {
        try { await pending.WaitAsync(TimeSpan.FromSeconds(7)); }
        catch (Exception) when (pending.IsFaulted || pending.IsCanceled) { _ = pending.Exception; }
    }
    private async Task QuitAsync()
    {
        if (shutdownPending) return;
        try { await QuitCoreAsync(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A faulted finalizer must never leave the window disabled with no way
            // out. Surface the fault and keep the committed draft/settings intact.
            ShowCleanupFailure("Sona needs another try to quit", "Your draft and settings were preserved. " + ex.Message + " Try Quit again.");
        }
    }
    private async Task QuitCoreAsync()
    {
        // Edits of the current draft are saved before anything is torn down.
        if (recorder == null && !processing) RetainCurrentDraft();
        // The last chance for a write that failed earlier.
        if (historyWritePending) SaveHistory();
        if (savedDraftWritePending) SaveEditedDrafts();
        shutdownPending = true; IsEnabled = false; StopEverything();
        modelLifetime.Cancel(); modelIdleTimer.Stop();
        try { await DrainForQuitAsync(liveOperation); }
        catch (TimeoutException) { ShowCleanupFailure("Waiting for live preview cleanup", "Try Quit again shortly."); return; }
        try { await DrainForQuitAsync(operation); }
        catch (TimeoutException) { ShowCleanupFailure("Waiting for local cleanup", "Windows is still releasing worker files. Try Quit again shortly."); return; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException or System.Text.Json.JsonException) { /* Always retry recorded cleanup failures below, even when the operation faulted. */ }
        try { await transcriber.RetryCleanupAsync(); }
        catch (ScratchCleanupException ex) { ShowCleanupFailure("Temporary recording needs cleanup", ex.Message + " Try Quit again after the file is released."); return; }
        if (transcriber.CleanupPending) { ShowCleanupFailure("Temporary recording needs cleanup", "Recording files remain on this computer. Try Quit again to retry cleanup."); return; }
        try { await DrainForQuitAsync(modelPreparation); await transcriber.UnloadAsync().WaitAsync(TimeSpan.FromSeconds(7)); }
        catch (Exception ex) when (ex is IOException or TimeoutException) { ShowCleanupFailure("Model memory needs cleanup", "Try Quit again once the local model is released."); return; }
        try { await DrainForQuitAsync(cleanupPreparation); await cleanupModel.UnloadAsync().WaitAsync(TimeSpan.FromSeconds(7)); }
        catch (Exception ex) when (ex is IOException or TimeoutException) { ShowCleanupFailure("Cleanup memory needs attention", "Try Quit again once the cleanup model is released."); return; }
        cleanupInstallCancellation?.Cancel();
        try { await DrainForQuitAsync(cleanupInstallOperation); }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or System.Net.Http.HttpRequestException) { }
        catch (TimeoutException) { ShowCleanupFailure("Waiting for cleanup setup", "Try Quit again shortly."); return; }
        try { await CleanupAssets.RetryCleanupAsync(); }
        catch (IOException) { ShowCleanupFailure("Cleanup setup needs attention", "A setup file is still locked. Try Quit again shortly."); return; }
        if (CleanupAssets.CleanupPending) { ShowCleanupFailure("Cleanup setup needs attention", "Try Quit again to release remaining setup files."); return; }
        modelDownloadCancellation?.Cancel();
        try { await DrainForQuitAsync(modelDownloadOperation); }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or System.Net.Http.HttpRequestException) { }
        catch (TimeoutException) { ShowCleanupFailure("Waiting for model download cleanup", "Try Quit again shortly."); return; }
        try { await modelStore.RetryCleanupAsync(); await ParakeetAssets.RetryCleanupAsync().WaitAsync(TimeSpan.FromSeconds(7)); await TranscribeAssets.RetryCleanupAsync().WaitAsync(TimeSpan.FromSeconds(7)); }
        catch (IOException) { ShowCleanupFailure("Partial model download needs cleanup", "A model file is still locked. Try Quit again shortly."); return; }
        catch (TimeoutException) { ShowCleanupFailure("Parakeet setup needs cleanup", "Try Quit again after the runtime files finish releasing."); return; }
        if (protection != null)
        {
            try
            {
                await DrainForQuitAsync(protectionReleaseOperation);
                using var restoreDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(7));
                await protection.RestoreForQuitAsync(restoreDeadline.Token);
                protectionTimer.Stop(); protectionHotkey?.Dispose();
                await protection.DisposeAsync(); protection = null;
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or TimeoutException or InvalidOperationException or KeyNotFoundException or ObjectDisposedException or System.Text.Json.JsonException)
            { ShowCleanupFailure("Discord restoration needs attention", "Sona could not confirm restoration. Reconnect Discord or pause protection, then try Quit again."); return; }
        }
        // Only now, so that a Quit that has to be tried again leaves the agent interface working.
        if (agentServer != null)
        {
            try { await agentServer.DisposeAsync(); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException) { /* Quit continues; the pipe closes with the process. */ }
            agentServer = null;
        }
        // The owner's clipboard goes back before Sona is gone.
        await Task.WhenAny(insertion.ClipboardReturn);
        quitting = true; Close(); Application.Current.Shutdown();
    }
    private void ShowCleanupFailure(string status, string detail) { if (modelLifetime.IsCancellationRequested) { modelLifetime.Dispose(); modelLifetime = new(); } if (!arguments.Contains("--test-ui")) modelIdleTimer.Start(); shutdownPending = false; IsEnabled = true; Status.Text = status; StatusDetail.Text = detail; ShowActivated = false; WindowState = WindowState.Normal; Show(); }
    private void ClosingWindow(object? sender, CancelEventArgs e)
    {
        if (quitting) return;
        e.Cancel = true;
        if (tray != null && preferences.CloseToTray && !arguments.Contains("--test-ui")) HideToTray();
        else RequestQuit();
    }
    private void HideToTray()
    {
        StopMicTest();
        // A dictation that is being transcribed goes on: the owner has already spoken it.
        if (finishing == null || !ReferenceEquals(finishing, session))
        {
            if (recorder != null || processing || insertionTestHolding || preparing) Cancel();
            else { barPreview.Stop(); overlay.Hide(); }
        }
        Dispatcher.BeginInvoke(Hide);
    }
    private void PowerChanged(object sender, PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(() => OnPowerChange(e.Mode));
    private void SessionChanged(object sender, SessionSwitchEventArgs e) => Dispatcher.BeginInvoke(() => OnSessionSwitch(e.Reason));
    internal void OnPowerChange(PowerModes mode)
    {
        // Charger and battery reports arrive all the time and change nothing.
        if (mode == PowerModes.StatusChange) return;
        if (mode == PowerModes.Suspend) LeaveDesktop();
        ResetShortcut();
    }
    internal void OnSessionSwitch(SessionSwitchReason reason)
    {
        if (reason is SessionSwitchReason.SessionLock or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.ConsoleDisconnect) LeaveDesktop();
        ResetShortcut();
    }
    // Forgetting the keys of a running recording would leave the microphone on with no way to stop it.
    private void ResetShortcut()
    {
        if (recorder != null && !processing && session?.State == SessionState.Recording) return;
        ShortcutResetForTests?.Invoke(); hotkeys?.ResetBaseline();
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, uint attribute, ref int value, int size);
}
