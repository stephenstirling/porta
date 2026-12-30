using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>The pinned area on screen: folder tiles, group headings, keys, screen readers, fit, and the settings button.</summary>
public sealed class PinnedAreaTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    private static AppEntry App(string name) => new() { Id = name.ToLowerInvariant(), Name = name };

    [Fact]
    public void Screen_readers_hear_folder_names_and_how_many_apps_they_hold()
    {
        var folder = new PinTile
        {
            Pin = new PinItem { Kind = PinLayout.Folder, Name = "Kitchen" },
            Apps = [App("Kettle"), App("Lantern"), App("Meadow")],
        };
        Assert.Equal("Kitchen, folder, 3 apps", folder.AutomationName);
        Assert.Equal("Kettle", folder.Preview1!.Name);
        Assert.Null(folder.Preview4); // a three-app folder leaves the fourth corner empty

        var one = new PinTile { Pin = new PinItem { Kind = PinLayout.Folder, Name = "Tools" }, Apps = [App("Garden")] };
        Assert.Equal("Tools, folder, 1 app", one.AutomationName);

        var app = new PinTile { Pin = new PinItem { AppId = "garden" }, App = App("Garden") };
        Assert.Equal("Garden", app.AutomationName);

        var group = new PinSection { Header = new PinItem { Kind = PinLayout.Group, Name = "Work" } };
        group.Tiles.Add(folder);
        Assert.Equal("Work, group, 1 item", group.AutomationName);

        // Every tile's container takes that name, in Pinned and in an open folder.
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("AutomationProperties.SetName(args.ItemContainer, tile.AutomationName);", code);
        Assert.Equal(2, Regex.Matches(Source("MenuWindow.xaml"), @"ContainerContentChanging=""PinTiles_ContainerContentChanging""").Count);
    }

    [Fact]
    public void Headings_and_empty_groups_are_counted_so_the_grid_still_fits_and_Recent_shares_the_space()
    {
        // 7 ungrouped pins (3 rows), a "Work" group with 2 (1 row), an empty group (its drop strip)
        var height = MenuLayout.PinnedContentHeight([(false, 7), (true, 2), (true, 0)]);
        Assert.Equal(3 * 92 + (36 + 92) + (36 + 44), height);
        Assert.Equal(0, MenuLayout.PinnedContentHeight([(false, 0)]));

        // With lots of pins the grid stops where Recent keeps its three rows, and scrolls.
        var (grid, recent) = MenuLayout.SplitPinnedContentAndRecent(500, 2000, showRecent: true);
        Assert.Equal(500 - MenuLayout.RecentMinRows * MenuLayout.RecentRowHeight, grid);
        Assert.Equal(MenuLayout.RecentMinRows, recent);

        // The heading in the XAML is the height the layout counts.
        Assert.Contains("<ContentControl Height=\"28\" Margin=\"4,6,0,2\"", Source("MenuWindow.xaml"));
        Assert.Equal(28 + 6 + 2, MenuLayout.GroupHeaderHeight);
        Assert.Contains("MenuLayout.PinnedContentHeight(_sections.Select(s => (s.Header is not null, s.Tiles.Count)))", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void Folder_tiles_show_a_2x2_preview_and_pinned_scrolls_as_one()
    {
        var xaml = Source("MenuWindow.xaml");
        foreach (var n in new[] { 1, 2, 3, 4 })
            Assert.Contains($"Source=\"{{x:Bind Preview{n}.SmallIcon, Mode=OneWay}}\"", xaml);
        // The groups' own grids don't scroll; the whole pinned area does.
        Assert.Contains("ScrollViewer.VerticalScrollMode=\"Disabled\" ScrollViewer.VerticalScrollBarVisibility=\"Disabled\"", xaml);
        Assert.Matches(@"<ScrollViewer x:Name=""PinnedScroller""[^>]*VerticalScrollBarVisibility=""Auto""", xaml);
    }

    [Fact]
    public void Keys_Esc_closes_a_folder_F2_renames_and_arrows_move_between_groups()
    {
        var code = Source("MenuWindow.xaml.cs");
        // Esc: a group rename first, then an open folder, and only then the search text or the menu.
        int rename = code.IndexOf("case VirtualKey.Escape when _editingSection", StringComparison.Ordinal);
        int folder = code.IndexOf("case VirtualKey.Escape when _openFolder is not null:", StringComparison.Ordinal);
        int plain = code.IndexOf("case VirtualKey.Escape:", StringComparison.Ordinal);
        Assert.True(rename > 0 && rename < folder && folder < plain);
        Assert.Contains("case VirtualKey.F2 when !searching && PinnedPanel.Visibility == Visibility.Visible:", code);
        Assert.Contains("case GridViewItem { Content: PinTile { IsFolder: true } tile }:", code);
        Assert.Contains("case ContentControl { DataContext: PinSection { Header: { } group } }:", code);
        // Enter opens a folder or starts an app (a grid's item click), and arrows cross from one group's grid to the next.
        Assert.Contains("if (tile.IsFolder) OpenFolder(tile.Pin);", code);
        Assert.Contains("XYFocusKeyboardNavigation=\"Enabled\"", Source("MenuWindow.xaml"));
    }

    [Fact]
    public void The_menus_offer_folders_and_groups()
    {
        var code = Source("MenuWindow.xaml.cs");
        foreach (var text in new[] { "\"Add to folder\"", "\"New folder\"", "\"Remove from folder\"", "\"Rename\"", "\"Ungroup\"",
                                     "\"Add group\"", "\"Rename group\"", "\"Remove group\"" })
            Assert.Contains(text, code);
    }

    [Fact]
    public void The_settings_button_is_a_sliders_icon_called_Porta_settings()
    {
        var xaml = Source("MenuWindow.xaml").Replace("\r\n", "\n");
        var button = xaml[xaml.IndexOf("<Button x:Name=\"PaletteButton\"", StringComparison.Ordinal)..xaml.IndexOf("<Flyout x:Name=\"PaletteFlyout\"", StringComparison.Ordinal)];
        Assert.Contains("AutomationProperties.Name=\"Porta settings\" ToolTipService.ToolTip=\"Porta settings\"", button);
        Assert.Contains("<Path Width=\"16\" Height=\"16\"", button); // Porta's own drawing
        Assert.DoesNotContain("<FontIcon", button);
        Assert.DoesNotContain("&#xE790;", xaml); // the old palette
        // Not the Control Panel's own sliders icon, so the two never look alike.
        Assert.Contains("<FontIcon Glyph=\"&#xE9E9;\" FontSize=\"18\" /><TextBlock Text=\"Control Panel\" />", xaml);
    }
}
