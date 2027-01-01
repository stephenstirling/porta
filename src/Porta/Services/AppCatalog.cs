using System.Collections.ObjectModel;
using Porta.Models;

namespace Porta.Services;

/// <summary>Every installed app, read from Windows' Apps folder (shell:AppsFolder).</summary>
public sealed class AppCatalog
{
    private const string AppsFolder = "shell:::{4234d49b-0245-4df3-b780-3893943456e1}";

    private static readonly string[] SkippedExtensions =
        [".url", ".chm", ".txt", ".pdf", ".htm", ".html", ".rtf", ".ini", ".hlp", ".md"];

    private readonly Dictionary<string, AppEntry> _byId = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<AppEntry> Apps { get; } = [];
    public bool IsLoaded { get; private set; }
    public event Action? Loaded;

    /// <summary>Every app known so far: the saved pins and recent apps until the list is read, then the list.</summary>
    public IReadOnlyCollection<AppEntry> Known => IsLoaded ? Apps : _byId.Values;

    public bool TryGet(string id, out AppEntry app) => _byId.TryGetValue(id, out app!);

    /// <summary>Call from the UI thread.</summary>
    public async Task LoadAsync()
    {
        var found = await Sta.Shell(Enumerate);
        if (found.Count == 0) throw new InvalidOperationException("Windows gave an empty list"); // the saved pins stay
        Use(found);
    }

    /// <summary>Apps to show before the list is read. They never replace what the list says.</summary>
    public void Preload(IEnumerable<AppEntry> apps)
    {
        if (IsLoaded) return;
        foreach (var app in apps) _byId.TryAdd(app.Id, app);
    }

    /// <summary>The list as read. An app that is showing already stays the same object, so its tile and icon stay too.</summary>
    public void Use(IEnumerable<AppEntry> found)
    {
        var shown = new Dictionary<string, AppEntry>(_byId, StringComparer.OrdinalIgnoreCase);
        Apps.Clear();
        _byId.Clear();
        foreach (var read in found)
        {
            var app = read;
            if (shown.TryGetValue(read.Id, out var known))
            {
                if (known.Name == read.Name) app = known;
                else if (known.Icon is not null) app.Icon = known.Icon;
            }
            if (_byId.TryAdd(app.Id, app)) Apps.Add(app);
        }

        IsLoaded = true;
        Loaded?.Invoke();

        RequestIcons();
    }

    /// <summary>Each app's icon at the pinned grid's size and at the rows' size, made for the current display scale.</summary>
    public void RequestIcons()
    {
        foreach (var app in Apps)
        {
            App.Icons.RequestDrawnAt(app, app.ShellPath, MenuLayout.PinnedIconSize);
            App.Icons.RequestDrawnAt(app, app.ShellPath, MenuLayout.RowIconSize, small: true);
        }
    }

    private static List<AppEntry> Enumerate()
    {
        var result = new List<AppEntry>();
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null) return result;

        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic folder = shell.NameSpace(AppsFolder);
        foreach (dynamic item in folder.Items())
        {
            string name = item.Name;
            string id = item.Path;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id)) continue;
            if (name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
            if (SkippedExtensions.Any(ext => id.EndsWith(ext, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(new AppEntry { Name = name, Id = id });
        }

        return result.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
