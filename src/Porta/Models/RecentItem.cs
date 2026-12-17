namespace Porta.Models;

public sealed class RecentItem : IconItem
{
    public required string Name { get; init; }
    public required string LinkPath { get; init; }
    /// <summary>The file or folder the shortcut opens, for its preview.</summary>
    public string? TargetPath { get; init; }
    public required string When { get; init; }
}
