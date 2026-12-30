using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
namespace Sona.App.Windows;

public sealed class BoundedProcess : IDisposable
{
    private nint job;
    private bool disposed;
    private static nint applicationJob;
    public static void ContainApplication()
    {
        if (applicationJob != 0) return;
        var ownerJob = CreateJobObject(0, null);
        var limits = new ExtendedLimit { Basic = new BasicLimit { Flags = 0x2000 | 0x100 }, ProcessMemory = unchecked((nuint)(8192L * 1024 * 1024)) };
        if (ownerJob == 0 || !SetInformationJobObject(ownerJob, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimit>()) || !AssignProcessToJobObject(ownerJob, GetCurrentProcess()))
        {
            if (ownerJob != 0) CloseHandle(ownerJob);
            throw new IOException("Windows worker containment is unavailable. Sona cannot start safely.");
        }
        // Deliberately retained until OS process exit. CreateProcess children inherit this
        // non-breakaway job atomically, before any per-operation job assignment.
        applicationJob = ownerJob;
    }
    public static bool InApplicationJob(nint process) => applicationJob != 0 && IsProcessInJob(process, applicationJob, out var member) && member;
    public Process Process { get; }
    public BoundedProcess(ProcessStartInfo info, int memoryMiB = 1536)
    {
        if (memoryMiB is not (1536 or 3072 or 4096 or 6144 or 8192)) throw new ArgumentOutOfRangeException(nameof(memoryMiB));
        if (applicationJob == 0) throw new IOException("Application worker containment was not initialized.");
        job = CreateJobObject(nint.Zero, null);
        if (job == 0) throw new System.ComponentModel.Win32Exception();
        var limits = new ExtendedLimit { Basic = new BasicLimit { Flags = 0x2000 | 0x100 }, ProcessMemory = (nuint)((long)memoryMiB * 1024 * 1024) };
        if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimit>())) { CloseHandle(job); throw new System.ComponentModel.Win32Exception(); }
        info.CreateNoWindow = true; info.UseShellExecute = false; info.RedirectStandardOutput = true; info.RedirectStandardError = true;
        Process = new Process { StartInfo = info };
        try
        {
            if (!Process.Start()) throw new IOException("Transcription worker did not start.");
            if (!InApplicationJob(Process.Handle)) throw new IOException("Worker did not inherit the application job.");
            if (!AssignProcessToJobObject(job, Process.Handle) && !Process.HasExited) throw new System.ComponentModel.Win32Exception();
        }
        catch { try { if (!Process.HasExited) Process.Kill(true); } catch (InvalidOperationException) { } finally { Process.Dispose(); CloseHandle(job); job = 0; } throw; }
    }
    public void Dispose()
    {
        if (disposed) return;
        if (job != 0) { CloseHandle(job); job = 0; }
        try
        {
            if (!Process.HasExited && !Process.WaitForExit(3000))
            {
                try { Process.Kill(entireProcessTree: true); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                if (!Process.HasExited && !Process.WaitForExit(2000)) throw new IOException("Windows has not confirmed worker termination.");
            }
        }
        finally
        {
            Process.Dispose();
            disposed = true;
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct BasicLimit { public long PerProcess, PerJob; public uint Flags; public nuint MinWorking, MaxWorking; public uint Active; public nuint Affinity; public uint Priority, Scheduling; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimit { public BasicLimit Basic; public IoCounters Io; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObject(nint attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(nint job, int kind, ref ExtendedLimit info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool IsProcessInJob(nint process, nint job, out bool member);
}

// Everything Sona starts stays in its kill-on-close job, so that no worker outlives it. A browser or an
// installer opened from Sona must not be one of them, so the running Explorer desktop starts those.
public static class ShellOpen
{
    public static void Open(string target)
    {
        if (ThroughDesktop(target, "", 1)) return;
        // Without an Explorer desktop, open it directly, inside the job.
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }

    internal static bool ThroughDesktop(string file, string arguments, int show)
    {
        try
        {
            var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true)!)!;
            object location = 0; // CSIDL_DESKTOP
            object? root = null;
            // SWC_DESKTOP, SWFO_NEEDDISPATCH
            if (windows.FindWindowSW(ref location, ref root, 8, out var window, 1) is not IShellServices services) return false;
            var topBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            var browserId = typeof(IShellBrowser).GUID;
            services.QueryService(ref topBrowser, ref browserId, out var browser);
            ((IShellBrowser)browser).QueryActiveShellView(out var view);
            var dispatch = new Guid("00020400-0000-0000-C000-000000000046");
            view.GetItemObject(0, ref dispatch, out var background); // SVGIO_BACKGROUND
            var shell = background.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, background, null);
            if (shell == null) return false;
            // Let the window that Explorer opens come to the front, as a direct launch would.
            if (GetWindowThreadProcessId(window, out var explorer) != 0) AllowSetForegroundWindow(explorer);
            shell.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, shell, [file, arguments, "", "open", show]);
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or TargetInvocationException or MissingMemberException or NotSupportedException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    // Only the members used here are declared. "_VtblGap" skips the ones before them.
    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        void _VtblGap1_8();
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? FindWindowSW(ref object location, ref object? root, int windowClass, out nint window, int options);
    }
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellServices
    {
        void QueryService(ref Guid service, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object found);
    }
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void _VtblGap1_12();
        void QueryActiveShellView(out IShellView view);
    }
    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        void _VtblGap1_12();
        void GetItemObject(uint item, ref Guid id, [MarshalAs(UnmanagedType.IDispatch)] out object value);
    }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);
}
