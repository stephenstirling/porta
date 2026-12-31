using System.Text.Json;
using Microsoft.Win32;
using Porta.Models;

namespace Porta.Services.Games;

/// <summary>
/// Installed GOG games, from the registry entries GOG's installers write (HKLM\SOFTWARE\GOG.com\Games, one key per
/// game, in the 32-bit view), and GOG store previews from the catalog service gog.com's own store pages use. That
/// catalog service isn't documented by GOG, so a change on their side shows up as no store rows, never as an error.
/// </summary>
public static class GogLibrary
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

    public static string StoreSearchUrl(string term) => $"https://www.gog.com/en/games?query={SearchText.ForWeb(term)}";

    /// <summary>GOG Galaxy's own exe, or null when Galaxy isn't installed (games installed from GOG's offline installers still are found).</summary>
    public static string? GalaxyPath()
    {
        using var client = OpenGog("GalaxyClient");
        using var paths = OpenGog(@"GalaxyClient\paths");
        if (client?.GetValue("clientExecutable") is not string exe || paths?.GetValue("client") is not string folder) return null;
        var path = Path.Combine(folder, exe);
        return File.Exists(path) ? path : null;
    }

    public static List<GameEntry> Scan()
    {
        using var root = OpenGog("Games");
        if (root is null) return [];
        var galaxy = GalaxyPath();
        var games = new List<GameEntry>();
        foreach (var id in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(id);
            if (key is null) continue;
            var game = Read(id, Value(key, "gameName"), Value(key, "path"), Value(key, "exe"),
                Value(key, "launchParam"), Value(key, "dependsOn"), galaxy, File.Exists, Directory.Exists);
            if (game is not null) games.Add(game);
        }
        return games;
    }

    /// <summary>
    /// One registry entry as a row, or null for add-ons (they name the game they belong to in dependsOn) and for
    /// games whose folder is gone. Played through Galaxy when it's installed, so its overlay and cloud saves work;
    /// otherwise the game's own exe is started, as GOG's desktop shortcut does.
    /// </summary>
    internal static GameEntry? Read(string id, string? name, string? folder, string? exe, string? arguments, string? dependsOn,
        string? galaxy, Func<string, bool> fileExists, Func<string, bool> folderExists)
    {
        if (name is null || folder is null || !string.IsNullOrWhiteSpace(dependsOn) || !folderExists(folder)) return null;
        var exePath = exe is null ? null : Path.IsPathRooted(exe) ? exe : Path.Combine(folder, exe);
        if (exePath is not null && !fileExists(exePath)) exePath = null;
        if (galaxy is null && exePath is null) return null;

        return new GameEntry
        {
            Name = name,
            Launcher = GameLauncher.Gog,
            Installed = true,
            Target = galaxy ?? exePath!,
            Arguments = galaxy is not null
                ? $"/command=runGame /gameId={id} \"/path={folder}\""
                : arguments ?? "", // never null, so the game starts in its own folder
            IconSource = exePath ?? galaxy,
            LauncherId = id,
        };
    }

    public static async Task<List<GameEntry>> SearchStoreAsync(string term, ISet<string> installedIds, CancellationToken ct)
    {
        if (!SearchText.MayGoOnline(term)) return [];
        var url = "https://catalog.gog.com/v1/catalog?limit=6&order=desc:score&productType=in:game,pack" +
                  "&locale=en-US&query=like:" + SearchText.ForWeb(term);
        using var response = await Http.GetAsync(url, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        return ParseCatalog(json.RootElement, term, installedIds);
    }

    /// <summary>
    /// Store rows from a catalog answer ("products"), keeping only names that contain the whole phrase typed, as the
    /// Steam rows do, and skipping games already installed from GOG.
    /// </summary>
    internal static List<GameEntry> ParseCatalog(JsonElement root, string term, ISet<string> installedIds)
    {
        var results = new List<GameEntry>();
        if (!root.TryGetProperty("products", out var products) || products.ValueKind != JsonValueKind.Array) return results;
        var phrase = SteamLibrary.Simplify(term);
        foreach (var product in products.EnumerateArray())
        {
            var id = product.TryGetProperty("id", out var idValue)
                ? idValue.ValueKind == JsonValueKind.Number ? idValue.GetRawText() : Text(idValue)
                : null;
            var title = Text(product, "title");
            if (id is null || title is null || installedIds.Contains(id)) continue;
            if (phrase.Length == 0 || !SteamLibrary.Simplify(title).Contains(phrase, StringComparison.Ordinal)) continue;

            var link = Text(product, "storeLink") ?? (Text(product, "slug") is { } slug ? $"https://www.gog.com/en/game/{slug}" : null);
            if (link is null || !link.StartsWith("https://www.gog.com/", StringComparison.OrdinalIgnoreCase)) continue;
            var cover = Text(product, "coverHorizontal");
            results.Add(new GameEntry
            {
                Name = title,
                Launcher = GameLauncher.Gog,
                Installed = false,
                Target = link,
                CoverPath = cover is not null && cover.StartsWith("https://", StringComparison.Ordinal) ? cover : null,
                LauncherId = id,
            });
            if (results.Count == 3) break;
        }
        return results;
    }

    private static RegistryKey? OpenGog(string subKey)
    {
        // GOG's installers are 32-bit, so their keys land in the 32-bit view (WOW6432Node) on 64-bit Windows.
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        return hklm.OpenSubKey(@"SOFTWARE\GOG.com\" + subKey);
    }

    private static string? Value(RegistryKey key, string name) =>
        key.GetValue(name) is string text && text.Trim().Length > 0 ? text.Trim() : null;

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? Text(value) : null;

    private static string? Text(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
