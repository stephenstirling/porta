using System.Collections.Concurrent;

namespace Porta.Services;

/// <summary>
/// Whether a recent file is still there, without ever waiting for a network drive: a sleeping one can take seconds to
/// answer, and the menu asks while it opens. For files on network drives it gives the last known answer and asks again in
/// the background, so a deleted one disappears at the next opening. Until the first answer it counts as a file.
/// </summary>
public sealed class FileChecks(Func<string, bool> onNetwork, Func<string, bool?> look)
{
    public static FileChecks Current { get; } = new(OnNetworkDrive, Look);

    private readonly ConcurrentDictionary<string, bool?> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _waiting = new(StringComparer.OrdinalIgnoreCase);
    private bool _asking;

    /// <summary>True for a folder, false for a file, null when it no longer exists.</summary>
    public bool? KindOf(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return false; // a server's own address is never asked
        if (!onNetwork(path)) return look(path);
        lock (_waiting)
        {
            _waiting.Add(path);
            if (!_asking)
            {
                _asking = true;
                _ = Task.Factory.StartNew(Ask, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
        }
        return _known.TryGetValue(path, out var kind) ? kind : false;
    }

    private void Ask()
    {
        while (true)
        {
            string path;
            lock (_waiting)
            {
                if (_waiting.Count == 0) { _asking = false; return; }
                path = _waiting.First();
                _waiting.Remove(path);
            }
            if (_known.Count > 1000) _known.Clear();
            _known[path] = look(path);
        }
    }

    private static bool? Look(string path) => File.Exists(path) ? false : Directory.Exists(path) ? true : null;

    private static bool OnNetworkDrive(string path)
    {
        try { return Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network; }
        catch (Exception ex) when (ex is ArgumentException or IOException) { return false; }
    }
}
