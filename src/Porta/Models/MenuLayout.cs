namespace Porta.Models;

/// <summary>
/// The menu's size and the pinned grid's cells, in device-independent pixels. MenuWindow.xaml uses the same numbers
/// (right column width, left panel padding, cell height); MenuLayoutTests checks they still match.
/// </summary>
public static class MenuLayout
{
    public const int MenuWidth = 700;      // left panel 420 + right panel 280
    public const int MenuHeight = 700;
    public const int AvatarOverhang = 50;  // half the account picture's circle sticks out above the panel
    public const int RightPaneWidth = 280;
    public const int GapAboveTaskbar = 12;

    /// <summary>Space between the left panel's edges and its content (search box, grid, lists), left and right.</summary>
    public const int LeftPanelSidePadding = 18;

    /// <summary>The pinned grid reaches this far into the right padding, so its scroll bar sits there and not over the last column.</summary>
    public const int PinnedScrollGutter = 14;

    public const int PinnedColumns = 3;
    public const int PinnedCellHeight = 92;   // icon tile and up to three lines of name

    /// <summary>Each column's width: the grid's width shared evenly, so the columns always fill it.</summary>
    public static double PinnedCellWidth(double gridWidth) => Math.Floor(Math.Max(0, gridWidth) / PinnedColumns);

    public static int PinnedRows(int pins) => (Math.Max(0, pins) + PinnedColumns - 1) / PinnedColumns;
}
