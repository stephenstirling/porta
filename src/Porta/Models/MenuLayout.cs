namespace Porta.Models;

/// <summary>
/// The menu's size and the pinned grid's cells, in device-independent pixels. MenuWindow.xaml uses the same numbers
/// (right column width, left panel padding, cell height); MenuLayoutTests checks they still match.
/// </summary>
public static class MenuLayout
{
    public const int MenuWidth = 700;      // left panel 420 + right panel 280
    public const int MenuHeight = 700;
    /// <summary>The account picture at the top of the right panel: an 80 px photo (or letter) inside a ring, 86 px across in all.</summary>
    public const int AvatarRing = 86;
    public const int AvatarPicture = 80;
    public const int RightPaneWidth = 280;
    public const int GapAboveTaskbar = 12;

    /// <summary>
    /// The right panel's sizes that give way when it holds a lot: padding above the picture, the gaps under the picture and
    /// under the name, the space on each side of a divider, padding under the bottom row, and the picture's ring.
    /// </summary>
    public readonly record struct RailFit(double Top, double PictureGap, double NameGap, double DividerGap, double Bottom, double Ring)
    {
        /// <summary>The photo, with 3 px of ring around it.</summary>
        public double Picture => Ring - (AvatarRing - AvatarPicture);
        public double Total => Top + Ring + PictureGap + NameGap + 2 * (2 * DividerGap + 1) + Bottom;
    }

    /// <summary>The name's line, the row of buttons at the bottom with the space above it, and the clock card.</summary>
    public const double RailName = 30, RailBottomRow = 6 + 40, RailClock = 46;

    private const double RailSpare = 12, SmallestRing = 48;

    /// <summary>
    /// Fits the right panel to its height without a scroll bar: roomy when that leaves something spare, otherwise with the
    /// gaps drawn in, and only on a short screen with a smaller picture too. The rows and the text never change.
    /// </summary>
    /// <param name="rows">The height of all the rows together.</param>
    /// <param name="textScale">Windows' text size setting; 1 is normal.</param>
    public static RailFit FitRail(double panel, double rows, bool clock, double textScale = 1)
    {
        double free = panel - rows - RailBottomRow - (RailName + (clock ? RailClock : 0)) * textScale;
        var roomy = new RailFit(Top: 18, PictureGap: 6, NameGap: 10, DividerGap: 4, Bottom: 14, AvatarRing);
        if (roomy.Total + RailSpare <= free) return roomy;
        var snug = new RailFit(Top: 10, PictureGap: 3, NameGap: 5, DividerGap: 2, Bottom: 8, AvatarRing);
        double over = snug.Total - free;
        return over <= 0 ? snug : snug with { Ring = Math.Max(SmallestRing, Math.Floor(AvatarRing - over)) };
    }

    /// <summary>Space between the left panel's edges and its content (search box, grid, lists), left and right.</summary>
    public const int LeftPanelSidePadding = 18;

    /// <summary>The pinned grid reaches this far into the right padding, so its scroll bar sits there and not over the last column.</summary>
    public const int PinnedScrollGutter = 14;

    /// <summary>Icon sizes as drawn: pinned apps, app rows (All apps, search), and Recent and the file and folder rows in search.</summary>
    public const int PinnedIconSize = 40, RowIconSize = 24, PathRowIconSize = 28, RecentIconSize = 28;

    public const int PinnedColumns = 4;
    public const int PinnedCellHeight = 84;   // icon tile and up to three lines of name

    /// <summary>Each column's width: the grid's width shared evenly, in whole pixels of the screen so that rounding never pushes the last column down.</summary>
    public static double PinnedCellWidth(double gridWidth, double scale = 1) => Math.Floor(Math.Max(0, gridWidth) * scale / PinnedColumns + 0.001) / scale;

    public static int PinnedRows(int pins) => (Math.Max(0, pins) + PinnedColumns - 1) / PinnedColumns;

    /// <summary>A named group's heading: a 28 px row with 6 px above it and 2 below.</summary>
    public const int GroupHeaderHeight = 36;

    /// <summary>The strip an empty named group keeps, to drop apps into.</summary>
    public const int EmptyGroupHeight = 44;

    /// <summary>The height Pinned needs for its groups: each heading, and each group's rows of tiles.</summary>
    public static double PinnedContentHeight(IEnumerable<(bool Named, int Tiles)> sections) =>
        sections.Sum(s => (s.Named ? GroupHeaderHeight : 0) +
                          Math.Max(PinnedRows(s.Tiles) * PinnedCellHeight, s.Named && s.Tiles == 0 ? EmptyGroupHeight : 0));

    /// <summary>
    /// Whether the pinned area needs its scroll bar: only when the pins are taller than the space they get. A part of a
    /// pixel left over from rounding doesn't count.
    /// </summary>
    public static bool PinnedNeedsScroll(double content, double gridHeight) => content - gridHeight > 0.5;

    /// <summary>One Recent row, and the fewest Recent rows ever shown.</summary>
    public const int RecentRowHeight = 40;
    public const int RecentMinRows = 3;

    /// <summary>The "Recent apps" row: its height with the space under it, one icon's cell, the icon, and the least its label takes.</summary>
    public const int RecentAppsHeight = 32, UnderRecentApps = 8, RecentAppCell = 40, RecentAppIconSize = 28, RecentAppsLabelWidth = 88;
    public const int RecentAppsMost = 7;

    /// <summary>How many icons fit beside the label, so that the row never scrolls or cuts one off.</summary>
    public static int RecentAppsThatFit(double panel, double label) =>
        Math.Clamp((int)((panel - Math.Max(label, RecentAppsLabelWidth)) / RecentAppCell + 0.001), 0, RecentAppsMost);

    /// <summary>A tile in Recent's picture grid, the space between tiles, and the space under the grid.</summary>
    public const int TileHeight = 68, TileGapX = 8, TileGapY = 6, UnderTiles = 8;
    /// <summary>
    /// The width of a tile with the gap after it, so that four always fit whatever width the panel really has. Windows keeps an
    /// invisible frame around the menu, so there is less than <see cref="MenuWidth"/> inside it. A whole number of the screen's pixels.
    /// </summary>
    /// <param name="panel">The panel's inner width; the gap after the last tile reaches past it.</param>
    public static double TileCellWidth(double panel, double scale) =>
        Math.Max(1, Math.Floor((panel + TileGapX) / RecentPictures.Columns * scale + 0.001)) / scale;

    /// <summary>The top of a session's tile, where the edges of the pictures behind it show.</summary>
    public const int SessionEdge = 5;

    /// <summary>The height of so many rows of tiles, with the space under them.</summary>
    public static double TilesHeight(int rows) => rows == 0 ? 0 : rows * TileHeight + (rows - 1) * TileGapY + UnderTiles;

    /// <summary>
    /// Shares Recent's space between rows of tiles and rows of the list: up to two rows of tiles, as many as leave
    /// room for three other files (or all of them, when there are fewer). Nothing scrolls. Without room for any tiles the
    /// pictures go in the list.
    /// </summary>
    public static (int TileRows, int ListRows) SplitRecent(double space, int tiles, int files)
    {
        int rows = Math.Min(RecentPictures.MaxRows, (tiles + RecentPictures.Columns - 1) / RecentPictures.Columns);
        while (rows > 0 && space - TilesHeight(rows) < Math.Min(files, RecentMinRows) * RecentRowHeight) rows--;
        return (rows, Math.Max(0, (int)((space - TilesHeight(rows)) / RecentRowHeight)));
    }

    /// <summary>
    /// Shares <paramref name="height"/> (the space for the pinned grid and the Recent list together) between them: the
    /// grid takes the rows its pins need, Recent fills the rest and shows that many items. Recent never drops below
    /// <see cref="RecentMinRows"/>; with many pins the grid stops there and scrolls. With Recent off the grid takes it all.
    /// </summary>
    public static (double GridHeight, int RecentRows) SplitPinnedAndRecent(double height, int pins, bool showRecent) =>
        SplitPinnedContentAndRecent(height, PinnedRows(pins) * PinnedCellHeight, showRecent);

    /// <summary>The same, for pinned content of a given height (groups, headings and folders; see <see cref="PinnedContentHeight"/>).</summary>
    public static (double GridHeight, int RecentRows) SplitPinnedContentAndRecent(double height, double content, bool showRecent)
    {
        height = Math.Max(0, height);
        if (!showRecent) return (height, 0);
        double gridMax = Math.Max(0, height - RecentMinRows * RecentRowHeight);
        double grid = Math.Min(content, gridMax);
        int recent = Math.Max(RecentMinRows, (int)((height - grid) / RecentRowHeight));
        return (grid, recent);
    }
}
