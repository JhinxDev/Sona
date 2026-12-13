using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Sona.App.Windows;

internal static class ProcessElevation
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevationClass = 20;
    private const int ErrorAccessDenied = 5;

    public static bool IsCurrentProcessElevated()
    {
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out var token)) return false;
            try
            {
                return GetTokenInformation(token, TokenElevationClass, out var elevation, sizeof(int), out _) && elevation != 0;
            }
            finally { CloseHandle(token); }
        }
        catch (Exception ex) when (ex is Win32Exception or ExternalException)
        {
            return false;
        }
    }

    public static bool IsHigherPrivilegeThanCurrent(int targetProcessId)
    {
        if (targetProcessId <= 0 || IsCurrentProcessElevated()) return false;
        var process = OpenProcess(ProcessQueryLimitedInformation, false, targetProcessId);
        if (process == 0) return Marshal.GetLastWin32Error() == ErrorAccessDenied;
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token))
                return Marshal.GetLastWin32Error() == ErrorAccessDenied;
            try
            {
                if (!GetTokenInformation(token, TokenElevationClass, out var elevation, sizeof(int), out _))
                    return Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return elevation != 0;
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(nint tokenHandle, int tokenInformationClass, out int tokenInformation, int tokenInformationLength, out int returnLength);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
