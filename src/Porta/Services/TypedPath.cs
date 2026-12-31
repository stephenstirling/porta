using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Porta.Services;

/// <summary>What a typed path turned out to be.</summary>
public enum PathState
{
    Found,
    Missing,
    /// <summary>On another computer: not looked at until Enter is pressed.</summary>
    Network,
    /// <summary>Windows doesn't let Porta look.</summary>
    Denied,
    /// <summary>A Windows folder without a place on a drive, such as shell:AppsFolder.</summary>
    WindowsFolder,
    /// <summary>Not a file or folder: a device, or a variable that isn't one.</summary>
    NotAPath,
}

/// <summary>One name in a folder. Link: it points somewhere else, so its icon isn't read.</summary>
public sealed record PathName(string Name, string FullPath, bool IsFolder, bool IsLink = false);

/// <summary>
/// The answer for a typed path. Rows: what is inside a folder, or the names that start with what was typed last.
/// Count: how many there are in all. Completions: the whole typed text for each press of Tab.
/// </summary>
public sealed record PathAnswer(PathState State, string FullPath, bool IsFolder = false, string? Nearest = null,
    IReadOnlyList<PathName>? Inside = null, int Count = 0, bool MayList = true, IReadOnlyList<string>? Completions = null)
{
    public IReadOnlyList<PathName> Rows => Inside ?? [];
    public IReadOnlyList<string> Tabs => Completions ?? [];
}

/// <summary>What <see cref="TypedPath"/> asks the PC, apart so that tests can see that nothing else is asked.</summary>
public class PathDisk
{
    /// <summary>Whether a drive letter stands for another computer. Windows knows without contacting it.</summary>
    public virtual bool IsNetworkDrive(string root) => new DriveInfo(root).DriveType == DriveType.Network;

    /// <summary>Null when there is nothing there.</summary>
    public virtual FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException) { return null; }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 21 or 123 or 161) { return null; } // an empty drive, or not a possible name
    }

    /// <summary>Where a link points, read from the link itself; null when it isn't one.</summary>
    public virtual string? LinkTarget(string path, bool folder) =>
        folder ? new DirectoryInfo(path).LinkTarget : new FileInfo(path).LinkTarget;

    public virtual IEnumerable<(string Name, FileAttributes Attributes)> List(string folder) =>
        new FileSystemEnumerable<(string, FileAttributes)>(folder, (ref FileSystemEntry e) => (e.FileName.ToString(), e.Attributes),
            new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });

    /// <summary>The names that work after "shell:", each with its folder, or null when it has no place on a drive.</summary>
    public virtual IReadOnlyDictionary<string, string?> ShellNames => WindowsNames.Value;

    private static readonly Lazy<Dictionary<string, string?>> WindowsNames = new(() =>
    {
        var names = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        using var list = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FolderDescriptions");
        foreach (var id in list?.GetSubKeyNames() ?? [])
        {
            using var key = list!.OpenSubKey(id);
            if (key?.GetValue("Name") is not string { Length: > 0 } name || !Guid.TryParse(id, out var guid)) continue;
            string? path = null;
            if (SHGetKnownFolderPath(guid, 0x4000 /* don't check that it is there */, 0, out nint text) == 0) path = Marshal.PtrToStringUni(text);
            Marshal.FreeCoTaskMem(text);
            names[name] = path is { Length: > 2 } ? path : null;
        }
        return names;
    });

    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint user, out nint path);
}

/// <summary>
/// A path as typed in search: what it stands for, whether it is there, what is inside, and how Tab completes it.
/// Nothing here goes to another computer, and nothing is written to the log. <see cref="Look"/> can take long on a
/// slow drive, so the menu asks through <see cref="PathLookup"/>.
/// </summary>
public sealed class TypedPath
{
    public const int MaxRows = 50;
    private const int MaxNames = 20_000; // enough to say how many there are without reading a giant folder to its end

    private static readonly HashSet<string> ProgramTypes = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".com", ".bat", ".cmd", ".msi", ".msp", ".scr", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".cpl", ".msc", ".pif", ".reg", ".appref-ms" };

    /// <summary>Whether opening it runs something. (A .ps1 isn't here: Windows opens those in an editor.)</summary>
    public static bool IsProgram(string path) => ProgramTypes.Contains(Path.GetExtension(path));

    private readonly PathDisk _disk;
    private readonly string _quote, _body;

    public TypedPath(string text, PathDisk? disk = null)
    {
        _disk = disk ?? new PathDisk();
        var typed = SearchText.Clean(text);
        _quote = typed.StartsWith('"') ? "\"" : "";
        _body = SearchText.Unquote(typed) ?? typed;
        Full = Expand(_body);
    }

    /// <summary>The path in full, or null when it needs Windows' own names (shell:) or isn't a path.</summary>
    public string? Full { get; private set; }

    /// <summary>The drive or computer it is on, so that a slow one only holds up itself.</summary>
    public string Root => Full is null ? "" : RootOf(Full).ToUpperInvariant();

    public static bool IsNetwork(string path) => path.StartsWith(@"\\", StringComparison.Ordinal);

    // ---------- From what was typed to a full path (reads no drive) ----------

    private static string? Expand(string body)
    {
        var path = body;
        if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return null;
        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            path = Uri.UnescapeDataString(path[5..]).Replace('/', '\\');
            path = path.TrimStart('\\') is var rest && rest.Length > 1 && rest[1] == ':' ? rest : @"\\" + rest;
        }
        if (path == "~" || path.StartsWith(@"~\", StringComparison.Ordinal) || path.StartsWith("~/", StringComparison.Ordinal))
            path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..];
        else if (path.Contains('%')) path = Environment.ExpandEnvironmentVariables(path);
        return Normalize(path);
    }

    /// <summary>
    /// "." and ".." worked out and one backslash between names. Path.GetFullPath isn't used because it asks the drive
    /// about names with "~" in them, also on another computer. Null when it doesn't start at a drive or computer.
    /// </summary>
    public static string? Normalize(string path)
    {
        path = path.Replace('/', '\\');
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path[8..];
        else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
        if (path.StartsWith(@"\\.\", StringComparison.Ordinal)) return null; // a device

        if (path.Any(c => c < ' ' || "\"<>|*?".Contains(c))) return null; // never in a name
        bool network = IsNetwork(path);
        if (!network && !(path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path.Length == 2 || path[2] == '\\'))) return null;
        var names = path.Split('\\', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (network && names.Count == 0) return null;
        int fixedNames = network ? Math.Min(2, names.Count) : 1; // the drive, or the computer and its share
        for (int i = fixedNames; i < names.Count;)
        {
            if (names[i] == ".") names.RemoveAt(i);
            else if (names[i] == "..") { names.RemoveAt(i); if (i > fixedNames) names.RemoveAt(--i); }
            else i++;
        }
        var joined = string.Join('\\', names);
        return network ? @"\\" + joined : names.Count == 1 ? joined + "\\" : joined;
    }

    private static string RootOf(string full) => IsNetwork(full) ? @"\\" + full[2..].Split('\\')[0] : full[..3];

    /// <summary>The folder a path is in; null for a drive, a computer or a share.</summary>
    public static string? FolderOf(string full)
    {
        int at = full.TrimEnd('\\').LastIndexOf('\\');
        if (IsNetwork(full)) return full.Count(c => c == '\\') > 3 ? full[..at] : null;
        return at < 0 ? null : at == 2 ? full[..3] : full[..at];
    }

    private static string Join(string folder, string name) => folder.EndsWith('\\') ? folder + name : folder + "\\" + name;

    // ---------- Looking (on a thread of its own) ----------

    /// <summary>Looks on this PC only. <paramref name="stop"/>: something newer was typed.</summary>
    public PathAnswer Look(Func<bool>? stop = null)
    {
        try
        {
            if (_body.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && ShellAnswer() is { } answer) return answer;
            if (Full is null) return new(PathState.NotAPath, _body, Completions: Variables());
            // A folder can really be called "100%TEMP%", as File Explorer may say: the text as it stands comes first.
            if (_body.Contains('%') && !_body.StartsWith('%') && Normalize(_body) is { } asTyped && asTyped != Full && !OnNetwork(asTyped, 0) && Exists(asTyped)) Full = asTyped;
            return Look(Full, stop ?? (() => false));
        }
        catch (UnauthorizedAccessException) { return new(PathState.Denied, Full ?? _body); }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return new(PathState.Missing, Full ?? _body); }
    }

    /// <summary>After Enter: a place on another computer may now be asked. The nearest folder is looked for there too.</summary>
    public PathAnswer LookOnNetwork()
    {
        for (string? at = Full; at is not null; at = FolderOf(at))
        {
            try
            {
                // A computer by itself has no attributes to read: File Explorer shows its shares.
                if (IsNetwork(at) && !at[2..].Contains('\\')) return new(at == Full ? PathState.Found : PathState.Missing, Full!, true, at == Full ? null : at);
                if (_disk.Attributes(at) is not { } found) continue;
                bool folder = found.HasFlag(FileAttributes.Directory);
                if (at == Full) return new(PathState.Found, at, folder);
                if (folder) return new(PathState.Missing, Full!, Nearest: at);
            }
            catch (UnauthorizedAccessException) { return new(PathState.Denied, Full!); }
            catch (IOException) { return new(PathState.Missing, Full!); } // the computer doesn't answer: don't wait for it again
        }
        return new(PathState.Missing, Full ?? _body);
    }

    private bool Exists(string path)
    {
        try { return _disk.Attributes(path) is not null; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private PathAnswer Look(string full, Func<bool> stop)
    {
        if (OnNetwork(full, 0)) return new(PathState.Network, full);

        // From the drive down, so that the last folder that exists is known.
        string at = full[..3];
        string? nearest = null;
        if (_disk.Attributes(at) is null) return new(PathState.Missing, full);
        var names = full[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var kind = FileAttributes.Directory;
        for (int i = 0; i < names.Length; i++)
        {
            nearest = at;
            at = Join(at, names[i]);
            var found = kind.HasFlag(FileAttributes.Directory) ? _disk.Attributes(at) : null;
            if (found is null)
            {
                bool last = i == names.Length - 1 && !EndsWithSlash;
                var similar = last ? Names(nearest, names[i], stop, out _) : [];
                return new(PathState.Missing, full, false, nearest, similar.Take(MaxRows).ToList(), similar.Count, true, Tab(similar));
            }
            kind = found.Value;
            if (!kind.HasFlag(FileAttributes.Directory) && i < names.Length - 1)
                return new(PathState.Missing, full, false, nearest); // a file, with more behind it
        }

        // Tab after a whole name goes to other names that start the same, or into the folder.
        IReadOnlyList<string> tabs = [];
        bool folder = kind.HasFlag(FileAttributes.Directory);
        if (!EndsWithSlash && nearest is not null)
        {
            tabs = Tab(Names(nearest, names[^1], stop, out _));
            if (folder && tabs.Count < 2) tabs = [_quote + _body + "\\"];
        }
        else if (!EndsWithSlash) tabs = [_quote + _body + "\\"]; // "C:"
        if (!folder) return new(PathState.Found, full, Completions: tabs);
        var inside = Names(full, "", stop, out bool mayList);
        return new(PathState.Found, full, true, null, inside.Take(MaxRows).ToList(), inside.Count, mayList, EndsWithSlash ? Tab(inside) : tabs);
    }

    private bool EndsWithSlash => _body.EndsWith('\\') || _body.EndsWith('/');

    /// <summary>
    /// Whether a path is on another computer, also through a mapped drive or a link on the way. Only drives of this PC
    /// are read for it, and of a link only where it points.
    /// </summary>
    private bool OnNetwork(string full, int depth)
    {
        if (IsNetwork(full) || depth > 8 || _disk.IsNetworkDrive(full[..3])) return true;
        string at = full[..3];
        foreach (var name in full[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            at = Join(at, name);
            if (_disk.Attributes(at) is not { } found) return false;
            if (!found.HasFlag(FileAttributes.ReparsePoint) || _disk.LinkTarget(at, found.HasFlag(FileAttributes.Directory)) is not { } target) continue;
            if (Normalize(target) is not { } to) continue; // beside the link, or a volume: this PC
            if (OnNetwork(to, depth + 1)) return true;
        }
        return false;
    }

    /// <summary>Names in a folder that start with <paramref name="start"/>, folders first. Hidden ones only once their start is typed.</summary>
    private List<PathName> Names(string folder, string start, Func<bool> stop, out bool mayList)
    {
        var names = new List<PathName>();
        mayList = true;
        try
        {
            foreach (var (name, attributes) in _disk.List(folder))
            {
                if (stop() || names.Count == MaxNames) break;
                if (start.Length == 0 ? (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 : !name.StartsWith(start, StringComparison.OrdinalIgnoreCase)) continue;
                names.Add(new(name, Join(folder, name), attributes.HasFlag(FileAttributes.Directory), (attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { mayList = names.Count > 0; }
        names.Sort((a, b) => a.IsFolder != b.IsFolder ? (a.IsFolder ? -1 : 1)
            : CultureInfo.CurrentCulture.CompareInfo.Compare(a.Name, b.Name, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering));
        return names;
    }

    // ---------- Tab ----------

    /// <summary>The text with each name in place of the last one typed; what is before it stays as it was typed.</summary>
    private List<string> Tab(IEnumerable<PathName> names)
    {
        int at = _body.LastIndexOfAny(['\\', '/']);
        return names.Take(500).Select(n => _quote + _body[..(at + 1)] + n.Name).ToList();
    }

    /// <summary>"%APP" to "%APPDATA%": the variables that hold a folder.</summary>
    private List<string> Variables() =>
        _body.StartsWith('%') && _body.IndexOf('%', 1) < 0
            ? Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                .Where(v => ((string)v.Key).StartsWith(_body[1..], StringComparison.OrdinalIgnoreCase) && Normalize((string?)v.Value ?? "") is not null && !((string)v.Value!).Contains(';'))
                .Select(v => $"{_quote}%{v.Key}%").Order(StringComparer.OrdinalIgnoreCase).ToList()
            : [];

    /// <summary>shell: names. Null when the name has a place on a drive, which is then looked at as usual (Full is set).</summary>
    private PathAnswer? ShellAnswer()
    {
        var rest = _body[6..].Replace('/', '\\');
        if (rest.StartsWith("::", StringComparison.Ordinal))
            return new(rest.Contains('"') ? PathState.NotAPath : PathState.WindowsFolder, _body, true);
        int slash = rest.IndexOf('\\');
        var name = slash < 0 ? rest : rest[..slash];
        if (!_disk.ShellNames.TryGetValue(name, out var path))
            return new(PathState.Missing, _body, Completions: slash >= 0 ? [] : _disk.ShellNames.Keys
                .Where(n => n.StartsWith(name, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).Select(n => $"{_quote}shell:{n}").ToList());
        if (path is null || Normalize(path) is not { } folder)
            return new(rest.Contains('"') ? PathState.NotAPath : PathState.WindowsFolder, _body, true);
        Full = slash < 0 ? folder : Normalize(Join(folder, rest[(slash + 1)..]));
        return null;
    }
}

/// <summary>
/// Looks up typed paths, one at a time for each drive, on a thread of its own. While a slow drive makes one wait, only
/// the newest text is kept for it, and other drives answer as usual.
/// </summary>
public static class PathLookup
{
    private sealed class Lane
    {
        public bool Busy;
        public (Func<Func<bool>, PathAnswer> Work, TaskCompletionSource<PathAnswer?> Answer)? Next;
    }

    private static readonly Dictionary<string, Lane> Lanes = [];

    /// <summary>The answer, or null when something newer was asked of the same drive.</summary>
    public static Task<PathAnswer?> Look(TypedPath path) => Ask(path.Root, path.Look);

    /// <summary>The same for a place on another computer, after Enter.</summary>
    public static Task<PathAnswer?> LookOnNetwork(TypedPath path) => Ask("net " + path.Root, _ => path.LookOnNetwork());

    public static Task<PathAnswer?> Ask(string lane, Func<Func<bool>, PathAnswer> work)
    {
        var answer = new TaskCompletionSource<PathAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Lanes)
        {
            if (!Lanes.TryGetValue(lane, out var at)) Lanes[lane] = at = new Lane();
            at.Next?.Answer.SetResult(null);
            at.Next = (work, answer);
            if (at.Busy) return answer.Task;
            at.Busy = true;
            new Thread(() => Work(at)) { IsBackground = true, Name = "Porta path" }.Start();
        }
        return answer.Task;
    }

    private static void Work(Lane lane)
    {
        while (true)
        {
            (Func<Func<bool>, PathAnswer> Work, TaskCompletionSource<PathAnswer?> Answer) job;
            lock (Lanes)
            {
                if (lane.Next is null) { lane.Busy = false; return; }
                job = lane.Next.Value;
                lane.Next = null;
            }
            bool Newer() { lock (Lanes) return lane.Next is not null; }
            try
            {
                var answer = job.Work(Newer);
                job.Answer.SetResult(Newer() ? null : answer);
            }
            catch (Exception) { job.Answer.SetResult(null); } // never the reason in the log: it can hold the path
        }
    }
}
