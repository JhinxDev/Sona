using System.Runtime.InteropServices;

/// <summary>Tells whether a test left the owner's window in front. The owner may switch windows meanwhile;
/// only a window of the test itself in front is a failure.</summary>
internal static class FocusCheck
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    public static nint Current => GetForegroundWindow();

    public static bool Preserved(nint before)
    {
        var now = GetForegroundWindow();
        if (now == before) return true;
        GetWindowThreadProcessId(now, out var process);
        return process != Environment.ProcessId;
    }
}
