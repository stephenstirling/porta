using System.Text.RegularExpressions;
using Porta.Interop;

namespace Porta.Services;

/// <summary>
/// Where an app lives on disk, for "Open file location": its Start menu shortcut when it has one (as Windows' Start
/// shows), else its program file. Store apps have neither and get no such item.
/// </summary>
public static class AppLocation
{
    /// <summary>Store apps are listed by package ("Publisher.App_hash!App"); desktop apps by path or their own app id.</summary>
    public static bool IsStoreApp(string id) => id.Contains('!');

    /// <summary>The shortcut or program file to show selected in Explorer, or null when there's none.</summary>
    public static string? Find(string name, string id)
    {
        if (IsStoreApp(id)) return null;
        string[] folders =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        ];
        if (FindShortcut(name, folders) is { } shortcut) return shortcut;
        var file = ExpandKnownFolder(id, Native.KnownFolderPath) ?? (Path.IsPathFullyQualified(id) ? id : null);
        return file is not null && File.Exists(file) ? file : null;
    }

    /// <summary>The first shortcut named like the app in these folders (and their subfolders).</summary>
    public static string? FindShortcut(string name, IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
            try
            {
                var match = Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories)
                    .FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase));
                if (match is not null) return match;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>
    /// Windows lists many desktop apps as a known folder's id plus a path inside it
    /// ("{6D809377-...}\Garden\garden.exe" is in Program Files). Turns that into a real path; null for other ids.
    /// </summary>
    public static string? ExpandKnownFolder(string id, Func<Guid, string?> folderOf)
    {
        var m = Regex.Match(id, @"^\{([0-9A-Fa-f-]{36})\}\\(.+)$");
        if (!m.Success || !Guid.TryParse(m.Groups[1].Value, out var guid)) return null;
        return folderOf(guid) is { Length: > 0 } root ? Path.Combine(root, m.Groups[2].Value) : null;
    }
}
