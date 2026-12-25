using System.Diagnostics;
using Sona.App;
using Sona.App.Windows;
using Sona.Core;

/// <summary>
/// One text box can serve every chat of an app. So no dictation may land in, or be sent
/// to, another chat than the one where it started, also with the waiting option off.
/// </summary>
internal static partial class InsertOnReturnFixture
{
    private static readonly (string, string) PageNotice = ("Draft copied", "Page changed. Ctrl+V to paste.");

    private static async Task EveryDictationAsync(World world)
    {
        world.Settings.InsertOnReturn = false;
        await OtherChatAsync(world);
        await SameChatAsync(world);
        await FirstSecondAsync(world);
        await OutsideABoxAsync(world);
        await CopiedAndPastedByHandAsync(world);
        await WithoutInsertionAsync(world);
        world.Settings.InsertOnReturn = true;
    }

    private static async Task KeptOutAsync(World world, string name, EnterDeliveryFixture.FakeDelivery paste, string outcome = "PageChanged")
    {
        world.Check(paste is { Pastes: 0, Enters: 0, Unicodes: 0 } && world.Typed.Count == 0, name + ": nothing goes in and nothing is sent");
        world.Check(world.Session == SessionState.Ready && world.Draft == Text && !await world.WaitingAsync() && world.Outcome == outcome && world.Retained == outcome, name + ": the draft stays in Sona, with the reason");
        world.Check(world.Copied == Text || paste.Clipboard == Text, name + ": the usual recovery copy follows");
        world.Check(world.Notice == (outcome == "PageChanged" ? PageNotice : ("Draft copied", "Page unclear. Ctrl+V to paste.")), name + ": and a notice says why");
    }

    private static async Task OtherChatAsync(World world)
    {
        foreach (var enter in new[] { false, true })
            foreach (var typed in enter ? [false] : new[] { false, true })
            {
                var end = (enter ? ", finished with Enter" : "") + (typed ? ", typed instead of pasted" : "");
                world.Settings.PasteCompletedDraft = !typed;
                // The app shows the other chat a moment later, and nothing tells Windows about it.
                await KeptOutAsync(world, "Another chat opened by click" + end, await world.DictateAsync(() => { world.Click(ChatB, opensAfter: 250); world.Pass(5_000); }, enter: enter));
                await KeptOutAsync(world, "Another chat opened by key" + end, await world.DictateAsync(() => { world.PressKey(ChatB, opensAfter: 250); world.Pass(5_000); }, enter: enter));
                await KeptOutAsync(world, "Another chat clicked right before the end" + end, await world.DictateAsync(() => world.Click(ChatB, opensAfter: 250), enter: enter));
                await KeptOutAsync(world, "Another chat picked by key right before the end" + end, await world.DictateAsync(() => world.PressKey(ChatB, opensAfter: 250), enter: enter));
                await KeptOutAsync(world, "Another chat opened without a click or key" + end, await world.DictateAsync(() => world.Page = ChatB, enter: enter));
                await KeptOutAsync(world, "Another chat clicked while Sona transcribes" + end, await world.DictateAsync(() => { }, enter: enter, whileTranscribing: () => { world.Click(ChatB, opensAfter: 250); world.Pass(100); }));
            }
        world.Settings.PasteCompletedDraft = true;
        world.Check(world.Detail.StartsWith("Sona no longer sees the page where you started. Another chat may be open now."), "Home explains why the draft stayed");

        foreach (var staged in new[] { false, true })
        {
            var name = "Another chat right before the paste" + (staged ? ", with the draft already on the clipboard" : "");
            var paste = await world.DictateAsync(() => { if (staged) world.Paste.OnStage = () => world.Page = ChatB; else world.Paste.OnSave = () => world.Page = ChatB; }, enter: true);
            await KeptOutAsync(world, name, paste);
        }
        foreach (var readable in new[] { true, false })
        {
            var name = "Another chat between paste and Enter" + (readable ? "" : ", in a box that cannot be read");
            var paste = await world.DictateAsync(() => { world.Paste.Unreadable = !readable; world.Paste.AfterPaste = () => world.Page = ChatB; }, enter: true);
            world.Check(paste is { Pastes: 1, Enters: 0 } && world.Session == SessionState.Inserted && world.Notice.Title is "Draft pasted" or "Check the draft", name + ": Enter is held back, and a notice asks for a look");
        }

        // The focus moved as well, so the reason is the one that everybody knows from before.
        foreach (var enter in new[] { false, true })
        {
            var name = "Another chat after a detour" + (enter ? ", finished with Enter" : "");
            var paste = await world.DictateAsync(() => { world.OpenPanel(); world.Page = ChatB; world.FocusBox(); }, enter: enter);
            world.Check(paste is { Pastes: 0, Enters: 0 } && world.Copied == Text | paste.Clipboard == Text && world.Outcome == (enter ? "PageChanged" : "FocusChanged"), name + ": the same box is not enough");
        }

        world.Settings.CopyOnInsertionFailure = false;
        var kept = await world.DictateAsync(() => world.Page = ChatB, enter: true);
        world.Check(kept.Pastes == 0 && world.Copied == "" && kept.Clipboard == "fixture prior clipboard" && world.Notice == ("Draft ready", "Page changed. Open to review."), "Without a recovery copy the notice still says that the page changed");
        world.Settings.CopyOnInsertionFailure = true;

        var direct = await world.DictateAsync(() => { world.Paste.CaptureFails = true; world.Page = ChatB; }, enter: true);
        world.Check(direct is { Pastes: 0, Unicodes: 0, Enters: 0 }, "Another chat while the clipboard is busy: the direct way in is closed too");
    }

    private static async Task SameChatAsync(World world)
    {
        foreach (var page in new[] { ChatA, null })
            foreach (var enter in new[] { false, true })
            {
                var name = (page == null ? "App without a page" : "Same chat") + (enter ? ", finished with Enter" : "");
                async Task GoesInAsync(string when, Action whileSpeaking, int pause = 0)
                {
                    world.Page = page;
                    var paste = await world.DictateAsync(whileSpeaking, enter: enter, keepPage: true);
                    world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0) && paste.Payload == Text && world.Session == SessionState.Inserted && world.Notice.Title == "", name + ", " + when + ": as before");
                    world.Check(world.PauseBeforePaste == (page == null ? 0 : pause), name + ", " + when + ": " + (page == null || pause == 0 ? "without an extra pause" : "after half a second at most"));
                }
                await GoesInAsync("nothing pressed", () => { });
                await GoesInAsync("clicked early on", () => { world.Click(page ?? "", opensAfter: 1_000_000); world.Call("RecordingTick"); world.Pass(5_000); });
                await GoesInAsync("clicked right before the end", () => world.Click(page ?? "", opensAfter: 1_000_000), pause: 500);
                await GoesInAsync("typing until the end", () => { world.Type(); world.Paste.OnSave = world.Type; });
                await GoesInAsync("a detour into Settings", () => { world.OpenPanel(); world.Page = page == null ? null : page + "#settings/general"; world.Pass(3_000); world.Page = page; world.FocusBox(); world.Pass(3_000); });
            }

        world.Settings.PasteCompletedDraft = false;
        var typed = await world.DictateAsync(() => { });
        world.Check(world.Typed.SequenceEqual([Text]) && typed.Pastes == 0 && world.Session == SessionState.Inserted, "Same chat, typed instead of pasted: as before");
        world.Settings.PasteCompletedDraft = true;

        var busy = await world.DictateAsync(() => world.FailingLooks = 1, enter: true);
        world.Check(busy is { Pastes: 1, Enters: 1 }, "Same chat, one look fails at the end: Sona looks again");
        busy = await world.DictateAsync(() => world.FailingLooks = int.MaxValue, enter: true);
        world.Check(busy is { Pastes: 0, Enters: 0 }, "Same chat, but the page cannot be read any more: the draft stays in Sona");
        world.FailingLooks = 0;
    }

    // The chat that was clicked right before the start may still be opening.
    private static async Task FirstSecondAsync(World world)
    {
        foreach (var looks in new[] { 1, 2 })
        {
            var name = "Chat still opening at look " + looks;
            var paste = await world.DictateAsync(() => { }, onPageRead: count => { if (count == looks) world.Page = ChatB; }, enter: true);
            world.Check(paste is { Pastes: 1, Enters: 1 }, name + ": the draft belongs into the one that was clicked");
            paste = await world.DictateAsync(() => { world.Page = ChatA; }, onPageRead: count => { if (count == looks) world.Page = ChatB; }, enter: true);
            await KeptOutAsync(world, name + ", and then back to the earlier one", paste);
        }

        foreach (var waits in new[] { false, true })
            foreach (var byKey in new[] { false, true })
            {
                world.Settings.InsertOnReturn = waits;
                void Press() { if (byKey) world.PressKey(); else world.Click(world.Page!); }
                var name = (byKey ? "Key" : "Click") + " in the first half second" + (waits ? ", with the waiting option" : "");
                // Was the other chat on its way already, or did this open it?
                await KeptOutAsync(world, name + ", then another chat", await world.DictateAsync(() => { }, onPageRead: count => { if (count == 1) { Press(); world.Page = ChatB; } }, enter: true), "PageUnclear");
                await KeptOutAsync(world, name + ", after a look that failed", await world.DictateAsync(() => { }, failingLooks: 2, onPageRead: count => { if (count == 1) Press(); }, enter: true), "PageUnclear");
                await KeptOutAsync(world, name + ", during a slow first look", await world.DictateAsync(() => { }, onPageRead: count => { if (count == 1) Press(); }, enter: true, settled: true), "PageUnclear");
                var paste = await world.DictateAsync(() => { }, onPageRead: count => { if (count == 2) { Press(); world.Page = ChatB; } });
                world.Check(paste.Pastes == 0 && await world.WaitingAsync() == waits, name.Replace("first", "second") + ", then another chat: the draft belongs to the first one");
                world.Lock();
            }
        world.Settings.InsertOnReturn = false;

        await SlowAppAsync(world);

        // The recording is over before the second look. That look only matters when a click may still open something.
        foreach (var settled in new[] { true, false })
        {
            var name = "Very short dictation" + (settled ? "" : " right after a click");
            var hold = new TaskCompletionSource(); world.HoldLooks = hold.Task;
            var clock = Stopwatch.StartNew();
            var paste = await world.DictateAsync(() => { }, waitForPage: false, settled: settled, whileTranscribing: () => { if (!settled) { world.Page = ChatB; hold.SetResult(); } }, enter: true);
            world.Check(paste is { Pastes: 1, Enters: 1 }, name + (settled ? ": goes in" : ": goes into the chat that was clicked"));
            world.Check(clock.ElapsedMilliseconds < 5_000, name + ": Sona does not wait for looks that change nothing");
            world.HoldLooks = null; hold.TrySetResult(); await world.PageReadAsync();
            world.Check(world.LaterLooks == (settled ? 0 : 1), name + (settled ? ": without a second look at the start" : ": Sona takes half a second to be sure"));
        }
    }

    // The app needs a while to say which page it shows.
    private static async Task SlowAppAsync(World world)
    {
        foreach (var waits in new[] { false, true })
            foreach (var enter in new[] { false, true })
            {
                world.Settings.InsertOnReturn = waits;
                var end = (enter ? ", finished with Enter" : "") + (waits ? ", with the waiting option" : "");
                using var asked = new ManualResetEventSlim(); using var answers = new ManualResetEventSlim();
                Task<EnterDeliveryFixture.FakeDelivery> DictateSlowlyAsync(Action whileSpeaking, bool inTime)
                {
                    asked.Reset(); answers.Reset();
                    return world.DictateAsync(() => { asked.Wait(5_000); whileSpeaking(); }, enter: enter, waitForPage: false, settled: true,
                        onPageRead: count => { if (count != 1) return; asked.Set(); answers.Wait(5_000); },
                        whileTranscribing: () => { if (inTime) _ = Task.Delay(100).ContinueWith(_ => answers.Set()); });
                }
                var paste = await DictateSlowlyAsync(() => { }, inTime: true);
                world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), "Slow app" + end + ": Sona waits for the answer, then the draft goes in");
                await KeptOutAsync(world, "Slow app, and a click before it answers" + end, await DictateSlowlyAsync(() => world.Click(ChatB), inTime: true), "PageUnclear");
                world.PageReadLimit = 50;
                await KeptOutAsync(world, "App that does not answer" + end, await DictateSlowlyAsync(() => { }, inTime: false), "PageUnclear");
                answers.Set(); await world.PageReadAsync(); world.PageReadLimit = 10_000;
            }
        world.Settings.InsertOnReturn = false;
        world.Check(world.Detail.StartsWith("Sona could not tell on which page or in which chat you started."), "Home explains that the page was not clear");
    }

    // Some apps show their text box only at the end. Then the page in front has to be the same.
    private static async Task OutsideABoxAsync(World world)
    {
        foreach (var waits in new[] { false, true })
            foreach (var enter in new[] { false, true })
            {
                world.Settings.InsertOnReturn = waits;
                var name = "Started outside a text box" + (enter ? ", finished with Enter" : "") + (waits ? ", with the waiting option" : "");
                var paste = await world.DictateAsync(world.FocusBox, enter: enter, outside: true);
                world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), name + ": goes into the box of the same chat, as before");
                await KeptOutAsync(world, name + ", then another chat", await world.DictateAsync(() => { world.Page = ChatB; world.FocusBox(); }, enter: enter, outside: true));
                foreach (var page in new[] { null, "https://chat.example.com/inbox" })
                {
                    world.Page = page;
                    paste = await world.DictateAsync(world.FocusBox, enter: enter, outside: true, keepPage: true);
                    world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), name + (page == null ? ", in an app without a page" : ", on a page without its own ID") + ": as before");
                }
            }
        world.Settings.InsertOnReturn = false;
    }

    // "Always replace the clipboard" puts the draft there first. During a pause the owner could paste it.
    private static async Task CopiedAndPastedByHandAsync(World world)
    {
        world.Settings.CopyToClipboard = true;
        foreach (var typed in new[] { false, true })
        {
            var name = "Pasted by hand while Sona waits for a click to take effect" + (typed ? ", typed instead of pasted" : "");
            world.Settings.PasteCompletedDraft = !typed;
            var paste = await world.DictateAsync(() =>
            {
                var pause = world.Paste.OnDelay!; var pauses = 0; world.Click(ChatA);
                world.Paste.OnDelay = milliseconds => { pause(milliseconds); if (++pauses == 5) world.PressKey(); };
            });
            world.Check(paste.Pastes == 0 && world.Typed.Count == 0 && world.Outcome == "MaybePasted" && world.Notice == ("Check the draft", "Look before pasting again."), name + ": it does not go in twice, and a notice says so");
            paste = await world.DictateAsync(() => { world.PressKey(); world.Pass(300); });
            world.Check(paste.Pastes + world.Typed.Count == 1, name + ": a key before the draft was copied does not count");
        }
        world.Settings.PasteCompletedDraft = true;
        world.Settings.CopyToClipboard = false;
    }

    private static async Task WithoutInsertionAsync(World world)
    {
        world.Settings.AutoInsert = false;
        var paste = await world.DictateAsync(() => { }, enter: true);
        world.Check(paste is { Pastes: 1, Enters: 1 }, "Automatic insertion off, finished with Enter: goes in and is sent, as before");
        await KeptOutAsync(world, "Automatic insertion off, finished with Enter in another chat", await world.DictateAsync(() => world.Page = ChatB, enter: true));
        world.Settings.EnterToSend = false;
        paste = await world.DictateAsync(() => world.Page = ChatB);
        world.Check(paste.Pastes == 0 && world.PagesRead == 0 && world.Outcome == "RetainedForReview", "Automatic insertion and Enter both off: no page is ever read");
        world.Settings.AutoInsert = world.Settings.EnterToSend = true;
    }
}
