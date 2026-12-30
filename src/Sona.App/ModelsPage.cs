using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Sona.Core;
using Sona.App.Audio;
namespace Sona.App;

public partial class MainWindow
{
    private readonly ModelStore modelStore = Transcriber.Models;
    private CancellationTokenSource? modelDownloadCancellation;
    private Task modelDownloadOperation = Task.CompletedTask;
    private string? downloadingModel;
    private int downloadPercent;
    private string downloadOutcome = "idle";
    private bool preferencesApplying;
    private bool SettingsBusy => !preferencesLoad.CanSave || processing || recorder != null || shutdownPending || preferencesApplying || speechWarming || cleanupWarming || preparing || session?.State == SessionState.Recording;
    // A cleanup download stops only work on the cleanup files, not dictation or settings.
    private bool CleanupBusy => SettingsBusy || cleanupInstalling;
    private bool ModelActionsAllowed => !SettingsBusy && downloadingModel == null;
    // Cards are built while busy too, for instance when a download ends during a dictation.
    private void RefreshModelActions()
    {
        foreach (var button in modelActions) button.IsEnabled = ModelActionsAllowed;
    }
    private readonly List<Button> modelActions = new();
    private readonly Dictionary<string, TextBlock> modelStateLabels = new();
    private string? viewedModelFamily;
    private static readonly Geometry ModelWaveGeometry = FreezeGeometry("M2,9 L2,15 M7.5,5 L7.5,19 M13,2 L13,22 M18.5,6 L18.5,18 M24,10 L24,14");
    private static Geometry FreezeGeometry(string data) { var geometry = Geometry.Parse(data); geometry.Freeze(); return geometry; }

    private void RefreshModelCards()
    {
        overlay.UpdateModel(ModelCatalog.Get(Transcriber.SelectedModel(preferences)).Name);
        RefreshResidentStatusIfReady();
        ModelCards.Children.Clear(); modelStateLabels.Clear(); modelActions.Clear();
        var selectedModel = ModelCatalog.Get(Transcriber.SelectedModel(preferences));
        var activeFamily = ModelFamily(selectedModel);
        viewedModelFamily ??= activeFamily;
        SelectedModelSummary.Text = "Selected for next dictation: " + selectedModel.Name;
        ModelFamilies.Children.Clear();
        foreach (var family in new[] { "Whisper", "Parakeet", "Qwen3-ASR" })
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            if (family == activeFamily)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Success"); label.Children.Add(dot);
            }
            label.Children.Add(ModelText(family, 13, false));
            var button = new Button { Content = label, Margin = new Thickness(0, 0, 10, 0), Padding = new Thickness(14, 9, 14, 9), BorderThickness = new Thickness(family == viewedModelFamily ? 2 : 1), ToolTip = family == activeFamily ? "Contains your selected model" : "Browse " + family + " models" };
            button.SetResourceReference(Button.BorderBrushProperty, family == viewedModelFamily ? "Accent" : "Line");
            AutomationProperties.SetAutomationId(button, "ModelFamily-" + family);
            AutomationProperties.SetName(button, family + (family == activeFamily ? ", contains selected model" : " models"));
            button.Click += (_, _) => { viewedModelFamily = family; RefreshModelCards(); ModelsScroll.ScrollToTop(); };
            ModelFamilies.Children.Add(button);
        }
        foreach (var model in ModelCatalog.All.Where(x => ModelFamily(x) == viewedModelFamily))
        {
            var installed = modelStore.Present(model.Id);
            var active = Transcriber.SelectedModel(preferences) == model.Id;
            var loaded = transcriber.LoadedModel == model.Id;
            var downloading = downloadingModel == model.Id;
            var row = new Grid { Margin = new Thickness(16), UseLayoutRounding = true };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // Original speech waveform badge; provider identity stays in the text.
            var mark = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ToolTip = model.Provider + " speech model. Original Sona waveform; not an official provider logo." };
            mark.SetResourceReference(Border.BackgroundProperty, "Inset"); mark.SetResourceReference(Border.BorderBrushProperty, "Line");
            var waveform = new System.Windows.Shapes.Path
            {
                Width = 24, Height = 24, Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Data = ModelWaveGeometry,
                StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            waveform.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Ink"); mark.Child = waveform;
            AutomationProperties.SetName(mark, model.Provider + " speech model provider"); row.Children.Add(mark);

            var identity = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; Grid.SetColumn(identity, 1); row.Children.Add(identity);
            var nameLine = new WrapPanel { Orientation = Orientation.Horizontal };
            var name = ModelText(model.Name, 13, false); name.FontWeight = FontWeights.SemiBold; name.Margin = new Thickness(0, 0, 8, 0); nameLine.Children.Add(name);
            if (active)
            {
                var badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
                badge.SetResourceReference(Border.BackgroundProperty, "Panel"); badge.SetResourceReference(Border.BorderBrushProperty, "Success");
                var badgeText = ModelText("Active", 12, false); badgeText.SetResourceReference(TextBlock.ForegroundProperty, "Success");
                var badgeContent = new StackPanel { Orientation = Orientation.Horizontal }; var dot = new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) }; dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Success"); badgeContent.Children.Add(dot); badgeContent.Children.Add(badgeText); badge.Child = badgeContent;
                AutomationProperties.SetAutomationId(badgeText, "ModelActive-" + model.Id); AutomationProperties.SetName(badgeText, model.Name + ", active for the next dictation"); nameLine.Children.Add(badge);
            }
            identity.Children.Add(nameLine);
            var metadata = ModelText($"{model.Provider} · {model.Languages} · {(ModelCatalog.NeedsCuda(model.Id) ? "CUDA required" : model.IsTranscribeCpp ? "GPU recommended · CPU/Vulkan" : "CPU / CUDA")}", 12, true); metadata.Margin = new Thickness(0, 4, 0, 0); identity.Children.Add(metadata);
            var state = ModelText(ModelState(model, installed, active, loaded, downloading), 12, true); state.Margin = new Thickness(0, 3, 0, 0); identity.Children.Add(state); modelStateLabels[model.Id] = state;
            var details = new Expander { Header = "Details & measurements", Margin = new Thickness(0, 5, 0, 0) };
            var detailText = ModelText($"{model.Description}\n{model.ParametersMillions}M parameters · {model.Runtime} local runtime · {model.License}\n{model.Measurements}", 12, true); detailText.Margin = new Thickness(0, 6, 0, 0); details.Content = detailText;
            AutomationProperties.SetName(details, model.Name + " details and measured benchmarks"); identity.Children.Add(details);

            var action = new Button { Content = downloading ? "Downloading" : installed ? active ? "Verify" : "Use model" : "Download", Tag = model.Id, IsEnabled = ModelActionsAllowed, Padding = new Thickness(9, 7, 9, 7), MinHeight = 32, VerticalAlignment = VerticalAlignment.Top, FontSize = 12 };
            action.SetResourceReference(Button.BackgroundProperty, "Inset"); action.SetResourceReference(Button.ForegroundProperty, "Ink"); action.SetResourceReference(Button.BorderBrushProperty, "Line");
            AutomationProperties.SetAutomationId(action, "ModelAction-" + model.Id); AutomationProperties.SetName(action, (installed ? active ? "Verify active " : "Verify and use " : "Download ") + model.Name); modelActions.Add(action); action.Click += ModelAction_Click; Grid.SetColumn(action, 1); Grid.SetRow(action, 1); action.HorizontalAlignment = HorizontalAlignment.Left; action.Margin = new Thickness(0, 12, 0, 0); row.Children.Add(action);
            var shell = new ModelRowBorder { Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = row };
            shell.SetResourceReference(Border.BorderBrushProperty, "Line"); shell.SetResourceReference(Border.BackgroundProperty, "Panel");
            AutomationProperties.SetAutomationId(shell, "ModelRow-" + model.Id);
            AutomationProperties.SetName(shell, model.Name + ", " + (active ? "active for next use, " : "") + (loaded ? "loaded in memory, " : "not loaded in memory, ") + (installed ? "installed" : "not installed")); ModelCards.Children.Add(shell);
        }
        RefreshOnboarding();
    }

    // As many equal columns as fit, so the cards always fill the row.
    private void ModelCards_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || e.NewSize.Width <= 0) return;
        ModelCards.ItemWidth = Math.Floor(e.NewSize.Width / Math.Max(1, Math.Floor(e.NewSize.Width / 312)));
    }

    // Sona's own messages name the reason. A network error is only a code to most people.
    private static string DownloadProblem(Exception error) => error is System.Net.Http.HttpRequestException
        ? "The server could not be reached. Check the internet connection and try again." : error.Message;

    private static string ModelFamily(LocalModel model) => model.IsTranscribeCpp ? "Qwen3-ASR" : model.IsParakeet ? "Parakeet" : "Whisper";

    private static string ModelState(LocalModel model, bool installed, bool active, bool loaded, bool downloading) => downloading
        ? $"Downloading {model.SizeLabel}"
        : $"{(installed ? "Installed" : "Download")} · {model.SizeLabel}" + (loaded ? " · Loaded in memory" : active ? " · Selected for next use; not loaded" : "");

    private static TextBlock ModelText(string text, double size, bool muted)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Muted" : "Ink"); return block;
    }

    // Border normally has no UI Automation peer, so each visual row needs one.
    private sealed class ModelRowBorder : Border
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new ModelRowPeer(this);
    }
    private sealed class ModelRowPeer(ModelRowBorder owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => "ModelRow";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
    }

    private async void ModelAction_Click(object sender, RoutedEventArgs e)
    {
        var id = (string)((Button)sender).Tag;
        if (SettingsBusy || downloadingModel != null) { ModelResult.Text = "Finish the current operation before changing models."; return; }
        if (modelStore.Present(id))
        {
            modelDownloadOperation = VerifyAndUseModelAsync(id); await modelDownloadOperation; return;
        }
        modelDownloadOperation = DownloadModelAsync(id); await modelDownloadOperation;
    }

    private async Task VerifyAndUseModelAsync(string id)
    {
        preferencesApplying = true; RefreshModelCards(); RefreshSettingsActions();
        var saved = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(modelLifetime.Token); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            ModelResult.Text = "Verifying " + ModelCatalog.Get(id).Name + "…";
            if (!await modelStore.VerifyAsync(id, deadline.Token)) { ModelResult.Text = "Integrity check failed; the existing file was preserved."; return; }
            if (shutdownPending) return;
            if (ModelCatalog.NeedsCuda(id) && (!Transcriber.CudaEngineAvailable || preferences.Engine == "FastCpu")) { ModelResult.Text = "This model requires CUDA. Choose GPU when installed and save the engine first."; return; }
            await PrepareModelRuntimeAsync(id, deadline.Token);
            using var patch = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { model = id }));
            var candidate = AgentSettings.Apply(preferences, patch.RootElement); candidate.Save(preferencesPath);
            preferences.Model = id; saved = true;
            ModelResult.Text = "Verified and active for the next dictation. Preparing the model…";
            await transcriber.ReconcileAsync(preferences, deadline.Token);
            ModelResult.Text = transcriber.LoadedModel == id ? "Verified and active. The model is loaded in memory." : "Verified and active for the next dictation. The model is not loaded in memory.";
        }
        catch (OperationCanceledException) { ModelResult.Text = saved ? "The model is active for next use, but preparation reached its time limit. Try Verify again." : "Model verification reached its time limit. The selected model was preserved."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Net.Http.HttpRequestException)
        { ModelResult.Text = saved ? "The model is active for next use, but could not be loaded. Check the local engine and try Verify again." : "The model could not be verified or selected. Existing files were preserved."; }
        finally { preferencesApplying = false; RefreshModelCards(); RefreshResidentStatus(); RefreshSettingsActions(); }
    }

    private async Task DownloadModelAsync(string id)
    {
        if (SettingsBusy) { ModelResult.Text = "Finish the current operation before downloading a model."; return; }
        if (downloadingModel != null) throw new IOException("Another model download is running.");
        downloadingModel = id; downloadPercent = 0; downloadOutcome = "downloading"; modelDownloadCancellation?.Dispose(); modelDownloadCancellation = new(); RefreshModelCards(); RefreshSettingsActions();
        var model = ModelCatalog.Get(id);
        var progress = new Progress<long>(bytes =>
        {
            if (downloadingModel != id) return;
            downloadPercent = (int)Math.Clamp(bytes * 100 / model.Bytes, 0, 100);
            ModelResult.Text = $"Downloading {model.Name}: {downloadPercent}%";
            if (modelStateLabels.TryGetValue(id, out var label)) label.Text = $"Downloading · {downloadPercent}% of {model.SizeLabel}";
        });
        try { await modelStore.RetryCleanupAsync(); await ParakeetAssets.RetryCleanupAsync(); await TranscribeAssets.RetryCleanupAsync(); await modelStore.InstallAsync(id, progress, modelDownloadCancellation.Token); await PrepareModelRuntimeAsync(id, modelDownloadCancellation.Token); downloadOutcome = "verified"; downloadPercent = 100; ModelResult.Text = "Download verified. Choose Use model to make it active."; }
        catch (OperationCanceledException) { downloadOutcome = "cancelled"; ModelResult.Text = "Download cancelled. Partial data was removed."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException) { downloadOutcome = modelStore.CleanupPending || ParakeetAssets.CleanupPending || TranscribeAssets.CleanupPending ? "cleanup-pending" : "failed"; ModelResult.Text = "The download did not finish. " + DownloadProblem(ex); }
        finally { downloadingModel = null; RefreshModelCards(); RefreshSettingsActions(); }
    }
    private async Task PrepareModelRuntimeAsync(string id, CancellationToken token)
    {
        var model = ModelCatalog.Get(id);
        if (model.IsParakeet)
        {
            var cuda = Transcriber.PreferParakeetCuda(preferences);
            var progress = new Progress<int>(percent => { downloadPercent = percent; ModelResult.Text = $"Setting up Parakeet {(cuda ? "GPU" : "CPU")} runtime: {percent}%"; });
            await ParakeetAssets.RetryCleanupAsync(); await ParakeetAssets.InstallAsync(cuda, progress, token);
        }
        else if (model.IsTranscribeCpp)
        {
            var cuda = Transcriber.PreferTranscribeCuda(preferences);
            var progress = new Progress<int>(percent => { downloadPercent = percent; ModelResult.Text = $"Setting up Qwen3-ASR {(cuda ? "GPU" : "CPU")} runtime: {percent}%"; });
            await TranscribeAssets.RetryCleanupAsync(); await TranscribeAssets.InstallAsync(cuda, progress, token);
        }
    }
    private async void CancelDownload_Click(object sender, RoutedEventArgs e)
    {
        if (downloadingModel != null) { modelDownloadCancellation?.Cancel(); return; }
        if (SettingsBusy) return;
        preferencesApplying = true;
        RefreshSettingsActions();
        try { await modelStore.RetryCleanupAsync(); await ParakeetAssets.RetryCleanupAsync(); await TranscribeAssets.RetryCleanupAsync(); ModelResult.Text = "Partial download cleanup completed."; }
        catch (IOException) { ModelResult.Text = "A partial download is still locked. Try Cancel / retry download again shortly."; }
        finally { preferencesApplying = false; RefreshSettingsActions(); }
    }
}
