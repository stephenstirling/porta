using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Right-clicking an app: the items, and where "Open file location" points.</summary>
public sealed class AppMenuTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative)).Replace("\r\n", "\n");

    [Fact]
    public void Open_file_location_finds_the_apps_start_menu_shortcut()
    {
        var root = Directory.CreateTempSubdirectory("porta-startmenu-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Garden Tools"));
            File.WriteAllText(Path.Combine(root, "Garden Tools", "Garden Planner.lnk"), "");
            File.WriteAllText(Path.Combine(root, "Kettle.lnk"), "");

            Assert.Equal(Path.Combine(root, "Garden Tools", "Garden Planner.lnk"), AppLocation.FindShortcut("garden planner", [root]));
            Assert.Equal(Path.Combine(root, "Kettle.lnk"), AppLocation.FindShortcut("Kettle", ["", Path.Combine(root, "missing"), root]));
            Assert.Null(AppLocation.FindShortcut("Lantern", [root]));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Program_paths_listed_by_known_folder_become_real_paths()
    {
        var programFiles = Guid.Parse("6D809377-6AF0-444B-8957-A3773F02200E");
        string? Folder(Guid id) => id == programFiles ? @"C:\Program Files" : null;

        Assert.Equal(@"C:\Program Files\Garden\garden.exe",
            AppLocation.ExpandKnownFolder(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Garden\garden.exe", Folder));
        Assert.Null(AppLocation.ExpandKnownFolder(@"{00000000-0000-0000-0000-000000000001}\Garden\garden.exe", Folder));
        Assert.Null(AppLocation.ExpandKnownFolder("Garden.Planner", Folder));
    }

    [Fact]
    public void Store_apps_have_no_file_location()
    {
        Assert.True(AppLocation.IsStoreApp("Contoso.GardenPlanner_8wekyb3d8bbwe!App"));
        Assert.False(AppLocation.IsStoreApp(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Garden\garden.exe"));
        Assert.Null(AppLocation.Find("Garden Planner", "Contoso.GardenPlanner_8wekyb3d8bbwe!App"));
    }

    [Fact]
    public void The_menu_has_every_item_in_order_and_never_uninstalls_directly()
    {
        var code = Source("MenuWindow.xaml.cs");
        var menu = code[code.IndexOf("private MenuFlyout AppMenu(AppEntry app)", StringComparison.Ordinal)..];
        menu = menu[..menu.IndexOf("\n    }\n", StringComparison.Ordinal)];

        foreach (var text in new[] { "\"Open\"", "\"Run as administrator\"", "\"Open file location\"", "\"Unpin from Porta\" : \"Pin to Porta\"",
                                     "\"Show in All apps\" : \"Hide from All apps\"", "\"Uninstall\"" })
            Assert.Contains(text, menu);
        string[] order = ["menu.Items.Add(open);", "menu.Items.Add(admin);", "menu.Items.Add(folder);", "menu.Items.Add(pin);",
                          "menu.Items.Add(hide);", "menu.Items.Add(uninstall);"];
        var at = order.Select(o => menu.IndexOf(o, StringComparison.Ordinal)).ToList();
        Assert.All(at, i => Assert.True(i > 0));
        Assert.Equal(at.Order(), at);

        // Uninstall only opens Windows' own Installed apps page.
        Assert.Contains("Launcher.OpenUninstallPage();", menu);
        Assert.Contains("new ProcessStartInfo(\"ms-settings:appsfeatures\")", Source(Path.Combine("Services", "Launcher.cs")));

        // The same menu for All apps and search rows (Item_RightTapped) and for pins (PinMenu adds the folder items).
        Assert.Contains("AppMenu(app).ShowAt(element, e.GetPosition(element));", code);
        Assert.Contains("var menu = AppMenu(app);", code);
    }
}
