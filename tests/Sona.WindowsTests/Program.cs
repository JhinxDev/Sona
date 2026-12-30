using System.Diagnostics;
using System.Text.Json;
using Sona.App;
using Sona.App.Audio;
using Sona.App.Windows;
using NAudio.Wave;

if (args.Length == 1 && args[0] == "--native-clipboard-hosted-checks")
{
    var report = NativeClipboardIsolationChecks.RunOnHostedRunner();
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (report.Failures.Length > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 1 && args[0] == "--native-clipboard-isolation-checks")
{
    var report = NativeClipboardIsolationChecks.Run();
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (report.Failures.Length > 0) Environment.ExitCode = 1;
    return;
}
var executable = Environment.ProcessPath!;
if (args.Length == 1 && args[0] == "--owned-clipboard-checks") { Console.WriteLine($"{OwnedClipboardChecks.Run()} owned-clipboard checks passed."); return; }
if (args.Length == 2 && args[0] == "--model-loading-fixture")
{
    var report = ModelLoadingFixture.Run(args[1]); Console.WriteLine(JsonSerializer.Serialize(report));
    if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 2 && args[0] is "--capture-readiness-fixture" or "--retained-notice-fixture")
{
    var report = args[0] == "--capture-readiness-fixture" ? CaptureReadinessFixture.Run(args[1]) : RetainedNoticeFixture.Run(args[1]);
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) Environment.ExitCode = 1;
    return;
}
if(args.Length==2 && args[0]=="--responsiveness-fixture") {
    var report=ResponsivenessFixture.Run(args[1]);Console.WriteLine(JsonSerializer.Serialize(report));
    if(JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength()>0)Environment.ExitCode=1;return;
}
if (args.Length == 2 && args[0] == "--protection-controls-fixture")
{
    BoundedProcess.ContainApplication();
    Console.WriteLine(JsonSerializer.Serialize(ProtectionControlsFixture.Run(args[1]))); return;
}
if (args.Length == 1 && args[0] == "--capture-policy-checks")
{
    var report = CapturePolicyChecks.Run(); Console.WriteLine(JsonSerializer.Serialize(report));
    if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 2 && args[0] is "--history-controls-fixture" or "--history-controls-no-retention-fixture")
{
    var report = HistoryControlsFixture.Run(args[1], args[0] == "--history-controls-no-retention-fixture"); Console.WriteLine(JsonSerializer.Serialize(report));
    if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 2 && args[0] == "--capture-status-fixture")
{
    var report = CaptureStatusFixture.Run(args[1]); Console.WriteLine(JsonSerializer.Serialize(report));
    if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 2 && args[0] == "--agent-settings-conflict-fixture")
{
    var report = AgentSettingsConflictFixture.Run(args[1]);
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (report.Failures.Length > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length is 2 or 3 && args[0] == "--capture-diagnostic") { var window = args.Length == 3 ? (nint)long.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0; Console.WriteLine(JsonSerializer.Serialize(TargetCaptureDiagnostic.Run(args[1], window))); return; }
if (args.Length == 2 && args[0] == "--quit-preparation-fixture") { Console.WriteLine(JsonSerializer.Serialize(QuitPreparationFixture.Run(args[1]))); return; }
if (args.Length == 1 && args[0] == "--speech-preflight-checks")
{
    var report = await SpeechPreflightChecks.RunAsync();
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (report.Failures.Length > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 4 && args[0] == "--desktop-launch-parent") { DesktopLaunchParent.Run(args[1], args[2], args[3]); return; }
if (args.Length >= 5 && args[0] == "--page-gallery") { Console.WriteLine(JsonSerializer.Serialize(PageGallery.Run(args[1], args[2], int.Parse(args[3]), int.Parse(args[4]), args.Contains("--welcome"), args.Contains("--double") ? 2 : 1))); return; }
if (args.Length == 2 && args[0] == "--layout-polish-fixture") { Console.WriteLine(JsonSerializer.Serialize(LayoutPolishFixture.Run(args[1]))); return; }
if (args.Length == 2 && args[0] == "--professional-polish-fixture") { Console.WriteLine(JsonSerializer.Serialize(ProfessionalPolishFixture.RunFresh(args[1]))); return; }
if (args.Length == 2 && args[0] == "--professional-polish-setup-fixture") { Console.WriteLine(JsonSerializer.Serialize(ProfessionalPolishFixture.RunSetup(args[1]))); return; }
if (args.Length == 2 && args[0] == "--closed-discord-start-fixture") { Console.WriteLine(JsonSerializer.Serialize(DiscordClosedStartFixture.Run(args[1]))); return; }
if (args.Length == 1 && args[0] == "--discord-closed-checks") { Console.WriteLine($"{await DiscordClosedChecks.RunAsync()} closed Discord checks passed."); return; }
if (args.Length == 3 && args[0] == "--recording-audio-fixture") { BoundedProcess.ContainApplication(); Console.WriteLine(JsonSerializer.Serialize(RecordingAudioFixture.Run(args[1], args[2]))); return; }
if (args.Length == 1 && args[0] == "--sound-feedback-checks") { Console.WriteLine($"{await SoundFeedbackChecks.RunAsync()} silent sound-feedback checks passed."); return; }
if (args.Length == 1 && args[0] == "--history-range-checks") { Console.WriteLine($"{HistoryFilteringChecks.Run()} history range checks passed."); return; }
if (args.Length == 2 && args[0] == "--discord-settings-fixture") { Console.WriteLine(JsonSerializer.Serialize(DiscordSettingsFixture.Run(args[1]))); return; }
if (args.Length == 2 && args[0] == "--history-filter-fixture") { Console.WriteLine(JsonSerializer.Serialize(HistoryFilteringFixture.Run(args[1]))); return; }
if (args.Length == 2 && args[0] == "--history-retention-off-fixture") { Console.WriteLine(JsonSerializer.Serialize(HistoryFilteringFixture.Run(args[1], true))); return; }
if (args.Length == 1 && args[0] == "--discord-disconnect-checks") { Console.WriteLine($"{await DiscordDisconnectChecks.RunAsync()} Discord disconnect checks passed."); return; }
if (args.Length == 1 && args[0] == "--active-app-state-fixture") { Console.WriteLine($"{await ActiveApplicationChecks.RunAsync(false)} active-app state checks passed."); return; }
if (args.Length == 2 && args[0] == "--shared-button-fixture") { Console.WriteLine(JsonSerializer.Serialize(SharedButtonContentFixture.Run(args[1]))); return; }
if (args.Length == 2 && args[0] is "--personalization-fixture" or "--personalization-reopen") { Console.WriteLine(JsonSerializer.Serialize(PersonalizationFixture.Run(args[1], args[0].EndsWith("reopen")))); return; }
if (args.Length == 2 && args[0] == "--enter-delivery-fixture") { var report=EnterDeliveryFixture.Run(args[1]); Console.WriteLine(JsonSerializer.Serialize(report)); if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) throw new InvalidOperationException("Enter delivery regression failed"); return; }
if (args.Length == 2 && args[0] == "--dictation-fix-fixture") { var report = DictationFixFixture.Run(args[1]); Console.WriteLine(JsonSerializer.Serialize(report)); if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) throw new InvalidOperationException("Dictation fix regression failed"); return; }
if (args.Length == 2 && args[0] == "--insert-on-return-fixture")
{
    var report = InsertOnReturnFixture.Run(args[1]);
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (JsonSerializer.SerializeToElement(report).GetProperty("Failures").GetArrayLength() > 0) Environment.ExitCode = 1;
    return;
}
if (args.Length == 1 && args[0] == "--return-reader-checks") { Console.WriteLine($"{ReturnReaderChecks.Run()} return reader checks passed."); return; }
if (args.Length == 1 && args[0] == "--completed-paste-fixture") { Console.WriteLine($"{await CompletedDraftPasteChecks.RunAsync()} completed-paste checks passed."); return; }
if (args.Length == 2 && args[0] == "--overlay-fixture") { Console.WriteLine(JsonSerializer.Serialize(OverlayVisualFixture.Run(args[1]))); return; }
if (args.Length == 2 && args[0] == "--native-app-icons") { Console.WriteLine(JsonSerializer.Serialize(await NativeApplicationIconFixture.RunAsync(args[1]))); return; }
if (args.Length == 1 && args[0] == "--application-icon-fixture") { Console.WriteLine($"{await ApplicationIconChecks.RunAsync()} icon checks passed."); return; }
if (args.Length == 3 && args[0] == "--live-speech-fixture") { BoundedProcess.ContainApplication(); Console.WriteLine(JsonSerializer.Serialize(await LiveSpeechFixture.RunAsync(args[1], args[2]))); return; }
if (args.Length == 2 && args[0] == "--live-draft-fixture") { Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(LiveDictationFixture.Run(args[1]))); return; }
if (args.Length == 1 && args[0] == "--insertion-fixture") { Console.WriteLine($"{await InsertionChecks.RunAsync()} insertion checks passed."); return; }
if (args.Length == 1 && args[0] == "--presentation-fixture")
{
    var report = ThemeMaterialFixture.RunPresentation();
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (!report.StartupCallbackObserved || !report.ProductionStartupSuppressed || !report.AppResourcesLoaded || report.Failures.Length > 0)
        throw new InvalidOperationException("Presentation fixture failed: " + string.Join("; ", report.Failures));
    return;
}
if (args.Length == 1 && args[0] == "--active-target-fixture") { Console.WriteLine($"{await ActiveApplicationChecks.RunAsync()} active-target checks passed."); return; }
if (args.Length == 1 && args[0] == "--theme-material-fixture")
{
    var report = ThemeMaterialFixture.RunIsolated();
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (!report.StartupCallbackObserved || !report.ProductionStartupSuppressed || report.Failures.Length > 0)
        throw new InvalidOperationException("Theme material fixture failed: " + string.Join("; ", report.Failures));
    return;
}
if (args.Length == 1 && args[0] == "--theme-startup-fixture")
{
    var report = ThemeMaterialFixture.RunStartupInterception();
    Console.WriteLine(JsonSerializer.Serialize(report));
    if (!report.StartupCallbackObserved || !report.ProductionStartupSuppressed || !report.AppResourcesLoaded || report.Failures.Length > 0)
        throw new InvalidOperationException("Theme startup fixture failed: " + string.Join("; ", report.Failures));
    return;
}
ProcessStartInfo Self(params string[] args) { var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true }; foreach (var arg in args) info.ArgumentList.Add(arg); return info; }
if (args.Length == 2 && args[0] == "--cleanup-fixture")
{
    BoundedProcess.ContainApplication();
    await CleanupIntegrationChecks.RunAsync(args[1]); return;
}
if (args.Length == 5 && args[0] == "--speech-fixture")
{
    BoundedProcess.ContainApplication();
    await ParakeetIntegrationChecks.RunAsync(args[1], args[2], args[3], args[4]); return;
}
if (args.Length == 2 && args[0] == "--speech-memory-fixture")
{
    BoundedProcess.ContainApplication();
    await ParakeetIntegrationChecks.MemoryAsync(args[1]); return;
}
if (args.Length > 0 && args[0] == "--held-file")
{
    using var held = new FileStream(args[1], FileMode.Create, FileAccess.ReadWrite, FileShare.None);
    File.WriteAllText(args[2], Environment.ProcessId.ToString()); await Task.Delay(TimeSpan.FromSeconds(60)); return;
}
if (args.Length > 0 && args[0] == "--contain-parent")
{
    BoundedProcess.ContainApplication();
    using var worker = new BoundedProcess(Self("--held-file", Path.Combine(args[1], "held.wav"), Path.Combine(args[1], "child.pid")));
    File.WriteAllText(Path.Combine(args[1], "parent.json"), JsonSerializer.Serialize(new { Child = worker.Process.Id, Inherited = BoundedProcess.InApplicationJob(worker.Process.Handle) }));
    await Task.Delay(TimeSpan.FromSeconds(60)); return;
}
if (args.Length == 2 && args[0] == "--resident-fixture")
{
    BoundedProcess.ContainApplication(); var clock = new TestClock(); var resident = new ResidentModel(clock);
    var p = new Sona.Core.Preferences { Model = "tiny", Engine = "FastCpu", Language = "fr", ModelIdleMinutes = 1 };
    var checks = new List<string>(); void Proof(bool value, string name) { if (!value) throw new Exception(name); checks.Add(name); }
    var timings = new List<double>();
    try
    {
        var load = Stopwatch.StartNew(); await resident.WarmAsync(p, CancellationToken.None); load.Stop();
        var firstPid = resident.ProcessId; Proof(firstPid != null && resident.LoadedModel == "tiny", "Selected Tiny model loads without microphone capture");
        for (var iteration = 0; iteration < 2; iteration++)
        {
            var input = await File.ReadAllBytesAsync(args[1]); var elapsed = Stopwatch.StartNew(); var result = await resident.RunAsync(input, p, CancellationToken.None); elapsed.Stop(); timings.Add(elapsed.Elapsed.TotalMilliseconds);
            Proof(result.Length > 0 && input.All(b => b == 0), "Fixture transcription returns text and clears input audio " + iteration);
            Proof(resident.ProcessId == firstPid, "Two dictations reuse the same resident worker " + iteration);
        }
        clock.Advance(59); await resident.ExpireAsync(); Proof(resident.ProcessId == firstPid, "Idle timeout retains model before deadline");
        clock.Advance(2); await resident.ExpireAsync(); Proof(resident.LoadedModel == null && resident.ProcessId == null, "Idle timeout unloads model after deadline");
        p.ModelIdleMinutes = 0; await resident.WarmAsync(p, CancellationToken.None); var retainedPid = resident.ProcessId;
        clock.Advance(3600); await resident.ExpireAsync(); Proof(resident.ProcessId == retainedPid, "Keep until quit retains model after long inactivity");
        p.Model = "small"; await resident.WarmAsync(p, CancellationToken.None);
        Proof(resident.LoadedModel == "small" && resident.ProcessId != retainedPid, "Switching models replaces the resident worker");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); var cancelledAudio = await File.ReadAllBytesAsync(args[1]);
        try { await resident.RunAsync(cancelledAudio, p, cancelled.Token); throw new Exception("Cancellation was ignored"); } catch (OperationCanceledException) { }
        Proof(cancelledAudio.All(b => b == 0), "Cancelled queued transcription clears audio without running");
        using var midRequest = new CancellationTokenSource(TimeSpan.FromMilliseconds(20)); var activeAudio = await File.ReadAllBytesAsync(args[1]);
        try { await resident.RunAsync(activeAudio, p, midRequest.Token); throw new Exception("In-flight cancellation was ignored"); } catch (OperationCanceledException) { }
        Proof(activeAudio.All(b => b == 0), "In-flight cancellation clears the audio buffer");
        Proof(resident.ProcessId == null && resident.LoadedModel == null && !resident.CleanupPending, "In-flight cancellation confirms resident worker release");
        var crashAudio = await File.ReadAllBytesAsync(args[1]); var interrupted = resident.RunAsync(crashAudio, p, CancellationToken.None);
        while (resident.LoadedModel == null && !interrupted.IsCompleted) await Task.Delay(10);
        await Task.Delay(100); var stoppedPid = resident.ProcessId;
        Proof(!interrupted.IsCompleted && stoppedPid != null, "The request is still running when its worker is stopped (use a recording of a minute or more)");
        using (var stopped = Process.GetProcessById(stoppedPid!.Value)) stopped.Kill();
        Proof((await interrupted).Length > 0 && resident.ProcessId != null && resident.ProcessId != stoppedPid && crashAudio.All(b => b == 0), "A worker that stops during a request is replaced once and the recording is recognized");
        await resident.UnloadAsync(); Proof(resident.LoadedModel == null && resident.ProcessId == null, "Explicit unload releases worker");
        if (Transcriber.CudaEngineAvailable && Transcriber.Models.Present("turbo")) { p.Model = "turbo"; p.Engine = "Auto"; await resident.WarmAsync(p, CancellationToken.None); Proof(resident.LoadedModel == "turbo", "Resident Turbo confirms real CUDA backend"); await resident.UnloadAsync(); }
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = checks.Count, Checks = checks, InitialLoadMilliseconds = load.Elapsed.TotalMilliseconds, WarmFixtureMilliseconds = timings, MicrophoneOpened = false, GlobalInputSent = false }));
    }
    finally { await resident.UnloadAsync(); }
    return;
}
if (args.Length != 0)
{
    Console.Error.WriteLine("Unknown or malformed fixture arguments. No integration checks were started.");
    Environment.ExitCode = 2;
    return;
}
var passed = new List<string>();
void Check(bool condition, string label) { if (!condition) throw new Exception(label); passed.Add(label); Console.WriteLine("PASS " + label); }
var credentialTestPath = Path.Combine(Path.GetTempPath(), "sona-credential-test-" + Guid.NewGuid().ToString("N"), "credentials.dpapi");
var fixtureVault = new ProtectedCredentials(credentialTestPath);
fixtureVault.Save(new DiscordCredentials { ClientId = "123456789", ClientSecret = "fixture-secret-only", AccessToken = "fixture-access-only", ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600 });
Check(fixtureVault.Load().ClientSecret == "fixture-secret-only" && !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(credentialTestPath)).Contains("fixture-secret-only"), "Discord fixture setup round trips through current-user Windows encryption");
var fakePipePrefix = "sona-test-discord-" + Guid.NewGuid().ToString("N") + "-";
using var fakeServerStop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
var fakeSubscriptions = new List<string>(); var fakeState = new Sona.Core.VoiceState(true, false, false); int fakeCommands = 0; int fakeVoiceWrites = 0;
using var fakePipe = new System.IO.Pipes.NamedPipeServerStream(fakePipePrefix + "0", System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
async Task<(int Opcode, JsonElement Data)> ReadFakeFrame()
{
    var header = new byte[8]; await fakePipe.ReadExactlyAsync(header, fakeServerStop.Token);
    var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4)); if (length is < 1 or > 65536) throw new IOException();
    var payload = new byte[length]; await fakePipe.ReadExactlyAsync(payload, fakeServerStop.Token); using var doc = JsonDocument.Parse(payload); return (BitConverter.ToInt32(header), doc.RootElement.Clone());
}
async Task WriteFakeFrame(int opcode, object payload)
{
    var bytes = JsonSerializer.SerializeToUtf8Bytes(payload); var header = new byte[8]; BitConverter.GetBytes(opcode).CopyTo(header, 0); BitConverter.GetBytes(bytes.Length).CopyTo(header, 4);
    await fakePipe.WriteAsync(header, fakeServerStop.Token); await fakePipe.WriteAsync(bytes, fakeServerStop.Token); await fakePipe.FlushAsync(fakeServerStop.Token);
}
var fakeServerTask = Task.Run(async () =>
{
    try
    {
        await fakePipe.WaitForConnectionAsync(fakeServerStop.Token); var handshake = await ReadFakeFrame();
        if (handshake.Opcode != 0 || handshake.Data.GetProperty("v").GetInt32() != 1) throw new IOException("Invalid fixture handshake");
        await WriteFakeFrame(1, new { evt = "READY", data = new { } });
        while (!fakeServerStop.IsCancellationRequested)
        {
            var frame = await ReadFakeFrame(); if (frame.Opcode != 1) continue;
            var command = frame.Data.GetProperty("cmd").GetString(); var nonce = frame.Data.GetProperty("nonce").GetString(); fakeCommands++;
            object data = new { };
            if (command == "SUBSCRIBE") fakeSubscriptions.Add(frame.Data.GetProperty("evt").GetString()!);
            else if (command == "GET_SELECTED_VOICE_CHANNEL") data = new { id = "fixture-channel" };
            else if (command == "GET_VOICE_SETTINGS") data = new { mute = fakeState.Muted, deaf = fakeState.Deafened };
            else if (command == "SET_VOICE_SETTINGS")
            {
                var a = frame.Data.GetProperty("args");
                fakeVoiceWrites++;
                if (a.TryGetProperty("mute", out var mute)) fakeState = fakeState with { Muted = mute.GetBoolean() };
                if (a.TryGetProperty("deaf", out var deaf)) fakeState = fakeState with { Deafened = deaf.GetBoolean() };
                data = new { mute = fakeState.Muted, deaf = fakeState.Deafened };
            }
            await WriteFakeFrame(1, new { cmd = command, nonce, data });
        }
    }
    catch (Exception ex) when (ex is OperationCanceledException or EndOfStreamException or IOException or ObjectDisposedException) { }
});
var fixtureSources = new HashSet<string> { "fixture-external-app" };
await using (var service = new ProtectionService(fixtureVault, fakePipePrefix, _ => new HashSet<string>(fixtureSources)))
{
    await service.ConnectAsync(false, fakeServerStop.Token);
    Check(service.Connected && fakeSubscriptions.SequenceEqual(new[] { "VOICE_SETTINGS_UPDATE", "VOICE_CHANNEL_SELECT" }), "Discord fixture connection authenticates and subscribes to both voice events");
    await service.PauseAsync(false, fakeServerStop.Token);
    Check(!fakeState.Muted && !fakeState.Deafened && !service.OwnsChanges, "Connecting and resuming while protection is Off never changes voice state despite an active watched source");
    await service.ConfigureAsync(new Sona.Core.Preferences { ProtectionEnabled = true, ProtectionReleaseDelayMs = 0 }, fakeServerStop.Token);
    await service.BeginOwnRecordingAsync(fakeServerStop.Token);
    Check(fakeState.Muted && fakeState.Deafened && service.OwnsChanges && fakeCommands >= 7, "Own recording preparation awaits framed Discord mute and deafen acknowledgements");
    await service.EndOwnRecordingAsync(fakeServerStop.Token);
    Check(fakeState.Muted && fakeState.Deafened, "Ending Sona recording retains protection while a watched app remains active");
    fixtureSources.Clear(); await service.EndOwnRecordingAsync(fakeServerStop.Token);
    Check(!fakeState.Muted && !fakeState.Deafened && !service.OwnsChanges, "Recording cleanup restores owned voice changes after the final source ends");
    // Deafened Discord already has the microphone off. Sona must not send a mute
    // or deafen command: Discord refuses mute while deafened, and an un-mute can
    // clear the user's own deafen choice.
    fixtureSources.Add("fixture-external-app");
    await service.ConfigureAsync(new Sona.Core.Preferences { ProtectionEnabled = true, ProtectionReleaseDelayMs = 0, SilenceIncoming = false }, fakeServerStop.Token);
    fakeState = fakeState with { Muted = false, Deafened = true };
    var writesBeforeDeafened = fakeVoiceWrites;
    await service.BeginOwnRecordingAsync(fakeServerStop.Token);
    Check(service.Status.Contains("deafened", StringComparison.OrdinalIgnoreCase) && fakeVoiceWrites == writesBeforeDeafened && fakeState.Deafened && !fakeState.Muted, "A deafened Discord protects the microphone without sending voice commands");
    await service.EndOwnRecordingAsync(fakeServerStop.Token);
    Check(fakeState.Deafened && !fakeState.Muted && fakeVoiceWrites == writesBeforeDeafened, "Leaving a deafened recording preserves the user's deafen choice");
    fixtureSources.Clear(); fakeState = fakeState with { Deafened = false };
    await service.RestoreForQuitAsync(fakeServerStop.Token);
}
fakeServerStop.Cancel(); await fakeServerTask; File.Delete(credentialTestPath); Directory.Delete(Path.GetDirectoryName(credentialTestPath)!);
Exception? shortcutFailure = null; var shortcutStarted = false; var shortcutStopped = false; var shortcutCallbacks = 0;
var shortcutTest = new Thread(() =>
{
    try
    {
        using var window = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Sona shortcut lifecycle test") { WindowStyle = 0, Width = 1, Height = 1 });
        using var hotkeys = new Hotkeys(window.Handle, _ => { shortcutCallbacks++; return false; }, () => shortcutCallbacks++, () => shortcutCallbacks++, () => shortcutCallbacks++, false);
        shortcutStarted = hotkeys.ListenerAlive;
        hotkeys.ResetBaseline(); hotkeys.Recording(false); hotkeys.Dispose(); shortcutStopped = !hotkeys.ListenerAlive;
    }
    catch (Exception ex) { shortcutFailure = ex; }
}) { IsBackground = true };
shortcutTest.SetApartmentState(ApartmentState.STA); shortcutTest.Start();
if (!shortcutTest.Join(TimeSpan.FromSeconds(6))) throw new TimeoutException("Shortcut listener lifecycle test exceeded six seconds");
if (shortcutFailure != null) throw new Exception("Native shortcut listener test failed", shortcutFailure);
Check(shortcutStarted, "Dedicated native keyboard hook and message timer initialize without a microphone");
Check(shortcutStopped && shortcutCallbacks == 0, "Shortcut reset and disposal stop the listener without starting capture or sending input");
Exception? escapeFailure = null; var escapeOwnThread = false; var escapeArmed = false; var escapeDisarmed = false; var escapeDisposed = false;
var escapeTest = new Thread(() =>
{
    try
    {
        using var guard = new EscapeGuard(() => { });
        var listener = guard.ListenerThreadId;
        escapeOwnThread = listener != 0 && listener != Environment.CurrentManagedThreadId && guard.ListenerAlive;
        guard.Arm(true); escapeArmed = guard.Hooked && guard.Armed;
        guard.Arm(false); escapeDisarmed = !guard.Hooked && !guard.Armed;
        guard.Dispose(); escapeDisposed = !guard.ListenerAlive;
    }
    catch (Exception ex) { escapeFailure = ex; }
}) { IsBackground = true };
escapeTest.SetApartmentState(ApartmentState.STA); escapeTest.Start();
if (!escapeTest.Join(TimeSpan.FromSeconds(6))) throw new TimeoutException("Escape guard lifecycle test exceeded six seconds");
if (escapeFailure != null) throw new Exception("Escape guard lifecycle test failed", escapeFailure);
Check(escapeOwnThread && escapeArmed, "Esc cancellation hook runs armed on its own listener thread");
Check(escapeDisarmed, "Esc cancellation disarms without leaving a suppressing hook");
Check(escapeDisposed, "Esc cancellation guard disposes its listener cleanly");
Exception? preparationFailure = null; bool replacementBlocked = false, cancelledBeforeCapture = false, handsFreeTestSafe = false, themeMaterialSafe = false, themeStartupIntercepted = false;
var themeMaterialFailureDetails = new List<string>();
var preparationRoot = Path.Combine(Path.GetTempPath(), "sona-preparation-test-" + Guid.NewGuid().ToString("N"));
var preparationPriorData = Environment.GetEnvironmentVariable("SONA_DATA"); Environment.SetEnvironmentVariable("SONA_DATA", preparationRoot);
var preparationThread = new Thread(() =>
{
    var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
    var application = new Sona.App.ThemeResourceTestApplication(); application.InitializeComponent();
    dispatcher.BeginInvoke(new Action(async () =>
    {
        try
        {
            themeStartupIntercepted = application.StartupCallbackObserved && application.MainWindow is null && application.Windows.Count == 0;
            if (!themeStartupIntercepted) themeMaterialFailureDetails.Add("WPF startup callback was not intercepted before production window initialization");
            themeMaterialFailureDetails.AddRange(ThemeMaterialFixture.CheckResources(application));
            themeMaterialSafe = themeMaterialFailureDetails.Count == 0;
            Sona.App.ThemeManager.Apply(Sona.Core.ThemeCatalog.DefaultId);
            var window = new Sona.App.MainWindow(new[] { "--test-ui" });
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var fake = new FakeCapture();
            window.PreparationForTests = _ => barrier.Task; window.RecorderForTests = () => new Recorder(_ => fake);
            var begin = window.BeginForTestsAsync(); window.PrepareShortcutForTests();
            replacementBlocked = window.SessionForTests == Sona.Core.SessionState.Recording;
            window.CancelForTests(); barrier.SetResult();
            cancelledBeforeCapture = !await begin && !fake.Started;
            window.PrepareShortcutForTests();
            handsFreeTestSafe = !await window.BeginShortcutForTestsAsync(false) && !fake.Started && window.SessionForTests == Sona.Core.SessionState.Ready;
        }
        catch (Exception ex) { preparationFailure = ex; }
        finally { application.Shutdown(); dispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Send); }
    }));
    System.Windows.Threading.Dispatcher.Run();
}) { IsBackground = true };
preparationThread.SetApartmentState(ApartmentState.STA); preparationThread.Start();
if (!preparationThread.Join(TimeSpan.FromSeconds(10))) throw new TimeoutException("Preparation regression exceeded its deadline");
Environment.SetEnvironmentVariable("SONA_DATA", preparationPriorData);
if (preparationFailure != null) throw new Exception("Preparation regression failed", preparationFailure);
Check(replacementBlocked, "Shortcut-test preparation cannot replace a session awaiting voice protection");
Check(cancelledBeforeCapture, "Cancelling during asynchronous preparation prevents even a fake microphone from starting");
Check(handsFreeTestSafe, "Double-tap cannot start a microphone during the explicitly microphone-free insertion test");
Check(themeStartupIntercepted, "Theme resource checks intercept WPF startup before production window or service initialization");
Check(themeMaterialSafe, "All eight WPF themes create palette-derived glass materials with stable overlay surface and edge resources" + (themeMaterialFailureDetails.Count == 0 ? "" : ": " + string.Join("; ", themeMaterialFailureDetails)));
if (Directory.Exists(preparationRoot)) Directory.Delete(preparationRoot, true);
var time = new TestClock(); var capture = new FakeCapture();
using (var recorder = new Recorder(_ => capture, time))
{
    var reports = 0; recorder.UnexpectedStop += _ => reports++;
    recorder.Start(-1); capture.Disconnect(null); recorder.CheckHealth();
    Check(reports == 1, "Unexpected null-error device stop is surfaced exactly once");
}
Check(capture.Disposed, "Disconnected device is disposed");
time = new(); capture = new();
using (var recorder = new Recorder(_ => capture, time))
{
    var reports = 0; recorder.UnexpectedStop += _ => reports++; recorder.Start(-1);
    time.Advance(4); recorder.CheckHealth(); Check(reports == 0, "Transient capture delay does not fail early");
    time.Advance(2); recorder.CheckHealth(); recorder.CheckHealth(); Check(reports == 1 && recorder.Elapsed >= 6, "Stalled capture is bounded even when sample count never increases");
}
capture = new();
using (var recorder = new Recorder(_ => capture))
{
    var reports = 0; recorder.UnexpectedStop += _ => reports++; recorder.Start(-1); capture.Emit(new byte[32000]);
    try { await recorder.StopAsync(); throw new Exception("Silence was accepted"); } catch (IOException ex) when (ex.Message.Contains("silent", StringComparison.Ordinal)) { }
    Check(reports == 0 && capture.Disposed, "Intentional silent stop fails safely and releases device");
}
capture = new() { WithholdStop = true };
using (var recorder = new Recorder(_ => capture))
{
    recorder.Start(-1);
    var pcm = new byte[32000]; for (var i = 0; i < pcm.Length; i += 2) { pcm[i] = 0; pcm[i + 1] = 8; }
    capture.Emit(pcm);
    var stalled = await recorder.StopAsync();
    Check(recorder.StopTimedOut && stalled.Length > pcm.Length && capture.Disposed, "Stalled microphone stop preserves captured audio after its bounded wait");
    Array.Clear(stalled);
}
capture = new();
using (var recorder = new Recorder(_ => capture))
{
    var reports = 0; recorder.UnexpectedStop += _ => reports++; recorder.Start(-1);
    var pcm = new byte[32000]; for (var i = 0; i < pcm.Length; i += 2) { pcm[i] = 0; pcm[i + 1] = 8; }
    capture.Emit(pcm); var wav = await recorder.StopAsync(); Check(wav.Length > pcm.Length && reports == 0, "Intentional audio stop produces WAV without false disconnect"); Array.Clear(wav);
    recorder.Dispose(); recorder.Dispose(); Check(capture.Disposed, "Recorder disposal is idempotent");
}

BoundedProcess.ContainApplication();
var destination = new DraftTarget((nint)1, 10, [1, 2], 0); var sends = 0;
using (var cancelled = new CancellationTokenSource())
using (var insertion = new Insertion(() => { cancelled.Cancel(); return destination; }, () => false, _ => { sends++; return 2; }))
{
    try { await insertion.InsertAsync(destination, "test", cancelled.Token); throw new Exception("Cancelled target read was accepted"); } catch (OperationCanceledException) { }
    Check(sends == 0, "Cancellation during final target inspection sends no input");
}
using (var insertion = new Insertion(() => destination with { FocusEpoch = 1 }, () => false, _ => { sends++; return 2; }))
{
    Check(!(await insertion.InsertAsync(destination, "test")).Inserted && sends == 0, "Changed focus epoch refuses all input");
    Check(!(await insertion.InsertAsync(destination, "test\nsubmit")).Inserted && sends == 0, "Line break payload never reaches input sink");
}
var root = Path.Combine(Path.GetTempPath(), "sona-lifetime-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("SONA_DATA", root);
var scratch = Path.Combine(Transcriber.ScratchRoot, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(scratch); File.WriteAllText(Path.Combine(scratch, "owner.marker"), Sona.Core.AppPaths.ScratchMarker);
async Task WaitFile(string path) { for (var i = 0; i < 100 && !File.Exists(path); i++) await Task.Delay(30); if (!File.Exists(path)) throw new TimeoutException(path); }
try
{
    int childId;
    using (var worker = new BoundedProcess(Self("--held-file", Path.Combine(scratch, "audio.wav"), Path.Combine(root, "worker.pid"))))
    {
        childId = worker.Process.Id; await WaitFile(Path.Combine(root, "worker.pid"));
        Check(BoundedProcess.InApplicationJob(worker.Process.Handle), "Created worker inherits containment before operation-job assignment");
    }
    bool Gone(int id) { try { using var process = Process.GetProcessById(id); return process.HasExited; } catch (ArgumentException) { return true; } }
    Check(Gone(childId), "Worker disposal confirms process termination"); await Transcriber.CleanupScratchAsync(scratch);
    Check(!Directory.Exists(scratch), "Scratch audio and recovery marker removed after worker file-lock release");
    scratch = Path.Combine(Transcriber.ScratchRoot, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(scratch); File.WriteAllText(Path.Combine(scratch, "owner.marker"), Sona.Core.AppPaths.ScratchMarker);
    var transcriber = new Transcriber();
    using (var held = new FileStream(Path.Combine(scratch, "audio.wav"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
    {
        try { await transcriber.CleanupOrRetainAsync(scratch); throw new Exception("Persistent lock was ignored"); } catch (ScratchCleanupException) { }
        Check(transcriber.CleanupPending && File.Exists(Path.Combine(scratch, "owner.marker")) && File.Exists(Path.Combine(scratch, "audio.wav")), "Persistent audio lock retains recovery marker and distinct cleanup failure");
    }
    await transcriber.RetryCleanupAsync(); Check(!transcriber.CleanupPending && !Directory.Exists(scratch), "Retained audio cleanup can be retried after lock release");
    using var parent = Process.Start(Self("--contain-parent", root))!;
    try
    {
        await WaitFile(Path.Combine(root, "parent.json")); await WaitFile(Path.Combine(root, "child.pid"));
        using var state = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "parent.json"))); childId = state.RootElement.GetProperty("Child").GetInt32();
        Check(state.RootElement.GetProperty("Inherited").GetBoolean(), "Child owned by abrupt-exit test parent is contained");
        parent.Kill(); await parent.WaitForExitAsync();
        for (var i = 0; i < 100 && !Gone(childId); i++) await Task.Delay(30);
        Check(Gone(childId), "Abrupt app termination leaves no model worker");
    }
    finally { if (!parent.HasExited) { parent.Kill(true); await parent.WaitForExitAsync(); } }
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
CleanupModelChecks.Pure(Check);
_ = ProcessElevation.IsCurrentProcessElevated();
var audioRoot = Path.Combine(Path.GetTempPath(), "sona-audio-decode-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(audioRoot);
try
{
    var stereoPath = Path.Combine(audioRoot, "stereo-44k.wav");
    using (var writer = new WaveFileWriter(stereoPath, new WaveFormat(44100, 16, 2)))
    {
        var frame = new byte[44100 * 4 / 10];
        writer.Write(frame, 0, frame.Length);
    }
    var decoded = AudioFileDecoder.DecodeTo16kMonoWav(stereoPath);
    using (var reader = new WaveFileReader(new MemoryStream(decoded, false)))
        Check(reader.WaveFormat.SampleRate == 16000 && reader.WaveFormat.Channels == 1 && reader.WaveFormat.BitsPerSample == 16,
            "AudioFileDecoder resamples stereo 44.1 kHz WAV to 16 kHz mono PCM");
    var tooLongPath = Path.Combine(audioRoot, "too-long.wav");
    using (var writer = new WaveFileWriter(tooLongPath, new WaveFormat(8000, 16, 1)))
    {
        var oneSec = new byte[16000];
        for (var s = 0; s < 301; s++) writer.Write(oneSec, 0, oneSec.Length);
    }
    var tooLongRejected = false;
    try { AudioFileDecoder.DecodeTo16kMonoWav(tooLongPath); } catch (InvalidOperationException) { tooLongRejected = true; }
    Check(tooLongRejected, "AudioFileDecoder rejects recordings exceeding 5 minutes");
}
finally { Directory.Delete(audioRoot, true); }
var brandRoot = Path.Combine(Path.GetTempPath(), "sona-brand-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(brandRoot);
try
{
    var fakeSpeech = Path.Combine(brandRoot, "whisper-server.exe"); File.WriteAllBytes(fakeSpeech, [1, 2, 3, 4]);
    var brandedSpeech = WorkerBranding.PathFor(fakeSpeech);
    Check(Path.GetFileName(brandedSpeech) == "Sona Speech Engine.exe" && File.ReadAllBytes(brandedSpeech).SequenceEqual(new byte[] { 1, 2, 3, 4 }), "Worker branding launches an identically named Sona speech engine copy");
    WorkerBranding.PathFor(fakeSpeech);
    Check(Directory.GetFiles(brandRoot).Length == 2, "Worker branding reuses an unchanged engine copy instead of duplicating it");
    File.WriteAllBytes(fakeSpeech, [9, 9, 9, 9, 9]);
    File.SetLastWriteTimeUtc(fakeSpeech, DateTime.UtcNow.AddMinutes(1));
    var refreshed = WorkerBranding.PathFor(fakeSpeech);
    Check(File.ReadAllBytes(refreshed).SequenceEqual(new byte[] { 9, 9, 9, 9, 9 }), "Worker branding refreshes its copy when the upstream engine changes");
    var fakeCleanup = Path.Combine(brandRoot, "llama-server.exe"); File.WriteAllBytes(fakeCleanup, [7, 7]);
    var cleanupWorkers = Path.Combine(brandRoot, "workers");
    var brandedCleanup = WorkerBranding.PathFor(fakeCleanup, cleanupWorkers);
    Check(Path.GetFileName(brandedCleanup) == "Sona Text Polish.exe" && Path.GetDirectoryName(brandedCleanup) == cleanupWorkers, "Cleanup worker branding stays outside the hash-verified runtime directory");
    var fakeParakeet = Path.Combine(brandRoot, "nemo-speech.exe"); File.WriteAllBytes(fakeParakeet, [3, 1, 4, 1]);
    var parakeetWorkers = Path.Combine(brandRoot, "parakeet-workers");
    var brandedParakeet = WorkerBranding.PathFor(fakeParakeet, parakeetWorkers);
    Check(Path.GetFileName(brandedParakeet) == "Sona Speech Engine.exe" && Path.GetDirectoryName(brandedParakeet) == parakeetWorkers, "Parakeet worker branding maps nemo-speech.exe outside the verified runtime directory");
    File.WriteAllBytes(brandedParakeet, [9, 9, 9, 9]);
    File.SetLastWriteTimeUtc(brandedParakeet, DateTime.UtcNow.AddMinutes(5));
    var rebrandedParakeet = WorkerBranding.PathFor(fakeParakeet, parakeetWorkers);
    Check(File.ReadAllBytes(rebrandedParakeet).SequenceEqual(new byte[] { 3, 1, 4, 1 }), "Worker branding detects same-length tampered copy via SHA-256 and refreshes it");
    var unknown = Path.Combine(brandRoot, "mystery-worker.exe"); File.WriteAllBytes(unknown, [5]);
    Check(WorkerBranding.PathFor(unknown) == unknown, "Unknown worker names keep their upstream path");
    var staleRoot = Path.Combine(brandRoot, "localappdata");
    var staleExe = Path.Combine(staleRoot, "Programs", "Sona", "0.5.0-deadbeef", "Sona.exe");
    Check(Startup.Owned($"\"{staleExe}\" --start-hidden", "Sona", staleRoot), "Startup allows reclaiming stale pruned Sona installation paths");
    Check(!Startup.Owned("\"C:\\Temp\\OtherApp.exe\" --start-hidden", "Sona", staleRoot), "Startup refuses unrelated non-Sona startup entries");
    var fakeWhisperDir = Path.Combine(brandRoot, "whisper-fake"); Directory.CreateDirectory(fakeWhisperDir);
    File.WriteAllBytes(Path.Combine(fakeWhisperDir, "whisper-server.exe"), [1, 2]);
    Check(!await WhisperAssets.VerifyAtAsync(fakeWhisperDir, false), "Whisper integrity verification rejects incomplete or unpinned runtime directories");
    if (Transcriber.CpuEngineAvailable)
        Check(await WhisperAssets.VerifyAsync(false), "Installed Whisper CPU engine passes full SHA-256 verification");
    if (Transcriber.CudaEngineAvailable)
        Check(await WhisperAssets.VerifyAsync(true), "Installed Whisper CUDA engine passes full SHA-256 verification");
}
finally { Directory.Delete(brandRoot, true); }
Console.WriteLine(JsonSerializer.Serialize(new { Passed = passed.Count, Checks = passed, MicrophoneOpened = false, GlobalInputSent = false }));

sealed class TestClock : TimeProvider
{
    private long now;
    public override long TimestampFrequency => 1000;
    public override long GetTimestamp() => now;
    public void Advance(int seconds) => now += seconds * 1000;
}
sealed class FakeCapture : IWaveIn
{
    public WaveFormat WaveFormat { get; set; } = new(16000, 16, 1);
    public bool WithholdStop { get; set; }
    public event EventHandler<WaveInEventArgs>? DataAvailable;
    public event EventHandler<StoppedEventArgs>? RecordingStopped;
    public bool Disposed { get; private set; }
    public bool Started { get; private set; }
    public void StartRecording() { Started = true; }
    public void StopRecording() { if (!WithholdStop) RecordingStopped?.Invoke(this, new StoppedEventArgs()); }
    public void Emit(byte[] pcm) => DataAvailable?.Invoke(this, new WaveInEventArgs(pcm, pcm.Length));
    public void Disconnect(Exception? cause) => RecordingStopped?.Invoke(this, new StoppedEventArgs(cause));
    public void Dispose() => Disposed = true;
}
