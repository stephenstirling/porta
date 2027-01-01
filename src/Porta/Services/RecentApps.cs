using Microsoft.Win32;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// The apps used most recently, for the row under Pinned: those opened from Porta (usage.json) and, while Windows itself
/// keeps track of app launches, those opened anywhere else. Everything stays on this PC.
/// </summary>
public static class RecentApps
{
    /// <summary>What was removed from the row. An app returns once it is opened again.</summary>
    public static RecentHidden Hidden { get; set; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta", "recent-apps-hidden.json"));

    /// <summary>The newest first. Apps that were never opened, were removed, or are left out don't count.</summary>
    public static List<AppEntry> Pick(IEnumerable<AppEntry> apps, Func<string, DateTime?> fromPorta,
        IReadOnlyDictionary<string, DateTime> fromWindows, Func<string, bool> leaveOut, RecentHidden hidden, int most) =>
        apps.Select(app => (App: app, Used: Later(fromPorta(app.Id), fromWindows.TryGetValue(app.Id, out var at) ? at : null)))
            .Where(a => a.Used is { } used && !IsPorta(a.App.Id) && !leaveOut(a.App.Id) && !hidden.Hides(a.App.Id, used))
            .OrderByDescending(a => a.Used)
            .Take(Math.Max(0, most))
            .Select(a => a.App).ToList();

    private static DateTime? Later(DateTime? a, DateTime? b) => a is null ? b : b is null || a > b ? a : b;
    private static bool IsPorta(string id) => id.EndsWith(@"\Porta.exe", StringComparison.OrdinalIgnoreCase);

    // ---------- Windows' own record ----------

    private const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
    private const string AppsRecord = Explorer + @"\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";

    /// <summary>
    /// When each app was last opened, as Windows noted it for this user. Only reads, needs no administrator, and never
    /// changes the record or the switch for it. Empty while "track app launches" is off in Windows' privacy settings:
    /// that is the user's choice, and what Windows noted before is out of date.
    /// </summary>
    public static Dictionary<string, DateTime> ReadWindows()
    {
        var used = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var switches = Registry.CurrentUser.OpenSubKey(Explorer + @"\Advanced"))
                if (!IsTracking(switches?.GetValue("Start_TrackProgs"))) return used;
            using var record = Registry.CurrentUser.OpenSubKey(AppsRecord);
            foreach (var name in record?.GetValueNames() ?? [])
                if (record!.GetValue(name) is byte[] data && LastRun(data) is { } at) used[Decode(name)] = at;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Write($"couldn't read Windows' app usage: error 0x{ex.HResult:X8}");
        }
        return used;
    }

    /// <summary>Windows tracks unless it was switched off; without a value it is on.</summary>
    public static bool IsTracking(object? value) => value is not int number || number != 0;

    /// <summary>The names are kept with each letter moved 13 places.</summary>
    public static string Decode(string name) => string.Concat(name.Select(c =>
        c is >= 'a' and <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c is >= 'A' and <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c));

    /// <summary>The time of the last start; null when there is none or the value isn't what we know.</summary>
    public static DateTime? LastRun(byte[] data)
    {
        if (data.Length != 72) return null;
        long time = BitConverter.ToInt64(data, 60);
        return time > 0 && time < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(time) : null;
    }
}
