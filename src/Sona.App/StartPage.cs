using Sona.App.Windows;
using Sona.Core;

namespace Sona.App;

/// <summary>
/// An app can use one and the same text box for every chat. So Sona notes on which
/// page a dictation starts, and inserts and sends nothing by itself on another one.
/// </summary>
public partial class MainWindow
{
    private sealed class StartPage(bool inBox, Func<FieldPlace?>? look = null)
    {
        /// <summary>Reads the page that the text box belongs to now. Null when no page matters.</summary>
        public Func<FieldPlace?>? Look => look;
        /// <summary>The dictation started in a text box, so the name of that box counts too.</summary>
        public bool InBox => inBox;
        /// <summary>Null while nothing shows which page it is. Many apps have none.</summary>
        public FieldPlace? Place { get; set; }
        /// <summary>No other page is on its way. Nothing was pressed right before the start, or a look half a second later settled it.</summary>
        public bool Certain { get; set; }
        /// <summary>What was pressed until the start, or later without opening another page.</summary>
        public (int Clicks, long CommandAt) Presses { get; set; }
        /// <summary>The app went to another page by itself. A new chat got its own address, or a chat clicked before the start opened late.</summary>
        public bool MovedByItself { get; set; }
        public long NextLookAt { get; set; }
        public Task Reading { get; set; } = Task.CompletedTask;
        /// <summary>Between two looks. After the recording, no other look follows one that found no page.</summary>
        public bool Resting { get; set; }
        /// <summary>A finished dictation has no later look to wait for.</summary>
        public bool Known => Reading.IsCompleted || (Place == null ? Resting : Certain);
        /// <summary>What counts at the end. An app that has not answered by then may show any page.</summary>
        public FieldPlace? Final => Known ? Place : FieldPlace.Unclear;
    }

    private StartPage startPage = new(false);
    /// <summary>A finished dictation never waits longer than this for a slow app to show its page.</summary>
    internal int PageReadLimit { get; set; } = 1_000;
    internal Task StartPageForTests => startPage.Reading;

    /// <summary>Some apps show their text box only at the end. Then it may still be used.</summary>
    private bool BoxMayShowLater => recordingCapture is { BoxSeen: false } and ({ ControlTypeId: 50033 or 50032, Status: TargetCaptureStatus.UnsupportedControl or TargetCaptureStatus.FocusChanged }
        or { ControlTypeId: 50030, ReadOnly: not false, Status: TargetCaptureStatus.ReadOnlyField or TargetCaptureStatus.FocusChanged });

    private void ReadStartPage()
    {
        // Without an automatic insertion or Enter, the page does not matter.
        Func<FieldPlace?>? look = !preferences.AutoInsert && !preferences.EnterToSend ? null : target != null ? insertion.FollowPlace(target)
            : BoxMayShowLater && recordingWindow is { } window ? () => insertion.ReadPage(window) : null;
        startPage = new(target != null, look);
        if (look != null) startPage.Reading = ReadStartPageAsync(startPage, session!, look);
    }

    // The app may still be opening the chat that was clicked right before the dictation. That
    // chat is the one that counts. So Sona looks ten times a second for half a second, and
    // once more after a whole second for slow apps.
    private async Task ReadStartPageAsync(StartPage start, DictationSession current, Func<FieldPlace?> look)
    {
        start.Presses = insertion.Presses(); start.Certain = insertion.PageSettled;
        var began = insertion.Now; long at = 0, seenAt = 0; (int, long)? shownAfter = null;
        while (true)
        {
            if (await Task.Run(look) is { } place)
            {
                var presses = insertion.Presses();
                if (presses == start.Presses) { start.Place = place; start.Certain |= at >= 500; }
                else
                {
                    // Something was pressed since the start. On the window frame no page shows until the owner clicks
                    // into a box, so then the first one counts. Anywhere else only the page from before counts, and a
                    // new one can belong to that press or to a click right before the start. While a slow app gives
                    // its answer, a chat can even open and close again. That takes another press after the first page.
                    if (start.Place == null && !start.InBox) { start.Place = place; shownAfter = presses; }
                    else if (start.Place == null || !start.Certain && (place != start.Place || at - seenAt > 200 && presses != shownAfter)) { start.Place = FieldPlace.Unclear; return; }
                    if (at >= 500) return;
                }
                seenAt = at;
            }
            if (at >= 1_000) return;
            // With no page so far, or nothing pressed right before the start, two looks a second are enough.
            // An app that needs long for an answer gets no more either, so that it is done in time.
            var next = at >= 500 ? 1_000 : start.Place == null || start.Certain || insertion.Now - began - at > 100 ? 500 : (at / 100 + 1) * 100;
            do
            {
                start.Resting = true; await insertion.PauseAsync(50); start.Resting = false;
                // The end of a very short dictation only waits for another look when that can change something.
                if (current.State != SessionState.Recording && (start.Certain || start.Place == null)) return;
            } while ((at = insertion.Now - began) < next);
        }
    }

    // Nobody comes back to a page that the app has left by itself, so no draft may wait for it. Only
    // the time tells whether it was the app or the owner. So Sona looks once a second from then on.
    private void WatchStartPage()
    {
        if (DraftCanWait && startPage.Reading.IsCompleted && insertion.Now >= startPage.NextLookAt) startPage.Reading = WatchStartPageAsync(startPage, startPage.Look!);
    }
    private async Task WatchStartPageAsync(StartPage start, Func<FieldPlace?> look)
    {
        var presses = insertion.Presses(); var calm = insertion.PageSettledFor(1_000);
        start.NextLookAt = insertion.Now + 1_000;
        if (await Task.Run(look) is not { } place) return;
        if (place != start.Place) start.MovedByItself = insertion.Presses() == start.Presses;
        // A click or key that opened nothing within a second is not the reason for a later change.
        else if (calm) start.Presses = presses;
    }

    /// <summary>The same for the moment when the draft is ready.</summary>
    private bool PageChangedByItself(DraftTarget field, FieldPlace place) =>
        insertion.Presses() == startPage.Presses && insertion.ReadPlace(field) is { } now && now != place;

    private bool IsOnStartPage(DraftTarget field, FieldPlace place) =>
        (startPage.InBox ? insertion.ReadPlace(field) : insertion.ReadPage(new(field.Window, field.OwnerProcessId))) == place;

    /// <summary>Why a finished draft stayed out of a box that still has the focus. Null for every other reason.</summary>
    private string? WhyKeptOut(FieldPlace? place, long? copiedAt) => place == null || !insertion.LastRefusedBeforeInput ? null
        : insertion.LastPageChanged ? place == FieldPlace.Unclear ? "PageUnclear" : "PageChanged"
        : MaybePasted(copiedAt) ? "MaybePasted" : null;

    // When every draft goes to the clipboard, a command key after that can be a paste by hand.
    private bool MaybePasted(long? copiedAt) => insertion.LastCommandAt > copiedAt;

    private static string? ExplainKeptOut(string? why) => why switch
    {
        "PageChanged" => "Sona no longer sees the page where you started. Another chat may be open now. So your draft stays in Sona.",
        "PageUnclear" => "Sona could not tell on which page or in which chat you started. So your draft stays in Sona.",
        "MaybePasted" => "You pressed a key after your draft was copied, so it may already be in your text box. It also stays in Sona.",
        _ => null
    };
}
