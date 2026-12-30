namespace Sona.Core;

public sealed record VoiceState(bool InCall, bool Muted, bool Deafened);
public sealed record VoiceObservation(long Sequence, bool? Muted, bool? Deafened, bool ChannelChanged);
public interface IVoiceProtectionTransport
{
    Task<VoiceState> ReadAsync(CancellationToken cancellation);
    Task<bool> SetMuteAsync(bool muted, CancellationToken cancellation);
    Task<bool> SetDeafenAsync(bool deafened, CancellationToken cancellation);
    long ObservationVersion => 0;
    IReadOnlyList<VoiceObservation> DrainObservations() => Array.Empty<VoiceObservation>();
}

// All source changes, acknowledgements and releases are serialized. Ownership is
// granted only for successful commands and revoked when the user's state differs.
public sealed class MicProtection(IVoiceProtectionTransport transport)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<string> sources = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? delayedRelease;
    private bool paused;
    private bool closed;
    private bool ownMute;
    private bool ownDeafen;
    private bool deafen = true;
    private int delayMs = 200;
    private long muteOwnedAfter;
    private long deafenOwnedAfter;
    private bool restorationPending;
    private bool acquisitionPending;
    private long manualOverrideVersion;
    public bool OwnsChanges => ownMute || ownDeafen;
    public bool Paused => paused;
    public int SourceCount => sources.Count;
    public string Status { get; private set; } = "Ready";
    public async Task ConfigureAsync(bool silenceIncoming, int releaseDelayMs, CancellationToken cancellation)
    {
        if (releaseDelayMs is < 0 or > 5000) throw new ArgumentException("Release delay is out of range.");
        await gate.WaitAsync(cancellation);
        var previousDeafen = deafen; var previousDelay = delayMs;
        try
        {
            ApplyObservations();
            deafen = silenceIncoming; delayMs = releaseDelayMs;
            if (!deafen && ownDeafen)
            {
                if (!await transport.SetDeafenAsync(false, cancellation)) throw new IOException("Discord did not acknowledge deafen restoration.");
                ownDeafen = false;
            }
            if (deafen && !previousDeafen && sources.Count > 0 && !paused && !closed)
                await AcquireAsync(cancellation);
        }
        catch { deafen = previousDeafen; delayMs = previousDelay; throw; }
        finally { gate.Release(); }
    }
    public async Task SetSourcesAsync(IEnumerable<string> active, CancellationToken cancellation)
    {
        var snapshot = active.Take(101).ToArray();
        if (snapshot.Length > 100 || snapshot.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 300)) throw new ArgumentException("Invalid recording source set.");
        await gate.WaitAsync(cancellation);
        try
        {
            if (closed) throw new InvalidOperationException("Protection is closed.");
            var wasRecording = sources.Count > 0;
            if (sources.SetEquals(snapshot))
            {
                ApplyObservations();
                if (sources.Count == 0 && restorationPending) await ReleaseAsync(cancellation);
                else if (sources.Count > 0 && acquisitionPending && !paused) await AcquireAsync(cancellation);
                return;
            }
            sources.Clear(); sources.UnionWith(snapshot); CancelRelease();
            if (sources.Count == 0) acquisitionPending = false;
            if (paused) return;
            if (sources.Count > 0) { if (!wasRecording) await AcquireAsync(cancellation); }
            else if (OwnsChanges && delayMs > 0)
            {
                delayedRelease = new(); var timer = delayedRelease;
                _ = ReleaseAfterAsync(timer);
            }
            else await ReleaseAsync(cancellation);
        }
        finally { gate.Release(); }
    }
    public async Task PauseAsync(bool value, CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            CancelRelease(); paused = value;
            if (value) { acquisitionPending = false; await ReleaseAsync(cancellation); Status = "Paused"; }
            else if (sources.Count > 0) await AcquireAsync(cancellation);
            else Status = "Ready";
        }
        finally { gate.Release(); }
    }
    public async Task ObserveAsync(VoiceState state, CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try { if (!state.Muted) ownMute = false; if (!state.Deafened) ownDeafen = false; }
        finally { gate.Release(); }
    }
    public async Task EnsureProtectedAsync(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try { if (!paused && !closed) await AcquireAsync(cancellation); }
        finally { gate.Release(); }
    }
    public async Task<bool> ReconcileVoiceEventsAsync(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try { return ApplyObservations(); }
        finally { gate.Release(); }
    }
    private bool ApplyObservations()
    {
        var channelChanged = false;
        foreach (var observation in transport.DrainObservations())
        {
            if (observation.Muted == false && observation.Sequence > muteOwnedAfter)
            { if (ownMute) { manualOverrideVersion++; acquisitionPending = false; Status = "Manual Discord change kept"; } ownMute = false; }
            if (observation.Deafened == false && observation.Sequence > deafenOwnedAfter)
            { if (ownDeafen) { manualOverrideVersion++; acquisitionPending = false; Status = "Manual Discord change kept"; } ownDeafen = false; }
            channelChanged |= observation.ChannelChanged;
        }
        return channelChanged;
    }
    public async Task CloseAsync(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try { CancelRelease(); paused = true; sources.Clear(); await ReleaseAsync(cancellation); closed = true; Status = "Stopped"; }
        finally { gate.Release(); }
    }
    public async Task ConnectionLostAsync(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            // Discord documents restoring the controlling client's settings on
            // disconnect. Never claim a new user's mute after reconnect.
            CancelRelease(); acquisitionPending = false; ownMute = ownDeafen = false; Status = "Disconnected; check Discord voice state";
        }
        finally { gate.Release(); }
    }
    private async Task AcquireAsync(CancellationToken cancellation)
    {
        try
        {
            ApplyObservations();
            var overrideVersion = manualOverrideVersion;
            var state = await transport.ReadAsync(cancellation);
            ApplyObservations();
            if (manualOverrideVersion != overrideVersion) { acquisitionPending = false; return; }
            if (!state.InCall) { acquisitionPending = false; Status = "No Discord call"; return; }
            // A deafened Discord already has the microphone off and incoming audio
            // silenced. Discord refuses the mute command in that state and can clear
            // the user's deafen on an un-mute, so keep the user's choice untouched.
            if (state.Deafened) { acquisitionPending = false; Status = "Protecting recording (Discord deafened)"; return; }
            if (!state.Muted)
            {
                ownMute = false;
                muteOwnedAfter = transport.ObservationVersion;
                if (!await ConfirmMuteAsync(cancellation)) throw new IOException("Discord did not confirm the microphone mute. Undeafen Discord or reconnect in Settings, Discord; or turn call protection off to dictate.");
                cancellation.ThrowIfCancellationRequested();
                if (ownMute) { ApplyObservations(); if (manualOverrideVersion != overrideVersion) { acquisitionPending = false; return; } }
            }
            if (deafen && !state.Deafened)
            {
                ownDeafen = false;
                deafenOwnedAfter = transport.ObservationVersion;
                if (!await ConfirmDeafenAsync(cancellation)) throw new IOException("Discord did not confirm incoming-audio silencing. Reconnect in Settings, Discord; or turn silence incoming off to dictate.");
                cancellation.ThrowIfCancellationRequested();
                if (ownDeafen) { ApplyObservations(); if (manualOverrideVersion != overrideVersion) { acquisitionPending = false; return; } }
            }
            acquisitionPending = false; Status = "Protecting recording";
        }
        catch { acquisitionPending = true; Status = "Discord protection needs retry"; throw; }
    }
    // Discord can answer the first voice write of a session with the pre-change
    // settings. Confirm the real state, retry once exactly as a user action would,
    // and only then fail. Ownership is granted only for a state Sona actually set.
    // A change that was sent may be applied even when nobody waits for the answer,
    // so the write does not use the caller's token (Esc must not stop Sona from
    // learning what it changed), and a command whose answer never arrives stays
    // owned: the release reads the real state and restores only what is set.
    private async Task<bool> ConfirmMuteAsync(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            if (await transport.SetMuteAsync(true, CancellationToken.None)) { ownMute = true; return true; }
            var state = await transport.ReadAsync(cancellation); ApplyObservations();
            if (state.Muted) { ownMute = true; return true; }
            await Task.Delay(120, cancellation);
            if (await transport.SetMuteAsync(true, CancellationToken.None)) { ownMute = true; return true; }
            state = await transport.ReadAsync(cancellation); ApplyObservations();
            ownMute = state.Muted;
            return state.Muted;
        }
        catch (OperationCanceledException) { ownMute = true; throw; }
    }
    private async Task<bool> ConfirmDeafenAsync(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            if (await transport.SetDeafenAsync(true, CancellationToken.None)) { ownDeafen = true; return true; }
            var state = await transport.ReadAsync(cancellation); ApplyObservations();
            if (state.Deafened) { ownDeafen = true; return true; }
            await Task.Delay(120, cancellation);
            if (await transport.SetDeafenAsync(true, CancellationToken.None)) { ownDeafen = true; return true; }
            state = await transport.ReadAsync(cancellation); ApplyObservations();
            ownDeafen = state.Deafened;
            return state.Deafened;
        }
        catch (OperationCanceledException) { ownDeafen = true; throw; }
    }
    private async Task ReleaseAsync(CancellationToken cancellation)
    {
        try
        {
            ApplyObservations();
            if (!OwnsChanges) { restorationPending = false; Status = paused ? "Paused" : "Ready"; return; }
            var state = await transport.ReadAsync(cancellation);
            ApplyObservations();
            // Never un-mute while the user's own deafen is active: Discord couples
            // the two and an un-mute would clear their deafen choice. A deafen Sona
            // still owns is restored normally below.
            if (state.Deafened && !ownDeafen)
            {
                ownMute = false; ownDeafen = false;
                Status = paused ? "Paused" : "Ready"; restorationPending = false; return;
            }
            if (!state.Deafened) ownDeafen = false;
            if (!state.Muted) ownMute = false;
            if (ownDeafen)
            {
                if (!await transport.SetDeafenAsync(false, cancellation)) throw new IOException("Discord did not acknowledge deafen restoration.");
                ownDeafen = false;
                ApplyObservations();
            }
            if (ownMute)
            {
                if (!await transport.SetMuteAsync(false, cancellation)) throw new IOException("Discord did not acknowledge mute restoration.");
                ownMute = false;
            }
            Status = paused ? "Paused" : "Ready";
            restorationPending = false;
        }
        catch { restorationPending = OwnsChanges; Status = "Discord restoration needs retry"; throw; }
    }
    private async Task ReleaseAfterAsync(CancellationTokenSource timer)
    {
        try
        {
            await Task.Delay(delayMs, timer.Token); await gate.WaitAsync(timer.Token);
            try
            {
                if (ReferenceEquals(delayedRelease, timer) && sources.Count == 0 && !paused)
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await ReleaseAsync(deadline.Token);
                }
            }
            finally { gate.Release(); }
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or OperationCanceledException) { restorationPending = true; Status = "Discord restoration needs retry"; }
        finally { timer.Dispose(); }
    }
    private void CancelRelease() { var timer = delayedRelease; delayedRelease = null; if (timer != null) { try { timer.Cancel(); } catch (ObjectDisposedException) { } } }
}
