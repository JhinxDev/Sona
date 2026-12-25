using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
namespace Sona.App.Windows;

public sealed record DraftTarget(nint Window, int ProcessId, int[] RuntimeId, long FocusEpoch, int WindowProcessId = 0)
{
    public int OwnerProcessId => WindowProcessId > 0 ? WindowProcessId : ProcessId;
}
// Owning the stop gesture does not grant permission to type into a field.
internal sealed record RecordingWindow(nint Window, int OwnerProcessId);
public sealed partial class Insertion : IDisposable
{
    private long focusEpoch;
    private long focusChangedAt;
    private readonly WinEventDelegate callback;
    private readonly nint hook;
    private readonly nint foregroundHook;
    private readonly WinEventDelegate? foregroundCallback;
    private readonly Func<DraftTarget?>? readTarget;
    private readonly Func<bool>? readModifiers;
    private readonly Func<string, uint>? send;
    internal long FocusEpoch => Interlocked.Read(ref focusEpoch);
    internal long FocusChangedAt => Interlocked.Read(ref focusChangedAt);
    internal Func<long>? ClockForTests { get; set; }
    internal long Now => ClockForTests?.Invoke() ?? Environment.TickCount64;
    // Nothing was sent, because focus, keys or the clipboard moved at the last moment.
    // Only then is a later attempt free of duplicates.
    internal bool LastRefusedBeforeInput { get; private set; }
    /// <summary>The box is still the same one, but not on the expected page. For example, it shows another chat now.</summary>
    internal bool LastPageChanged { get; private set; }
    public Insertion() { callback = (_, _, hwnd, _, _, _, _) => ObserveFocusEvent(GetAncestor(hwnd, 2), GetForegroundWindow()); hook = SetWinEventHook(0x8005, 0x8005, 0, callback, 0, 0, 0); foregroundCallback = (_, _, _, _, _, _, _) => FocusMoved(); foregroundHook = SetWinEventHook(3, 3, 0, foregroundCallback, 0, 0, 0); }
    internal Insertion(Func<DraftTarget?> readTarget, Func<bool> readModifiers, Func<string, uint> send) { callback = (_, _, _, _, _, _, _) => { }; this.readTarget = readTarget; this.readModifiers = readModifiers; this.send = send; }
    internal void ObserveFocusEvent(nint eventRoot, nint foreground)
    {
        // Accessibility providers can report focus inside a background window.
        // That is not a change to the user's foreground destination. Unknown
        // events still invalidate capture, as do all foreground field changes.
        if (eventRoot == 0 || foreground == 0 || eventRoot == foreground) FocusMoved();
    }
    // The time comes first: whoever sees the new number also sees when it changed.
    private void FocusMoved() { Interlocked.Exchange(ref focusChangedAt, Now); Interlocked.Increment(ref focusEpoch); }
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    public DraftTarget? Capture() => CaptureWithStatus().Target;
    public static string AppName(DraftTarget? target)
    {
        if (target == null) return "No focused text field";
        try
        {
            using var process = Process.GetProcessById(target.ProcessId);
            var name = process.ProcessName;
            string? executable = null;
            try { executable = process.MainModule?.FileName; }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            return ActiveApplicationObserver.FriendlyName(name, executable);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return "Captured app"; }
    }
    /// <summary>
    /// Bounded identity strings for the captured destination app, used only for
    /// local per-app mode matching. Never reads a window title or field text.
    /// </summary>
    public static IReadOnlyList<string> AppIdentities(DraftTarget? target)
    {
        if (target == null) return [];
        var identities = new List<string>(6);
        void AddProcess(int processId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                identities.Add(process.ProcessName);
                string? executable = null;
                try { executable = process.MainModule?.FileName; }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                if (executable == null) return;
                identities.Add(ActiveApplicationObserver.FriendlyName(process.ProcessName, executable));
                identities.Add(Path.GetFileName(executable));
                var package = PackageIdentity(executable);
                if (package != null) identities.Add(package);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        AddProcess(target.ProcessId);
        if (target.OwnerProcessId != target.ProcessId) AddProcess(target.OwnerProcessId);
        return identities.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private static string? PackageIdentity(string executable)
    {
        var windowsApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + Path.DirectorySeparatorChar;
        return executable.StartsWith(windowsApps, StringComparison.OrdinalIgnoreCase)
            ? executable[windowsApps.Length..].Split(Path.DirectorySeparatorChar)[0]
            : null;
    }
    internal Func<(nint Window, int Owner)>? ForegroundForTests { get; set; }
    internal RecordingWindow? CaptureRecordingWindow()
    {
        if (readTarget != null)
        {
            var current = ForegroundForTests?.Invoke();
            if (current == null)
            {
                var field = readTarget();
                current = (field?.Window ?? 0, field?.OwnerProcessId ?? 0);
            }
            return current.Value.Window != 0 && current.Value.Owner > 0
                ? new(current.Value.Window, current.Value.Owner) : null;
        }
        var window = GetForegroundWindow();
        return window != 0 && GetWindowThreadProcessId(window, out var owner) != 0 && owner != Environment.ProcessId
            ? new(window, (int)owner) : null;
    }
    internal bool IsRecordingWindowForeground(RecordingWindow? window) =>
        window != null && CaptureRecordingWindow() == window;
    // Gesture ownership is scoped to this exact window. Field/epoch checks still
    // authorize output independently, after the complete result is available.
    public bool IsForegroundWindow(DraftTarget? target)
    {
        if (target == null) return false;
        if (readTarget != null)
        {
            var current = readTarget();
            var foreground = ForegroundForTests?.Invoke() ?? (current?.Window ?? 0, current?.OwnerProcessId ?? 0);
            return foreground.Item1 == target.Window && foreground.Item2 == target.OwnerProcessId;
        }
        return target.Window == GetForegroundWindow() && GetWindowThreadProcessId(target.Window, out var owner) != 0 && owner == target.OwnerProcessId;
    }
    public bool IsForegroundCurrent(DraftTarget? target) => target != null && target.Window == GetForegroundWindow() && GetWindowThreadProcessId(target.Window, out var owner) != 0 && owner == target.OwnerProcessId && target.FocusEpoch == FocusEpoch;
    public static bool Same(DraftTarget? target, DraftTarget? current) => target != null && current != null && target.Window == current.Window && target.ProcessId == current.ProcessId && target.OwnerProcessId == current.OwnerProcessId && target.RuntimeId.SequenceEqual(current.RuntimeId) && target.FocusEpoch == current.FocusEpoch;
    internal static bool SameFieldIdentity(DraftTarget? target, DraftTarget? current) => target != null && current != null && target.Window == current.Window && target.ProcessId == current.ProcessId && target.OwnerProcessId == current.OwnerProcessId && target.RuntimeId.SequenceEqual(current.RuntimeId);
    private (bool Inserted, string Detail) RefuseBeforeInput(string detail) { LastRefusedBeforeInput = true; return (false, detail); }
    public async Task<(bool Inserted, string Detail)> InsertAsync(DraftTarget? target, string text, CancellationToken cancellation = default, Func<bool>? samePage = null, long? copiedAt = null)
    {
        LastRefusedBeforeInput = LastPageChanged = false;
        if (target == null) return (false, "Focus an editable field, then use the recording shortcut. Your transcript is ready to copy.");
        for (var i = 0; i < 30 && ModifiersDown(); i++) await Task.Delay(20, cancellation);
        // The same rules as for a paste: the known page has to match, and a click or command key starts over.
        var settled = samePage == null ? default : await LetPageSettleAsync(milliseconds => PasteTransportForTests?.Delay(milliseconds) ?? Task.Delay(milliseconds, cancellation));
        cancellation.ThrowIfCancellationRequested();
        if (ModifiersDown()) return RefuseBeforeInput("Release the modifier keys before inserting. Your transcript is safe here.");
        if (text.Any(char.IsControl)) return (false, "This draft contains line breaks or control characters. Copy it explicitly for this app.");
        if (text.Length > 6000) return (false, "This draft is too long for safe typing. Copy it explicitly.");
        var input = BuildUnicodeInput(text);
        // One OS batch, only Unicode packets. No Return/Tab/navigation keys or clipboard mutations.
        if (ShowsOtherPage(target, samePage) || !Same(target, Capture())) return RefuseBeforeInput("Focus changed. Your transcript stayed here instead of going into another field.");
        if (samePage != null && (Presses() != settled || LastCommandAt > copiedAt) || ModifiersDown()) return RefuseBeforeInput("A modifier key changed before insertion. Your transcript is safe here.");
        cancellation.ThrowIfCancellationRequested();
        var sent = send != null ? send(text) : SendInput((uint)input.Length, input, Marshal.SizeOf<Input>());
        if (sent == 0) return (false, ProcessElevation.IsHigherPrivilegeThanCurrent(target.OwnerProcessId)
            ? "The destination app is running as Administrator while Sona is running normally. Windows blocks pasting into elevated apps. Run Sona as Administrator or use Ctrl+V."
            : "Windows blocked insertion. Check that the destination is not running as administrator.");
        if (sent != input.Length) return (true, "Windows accepted only part of the input. Check your draft; automatic retry is disabled to prevent duplicates.");
        return (true, "Text sent to the captured field. Check the result; nothing was submitted.");
    }
    internal static bool CanSendUnicodeBatch(string text) => text.Length is > 0 and <= 6000 && !text.Any(char.IsControl);
    private static Input[] BuildUnicodeInput(string text)
    {
        var input = new Input[text.Length * 2];
        for (var i = 0; i < text.Length; i++)
        {
            input[2 * i] = OwnKey(0, text[i], 4);
            input[2 * i + 1] = OwnKey(0, text[i], 6);
        }
        return input;
    }
    private static Input OwnKey(ushort key, ushort scan, uint flags) =>
        new() { Type = 1, Data = new Union { Keyboard = new Keyboard { Key = key, Scan = scan, Flags = flags, Extra = Hotkeys.OwnKey } } };
    private static uint SendUnicodeBatch(string text)
    {
        if (!CanSendUnicodeBatch(text)) return 0;
        var input = BuildUnicodeInput(text);
        return SendInput((uint)input.Length, input, Marshal.SizeOf<Input>());
    }
    internal static (ushort Key, ushort Scan, uint Flags, nuint Extra)[] UnicodePacketsForTests(string text) => PacketsForTests(BuildUnicodeInput(text));
    internal static (ushort Key, ushort Scan, uint Flags, nuint Extra)[] PasteKeysForTests() => PacketsForTests(NativeDraftTransport.PasteKeys);
    private static (ushort, ushort, uint, nuint)[] PacketsForTests(Input[] keys) =>
        keys.Select(input => input.Data.Keyboard).Select(key => (key.Key, key.Scan, key.Flags, key.Extra)).ToArray();
    private bool ModifiersDown() => readModifiers?.Invoke() ?? new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);
    public void Dispose() { if (hook != 0) UnhookWinEvent(hook); if (foregroundHook != 0) UnhookWinEvent(foregroundHook); }
    private delegate void WinEventDelegate(nint hook, uint evt, nint hwnd, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventDelegate callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] input, int size);
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public Union Data; }
    [StructLayout(LayoutKind.Explicit)] private struct Union { [FieldOffset(0)] public Mouse Mouse; [FieldOffset(0)] public Keyboard Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct Mouse { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
}
