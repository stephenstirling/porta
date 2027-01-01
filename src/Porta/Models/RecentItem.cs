using Microsoft.UI.Xaml;

namespace Porta.Models;

public sealed class RecentItem : IconItem
{
    public required string Name { get; init; }
    public required string LinkPath { get; init; }
    /// <summary>The file or folder the shortcut opens.</summary>
    public required string TargetPath { get; init; }
    public required string When { get; init; }
    public DateTime OpenedAt { get; init; }

    /// <summary>The folder it is in; empty for a drive.</summary>
    public string Folder => Path.GetDirectoryName(TargetPath) ?? "";
    public string Opened => $"Opened {OpenedAt:MMMM d, yyyy} at {OpenedAt:t}";

    /// <summary>Set while loading, when the disk is read anyway; not known for network places, which count as files.</summary>
    public bool IsFolder { get; init; }

    /// <summary>What "Hide this folder" hides: a folder itself, or the folder a file is in. Never a whole drive.</summary>
    public string? FolderToHide => (IsFolder ? TargetPath : Folder) is { Length: > 0 } folder && Path.GetPathRoot(folder) != folder ? folder.TrimEnd('\\') : null;

    public static string FolderName(string folder) => Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } name ? name : folder;

    // ---------- As a tile in the picture grid ----------

    /// <summary>All the pictures a tile stands for when it is a whole session, newest first; empty for a single picture.</summary>
    public IReadOnlyList<RecentItem> Session { get; private init; } = [];
    public bool IsSession => Session.Count > 0;
    /// <summary>All of them are in one folder, so the tile opens that. Pictures that look alike can come from several; then it opens the newest.</summary>
    public bool OpensFolder => IsSession && Session.All(s => string.Equals(s.Folder, Folder, StringComparison.OrdinalIgnoreCase));

    /// <summary>The newest picture, standing for all of them.</summary>
    public RecentItem AsSession(IReadOnlyList<RecentItem> session) => new()
    {
        Name = Name, LinkPath = LinkPath, TargetPath = TargetPath, When = When, OpenedAt = OpenedAt, Session = session,
    };

    public bool IsVideo => RecentPictures.IsVideo(TargetPath);

    /// <summary>"13 pictures", for a session.</summary>
    public string SessionName
    {
        get
        {
            int videos = Session.Count(s => s.IsVideo);
            return $"{Session.Count} {(videos == 0 ? "pictures" : videos == Session.Count ? "videos" : "pictures and videos")}";
        }
    }

    public string TileTitle => IsSession ? SessionName : Name;
    public string TileSpoken => IsSession && !OpensFolder
        ? $"{SessionName} that look alike, opened {When}. Opens the newest"
        : IsSession
        ? $"{SessionName} in {FolderName(Folder)}, opened {When}. Opens the folder"
        : $"{(IsVideo ? "Video" : "Picture")}, {Name}, opened {When}";

    public string More => $"+{Session.Count - 1}";
    public Visibility SessionVisibility => IsSession ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PlayVisibility => IsVideo && !IsSession ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>The session's picture leaves room at the top for the edges of the ones behind it.</summary>
    public Thickness TileMargin => new(0, IsSession ? MenuLayout.SessionEdge : 0, 0, 0);
    public string TileGlyph => IsVideo ? "\uE714" : "\uEB9F";
}
