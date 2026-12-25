using System.Windows.Media;
using System.Windows.Threading;
using Sona.App.Windows;
using Sona.Core;

namespace Sona.App;

/// <summary>
/// Optional: a finished draft waits until the owner is back in the text box where
/// the dictation started. Sona never brings that window to the front itself. Windows
/// often refuses it, and it could interrupt typing somewhere else.
/// </summary>
public partial class MainWindow
{
    private sealed record WaitingDraft(DictationSession Session, string Text, DraftTarget Target, FieldPlace Place,
        bool StoppedByEnter, string AppName, ImageSource Icon, ReturnWait Wait, DeliveryObservation Report)
    {
        public uint ClipboardSequence { get; set; }
        public bool Inserting { get; set; }
        public Action? StopAfterInserting { get; set; }
        /// <summary>Set while another recording runs. Puts this draft back when that one brings no text.</summary>
        public Action? BringBack { get; set; }
    }

    // Often enough to notice a quick click.
    private readonly DispatcherTimer returnTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private WaitingDraft? waitingDraft;
    private Task returnCheck = Task.CompletedTask;
    private Task<FieldPlace?>? recordingPlace;
    /// <summary>A finished dictation never waits longer than this for a slow app to show its page.</summary>
    internal int PageReadLimit { get; set; } = 1_000;
    internal Task RecordingPlaceForTests => recordingPlace ?? Task.CompletedTask;
    internal Task LookForReturnForTestsAsync() { LookForReturn(); return returnCheck; }
    private bool DraftsMayWait => preferences.InsertOnReturn && preferences.AutoInsert;

    // Null while the setting is off, or when nothing shows which page the box is on.
    private FieldPlace? KnownPlace => DraftsMayWait && recordingPlace is { IsCompletedSuccessfully: true } read ? read.Result : null;
    private void ReadRecordingPlace(DraftTarget? field) => recordingPlace = field != null && DraftsMayWait ? ReadRecordingPlaceAsync(field) : null;

    // The app may still be opening the chat that the owner clicked right before the
    // recording. So the page is read again a second later, unless something was pressed since.
    private async Task<FieldPlace?> ReadRecordingPlaceAsync(DraftTarget field)
    {
        var clicks = insertion.CountClicks(); var keyAt = insertion.LastKeyAt;
        var first = await Task.Run(() => insertion.ReadPlace(field));
        if (insertion.ClockForTests == null) await Task.Delay(1_000);
        var settled = await Task.Run(() => insertion.ReadPlace(field));
        return settled == null || insertion.CountClicks() != clicks || insertion.LastKeyAt != keyAt ? first : settled;
    }

    // The recording display says where the draft will go.
    private void ShowDestination()
    {
        destinationContext.DraftWaits = KnownPlace != null;
        overlay.UpdateTarget(destinationContext.Label); overlay.UpdateAppIcon(destinationContext.Icon);
    }

    private void WaitForReturn(DictationSession current, FieldPlace place, uint clipboardSequence, bool stoppedByEnter)
    {
        waitingDraft = new(current, current.Draft, target!, place, stoppedByEnter, destinationContext.DestinationName, destinationContext.DestinationIcon, new(insertion.Now), lastDelivery!)
        { ClipboardSequence = clipboardSequence };
        DescribeWaiting();
        if (insertion.ClockForTests == null) returnTimer.Start();
    }
    private void DescribeWaiting()
    {
        Status.Text = "Draft waiting";
        StatusDetail.Text = "Go back to the text box where you started and Sona inserts this draft there. It waits up to 3 minutes and never presses Enter. The X on the small notice stops it.";
    }

    // Nobody can tell whether a copied draft gets pasted by hand, so it must not arrive twice.
    private void OwnerCopies() { if (waitingDraft?.BringBack == null || waitingDraft.Text == Draft.Text) StopWaiting(); }

    /// <summary>
    /// Another recording gets ready, so the waiting draft steps aside. Only a finished
    /// dictation replaces it. A touched shortcut or a recording without words does not.
    /// </summary>
    private void SetWaitingAside()
    {
        if (waitingDraft is not { } waiting) return;
        var before = (session, target, recordingCapture, submitOnComplete, historySelection);
        waiting.BringBack = () => (session, target, recordingCapture, submitOnComplete, historySelection) = before;
    }

    /// <summary>The other recording is over and brought no draft.</summary>
    private bool BringWaitingBack()
    {
        if (waitingDraft is not { BringBack: { } bringBack } waiting) return false;
        static bool Other(string shown, string waited) => shown.Length > 0 && shown != waited;
        // Its first words stay on Home for review. Then the earlier draft cannot return there.
        if (Other(Draft.Text, waiting.Text) || Other(Original.Text, waiting.Session.Original))
        { StopWaiting("ReturnReplaced", recover: true, notice: true); return false; }
        waiting.BringBack = null; bringBack();
        if (Draft.Text != waiting.Text) { ResetLiveReview(); Render(waiting.Session); }
        DraftStage.Text = "Editable";
        return true;
    }

    /// <summary>The other recording brought a draft of its own.</summary>
    /// <returns>The clipboard number that the new draft may replace. The copy of the earlier draft changes it.</returns>
    private uint ReplaceWaiting(uint clipboardSequence)
    {
        if (waitingDraft == null) return clipboardSequence;
        StopWaiting("ReturnReplaced", recover: true);
        if (!fallbackCopied) return clipboardSequence;
        fallbackCopied = false;
        return ClipboardSequence();
    }

    private void LookForReturn()
    {
        if (waitingDraft is not { BringBack: null } waiting || processing || preparing || recorder != null) return;
        // An edited, replaced or already inserted draft belongs to the owner again.
        if (!StillWaiting(waiting)) { StopWaiting(); return; }
        switch (waiting.Wait.Observe(ReadReturn(waiting)))
        {
            case ReturnStep.WindowClosed: StopWaiting("ReturnWindowClosed", recover: true, notice: true); break;
            case ReturnStep.TimedOut: StopWaiting("ReturnTimedOut", recover: true, notice: true); break;
            case ReturnStep.Check when returnCheck.IsCompleted: returnCheck = CheckReturnAsync(waiting); break;
            case ReturnStep.Wait: AnnounceWaiting(waiting); break;
        }
    }

    private bool StillWaiting(WaitingDraft waiting) => DraftsMayWait && ReferenceEquals(session, waiting.Session) &&
        waiting.Session.State == SessionState.Ready && waiting.Session.Draft == waiting.Text;

    private ReturnReading ReadReturn(WaitingDraft waiting) => new(insertion.Now, insertion.IsWindowOpen(waiting.Target),
        insertion.IsForegroundWindow(waiting.Target), insertion.FocusEpoch, insertion.FocusChangedAt, insertion.LastPressAt());

    private void AnnounceWaiting(WaitingDraft waiting)
    {
        // Another message may use the small window for a moment. This one comes back after it.
        if (overlay.IsVisible) return;
        overlay.UpdateTarget(waiting.AppName); overlay.UpdateAppIcon(waiting.Icon);
        overlay.UpdateWaitingNotice("Draft waiting", "Go back to your text box. Waits up to 3 minutes.");
        overlay.ShowFor(waiting.Target.Window);
    }

    private async Task CheckReturnAsync(WaitingDraft waiting)
    {
        // When every draft also goes to the clipboard, the owner may have pasted this one by
        // hand. Then the box holds it, or a key was pressed there, for example to send it.
        var maybePasted = preferences.CopyToClipboard;
        var typedThere = insertion.LastKeyAt > Math.Max(insertion.FocusChangedAt, waiting.Wait.StartedAt);
        // A slow app must not freeze Sona, so the look at its window runs elsewhere.
        var field = await Task.Run(() =>
        {
            var found = FindReturnField(waiting);
            maybePasted &= found != null && (typedThere || insertion.AlreadyHolds(found, waiting.Text));
            return found;
        });
        if (!ReferenceEquals(waitingDraft, waiting) || waiting.BringBack != null || processing || preparing || recorder != null) return;
        if (maybePasted) { StopWaiting("ReturnMaybePasted", notice: true); return; }
        if (field == null) { waiting.Wait.NotProven(insertion.Now); AnnounceWaiting(waiting); return; }
        if (Undisturbed(waiting, field)) await (operation = InsertOnReturnAsync(waiting, field));
    }

    // The owner may have moved on, clicked or started typing during the last look.
    private bool Undisturbed(WaitingDraft waiting, DraftTarget field) => field.FocusEpoch == insertion.FocusEpoch &&
        StillWaiting(waiting) && waiting.Wait.Observe(ReadReturn(waiting)) == ReturnStep.Check;

    // The same box in the same window, on the same page, with nothing selected or moving.
    private DraftTarget? FindReturnField(WaitingDraft waiting)
    {
        try
        {
            return ReadDestinationCapture() is { Status: TargetCaptureStatus.Ready, Target: { } field } &&
                Insertion.SameFieldIdentity(waiting.Target, field) && insertion.ReadPlace(field) == waiting.Place &&
                !insertion.HasSelection(field) && insertion.FocusEpoch == field.FocusEpoch ? field : null;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return null; }
    }

    private async Task InsertOnReturnAsync(WaitingDraft waiting, DraftTarget field)
    {
        var paste = preferences.PasteCompletedDraft;
        var result = (Inserted: false, Detail: "Your draft stays in Sona.");
        bool SamePage() => insertion.ReadPlace(field) == waiting.Place && Undisturbed(waiting, field);
        cancellation?.Dispose(); cancellation = new();
        waiting.Inserting = processing = true; RefreshSettingsActions();
        try
        {
            // Sending stays with the owner, even when Enter finished the recording.
            result = paste ? await insertion.PasteAsync(field, waiting.Text, submit: false, cancellation.Token, samePage: SamePage)
                : await insertion.InsertAsync(field, waiting.Text, cancellation.Token, SamePage);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { }
        finally { waiting.Inserting = processing = false; RefreshSettingsActions(); }
        if (paste) waiting.ClipboardSequence = OwnersClipboard(waiting.ClipboardSequence);
        if (!result.Inserted && waiting.StopAfterInserting is { } stop) { stop(); return; }
        if (!result.Inserted && insertion.LastRefusedBeforeInput && waiting.Wait.Refused(insertion.Now)) { AnnounceWaiting(waiting); return; }
        waitingDraft = null; returnTimer.Stop(); overlay.Hide();
        if (result.Inserted) { waiting.Session.MarkInserted(); MarkHistoryInserted(); }
        Status.Text = result.Inserted ? "Draft inserted" : "Draft ready"; StatusDetail.Text = "You came back to your text box. " + result.Detail;
        if (paste && insertion.LastClipboardRestorationFailed) StatusDetail.Text += " Windows could not restore all previous clipboard content.";
        if (!result.Inserted || paste && !(insertion.LastPasteConfirmed || insertion.LastUnicodeConfirmed)) RecoverClipboard(waiting.Text, waiting.ClipboardSequence, paste);
        ObserveDelivery(waiting.Session, retainOnly: false, paste, waiting.StoppedByEnter, onReturn: true);
        if (NeedsDraftNotice(waiting.Session)) ShowRetainedDraftNotice();
    }

    // Sona's own attempt moves the clipboard number, even though everything was put back.
    // A copy that the owner made before that attempt is still a newer one.
    private uint OwnersClipboard(uint expected) => insertion.LastClipboardRestored is { } restored && restored.Before == expected ? restored.After : expected;

    /// <summary>Ends the wait without inserting. The draft stays in Sona.</summary>
    /// <param name="recover">Make the usual recovery copy, because the owner did not take the draft over.</param>
    private void StopWaiting(string outcome = "ReturnStopped", bool recover = false, bool notice = false)
    {
        if (waitingDraft is not { } waiting) return;
        if (waiting.Inserting)
        {
            waiting.StopAfterInserting ??= () => StopWaiting(outcome, recover, notice);
            cancellation?.Cancel();
            return;
        }
        waitingDraft = null; returnTimer.Stop();
        // Another recording has its own display by now.
        if (waiting.BringBack == null) overlay.Hide();
        if (ReferenceEquals(session, waiting.Session) && waiting.Session.State == SessionState.Ready)
        {
            Status.Text = "Draft ready";
            StatusDetail.Text = outcome switch
            {
                "ReturnWindowClosed" => "The window with your text box was closed. Your draft stayed in Sona.",
                "ReturnTimedOut" => "You did not come back to your text box within 3 minutes. Your draft stayed in Sona.",
                "ReturnMaybePasted" => "This draft may already be in your text box, so Sona did not insert it again. It stayed here.",
                _ => "Sona stopped waiting. Your draft stayed here."
            };
        }
        if (recover) RecoverClipboard(waiting.Text, waiting.ClipboardSequence, usedPaste: false);
        lastDelivery = lastRetainedDelivery = waiting.Report with
        { ObservedAt = DateTimeOffset.UtcNow, Outcome = outcome, FinalFocusEpoch = insertion.FocusEpoch, ClipboardRecovery = fallbackCopied };
        if (notice) ShowRetainedDraftNotice();
    }
}
