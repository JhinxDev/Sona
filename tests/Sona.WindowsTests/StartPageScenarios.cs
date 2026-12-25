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
        await BareStartPageAsync(world);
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
            world.Check(world.Detail.Contains("withheld") && world.Outcome != "PageChanged", name + ": Home says that the draft was pasted but not sent");

            // A slow app: the other chat opens after Sona's last look, but the shortcut is known at once.
            name = "Shortcut to another chat between paste and Enter" + (readable ? "" : ", in a box that cannot be read"); var pressed = false;
            paste = await world.DictateAsync(() =>
            {
                var pass = world.Paste.OnDelay!; world.Paste.Unreadable = !readable;
                world.Paste.OnDelay = ms => { pass(ms); if (world.Paste.Pastes > 0 && !pressed) { pressed = true; world.PressKey(ChatB, 100); } };
            }, enter: true, onPageRead: _ => { if (pressed) world.Pass(200); });
            world.Check(pressed && paste is { Pastes: 1, Enters: 0 } && world.Session == SessionState.Inserted && world.Notice.Title is "Draft pasted" or "Check the draft", name + ": Enter is held back too");
        }

        // The focus moved as well, so the reason is the one that everybody knows from before.
        foreach (var waits in new[] { false, true })
            foreach (var enter in new[] { false, true })
            {
                world.Settings.InsertOnReturn = waits;
                var name = "Another chat after a detour, without a click or key" + (enter ? ", finished with Enter" : "") + (waits ? ", with the waiting option" : "");
                var paste = await world.DictateAsync(() => { world.OpenPanel(); world.Page = ChatB; world.FocusBox(); }, enter: enter);
                world.Check(paste is { Pastes: 0, Enters: 0 } && world.Copied == Text | paste.Clipboard == Text && world.Outcome == (enter ? "PageChanged" : "FocusChanged") && !await world.WaitingAsync(), name + ": the same box is not enough");
            }
        world.Settings.InsertOnReturn = false;

        // Not every refusal is about the page.
        var left = await world.DictateAsync(() => world.Paste.OnSave = world.Leave, enter: true);
        world.Check(left is { Pastes: 0, Enters: 0 } && world.Copied == Text | left.Clipboard == Text && world.Outcome == "FocusChanged" && world.Notice == ("Draft copied", "Focus changed. Ctrl+V to paste.") && world.Detail.StartsWith("Focus"), "Another window right before the paste: the reason is the focus, as before");

        world.Settings.CopyOnInsertionFailure = false;
        var kept = await world.DictateAsync(() => world.Page = ChatB, enter: true);
        world.Check(kept.Pastes == 0 && world.Copied == "" && kept.Clipboard == "fixture prior clipboard" && world.Notice == ("Draft ready", "Page changed. Open to review."), "Without a recovery copy the notice still says that the page changed");
        world.Settings.CopyOnInsertionFailure = true;

        var direct = await world.DictateAsync(() => { world.Paste.CaptureFails = true; world.Page = ChatB; }, enter: true);
        world.Check(direct is { Pastes: 0, Unicodes: 0, Enters: 0 }, "Another chat while the clipboard is busy: the direct way in is closed too");
    }

    // Many apps open every new chat on their bare start page. It has no name, but leaving it shows.
    private static async Task BareStartPageAsync(World world)
    {
        foreach (var page in new[] { "https://chat.example.com/", "https://chat.example.com/?source=app" })
            foreach (var waits in new[] { false, true })
                foreach (var enter in new[] { false, true })
                {
                    world.Settings.InsertOnReturn = waits; world.Page = page;
                    var name = "Started on a bare start page" + (enter ? ", finished with Enter" : "") + (waits ? ", with the waiting option" : "");
                    var paste = await world.DictateAsync(() => { }, enter: enter, keepPage: true);
                    world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), name + ": goes in, as before");
                    world.Page = page;
                    // It is no proof either, so the draft never waits for it. The next new chat starts there too.
                    await KeptOutAsync(world, name + ", then a chat", await world.DictateAsync(() => { world.Click(ChatB, opensAfter: 250); world.Pass(5_000); }, enter: enter, keepPage: true));
                }
        world.Settings.InsertOnReturn = false;
    }

    private static async Task SameChatAsync(World world)
    {
        foreach (var page in new[] { ChatA, null })
            foreach (var enter in new[] { false, true })
            {
                var name = (page == null ? "App without a page" : "Same chat") + (enter ? ", finished with Enter" : "");
                async Task GoesInAsync(string when, Action whileSpeaking, int pause = 0, Func<Task>? transcribing = null)
                {
                    world.Page = page;
                    var paste = await world.DictateAsync(whileSpeaking, enter: enter, keepPage: true, transcribing: transcribing);
                    world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0) && paste.Payload == Text && world.Session == SessionState.Inserted && world.Notice.Title == "", name + ", " + when + ": as before");
                    world.Check(world.PauseBeforePaste == (page == null ? 0 : pause), name + ", " + when + ": " + (page == null || pause == 0 ? "without an extra pause" : "after half a second at most"));
                }
                await GoesInAsync("nothing pressed", () => { });
                await GoesInAsync("clicked early on", () => { world.Click(page ?? "", opensAfter: 1_000_000); world.Call("RecordingTick"); world.Pass(5_000); });
                await GoesInAsync("clicked right before the end", () => world.Click(page ?? "", opensAfter: 1_000_000), pause: 500);
                await GoesInAsync("typing until the end", () => { world.Type(); world.Paste.OnSave = world.Type; });
                await GoesInAsync("clicked while Sona worked on the text", () => { }, transcribing: async () =>
                {
                    world.Click(page ?? "", opensAfter: 1_000_000);
                    if (page != null) await world.ClickNoticedAsync();
                    world.Pass(1_000);
                });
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
                var paste = await world.DictateAsync(() => { }, laterInTheFirstSecond: () => { Press(); world.Page = ChatB; });
                world.Check(paste.Pastes == 0 && await world.WaitingAsync() == waits, name.Replace("first", "second") + ", then another chat: the draft belongs to the first one");
                world.Lock();
            }
        // Click a chat, start at once and click into its box. The chat was open before that second click.
        foreach (var waits in new[] { false, true })
            foreach (var enter in new[] { false, true })
            {
                world.Settings.InsertOnReturn = waits;
                var name = "Chat clicked right before the start, then a click into its box" + (enter ? ", finished with Enter" : "") + (waits ? ", with the waiting option" : "");
                var paste = await world.DictateAsync(() => { }, onPageRead: count => { if (count == 1) world.Page = ChatB; }, inTheFirstHalfSecond: () => world.Click(ChatB), enter: enter);
                world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), name + ": goes in");
                await KeptOutAsync(world, name + ", then another chat", await world.DictateAsync(() => { world.Pass(5_000); world.Click(ChatA); }, onPageRead: count => { if (count == 1) world.Page = ChatB; }, inTheFirstHalfSecond: () => world.Click(ChatB), enter: enter));
                paste = await world.DictateAsync(() => { world.Click(ChatA); world.Pass(5_000); world.Click(ChatB); world.Pass(5_000); }, onPageRead: count => { if (count == 1) world.Page = ChatB; },
                    inTheFirstHalfSecond: () => world.Click(ChatB), laterInTheFirstSecond: () => world.Click(ChatA), enter: enter);
                world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), name + ", then a look at another chat and back: goes in");
                // Which of the two clicks opened it?
                await KeptOutAsync(world, name + ", and the chat opens after that", await world.DictateAsync(() => { }, inTheFirstHalfSecond: () => world.Click(ChatB, opensAfter: 100), enter: enter), "PageUnclear");
            }
        world.Settings.InsertOnReturn = false;
        // The button of that click can still be down when the dictation starts. It is the same click.
        foreach (var enter in new[] { false, true })
        {
            var paste = await world.DictateAsync(() => { }, held: true, inTheFirstHalfSecond: () => world.Pressed = false, enter: enter);
            world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), "Mouse button still down at the start" + (enter ? ", finished with Enter" : "") + ": goes in");
            await KeptOutAsync(world, "Mouse button still down at the start, then another click" + (enter ? ", finished with Enter" : ""), await world.DictateAsync(() => { world.Pass(5_000); world.Click(ChatB); }, held: true, inTheFirstHalfSecond: () => world.Pressed = false, enter: enter));
        }
        // Nothing was pressed right before the start, so the chat on screen was the right one.
        foreach (var waits in new[] { false, true })
        {
            world.Settings.InsertOnReturn = waits;
            var paste = await world.DictateAsync(() => { }, settled: true, inTheFirstHalfSecond: () => world.Click(ChatB));
            world.Check(paste.Pastes == 0 && world.Outcome == (waits ? "WaitingForReturn" : "PageChanged"), "Calm start, then a click on another chat in the first second" + (waits ? ", with the waiting option" : "") + ": the draft belongs to the first one");
            world.Lock();
        }
        // A new chat gets its own address, or a chat clicked before the start opens very late. Nobody
        // comes back to the page that was there at the start, so the draft must not wait for it.
        world.Settings.InsertOnReturn = true;
        foreach (var enter in new[] { false, true })
            foreach (var settled in new[] { true, false })
            {
                var name = "The app changes its page by itself" + (settled ? "" : ", long after a click") + (enter ? ", finished with Enter" : "") + ", with the waiting option";
                await KeptOutAsync(world, name, await world.DictateAsync(() => { world.Pass(5_000); world.Type(); world.Page = ChatB; }, enter: enter, settled: settled));
                await KeptOutAsync(world, name + ", right before the paste", await world.DictateAsync(() => world.Paste.OnStage = () => world.Page = ChatB, enter: enter, settled: settled));
            }
        await MovedByItselfAsync(world);
        // Was that key meant for this chat, or for the one that was clicked before the start? So Sona is not sure.
        await KeptOutAsync(world, "Key in the first half second, then a chat that opens very late", await world.DictateAsync(() => { world.Pass(5_000); world.Page = ChatB; }, inTheFirstHalfSecond: () => world.PressKey()));
        // The same page may show up again when the app only failed to answer.
        var silent = await world.DictateAsync(() => world.FailingLooks = int.MaxValue);
        world.Check(silent.Pastes == 0 && await world.WaitingAsync(), "The app does not answer at the end, with the waiting option: the draft waits");
        world.FailingLooks = 0; world.Lock();
        world.Settings.InsertOnReturn = false;

        await SlowAppAsync(world);

        // Each look costs the app a little time, so there are only many of them while a chat may still be opening.
        foreach (var (page, settled, slow, looks) in new[] { (ChatA, true, 0, 3), (ChatA, false, 0, 7), (null, true, 0, 6), (null, false, 0, 6), (ChatA, false, 250, 3), (ChatA, false, 350, 3), (ChatA, false, 600, 3) })
        {
            var seen = 0; world.Page = page;
            await world.DictateAsync(() => seen = world.PagesRead, settled: settled, keepPage: true, onPageRead: _ => world.Pass(slow));
            world.Check(seen == looks, (page == null ? "App without a page" : "Same chat") + (settled ? ", calm start" : ", click right before the start") + (slow > 0 ? $", {slow} ms for each look" : "") + $": as few looks at the start as possible ({seen})");
        }

        // The recording is over before the second look. That look only matters when a click may still open something.
        foreach (var settled in new[] { true, false })
        {
            var name = "Very short dictation" + (settled ? "" : " right after a click");
            var hold = new TaskCompletionSource(); world.HoldLooks = hold.Task;
            var clock = Stopwatch.StartNew();
            var paste = await world.DictateAsync(() => { }, waitForPage: false, afterLooks: 1, settled: settled, whileTranscribing: () => { if (!settled) { world.Page = ChatB; hold.SetResult(); } }, enter: true);
            world.Check(paste is { Pastes: 1, Enters: 1 }, name + (settled ? ": goes in" : ": goes into the chat that was clicked"));
            world.Check(clock.ElapsedMilliseconds < 5_000, name + ": Sona does not wait for looks that change nothing");
            world.HoldLooks = null; hold.TrySetResult(); await world.PageReadAsync();
            world.Check(world.LaterLooks == (settled ? 0 : 5), name + (settled ? ": without a second look at the start" : ": Sona looks for half a second to be sure"));
        }
        // In a slow app those looks take their time. One look after that half second is enough.
        foreach (var slow in new[] { 250, 350, 600 })
        {
            var spoken = 0L; var saved = 0L;
            var paste = await world.DictateAsync(() => { spoken = world.Now; world.Paste.OnSave = () => saved = world.Now; }, waitForPage: false, afterLooks: 1, onPageRead: _ => world.Pass(slow), enter: true);
            world.Check(paste is { Pastes: 1, Enters: 1 }, $"Very short dictation right after a click, {slow} ms for each look: goes in");
            world.Check(saved - spoken < 1_000, $"Very short dictation right after a click, {slow} ms for each look: within a second ({saved - spoken} ms)");
            await world.PageReadAsync();
        }

        // Most desktop apps have no page address. There no later look can change anything, whatever was clicked before.
        foreach (var settled in new[] { true, false })
        {
            var name = "Very short dictation in an app without a page" + (settled ? "" : " right after a click");
            var hold = new TaskCompletionSource(); world.HoldLooks = hold.Task; world.Page = null;
            var clock = Stopwatch.StartNew();
            var paste = await world.DictateAsync(() => { }, keepPage: true, waitForPage: false, afterLooks: 1, settled: settled, enter: true);
            world.Check(paste is { Pastes: 1, Enters: 1 } && clock.ElapsedMilliseconds < 5_000, name + ": goes in at once");
            world.HoldLooks = null; hold.SetResult(); await world.PageReadAsync();
        }
    }

    // While the draft may wait, Sona watches whether the app leaves the start page by itself. What the owner
    // does after that says nothing about it any more.
    private static async Task MovedByItselfAsync(World world)
    {
        world.Settings.InsertOnReturn = true;
        async Task PassAsync(int seconds) { for (var i = 0; i < seconds * 10; i++) { world.Pass(100); world.Call("RecordingTick"); await world.PageReadAsync(); } }
        foreach (var enter in new[] { false, true })
            foreach (var clicked in new[] { false, true })
                foreach (var (then, act) in new (string, Action)[] { ("a click into its box", () => world.Click(ChatB)), ("a key", () => world.PressKey()), ("another app", world.Leave), ("Settings", world.OpenPanel) })
                {
                    var name = "The app changes its page by itself" + (clicked ? ", long after a click that opened nothing" : "") + ", then " + then + (enter ? ", finished with Enter" : "");
                    var paste = await world.DictateAsync(() => { }, enter: enter, transcribing: async () =>
                    {
                        await PassAsync(2);
                        if (clicked) { world.Click(ChatA); await PassAsync(3); }
                        world.Page = ChatB; await PassAsync(2); act(); await PassAsync(1);
                    });
                    world.Check(paste is { Pastes: 0, Enters: 0 } && !await world.WaitingAsync() && world.Draft == Text && world.Copied == Text | paste.Clipboard == Text && world.Notice.Title == "Draft copied",
                        name + ": nobody comes back to the old page, so the draft does not wait for it");
                }
        // The same with the owner's own click. Some apps open a chat only after a while.
        foreach (var enter in new[] { false, true })
            foreach (var opensAfter in new[] { 0, 300, 900 })
                foreach (var later in new[] { 0, 1, 5 })
                {
                    // The draft is in the first chat before such a slow app opens the other one.
                    if (opensAfter == 900 && later == 0) continue;
                    var paste = await world.DictateAsync(() => { }, enter: enter, transcribing: async () => { await PassAsync(4); world.Click(ChatB, opensAfter); await PassAsync(later); });
                    var name = $"Another chat opens {opensAfter} ms after a click, {later} s before the end" + (enter ? ", finished with Enter" : "");
                    world.Check(paste.Pastes == 0 && await world.WaitingAsync(), name + ": the draft waits");
                    world.Return(); await world.LookAsync(2_000);
                    world.Check(paste is { Pastes: 1, Enters: 0 } && world.Session == SessionState.Inserted, name + ": and goes in after the return");
                }
        // It only watches for a draft that may wait.
        foreach (var waits in new[] { false, true })
        {
            world.Settings.InsertOnReturn = waits; var before = 0; var after = 0;
            await world.DictateAsync(() => { }, transcribing: async () => { before = world.PagesRead; await PassAsync(5); after = world.PagesRead; });
            world.Check(waits ? after - before is >= 4 and <= 6 : after == before, waits ? $"Sona looks once a second while the draft may wait ({after - before} in 5 s)" : "Without the waiting option Sona does not look again before the end");
        }
        world.Settings.InsertOnReturn = true;
    }

    // The app needs a while to say which page it shows.
    private static async Task SlowAppAsync(World world)
    {
        foreach (var waits in new[] { false, true })
            foreach (var enter in new[] { false, true })
            {
                world.Settings.InsertOnReturn = waits;
                var end = (enter ? ", finished with Enter" : "") + (waits ? ", with the waiting option" : "");
                using var answers = new ManualResetEventSlim();
                Task<EnterDeliveryFixture.FakeDelivery> DictateSlowlyAsync(Action whileSpeaking, bool inTime, int slowLook = 1)
                {
                    answers.Reset();
                    return world.DictateAsync(whileSpeaking, enter: enter, waitForPage: false, afterLooks: slowLook, failingLooks: slowLook - 1, settled: true,
                        onPageRead: count => { if (count == slowLook) answers.Wait(5_000); },
                        whileTranscribing: () => { if (inTime) _ = Task.Delay(100).ContinueWith(_ => answers.Set()); });
                }
                var paste = await DictateSlowlyAsync(() => { }, inTime: true);
                world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), "Slow app" + end + ": Sona waits for the answer, then the draft goes in");
                await KeptOutAsync(world, "Slow app, and a click before it answers" + end, await DictateSlowlyAsync(() => world.Click(ChatB), inTime: true), "PageUnclear");
                await KeptOutAsync(world, "Slow app that answers the second look, and a click before that" + end, await DictateSlowlyAsync(() => world.Click(ChatB), inTime: true, slowLook: 3), "PageUnclear");
                world.PageReadLimit = 50;
                await KeptOutAsync(world, "App that does not answer" + end, await DictateSlowlyAsync(() => { }, inTime: false), "PageUnclear");
                answers.Set(); await world.PageReadAsync(); world.PageReadLimit = 10_000;

                // The first look came too soon after a click to count.
                var hold = new TaskCompletionSource(); world.HoldLooks = hold.Task; world.PageReadLimit = 50;
                await KeptOutAsync(world, "App that only answers the first look" + end, await world.DictateAsync(() => { }, enter: enter, waitForPage: false, afterLooks: 1), "PageUnclear");
                world.HoldLooks = null; hold.SetResult(); await world.PageReadAsync(); world.PageReadLimit = 10_000;

                // Between two slow looks, the chat that was clicked before the start can open and close again.
                await KeptOutAsync(world, "Slow app, with a click right before the start and another one in the first half second" + end,
                    await world.DictateAsync(() => { }, onPageRead: _ => world.Pass(150), inTheFirstHalfSecond: () => world.Click(ChatA), enter: enter), "PageUnclear");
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
                await KeptOutAsync(world, name + ", then another chat", await world.DictateAsync(() => { world.Click(ChatB); world.FocusBox(); }, enter: enter, outside: true));
                await KeptOutAsync(world, name + ", then another chat during the first look", await world.DictateAsync(world.FocusBox, onPageRead: count => { if (count == 1) world.Click(ChatB); }, enter: enter, outside: true, settled: true));
                foreach (var page in new[] { null, "https://chat.example.com/inbox" })
                {
                    world.Page = page;
                    paste = await world.DictateAsync(world.FocusBox, enter: enter, outside: true, keepPage: true);
                    world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), name + (page == null ? ", in an app without a page" : ", on a page without its own ID") + ": as before");
                }
                // The click that shows Sona the page is the one into the box, so the owner chose that box after the start.
                foreach (var when in new[] { "during the first look", "during the first look of a slow app", "in the first half second", "in the first second" })
                {
                    var slow = when.EndsWith("slow app");
                    void ClickIntoTheBox() { world.Click(ChatA); world.FocusBox(); }
                    Task<EnterDeliveryFixture.FakeDelivery> DictateFromTheFrameAsync(Action whileSpeaking) => world.DictateAsync(whileSpeaking,
                        onPageRead: count => { if (count == 1 && when.StartsWith("during the first look")) world.OnScreen(ClickIntoTheBox); if (slow) world.Pass(150); },
                        inTheFirstHalfSecond: when == "in the first half second" ? ClickIntoTheBox : null, laterInTheFirstSecond: when == "in the first second" ? ClickIntoTheBox : null, enter: enter, outside: true, settled: !slow);
                    var from = name + ", on the window frame, with a click into the box " + when;
                    world.OnTheFrame = true;
                    paste = await DictateFromTheFrameAsync(() => { });
                    world.Check(paste.Pastes == 1 && paste.Enters == (enter ? 1 : 0), from + ": as before");
                    await KeptOutAsync(world, from + ", then another chat", await DictateFromTheFrameAsync(() => world.Click(ChatB)));
                    world.OnTheFrame = false;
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
