using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// The pinned grid fills the left panel evenly with small side margins, at 100%, 125% and 150% display scaling and with
/// 1, 7 or 30 pins. Works it out the way MenuWindow sizes itself, for a 1920 x 1080 screen with the taskbar at the bottom.
/// </summary>
public sealed class MenuLayoutTests
{
    // Heights in the left panel above the grid (MenuWindow.xaml): top and bottom padding, search box,
    // "Pinned" header line, and the spacing between those rows.
    private const double TopPadding = 26, BottomPadding = 18, SearchBox = 40, HeaderLine = 32, RowSpacing = 16;
    private const double ItemMargin = 2;      // GridViewItem margin in the grid
    private const double ScrollBarWidth = 12;
    // A pinned item, top to bottom (MenuWindow.xaml): padding, icon tile, spacing, then the name's lines.
    private const double ItemTopPadding = 1, IconTile = 40, IconToName = 1, NameLineHeight = 14, NameMaxLines = 3; // WinUI's scroll bar at its widest (while the pointer is over it)

    private sealed record Layout(double LeftPanel, double GridWidth, double Cell, double GridHeight);

    /// <summary>Same sums as MenuWindow.PositionWindow and the XAML: the window is clamped to the work area.</summary>
    private static Layout For(double scale, int screenWidth = 1920, int screenHeight = 1080)
    {
        int workHeight = screenHeight - (int)(48 * scale);   // the taskbar is 48 px at 100%
        int width = Math.Min((int)(MenuLayout.MenuWidth * scale), screenWidth);
        int height = Math.Min((int)(MenuLayout.MenuHeight * scale), workHeight - (int)(MenuLayout.GapAboveTaskbar * scale));

        double left = width / scale - MenuLayout.RightPaneWidth;
        double grid = left - 2 * MenuLayout.LeftPanelSidePadding;
        double gridHeight = height / scale - TopPadding - BottomPadding - SearchBox - HeaderLine - 2 * RowSpacing;
        return new Layout(left, grid, MenuLayout.PinnedCellWidth(grid), gridHeight);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void Four_columns_fill_the_panel_with_small_even_margins(double scale)
    {
        var l = For(scale);

        Assert.Equal(420, l.LeftPanel, 0.5);
        Assert.True(4 * l.Cell <= l.GridWidth);
        Assert.True(l.GridWidth - 4 * l.Cell < 4, "the columns fill the width; at most 3 px are left over");

        // From the panel's edge to the edge of an item's highlight: 16 to 20 px on both sides.
        double leftMargin = MenuLayout.LeftPanelSidePadding + ItemMargin;
        double rightMargin = l.LeftPanel - MenuLayout.LeftPanelSidePadding - 4 * l.Cell + ItemMargin;
        Assert.InRange(leftMargin, 16, 20);
        Assert.InRange(rightMargin, 16, 22);

        Assert.True(l.Cell >= 92, "room for the 40 px icon tile and names of two or three lines");
    }

    [Theory]
    [InlineData(1.0, 6)]
    [InlineData(1.25, 6)]
    [InlineData(1.5, 6)]   // the window is shortened to fit above the taskbar at 150% on a 1080-line screen
    public void About_six_rows_show_before_the_grid_scrolls(double scale, int rows)
    {
        // Within a pixel: at 125% rounding leaves 551.6 px, which still show.
        Assert.Equal(rows, (int)((For(scale).GridHeight + 1) / MenuLayout.PinnedCellHeight));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 2)]
    [InlineData(30, 8)]
    public void Pins_fill_rows_of_four(int pins, int rows)
    {
        Assert.Equal(rows, MenuLayout.PinnedRows(pins));
        foreach (var scale in new[] { 1.0, 1.25, 1.5 })
        {
            bool scrolls = rows * MenuLayout.PinnedCellHeight > For(scale).GridHeight;
            Assert.Equal(pins == 30, scrolls);   // 1 and 7 pins fit; 30 scroll
        }
    }

    [Fact]
    public void Four_pins_fit_whatever_width_the_panel_has()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.25 })
            for (double panel = 300; panel < 460; panel += 0.25)
            {
                double cell = MenuLayout.PinnedCellWidth(panel, scale);
                Assert.True(4 * cell <= panel + 0.01);
                Assert.Equal(Math.Round(cell * scale), cell * scale, 6);
            }
        Assert.Contains("grid.XamlRoot?.RasterizationScale ?? 1)", File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml.cs")));
    }

    [Fact]
    public void A_three_line_name_fits_the_cell_without_being_cut()
    {
        double item = ItemTopPadding + IconTile + IconToName + NameMaxLines * NameLineHeight;
        Assert.True(item <= MenuLayout.PinnedCellHeight, $"item {item} px, cell {MenuLayout.PinnedCellHeight} px");
    }

    // The pinned grid and Recent share what's left under the "Recent" heading: at 100% on a 1080-line screen about
    // 552 px for the grid area, less the heading (22) and the panel's row spacing (3 x 6).
    private const double SharedHeight = 552 - 22 - 18;

    [Theory]
    [InlineData(1, 1, 10)]    // one row of pins: Recent fills the rest with 10 rows
    [InlineData(7, 2, 8)]     // two rows of pins: Recent shrinks to 8
    [InlineData(30, 4, 3)]    // many pins: Recent keeps its 3 rows, the grid shows 4 rows and scrolls
    public void Recent_fills_the_space_the_pins_leave_but_keeps_three_rows(int pins, int gridRows, int recentRows)
    {
        var (grid, recent) = MenuLayout.SplitPinnedAndRecent(SharedHeight, pins, showRecent: true);

        Assert.Equal(gridRows, (int)(grid / MenuLayout.PinnedCellHeight));
        Assert.Equal(recentRows, recent);
        Assert.True(grid + recent * MenuLayout.RecentRowHeight <= SharedHeight, "nothing is pushed out of the panel");
    }

    [Fact]
    public void Recent_never_drops_below_three_rows_even_in_a_short_panel()
    {
        var (grid, recent) = MenuLayout.SplitPinnedAndRecent(100, 30, showRecent: true);
        Assert.Equal(0, grid);
        Assert.Equal(MenuLayout.RecentMinRows, recent);
    }

    [Fact]
    public void With_Recent_off_the_pins_get_all_the_space()
    {
        Assert.Equal((SharedHeight, 0), MenuLayout.SplitPinnedAndRecent(SharedHeight, 30, showRecent: false));
    }

    [Fact]
    public void The_picture_is_a_clean_circle_at_the_top_of_the_right_panel_with_the_name_centred_under_it()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml"));
        int ring = MenuLayout.AvatarRing, photo = MenuLayout.AvatarPicture;

        // Equal width and height: the photo and the letter placeholder (both drawn by PersonPicture) stay round, not stretched.
        Assert.True(photo < ring, "the photo or letter sits inside the ring");
        var top = Regex.Match(xaml, @"<StackPanel x:Name=""AccountPanel"".*?</StackPanel>", RegexOptions.Singleline).Value;
        Assert.Contains($"<Grid x:Name=\"AvatarRing\" Width=\"{ring}\" Height=\"{ring}\" HorizontalAlignment=\"Center\">", top);
        Assert.Contains($"<PersonPicture x:Name=\"Avatar\" Width=\"{photo}\" Height=\"{photo}\" />", top);
        Assert.Matches(@"x:Name=""UserNameText""[^>]*HorizontalAlignment=""Center"" TextAlignment=""Center""", top);
        Assert.True(top.IndexOf("AvatarRing", StringComparison.Ordinal) < top.IndexOf("UserNameText", StringComparison.Ordinal), "the name is under the picture");

        // Nothing sticks out above the panel any more: one row, no strip for the picture.
        Assert.DoesNotContain("<RowDefinition Height=\"50\" />", xaml);
        Assert.DoesNotContain("Grid.RowSpan=\"2\" Grid.Column=\"1\"", xaml);
    }

    // Every row the right panel can have: nine of one line, and Windows Update and Weather with their second lines.
    private static readonly double AllRows = 9 * RowLayout.RowHeight + 2 * RowLayout.TwoLineRowHeight;

    /// <summary>What the rows have, less what they need: never below 0, so there is no scroll bar.</summary>
    private static double RailSpare(double panel, bool clock) =>
        panel - AllRows - MenuLayout.RailBottomRow - MenuLayout.RailName - (clock ? MenuLayout.RailClock : 0) - MenuLayout.FitRail(panel, AllRows, clock).Total;

    [Fact]
    public void The_right_panel_never_scrolls_with_everything_on_and_keeps_its_80_px_photo()
    {
        Assert.True(RailSpare(MenuLayout.MenuHeight, clock: false) >= 12);
        Assert.True(RailSpare(MenuLayout.MenuHeight, clock: true) >= 0);
        foreach (bool clock in new[] { false, true })
            Assert.Equal(80, MenuLayout.FitRail(MenuLayout.MenuHeight, AllRows, clock).Picture);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]   // the menu is shortened on a 1080-line screen: only there the photo gives way too
    public void The_right_panel_fits_at_every_scale_on_a_1080_line_screen(double scale)
    {
        double panel = For(scale).GridHeight + TopPadding + BottomPadding + SearchBox + HeaderLine + 2 * RowSpacing;
        foreach (bool clock in new[] { false, true })
            Assert.True(RailSpare(panel, clock) >= 0, $"{RailSpare(panel, clock):0.#} px spare at {scale:P0}, clock {clock}");
    }

    [Fact]
    public void Dividers_separate_the_folders_the_system_links_and_the_tools()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml"));
        var order = new[] { "\"UserFolderRow\"", "\"FoldersDivider\"", "\"PcContent\"", "\"SettingsContent\"", "\"SystemDivider\"", "\"RunContent\"", "\"WindowsUpdateRow\"" }
            .Select(n => xaml.IndexOf("x:Name=" + n, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);
    }

    [Fact]
    public void Windows_draws_the_frame_with_no_hand_cut_shape_shadow_window_or_edge_line()
    {
        var porta = Path.Combine(SourceDir(), "..", "Porta");
        var menu = File.ReadAllText(Path.Combine(porta, "MenuWindow.xaml.cs"));
        var native = File.ReadAllText(Path.Combine(porta, "Interop", "Native.cs"));

        Assert.Contains("Native.UseWindowsFrame(_hwnd)", menu);
        Assert.Contains("int round = 2; // DWMWCP_ROUND", native);
        Assert.Contains("int ncEnabled = 2; // DWMNCRP_ENABLED", native);
        Assert.DoesNotContain("DWMWA_COLOR_DEFAULT", native);   // Windows' default border follows the accent setting
        Assert.Contains("(style | WS_THICKFRAME)", native);   // the frame Windows draws the shadow for
        Assert.DoesNotContain("SetWindowRgn", native + menu);
        Assert.DoesNotContain("ShadowWindow", menu);
        Assert.False(File.Exists(Path.Combine(porta, "Interop", "ShadowWindow.cs")));
        Assert.DoesNotContain("BorderBrush=\"{ThemeResource PortaHairlineBrush}\"", File.ReadAllText(Path.Combine(porta, "MenuWindow.xaml")));
    }

    [Fact]
    public void The_scroll_bar_fits_in_the_gutter_beside_the_last_column()
    {
        Assert.True(MenuLayout.PinnedScrollGutter >= ScrollBarWidth);
        Assert.True(MenuLayout.PinnedScrollGutter < MenuLayout.LeftPanelSidePadding, "the scroll bar stays inside the left panel");
    }

    [Fact]
    public void The_menu_xaml_uses_the_same_numbers()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml"));
        int side = MenuLayout.LeftPanelSidePadding, gutter = MenuLayout.PinnedScrollGutter;

        Assert.Contains($"<ColumnDefinition Width=\"{MenuLayout.RightPaneWidth}\" />", xaml);
        Assert.Contains($"<Grid Padding=\"{side},{TopPadding},{side},{BottomPadding}\"", xaml);
        var roomy = MenuLayout.FitRail(MenuLayout.MenuHeight, 0, clock: false);
        Assert.Contains($"<Grid x:Name=\"Rail\" Padding=\"12,{roomy.Top},12,{roomy.Bottom}\" SizeChanged=\"Rail_SizeChanged\">", xaml);
        Assert.Contains($"<StackPanel x:Name=\"AccountPanel\" Spacing=\"{roomy.PictureGap}\" Margin=\"0,0,0,{roomy.NameGap}\">", xaml);
        Assert.Contains($"<Setter Property=\"Margin\" Value=\"12,{roomy.DividerGap}\" />", xaml);
        Assert.Matches($"x:Name=\"PinnedScroller\" Margin=\"0,0,-{gutter},0\" Padding=\"0,0,{gutter},0\"", xaml);
        Assert.Matches($"MaximumRowsOrColumns=\"{MenuLayout.PinnedColumns}\" ItemWidth=\"\\d+\" ItemHeight=\"{MenuLayout.PinnedCellHeight}\"", xaml);
        Assert.Matches($"<Setter Property=\"Margin\" Value=\"{ItemMargin},0\" />", xaml);
        Assert.Matches(new Regex($"x:Name=\"SearchBox\"[^>]*Height=\"{SearchBox}\""), xaml);
        Assert.Contains($"<StackPanel Spacing=\"{IconToName}\" Padding=\"0,{ItemTopPadding},0,0\"", xaml);
        Assert.Contains($"<Grid Width=\"{IconTile}\" Height=\"{IconTile}\" HorizontalAlignment=\"Center\">", xaml);
        Assert.Contains($"FontSize=\"12\" HorizontalAlignment=\"Center\" LineHeight=\"{NameLineHeight}\"", xaml);
        Assert.Contains($"MaxLines=\"{NameMaxLines}\"", xaml);
    }

    private static string SourceDir([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
