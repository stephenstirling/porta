namespace Porta.Models;

/// <summary>
/// The menu's size and the pinned grid's cells, in device-independent pixels. MenuWindow.xaml uses the same numbers
/// (right column width, left panel padding, cell height); MenuLayoutTests checks they still match.
/// </summary>
public static class MenuLayout
{
    public const int MenuWidth = 700;      // left panel 420 + right panel 280
    public const int MenuHeight = 700;
    /// <summary>The account picture at the top of the right panel: a 94 px photo (or letter) inside a ring, 100 px across in all.</summary>
    public const int AvatarRing = 100;
    public const int AvatarPicture = 94;
    public const int RightPaneWidth = 280;
    public const int GapAboveTaskbar = 12;

    /// <summary>Space between the left panel's edges and its content (search box, grid, lists), left and right.</summary>
    public const int LeftPanelSidePadding = 18;

    /// <summary>The pinned grid reaches this far into the right padding, so its scroll bar sits there and not over the last column.</summary>
    public const int PinnedScrollGutter = 14;

    /// <summary>Icon sizes as drawn: pinned apps, app rows (All apps, search) and Recent, and file and folder rows in search.</summary>
    public const int PinnedIconSize = 34, RowIconSize = 24, PathRowIconSize = 28;

    public const int PinnedColumns = 3;
    public const int PinnedCellHeight = 92;   // icon tile and up to three lines of name

    /// <summary>Each column's width: the grid's width shared evenly, so the columns always fill it.</summary>
    public static double PinnedCellWidth(double gridWidth) => Math.Floor(Math.Max(0, gridWidth) / PinnedColumns);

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

    /// <summary>One Recent row (40 px item plus the list item's margins), and the fewest Recent rows ever shown.</summary>
    public const int RecentRowHeight = 44;
    public const int RecentMinRows = 3;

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
