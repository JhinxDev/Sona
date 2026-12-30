using System.Text.Json;
using Sona.Core;

internal static class DictationFixChecks
{
    // Discord applies a voice change when it arrives, but answers later.
    private sealed class SlowVoice : IVoiceProtectionTransport
    {
        public VoiceState State { get; private set; } = new(true, false, false);
        public TaskCompletionSource Reply { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Sent { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>Which change waits for Reply: "mute", "deaf" or none.</summary>
        public string Hold { get; set; } = "";
        /// <summary>Which change never gets an answer, like a command that reaches its time limit.</summary>
        public string Silent { get; set; } = "";
        public Task<VoiceState> ReadAsync(CancellationToken cancellation) => Task.FromResult(State);
        public Task<bool> SetMuteAsync(bool muted, CancellationToken cancellation) => SetAsync("mute", muted, State with { Muted = muted }, cancellation);
        public Task<bool> SetDeafenAsync(bool deafened, CancellationToken cancellation) => SetAsync("deaf", deafened, State with { Deafened = deafened }, cancellation);
        private async Task<bool> SetAsync(string kind, bool on, VoiceState next, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            State = next;
            if (on && Silent == kind) { Sent.TrySetResult(); throw new TaskCanceledException("Discord did not answer."); }
            if (on && Hold == kind) { Sent.TrySetResult(); await Reply.Task.WaitAsync(cancellation); }
            return true;
        }
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        foreach (var held in new[] { "mute", "deaf" })
        {
            var voice = new SlowVoice { Hold = held };
            var protection = new MicProtection(voice); await protection.ConfigureAsync(true, 0, default);
            using var escape = new CancellationTokenSource();
            var acquiring = protection.SetSourcesAsync(["sona-own-recording"], escape.Token);
            await voice.Sent.Task.WaitAsync(TimeSpan.FromSeconds(2));
            escape.Cancel(); voice.Reply.SetResult();
            var cancelled = false;
            try { await acquiring.WaitAsync(TimeSpan.FromSeconds(2)); } catch (OperationCanceledException) { cancelled = true; }
            check(cancelled && protection.OwnsChanges, $"Esc while Discord has not answered the {held} command still ends the start and keeps the change owned");
            await protection.SetSourcesAsync([], default);
            check(!voice.State.Muted && !voice.State.Deafened && !protection.OwnsChanges, $"A {held} change cancelled with Esc is taken back afterwards");

            voice = new SlowVoice { Silent = held };
            protection = new(voice); await protection.ConfigureAsync(true, 0, default);
            var timedOut = false;
            try { await protection.SetSourcesAsync(["sona-own-recording"], default); } catch (OperationCanceledException) { timedOut = true; }
            check(timedOut && protection.OwnsChanges, $"A {held} command without an answer stays owned");
            await protection.SetSourcesAsync([], default);
            check(!voice.State.Muted && !voice.State.Deafened && !protection.OwnsChanges, $"A {held} change without an answer is taken back afterwards");
        }

        string[] plugged = ["Webcam", "Yeti Stereo Microphone", "Headset"];
        check(MicrophoneChoice.Find(plugged, "Yeti Stereo Microphone", 1) == 1, "A connected microphone is found at its position");
        check(MicrophoneChoice.Find(["Yeti Stereo Microphone", "Headset"], "Yeti Stereo Microphone", 1) == 0, "Unplugging another microphone does not change the choice");
        check(MicrophoneChoice.Find(["Webcam", "Headset"], "Yeti Stereo Microphone", 1) == -1, "A missing microphone is not replaced by the one at its old position");
        const string full = "Microphone (Logitech PRO X Wireless Gaming Headset)";
        check(MicrophoneChoice.Find([full[..31], "Webcam"], full, 1) == 0 && MicrophoneChoice.Find([full[..31]], full[..31], -1) == 0, "A name cut to 31 characters still matches");
        string[] twins = ["USB Microphone", "Webcam", "USB Microphone"];
        check(MicrophoneChoice.Find(twins, "USB Microphone", 2) == 2 && MicrophoneChoice.Find(twins, "USB Microphone", 0) == 0 && MicrophoneChoice.Find(twins, "USB Microphone", 1) == 0,
            "Two devices with one name are told apart by the chosen position, else the first one is used");
        check(MicrophoneChoice.Labels(twins).SequenceEqual(["USB Microphone", "Webcam", "USB Microphone (2)"]), "Equal names get a number in the list");

        var path = Path.Combine(Path.GetTempPath(), "sona-microphone-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var saved = new Preferences { Device = 1, DeviceName = "Yeti Stereo Microphone" }; saved.Save(path);
            var loaded = Preferences.Load(path);
            check(loaded is { Device: 1, DeviceName: "Yeti Stereo Microphone" } && loaded.Clone().DeviceName == loaded.DeviceName, "The microphone name is saved, loaded and copied");
            check(!loaded.GeneralSettingsEqual(new Preferences { Device = 1 }), "Another microphone name counts as a changed setting");
            File.WriteAllText(path, "{\"Device\":2,\"DeviceName\":null}");
            check(Preferences.Load(path) is { Device: 2, DeviceName: "" }, "An older position-only setting stays readable for its one migration");
            using var same = JsonDocument.Parse("{\"device\":1,\"theme\":\"charcoal\"}");
            using var other = JsonDocument.Parse("{\"device\":0}");
            using var standard = JsonDocument.Parse("{\"device\":-1}");
            check(AgentSettings.Apply(saved, same.RootElement) is { Device: 1, DeviceName: "Yeti Stereo Microphone" }, "An agent patch that repeats the reported device keeps the saved name");
            check(AgentSettings.Apply(saved, other.RootElement) is { Device: 0, DeviceName: "" } && AgentSettings.Apply(saved, standard.RootElement) is { Device: -1, DeviceName: "" },
                "An agent patch that chooses another device drops the old name");
        }
        finally { File.Delete(path); }
    }
}
