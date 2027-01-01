using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Porta.Models;

namespace Porta.Services;

/// <summary>Recently opened files, from the same Recent folder Explorer's Quick access uses.</summary>
public static class RecentFiles
{
    /// <summary>The newest ones, without those removed or cleared in Porta and those in an excluded folder.</summary>
    public static List<RecentItem> Load(int count, IEnumerable<string> excludedFolders, RecentHidden hidden) =>
        Shown(excludedFolders, hidden)
            .Select(x => (x.Link, x.Target, Kind: KindOf(x.Target)))
            .Where(x => x.Kind is not null)
            .Take(count)
            .Select(x => Item(x.Link, x.Target, x.Kind == true))
            .ToList();

    /// <summary>How many of the newest shortcuts are looked through for pictures.</summary>
    private const int PictureScan = 150;

    /// <summary>
    /// The same items for the picture grid: tiles for the pictures and videos, and up to <paramref name="files"/> other files.
    /// Once the list is full, looking further back for pictures stops after <paramref name="budgetMs"/> until
    /// <see cref="Warm"/> has read the shortcuts, so opening the menu never waits for that.
    /// </summary>
    public static (List<RecentItem> Tiles, List<RecentItem> Files) LoadWithPictures(int files, IEnumerable<string> excludedFolders, RecentHidden hidden, int budgetMs = 20)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var pictures = new List<RecentItem>();
        var others = new List<RecentItem>();
        int seen = 0;
        foreach (var (link, target) in Shown(excludedFolders, hidden))
        {
            bool full = others.Count >= files;
            if (full && (++seen > PictureScan || (!_warmed && watch.ElapsedMilliseconds > budgetMs))) break;
            var item = Item(link, target, isFolder: false);
            if (RecentPictures.Belongs(item))
            {
                if (KindOf(target) == false) pictures.Add(item);
            }
            else if (!full && KindOf(target) is { } folder) others.Add(folder ? Item(link, target, true) : item);
        }
        PictureLooks.Learn(RecentPictures.Together(pictures).Take(2 * RecentPictures.MaxTiles));
        return (RecentPictures.Tiles(pictures, PictureLooks.Alike), others);
    }

    /// <summary>Reads the newest shortcuts in the background, so the first opening of the menu finds them read.</summary>
    public static Task Warm() => Sta.Run(() =>
    {
        foreach (var link in Links().Take(PictureScan))
            if (KnownTarget(link) is { } target) KindOf(target);
        return _warmed = true;
    });

    /// <summary>The shortcuts are read, so the same pictures are found each time, however busy the PC is.</summary>
    private static volatile bool _warmed;

    /// <summary>Windows' Recent folder; a test uses one of its own.</summary>
    public static string Folder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.Recent);

    private static IEnumerable<FileInfo> Links()
    {
        if (!Directory.Exists(Folder)) return [];
        return new DirectoryInfo(Folder).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc);
    }

    /// <summary>Newest first, read one by one as they are asked for. Whether the target still exists isn't checked yet.</summary>
    private static IEnumerable<(FileInfo Link, string Target)> Shown(IEnumerable<string> excludedFolders, RecentHidden hidden)
    {
        var excluded = excludedFolders.Select(RecentItems.NormalizeFolder).OfType<string>().ToList();
        var cleared = hidden.ClearedUtc;
        return Links()
            .TakeWhile(f => f.LastWriteTimeUtc > cleared) // the shortcuts of a cleared list aren't read
            .Select(f => (Link: f, Target: KnownTarget(f)))
            .Where(x => x.Target is not null && !hidden.Hides(x.Target, x.Link.LastWriteTimeUtc) && !RecentItems.IsExcluded(x.Target, excluded))
            .Select(x => (x.Link, x.Target!));
    }

    private static RecentItem Item(FileInfo link, string target, bool isFolder) => new()
    {
        Name = Path.GetFileNameWithoutExtension(link.Name),
        LinkPath = link.FullName,
        TargetPath = target,
        IsFolder = isFolder,
        OpenedAt = link.LastWriteTime,
        When = Ago(link.LastWriteTime),
    };

    /// <summary>
    /// Skips app and web links that Windows also drops in Recent (ms-gamingoverlay, ms-screenclip,
    /// .url files, other protocol shortcuts). Returns the file or folder the shortcut opens, or null to skip it.
    /// </summary>
    private static string? FileOrFolder(FileInfo link)
    {
        var name = Path.GetFileNameWithoutExtension(link.Name);
        if (name.StartsWith("ms-", StringComparison.OrdinalIgnoreCase)) return null;
        if (name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return null;

        var target = TargetPath(link.FullName);
        if (string.IsNullOrEmpty(target)) return null; // protocol shortcuts have no file path
        return target.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ? null : target;
    }

    /// <summary>True for a folder, false for a file, null when it no longer exists. Never waits for a network drive.</summary>
    private static bool? KindOf(string target) => FileChecks.Current.KindOf(target);

    private static readonly Dictionary<string, (DateTime Written, string? Target)> Targets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Remembered until the shortcut changes, so passing over many items stays quick. Any STA thread.</summary>
    private static string? KnownTarget(FileInfo link)
    {
        lock (Targets)
            if (Targets.TryGetValue(link.FullName, out var known) && known.Written == link.LastWriteTimeUtc) return known.Target;
        var target = FileOrFolder(link);
        lock (Targets) Targets[link.FullName] = (link.LastWriteTimeUtc, target);
        return target;
    }

    public static string? TargetPath(string linkPath)
    {
        try
        {
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(linkPath, 0);
            var sb = new StringBuilder(1024);
            link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
            Marshal.ReleaseComObject(link);
            return sb.ToString();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or ArgumentException) // a shortcut Windows can't load is passed over
        {
            return null;
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    // Only GetPath is called; it's the first method, so the rest of the interface can be left out.
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, uint flags);
    }

    private static string Ago(DateTime time)
    {
        var span = DateTime.Now - time;
        if (span.TotalMinutes < 1) return "Just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (time.Date == DateTime.Today) return $"{(int)span.TotalHours}h ago";
        if (time.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
        if (span.TotalDays < 7) return time.ToString("dddd");
        return time.ToString("d MMM");
    }
}
