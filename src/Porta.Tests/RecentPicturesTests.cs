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
    [InlineData(289, 8, 8, 2, 3)]   // two rows of pins and the recent apps above
    [InlineData(236, 8, 8, 1, 4)]   // two rows would leave fewer than three files
    [InlineData(200, 8, 8, 1, 3)]   // three rows of pins
    [InlineData(200, 8, 1, 2, 1)]   // but there is only one
    [InlineData(120, 8, 8, 0, 3)]   // the least Recent ever gets: everything in the list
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
                    Assert.True(listRows >= Math.Min(files, 3));
                }
    }

    [Fact]
    public void Four_tiles_fit_whatever_width_the_panel_has()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.25 })
            for (double panel = 300; panel < 460; panel += 0.25)
            {
                double cell = MenuLayout.TileCellWidth(panel, scale);
                Assert.True(4 * cell <= panel + MenuLayout.TileGapX + 0.01);       // the fourth is never pushed to the next row
                Assert.True(panel + MenuLayout.TileGapX - 4 * cell < 4 / scale + 0.01); // and no strip is left
                Assert.Equal(Math.Round(cell * scale), cell * scale, 6);           // sharp edges
            }
        Assert.Contains("SizeChanged=\"RecentTiles_SizeChanged\"", Source("MenuWindow.xaml"));
    }

    // ---------- Two alike ----------

    [Fact]
    public void Two_opened_together_share_a_tile_when_they_look_alike()
    {
        RecentItem[] two = [File(@"C:\A\1.jpg", 1), File(@"C:\A\2.jpg", 2)];
        var tile = Assert.Single(RecentPictures.Tiles(two, (_, _) => true));
        Assert.Equal(("2 pictures", "+1"), (tile.TileTitle, tile.More));
        Assert.Equal(2, RecentPictures.Tiles(two, (_, _) => false).Count);
        Assert.Equal(2, RecentPictures.Tiles([two[0], File(@"C:\A\2.jpg", 30)], (_, _) => true).Count); // not opened together
        Assert.Equal(2, RecentPictures.Together(two).Count);
        Assert.Empty(RecentPictures.Together([two[0], File(@"C:\A\2.jpg", 30)]));
    }

    [Fact]
    public void The_same_shot_from_two_folders_shares_a_tile_that_opens_the_newest()
    {
        // The one in between, from the first folder, is another picture and keeps its tile.
        RecentItem[] three = [File(@"C:\A\other.jpg", 1), File(@"C:\A\shot.jpg", 1.2), File(@"C:\B\copy.jpg", 4)];
        bool Alike(RecentItem a, RecentItem b) => a.Name != "other.jpg" && b.Name != "other.jpg";
        var tiles = RecentPictures.Tiles(three, Alike);
        Assert.Equal(["other.jpg", "shot.jpg"], tiles.Select(t => t.Name));
        Assert.Equal([0, 2], tiles.Select(t => t.Session.Count));
        Assert.False(tiles[1].OpensFolder);
        Assert.Equal("2 pictures that look alike, opened 1.2m ago. Opens the newest", tiles[1].TileSpoken);
        Assert.True(RecentPictures.Tiles([File(@"C:\A\1.jpg", 1), File(@"C:\A\2.jpg", 2)], (_, _) => true)[0].OpensFolder);
    }

    /// <summary>A made-up scene: sky, a hill and a sun.</summary>
    private static PictureLook Scene(int width, int height, double sun, double light, double hill)
    {
        var bgra = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double u = (double)x / width, v = (double)y / height;
                bool isSun = Math.Pow((u - sun) * width / height, 2) + Math.Pow(v - 0.25, 2) < 0.02, isHill = v > hill + 0.2 * Math.Sin(u * 5);
                var (r, g, b) = isSun ? (250, 220, 90) : isHill ? (60 + 40 * u, 120, 50) : (110 + 60 * v, 160 + 30 * u, 220.0);
                int at = (y * width + x) * 4;
                (bgra[at], bgra[at + 1], bgra[at + 2], bgra[at + 3]) = ((byte)Math.Min(255, b * light), (byte)Math.Min(255, g * light), (byte)Math.Min(255, r * light), 255);
            }
        return PictureLook.Of(bgra, width, height);
    }

    [Fact]
    public void Nearly_the_same_shot_is_recognized_and_another_picture_is_not()
    {
        var shot = Scene(96, 72, 0.3, 1, 0.6);
        Assert.True(shot.IsLike(Scene(96, 72, 0.31, 1.03, 0.61))); // a moment later
        Assert.True(shot.IsLike(Scene(64, 48, 0.3, 1, 0.6)));      // the same, smaller
        Assert.False(shot.IsLike(Scene(96, 72, 0.8, 1, 0.35)));    // another scene
        Assert.False(shot.IsLike(Scene(96, 72, 0.3, 0.6, 0.6)));   // at dusk
        Assert.False(shot.IsLike(Scene(72, 96, 0.3, 1, 0.6)));     // upright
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
        var crop = RecentPictures.Crop(width, height, 90, 68);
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
