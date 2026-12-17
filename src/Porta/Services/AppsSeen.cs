using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// When Porta first saw each installed app, for "Recently added" in All apps. Windows has no reliable install date:
/// a Store app's package date and many desktop apps' Start menu shortcuts are renewed by updates, so they'd list apps
/// that were only updated. Instead, the apps installed when Porta first looks count as old, and an app that wasn't
/// there before counts as new from the day it appears. Kept in apps-seen.json, next to settings.json.
/// </summary>
public static class AppsSeen
{
    public const int RecentDays = 7, RecentMax = 3;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta", "apps-seen.json");

    /// <summary>
    /// The record brought up to date with the apps installed now. With no record yet, they all count as old. Apps no
    /// longer installed are dropped, so one reinstalled later is new again.
    /// </summary>
    public static Dictionary<string, DateTime> Update(IReadOnlyDictionary<string, DateTime>? known, IEnumerable<string> ids, DateTime nowUtc)
    {
        var seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            if (seen.ContainsKey(id)) continue;
            seen[id] = known is null ? DateTime.MinValue : known.TryGetValue(id, out var at) ? at : nowUtc;
        }
        return seen;
    }

    /// <summary>Up to three apps first seen in the last seven days, newest first.</summary>
    public static List<AppEntry> RecentlyAdded(IEnumerable<AppEntry> apps, IReadOnlyDictionary<string, DateTime> seen, DateTime nowUtc) =>
        apps.Select(a => (App: a, At: seen.TryGetValue(a.Id, out var at) ? at : DateTime.MinValue))
            .Where(x => x.At <= nowUtc && nowUtc - x.At <= TimeSpan.FromDays(RecentDays))
            .OrderByDescending(x => x.At)
            .Take(RecentMax)
            .Select(x => x.App)
            .ToList();

    /// <summary>Reads the record, updates it with the installed apps and saves it. Off the UI thread; quiet on failure.</summary>
    public static Dictionary<string, DateTime> LoadAndUpdate(IReadOnlyList<AppEntry> apps)
    {
        Dictionary<string, DateTime>? known = null;
        try
        {
            if (File.Exists(FilePath)) known = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write("apps-seen.json unreadable, starting it again: " + ex.Message);
        }

        var seen = Update(known, apps.Select(a => a.Id), DateTime.UtcNow);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(seen));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("couldn't save apps-seen.json: " + ex.Message);
        }
        return seen;
    }
}
