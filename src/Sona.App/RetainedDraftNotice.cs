namespace Sona.App;

// Wording follows delivery facts, especially when a second paste could duplicate text.
internal sealed record RetainedDraftNotice(string Title, string Hint)
{
    internal static RetainedDraftNotice Select(bool limitReached, bool clipboardRecovery,
        bool pasteRequested, bool pasteConfirmed, bool sendAccepted, string? outcome)
    {
        if (limitReached) return new("Draft ready", "Recording limit reached.");
        if (outcome == "LockRetained") return new("Draft ready", "Nothing was pasted. Open to review.");
        if (outcome == "InterruptedRetained") return new("Draft recovered", "Microphone interrupted. Review first.");
        if (outcome == "UnicodeConfirmedSendWithheld") return new("Draft inserted", "Check the chat before sending.");
        if (outcome == "UnicodeUnconfirmed") return new("Check the draft", "Check the chat before retrying.");
        if (pasteConfirmed && !sendAccepted) return new("Draft pasted", "Check the chat before sending.");
        if (pasteRequested && !pasteConfirmed || outcome is "MaybePasted" or "ReturnMaybePasted") return new("Check the draft", "Look before pasting again.");
        if (clipboardRecovery) return new("Draft copied", outcome switch
        {
            "NoCapturedField" => "Focus a text field, then Ctrl+V.",
            "FocusChanged" => "Focus changed. Ctrl+V to paste.",
            "PageChanged" => "Page changed. Ctrl+V to paste.",
            "PageUnclear" => "Page unclear. Ctrl+V to paste.",
            "ReturnTimedOut" => "Stopped waiting. Ctrl+V to paste.",
            "ReturnWindowClosed" => "Window closed. Ctrl+V to paste.",
            "ReturnReplaced" => "The earlier one. Ctrl+V to paste.",
            _ => "Ctrl+V in the intended field."
        });
        if (outcome == "ReturnReplaced") return new("Stopped waiting", "Another recording took its place.");
        return new("Draft ready", outcome switch
        {
            "PageChanged" => "Page changed. Open to review.",
            "PageUnclear" => "Page unclear. Open to review.",
            "ReturnTimedOut" => "Stopped waiting. Open to review.",
            "ReturnWindowClosed" => "Window closed. Open to review.",
            _ => "Open to review or copy."
        });
    }
}
