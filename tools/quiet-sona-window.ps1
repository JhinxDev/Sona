# Lets a tool use Sona's window while the owner works in another app. Nothing comes to
# the front or takes the focus, and no keys or mouse input are sent.
#
#   $quiet = Open-SonaWindowQuietly $processId
#   Use-SonaControl $window 'HistoryTab' Select
#   Restore-SonaWindow $quiet
. (Join-Path $PSScriptRoot 'resolve-sona-window.ps1')
# A type stays loaded for the whole PowerShell session, also when the file is newer.
if (![SonaWindowResolver].GetMethod('FindMainWindow', [type[]]@([int], [bool]))) { throw 'An older version of the Sona tools is loaded here. Start again in a new PowerShell session.' }
if (-not ('SonaQuietWindow' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class SonaQuietWindow
{
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint milliseconds, out IntPtr result);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private const uint ShowWindowMessage = 0x0018, AbortIfHung = 0x0002;
    private const int Hide = 0, MinimizeWithoutActivation = 7, ExtendedStyle = -20;
    private const long NoActivate = 0x08000000;

    // WPF only notices a show or hide from outside when Windows says that the owner
    // window opened (3) or closed (1). Without that its controls count as invisible.
    private static bool TellWpf(IntPtr hwnd, bool visible)
    {
        IntPtr result;
        return SendMessageTimeout(hwnd, ShowWindowMessage, new IntPtr(visible ? 1 : 0), new IntPtr(visible ? 3 : 1), AbortIfHung, 3000, out result) != IntPtr.Zero;
    }

    public static bool ShowMinimized(IntPtr hwnd)
    {
        ShowWindow(hwnd, MinimizeWithoutActivation);
        return TellWpf(hwnd, true) && IsWindowVisible(hwnd) && IsIconic(hwnd);
    }

    // An owner who opened the window in the meantime keeps it.
    public static bool HideAgain(IntPtr hwnd)
    {
        if (!IsIconic(hwnd))
        {
            return false;
        }
        var told = TellWpf(hwnd, false);
        ShowWindow(hwnd, Hide);
        return told && !IsWindowVisible(hwnd);
    }

    // WPF activates its window when a page is chosen, unless the window has this style.
    public static bool AllowActivation(IntPtr hwnd, bool allowed)
    {
        var style = GetWindowLongPtr(hwnd, ExtendedStyle).ToInt64();
        SetWindowLongPtr(hwnd, ExtendedStyle, new IntPtr(allowed ? style & ~NoActivate : style | NoActivate));
        return MayActivate(hwnd) == allowed;
    }

    public static bool MayActivate(IntPtr hwnd)
    {
        return (GetWindowLongPtr(hwnd, ExtendedStyle).ToInt64() & NoActivate) == 0;
    }

    // The System.Windows.Automation classes put the focus on a control before they use
    // it, whatever its style. Only this interface can leave the focus alone. Unused
    // methods keep the order in UIAutomationClient.idl of the Windows SDK.
    [ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")]
    private class CUIAutomation8 { }

    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICondition { }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IElement
    {
        void Unused1(); void Unused2();
        [return: MarshalAs(UnmanagedType.Interface)] IElement FindFirst(int scope, ICondition condition);
        void Unused4(); void Unused5(); void Unused6(); void Unused7(); void Unused8(); void Unused9(); void Unused10(); void Unused11(); void Unused12(); void Unused13();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetCurrentPattern(int pattern);
    }

    [ComImport, Guid("34723aff-0c9d-49d0-9896-7ab52df8cd8a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomation
    {
        void Unused1(); void Unused2(); void Unused3();
        [return: MarshalAs(UnmanagedType.Interface)] IElement ElementFromHandle(IntPtr hwnd);
        void Unused5(); void Unused6(); void Unused7(); void Unused8(); void Unused9(); void Unused10(); void Unused11(); void Unused12();
        void Unused13(); void Unused14(); void Unused15(); void Unused16(); void Unused17(); void Unused18(); void Unused19(); void Unused20();
        [return: MarshalAs(UnmanagedType.Interface)] ICondition CreatePropertyCondition(int property, [MarshalAs(UnmanagedType.Struct)] object value);
        void Unused22();
        [return: MarshalAs(UnmanagedType.Interface)] ICondition CreateAndCondition(ICondition first, ICondition second);
        void Unused24(); void Unused25(); void Unused26(); void Unused27(); void Unused28(); void Unused29(); void Unused30(); void Unused31();
        void Unused32(); void Unused33(); void Unused34(); void Unused35(); void Unused36(); void Unused37(); void Unused38(); void Unused39();
        void Unused40(); void Unused41(); void Unused42(); void Unused43(); void Unused44(); void Unused45(); void Unused46(); void Unused47();
        void Unused48(); void Unused49(); void Unused50(); void Unused51(); void Unused52(); void Unused53(); void Unused54(); void Unused55();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAutoSetFocus();
        void SetAutoSetFocus([MarshalAs(UnmanagedType.Bool)] bool focus);
    }

    [ComImport, Guid("a8efa66a-0fda-421a-9194-38021f3578ea"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISelectionItem { void Select(); }

    [ComImport, Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToggle { void Toggle(); }

    [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInvoke { void Invoke(); }

    [ComImport, Guid("619be086-1f4e-4ee4-bafa-210128738730"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IExpandCollapse { void Expand(); }

    private const int Descendants = 4, AutomationId = 30011, Name = 30005;

    // The first control with this id or name that can do it.
    private static object Pattern(IntPtr hwnd, string control, bool byName, int pattern, int available)
    {
        var automation = (IAutomation)new CUIAutomation8();
        automation.SetAutoSetFocus(false);
        if (automation.GetAutoSetFocus())
        {
            throw new InvalidOperationException("Windows would move the focus to Sona.");
        }
        var found = automation.ElementFromHandle(hwnd).FindFirst(Descendants, automation.CreateAndCondition(
            automation.CreatePropertyCondition(byName ? Name : AutomationId, control), automation.CreatePropertyCondition(available, true)));
        if (found == null)
        {
            throw new InvalidOperationException("Sona control unavailable: " + control);
        }
        return found.GetCurrentPattern(pattern);
    }

    public static void Select(IntPtr hwnd, string control, bool byName) { ((ISelectionItem)Pattern(hwnd, control, byName, 10010, 30036)).Select(); }
    public static void Toggle(IntPtr hwnd, string control, bool byName) { ((IToggle)Pattern(hwnd, control, byName, 10015, 30041)).Toggle(); }
    public static void Invoke(IntPtr hwnd, string control, bool byName) { ((IInvoke)Pattern(hwnd, control, byName, 10000, 30031)).Invoke(); }
    public static void Expand(IntPtr hwnd, string control, bool byName) { ((IExpandCollapse)Pattern(hwnd, control, byName, 10005, 30028)).Expand(); }
}
'@
}

# A window that is closed to the tray is shown minimized. Pass the result to
# Restore-SonaWindow when the tool is done.
function Open-SonaWindowQuietly {
    param([Parameter(Mandatory)][int]$ProcessId)
    $hwnd = Get-SonaMainWindowHandle $ProcessId
    $hidden = $hwnd -eq [IntPtr]::Zero
    if ($hidden) { $hwnd = [SonaWindowResolver]::FindMainWindow($ProcessId, $true) }
    if ($hwnd -eq [IntPtr]::Zero) { throw 'The Sona window is unavailable.' }
    $quiet = [pscustomobject]@{ ProcessId = $ProcessId; Handle = $hwnd; WasHidden = $hidden }
    # Minimize first. Windows draws a minimized window on the desktop if it already
    # has the style that keeps it out of the taskbar.
    if (($hidden -and ![SonaQuietWindow]::ShowMinimized($hwnd)) -or ![SonaQuietWindow]::AllowActivation($hwnd, $false)) {
        Restore-SonaWindow $quiet
        throw 'The Sona window could not be opened quietly.'
    }
    return $quiet
}

# Chooses, switches, presses or expands one control. The window has to be open quietly.
function Use-SonaControl {
    param(
        [Parameter(Mandatory)]$Window,
        [Parameter(Mandatory)][string]$Control,
        [Parameter(Mandatory)][ValidateSet('Select', 'Toggle', 'Invoke', 'Expand')][string]$Action,
        [switch]$ByName
    )
    [SonaQuietWindow]::$Action([IntPtr]$Window.Current.NativeWindowHandle, $Control, [bool]$ByName)
}

# Without -KeepOpen a window that was closed to the tray goes back there.
function Restore-SonaWindow {
    param([Parameter(Mandatory)]$Quiet, [switch]$KeepOpen)
    # Sona may have quit since. Windows can give its handle to another program.
    if ($Quiet.Handle -notin (Get-SonaMainWindowHandle $Quiet.ProcessId), [SonaWindowResolver]::FindMainWindow($Quiet.ProcessId, $true)) { return }
    [void][SonaQuietWindow]::AllowActivation($Quiet.Handle, $true)
    if ($Quiet.WasHidden -and !$KeepOpen) { [void][SonaQuietWindow]::HideAgain($Quiet.Handle) }
}
