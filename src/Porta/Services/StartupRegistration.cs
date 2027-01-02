using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace Porta.Services;

/// <summary>
/// "Start Porta when I sign in": a value named Porta in HKCU\...\Run (this user only, no admin rights). Its command
/// carries --startup, so Porta starts quietly and a second copy started that way just exits.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Porta";
    public const string StartupSwitch = "--startup";

    /// <summary>Settings > Apps > Startup, where Windows' own switch for Porta is.</summary>
    public const string WindowsStartupSettings = "ms-settings:startupapps";

    /// <summary>
    /// Writes the entry so it points at the Porta that is running now (an update moves Porta to a new folder), or
    /// removes it. Only the installed copy does either (see <see cref="OwnsEntry"/>), so a build or a test copy never
    /// changes what starts at sign-in. Windows' own switch for it (StartupApproved) is never written.
    /// </summary>
    public static void Apply(bool on)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return;
            if (!OwnsEntry(exe, IntegraInstalledCopy(), Path.GetTempPath()))
            {
                Log.Write("sign-in entry left alone: only the installed Porta changes it, not " + exe);
                return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (!on)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }
            var command = $"\"{exe}\" {StartupSwitch}";
            if (!command.Equals(key.GetValue(ValueName) as string, StringComparison.OrdinalIgnoreCase))
                key.SetValue(ValueName, command);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Write("couldn't change the sign-in entry: " + ex.Message);
        }
    }

    /// <summary>
    /// The user switched Porta off in Settings > Apps > Startup. Windows keeps that in StartupApproved: the first byte
    /// is even (2) for on, odd (3) for off. Porta never changes it back.
    /// </summary>
    public static bool IsTurnedOffInWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return key?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>This Porta is the installed copy (see <see cref="OwnsEntry"/>); otherwise a test build.</summary>
    public static bool IsInstalledCopy =>
        Environment.ProcessPath is { } exe && OwnsEntry(exe, IntegraInstalledCopy(), Path.GetTempPath());

    /// <summary>
    /// The installed copy owns the sign-in entry: the Porta Integra's list names, or, when Integra hasn't installed
    /// Porta, a copy unzipped by hand. A development build (bin\Debug or bin\Release) or a copy in the temp folder never
    /// owns it, and neither does an older version Integra keeps for going back.
    /// </summary>
    public static bool OwnsEntry(string exe, string? integraInstalled, string tempFolder)
    {
        exe = Path.GetFullPath(exe);
        if (integraInstalled is not null) return exe.Equals(Path.GetFullPath(integraInstalled), StringComparison.OrdinalIgnoreCase);
        return !IsDevBuild(exe) && !exe.StartsWith(Path.GetFullPath(tempFolder), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Integra installs each version in its own folder and doesn't start Porta again after an update, so the next
    /// sign-in still starts the old version. That copy hands over: if Integra's list names another Porta.exe as the
    /// current one (after an update or a rollback), this returns it, so it can be started instead.
    /// </summary>
    public static string? IntegraCurrentCopy()
    {
        var exe = Environment.ProcessPath;
        if (exe is null || !Path.GetFullPath(exe).StartsWith(IntegraAppsFolder, StringComparison.OrdinalIgnoreCase)) return null;
        return IntegraInstalledCopy() is { } current && !current.Equals(Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)
            ? current : null;
    }

    /// <summary>
    /// What to start after a crash: the version Integra's list names, never an older one Integra keeps. Null when the list doesn't
    /// say, also after trying for two seconds: Integra may just be writing it. A copy Integra didn't install is itself.
    /// </summary>
    public static string? CopyToStart(string exe) => CopyToStart(exe, IntegraAppsFolder, IntegraInstalledCopy, () => Thread.Sleep(400));

    public static string? CopyToStart(string exe, string integraFolder, Func<string?> installed, Action wait)
    {
        exe = Path.GetFullPath(exe);
        if (!exe.StartsWith(integraFolder, StringComparison.OrdinalIgnoreCase)) return exe;
        for (int i = 0; ; i++)
        {
            if (installed() is { } current) return current;
            if (i == 5) return null;
            wait();
        }
    }

    private static string IntegraAppsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Integra", "Apps", "porta") + Path.DirectorySeparatorChar;

    /// <summary>The Porta.exe Integra's list names as the current one, if it still exists; null when Integra hasn't installed Porta.</summary>
    private static string? IntegraInstalledCopy()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appsFolder = IntegraAppsFolder;
            var list = Path.Combine(local, "Integra", "installed.json");
            if (!File.Exists(list)) return null; // no Integra: nothing to say

            using var doc = JsonDocument.Parse(File.ReadAllText(list));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            foreach (var record in doc.RootElement.EnumerateArray())
            {
                if (record.ValueKind != JsonValueKind.Object
                    || !record.TryGetProperty("Id", out var id) || id.GetString() != "porta"
                    || !record.TryGetProperty("Path", out var path) || path.GetString() is not { Length: > 0 } current) continue;
                current = Path.GetFullPath(current);
                return current.StartsWith(appsFolder, StringComparison.OrdinalIgnoreCase) && File.Exists(current) ? current : null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        {
            Log.Write("couldn't read Integra's list: " + ex.Message);
        }
        return null;
    }

    private static bool IsDevBuild(string exe) =>
        exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase) || exe.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase);

}
