using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Sona.App.Windows;
using Sona.Core;

/// <summary>
/// What Sona reads from Windows while a draft waits. The scenario fixture pretends all
/// of it, so here the real readers look at real controls in a window that is never shown.
/// </summary>
internal static class ReturnReaderChecks
{
    private const string ChatA = "https://chat.example.com/c/1f0c6f2e-aaaa-4a5b", ChatB = "https://chat.example.com/c/1f0c6f2e-bbbb-4a5b";

    public static int Run()
    {
        var count = 0;
        void Check(bool ok, string name) { if (!ok) throw new Exception(name); count++; }
        Boxes(Check);
        Clicks(Check);
        Keys(Check);
        return count;
    }

    private static void Boxes(Action<bool, string> check)
    {
        using var app = new HiddenApp();
        var field = app.Find(ControlType.Edit);
        FieldPlace? Place() => Insertion.PlaceOf(field, app.Window);
        FieldPlace? Expected(string address, string title = "Chat", string label = "Message") => FieldPlace.From([new(address, title), new("app://shell/", "App")], label);

        check(Place() is { } first && first == Expected(ChatA), "The reader finds every page around the box");
        app.Set(() => app.Chat.Address = ChatB);
        check(Place() == Expected(ChatB) && Place() != Expected(ChatA), "Another chat around the same box is noticed");
        app.Set(() => { app.Chat.Address = "https://mail.example.com/inbox"; app.Chat.Title = "Inbox"; });
        check(Place() is { } inbox && inbox == Expected("https://mail.example.com/inbox", "Inbox"), "The reader finds the title of the page and the name of the box");
        app.Set(() => app.Box.Text = "Other words in the box."); check(Place() == Expected("https://mail.example.com/inbox", "Inbox"), "Words in the box do not count");
        app.Set(() => { app.Chat.Address = ChatA; app.Shell.Address = "Private words in an editor."; app.Shell.Editable = true; });
        check(Place() == FieldPlace.From([new(ChatA, "Inbox")], "Message") && app.Shell.Reads == 0, "The text of an editable document is never read");
        app.Set(() => app.Chat.Address = "");
        check(Place() == null, "Without an address there is no proof");
        app.Set(() => app.Chat.Address = ChatA);
        check(Insertion.PlaceOf(field, app.Window + 1) == null, "A page counts only when the way up to the window of the box is known");

        var asked = 0;
        var follow = Insertion.FollowPlace(() => { asked++; return field; }, app.Window); var started = follow();
        app.Set(() => app.Chat.Address = ChatB);
        check(started != null && follow() is { } later && later == Place() && later != started && asked == 1, "A later look goes back to the box where the dictation started, wherever the focus is");
        var tries = 0; follow = Insertion.FollowPlace(() => tries++ == 0 ? null : tries == 2 ? throw new ElementNotAvailableException() : field, app.Window);
        check(follow() == null && tries == 2 && follow() == Place(), "A look that fails is tried once more. Failing twice is no proof, and a later look starts fresh");

        var button = app.Find(ControlType.Button); var page = app.Find(ControlType.Document);
        app.Set(() => { app.Chat.Address = "https://mail.example.com/inbox"; app.Chat.Title = "Inbox"; });
        check(Insertion.PageAround(button, app.Window) is { } around && around == Insertion.PageAround(field, app.Window) && around == FieldPlace.FromPage([new("https://mail.example.com/inbox", "Inbox")]), "Outside a text box, the page around the focus counts, without the name of any control");
        app.Set(() => app.Chat.Title = "Sent");
        check(Insertion.PageAround(button, app.Window) == FieldPlace.FromPage([new("https://mail.example.com/inbox", "Sent")]), "The reader sees that this page changed");
        check(page.Current.Name == "App" && Insertion.PageAround(app.Find("Sent"), app.Window) == Insertion.PageAround(button, app.Window) && Insertion.PageAround(page, app.Window) == null, "The focus can be on the page itself");

        check(!Insertion.HasSelection(field), "A caret alone is no selection");
        app.Set(() => app.Box.Select(0, 5)); check(Insertion.HasSelection(field), "Selected text is noticed");
        app.Set(() => app.Box.Select(3, 0)); check(!Insertion.HasSelection(field), "The selection is read fresh every time");
        check(!Insertion.HasSelection(app.Find(ControlType.Button)), "A control without text has no selection");

        var target = new DraftTarget(app.Window, Environment.ProcessId, field.GetRuntimeId(), 0);
        check(Insertion.StillExists(target) && !Insertion.StillExists(target with { WindowProcessId = Environment.ProcessId + 1 }), "An open window counts only while it belongs to the same program");
        app.Dispose();
        check(!Insertion.StillExists(target), "A closed window is noticed");
    }

    private static void Clicks(Action<bool, string> check)
    {
        var asked = new List<int>();
        (bool New, bool Down) Ask(int pressed, int state) => Insertion.Buttons(button => { asked.Add(button); return button == pressed ? unchecked((short)state) : (short)0; });
        check(Ask(0, 0) == (false, false) && new[] { 1, 2, 4, 5, 6 }.All(button => Ask(button, 0x0001) == (true, false) && Ask(button, 0x8000) == (false, true) && Ask(button, 0x8001) == (true, true)),
            "Every mouse button counts, clicked since the last look or still down");
        asked.Clear(); Ask(1, 1);
        check(asked.Count == 5 && asked.Distinct().Count() == 5, "Each time every button is asked once, so no old click is left over and no new one is lost");

        (bool New, bool Down) answer = default;
        using var insertion = new Insertion(() => null, () => false, _ => 0) { ClickedForTests = () => answer };
        int Count(bool pressed, bool down) { answer = (pressed, down); return insertion.CountClicks(); }
        check(Count(false, false) == 0 && Count(true, false) == 1 && Count(false, false) == 1 && Count(true, true) == 2 && Count(false, true) == 2, "One click counts once, also while the button is still down");
        check(Count(false, false) == 2 && Count(false, true) == 3 && Count(false, true) == 3, "A held button counts even if another program asked Windows about the click first");
    }

    private static void Keys(Action<bool, string> check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var source = new HwndSource(new HwndSourceParameters("Sona key time test") { WindowStyle = 0, Width = 1, Height = 1 });
                var sent = 0;
                using var hotkeys = new Hotkeys(source.Handle, _ => false, () => { }, () => { }, () => { }, false);
                // From here on it no longer listens. The checks hand it their own keys, and Windows never sees them.
                hotkeys.Dispose();
                FieldInfo Part(string name) => typeof(Hotkeys).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
                void Give(string name, object value) => Part(name).SetValue(hotkeys, value);
                // It also starts with the keys that someone at this computer holds down right now. Forget those.
                ((HoldGesture)Part("gesture").GetValue(hotkeys)!).Baseline([]);
                long After(int key, bool pressed = true, params int[] held) { Thread.Sleep(40); hotkeys.TakeKey(key, pressed, injected: false, held.Contains); return hotkeys.LastPressAt; }
                var before = After(0x41, pressed: false); var typed = After(0x41);
                check(Environment.TickCount64 - typed < 2_000 && typed > before, "A pressed key leaves its time");
                check(After(0x41, pressed: false) == typed, "Letting it go does not");
                check(new[] { 0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C }.All(key => After(key) == typed && After(key, pressed: false) == typed), "Modifier keys alone, such as the recording shortcut, do not count");
                Give("awaitingResult", () => true); Give("readSubmitFocusEpoch", () => (long?)1); Give("queueResultSend", () => { sent++; });
                check(After(0x0D) == typed && sent == 1 && After(0x0D, pressed: false) == typed, "An Enter that Sona keeps for itself does not count");
                check(After(0x42) > typed, "The next key counts again");
                Give("awaitingResult", () => false); Give("readSubmitFocusEpoch", () => (long?)null);
                // Null when the key does not count at all.
                bool? Command(int key, params int[] held)
                {
                    var before = hotkeys.LastPressAt; var at = After(key, held: held); After(key, pressed: false);
                    return at == before ? null : hotkeys.LastCommandAt == at;
                }
                foreach (var injected in new[] { 0u, 0x10u })
                {
                    bool Counts(nuint mark)
                    {
                        var data = Marshal.AllocHGlobal(Marshal.SizeOf<KeyFromWindows>()); var before = hotkeys.LastPressAt; Thread.Sleep(40);
                        try { Marshal.StructureToPtr(new KeyFromWindows { Key = 0x41, Flags = injected, Extra = mark }, data, false); hotkeys.TakeKey(data, true); hotkeys.TakeKey(data, false); }
                        finally { Marshal.FreeHGlobal(data); }
                        return hotkeys.LastPressAt > before;
                    }
                    check(Counts(0) && Counts(Hotkeys.OwnKey + 1) && !Counts(Hotkeys.OwnKey), "Only the keys that Sona presses itself do not count");
                }
                const int shift = 0x10, control = 0x11, alt = 0x12, windows = 0x5B;
                check(new[] { 0x08, 0x20, 0x30, 0x39, 0x41, 0x5A, 0x60, 0x6E, 0xBA, 0xDE, 0xE2, 0xE7 }.All(key => Command(key) == false && Command(key, shift) == false), "Plain typing is no command");
                check(new[] { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2E }.All(key => Command(key) == false && Command(key, shift) == false), "Neither is moving the caret, selecting or deleting text");
                check(new[] { 0x0D, 0x09, 0x1B, 0x2D, 0x70, 0xA6 }.All(key => Command(key) == true) && new[] { control, alt, windows, 0x5C }.All(held => Command(0x56, held) == true && Command(0x26, held) == true && Command(0x22, held) == true),
                    "Enter, Tab, Esc, Insert, function keys and every shortcut are commands");
                foreach (var (key, registered) in new[] { (0x20, "legacyToggleRegistered"), (0x56, "legacyInsertRegistered") })
                {
                    check(Command(key, shift, control, alt) == true, "Another program can own this shortcut. Then it counts");
                    Give(registered, true);
                    check(Command(key, shift, control, alt) == null, "A shortcut that Windows hands to Sona does not count");
                    check(Command(key, control, alt) == true && Command(key, shift, control) == true && Command(key, shift, control, alt, windows) == true && Command(key) == false, "Any other combination does");
                }
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(20))) throw new TimeoutException("The key checks exceeded their bound.");
        if (failure != null) throw new Exception("Key time checks failed", failure);
    }

    /// <summary>How Windows tells a listener about a key (KBDLLHOOKSTRUCT).</summary>
    [StructLayout(LayoutKind.Sequential)] private struct KeyFromWindows { public uint Key, Scan, Flags, Time; public nuint Extra; }

    /// <summary>An app window like Claude's: a page inside the app's own page, and a text box in it.</summary>
    private sealed class HiddenApp : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private HwndSource? source;
        public TextBox Box { get; private set; } = null!;
        public PagePanel Chat { get; private set; } = null!;
        public PagePanel Shell { get; private set; } = null!;
        public nint Window { get; }

        public HiddenApp()
        {
            using var ready = new ManualResetEventSlim(); Dispatcher? started = null;
            var thread = new Thread(() => { started = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.Wait(); dispatcher = started!;
            Window = dispatcher.Invoke(() =>
            {
                Box = new() { Text = "Words in the box." }; AutomationProperties.SetName(Box, "Message");
                Chat = new(ChatA, "Chat"); Chat.Children.Add(Box); Chat.Children.Add(new Button { Content = "Send" });
                Shell = new("app://shell/", "App"); Shell.Children.Add(Chat);
                source = new(new HwndSourceParameters("Sona reader test") { WindowStyle = 0, Width = 300, Height = 200 }) { RootVisual = new Grid { Children = { Shell } } };
                return source.Handle;
            });
        }
        public void Set(Action change) => dispatcher.Invoke(change);
        public AutomationElement Find(ControlType type) => AutomationElement.FromHandle(Window)
            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type)) ?? throw new Exception("The hidden window shows no " + type.ProgrammaticName);
        public AutomationElement Find(string name) => AutomationElement.FromHandle(Window)
            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name)) ?? throw new Exception("The hidden window shows no " + name);
        public void Dispose() { if (dispatcher.HasShutdownStarted) return; dispatcher.Invoke(() => source!.Dispose()); dispatcher.InvokeShutdown(); }
    }

    /// <summary>A web page the way browsers show it to Windows: a document whose value is its address.</summary>
    private sealed class PagePanel(string address, string title) : StackPanel
    {
        public string Address { get; set; } = address;
        public string Title { get; set; } = title;
        public bool Editable { get; set; }
        public int Reads { get; private set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(PagePanel page) : FrameworkElementAutomationPeer(page), IValueProvider
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Document;
            protected override string GetNameCore() => page.Title;
            public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Value ? this : base.GetPattern(pattern);
            public bool IsReadOnly => !page.Editable;
            public string Value { get { if (page.Editable) page.Reads++; return page.Address; } }
            public void SetValue(string value) => throw new InvalidOperationException();
        }
    }
}
