using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Porta.Interop;
using Porta.Models;

namespace Porta.Services;

public static class Launcher
{
    public static void Open(string target, string? verb = null, string? folder = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Verb = verb ?? "", WorkingDirectory = folder ?? "" });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The user said no to the admin prompt. Nothing to do.
        }
    }

    public static void OpenApp(AppEntry app, bool asAdmin = false) => Open(app.ShellPath, asAdmin ? "runas" : null);

    /// <summary>Opens a Windows tool or Settings page, or runs a power action. Confirmation is the caller's job.</summary>
    public static void OpenSystem(SystemEntry entry)
    {
        switch (entry.Power)
        {
            case PowerAction.Lock: Lock(); return;
            case PowerAction.SignOut: SignOut(); return;
            case PowerAction.Sleep: Sleep(); return;
            case PowerAction.Restart: Restart(); return;
            case PowerAction.ShutDown: ShutDown(); return;
            case PowerAction.UpdateAndRestart: UpdateAndRestart(); return;
            case PowerAction.UpdateAndShutDown: UpdateAndShutDown(); return;
        }
        if (entry.Target is null) return;
        try
        {
            // Normal open: Windows itself shows the admin prompt for tools whose manifest asks for it.
            Process.Start(new ProcessStartInfo(entry.Target, entry.Arguments ?? "") { UseShellExecute = true });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The user said no to the admin prompt.
        }
    }

    public static void OpenFolder(string shellFolder) =>
        Process.Start(new ProcessStartInfo("explorer.exe", shellFolder) { UseShellExecute = true });

    public static void ShowRunDialog() =>
        OpenFolder("shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}");

    public static void Lock() => Native.LockWorkStation();
    /// <summary>
    /// Sleep, never hibernate: SetSuspendState with hibernate off asks for sleep (S3 on this kind of PC) even when
    /// hibernation is on. (Run through rundll32 the same call can hibernate, because rundll32 garbles the arguments.)
    /// A refusal goes to porta.log with its Win32 error code.
    /// </summary>
    public static void Sleep()
    {
        if (!Native.SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false))
        {
            var error = Marshal.GetLastWin32Error();
            Log.Write($"sleep: SetSuspendState refused, Win32 error {error} ({new Win32Exception(error).Message})");
        }
    }
    public static void SignOut() => RunShutdown("/l");

    /// <summary>
    /// Switch user: leaves this session running and shows Windows' sign-in screen, where another account can be picked
    /// (WTSDisconnectSession on the current session, as Start's own "Switch user" does). A refusal goes to porta.log.
    /// </summary>
    public static void SwitchUser()
    {
        if (!Native.WTSDisconnectSession(IntPtr.Zero, Native.WTS_CURRENT_SESSION, false))
        {
            var error = Marshal.GetLastWin32Error();
            Log.Write($"switch user: WTSDisconnectSession refused, Win32 error {error} ({new Win32Exception(error).Message})");
        }
    }

    /// <summary>Settings > Apps > Installed apps, where Windows itself uninstalls apps. Porta never uninstalls anything.</summary>
    public static void OpenUninstallPage() =>
        Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true });

    /// <summary>Opens Explorer with this file selected.</summary>
    public static void ShowInFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    /// <summary>Settings > Accounts > Your info, as Start's "Change account settings" opens.</summary>
    public static void OpenAccountSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:yourinfo") { UseShellExecute = true });
    public static void Restart() => RunShutdown("/r /t 0");
    public static void ShutDown() => RunShutdown("/s /hybrid /t 0"); // /hybrid keeps Fast Startup working

    /// <summary>Installs the waiting Windows updates, then restarts. Returns a Win32 error code (0 = started).</summary>
    public static uint UpdateAndRestart() => ShutdownInstallingUpdates(restart: true);

    /// <summary>Installs the waiting Windows updates, then turns the PC off. Returns a Win32 error code (0 = started).</summary>
    public static uint UpdateAndShutDown() => ShutdownInstallingUpdates(restart: false);

    /// <summary>
    /// Tries InitiateShutdownW (the only call that installs the updates), then ExitWindowsEx, then shutdown.exe.
    /// The fallbacks still restart or turn off, and Windows finishes updates that only wait for a restart.
    /// Each refusal goes to porta.log with its Win32 error code. Returns the first error if all three fail.
    /// </summary>
    private static uint ShutdownInstallingUpdates(bool restart)
    {
        var what = restart ? "update and restart" : "update and shut down";
        const uint reason = Native.SHTDN_REASON_FLAG_PLANNED | Native.SHTDN_REASON_MAJOR_OPERATINGSYSTEM | Native.SHTDN_REASON_MINOR_UPGRADE;
        EnableShutdownPrivilege();

        var error = Native.InitiateShutdownW(null, null, 0,
            (restart ? Native.SHUTDOWN_RESTART : Native.SHUTDOWN_POWEROFF) | Native.SHUTDOWN_INSTALL_UPDATES, reason);
        if (error == 0) { Log.Write($"{what}: started by InitiateShutdownW"); return 0; }
        Log.Write($"{what}: InitiateShutdownW refused, Win32 error {error} ({new Win32Exception((int)error).Message}); trying ExitWindowsEx");

        if (Native.ExitWindowsEx(restart ? Native.EWX_REBOOT : Native.EWX_POWEROFF, reason))
        {
            Log.Write($"{what}: started by ExitWindowsEx");
            return 0;
        }
        var exitError = Marshal.GetLastWin32Error();
        Log.Write($"{what}: ExitWindowsEx refused, Win32 error {exitError} ({new Win32Exception(exitError).Message}); trying shutdown.exe");

        try
        {
            using var process = Process.Start(new ProcessStartInfo("shutdown.exe", restart ? "/r /t 0" : "/s /t 0") { CreateNoWindow = true, UseShellExecute = false });
            if (process is not null && process.WaitForExit(10_000) && process.ExitCode == 0)
            {
                Log.Write($"{what}: started by shutdown.exe");
                return 0;
            }
            Log.Write($"{what}: shutdown.exe failed, exit code {(process is { HasExited: true } ? process.ExitCode : "none")}");
        }
        catch (Win32Exception ex)
        {
            Log.Write($"{what}: couldn't run shutdown.exe, Win32 error {ex.NativeErrorCode} ({ex.Message})");
        }
        return error;
    }

    /// <summary>Every user holds the shutdown privilege, but a program has to switch it on before InitiateShutdownW accepts the call.</summary>
    private static void EnableShutdownPrivilege()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out var token))
        {
            Log.Write($"shutdown privilege: OpenProcessToken failed, Win32 error {Marshal.GetLastWin32Error()}");
            return;
        }
        try
        {
            if (!Native.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid))
            {
                Log.Write($"shutdown privilege: LookupPrivilegeValue failed, Win32 error {Marshal.GetLastWin32Error()}");
                return;
            }
            var privileges = new Native.TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1, LuidLowPart = (uint)luid, LuidHighPart = (int)(luid >> 32), Attributes = Native.SE_PRIVILEGE_ENABLED,
            };
            // AdjustTokenPrivileges reports success even when it switched nothing on; only the last error says so (1300).
            var ok = Native.AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
            var error = Marshal.GetLastWin32Error();
            if (!ok || error == Native.ERROR_NOT_ALL_ASSIGNED)
                Log.Write($"shutdown privilege: AdjustTokenPrivileges didn't switch it on, Win32 error {error}");
        }
        finally { Native.CloseHandle(token); }
    }

    private static void RunShutdown(string args) =>
        Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false });
}
