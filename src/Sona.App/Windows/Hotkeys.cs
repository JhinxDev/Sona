using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Sona.Core;
namespace Sona.App.Windows;

public sealed class Hotkeys : IDisposable
{
    private readonly nint handle;
    private readonly HwndSource source;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Func<bool, Task<bool>> begin;
    private readonly Action finish;
    private readonly Action<long>? finishAndSend;
    private readonly Func<long?>? readSubmitFocusEpoch;
    private readonly Func<bool>? awaitingResult;
    private readonly Action? queueResultSend;
    private readonly Action cancel;
    private readonly Action insert;
    private readonly Func<bool> toggleMode;
    private readonly bool legacyToggleRegistered;
    private readonly bool legacyInsertRegistered;
    private bool activeIsHold;
    public string LegacyWarning { get; }
    private readonly HoldGesture gesture = new();
    private readonly HookCallback callback;
    private readonly Thread listener;
    private readonly ManualResetEventSlim ready = new();
    private readonly DispatcherTimer watchdog = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Exception? startupError;
    private uint listenerId;
    private nint keyboardHook;
    private long activeGeneration;
    private long startingGeneration;
    private HoldChange? startingTerminal;
    private long admissionEpoch;
    private int admitsHold = 1;
    private int disposed;
    private long lastPressAt, lastCommandAt;
    /// <summary>
    /// When a key last went to the app in front. Only the time, never which key. A modifier
    /// alone changes nothing there, and an Enter that Sona keeps for itself never arrives.
    /// </summary>
    internal long LastPressAt => Interlocked.Read(ref lastPressAt);
    /// <summary>The same without plain typing, which can neither open another chat nor paste.</summary>
    internal long LastCommandAt => Interlocked.Read(ref lastCommandAt);
    /// <summary>Marks the keys that Sona presses itself. They are not the owner's, so they do not count.</summary>
    internal const nuint OwnKey = 0x416E6F53;
    private const uint ResetMessage = 0x8001;
    private const uint BaselineMessage = 0x8002;
    private const uint ReconcileMessage = 0x8003;
    public Hotkeys(nint handle, Func<bool, bool> begin, Action finish, Action cancel, Action insert, Func<bool>? toggleMode = null) : this(handle, begin, finish, cancel, insert, true, toggleMode) { }
    internal Hotkeys(nint handle, Func<bool, bool> begin, Action finish, Action cancel, Action insert, bool registerLegacy, Func<bool>? toggleMode = null) : this(handle, hold => Task.FromResult(begin(hold)), finish, cancel, insert, registerLegacy, toggleMode) { }
    public Hotkeys(nint handle, Func<bool, Task<bool>> begin, Action finish, Action cancel, Action insert,
        Func<bool>? toggleMode = null, Action<long>? finishAndSend = null, Func<long?>? readSubmitFocusEpoch = null,
        Func<bool>? awaitingResult = null, Action? queueResultSend = null)
        : this(handle, begin, finish, cancel, insert, true, toggleMode)
    {
        this.finishAndSend = finishAndSend;
        this.readSubmitFocusEpoch = readSubmitFocusEpoch;
        this.awaitingResult = awaitingResult;
        this.queueResultSend = queueResultSend;
    }
    private Hotkeys(nint handle, Func<bool, Task<bool>> begin, Action finish, Action cancel, Action insert, bool registerLegacy, Func<bool>? toggleMode = null)
    {
        this.handle = handle; this.begin = begin; this.finish = finish; this.cancel = cancel; this.insert = insert;
        this.toggleMode = toggleMode ?? (() => false);
        source = HwndSource.FromHwnd(handle); source.AddHook(WindowHook);
        legacyToggleRegistered = registerLegacy && RegisterHotKey(handle, 2, 0x4007, 0x20);
        legacyInsertRegistered = registerLegacy && RegisterHotKey(handle, 4, 0x4007, 0x56);
        LegacyWarning = registerLegacy ? string.Join(" ", new[] { legacyToggleRegistered ? "" : "The alternate toggle shortcut is in use.", legacyInsertRegistered ? "" : "The alternate insertion shortcut is in use." }.Where(x => x.Length != 0)) : "";
        callback = OnKey;
        listener = new Thread(Listen) { IsBackground = true, Name = "Sona shortcut" };
        listener.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(3)) || startupError != null)
        {
            Dispose(); throw new IOException("Windows could not enable Ctrl+Windows. Recording was not started.", startupError);
        }
        watchdog.Tick += (_, _) =>
        {
            if (activeGeneration != 0 && !listener.IsAlive)
            {
                activeGeneration = 0; watchdog.Stop(); Reset(); cancel();
            }
            else if (activeGeneration != 0 && activeIsHold && !PhysicalChord()) PostThreadMessage(listenerId, ReconcileMessage, (nuint)activeGeneration, 0);
        };
    }
    private static long Now => (long)Stopwatch.GetElapsedTime(0).TotalMilliseconds;
    private static bool Held(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    private static bool PhysicalChord() => (Held(0xA2) || Held(0xA3)) && (Held(0x5B) || Held(0x5C)) && !Held(0x12) && !Held(0x10);
    private void ReadBaseline() => gesture.Baseline(Enumerable.Range(8, 248).Where(key => key is not (0x10 or 0x11 or 0x12) && Held(key)));
    public bool CanBeginHold => Interlocked.Read(ref startingGeneration) != 0 && gesture.Current == Interlocked.Read(ref startingGeneration) && Volatile.Read(ref admitsHold) != 0 && PhysicalChord();
    public bool IsToggleAdmission => Interlocked.Read(ref startingGeneration) != 0;
    public bool CanBeginToggle => Interlocked.Read(ref startingGeneration) != 0 && gesture.PendingToggle == Interlocked.Read(ref startingGeneration) && Volatile.Read(ref admitsHold) != 0;
    internal bool ListenerAlive => listener.IsAlive;
    private void Listen()
    {
        listenerId = GetCurrentThreadId();
        PeekMessage(out _, 0, 0, 0, 0);
        nuint timerId = 0;
        try
        {
            if (Volatile.Read(ref disposed) != 0) return;
            ReadBaseline();
            keyboardHook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
            timerId = SetTimer(0, 1, 25, 0);
            if (keyboardHook == 0 || timerId == 0) throw new IOException("Shortcut listener unavailable.");
            ready.Set();
            while (Volatile.Read(ref disposed) == 0 && GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (message.Message == 0x0113 && message.WParam == timerId) Dispatch(gesture.Tick(Now));
                else if (message.Message == ResetMessage) { gesture.Invalidate(); Volatile.Write(ref admitsHold, 1); }
                else if (message.Message == BaselineMessage) { ReadBaseline(); Volatile.Write(ref admitsHold, 1); }
                else if (message.Message == ReconcileMessage)
                {
                    var change = gesture.Reconcile((long)message.WParam, PhysicalChord());
                    if (change.Action != HoldAction.None) { ReadBaseline(); Dispatch(change); }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { startupError = ex; ready.Set(); }
        finally { gesture.Invalidate(); if (timerId != 0) KillTimer(0, timerId); if (keyboardHook != 0) UnhookWindowsHookEx(keyboardHook); keyboardHook = 0; }
    }
    private nint OnKey(int code, nint message, nint data)
    {
        if (code >= 0 && Volatile.Read(ref disposed) == 0 && (message == 0x100 || message == 0x101 || message == 0x104 || message == 0x105) &&
            TakeKey(data, message == 0x100 || message == 0x104)) return 1;
        return CallNextHookEx(keyboardHook, code, message, data);
    }
    /// <param name="data">What Windows tells about the key: which one, flags, and the mark of the program that pressed it.</param>
    internal bool TakeKey(nint data, bool pressed) =>
        TakeKey(Marshal.ReadInt32(data), pressed, (Marshal.ReadInt32(data, 8) & 0x10) != 0, Held, (nuint)Marshal.ReadIntPtr(data, 16) == OwnKey);
    /// <param name="held">Tells which other keys are down.</param>
    /// <param name="own">Whether Sona pressed the key itself.</param>
    /// <returns>True when Sona keeps the key for itself.</returns>
    internal bool TakeKey(int key, bool pressed, bool injected, Func<int, bool> held, bool own = false)
    {
        var completing = awaitingResult?.Invoke() == true;
        if (pressed && key is (0x11 or 0xA2 or 0xA3 or 0x5B or 0x5C) &&
            Interlocked.Read(ref activeGeneration) == 0 && Interlocked.Read(ref startingGeneration) == 0)
        {
            var normalized = key == 0x11 ? 0xA2 : key;
            gesture.SyncReleasedKeys(k => k == normalized || Held(k));
        }
        var submitFocusEpoch = key == 0x0D && (gesture.PendingSubmit || Interlocked.Read(ref activeGeneration) != 0 && !activeIsHold || completing)
            ? readSubmitFocusEpoch?.Invoke() : null;
        var change = gesture.Key(key, pressed, Now, injected, toggleMode(), submitFocusEpoch.HasValue, completing);
        if (pressed && !own && !change.Suppress && key is not (>= 0x10 and <= 0x12 or >= 0xA0 and <= 0xA5 or 0x5B or 0x5C) && !IsLegacyShortcut(key, held))
        {
            Interlocked.Exchange(ref lastPressAt, Environment.TickCount64);
            if (held(0x11) || held(0x12) || held(0x5B) || held(0x5C) || !Types(key)) Interlocked.Exchange(ref lastCommandAt, Environment.TickCount64);
        }
        // Capture the focus stamp with this key event, without calling UI Automation on the hook thread.
        if (change.Action == HoldAction.QueueSend) queueResultSend?.Invoke(); else Dispatch(change, submitFocusEpoch);
        return change.Suppress;
    }
    // Windows hands Ctrl+Alt+Shift+Space and Ctrl+Alt+Shift+V to Sona. The app in front never gets them.
    private bool IsLegacyShortcut(int key, Func<int, bool> held) => (key == 0x20 && legacyToggleRegistered || key == 0x56 && legacyInsertRegistered)
        && held(0x11) && held(0x12) && held(0x10) && !held(0x5B) && !held(0x5C);
    // Letters, digits, signs, space, Backspace, Delete and the keys that move the caret, also from the number pad, an input method or another typing tool.
    private static bool Types(int key) => key is 0x08 or >= 0x20 and <= 0x28 or 0x2E or >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0x60 and <= 0x6F
        or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2 or 0xE5 or 0xE7;
    private void Dispatch(HoldChange change, long? submitFocusEpoch = null)
    {
        if (change.Action == HoldAction.None) return;
        var epoch = Interlocked.Read(ref admissionEpoch);
        dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _ = ObserveDispatchAsync(DispatchCoreAsync(change, epoch, submitFocusEpoch))));
    }
    private static async Task ObserveDispatchAsync(Task operation)
    {
        try { await operation; }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidOperationException) { }
    }
    private async Task DispatchCoreAsync(HoldChange change, long epoch, long? submitFocusEpoch)
    {
        if (Volatile.Read(ref disposed) != 0) return;
        if (change.Action == HoldAction.Begin)
        {
            if (epoch != Interlocked.Read(ref admissionEpoch) || Volatile.Read(ref admitsHold) == 0 || (change.Toggle ? gesture.PendingToggle != change.Generation : gesture.Current != change.Generation || !PhysicalChord())) return;
            if (Interlocked.Read(ref startingGeneration) != 0) return;
            Interlocked.Exchange(ref startingGeneration, change.Generation);
            startingTerminal = null;
            try
            {
                var began = await begin(!change.Toggle);
                if (began && epoch == Interlocked.Read(ref admissionEpoch) && Volatile.Read(ref disposed) == 0)
                {
                    if (startingTerminal is { } terminal)
                    {
                        if (terminal.Action == HoldAction.Finish) finish(); else cancel();
                    }
                    else
                    {
                        Interlocked.Exchange(ref activeGeneration, change.Generation); activeIsHold = !change.Toggle;
                        if (change.Toggle) gesture.ConsumeToggle(change.Generation);
                        watchdog.Start();
                    }
                }
                else { if (began && !change.Toggle) cancel(); Reset(); }
            }
            finally { Interlocked.Exchange(ref startingGeneration, 0); startingTerminal = null; }
        }
        // Legacy Toggle releases are informational; only an explicit handsfree
        // stop or a physical Hold release is a terminal Finish.
        else if (change.Action == HoldAction.Finish && change.Toggle && !change.HandsFree) return;
        else if (Interlocked.Read(ref startingGeneration) == change.Generation) startingTerminal = change;
        else if (Interlocked.Read(ref activeGeneration) == change.Generation)
        {
            Interlocked.Exchange(ref activeGeneration, 0); watchdog.Stop();
            if (change.Action == HoldAction.Finish)
            {
                if (change.Submit && submitFocusEpoch is { } focusEpoch) finishAndSend?.Invoke(focusEpoch);
                else finish();
            }
            else cancel();
        }
    }
    private nint WindowHook(nint hwnd, int msg, nint wparam, nint lparam, ref bool handled)
    {
        if (msg == 0x0312 && (wparam == 2 || wparam == 4))
        {
            handled = true;
            if (wparam == 2) _ = begin(false); else insert();
        }
        return 0;
    }
    private void Reset() { Interlocked.Increment(ref admissionEpoch); Volatile.Write(ref admitsHold, 0); if (listenerId != 0) PostThreadMessage(listenerId, ResetMessage, 0, 0); }
    public void ResetBaseline() { activeGeneration = 0; watchdog.Stop(); Interlocked.Increment(ref admissionEpoch); Volatile.Write(ref admitsHold, 0); if (listenerId != 0) PostThreadMessage(listenerId, BaselineMessage, 0, 0); }
    public void Recording(bool active) { if (!active) { activeGeneration = 0; watchdog.Stop(); Reset(); } }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        watchdog.Stop(); source.RemoveHook(WindowHook); if (legacyToggleRegistered) UnregisterHotKey(handle, 2); if (legacyInsertRegistered) UnregisterHotKey(handle, 4);
        if (listenerId != 0) PostThreadMessage(listenerId, 0x0012, 0, 0);
        listener.Join(TimeSpan.FromSeconds(1));
    }
    [StructLayout(LayoutKind.Sequential)] private struct MessageData { public nint Window; public uint Message; public nuint WParam; public nint LParam; public uint Time; public int X; public int Y; public uint Private; }
    private delegate nint HookCallback(int code, nint message, nint data);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)] private static extern nint SetWindowsHookEx(int kind, HookCallback callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", EntryPoint = "GetMessageW")] private static extern int GetMessage(out MessageData message, nint window, uint minimum, uint maximum);
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")] private static extern bool PeekMessage(out MessageData message, nint window, uint minimum, uint maximum, uint remove);
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")] private static extern bool PostThreadMessage(uint thread, uint message, nuint wparam, nint lparam);
    [DllImport("user32.dll")] private static extern nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);
    [DllImport("user32.dll")] private static extern bool KillTimer(nint window, nuint id);
}
