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

    public static string FolderName(string folder) => Path.GetFileName(folder.TrimEnd('\\'));
}
