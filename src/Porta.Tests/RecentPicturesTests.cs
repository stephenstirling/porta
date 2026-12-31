using System.Runtime.CompilerServices;
using System.Text.Json;
using Porta.Models;
using Porta.Services;
using Xunit;
using Arrow = Porta.Models.RecentPictures.Arrow;

namespace Porta.Tests;

/// <summary>Recent pictures as a grid: what goes in it, sessions sharing a tile, its place in the menu, the keyboard and the setting.</summary>
public sealed class RecentPicturesTests
{
    private static readonly DateTime Noon = new(2026, 1, 5, 12, 0, 0);

    private static RecentItem File(string path, double minutesAgo = 0, bool folder = false) => new()
    {
        Name = Path.GetFileName(path), LinkPath = path + ".lnk", TargetPath = path, IsFolder = folder, OpenedAt = Noon.AddMinutes(-minutesAgo), When = $"{minutesAgo}m ago",
    };

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Theory]
    [InlineData(@"C:\Sample\Lake.jpg", true)]
    [InlineData(@"C:\Sample\LAKE.HEIC", true)]
    [InlineData(@"C:\Sample\Harbor.mp4", true)]
    [InlineData(@"C:\Sample\Budget.xlsx", false)]
    [InlineData(@"C:\Sample\Manual.pdf", false)]
    [InlineData(@"\\server\photos\Lake.jpg", false)] // no preview is made for a network place, so it stays in the list
    public void Local_pictures_and_videos_go_in_the_grid(string path, bool expected) =>
        Assert.Equal(expected, RecentPictures.Belongs(File(path)));

    [Fact]
    public void A_folder_named_like_a_picture_stays_in_the_list() =>
        Assert.False(RecentPictures.Belongs(File(@"C:\Sample\Old.jpg", folder: true)));

    [Fact]
    public void Three_or_more_from_one_folder_within_five_minutes_of_each_other_share_a_tile()
    {
        var trip = Enumerable.Range(0, 13).Select(i => File($@"C:\Sample\Trip\{i}.jpg", 10 + i * 4)); // 48 minutes in all, never more than 4 apart
        var tiles = RecentPictures.Tiles([File(@"C:\Sample\Lake.jpg", 5), .. trip, File(@"C:\Sample\Trip\Later.jpg", 300)]);
        Assert.Equal(["Lake.jpg", "0.jpg", "Later.jpg"], tiles.Select(t => t.Name));
        Assert.Equal([0, 13, 0], tiles.Select(t => t.Session.Count));
        Assert.Equal("+12", tiles[1].More);
        Assert.Equal("13 pictures", tiles[1].TileTitle);
        Assert.Equal("13 pictures in Trip, opened 10m ago. Opens the folder", tiles[1].TileSpoken);
    }

    [Fact]
    public void Two_or_ones_further_apart_or_from_other_folders_keep_their_own_tiles()
    {
        Assert.Equal(2, RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\A\2.jpg", 2)]).Count);
        Assert.Equal(3, RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\A\2.jpg", 7), File(@"C:\A\3.jpg", 13)]).Count);
        Assert.Equal(3, RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\B\2.jpg", 2), File(@"C:\C\3.jpg", 3)]).Count);
        // Another folder's picture in between doesn't break up a session, and the order stays newest first.
        var mixed = RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\B\x.jpg", 2), File(@"C:\A\2.jpg", 3), File(@"C:\A\3.jpg", 4)]);
        Assert.Equal(["1.jpg", "x.jpg"], mixed.Select(t => t.Name));
        var pairFirst = RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\B\x.jpg", 2), File(@"C:\A\2.jpg", 3)]);
        Assert.Equal(["1.jpg", "x.jpg", "2.jpg"], pairFirst.Select(t => t.Name));
    }

    [Fact]
    public void Names_say_what_a_tile_is()
    {
        Assert.Equal("Video, Harbor.mp4, opened 5m ago", File(@"C:\Sample\Harbor.mp4", 5).TileSpoken);
        Assert.Equal("Picture, Lake.jpg, opened 5m ago", File(@"C:\Sample\Lake.jpg", 5).TileSpoken);
        Assert.Equal("3 pictures and videos", RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\A\2.mp4", 2), File(@"C:\A\3.jpg", 3)])[0].TileTitle);
        Assert.Equal("3 videos", RecentPictures.Tiles([File(@"C:\A\1.mov", 1), File(@"C:\A\2.mp4", 2), File(@"C:\A\3.mp4", 3)])[0].TileTitle);
        Assert.Null(RecentPictures.Tiles([File(@"D:\1.jpg", 1), File(@"D:\2.jpg", 2), File(@"D:\3.jpg", 3)])[0].FolderToHide); // never a whole drive
    }

    [Theory]
    [InlineData(328, 6, 8, 2, 4)]
    [InlineData(328, 4, 8, 1, 6)]   // one row when that holds them all
    [InlineData(328, 0, 8, 0, 8)]   // no pictures: as before
    [InlineData(236, 8, 8, 2, 2)]
    [InlineData(200, 8, 8, 1, 3)]   // two rows would leave one file
    [InlineData(200, 8, 1, 2, 1)]   // but there is only one
    [InlineData(120, 8, 8, 1, 1)]   // the least Recent ever gets: still a file below
    [InlineData(328, 8, 0, 2, 4)]   // only pictures
    public void The_grid_takes_up_to_two_rows_and_leaves_room_for_the_list(double space, int tiles, int files, int tileRows, int listRows) =>
        Assert.Equal((tileRows, listRows), MenuLayout.SplitRecent(space, tiles, files));

    [Fact]
    public void Tiles_and_list_never_need_more_than_Recent_has()
    {
        for (double space = 120; space < 520; space++)
            for (int tiles = 0; tiles <= 9; tiles++)
                for (int files = 0; files <= 9; files++)
                {
                    var (tileRows, listRows) = MenuLayout.SplitRecent(space, tiles, files);
                    Assert.True(MenuLayout.TilesHeight(tileRows) + listRows * MenuLayout.RecentRowHeight <= space);
                    if (files > 0) Assert.True(listRows > 0);
                    if (tiles > 0) Assert.True(tileRows > 0);
                }
    }

    [Fact]
    public void Four_tiles_fill_the_left_panel_and_the_XAML_uses_the_same_sizes()
    {
        Assert.Equal(MenuLayout.MenuWidth - MenuLayout.RightPaneWidth - 2 * MenuLayout.LeftPanelSidePadding,
            4 * MenuLayout.TileWidth + 3 * MenuLayout.TileGapX);
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains($"MaximumRowsOrColumns=\"{RecentPictures.Columns}\" ItemWidth=\"{MenuLayout.TileWidth + MenuLayout.TileGapX}\" ItemHeight=\"{MenuLayout.TileHeight + MenuLayout.TileGapY}\"", xaml);
        Assert.Contains($"<Setter Property=\"Margin\" Value=\"0,0,{MenuLayout.TileGapX},{MenuLayout.TileGapY}\" />", xaml);
        Assert.Contains($"<Grid Width=\"{MenuLayout.TileWidth}\" Height=\"{MenuLayout.TileHeight}\">", xaml);
    }

    [Theory]
    // Six tiles (0-5), then three files (6-8).
    [InlineData(0, Arrow.Right, 1)]
    [InlineData(5, Arrow.Right, 5)]
    [InlineData(0, Arrow.Left, 0)]
    [InlineData(1, Arrow.Down, 5)]
    [InlineData(3, Arrow.Down, 5)]  // nothing straight below: the last tile
    [InlineData(4, Arrow.Down, 6)]  // into the list
    [InlineData(4, Arrow.Up, 0)]
    [InlineData(2, Arrow.Up, 2)]
    [InlineData(6, Arrow.Up, 4)]    // back to the last row of tiles
    [InlineData(6, Arrow.Down, 7)]
    [InlineData(8, Arrow.Down, 8)]
    public void Arrow_keys_go_through_the_tiles_into_the_list_and_back(int at, Arrow arrow, int to) =>
        Assert.Equal(to, RecentPictures.Step(at, 6, 9, arrow));

    [Fact]
    public void Down_stays_on_the_last_tile_without_a_list() => Assert.Equal(5, RecentPictures.Step(5, 6, 6, Arrow.Down));

    [Theory]
    [InlineData(1600, 1200, 6, 0, 1588, 1200)]     // almost the tile's shape: the middle
    [InlineData(1200, 1600, 0, 83, 1200, 907)]    // tall: near the top, where heads usually are
    [InlineData(4000, 1000, 1338, 0, 1324, 1000)] // very wide: the middle
    [InlineData(40, 30, 0, 0, 40, 30)]            // smaller than the tile
    public void A_tile_shows_the_upper_part_of_tall_pictures_and_the_middle_of_wide_ones(int width, int height, int x, int y, int w, int h)
    {
        var crop = RecentPictures.Crop(width, height, MenuLayout.TileWidth, MenuLayout.TileHeight);
        Assert.InRange(crop.X, x - 1, x + 1);
        Assert.InRange(crop.Y, y - 1, y + 1);
        Assert.InRange(crop.Width, w - 1, w + 1);
        Assert.InRange(crop.Height, h - 1, h + 1);
        Assert.True(crop.X >= 0 && crop.Y >= 0 && crop.X + crop.Width <= width && crop.Y + crop.Height <= height);
    }

    [Fact]
    public void A_shortcut_that_cannot_be_read_is_passed_over()
    {
        var folder = Directory.CreateTempSubdirectory("porta-link").FullName;
        try
        {
            Assert.Null(RecentFiles.TargetPath(Path.Combine(folder, "gone.lnk")));
            Assert.Null(RecentFiles.TargetPath(Path.Combine(folder, "no such folder", "gone.lnk")));
            Assert.Null(RecentFiles.TargetPath(Path.Combine(folder, new string('a', 240), new string('b', 200) + ".lnk")));
            var broken = Path.Combine(folder, "broken.lnk");
            System.IO.File.WriteAllText(broken, "not a shortcut");
            Assert.True(string.IsNullOrEmpty(RecentFiles.TargetPath(broken)));
        }
        finally { Directory.Delete(folder, true); }
    }

    // ---------- The setting ----------

    [Fact]
    public void Pictures_and_list_is_the_default_and_previews_stay_off_for_anyone_who_has_them_off()
    {
        var setting = SettingsList.All.Single(s => s.Key == nameof(PortaSettings.RecentPictureGrid));
        Assert.Equal(["Pictures and list", "List only", "Small icons, no previews"], setting.Choices);
        Assert.Equal(0, setting.Get!(new PortaSettings()));
        Assert.Equal(0, setting.Get(JsonSerializer.Deserialize<PortaSettings>("""{ "ShowRecentPreviews": true }""")!));

        var off = JsonSerializer.Deserialize<PortaSettings>("""{ "ShowRecentPreviews": false }""")!; // from before the grid
        Assert.Equal(2, setting.Get(off));
        Assert.False(off.ShowRecentPreviews);
        setting.Set!(off, 1);
        Assert.True(off is { ShowRecentPreviews: true, RecentPictureGrid: false });
        setting.Set(off, 0);
        Assert.True(off is { ShowRecentPreviews: true, RecentPictureGrid: true });
        setting.Set(off, 2);
        Assert.False(off.ShowRecentPreviews);
    }

    [Fact]
    public void The_grid_needs_previews_on() =>
        Assert.Contains("if (show && s.ShowRecentPreviews && s.RecentPictureGrid)", Source("MenuWindow.Recent.cs"));

    [Fact]
    public void Removing_a_session_hides_every_picture_in_it()
    {
        var folder = Directory.CreateTempSubdirectory("porta-recent").FullName;
        try
        {
            var hidden = new RecentHidden(Path.Combine(folder, "recent-hidden.json"));
            hidden.Remove([@"C:\Trip\1.jpg", @"C:\Trip\2.jpg"], Noon);
            var again = new RecentHidden(Path.Combine(folder, "recent-hidden.json"));
            Assert.True(again.Hides(@"C:\Trip\1.jpg", Noon) && again.Hides(@"C:\Trip\2.jpg", Noon.AddMinutes(-1)));
            Assert.False(again.Hides(@"C:\Trip\1.jpg", Noon.AddMinutes(1))); // opened again
            Assert.False(again.Hides(@"C:\Trip\3.jpg", Noon));
        }
        finally { Directory.Delete(folder, true); }
    }
}
