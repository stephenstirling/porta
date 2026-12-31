using Microsoft.Win32;

namespace Porta.Services;

/// <summary>
/// The search link (stirling-porta://) and "Search with Porta" in File Explorer. Each version has its own folder, so both
/// must follow the installed one: only that copy writes or removes them, never an older version, a build or a test copy.
/// </summary>
public static class WindowsLinks
{
    /// <summary>For Integra, after it put a version in place: points both at this copy, without starting Porta.</summary>
    public const string RegisterSwitch = "--register";

    /// <summary>Points the search link at this copy, and the Explorer entries too or removes them. False when nothing (or not all) was changed.</summary>
    /// <param name="explorerEntries">"Search with Porta in File Explorer"; null when the settings can't be read: they stay as they are.</param>
    public static bool Apply(bool? explorerEntries)
    {
        if (!StartupRegistration.IsInstalledCopy)
        {
            Log.Write("search link and Explorer entries left alone: only the installed Porta changes them, not " + Environment.ProcessPath);
            return false;
        }
        return Change(classes => Write(classes, Environment.ProcessPath!, explorerEntries));
    }

    /// <summary>For uninstalling: removes both.</summary>
    public static bool Remove() => StartupRegistration.IsInstalledCopy && Change(Remove);

    public static void Write(RegistryKey classes, string exe, bool? explorerEntries)
    {
        PortaSearchProtocol.Register(classes, exe);
        if (explorerEntries == true) ExplorerContextMenuRegistration.Register(classes, exe);
        else if (explorerEntries == false) ExplorerContextMenuRegistration.Unregister(classes);
    }

    public static void Remove(RegistryKey classes)
    {
        PortaSearchProtocol.Unregister(classes);
        ExplorerContextMenuRegistration.Unregister(classes);
    }

    private static bool Change(Action<RegistryKey> change)
    {
        try
        {
            using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
            change(classes);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Write("couldn't change the search link or the Explorer entries: " + ex.Message);
            return false;
        }
    }
}
