using Microsoft.Win32;

namespace Porta.Services;

/// <summary>
/// Registers a per-user classic shell verb for files and folders. The verb passes the selected path to Porta,
/// which converts the item name to a query and re-enters through the existing search URI activation.
/// </summary>
public static class ExplorerContextMenuRegistration
{
    private const string FileVerb = @"*\shell\Porta.Search";
    private const string DirectoryVerb = @"Directory\shell\Porta.Search";

    /// <summary>Points both entries at <paramref name="exe"/>. Through <see cref="WindowsLinks"/>, which knows who may.</summary>
    /// <param name="classes">HKCU\Software\Classes.</param>
    public static void Register(RegistryKey classes, string exe)
    {
        RegisterVerb(classes, FileVerb, exe);
        RegisterVerb(classes, DirectoryVerb, exe);
    }

    public static void Unregister(RegistryKey classes)
    {
        classes.DeleteSubKeyTree(FileVerb, throwOnMissingSubKey: false);
        classes.DeleteSubKeyTree(DirectoryVerb, throwOnMissingSubKey: false);
    }

    /// <summary>
    /// The selected item's whole path, so that search shows the item itself. As a path it goes to no online search;
    /// its name alone would.
    /// </summary>
    public static string? QueryFromPath(string? selectedPath)
    {
        var path = selectedPath?.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(path) ? null : Path.TrimEndingDirectorySeparator(path);
    }

    private static void RegisterVerb(RegistryKey classes, string verbPath, string exe)
    {
        using var verb = classes.CreateSubKey(verbPath, writable: true)
            ?? throw new IOException("Windows didn't create the Explorer context-menu key.");
        verb.SetValue(null, "Search with Porta");
        verb.SetValue("Icon", exe);
        verb.SetValue("MultiSelectModel", "Single");

        using var command = verb.CreateSubKey("command", writable: true)
            ?? throw new IOException("Windows didn't create the Explorer context-menu command key.");
        command.SetValue(null, $"\"{exe}\" --search-path \"%1\"");
    }
}
