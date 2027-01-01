using System.Text.Json;

namespace Porta.Services;

/// <summary>
/// How often and how recently each app was opened from Porta, so search puts the apps you use above ones that merely
/// match as well ("ch" finds Chrome before Character Map once you open Chrome). Kept in usage.json beside the settings,
/// on this PC only; nothing is sent anywhere. Reads and writes are on the UI thread.
/// </summary>
public static class AppUsage
{
    public sealed class Entry
    {
        public int Count { get; set; }
        public DateTimeOffset LastUsed { get; set; }
    }

    /// <summary>Most a usage boost adds to a match score: enough to lift a used app over a closer-matching unused one,
    /// never enough to turn a weak match (letters picked out, a typo) into a top result.</summary>
    public const int MaxBoost = 200;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta", "usage.json");

    private static Dictionary<string, Entry>? _entries;

    private static Dictionary<string, Entry> Entries => _entries ??= Load();

    public static void Record(string appId)
    {
        var entry = Entries.TryGetValue(appId, out var e) ? e : Entries[appId] = new Entry();
        entry.Count++;
        entry.LastUsed = DateTimeOffset.UtcNow;
        Save();
    }

    /// <summary>When it was last opened from Porta; null when it never was.</summary>
    public static DateTime? LastUsed(string appId) => Entries.TryGetValue(appId, out var e) ? e.LastUsed.UtcDateTime : null;

    public static int Boost(string appId) =>
        Entries.TryGetValue(appId, out var e) ? Boost(e, DateTimeOffset.UtcNow) : 0;

    /// <summary>40 points a launch up to five launches, weighted down as the last launch gets older; nothing after 90 days.</summary>
    public static int Boost(Entry entry, DateTimeOffset now)
    {
        var days = (now - entry.LastUsed).TotalDays;
        var weight = days <= 7 ? 1.0 : days <= 30 ? 0.6 : days <= 90 ? 0.3 : 0.0;
        return (int)(Math.Min(entry.Count, 5) * 40 * weight);
    }

    private static Dictionary<string, Entry> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath))
                       is { } loaded ? new(loaded, StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"usage.json unreadable, starting over: {ex.Message}");
        }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Entries));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ranking is a convenience; a failed save only means this launch isn't counted.
        }
    }
}
