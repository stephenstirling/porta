namespace Porta.Models;

/// <summary>A recent file or a folder in search. Its file-type icon loads into <see cref="IconItem.Icon"/>.</summary>
public sealed class PathEntry : IconItem
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required bool IsFolder { get; init; }

    /// <summary>Smaller comes first among equal matches: folders, then the most recently used files.</summary>
    public int Order { get; init; }
    /// <summary>When Windows noted it as opened; null for standard and pinned folders.</summary>
    public DateTime? OpenedUtc { get; init; }

    /// <summary>The folder the file is in; for a folder, the folder's own path.</summary>
    public string Subtitle => Note ?? (IsFolder ? FullPath : System.IO.Path.GetDirectoryName(FullPath) ?? FullPath);

    /// <summary>Shown in place of the path, below a folder whose path is on screen already.</summary>
    public string? Note { get; init; }

    /// <summary>What Enter and a click do, in a word: "Run" for a program or script.</summary>
    public string ActionText => !IsFolder && Services.TypedPath.IsProgram(FullPath) ? "Run" : "Open";

    /// <summary>False for a drive or a computer, which are in no folder.</summary>
    public bool HasFolder { get; init; } = true;
    public Microsoft.UI.Xaml.Visibility FolderVisibility => HasFolder ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>From a typed path: opened in the background, and never named in the log.</summary>
    public bool Typed { get; init; }

    public string Initial => Name.Length > 0 ? char.ToUpperInvariant(Name[0]).ToString() : "?";

    /// <summary>Set once the row's icon has been asked for, so it is only loaded once.</summary>
    /// <summary>The display scale its icon was asked for at; 0 until then.</summary>
    public double IconScale { get; set; }

    /// <summary>Tab has moved the keyboard selection from "Open" to "Show in folder" on this row.</summary>
    public bool SecondaryActive
    {
        get => _secondaryActive;
        set
        {
            if (_secondaryActive == value) return;
            _secondaryActive = value;
            OnChanged(nameof(SecondaryVisibility));
        }
    }
    private bool _secondaryActive;

    public Microsoft.UI.Xaml.Visibility SecondaryVisibility =>
        _secondaryActive ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
}
