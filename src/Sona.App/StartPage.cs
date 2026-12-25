using Sona.App.Windows;
using Sona.Core;

namespace Sona.App;

/// <summary>
/// An app can use one and the same text box for every chat. So Sona notes on which
/// page a dictation starts, and inserts and sends nothing by itself on another one.
/// </summary>
public partial class MainWindow
{
    private sealed class StartPage(bool inBox)
    {
        /// <summary>The dictation started in a text box, so the name of that box counts too.</summary>
        public bool InBox => inBox;
        /// <summary>Null while nothing shows which page it is. Many apps have none.</summary>
        public FieldPlace? Place { get; set; }
        /// <summary>Nothing was pressed right before the start, so no other page is on its way.</summary>
        public bool Certain { get; set; }
        public Task Reading { get; set; } = Task.CompletedTask;
        /// <summary>No later look has to confirm the page.</summary>
        public bool Known => Reading.IsCompleted || Certain && Place != null;
        /// <summary>What counts at the end. An app that has not answered by then may show any page.</summary>
        public FieldPlace? Final => Known ? Place : FieldPlace.Unclear;
    }

    private StartPage startPage = new(false);
    /// <summary>A finished dictation never waits longer than this for a slow app to show its page.</summary>
    internal int PageReadLimit { get; set; } = 1_000;
    internal Task StartPageForTests => startPage.Reading;

    /// <summary>Some apps show their text box only at the end. Then it may still be used.</summary>
    private bool BoxMayShowLater => recordingCapture is ({ ControlTypeId: 50033 or 50032, Status: TargetCaptureStatus.UnsupportedControl or TargetCaptureStatus.FocusChanged }
        or { ControlTypeId: 50030, Status: TargetCaptureStatus.ReadOnlyField or TargetCaptureStatus.FocusChanged });

    private void ReadStartPage()
    {
        startPage = new(target != null);
        // Without an automatic insertion or Enter, the page does not matter.
        if (!preferences.AutoInsert && !preferences.EnterToSend) return;
        if (target != null) startPage.Reading = ReadStartPageAsync(startPage, session!, insertion.FollowPlace(target));
        else if (BoxMayShowLater && recordingWindow is { } window) startPage.Reading = ReadStartPageAsync(startPage, session!, () => insertion.ReadPage(window));
    }

    // The app may still be opening the chat that was clicked right before the dictation. That
    // chat is the one that counts. So Sona looks again after half a second, and once more
    // for slow apps, until something is pressed.
    private async Task ReadStartPageAsync(StartPage start, DictationSession current, Func<FieldPlace?> look)
    {
        var pressed = insertion.Presses(); start.Certain = insertion.PageSettled;
        for (var looks = 0; looks < 3; looks++)
        {
            // The end of a very short dictation only waits for another look when that can change something.
            bool Useful() => current.State == SessionState.Recording || !start.Certain && start.Place != null;
            for (var i = 0; looks > 0 && i < 10 && Useful(); i++) await insertion.PauseAsync(50);
            if (looks > 0 && !Useful()) return;
            var place = await Task.Run(look);
            if (place == null) continue;
            if (insertion.Presses() != pressed)
            {
                // Does this page belong to a click right before the start, or to one right after it?
                if (place != start.Place && (!start.Certain || start.Place == null)) start.Place = FieldPlace.Unclear;
                return;
            }
            start.Place = place; start.Certain |= looks > 0;
        }
    }

    private bool IsOnStartPage(DraftTarget field, FieldPlace place) =>
        (startPage.InBox ? insertion.ReadPlace(field) : insertion.ReadPage(new(field.Window, field.OwnerProcessId))) == place;

    /// <summary>Why a finished draft stayed out of a box that still has the focus. Null for every other reason.</summary>
    private string? WhyKeptOut(FieldPlace? place, long? copiedAt) => place == null || !insertion.LastRefusedBeforeInput ? null
        : insertion.LastPageChanged ? place == FieldPlace.Unclear ? "PageUnclear" : "PageChanged"
        : insertion.LastCommandAt > copiedAt ? "MaybePasted" : null;

    private static string? ExplainKeptOut(string? why) => why switch
    {
        "PageChanged" => "Sona no longer sees the page where you started. Another chat may be open now. So your draft stays in Sona.",
        "PageUnclear" => "Sona could not tell on which page or in which chat you started. So your draft stays in Sona.",
        "MaybePasted" => "You pressed a key after your draft was copied, so it may already be in your text box. It also stays in Sona.",
        _ => null
    };
}
