using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Sona.App.Audio;
using Sona.App.Windows;
using Sona.Core;
namespace Sona.App;

public partial class MainWindow
{
    internal Func<string, CancellationToken, Task<string>>? CleanupForTests { get; set; }
    private readonly CleanupModel cleanupModel = new();
    private Task cleanupPreparation = Task.CompletedTask;
    private Task cleanupInstallOperation = Task.CompletedTask;
    private CancellationTokenSource? cleanupInstallCancellation;
    private bool cleanupInstalling;
    private int cleanupPercent;
    private string cleanupOutcome = "idle";
    private sealed record PolishedText(string Text, bool Applied);

    private static void Choose(ComboBox choice, string tag)
    {
        var item = choice.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag);
        if (item == null) { item = new ComboBoxItem { Content = tag + " minutes", Tag = tag }; choice.Items.Add(item); }
        choice.SelectedItem = item;
    }
    private void RefreshCleanupChoices()
    {
        CleanupEnabled.IsChecked = preferences.CleanupEnabled;
        Choose(CleanupModelChoice, preferences.CleanupModel);
        Choose(CleanupModeChoice, preferences.CleanupMode);
        Choose(CleanupToneChoice, preferences.CleanupTone); Choose(CleanupEngineChoice, preferences.CleanupEngine);
        Choose(CleanupIdleChoice, preferences.CleanupIdleMinutes.ToString());
        if (CleanupInstructionsBox != null) CleanupInstructionsBox.Text = preferences.CleanupInstructions;
        RefreshCleanupModelDescription();
    }
    private void RefreshCleanupModelDescription()
    {
        if (CleanupModelDescription == null || CleanupModelChoice?.SelectedItem is not ComboBoxItem item) return;
        var model = CleanupModelCatalog.Resolve((string)item.Tag);
        CleanupModelDescription.Text = $"{model.Name} · {model.SizeLabel} · {model.License} · {model.Description} ({model.Measurements})";
    }
    private void ReadCleanupPreferences(Preferences next)
    {
        next.CleanupEnabled = CleanupEnabled.IsChecked == true;
        if (CleanupModelChoice?.SelectedItem is ComboBoxItem modelItem) next.CleanupModel = (string)modelItem.Tag;
        next.CleanupMode = (string)((ComboBoxItem)CleanupModeChoice.SelectedItem).Tag;
        next.CleanupTone = (string)((ComboBoxItem)CleanupToneChoice.SelectedItem).Tag;
        next.CleanupEngine = (string)((ComboBoxItem)CleanupEngineChoice.SelectedItem).Tag;
        next.CleanupIdleMinutes = int.Parse((string)((ComboBoxItem)CleanupIdleChoice.SelectedItem).Tag);
        next.CleanupInstructions = AppModes.CleanInstructions(CleanupInstructionsBox?.Text);
    }
    private int cleanupExpiryInFlight;
    private void InitializeCleanup()
    {
        RefreshCleanupChoices(); RefreshCleanupStatus();
        modelIdleTimer.Tick += async (_, _) =>
        {
            if (shutdownPending || SettingsBusy || Interlocked.Exchange(ref cleanupExpiryInFlight, 1) != 0) return;
            try { await cleanupModel.ExpireAsync(modelLifetime.Token); RefreshCleanupStatus(); RefreshSettingsActions(); }
            catch (OperationCanceledException) { }
            catch (IOException) { CleanupMemory.Text = "Cleanup memory is still releasing. Try Unload cleanup model."; }
            finally { Interlocked.Exchange(ref cleanupExpiryInFlight, 0); }
        };
        Closed += (_, _) => cleanupInstallCancellation?.Dispose();
    }
    private void RefreshCleanupStatus()
    {
        var resident = preferences.CleanupIdleMinutes == 0 ? " · stays loaded until you quit" : "";
        var measured = cleanupModel.LastLoadSeconds is double seconds ? $" · last load {seconds:0.0} s" : "";
        var loadedName = cleanupModel.LoadedModelId is { } id ? CleanupModelCatalog.Resolve(id).Name + " · " : "";
        CleanupMemory.Text = cleanupModel.CleanupPending ? "Cleanup memory is still releasing. Try Unload cleanup model."
            : cleanupModel.LoadedBackend == "GPU" ? $"Loaded on GPU / VRAM · {loadedName}NVIDIA CUDA · {cleanupModel.ModelVramMiB:0} MiB model weights" + measured + resident
            : cleanupModel.LoadedBackend == "CPU" ? $"Loaded on CPU / system RAM · {loadedName}" + measured.TrimStart(' ', '·') + resident
            : cleanupModel.AvailableFor(preferences) ? "Installed · not loaded in memory"
            : "Set up the selected model and backend to download the local model and runtime.";
    }
    private bool cleanupWarming;
    private Task WarmAllSelectedAsync()
    {
        var speech = WarmSelectedAsync();
        var cleanup = cleanupPreparation = WarmCleanupAsync();
        return Task.WhenAll(speech, cleanup);
    }
    private async Task WarmCleanupAsync()
    {
        if (arguments.Contains("--test-ui") || shutdownPending || cleanupWarming || preferencesApplying || processing || recorder != null || preparing || downloadingModel != null || cleanupInstalling) return;
        cleanupWarming = true;
        RefreshSettingsActions();
        try
        {
            if (preferences.CleanupEnabled && !cleanupModel.AvailableFor(preferences)) { await cleanupModel.UnloadAsync(modelLifetime.Token); CleanupResult.Text = "Set up the selected backend first. Dictation still works with basic cleanup."; return; }
            CleanupMemory.Text = preferences.CleanupEnabled ? "Preparing cleanup model…" : "Releasing cleanup memory…";
            if (preferences.Style == "Verbatim") await cleanupModel.UnloadAsync(modelLifetime.Token);
            else await cleanupModel.ReconcileAsync(preferences, modelLifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception) { CleanupResult.Text = "Cleanup model could not load. Choose CPU / RAM or check the installed GPU backend."; }
        finally { cleanupWarming = false; if (!shutdownPending) { RefreshCleanupStatus(); RefreshSettingsActions(); } }
    }
    private async Task<PolishedText> PolishAsync(string original, CancellationToken token, string? appName = null, Preferences? settings = null, string? activeInstructions = null)
    {
        token.ThrowIfCancellationRequested();
        // A per-app mode supplies a session-scoped copy; ordinary dictation uses the
        // committed preferences exactly as before.
        var active = settings ?? preferences;
        var instructions = activeInstructions ?? sessionMode?.Instructions;
        var fallback = TextPipeline.Apply(original, active);
        var snippet = active.Snippets.Any(s => s.Trigger.Trim().Equals(original.Trim().TrimEnd('.', '!', '?'), StringComparison.OrdinalIgnoreCase));
        if (!active.CleanupEnabled || active.Style == "Verbatim" || snippet) return new(fallback, false);
        if (CleanupPolicy.SkipModel(original, active, instructions)) { CleanupResult.Text = "Auto: this short sentence is already formatted. Basic cleanup was used."; return new(fallback, false); }
        if (arguments.Contains("--test-ui") && CleanupForTests != null) return new(await WithModelProgressAsync(() => CleanupForTests(original, token), ModelPurpose.Cleanup, token), true);
        if (!cleanupModel.AvailableFor(active)) { CleanupResult.Text = "Local cleanup is not ready. Basic cleanup was used."; return new(fallback, false); }
        Status.Text = "Polishing your draft"; StatusDetail.Text = "Cleaning up locally. Esc still cancels."; overlay.Update("Polishing", "Esc cancels");
        try
        {
            var result = await CleanupProcessor.RunPreparedAsync(original, active, appName ?? Insertion.AppName(target), (req, ct) => WithModelProgressAsync(() => cleanupModel.RunAsync(req, active, ct), ModelPurpose.Cleanup, ct), token, instructions);
            CleanupResult.Text = result.Outcome switch
            {
                "polished" => "Text polished locally. Use original restores the transcript.",
                "preserved" => "Cleanup suggestion skipped. Basic formatting was used; the original transcript is available.",
                "unavailable" => "Local cleanup was unavailable. Basic cleanup was used; the original transcript is retained.",
                _ => "Local model cleanup skipped for this mode."
            };
            return new(result.Text, result.Applied);
        }
        finally { RefreshCleanupStatus(); }
    }
    private async void RePolish_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsBusy) { StatusDetail.Text = "Finish the current operation before re-polishing."; return; }
        var source = !string.IsNullOrWhiteSpace(Original.Text) ? Original.Text : Draft.Text;
        if (string.IsNullOrWhiteSpace(source)) return;
        processing = true;
        cancellation?.Dispose(); cancellation = new();
        RefreshSettingsActions(); UpdateDraftButtons();
        try
        {
            var active = ReadGeneralPreferences();
            active.Normalize();
            if (!active.CleanupEnabled) { StatusDetail.Text = "Enable local text cleanup in Settings to re-polish drafts."; return; }
            if (!cleanupModel.AvailableFor(active)) { StatusDetail.Text = "Set up the selected cleanup model in Settings first."; return; }
            Status.Text = "Re-polishing draft";
            var polished = await PolishAsync(source, cancellation.Token, activeApplication?.Current?.Name ?? "Sona", active, sessionMode?.Instructions ?? "");
            rendering = true;
            Draft.Text = polished.Text;
            rendering = false;
            session?.Edit(polished.Text);
            reviewBaseline = polished.Text;
            UpdateDraftButtons();
            UpdateDraftStats();
            Status.Text = polished.Applied ? "Draft re-polished" : "Basic cleanup applied";
            StatusDetail.Text = polished.Applied
                ? $"Re-polished locally with {CleanupModelCatalog.Resolve(active.CleanupModel).Name}. Original stays preserved below."
                : "Used rule cleanup cleanly while preserving protected terms.";
        }
        catch (OperationCanceledException) { Status.Text = "Cancelled"; StatusDetail.Text = "Previous draft preserved."; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Text.Json.JsonException)
        { Status.Text = "Re-polish unavailable"; StatusDetail.Text = ex.Message; }
        finally { processing = false; RefreshSettingsActions(); UpdateDraftButtons(); }
    }
    private async void InstallCleanup_Click(object sender, RoutedEventArgs e)
    {
        if (CleanupBusy) { CleanupResult.Text = "Finish the current operation first."; return; }
        var modelId = CleanupModelChoice?.SelectedItem is ComboBoxItem item ? (string)item.Tag : preferences.CleanupModel;
        cleanupInstallOperation = InstallCleanupAsync((string)((ComboBoxItem)CleanupEngineChoice.SelectedItem).Tag, modelId); await cleanupInstallOperation;
    }
    private async Task InstallCleanupAsync(string engine, string? modelId = null)
    {
        cleanupInstalling = true; cleanupPercent = 0; cleanupOutcome = "installing";
        cleanupInstallCancellation?.Dispose(); cleanupInstallCancellation = new(); InstallCleanupButton.IsEnabled = false;
        RefreshSettingsActions();
        var model = CleanupModelCatalog.Resolve(modelId ?? preferences.CleanupModel);
        var progress = new Progress<int>(p => { cleanupPercent = p; CleanupResult.Text = $"Setting up {model.Name}: {p}%"; });
        try { await CleanupAssets.RetryCleanupAsync(); await CleanupAssets.InstallAsync(engine, model.Id, progress, cleanupInstallCancellation.Token); cleanupPercent = 100; cleanupOutcome = "installed"; CleanupResult.Text = $"{model.Name} setup verified. Save preferences to apply if changed."; }
        catch (OperationCanceledException) { cleanupOutcome = "cancelled"; CleanupResult.Text = "Setup cancelled. Existing installed assets were preserved."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException)
        { cleanupOutcome = "failed"; CleanupResult.Text = "Setup could not finish. Existing files were preserved. " + (ex is IOException ? ex.Message : "Check connection and disk space."); }
        finally { cleanupInstalling = false; InstallCleanupButton.IsEnabled = true; RefreshCleanupStatus(); RefreshSettingsActions(); }
    }
    private async void CancelCleanupSetup_Click(object sender, RoutedEventArgs e)
    {
        if (cleanupInstalling) { cleanupInstallCancellation?.Cancel(); return; }
        if (SettingsBusy) return;
        preferencesApplying = true;
        RefreshSettingsActions();
        try { await CleanupAssets.RetryCleanupAsync(); CleanupResult.Text = "Setup cleanup completed."; }
        catch (IOException) { CleanupResult.Text = "A setup file is still locked. Try again shortly."; }
        finally { preferencesApplying = false; RefreshSettingsActions(); }
    }
    private async void LoadCleanup_Click(object sender, RoutedEventArgs e)
    {
        if (CleanupBusy) return;
        if (downloadingModel != null) { CleanupResult.Text = "Finish the current operation first."; return; }
        if (!preferences.CleanupEnabled) { CleanupResult.Text = "Enable cleanup and Save preferences first."; return; }
        cleanupPreparation = WarmCleanupAsync(); await cleanupPreparation;
    }
    private async void UnloadCleanup_Click(object sender, RoutedEventArgs e)
    {
        if (CleanupBusy) return;
        preferencesApplying = true;
        RefreshSettingsActions();
        try { await cleanupModel.UnloadAsync(modelLifetime.Token); CleanupResult.Text = "Cleanup model unloaded. The next dictation will load it again."; }
        catch (Exception ex) when (ex is IOException or OperationCanceledException) { CleanupResult.Text = "Cleanup memory release needs attention. Try again shortly."; }
        finally { preferencesApplying = false; RefreshCleanupStatus(); RefreshSettingsActions(); }
    }
}
