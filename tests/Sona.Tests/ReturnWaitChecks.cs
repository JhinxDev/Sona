using Sona.Core;

internal static class ReturnWaitChecks
{
    internal static void Run(Action<bool, string> check)
    {
        Timing(check);
        Places(check);
        var saved = new Preferences { InsertOnReturn = true };
        check(!new Preferences().InsertOnReturn && saved.Clone().InsertOnReturn && !saved.GeneralSettingsEqual(new Preferences()),
            "Waiting for the text box is off by default and counts as a changed setting");
        using var patch = System.Text.Json.JsonDocument.Parse("{\"insertOnReturn\":true}");
        check(AgentSettings.Apply(new Preferences(), patch.RootElement).InsertOnReturn &&
            System.Text.Json.JsonSerializer.Serialize(AgentSettings.View(saved), AgentProtocol.Json).Contains("\"insertOnReturn\":true"),
            "Agents can read and change the waiting setting");
    }

    private static void Timing(Action<bool, string> check)
    {
        const long start = 1_000_000;
        // Back in the window, focus settled and nothing pressed for a long time.
        var ready = new ReturnReading(start + 10_000, WindowOpen: true, WindowInFront: true, FocusEpoch: 7, FocusChangedAt: start, LastPressAt: 0);
        ReturnStep Once(ReturnReading reading) => new ReturnWait(start).Observe(reading);

        check(Once(ready) == ReturnStep.Check, "A settled window in front is worth a look");
        check(Once(ready with { WindowInFront = false }) == ReturnStep.Wait, "Another window in front only waits");
        check(Once(ready with { FocusChangedAt = ready.Now - ReturnWait.SettleMilliseconds + 1 }) == ReturnStep.Wait &&
            Once(ready with { FocusChangedAt = ready.Now - ReturnWait.SettleMilliseconds }) == ReturnStep.Check, "Focus has to settle first");
        check(Once(ready with { LastPressAt = ready.Now - ReturnWait.PressPauseMilliseconds + 1 }) == ReturnStep.Wait &&
            Once(ready with { LastPressAt = ready.Now - ReturnWait.PressPauseMilliseconds }) == ReturnStep.Check, "Typing always comes first");

        var held = new ReturnWait(start);
        check(held.Observe(ready with { LastPressAt = ready.Now }) == ReturnStep.Wait &&
            held.Observe(ready with { Now = ready.Now + ReturnWait.PressPauseMilliseconds - 1 }) == ReturnStep.Wait &&
            held.Observe(ready with { Now = ready.Now + ReturnWait.PressPauseMilliseconds }) == ReturnStep.Check,
            "A held key or mouse button counts until shortly after it is let go");

        check(Once(ready with { Now = start + ReturnWait.LimitMilliseconds - 1 }) == ReturnStep.Check &&
            Once(ready with { Now = start + ReturnWait.LimitMilliseconds }) == ReturnStep.TimedOut &&
            Once(ready with { Now = start + ReturnWait.LimitMilliseconds, WindowInFront = false }) == ReturnStep.TimedOut &&
            ReturnWait.LimitMilliseconds == 180_000, "Waiting ends after three minutes, wherever the owner is");
        check(Once(ready with { WindowOpen = false }) == ReturnStep.WindowClosed &&
            Once(ready with { WindowOpen = false, Now = start + ReturnWait.LimitMilliseconds }) == ReturnStep.WindowClosed, "A closed window ends the wait at once");

        // The first failed look waits one second, then two, four and at most eight.
        var again = new ReturnWait(start); var now = ready.Now; var pauses = new List<long>();
        for (var i = 0; i < 6; i++)
        {
            check(again.Observe(ready with { Now = now }) == ReturnStep.Check, "Failed look " + i + " is followed by another one");
            again.NotProven(now);
            var pause = 1L; while (again.Observe(ready with { Now = now + pause }) == ReturnStep.Wait) pause++;
            pauses.Add(pause); now += pause;
        }
        check(pauses.SequenceEqual([1_000L, 2_000, 4_000, 8_000, 8_000, 8_000]), "Sona looks less and less often at a box it cannot prove");
        again.NotProven(now);
        check(again.Observe(ready with { Now = now + 1 }) == ReturnStep.Wait && again.Observe(ready with { Now = now + 1, FocusEpoch = 8 }) == ReturnStep.Check,
            "A focus change earns a fresh look right away");
        // Claude opens another chat in the same box without any focus change.
        again.NotProven(now + 1);
        check(again.Observe(ready with { Now = now + 100, FocusEpoch = 8, LastPressAt = now + 100 }) == ReturnStep.Wait &&
            again.Observe(ready with { Now = now + 100 + ReturnWait.PressPauseMilliseconds, FocusEpoch = 8 }) == ReturnStep.Check,
            "A click earns a fresh look once it had time to take effect");

        var refused = new ReturnWait(start);
        check(refused.Observe(ready) == ReturnStep.Check && refused.Refused(ready.Now) && refused.Observe(ready) == ReturnStep.Wait &&
            refused.Refused(ready.Now) && !refused.Refused(ready.Now), "Three refused insertions end the attempts, with a pause between them");
    }

    private static void Places(Action<bool, string> check)
    {
        static FieldPlace? At(string? address, string? title = "Chat", string? label = "Message") => FieldPlace.From([new(address, title)], label);
        const string chat = "https://claude.ai/epitaxy/local_1f0c6f2e-1111-4a5b-9c3d-222222222222";

        check(At(chat) is { } place && place == At(chat) && place.GetHashCode() == At(chat)!.GetHashCode(), "The same page gives the same proof");
        check(At(chat) != At(chat.Replace("2222", "3333")), "Another chat in the same box is another place");
        check(At(chat) == At(chat, "(2) New answer", "Reply to Claude"), "An address that names the chat does not depend on titles or hints that change");
        check(At(chat) == At(chat + "#") && At(chat) != At(chat + "#settings/general"), "Settings opened over a chat is another place until it closes");

        check(At("https://discord.com/channels/@me/123456789012345678") != At("https://discord.com/channels/@me/123456789012345679"), "Numbers in an address tell chats apart");
        check(At("https://mail.example.com/mail/u/0/#inbox/FMfcgzQXJWDsKwZtNbhGkLpQrSvTxYzB", "Hello") == At("https://mail.example.com/mail/u/0/#inbox/FMfcgzQXJWDsKwZtNbhGkLpQrSvTxYzB", "Re: Hello"),
            "The part after # can name the page as well");
        // The number of a workspace or account is the same for every chat in it.
        foreach (var shared in new[] { "https://app.example.com/client/T0123ABCD/activity", "https://chat.example.com/v2/?tenantId=4f1c0f6e-1111-4a5b-9c3d-000000000001", "https://chat.example.com/app#/T0123ABCD/activity?user=T0123ABCD" })
            check(At(shared, "Alice", "Message Alice") is { } alice && alice != At(shared, "Bob", "Message Alice") && alice != At(shared, "Alice", "Message Bob") && alice == At(shared, "Alice", "Message Alice"),
                "A number that names no chat needs the page title and the box name too");
        check(At("https://discord.com/channels/@me", "Discord | Friends") is { } friends && friends != At("https://discord.com/channels/@me", "Discord | Someone"),
            "A shared address needs the page title too");
        check(At("https://mail.example.com/inbox", "Inbox") == At("https://mail.example.com/inbox", "● (3) Inbox") && At("https://mail.example.com/inbox", "Inbox (12)") == At("https://mail.example.com/inbox", "Inbox"),
            "Unread counters and status marks do not count as another page");
        check(At("https://mail.example.com/inbox", "Inbox (1,234)") == At("https://mail.example.com/inbox", "Inbox (1,235)") && At("https://mail.example.com/inbox", "(99+) Inbox") == At("https://mail.example.com/inbox", "Inbox (12\u00A0345)") &&
            At("https://mail.example.com/inbox", "Inbox (work)") != At("https://mail.example.com/inbox", "Inbox (home)"), "Long counters do not count either, but words in brackets do");
        check(At("https://mail.example.com/inbox", "Inbox", "Search") != At("https://mail.example.com/inbox", "Inbox", "Message"), "A shared address needs the name of the box too");

        foreach (var bare in new[] { "https://web.example.com/", "https://web.example.com", "https://web.example.com/#", "https://web.example.com/#/", "https://web.example.com/?source=app" })
            check(At(bare, "Alice") is { IsProof: false } start && start == At(bare, "Bob", "Reply") && start != At("https://web.example.com/c/4f1c0f6e-1111-4a5b", "Alice") && start != At("https://web.example.com/inbox", "Alice"),
                "A bare start page proves no chat, because messengers keep it for every chat. But it shows when another page is open");
        check(At("https://web.example.com/inbox", "  (4) ") is { IsProof: false } untitled && untitled == At("https://web.example.com/inbox", null) && untitled != At("https://web.example.com/sent", null),
            "Neither does a shared address without a title");
        check(At(chat)!.IsProof && At("https://mail.example.com/inbox", "Inbox")!.IsProof && !FieldPlace.Unclear.IsProof, "Every other page can prove the chat");
        check(At(null) == null && At("") == null && At("about:blank") == null && At("claude-ui://bundle/main_window/index.html") == null && At("C:\\Notes\\12345678.txt") == null &&
            FieldPlace.From([], "Message") == null, "Without a web address there is no proof");

        FieldPage shell = new("claude-ui://bundle/main_window/index.html", "Claude"), frame = new("about:blank", "");
        check(FieldPlace.From([new(chat, "Chat"), shell], "Message") is { } inApp && inApp == FieldPlace.From([new(chat, "Renamed"), shell], "Message") &&
            inApp != FieldPlace.From([new(chat.Replace("2222", "3333"), "Chat"), shell], "Message"), "A chat inside an app window is proven by its own address");
        check(FieldPlace.From([frame, new(chat, "Chat")], "Editor") is { } inFrame && inFrame != FieldPlace.From([new("https://ads.example.com/", ""), new(chat, "Chat")], "Editor"),
            "Every document around the box has to match");

        check(FieldPlace.FromPage([frame, new(chat, "Chat"), shell]) is { } alone && alone == FieldPlace.FromPage([new(chat, "Renamed")]) && alone != FieldPlace.FromPage([new(chat.Replace("2222", "3333"), "Chat")]),
            "Outside a text box, only the web page itself counts");
        check(FieldPlace.FromPage([new("https://mail.example.com/inbox", "Inbox")]) is { } mail && mail != FieldPlace.FromPage([new("https://mail.example.com/inbox", "Sent")]) && FieldPlace.FromPage([]) == null && FieldPlace.FromPage([shell]) == null,
            "There, a shared address needs the title too, and no web page is no proof");
        check(FieldPlace.Unclear == FieldPlace.Unclear && At(chat) != FieldPlace.Unclear && FieldPlace.FromPage([new(chat, "Chat")]) != FieldPlace.Unclear, "An unclear start matches no page");

        var shown = At(chat)!.ToString();
        check(shown == "FieldPlace" && !System.Text.Json.JsonSerializer.Serialize(At(chat)).Contains("claude", StringComparison.OrdinalIgnoreCase),
            "A proof never shows the address it came from");
    }
}
