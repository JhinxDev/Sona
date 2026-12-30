using System.Text.Json;
using System.Windows.Controls;
using Sona.Core;
using Sona.App.Audio;
using Sona.App.Windows;
namespace Sona.App;

public partial class MainWindow
{
    private AgentServer? agentServer;
    private Task<AgentReply> HandleAgentAsync(AgentRequest request, CancellationToken cancellation) => Dispatcher.InvokeAsync(() => HandleAgentOnUiAsync(request, cancellation), System.Windows.Threading.DispatcherPriority.Normal, cancellation).Task.Unwrap();
    private async Task<AgentReply> HandleAgentOnUiAsync(AgentRequest request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (shutdownPending) return new(false, Error: "Sona is shutting down.");
        switch (request.Method)
        {
            case "status": return new(true, new { version = AppVersion.Number, buildId = AppVersion.BuildId, elevated = Windows.ProcessElevation.IsCurrentProcessElevated(), preferencesLoad = preferencesLoad.Status.ToString(), unsavedSettings = HasUnsavedSettings, historyPaused = preferences.HistoryPaused, recordingDisplay = preferences.RecordingDisplay, destinationCapture = lastDestinationCapture, lastDelivery, lastRetainedDelivery, liveTranscription = preferences.LiveTranscription, waitingForReturn = waitingDraft != null, state = recorder != null ? "recording" : processing || preparing || preferencesApplying || speechWarming || cleanupWarming || cleanupInstalling || waitingDraft != null ? "busy" : "idle", model = Transcriber.SelectedModel(preferences), loadedModel = transcriber.LoadedModel, residentProcessId = transcriber.ResidentProcessId, residentCleanupPending = transcriber.ResidentCleanupPending, speechLastLoadSeconds = transcriber.LastLoadSeconds, downloadingModel, downloadPercent, downloadOutcome, apiVersion = 1, cleanupModel = CleanupModelCatalog.Resolve(preferences.CleanupModel).Id, loadedCleanupModel = cleanupModel.LoadedModelId, cleanupBackend = cleanupModel.LoadedBackend, cleanupProcessId = cleanupModel.ProcessId, cleanupLastLoadSeconds = cleanupModel.LastLoadSeconds, cleanupInstalling, cleanupPercent, cleanupOutcome, microphoneControl = false });
            case "settings.get": return new(true, AgentSettings.View(WithCurrentMicrophone()));
            case "settings.patch":
                if (SettingsBusy) return new(false, Error: "Finish the current dictation before changing settings.");
                if (HasUnsavedSettings) return new(false, Error: "Sona has unsaved settings. Save or revert the Settings and Discord protection edits before applying an agent patch.");
                var baseline = WithCurrentMicrophone();
                var next = AgentSettings.Apply(baseline, request.Parameters);
                // With the saved microphone unplugged, another device may be at its old position, so asking for that position is a choice.
                if (request.Parameters.TryGetProperty("device", out _) && ResolveMicrophone(baseline.DeviceName, baseline.Device).Missing != null) next.DeviceName = "";
                // Only a new choice must be connected. A kept choice may be unplugged right now.
                if (next.Device != baseline.Device || next.DeviceName != baseline.DeviceName)
                {
                    var names = next.Device < 0 ? [] : ListedMicrophones() ?? [];
                    if (next.Device >= names.Count) return new(false, Error: "Requested microphone is not available.");
                    next.DeviceName = next.Device < 0 ? "" : names[next.Device];
                }
                if (!transcriber.AvailableFor(next)) return new(false, Error: "Install a compatible model and engine first.");
                cancellation.ThrowIfCancellationRequested();
                preferencesApplying = true;
                RefreshSettingsActions();
                try
                {
                    if (protection != null) await protection.ConfigureAsync(next, cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    // Protection configuration can await I/O while the form remains editable.
                    // Recheck before persistence or any form refresh can discard those edits.
                    if (HasUnsavedSettings)
                    {
                        await ConfigureProtectionAsync();
                        return new(false, Error: "Sona has unsaved settings. Save or revert the Settings and Discord protection edits before applying an agent patch.");
                    }
                    next.Save(preferencesPath);
                }
                catch { await ConfigureProtectionAsync(); throw; }
                finally { preferencesApplying = false; RefreshSettingsActions(); }
                preferences.Language = next.Language; preferences.Engine = next.Engine; preferences.Model = next.Model; preferences.ShortcutMode = next.ShortcutMode;
                preferences.Style = next.Style; preferences.CleanupEnabled = next.CleanupEnabled; preferences.CleanupMode = next.CleanupMode; preferences.CleanupTone = next.CleanupTone; preferences.CleanupEngine = next.CleanupEngine; preferences.CleanupIdleMinutes = next.CleanupIdleMinutes; preferences.CleanupModel = next.CleanupModel; preferences.CleanupInstructions = next.CleanupInstructions; RefreshCleanupChoices(); preferences.Device = next.Device; preferences.DeviceName = next.DeviceName; preferences.SoundEffects = next.SoundEffects; preferences.PasteCompletedDraft = next.PasteCompletedDraft; preferences.EnterToSend = next.EnterToSend; Volatile.Write(ref enterToSendEnabled, next.EnterToSend ? 1 : 0); preferences.LiveTranscription = next.LiveTranscription; preferences.AutoInsert = next.AutoInsert; preferences.InsertOnReturn = next.InsertOnReturn; preferences.CopyToClipboard = next.CopyToClipboard; preferences.CopyOnInsertionFailure = next.CopyOnInsertionFailure; preferences.CloseToTray = next.CloseToTray;
                preferences.Theme = next.Theme; preferences.RecordingDisplay = next.RecordingDisplay; preferences.ModelIdleMinutes = next.ModelIdleMinutes;
                ThemeManager.Apply(preferences.Theme); ThemeChoice.SelectedItem = ThemeCatalog.Resolve(preferences.Theme); overlay.SetDisplay(preferences.RecordingDisplay); SetRecordingDisplayChecks(preferences.RecordingDisplay);
                SetIdleChoice(preferences.ModelIdleMinutes);
                preferences.ProtectionEnabled = next.ProtectionEnabled; preferences.SilenceIncoming = next.SilenceIncoming; preferences.ProtectionReleaseDelayMs = next.ProtectionReleaseDelayMs; preferences.WatchedApps = next.WatchedApps;
                preferences.ProtectionShortcut = next.ProtectionShortcut; ProtectionShortcutInput.Text = preferences.ProtectionShortcut; UpdateProtectionHotkey();
                ProtectionEnabled.IsChecked = preferences.ProtectionEnabled; SilenceIncoming.IsChecked = preferences.SilenceIncoming; ProtectionToggleResult.Text = ProtectionPolicySummary; WatchedApps.Text = string.Join("\n", preferences.WatchedApps); ProtectionDelay.Text = preferences.ProtectionReleaseDelayMs.ToString();
                SpeechLanguage.SelectedIndex = preferences.Language == "en" ? 1 : preferences.Language == "fr" ? 2 : 0;
                TranscriptionEngine.SelectedIndex = preferences.Engine == "FastCpu" ? 1 : 0;
                ShortcutMode.SelectedIndex = preferences.ShortcutMode == "Toggle" ? 1 : 0;
                DraftStyle.SelectedIndex = preferences.Style == "Verbatim" ? 1 : preferences.Style == "Notes" ? 2 : 0;
                SoundEffects.IsChecked = preferences.SoundEffects; PasteCompletedDraft.IsChecked = preferences.PasteCompletedDraft; EnterToSend.IsChecked = preferences.EnterToSend; LiveTranscription.IsChecked = preferences.LiveTranscription; AutoInsert.IsChecked = preferences.AutoInsert; InsertOnReturn.IsChecked = preferences.InsertOnReturn; CopyToClipboard.IsChecked = preferences.CopyToClipboard; CopyOnInsertionFailure.IsChecked = preferences.CopyOnInsertionFailure; CloseToTray.IsChecked = preferences.CloseToTray;
                Volatile.Write(ref shortcutToggleMode, preferences.ShortcutMode == "Toggle" ? 1 : 0); ResetShortcut(); RefreshDevices(); RefreshModelCards(); RefreshSettingsActions();
                modelPreparation = WarmAllSelectedAsync();
                return new(true, AgentSettings.View(WithCurrentMicrophone()));
            case "cleanup.status": return new(true, new { enabled = preferences.CleanupEnabled, available = cleanupModel.AvailableFor(preferences), backend = cleanupModel.LoadedBackend, modelVramMiB = cleanupModel.ModelVramMiB, processId = cleanupModel.ProcessId, cleanupPending = cleanupModel.CleanupPending, setupCleanupPending = CleanupAssets.CleanupPending, installing = cleanupInstalling, percent = cleanupPercent, outcome = cleanupOutcome });
            case "cleanup.install":
                if (CleanupBusy) return new(false, Error: "Finish the current operation first.");
                var cleanupModelId = request.Parameters.ValueKind == System.Text.Json.JsonValueKind.Object && request.Parameters.TryGetProperty("model", out var cm) && cm.ValueKind == System.Text.Json.JsonValueKind.String ? cm.GetString() : preferences.CleanupModel;
                cleanupInstallOperation = InstallCleanupAsync(preferences.CleanupEngine, cleanupModelId); return new(true, new { accepted = true });
            case "cleanup.cancel":
                if (cleanupInstalling) { cleanupInstallCancellation?.Cancel(); return new(true, new { cancellationRequested = true }); }
                if (SettingsBusy) return new(false, Error: "Finish the current operation first.");
                preferencesApplying = true;
                RefreshSettingsActions();
                try { await CleanupAssets.RetryCleanupAsync(); return new(true, new { cancellationRequested = false, setupCleanupPending = CleanupAssets.CleanupPending }); }
                finally { preferencesApplying = false; RefreshSettingsActions(); }
            case "cleanup.load":
                // The warm-up does nothing during a download, so say so instead of "started".
                if (CleanupBusy || downloadingModel != null) return new(false, Error: "Finish the current operation first.");
                cleanupPreparation = WarmCleanupAsync(); return new(true, new { preparation = "started" });
            case "cleanup.unload":
                if (CleanupBusy) return new(false, Error: "Finish the current operation first.");
                preferencesApplying = true;
                RefreshSettingsActions();
                try { await cleanupModel.UnloadAsync(cancellation); RefreshCleanupStatus(); return new(true, new { backend = cleanupModel.LoadedBackend }); }
                finally { preferencesApplying = false; RefreshSettingsActions(); }
            case "models.unload":
                if (SettingsBusy) return new(false, Error: "Finish the current operation first.");
                preferencesApplying = true;
                RefreshSettingsActions();
                try { await transcriber.UnloadAsync(cancellation); RefreshResidentStatus(); RefreshModelCards(); return new(true, new { loadedModel = transcriber.LoadedModel }); }
                finally { preferencesApplying = false; RefreshSettingsActions(); }
            case "models.load":
                if (SettingsBusy || downloadingModel != null) return new(false, Error: "Finish the current operation first.");
                modelPreparation = WarmAllSelectedAsync(); return new(true, new { preparation = "started" });
            case "models.list": return new(true, ModelCatalog.All.Select(m => new { m.Id, m.Name, m.Bytes, m.ParametersMillions, m.Description, m.Measurements, installed = modelStore.Present(m.Id), selected = Transcriber.SelectedModel(preferences) == m.Id, requiresCuda = ModelCatalog.NeedsCuda(m.Id) }).ToArray());
            case "models.info":
                var model = ModelCatalog.Get(ModelId(request.Parameters)); return new(true, new { model, installed = modelStore.Present(model.Id), license = model.License, revision = model.Revision });
            case "models.install":
                var installId = ModelId(request.Parameters); ModelCatalog.Get(installId);
                if (downloadingModel != null) return new(false, Error: "Another model download is running.");
                if (SettingsBusy) return new(false, Error: "Finish the current operation first.");
                cancellation.ThrowIfCancellationRequested(); modelDownloadOperation = DownloadModelAsync(installId); return new(true, new { accepted = true, model = installId });
            case "models.verify":
                var verifyId = ModelId(request.Parameters); return new(true, new { model = verifyId, verified = await modelStore.VerifyAsync(verifyId, cancellation) });
            case "models.cancel": modelDownloadCancellation?.Cancel(); return new(true, new { requested = true });
            case "protection.status": return new(true, new { enabled = preferences.ProtectionEnabled, connected = protection?.Connected ?? false, paused = protection?.Paused ?? false, ownsChanges = protection?.OwnsChanges ?? false, shortcutRegistered = protectionHotkey?.Registered ?? false, status = protection?.Status ?? "Off" });
            case "protection.pause":
            case "protection.resume":
                if (protection == null) return new(false, Error: "Protection is unavailable in UI test mode.");
                await protection.PauseAsync(request.Method == "protection.pause", cancellation); return new(true, new { paused = protection.Paused });
            default: return new(false, Error: "Unknown operation.");
        }
    }
    private static string ModelId(JsonElement parameters)
    {
        if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String) throw new ArgumentException("A model ID is required.");
        return id.GetString()!;
    }
}
