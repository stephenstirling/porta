using System.Runtime.CompilerServices;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>The pinned area shows a scroll bar only when the pins don't fit.</summary>
public sealed class PinnedScrollTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    // The space the grid gets in the menu with Recent on: about 560 px of the left panel, minus three Recent rows.
    private const double Space = 560;

    private static (double Content, double Grid) Layout(params (bool Named, int Tiles)[] sections)
    {
        var content = MenuLayout.PinnedContentHeight(sections);
        var (grid, _) = MenuLayout.SplitPinnedContentAndRecent(Space, content, showRecent: true);
        return (content, grid);
    }

    [Theory]
    [InlineData(1)]   // one row
    [InlineData(6)]   // two full rows (the reported case)
    [InlineData(7)]   // three rows
    public void Pins_that_fit_show_no_scroll_bar(int pins)
    {
        var (content, grid) = Layout((false, pins));
        Assert.Equal(content, grid);                       // the grid is exactly as tall as its rows
        Assert.False(MenuLayout.PinnedNeedsScroll(content, grid));
    }

    [Fact]
    public void Thirty_pins_scroll()
    {
        var (content, grid) = Layout((false, 30));
        Assert.True(grid < content);
        Assert.True(MenuLayout.PinnedNeedsScroll(content, grid));
    }

    [Fact]
    public void Folders_and_groups_count_like_their_tiles_and_headings()
    {
        // Ungrouped: four apps and a folder (a folder is one tile); a named group of two; an empty named group.
        var (content, grid) = Layout((false, 5), (true, 2), (true, 0));
        Assert.Equal(2 * 92 + (36 + 92) + (36 + 44), content);
        Assert.False(MenuLayout.PinnedNeedsScroll(content, grid));

        var (many, manyGrid) = Layout((false, 9), (true, 9), (true, 6));
        Assert.True(MenuLayout.PinnedNeedsScroll(many, manyGrid));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void Every_height_is_whole_pixels_at_each_scaling(double scale)
    {
        // So rounding can't make the pins a pixel taller than their space; and a part of a pixel never brings the bar back.
        foreach (var height in new double[] { MenuLayout.PinnedCellHeight, MenuLayout.GroupHeaderHeight, MenuLayout.EmptyGroupHeight })
            Assert.Equal(Math.Round(height * scale), height * scale);
        Assert.False(MenuLayout.PinnedNeedsScroll(184.4, 184));
        Assert.True(MenuLayout.PinnedNeedsScroll(185, 184));
    }

    [Fact]
    public void The_tile_grids_have_no_hidden_padding_and_the_bar_is_off_when_it_fits()
    {
        var xaml = Source("MenuWindow.xaml");
        var section = xaml[xaml.IndexOf("<DataTemplate x:Key=\"PinSectionTemplate\"", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("</DataTemplate>", StringComparison.Ordinal)];
        Assert.Contains("Padding=\"0\" SelectionMode=\"None\"", section); // GridView's default adds 10 px at the bottom
        Assert.Contains("ItemHeight=\"92\"", section);

        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("PinnedScroller.VerticalScrollBarVisibility = MenuLayout.PinnedNeedsScroll(content, grid)", code);
        Assert.Contains("? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;", code);
    }
}
