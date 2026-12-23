using Microsoft.Win32;

namespace Porta.Services;

/// <summary>
/// Integra installs and updates the suite; Porta never checks for or installs updates itself. This finds Integra and
/// tells whether it installed the running copy, for the Updates note in settings.
/// </summary>
public static class Integra
{
    /// <summary>The switch that opens Integra on its Updates page. Must match Integra's AppLaunchArguments.RequestsUpdates.</summary>
    public const string UpdatesArgument = "--updates";

    // Integra's installer is per user, so its Inno Setup uninstall entry (AppId in installer/Integra.iss) is under HKCU.
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F2B8C1E-4D7A-4C3B-9E15-7A1D3B0C9F42}_is1";

    /// <summary>True when this Porta.exe is one Integra installed (it keeps each app under %LOCALAPPDATA%\Integra\Apps).</summary>
    public static bool InstalledThisCopy
    {
        get
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return false;
            var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Integra", "Apps")
                       + Path.DirectorySeparatorChar;
            return Path.GetFullPath(exe).StartsWith(apps, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Integra.exe, from its uninstall entry or its default folder; null when Integra isn't installed.</summary>
    public static string? ExePath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            if (key?.GetValue("InstallLocation") is string folder && File.Exists(Path.Combine(folder, "Integra.exe")))
                return Path.Combine(folder, "Integra.exe");
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            Log.Write("couldn't read Integra's uninstall entry: " + ex.Message);
        }
        var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Integra", "Integra.exe");
        return File.Exists(standard) ? standard : null;
    }

    /// <summary>
    /// Windows only lets a window come forward when its program has the right to. Porta has it (the click was in its
    /// menu) and passes it on to an Integra that is already running, so Integra in the tray comes to the front on this
    /// click, also an Integra that doesn't pass the right on itself when the start is handed over (0.5.13 and older).
    /// </summary>
    public static void LetRunningIntegraComeForward()
    {
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("Integra"))
        {
            using (process)
            {
                if (!Interop.Native.AllowSetForegroundWindow((uint)process.Id))
                    Log.Write($"couldn't pass Integra (PID {process.Id}) the right to come to the front: error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
            }
        }
    }

    /// <summary>The process whose window is in front now (0 when none).</summary>
    public static int ForegroundProcessId()
    {
        Interop.Native.GetWindowThreadProcessId(Interop.Native.GetForegroundWindow(), out var id);
        return (int)id;
    }

    /// <summary>
    /// Waits until a window of <paramref name="processId"/> is in front, checking every 50 ms. False when it isn't by
    /// the timeout: Integra runs, but Windows kept its window behind others.
    /// </summary>
    public static async Task<bool> WaitUntilInFrontAsync(int processId, Func<int> foregroundProcessId, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var until = DateTime.UtcNow + timeout;
        while (foregroundProcessId() != processId)
        {
            if (DateTime.UtcNow >= until) return false;
            await Task.Delay(50, cancellationToken);
        }
        return true;
    }

    /// <summary>Starts Integra and returns a useful diagnostic when Windows cannot launch it.</summary>
    public static bool TryOpen(out string error)
    {
        var started = TryOpen(out System.Diagnostics.Process? process, out error);
        process?.Dispose();
        return started;
    }

    /// <summary>
    /// Starts Integra and returns its process handle so callers can detect an early startup exit.
    /// <paramref name="arguments"/> is passed on the command line; a running Integra receives it from the new
    /// process, which then exits. Integra versions that don't know the switch just show their window.
    /// </summary>
    public static bool TryOpen(out System.Diagnostics.Process? process, out string error, string? arguments = null)
    {
        process = null;
        try
        {
            var exe = ExePath();
            if (exe is null)
            {
                error = "Integra could not be found. Check that it is installed for this Windows account.";
                Log.Write(error);
                return false;
            }

            if (!File.Exists(exe))
            {
                error = $"The Integra executable no longer exists at: {exe}";
                Log.Write(error);
                return false;
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory,
                UseShellExecute = true,
            };
            if (!string.IsNullOrWhiteSpace(arguments)) startInfo.Arguments = arguments;

            process = System.Diagnostics.Process.Start(startInfo);
            if (process is null)
            {
                error = $"Windows did not start Integra from: {exe}";
                Log.Write(error);
                return false;
            }

            error = string.Empty;
            Log.Write("started Integra: " + exe);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                                   or IOException or UnauthorizedAccessException or System.Security.SecurityException
                                   or ArgumentException or NotSupportedException)
        {
            error = $"Windows couldn't open Integra. {ex.Message}";
            Log.Write("couldn't start Integra: " + ex);
            return false;
        }
    }
}
