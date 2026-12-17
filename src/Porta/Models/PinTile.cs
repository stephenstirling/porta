using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Xaml;

namespace Porta.Models;

/// <summary>Where a dragged pin would land on a tile: beside it, or onto it (to make a folder or join one).</summary>
public enum DropHint { None, Before, After, Onto }

/// <summary>A tile in Pinned or in an open folder: one app, or a folder showing its first four apps.</summary>
public sealed class PinTile : INotifyPropertyChanged
{
    public required PinItem Pin { get; init; }

    /// <summary>The app, for an app tile.</summary>
    public AppEntry? App { get; init; }

    /// <summary>The folder's apps that are still installed, for a folder tile.</summary>
    public IReadOnlyList<AppEntry> Apps { get; init; } = [];

    public bool IsFolder => Pin.Kind == PinLayout.Folder;
    public string Name => IsFolder ? Pin.Name ?? PinLayout.DefaultFolderName : App?.Name ?? "";

    // The 2x2 preview on a folder tile
    public AppEntry? Preview1 => Apps.ElementAtOrDefault(0);
    public AppEntry? Preview2 => Apps.ElementAtOrDefault(1);
    public AppEntry? Preview3 => Apps.ElementAtOrDefault(2);
    public AppEntry? Preview4 => Apps.ElementAtOrDefault(3);

    /// <summary>What a screen reader says: the app's name, or the folder's name and how many apps it holds.</summary>
    public string AutomationName => IsFolder ? $"{Name}, folder, {Apps.Count} {(Apps.Count == 1 ? "app" : "apps")}" : Name;

    public Visibility AppVisibility => IsFolder ? Visibility.Collapsed : Visibility.Visible;
    public Visibility FolderVisibility => IsFolder ? Visibility.Visible : Visibility.Collapsed;

    public DropHint Hint
    {
        get => _hint;
        set
        {
            if (_hint == value) return;
            _hint = value;
            OnChanged(nameof(OntoVisibility));
            OnChanged(nameof(BeforeVisibility));
            OnChanged(nameof(AfterVisibility));
        }
    }
    private DropHint _hint;

    public Visibility OntoVisibility => _hint == DropHint.Onto ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BeforeVisibility => _hint == DropHint.Before ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AfterVisibility => _hint == DropHint.After ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A group in Pinned: an optional heading (none for the ungrouped pins at the top) and its own grid of tiles.</summary>
public sealed class PinSection : INotifyPropertyChanged
{
    public PinItem? Header { get; init; }
    public ObservableCollection<PinTile> Tiles { get; } = [];

    public string Name => Header?.Name ?? "";
    public Visibility HeaderVisibility => Header is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>An empty named group keeps a strip to drop apps into.</summary>
    public double EmptyMinHeight => Header is not null && Tiles.Count == 0 ? MenuLayout.EmptyGroupHeight : 0;

    public string AutomationName => $"{Name}, group, {Tiles.Count} {(Tiles.Count == 1 ? "item" : "items")}";

    /// <summary>The heading is being renamed: a text box shows instead of the name.</summary>
    public bool IsEditing
    {
        get => _editing;
        set
        {
            if (_editing == value) return;
            _editing = value;
            OnChanged(nameof(EditVisibility));
            OnChanged(nameof(LabelVisibility));
        }
    }
    private bool _editing;

    public Visibility EditVisibility => _editing ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LabelVisibility => _editing ? Visibility.Collapsed : Visibility.Visible;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
