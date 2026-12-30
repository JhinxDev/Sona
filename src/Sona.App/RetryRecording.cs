using System.Runtime.InteropServices;
using System.Windows;
using Sona.App.Windows;
using Sona.Core;

namespace Sona.App;

/// <summary>
/// A recording whose recognition failed stays in memory until its words exist, the
/// next dictation starts or Sona quits. It is never written to disk.
/// </summary>
public partial class MainWindow
{
    private sealed record KeptRecording(byte[] Audio, AppMode? Mode, Preferences? Delivery, string AppName);
    private KeptRecording? keptRecording;
    internal byte[]? KeptAudioForTests => keptRecording?.Audio;
    internal Task RetryForTestsAsync() => arguments.Contains("--test-ui") ? operation = RetryRecognitionAsync() : Task.CompletedTask;

    private void KeepRecording(byte[] audio)
    {
        DiscardKeptRecording();
        keptRecording = new(audio, sessionMode, sessionDeliveryPreferences, Insertion.AppName(target));
        RefreshRetry();
    }
    private void DiscardKeptRecording()
    {
        if (keptRecording is not { } kept) return;
        keptRecording = null; Array.Clear(kept.Audio);
        RefreshRetry();
    }
    private void RefreshRetry()
    {
        if (RetryButton == null) return;
        RetryButton.Visibility = keptRecording != null ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.IsEnabled = !RetryBlocked;
    }
    // A model that is still loading is no reason to wait: recognition waits for it.
    private bool RetryBlocked => processing || recorder != null || preparing || preferencesApplying || shutdownPending;
    private void Retry_Click(object sender, RoutedEventArgs e) => StartRetry();
    private void StartRetry() { if (!RetryBlocked) operation = RetryRecognitionAsync(); }
    private void OfferRetry(string title)
    {
        overlay.UpdateRetryNotice(title, "Click here to try again.");
        overlay.ShowFor(target?.Window ?? 0);
        barPreview.Stop(); barPreview.Interval = TimeSpan.FromSeconds(12); barPreview.Start();
    }

    // Produces a draft to review. Nothing is pasted or sent: the place may have changed long ago.
    private async Task RetryRecognitionAsync()
    {
        if (keptRecording is not { } kept || RetryBlocked) return;
        barPreview.Stop(); overlay.Hide();
        SetWaitingAside();
        RetainCurrentDraft(); historySelection = null;
        cancellation?.Dispose(); cancellation = new();
        var current = session = new(); current.Begin(); current.Stop();
        finishing = current; leftDesktop = false; processing = true;
        submitOnComplete = recordingLimitReached = recordingInterrupted = fallbackCopied = false; pendingSubmission.Complete();
        sessionMode = kept.Mode; sessionDeliveryPreferences = kept.Delivery;
        target = null; ResetLiveReview(); ResetModelLoadTracking();
        var recoverySequence = ClipboardSequence(); bool? earlierCopied = null; var historyAdded = false; var failed = false;
        RefreshSettingsActions();
        try
        {
            if (!arguments.Contains("--test-ui")) escape.Arm(true);
            Status.Text = "Trying again"; StatusDetail.Text = "Transcribing the kept recording locally. Esc cancels.";
            overlay.Update("Transcribing", "Esc cancels"); overlay.ShowFor(0);
            var original = await RecognizeAsync((byte[])kept.Audio.Clone(), cancellation.Token);
            if (current.State == SessionState.Cancelled || !ReferenceEquals(current, session)) return;
            var polished = await PolishAsync(original, cancellation.Token, kept.AppName, sessionDeliveryPreferences);
            recoverySequence = await ClipboardBackAsync(recoverySequence);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(current, session) || current.State == SessionState.Cancelled) return;
            var completed = current.Complete(original, polished.Text);
            DiscardKeptRecording();
            if (!completed) { Render(current); Status.Text = "No draft to insert"; StatusDetail.Text = current.Error; return; }
            (recoverySequence, earlierCopied) = ReplaceWaiting(recoverySequence);
            Render(current); AddHistory(current, persist: false); historyAdded = true;
            var detail = "Your kept recording is now a draft. Nothing was pasted or sent.";
            if (preferences.CopyToClipboard && !leftDesktop)
            {
                try { CopyText(current.Draft); detail += " Copied to clipboard."; }
                catch (COMException) { detail += " Clipboard is busy; use Copy draft to retry."; }
            }
            Status.Text = "Draft ready"; StatusDetail.Text = detail; DescribeSessionMode();
        }
        catch (OperationCanceledException) { current.Cancel(); Status.Text = "Cancelled"; StatusDetail.Text = "The recording is kept until the next dictation."; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            current.Fail(ex.Message); failed = true;
            Status.Text = "Recognition failed again"; StatusDetail.Text = ex.Message + " The recording is kept in memory; choose Try again.";
        }
        finally
        {
            if (historyAdded) SaveHistory();
            finishing = null; processing = false; escape.Arm(false); overlay.Hide(); RefreshQuickCleanup(); RefreshSettingsActions();
            if (BringWaitingBack() && current.State == SessionState.Cancelled) DescribeWaiting();
            if (current.State == SessionState.Ready && !shutdownPending) ShowRetainedDraftNotice(new("Draft ready", "Open to review or copy."));
            if (earlierCopied is { } copied && !shutdownPending) TellAboutEarlierDraft(copied && ClipboardSequence() == OwnersClipboard(recoverySequence), notice: false);
            if (failed && keptRecording != null && !shutdownPending) OfferRetry("Recognition failed");
        }
    }
}
