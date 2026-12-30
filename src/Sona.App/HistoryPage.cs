using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Sona.Core;
namespace Sona.App;

public partial class MainWindow
{
    private readonly List<HistoryItem> historyEntries = [];
    private Guid? historySelection;
    private bool historyStorageFailed;
    private bool savedDraftStorageFailed;
    private bool historyWritePending;
    private bool savedDraftWritePending;
    private Guid[]? pendingHistoryClear;
    private bool historyRefreshing;
    private bool suppressCurrentDraftHistory;
    private Guid? suppressedHistorySession;
    private string SavedDraftPath => Path.Combine(Path.GetDirectoryName(preferencesPath)!, "saved-drafts.json");
    private string HistoryPath => Path.Combine(Path.GetDirectoryName(preferencesPath)!, "history.json");
    private void RetainCurrentDraft()
    {
        if (preferences.HistoryPaused || suppressCurrentDraftHistory || preparedInsertionTest || string.IsNullOrWhiteSpace(Draft.Text)) return;
        if (Draft.Text.Length > DraftLimits.MaximumCharacters || Original.Text.Length > DraftLimits.MaximumCharacters)
        { HistoryResult.Text = "This draft exceeds the history text limit. Use Copy draft to keep the full text."; return; }
        var index = historyEntries.FindIndex(x => x.Id == historySelection);
        if (index >= 0)
        {
            var previous = historyEntries[index];
            var edited = previous with { Original = Original.Text, Draft = Draft.Text };
            if (edited == previous) return;
            historyEntries[index] = edited;
            if (edited.Saved) SaveEditedDrafts();
            else SaveHistory();
            RefreshHistory();
            return;
        }
        if (historyEntries.Any(x => x.Original == Original.Text && x.Draft == Draft.Text)) return;
        var retained = new DictationSession(); retained.Begin(); retained.Stop(); retained.Complete(Original.Text, Draft.Text);
        if (session?.State == SessionState.Inserted) retained.MarkInserted();
        AddHistory(retained);
    }
    private void LoadHistory()
    {
        try { historyEntries.AddRange(HistoryStore.Load(SavedDraftPath).Select(x => x with { Saved = true })); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { savedDraftStorageFailed = true; HistoryResult.Text = "Saved drafts could not be read. The existing file is preserved."; }
        try { historyEntries.AddRange(HistoryStore.Load(HistoryPath).Where(x => !historyEntries.Any(saved => saved.Id == x.Id))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { historyStorageFailed = true; HistoryResult.Text = "Saved history could not be read. The existing file was preserved."; }
        RefreshHistory();
    }
    private void AddHistory(DictationSession current, bool persist = true)
    {
        if (preferences.HistoryPaused || suppressedHistorySession == current.Id) { suppressCurrentDraftHistory = true; suppressedHistorySession = current.Id; return; }
        if (string.IsNullOrWhiteSpace(current.Draft)) return;
        suppressCurrentDraftHistory = false;
        var item = new HistoryItem(current.Id, DateTimeOffset.Now, current.Original, current.Draft, current.State == SessionState.Inserted, Generated: reviewBaseline);
        historyEntries.RemoveAll(x => x.Id == item.Id); historyEntries.Insert(0, item);
        while (historyEntries.Count(x => !x.Saved) > HistoryStore.Capacity)
            historyEntries.RemoveAt(historyEntries.FindLastIndex(x => !x.Saved));
        historySelection = item.Id;
        if (persist) SaveHistory();
        RefreshHistory();
    }
    internal Action? HistorySaveForTests { get; set; }
    private void SaveHistory()
    {
        if (preferences.HistoryPaused || !preferences.KeepHistory || historyStorageFailed) return;
        try
        {
            if (arguments.Contains("--test-ui")) HistorySaveForTests?.Invoke();
            HistoryStore.Save(HistoryPath, historyEntries.Where(x => !x.Saved));
            if (historyWritePending) HistoryResult.Text = "History is saved again.";
            historyWritePending = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a file that cannot be read or is broken stops saving. After a failed write, such as
            // a briefly locked file or a full disk, the records are written again at the next change.
            historyStorageFailed = ex is HistoryUnreadableException;
            historyWritePending = !historyStorageFailed;
            HistoryResult.Text = (historyStorageFailed ? "History is still available in this session. " : "History could not be saved and is tried again at the next change. ") + ex.Message;
        }
    }
    private void SaveEditedDrafts()
    {
        if (savedDraftStorageFailed) return;
        try
        {
            HistoryStore.Save(SavedDraftPath, historyEntries.Where(x => x.Saved));
            if (savedDraftWritePending) DraftReviewResult.Text = "Saved drafts are written again.";
            savedDraftWritePending = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            savedDraftStorageFailed = ex is HistoryUnreadableException;
            savedDraftWritePending = !savedDraftStorageFailed;
            DraftReviewResult.Text = savedDraftStorageFailed
                ? "Saved draft storage failed. Your current draft is still here; the saved file was preserved."
                : "The saved draft could not be written and is tried again at the next change. Your current draft is still here.";
        }
    }
    private void MarkHistoryInserted(bool persist = true)
    {
        if (preferences.HistoryPaused || suppressCurrentDraftHistory) return;
        var index = historyEntries.FindIndex(x => x.Id == historySelection);
        if (index < 0) return;
        historyEntries[index] = historyEntries[index] with { Inserted = true };
        if (persist)
        {
            if (historyEntries[index].Saved) SaveEditedDrafts();
            else SaveHistory();
        }
        RefreshHistory();
    }
    private HistoryFilter CurrentHistoryFilter()
    {
        var tag = (HistoryRange?.SelectedItem as ComboBoxItem)?.Tag as string;
        var range = Enum.TryParse<Sona.Core.HistoryRange>(tag, out var parsed) ? parsed : Sona.Core.HistoryRange.All;
        return new(range, HistoryDay?.SelectedDate is DateTime selected ? DateOnly.FromDateTime(selected) : null);
    }
    private void RefreshHistory()
    {
        if (History == null || HistorySearch == null || HistoryRange == null || HistoryDay == null || HistoryCountPreview == null || historyRefreshing) return;
        historyRefreshing = true;
        try
        {
            var filter = CurrentHistoryFilter(); var now = DateTimeOffset.Now;
            var visible = HistoryFiltering.Visible(historyEntries, filter, HistorySearch.Text, now, TimeZoneInfo.Local);
            var view = new ListCollectionView(visible);
            view.GroupDescriptions.Add(new PropertyGroupDescription { Converter = DayGroupConverter });
            History.IsSynchronizedWithCurrentItem = false;
            History.ItemsSource = view;
            History.SelectedItem = null;
            HistoryDay.Visibility = filter.Range == Sona.Core.HistoryRange.SpecificDay ? Visibility.Visible : Visibility.Collapsed;
            HistoryEmpty.Text = historyEntries.Count == 0 ? "No history yet. Your dictations will appear here." : "No dictations match this range and search.";
            HistoryEmpty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (ClearHistorySearchButton != null)
                ClearHistorySearchButton.Visibility = string.IsNullOrEmpty(HistorySearch.Text) ? Visibility.Collapsed : Visibility.Visible;
            HistoryLabel.Text = preferences.KeepHistory ? "Your past dictations, stored locally on this device." : "New dictations stay in this session. Previously stored history and explicitly saved drafts remain on this device.";
            var ids = visible.Where(item => !item.Saved).Select(item => item.Id).Distinct().ToArray();
            var saved = visible.Count(item => item.Saved);
            HistoryCountPreview.Text = $"{ids.Length} recent{(saved == 0 ? "" : $", {saved} saved")}";
            ClearHistoryButton.Content = "Clear recent history";
            RefreshHistoryActions(ids.Length, visible.Count);
            if (pendingHistoryClear != null && pendingHistoryClear.Any(id => !ids.Contains(id))) ResetHistoryClear();
        }
        finally { historyRefreshing = false; }
    }
    private void RefreshHistoryActions(int? clearableCount = null, int? visibleCount = null)
    {
        if (ClearHistoryButton == null || PauseHistoryButton == null || HistoryRange == null || HistoryDay == null || HistorySearch == null) return;
        if (clearableCount == null || visibleCount == null)
        {
            var visible = HistoryFiltering.Visible(historyEntries, CurrentHistoryFilter(), HistorySearch.Text, DateTimeOffset.Now, TimeZoneInfo.Local);
            clearableCount ??= visible.Count(item => !item.Saved);
            visibleCount ??= visible.Count;
        }
        ClearHistoryButton.IsEnabled = !SettingsBusy && clearableCount.Value > 0;
        if (ExportHistoryButton != null) ExportHistoryButton.IsEnabled = !SettingsBusy && visibleCount.Value > 0;
        ConfirmHistoryClear.IsEnabled = !SettingsBusy && pendingHistoryClear != null;
        PauseHistoryButton.IsEnabled = preferencesLoad.CanSave && !preferencesApplying && !shutdownPending;
        PauseHistoryButton.Content = preferences.HistoryPaused ? "Resume history" : "Pause history";
        System.Windows.Automation.AutomationProperties.SetName(PauseHistoryButton, (string)PauseHistoryButton.Content);
        HistoryLabel.Text = preferences.HistoryPaused
            ? "History is paused. New dictations are not added. Your current draft still works."
            : preferences.KeepHistory ? "Your past dictations, stored locally on this device."
            : "New dictations stay in this session. Previously stored history and explicitly saved drafts remain on this device.";
    }
    private void PauseHistory_Click(object sender, RoutedEventArgs e)
    {
        if (!preferencesLoad.CanSave || preferencesApplying || shutdownPending) { HistoryResult.Text = "History pause is unavailable until preferences can be saved."; return; }
        var next = preferences.Clone();
        next.HistoryPaused = !preferences.HistoryPaused;
        try
        {
            next.Save(preferencesPath);
            preferences.HistoryPaused = next.HistoryPaused;
            // Resuming never retroactively collects the draft dictated while paused.
            suppressedHistorySession = session?.Id;
            suppressCurrentDraftHistory = true;
            ResetHistoryClear(); RefreshHistory();
            HistoryResult.Text = preferences.HistoryPaused
                ? "History paused. New dictations will not be added; existing drafts stay available."
                : "History resumed for future dictations. Drafts made while paused were not added.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { HistoryResult.Text = "History pause could not be saved. The previous choice was retained."; }
        RefreshSettingsActions();
    }
    private void DeleteHistoryDraft_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HistoryItem item }) return;
        if (item.Saved) { DeleteSavedDraft_Click(sender, e); return; }
        if (SettingsBusy) { HistoryResult.Text = "Finish dictation before deleting a history draft."; return; }
        if (!historyEntries.Any(entry => !entry.Saved && entry.Id == item.Id)) return;
        pendingHistoryClear = [item.Id];
        HistoryClearPreview.Text = "Delete this recent draft from History? Your current editable draft will stay.";
        ConfirmHistoryClear.Content = "Delete draft";
        HistoryClearConfirmation.Visibility = Visibility.Visible;
        RefreshHistoryActions();
    }
    private void HistorySearch_Changed(object sender, TextChangedEventArgs e) { ResetHistoryClear(); RefreshHistory(); }
    private void HistoryRange_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (HistoryRange == null || HistoryDay == null) return;
        if (Equals((HistoryRange.SelectedItem as ComboBoxItem)?.Tag, "SpecificDay") && HistoryDay.SelectedDate == null) HistoryDay.SelectedDate = DateTime.Today;
        ResetHistoryClear(); RefreshHistory();
    }
    private void HistoryDay_Changed(object sender, SelectionChangedEventArgs e) { ResetHistoryClear(); RefreshHistory(); }
    private static readonly HistoryDayGroupConverter DayGroupConverter = new();
    private sealed class HistoryDayGroupConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is HistoryItem item ? HistoryFiltering.GroupLabel(item, TimeZoneInfo.Local, culture) : "Recent dictations";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private void History_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (historyRefreshing || e.OriginalSource is not DependencyObject source) return;
        for (var current = source; current != null && !ReferenceEquals(current, History); current = VisualTreeHelper.GetParent(current))
        {
            if (current is ButtonBase) return;
            if (current is ListBoxItem { DataContext: HistoryItem item })
            {
                RestoreHistoryDraft(item);
                e.Handled = true;
                return;
            }
        }
    }
    private void History_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        // Enter on a row's Copy or Delete button presses that button.
        for (var current = e.OriginalSource as DependencyObject; current != null && !ReferenceEquals(current, History); current = VisualTreeHelper.GetParent(current))
            if (current is ButtonBase) return;
        if (History.SelectedItem is HistoryItem item)
        {
            RestoreHistoryDraft(item);
            e.Handled = true;
        }
    }
    private void CopyHistoryDraft_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HistoryItem item }) return;
        try
        {
            // A waiting draft that the owner takes from here must not arrive a second time.
            if (waitingDraft?.Text == item.Draft) StopWaiting();
            CopyText(item.Draft);
            HistoryResult.Text = "History draft copied to clipboard.";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            HistoryResult.Text = "The clipboard is busy. Try again.";
        }
    }
    private void ClearHistorySearch_Click(object sender, RoutedEventArgs e)
    {
        if (HistorySearch.Text.Length > 0) HistorySearch.Clear();
        HistorySearch.Focus();
    }
    private void ExportHistory_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsBusy) { HistoryResult.Text = "Finish dictation before exporting history."; return; }
        var filter = CurrentHistoryFilter();
        var visible = HistoryFiltering.Visible(historyEntries, filter, HistorySearch.Text, DateTimeOffset.Now, TimeZoneInfo.Local);
        if (visible.Count == 0) { HistoryResult.Text = "No visible history records to export."; return; }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export visible history",
            Filter = "Markdown (*.md)|*.md",
            FileName = $"sona-history-{DateTime.Now:yyyy-MM-dd}.md",
            AddExtension = true,
            DefaultExt = ".md"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Sona Dictation History");
            sb.AppendLine();
            sb.Append("Exported: ").AppendLine(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            sb.Append("Filter: ").AppendLine(HistoryFiltering.RangeLabel(filter) + (string.IsNullOrWhiteSpace(HistorySearch.Text) ? "" : $" (search: {HistorySearch.Text.Trim()})"));
            sb.AppendLine();
            string? currentGroup = null;
            foreach (var item in visible)
            {
                var group = HistoryFiltering.GroupLabel(item, TimeZoneInfo.Local, CultureInfo.CurrentCulture);
                if (!string.Equals(group, currentGroup, StringComparison.Ordinal))
                {
                    currentGroup = group;
                    sb.Append("## ").AppendLine(group);
                    sb.AppendLine();
                }
                sb.Append("### ").Append(item.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                if (item.Saved) sb.Append(" (Saved)");
                sb.AppendLine();
                sb.AppendLine();
                sb.AppendLine(item.Draft.TrimEnd());
                sb.AppendLine();
            }
            File.WriteAllText(dialog.FileName, sb.ToString());
            HistoryResult.Text = $"Exported {visible.Count} {(visible.Count == 1 ? "record" : "records")} locally. Review before sharing; nothing was uploaded.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HistoryResult.Text = "History could not be exported. Existing records are preserved.";
        }
    }
    private void OpenHistoryDraft_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryItem item }) RestoreHistoryDraft(item);
    }
    private void RestoreHistoryDraft(HistoryItem item)
    {
        if (SettingsBusy) { HistoryResult.Text = "Finish or cancel dictation before opening a history draft."; return; }
        // Keep the edits of the draft that is about to be replaced, also when it is the same record.
        RetainCurrentDraft(); item = historyEntries.FirstOrDefault(x => x.Id == item.Id) ?? item;
        cancellation?.Cancel(); preparedInsertionTest = insertionTestHolding = false; target = null;
        session = new(); session.Begin(); session.Stop(); session.Complete(item.Original, item.Draft);
        if (item.Inserted) session.MarkInserted();
        suppressCurrentDraftHistory = preferences.HistoryPaused;
        suppressedHistorySession = preferences.HistoryPaused ? session.Id : null;
        ResetLiveReview(); historySelection = item.Id; Render(session); reviewBaseline = item.Generated ?? item.Draft; Pages.SelectedIndex = 0;
        Status.Text = "History draft opened"; StatusDetail.Text = "Review or copy this text. It was not inserted automatically.";
    }
    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsBusy) { HistoryResult.Text = "Finish dictation before clearing history."; return; }
        var filter = CurrentHistoryFilter();
        var ids = HistoryFiltering.ClearableIds(historyEntries, filter, HistorySearch.Text, DateTimeOffset.Now, TimeZoneInfo.Local);
        if (ids.Length == 0) { ResetHistoryClear(); HistoryResult.Text = "No recent records match this range and search. Your saved drafts are kept."; return; }
        pendingHistoryClear = ids;
        var description = HistoryFiltering.RangeLabel(filter) + (string.IsNullOrWhiteSpace(HistorySearch.Text) ? "" : " matching the current search");
        HistoryClearPreview.Text = $"Clear {ids.Length} recent {(ids.Length == 1 ? "record" : "records")} from {description}? Saved drafts and the current editable draft will stay.";
        ConfirmHistoryClear.Content = $"Clear {ids.Length} recent";
        HistoryClearConfirmation.Visibility = Visibility.Visible;
        RefreshHistoryActions();
    }
    private void ConfirmHistoryClear_Click(object sender, RoutedEventArgs e)
    {
        if (pendingHistoryClear == null) return;
        if (SettingsBusy) { ResetHistoryClear(); HistoryResult.Text = "Finish dictation, then preview the records to clear again."; return; }
        var ids = pendingHistoryClear.ToHashSet();
        if (historyEntries.Count(item => !item.Saved && ids.Contains(item.Id)) != ids.Count || historyEntries.Any(item => item.Saved && ids.Contains(item.Id)))
        { ResetHistoryClear(); RefreshHistory(); HistoryResult.Text = "The records changed. Preview the count again before clearing."; return; }
        try
        {
            // Preserve excluded on-disk records even if automatic history is now off.
            // Write first, then remove the exact previewed IDs from session memory.
            if (File.Exists(HistoryPath))
            {
                var stored = HistoryStore.Load(HistoryPath);
                if (stored.Any(item => item.Saved && ids.Contains(item.Id)))
                { ResetHistoryClear(); HistoryResult.Text = "A record was saved after the preview. Nothing was cleared; preview again."; return; }
                HistoryStore.Save(HistoryPath, stored.Where(item => item.Saved || !ids.Contains(item.Id)));
                // A session that could not read this file never loaded it. Take its records in before
                // saving resumes, or the next save would drop them.
                if (historyStorageFailed) historyEntries.AddRange(stored.Where(item => !item.Saved && !ids.Contains(item.Id) && !historyEntries.Any(loaded => loaded.Id == item.Id)).ToList());
            }
            else if (preferences.KeepHistory)
                HistoryStore.Save(HistoryPath, historyEntries.Where(item => !item.Saved && !ids.Contains(item.Id)));
            historyEntries.RemoveAll(item => !item.Saved && ids.Contains(item.Id));
            if (historySelection.HasValue && ids.Contains(historySelection.Value)) { historySelection = null; suppressCurrentDraftHistory = true; }
            historyStorageFailed = false; ResetHistoryClear(); RefreshHistory();
            HistoryResult.Text = $"Cleared {ids.Count} recent {(ids.Count == 1 ? "record" : "records")}. Saved drafts and your current editable draft were preserved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { ResetHistoryClear(); HistoryResult.Text = "History could not be updated. Existing records and your current draft were preserved."; }
    }
    private void CancelHistoryClear_Click(object sender, RoutedEventArgs e) { ResetHistoryClear(); HistoryResult.Text = "Nothing was cleared."; }
    private void ResetHistoryClear()
    {
        pendingHistoryClear = null;
        if (HistoryClearConfirmation != null) HistoryClearConfirmation.Visibility = Visibility.Collapsed;
    }

    private void ChooseFile_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsBusy) { FileResult.Text = "Finish or cancel the current dictation first."; return; }
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Transcribe an audio file",
            Filter = "Audio files (*.wav;*.mp3;*.m4a;*.flac;*.wma;*.aac;*.mp4)|*.wav;*.mp3;*.m4a;*.flac;*.wma;*.aac;*.mp4|WAV audio (*.wav)|*.wav|All files (*.*)|*.*",
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true) _ = TranscribeFileAsync(dialog.FileName);
    }
    private static string? DroppedFile(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files ? files[0] : null;
    private void File_DragOver(object sender, DragEventArgs e)
    {
        var accepted = DroppedFile(e) != null && !SettingsBusy;
        e.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        FileDrop.SetResourceReference(Border.BorderBrushProperty, accepted ? "Accent" : "MaterialEdge");
        e.Handled = true;
    }
    private void File_DragLeave(object sender, DragEventArgs e) => FileDrop.SetResourceReference(Border.BorderBrushProperty, "MaterialEdge");
    private void File_Drop(object sender, DragEventArgs e)
    {
        File_DragLeave(sender, e);
        e.Handled = true;
        if (DroppedFile(e) is { } path) _ = TranscribeFileAsync(path);
        else FileResult.Text = "Drop one audio file at a time.";
    }
    private async Task TranscribeFileAsync(string path)
    {
        if (SettingsBusy) { FileResult.Text = "Finish or cancel the current dictation first."; return; }
        ChooseFileButton.IsEnabled = false; FileResult.Text = "Reading the file…";
        try
        {
            // Off the window's thread: a long recording takes a moment to read.
            await Task.Run(() => _ = Sona.App.Audio.AudioFileDecoder.DecodeTo16kMonoWav(path));
            if (SettingsBusy) { FileResult.Text = "Finish or cancel the current dictation first."; return; }
            FileResult.Text = "";
            Pages.SelectedIndex = 0; operation = ReplayAsync(path);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException or NAudio.MmException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { FileResult.Text = ex.Message; }
        finally { ChooseFileButton.IsEnabled = true; }
    }
}
