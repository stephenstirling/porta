namespace Porta.Services;

/// <summary>
/// A picture reduced to a few numbers, to tell whether two show the same shot: where it gets lighter from left to right on a
/// coarse grid, its average color and its shape.
/// </summary>
public readonly record struct PictureLook(ulong Shape, double Red, double Green, double Blue, double Ratio)
{
    private const int Across = 9, Down = 8;

    public static PictureLook Of(byte[] bgra, int width, int height)
    {
        var cells = new double[Across * Down];
        double red = 0, green = 0, blue = 0;
        for (int cy = 0; cy < Down; cy++)
            for (int cx = 0; cx < Across; cx++)
            {
                int left = cx * width / Across, right = Math.Max(left + 1, (cx + 1) * width / Across);
                int top = cy * height / Down, bottom = Math.Max(top + 1, (cy + 1) * height / Down);
                double r = 0, g = 0, b = 0;
                for (int y = top; y < bottom; y++)
                    for (int x = left; x < right; x++)
                    {
                        int at = (Math.Min(y, height - 1) * width + Math.Min(x, width - 1)) * 4;
                        (b, g, r) = (b + bgra[at], g + bgra[at + 1], r + bgra[at + 2]);
                    }
                int count = (bottom - top) * (right - left);
                cells[cy * Across + cx] = (0.299 * r + 0.587 * g + 0.114 * b) / count;
                (red, green, blue) = (red + r / count, green + g / count, blue + b / count);
            }
        ulong shape = 0;
        for (int cy = 0; cy < Down; cy++)
            for (int cx = 0; cx < Across - 1; cx++)
                shape = shape << 1 | (cells[cy * Across + cx + 1] - cells[cy * Across + cx] > 2 ? 1UL : 0); // 2: an even sky is not a pattern
        return new(shape, red / cells.Length, green / cells.Length, blue / cells.Length, (double)width / height);
    }

    /// <summary>How many of the 64 steps differ: 0 for the same picture, about 32 for two unrelated ones.</summary>
    public int Apart(PictureLook other) => System.Numerics.BitOperations.PopCount(Shape ^ other.Shape);

    public bool IsLike(PictureLook other) =>
        Apart(other) <= 12
        && Math.Abs(Red - other.Red) < 26 && Math.Abs(Green - other.Green) < 26 && Math.Abs(Blue - other.Blue) < 26
        && Math.Abs(Ratio / other.Ratio - 1) < 0.06;
}

/// <summary>
/// Compares pictures that were opened together, in the background and in memory only. What isn't known yet counts as not
/// alike, so the menu never waits; the answer is there the next time it opens.
/// </summary>
internal static class PictureLooks
{
    private static readonly Dictionary<string, (DateTime Written, PictureLook? Look)> Known = new(StringComparer.OrdinalIgnoreCase);

    public static bool Alike(Models.RecentItem a, Models.RecentItem b)
    {
        lock (Known)
            return Known.TryGetValue(a.TargetPath, out var x) && Known.TryGetValue(b.TargetPath, out var y)
                && x.Look is { } one && y.Look is { } other && one.IsLike(other);
    }

    /// <summary>Reads small versions of these pictures, unless they are known and haven't changed.</summary>
    public static Task Learn(IEnumerable<Models.RecentItem> pictures)
    {
        var paths = pictures.Select(p => p.TargetPath).ToList();
        return paths.Count == 0 ? Task.CompletedTask : Sta.Shell(() =>
        {
            paths.ForEach(Read);
            return true;
        });
    }

    private static void Read(string path)
    {
        try
        {
            var written = File.GetLastWriteTimeUtc(path);
            lock (Known) if (Known.TryGetValue(path, out var known) && known.Written == written) return;
            var small = ShellIcons.GetWholeThumbnail(path, 96);
            lock (Known)
            {
                if (Known.Count > 500) Known.Clear();
                Known[path] = (written, small is null ? null : PictureLook.Of(small.Bgra, small.Width, small.Height));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
    }
}
