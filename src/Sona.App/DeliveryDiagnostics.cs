using Sona.Core;

namespace Sona.App;

// One in-memory outcome, no transcript, labels, titles or clipboard contents.
internal sealed record DeliveryObservation(DateTimeOffset ObservedAt, string Outcome,
    bool StopAccepted, bool StoppedByEnter, bool SendRequested, string CaptureStatus,
    bool DestinationChanged, long CapturedFocusEpoch, long FinalFocusEpoch,
    bool PasteAttempted, bool PasteConfirmed, bool SendAccepted, bool ClipboardRecovery,
    bool PasteRequested, string PasteReadback, int? CaptureControlTypeId, int? CaptureAttempts,
    string? PasteCaptureRejection, int PasteCaptureGaps, bool EnterTargetReconfirmed, bool ClipboardRestorationFailed, string ClipboardStatus,
    string DeliveryRoute, bool UnicodeAttempted, bool UnicodeConfirmed, string DeliveryReadback, string? ClipboardFailureCode,
    string? ClipboardUnsupportedFormat = null, bool OnReturn = false);

public partial class MainWindow
{
    private DeliveryObservation? lastDelivery;
    private DeliveryObservation? lastRetainedDelivery;
    private void ObserveDelivery(DictationSession current, bool retainOnly, bool pasteAttempted, bool stoppedByEnter, bool waits = false, bool onReturn = false, string? keptOut = null)
    {
        var requested = submitOnComplete || pendingSubmission.IsRequested;
        var outcome = current.State == SessionState.Cancelled ? "Cancelled"
            : current.State == SessionState.Failed ? "Failed"
            : waits ? "WaitingForReturn"
            : retainOnly ? leftDesktop ? "LockRetained" : recordingInterrupted ? "InterruptedRetained" : "LimitRetained"
            : liveDraft?.ManuallyEdited == true ? "ManualEditRetained"
            : target == null ? "NoCapturedField"
            : pasteAttempted && insertion.LastSubmissionAccepted ? "Sent"
            : pasteAttempted && insertion.LastUnicodeConfirmed && requested ? "UnicodeConfirmedSendWithheld"
            : pasteAttempted && insertion.LastUnicodeConfirmed ? "UnicodeConfirmed"
            : pasteAttempted && insertion.LastUnicodeAttempted ? "UnicodeUnconfirmed"
            : pasteAttempted && insertion.LastPasteConfirmed && requested ? "PasteConfirmedSendWithheld"
            : pasteAttempted && insertion.LastPasteConfirmed ? "PasteConfirmed"
            : destinationContext.DestinationChanged ? "FocusChanged"
            : keptOut != null ? keptOut
            : pasteAttempted && current.State == SessionState.Inserted ? "PasteUnconfirmed"
            : pasteAttempted ? "InsertionRefused"
            : current.State == SessionState.Inserted ? "Inserted"
            : "RetainedForReview";
        var capturedEpoch = recordingCapture?.Target?.FocusEpoch ?? -1;
        lastDelivery = new(DateTimeOffset.UtcNow, outcome, true, stoppedByEnter, requested,
            recordingCapture?.Status.ToString() ?? "Unknown", destinationContext.DestinationChanged,
            capturedEpoch, insertion.FocusEpoch, pasteAttempted,
            pasteAttempted && insertion.LastPasteConfirmed,
            pasteAttempted && insertion.LastSubmissionAccepted, fallbackCopied,
            pasteAttempted && insertion.LastPasteRequested, pasteAttempted && insertion.LastPasteRequested ? insertion.LastPasteReadback.ToString() : "NotRequested",
            recordingCapture?.ControlTypeId, recordingCapture?.CaptureAttempts,
            pasteAttempted ? insertion.LastPasteCaptureRejection?.ToString() : null,
            pasteAttempted ? insertion.LastPasteCaptureGaps : 0,
            stoppedByEnter && capturedEpoch >= 0 && target is { } deliveryTarget && deliveryTarget.FocusEpoch != capturedEpoch,
            pasteAttempted && insertion.LastClipboardRestorationFailed,
            pasteAttempted ? insertion.LastClipboardStatus : "NotUsed",
            pasteAttempted ? insertion.LastDeliveryRoute : "None",
            pasteAttempted && insertion.LastUnicodeAttempted, pasteAttempted && insertion.LastUnicodeConfirmed,
            pasteAttempted ? insertion.LastPasteReadback.ToString() : "NotRequested",
            pasteAttempted ? insertion.LastClipboardFailureCode : null,
            pasteAttempted ? insertion.LastClipboardUnsupportedFormat : null, onReturn);
        if ((preferences.AutoInsert || requested) && outcome is
            ("NoCapturedField" or "FocusChanged" or "PageChanged" or "PageUnclear" or "MaybePasted" or "InsertionRefused" or "PasteUnconfirmed" or "PasteConfirmedSendWithheld" or "UnicodeUnconfirmed" or "UnicodeConfirmedSendWithheld"))
            lastRetainedDelivery = lastDelivery;
        if (lastDelivery.ClipboardStatus == "Returning") _ = CompleteClipboardStatusAsync(lastDelivery);
    }

    // The old clipboard of an unconfirmed paste comes back after the dictation has ended.
    private async Task CompleteClipboardStatusAsync(DeliveryObservation delivery)
    {
        await Task.WhenAny(insertion.ClipboardReturn);
        var complete = delivery with { ClipboardStatus = insertion.LastClipboardStatus, ClipboardRestorationFailed = insertion.LastClipboardRestorationFailed };
        if (ReferenceEquals(lastDelivery, delivery)) lastDelivery = complete;
        if (ReferenceEquals(lastRetainedDelivery, delivery)) lastRetainedDelivery = complete;
    }
}
