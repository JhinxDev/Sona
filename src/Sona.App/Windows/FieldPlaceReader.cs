using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Sona.Core;
namespace Sona.App.Windows;

public sealed partial class Insertion
{
    /// <summary>Gets the box, or null for a start outside any box, and whether it needs the focus.</summary>
    internal Func<DraftTarget?, bool, FieldPlace?>? PlaceForTests { get; set; }
    internal Func<int, Task>? PauseForTests { get; set; }
    internal Func<bool>? WindowOpenForTests { get; set; }
    internal Func<(bool New, bool Down)>? ClickedForTests { get; set; }
    internal Func<bool>? SelectionForTests { get; set; }
    /// <summary>When a key was last pressed. The shortcut listener knows.</summary>
    internal Func<long>? KeyPressedAt { get; set; }
    /// <summary>The same without plain typing.</summary>
    internal Func<long>? CommandPressedAt { get; set; }

    /// <summary>Reads which web page the focused text box belongs to.</summary>
    internal FieldPlace? ReadPlace(DraftTarget target) => LookTwice(() =>
    {
        if (readTarget != null) return PlaceForTests?.Invoke(target, true);
        var place = Focused(target) is { } field ? PlaceOf(field, target.Window) : null;
        return Focused(target) != null ? place : null;
    });

    /// <summary>
    /// Reads the same for the box that has the focus now. It keeps to that box, so a later
    /// look still works while the owner is somewhere else.
    /// </summary>
    internal Func<FieldPlace?> FollowPlace(DraftTarget target)
    {
        if (readTarget == null) return FollowPlace(() => Focused(target), target.Window);
        var found = false;
        return () => LookTwice(() => { var place = PlaceForTests?.Invoke(target, !found); found |= place != null; return place; });
    }
    internal static Func<FieldPlace?> FollowPlace(Func<AutomationElement?> find, nint window)
    {
        AutomationElement? field = null;
        return () => LookTwice(() => (field ??= find()) is { } box ? PlaceOf(box, window) : null);
    }

    /// <summary>Reads which web page is in front, for a dictation that started outside any text box.</summary>
    internal FieldPlace? ReadPage(RecordingWindow window) => LookTwice(() =>
    {
        if (readTarget != null) return PlaceForTests?.Invoke(null, true);
        var place = IsRecordingWindowForeground(window) ? PageAround(AutomationElement.FocusedElement, window.Window) : null;
        return IsRecordingWindowForeground(window) ? place : null;
    });

    // An app can be busy for a moment, so one failed look does not decide.
    private static FieldPlace? LookTwice(Func<FieldPlace?> look) => Look(look) ?? Look(look);
    // A page that cannot be read is simply not proven. It never fails a dictation.
    private static FieldPlace? Look(Func<FieldPlace?> look)
    {
        try { return look(); }
        catch (Exception error) when (error is not OutOfMemoryException) { return null; }
    }

    internal static FieldPlace? PlaceOf(AutomationElement field, nint window) => FieldPlace.From(PagesAround(field, window), field.Current.Name);
    // The focus can be on the page itself.
    internal static FieldPlace? PageAround(AutomationElement focus, nint window) => FieldPlace.FromPage(PagesAround(focus, window, itself: true));

    // Looks at the addresses and titles of the documents around the box, never at its text.
    private static List<FieldPage> PagesAround(AutomationElement element, nint window, bool itself = false)
    {
        var pages = new List<FieldPage>();
        var cached = new CacheRequest { TreeFilter = Automation.RawViewCondition };
        cached.Add(AutomationElement.ControlTypeProperty); cached.Add(AutomationElement.NativeWindowHandleProperty);
        var node = itself ? element.GetUpdatedCache(cached) : TreeWalker.RawViewWalker.GetParent(element, cached);
        for (var depth = 0; node != null && depth < 128; depth++)
        {
            // A page holds its address in a read-only value. An editable
            // document holds text there, which is none of our business.
            if (node.Cached.ControlType == ControlType.Document && node.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                ((ValuePattern)pattern).Current is { IsReadOnly: true } page)
                pages.Add(new(page.Value, node.Current.Name));
            if (node.Cached.NativeWindowHandle == window) return pages;
            node = TreeWalker.RawViewWalker.GetParent(node, cached);
        }
        // The way up never reached the window, so the page that the owner sees may be missing.
        return [];
    }

    private bool ShowsOtherPage(DraftTarget target, Func<bool>? samePage)
    {
        if (samePage?.Invoke() != false) return false;
        // Without the focus there is no page to compare. Then it is the focus that changed.
        LastPageChanged = Same(target, Capture());
        return true;
    }

    /// <summary>
    /// Text is selected in the box, so inserting now would replace it. Throws when
    /// the box cannot be read, because then nothing is proven.
    /// </summary>
    internal bool HasSelection(DraftTarget target) => readTarget != null ? SelectionForTests?.Invoke() == true
        : Focused(target) is { } field && HasSelection(field);

    internal static bool HasSelection(AutomationElement field)
    {
        if (!field.TryGetCurrentPattern(TextPattern.Pattern, out var pattern)) return false;
        try { return ((TextPattern)pattern).GetSelection().Any(range => range.GetText(1).Length > 0); }
        // This box has no selections at all.
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>The box already contains this text.</summary>
    internal bool AlreadyHolds(DraftTarget target, string text)
    {
        // Editors add their own line breaks and invisible marks, so only what shows counts.
        static string Shown(string? content) => string.Concat((content ?? "").Where(mark =>
            !char.IsWhiteSpace(mark) && char.GetUnicodeCategory(mark) != UnicodeCategory.Format));
        var transport = PasteTransportForTests ?? new NativeDraftTransport();
        return Shown(transport.ReadText(target)).Contains(Shown(text), StringComparison.Ordinal) ||
            Shown(transport.ReadDocumentText(target)).Contains(Shown(text), StringComparison.Ordinal);
    }

    private static bool IsField(AutomationElement? element, DraftTarget target) =>
        element != null && element.Current.ProcessId == target.ProcessId && element.GetRuntimeId().SequenceEqual(target.RuntimeId);
    private static AutomationElement? Focused(DraftTarget target) => AutomationElement.FocusedElement is { } element && IsField(element, target) ? element : null;

    internal bool IsWindowOpen(DraftTarget target) => readTarget != null ? WindowOpenForTests?.Invoke() ?? true : StillExists(target);
    internal static bool StillExists(DraftTarget target) =>
        IsWindow(target.Window) && GetWindowThreadProcessId(target.Window, out var owner) != 0 && owner == target.OwnerProcessId;

    // An app needs a moment to open the chat that was just clicked or picked by key.
    internal const int PageSettleMilliseconds = 500;
    private int clicks;
    private long clickedAt;
    private bool buttonDown;
    internal Task PauseAsync(int milliseconds) => PauseForTests?.Invoke(milliseconds) ?? Task.Delay(milliseconds);

    /// <summary>Another number than before means a click since then. A button that is still down belongs to the same click.</summary>
    internal int CountClicks()
    {
        var (pressed, down) = ClickedForTests?.Invoke() ?? (readModifiers == null ? Buttons(GetAsyncKeyState) : default);
        if (pressed || down && !buttonDown) clicks++;
        if (pressed || down) clickedAt = Now;
        buttonDown = down;
        return clicks;
    }

    // Windows remembers a click until someone asks, so ask for every button.
    internal static (bool New, bool Down) Buttons(Func<int, short> state)
    {
        var buttons = new[] { 0x01, 0x02, 0x04, 0x05, 0x06 }.Select(state).ToArray();
        return (buttons.Any(value => (value & 1) != 0), buttons.Any(value => value < 0));
    }

    internal long LastKeyAt => KeyPressedAt?.Invoke() ?? 0;
    internal long LastCommandAt => CommandPressedAt?.Invoke() ?? 0;

    /// <summary>Everything that can open another chat. Other numbers than before mean that something was pressed since.</summary>
    internal (int Clicks, long CommandAt) Presses() => (CountClicks(), LastCommandAt);
    /// <summary>The last click, command key or change of focus had time to open another chat.</summary>
    internal bool PageSettled => PageSettledFor(PageSettleMilliseconds);
    internal bool PageSettledFor(int milliseconds) => Now - Math.Max(clickedAt, Math.Max(LastCommandAt, FocusChangedAt)) >= milliseconds;

    /// <summary>When the owner last clicked or pressed a key. Now, while a mouse button or modifier key is down.</summary>
    internal long LastPressAt()
    {
        CountClicks();
        return Math.Max(clickedAt, ModifiersDown() ? Now : LastKeyAt);
    }

    /// <summary>
    /// An app can open another chat in the same box, a moment after the click or key and
    /// without moving focus. So the page only counts once that moment has passed.
    /// </summary>
    /// <returns>What was pressed so far. Anything new after this starts over.</returns>
    private async Task<(int Clicks, long CommandAt)> LetPageSettleAsync(Func<int, Task> pause)
    {
        for (var i = 0; ; i++)
        {
            var seen = Presses();
            if (PageSettled) return seen;
            // Still clicking after a second. No later count matches this, so nothing goes in now.
            if (i == 20) return (-1, 0);
            await pause(50);
        }
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
}
