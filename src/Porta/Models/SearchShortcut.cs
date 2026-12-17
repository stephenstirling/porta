namespace Porta.Models;

/// <summary>What Enter does on a search result, with Ctrl and Shift held or not.</summary>
public enum EnterAction { Open, RunAsAdministrator, OpenFileLocation }

/// <summary>Ctrl+Shift+Enter runs the highlighted app as administrator; Ctrl+Enter opens its file location (or a file's).</summary>
public static class SearchShortcut
{
    public const string RunAsAdminKeys = "Ctrl+Shift+Enter", OpenLocationKeys = "Ctrl+Enter";

    public static EnterAction For(object item, bool ctrl, bool shift) => (item, ctrl, shift) switch
    {
        (AppEntry, true, true) => EnterAction.RunAsAdministrator,
        (AppEntry or PathEntry, true, false) => EnterAction.OpenFileLocation,
        _ => EnterAction.Open, // other rows, or other keys: the row's usual action
    };

    /// <summary>The tooltip on an app row in search: its name and the two shortcuts (no file location for Store apps).</summary>
    public static string AppTooltip(string name, bool hasFileLocation) =>
        $"{name}\n{RunAsAdminKeys}: run as administrator" + (hasFileLocation ? $"\n{OpenLocationKeys}: open file location" : "");

    /// <summary>The tooltip on a file or folder row in search.</summary>
    public static string PathTooltip(string fullPath) => $"{fullPath}\n{OpenLocationKeys}: show in folder";
}
