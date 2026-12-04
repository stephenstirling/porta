using Microsoft.Win32;

namespace Porta.Services;

/// <summary>
/// Integra installs and updates the suite; Porta never checks for or installs updates itself. This finds Integra and
/// tells whether it installed the running copy, for the Updates note in settings.
/// </summary>
public static class Integra
{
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

    /// <summary>Starts Integra. False when it isn't installed or wouldn't start.</summary>
    public static bool Open()
    {
        if (ExePath() is not { } exe) return false;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write("couldn't start Integra: " + ex.Message);
            return false;
        }
    }
}
