using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Porta.Models;
using Porta.Services;

namespace Porta;

/// <summary>Search while a file or folder path is typed: only this PC is asked, and typed paths are never logged.</summary>
public sealed partial class MenuWindow
{
    private readonly ObservableCollection<PathEntry> _typed = [];  // the path itself, or the nearest folder that exists
    private readonly ObservableCollection<PathEntry> _inside = []; // what is in the folder, or the names that start as typed
    private int _typedVersion;          // goes up with every change of the text, so that late answers are dropped
    private string? _typedText;         // the text that _typedAnswer belongs to
    private PathAnswer? _typedAnswer;
    private bool _openWhenKnown, _tabWhenKnown;
    private string? _pressedAt; // the text when Enter or Tab was pressed before its answer
    private IReadOnlyList<string> _tabs = []; // the names that Tab goes through
    private int _tabAt = -1;

    private void ForgetTypedPath()
    {
        _typedVersion++;
        _typedText = null;
        _typedAnswer = null;
        _openWhenKnown = _tabWhenKnown = false;
        _tabs = [];
        _tabAt = -1;
        _typed.Clear();
        _inside.Clear();
        TypedSection.Visibility = Visibility.Collapsed;
    }

    private async Task ShowTypedPathAsync(string text)
    {
        int version = ++_typedVersion;
        _typedAnswer = null;
        if (_pressedAt != text) _openWhenKnown = _tabWhenKnown = false;
        TypedSection.Visibility = Visibility.Visible; // the rows of the letter before stay until the answer is here

        var lookup = PathLookup.Look(new TypedPath(text));
        if (await Task.WhenAny(lookup, Task.Delay(300)) != lookup && version == _typedVersion)
        {
            _typed.Clear();
            _inside.Clear();
            InsideHeader.Text = "";
            Say("Looking… the drive is slow to answer.");
        }
        var answer = await lookup;
        if (version != _typedVersion) return;
        if (answer is null) { _typed.Clear(); _inside.Clear(); InsideHeader.Text = ""; Say("Porta couldn't look this up."); return; }

        ShowAnswer(text, answer);
        if (_tabWhenKnown) { _tabWhenKnown = false; CompleteTypedPath(back: false); }
        else if (_openWhenKnown)
        {
            _openWhenKnown = false;
            if (!IsOpen) return; // the menu was closed meanwhile: nothing opens by surprise
            // Only what was typed itself: never the nearest folder or a name that starts the same.
            if (answer.State is PathState.Found or PathState.Network or PathState.WindowsFolder or PathState.Denied && _typed.Count > 0) OpenTyped(_typed[0]);
        }
    }

    private void ShowAnswer(string text, PathAnswer answer)
    {
        _typedText = text;
        _typedAnswer = answer;
        _typed.Clear();
        _inside.Clear();
        bool names = answer.State == PathState.Missing && answer.Rows.Count > 0;

        if (answer.State is PathState.Found or PathState.Network or PathState.WindowsFolder or PathState.Denied)
            _typed.Add(Entry(answer.FullPath, answer.IsFolder, icon: answer.State == PathState.Found && !TypedPath.IsNetwork(answer.FullPath)));
        else if (answer.Nearest is { } nearest && !names)
            _typed.Add(Entry(nearest, true, icon: !TypedPath.IsNetwork(nearest)));

        foreach (var name in answer.Rows) _inside.Add(Entry(name.FullPath, name.IsFolder, icon: !name.IsLink, Kind(name)));
        if (names && answer.Nearest is { } folder) _inside.Add(Entry(folder, true, icon: true, "The nearest folder that exists")); // last, below the names

        const string web = " To search the web for it, put ? in front.";
        Say(answer.State switch
        {
            PathState.Missing when names => "This doesn't exist." + web + " These names start the same:",
            PathState.Missing when answer.Nearest is not null => "This doesn't exist." + web + " The nearest folder that does exist:",
            PathState.Missing => "This doesn't exist." + web,
            PathState.Network => "This is on the network. Porta contacts it only when you press Enter.",
            PathState.Denied => "Windows doesn't let Porta look at this. You can still try to open it.",
            PathState.NotAPath => answer.Tabs.Count > 0 ? "Press Tab to complete the name." : "This isn't a file or folder that Porta can open." + web,
            _ => "",
        });
        InsideHeader.Text = answer.State != PathState.Found || !answer.IsFolder ? ""
            : !answer.MayList ? "Windows doesn't let Porta list what is inside"
            : answer.Count == 0 ? "This folder is empty"
            : answer.Count > answer.Rows.Count ? $"Inside · the first {answer.Rows.Count} of {answer.Count:N0}" : "Inside";
        InsideHeader.Visibility = InsideHeader.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        EnsureSelection();
    }

    private void Say(string status)
    {
        TypedStatus.Text = status;
        TypedStatus.Visibility = status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (status.Length > 0) FrameworkElementAutomationPeer.FromElement(TypedStatus)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static string Kind(PathName name) => name.IsFolder ? "Folder"
        : Path.GetExtension(name.Name) is { Length: > 1 } type ? type[1..].ToUpperInvariant() + " file" : "File";

    private static PathEntry Entry(string path, bool isFolder, bool icon, string? note = null)
    {
        var name = path[(path.TrimEnd('\\').LastIndexOf('\\') + 1)..].TrimEnd('\\');
        bool windows = path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
        var entry = new PathEntry
        {
            Name = windows || name.Length == 0 ? path : name,
            FullPath = path,
            IsFolder = isFolder,
            HasFolder = !windows && TypedPath.FolderOf(path) is not null,
            Typed = true,
            Note = note,
        };
        // A shortcut's icon can be on another computer, so it isn't read.
        if (icon && !windows && Path.GetExtension(path).ToLowerInvariant() is not (".lnk" or ".url"))
            App.Icons.RequestDrawnAt(entry, path, MenuLayout.PathRowIconSize);
        return entry;
    }

    /// <summary>"?" and a path: nothing is sent until this row is used.</summary>
    private void AddAskedWebRow(string term) => _web.Add(new QuickRow
    {
        Glyph = GlobeGlyph,
        Title = $"Search the web for “{term}”",
        Subtitle = $"Sends this path to {WebSearch.Normalize(App.Settings.Current.WebSearchEngine)} in your browser",
        ActionText = "Search",
        WebQuery = term,
        Asked = true,
    });

    private bool TypedPathKnown => _typedAnswer is not null && _typedText == SearchBox.Text.Trim();

    /// <summary>Enter before the answer is here: true, and the path opens once it is known. Rows of older text never open.</summary>
    private bool OpenTypedWhenKnown()
    {
        if (SearchText.KindOf(SearchBox.Text) != SearchKind.Path || TypedPathKnown) return false;
        _openWhenKnown = !IsKeyDown(Windows.System.VirtualKey.Control);
        _pressedAt = SearchBox.Text.Trim();
        return true;
    }

    /// <summary>
    /// Puts the next name in the search box, as File Explorer's address bar does. False when there is nothing to
    /// complete, so that Tab goes to "Show in folder".
    /// </summary>
    private bool CompleteTypedPath(bool back)
    {
        var text = SearchBox.Text.Trim();
        if (SearchText.KindOf(text) != SearchKind.Path) return false;
        if (_tabs.Count > 1 && _tabAt >= 0 && _tabs[_tabAt] == text) // Tab again: the next name
            _tabAt = (_tabAt + (back ? _tabs.Count - 1 : 1)) % _tabs.Count;
        else
        {
            if (!TypedPathKnown) { _tabWhenKnown = true; _pressedAt = text; return true; }
            var found = _typedAnswer!.Tabs;
            if (found.Count == 0 || found.Count == 1 && found[0] == text) return false;
            _tabs = found;
            int at = found.ToList().IndexOf(text);
            _tabAt = back ? (at <= 0 ? found.Count - 1 : at - 1) : (at + 1) % found.Count;
        }
        SearchBox.Text = _tabs[_tabAt];
        SearchBox.Select(SearchBox.Text.Length, 0);
        return true;
    }

    private void OpenTyped(PathEntry entry)
    {
        if (_typedAnswer?.State == PathState.Network && _typed.Contains(entry)) { _ = OpenOnNetworkAsync(); return; }
        HideMenu();
        OpenInBackground(entry);
    }

    /// <summary>After Enter on a network path: only now is the other computer asked, and the menu keeps working meanwhile.</summary>
    private async Task OpenOnNetworkAsync()
    {
        if (_typedText is not { } text) return;
        int version = ++_typedVersion; // Enter pressed twice asks once more, and only the last answer counts
        Say("Contacting the other computer…");
        var answer = await PathLookup.LookOnNetwork(new TypedPath(text));
        if (version != _typedVersion || answer is null || !IsOpen) return;
        if (answer.State is PathState.Found or PathState.Denied)
        {
            var entry = Entry(answer.FullPath, answer.IsFolder, icon: false);
            HideMenu();
            OpenInBackground(entry);
            return;
        }
        ShowAnswer(text, answer);
        if (answer.Nearest is null) Say("Porta couldn't find this. The other computer may be off, or the name may be wrong.");
    }

    /// <summary>On a thread of its own, because Windows can take long to open something on a slow drive.</summary>
    private static void OpenInBackground(PathEntry entry) => _ = Sta.Run(() =>
    {
        try { Launcher.Open(entry.FullPath, folder: entry.IsFolder ? null : TypedPath.FolderOf(entry.FullPath)); }
        catch (Exception ex) { Log.Write($"couldn't open a typed path: error 0x{ex.HResult:X8}"); } // never the path or the message
        return true;
    });

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PathEntry entry) Copy(entry.FullPath);
    }
}
