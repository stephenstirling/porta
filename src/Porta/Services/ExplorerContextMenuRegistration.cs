using Microsoft.Win32;

namespace Porta.Services;

/// <summary>
/// Registers a per-user classic shell verb for files and folders. The verb passes the selected path to Porta,
/// which converts the item name to a query and re-enters through the existing search URI activation.
/// </summary>
public static class ExplorerContextMenuRegistration
{
    private const string FileVerb = @"Software\Classes\*\shell\Porta.Search";
    private const string DirectoryVerb = @"Software\Classes\Directory\shell\Porta.Search";

    public static void Apply(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                DeleteVerb(FileVerb);
                DeleteVerb(DirectoryVerb);
                return;
            }

            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                Log.Write("couldn't register Explorer search: the running Porta executable path is unavailable.");
                return;
            }

            RegisterVerb(FileVerb, exe);
            RegisterVerb(DirectoryVerb, exe);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Write("couldn't update File Explorer context-menu entries: " + ex.Message);
        }
    }

    /// <summary>Gets a useful search term from the selected path, preserving the extension for file searches.</summary>
    public static string? QueryFromPath(string? selectedPath)
    {
        if (string.IsNullOrWhiteSpace(selectedPath)) return null;
        var path = selectedPath.Trim().Trim('"');
        if (path.Length == 0) return null;

        var normalized = Path.TrimEndingDirectorySeparator(path);
        var name = Path.GetFileName(normalized);
        return string.IsNullOrWhiteSpace(name) ? normalized : name;
    }

    private static void RegisterVerb(string verbPath, string exe)
    {
        using var verb = Registry.CurrentUser.CreateSubKey(verbPath, writable: true)
            ?? throw new IOException("Windows didn't create the Explorer context-menu key.");
        verb.SetValue(null, "Search with Porta");
        verb.SetValue("Icon", exe);
        verb.SetValue("MultiSelectModel", "Single");

        using var command = verb.CreateSubKey("command", writable: true)
            ?? throw new IOException("Windows didn't create the Explorer context-menu command key.");
        command.SetValue(null, $"\"{exe}\" --search-path \"%1\"");
    }

    private static void DeleteVerb(string verbPath)
    {
        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true);
        classes?.DeleteSubKeyTree(verbPath[@"Software\Classes".Length..].TrimStart('\\'), throwOnMissingSubKey: false);
    }
}
