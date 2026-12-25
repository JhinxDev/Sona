using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Sona.Core;
namespace Sona.App.Windows;

public sealed partial class Insertion
{
    internal Func<DraftTarget, FieldPlace?>? PlaceForTests { get; set; }
    internal Func<bool>? WindowOpenForTests { get; set; }
    internal Func<bool>? ClickedForTests { get; set; }
    internal Func<bool>? SelectionForTests { get; set; }
    /// <summary>When a key was last pressed. The shortcut listener knows.</summary>
    internal Func<long>? KeyPressedAt { get; set; }

    /// <summary>
    /// Reads which web page the focused text box belongs to, only while the owner
    /// lets drafts wait for their box.
    /// </summary>
    internal FieldPlace? ReadPlace(DraftTarget target)
    {
        if (readTarget != null) return PlaceForTests?.Invoke(target);
        try
        {
            var field = AutomationElement.FocusedElement;
            var place = IsField(field, target) ? PlaceOf(field, target.Window) : null;
            return IsField(AutomationElement.FocusedElement, target) ? place : null;
        }
        // A page that cannot be read is simply not proven. It never fails a dictation.
        catch (Exception error) when (error is not OutOfMemoryException) { return null; }
    }

    // Looks at the addresses and titles of the documents around the box and at the
    // box's own label, never at its text.
    internal static FieldPlace? PlaceOf(AutomationElement field, nint window)
    {
        var pages = new List<FieldPage>();
        var cached = new CacheRequest { TreeFilter = Automation.RawViewCondition };
        cached.Add(AutomationElement.ControlTypeProperty); cached.Add(AutomationElement.NativeWindowHandleProperty);
        var node = TreeWalker.RawViewWalker.GetParent(field, cached);
        for (var depth = 0; node != null && depth < 64; depth++)
        {
            // A page holds its address in a read-only value. An editable
            // document holds text there, which is none of our business.
            if (node.Cached.ControlType == ControlType.Document && node.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                ((ValuePattern)pattern).Current is { IsReadOnly: true } page)
                pages.Add(new(page.Value, node.Current.Name));
            if (node.Cached.NativeWindowHandle == window) break;
            node = TreeWalker.RawViewWalker.GetParent(node, cached);
        }
        return FieldPlace.From(pages, field.Current.Name);
    }

    /// <summary>
    /// Text is selected in the box, so inserting now would replace it. Throws when
    /// the box cannot be read, because then nothing is proven.
    /// </summary>
    internal bool HasSelection(DraftTarget target) => readTarget != null ? SelectionForTests?.Invoke() == true
        : AutomationElement.FocusedElement is { } field && IsField(field, target) && HasSelection(field);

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

    internal bool IsWindowOpen(DraftTarget target) => readTarget != null ? WindowOpenForTests?.Invoke() ?? true : StillExists(target);
    internal static bool StillExists(DraftTarget target) =>
        IsWindow(target.Window) && GetWindowThreadProcessId(target.Window, out var owner) != 0 && owner == target.OwnerProcessId;

    // An app needs a moment to open the chat that was just clicked or picked by key.
    private const int PageSettleMilliseconds = 500;
    private int clicks;
    private long clickedAt;

    /// <summary>Another number than before means a click since then, or a mouse button that is still down.</summary>
    internal int CountClicks()
    {
        if (ClickedForTests?.Invoke() ?? readModifiers == null && AnyButton(GetAsyncKeyState)) { clicks++; clickedAt = Now; }
        return clicks;
    }

    // Windows remembers a click until someone asks, so ask for every button.
    internal static bool AnyButton(Func<int, short> state) => new[] { 0x01, 0x02, 0x04, 0x05, 0x06 }.Count(button => state(button) != 0) > 0;

    internal long LastKeyAt => KeyPressedAt?.Invoke() ?? 0;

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
    private async Task<(int Clicks, long KeyAt)> LetPageSettleAsync(Func<int, Task> pause)
    {
        for (var i = 0; ; i++)
        {
            var seen = (Clicks: CountClicks(), KeyAt: LastKeyAt);
            if (Now - Math.Max(clickedAt, seen.KeyAt) >= PageSettleMilliseconds) return seen;
            // Still clicking or typing after a second. No later count matches this, so nothing goes in now.
            if (i == 20) return (-1, 0);
            await pause(50);
        }
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
}
