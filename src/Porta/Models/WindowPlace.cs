namespace Porta.Models;

/// <summary>Where the settings window was: its corner in screen pixels, its size at 100% scaling, so it keeps its size on any screen.</summary>
public sealed record WindowPlace(int X, int Y, int Width, int Height, bool Maximized = false)
{
    public const int DefaultWidth = 780, DefaultHeight = 620, MinWidth = 560, MinHeight = 420;
    private const int Grip = 120, Top = 48; // how much of the title bar must be on the screen, to be able to drag it

    /// <summary>
    /// The window's place in pixels. The middle of the screen, when it has none yet or its screen is gone or smaller now;
    /// never larger than the screen.
    /// </summary>
    /// <param name="area">The part of the screen without the taskbar: the one the window was on, or else the one in use.</param>
    public static (int X, int Y, int Width, int Height) Fit(WindowPlace? saved, (int X, int Y, int Width, int Height) area, double scale)
    {
        int width = Math.Min((int)Math.Round(Math.Max(saved?.Width ?? DefaultWidth, MinWidth) * scale), area.Width);
        int height = Math.Min((int)Math.Round(Math.Max(saved?.Height ?? DefaultHeight, MinHeight) * scale), area.Height);
        if (saved is not null && Reachable(saved.X, saved.Y, width, area, scale)) return (saved.X, saved.Y, width, height);
        return (area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    private static bool Reachable(int x, int y, int width, (int X, int Y, int Width, int Height) area, double scale)
    {
        int across = Math.Min(x + width, area.X + area.Width) - Math.Max(x, area.X);
        return across >= Grip * scale && y >= area.Y - 8 * scale && y + Top * scale <= area.Y + area.Height;
    }
}
