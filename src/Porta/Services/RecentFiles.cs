using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Porta.Models;

namespace Porta.Services;

/// <summary>Recently opened files, from the same Recent folder Explorer's Quick access uses.</summary>
public static class RecentFiles
{
    /// <summary>The newest ones, without those removed or cleared in Porta and those in an excluded folder.</summary>
    public static List<RecentItem> Load(int count, IEnumerable<string> excludedFolders, RecentHidden hidden)
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (!Directory.Exists(folder)) return [];

        var excluded = excludedFolders.Select(RecentItems.NormalizeFolder).OfType<string>().ToList();
        return Directory.EnumerateFiles(folder, "*.lnk")
            .Select(path => new FileInfo(path))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => (Link: f, Target: RealFileOrFolder(f)))
            .Where(x => x.Target is not null && !hidden.Hides(x.Target, x.Link.LastWriteTimeUtc) && !RecentItems.IsExcluded(x.Target, excluded))
            .Take(count)
            .Select(x => new RecentItem
            {
                Name = Path.GetFileNameWithoutExtension(x.Link.Name),
                LinkPath = x.Link.FullName,
                TargetPath = x.Target,
                When = Ago(x.Link.LastWriteTime),
            })
            .ToList();
    }

    /// <summary>
    /// Skips app and web links that Windows also drops in Recent (ms-gamingoverlay, ms-screenclip,
    /// .url files, other protocol shortcuts): only shortcuts to files and folders that exist are kept. Returns the
    /// file or folder the shortcut opens, or null to skip it.
    /// </summary>
    private static string? RealFileOrFolder(FileInfo link)
    {
        var name = Path.GetFileNameWithoutExtension(link.Name);
        if (name.StartsWith("ms-", StringComparison.OrdinalIgnoreCase)) return null;
        if (name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return null;

        var target = TargetPath(link.FullName);
        if (string.IsNullOrEmpty(target)) return null; // protocol shortcuts have no file path
        if (target.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return null;
        if (target.StartsWith(@"\\")) return target;   // network: don't wait on a NAS that's asleep
        return File.Exists(target) || Directory.Exists(target) ? target : null;
    }

    internal static string? TargetPath(string linkPath)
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
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or FileNotFoundException)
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
