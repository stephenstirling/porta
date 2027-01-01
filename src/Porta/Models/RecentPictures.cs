namespace Porta.Models;

/// <summary>The picture grid in Recent: which files belong in it, which pictures share a tile, and how the arrow keys move.</summary>
public static class RecentPictures
{
    public const int Columns = 4, MaxRows = 2, MaxTiles = Columns * MaxRows;

    /// <summary>Three or more pictures from one folder, each opened within five minutes of the one before, share a tile.
    /// Fewer, or from several folders, do when they were opened together and look alike.</summary>
    public const int SessionSize = 3;
    public static readonly TimeSpan SessionGap = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".dng", ".cr2", ".cr3", ".nef", ".arw" };
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".m4v", ".mov", ".mkv", ".avi", ".wmv", ".webm", ".mpg", ".mpeg", ".3gp" };

    public static bool IsVideo(string path) => Videos.Contains(Path.GetExtension(path));

    /// <summary>A picture or video on this PC. Those on network places stay in the list, as they get no preview.</summary>
    public static bool Belongs(RecentItem item) =>
        !item.IsFolder && !item.TargetPath.StartsWith(@"\\", StringComparison.Ordinal)
        && (Pictures.Contains(Path.GetExtension(item.TargetPath)) || IsVideo(item.TargetPath));

    /// <summary>The tiles for these pictures, newest first: one for each, or one for a whole session.</summary>
    /// <param name="alike">Whether two pictures are known to look the same; without it, only whole sessions share a tile.</param>
    public static List<RecentItem> Tiles(IEnumerable<RecentItem> newestFirst, Func<RecentItem, RecentItem, bool>? alike = null)
    {
        var sessions = Sessions(newestFirst);
        var groups = new List<List<RecentItem>>();
        foreach (var item in Singles(sessions))
        {
            var same = alike is null ? null : groups.Find(g => g[^1].OpenedAt - item.OpenedAt <= SessionGap && alike(g[0], item));
            if (same is not null) same.Add(item);
            else groups.Add([item]);
        }
        return sessions.Where(s => s.Count >= SessionSize).Concat(groups).Select(g => g.Count > 1 ? g[0].AsSession(g) : g[0]).OrderByDescending(t => t.OpenedAt).ToList();
    }

    /// <summary>Pictures not in a session, opened within five minutes of another: the ones worth comparing.</summary>
    public static List<RecentItem> Together(IEnumerable<RecentItem> newestFirst)
    {
        var singles = Singles(Sessions(newestFirst));
        return singles.Where((x, i) => (i > 0 && singles[i - 1].OpenedAt - x.OpenedAt <= SessionGap)
                                       || (i + 1 < singles.Count && x.OpenedAt - singles[i + 1].OpenedAt <= SessionGap)).ToList();
    }

    private static List<RecentItem> Singles(List<List<RecentItem>> sessions) =>
        sessions.Where(s => s.Count < SessionSize).SelectMany(s => s).OrderByDescending(x => x.OpenedAt).ToList();

    private static List<List<RecentItem>> Sessions(IEnumerable<RecentItem> newestFirst)
    {
        var sessions = new List<List<RecentItem>>();
        var latest = new Dictionary<string, List<RecentItem>>(StringComparer.OrdinalIgnoreCase); // by folder
        foreach (var item in newestFirst)
        {
            if (latest.TryGetValue(item.Folder, out var session) && session[^1].OpenedAt - item.OpenedAt <= SessionGap)
            {
                session.Add(item);
                continue;
            }
            latest[item.Folder] = session = [item];
            sessions.Add(session);
        }
        return sessions;
    }

    public enum Arrow { Left, Right, Up, Down }

    /// <summary>
    /// Where an arrow key goes from <paramref name="at"/>, counting the tiles first and then the list below them.
    /// Down from the last row of tiles goes into the list, and Up from the top of the list comes back.
    /// </summary>
    public static int Step(int at, int tiles, int total, Arrow arrow)
    {
        int row = at / Columns, lastRow = (tiles - 1) / Columns;
        if (at < tiles)
            return arrow switch
            {
                Arrow.Left => Math.Max(0, at - 1),
                Arrow.Right => Math.Min(tiles - 1, at + 1),
                Arrow.Up => at >= Columns ? at - Columns : at,
                _ => row < lastRow ? Math.Min(at + Columns, tiles - 1) : tiles < total ? tiles : at,
            };
        return arrow switch
        {
            Arrow.Up when at == tiles && tiles > 0 => lastRow * Columns,
            Arrow.Up => Math.Max(0, at - 1),
            Arrow.Down => Math.Min(total - 1, at + 1),
            _ => at,
        };
    }

    /// <summary>
    /// The part of a picture that fills a tile: the middle of a wide one, and the upper part of a tall one, where heads usually are.
    /// </summary>
    public static (int X, int Y, int Width, int Height) Crop(int width, int height, int tileWidth, int tileHeight)
    {
        double scale = Math.Min((double)width / tileWidth, (double)height / tileHeight);
        int w = Math.Clamp((int)Math.Round(tileWidth * scale), 1, width), h = Math.Clamp((int)Math.Round(tileHeight * scale), 1, height);
        return ((width - w) / 2, (int)Math.Round((height - h) * (height > width ? 0.12 : 0.5)), w, h);
    }
}
