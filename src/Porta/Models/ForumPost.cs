namespace Porta.Models;

/// <summary>A public forum post returned by forum search: text only, Porta loads no pictures from the forum.</summary>
public sealed class ForumPost
{
    public required string Title { get; init; }
    public required string Url { get; init; }
    public string? Author { get; init; }
    public string? Posted { get; init; }
    public string? Forum { get; init; }
    public string? Replies { get; init; }
    public string? Snippet { get; init; }
    public string Metadata => string.Join(" · ", new[] { Author, Posted, Forum, Replies }.Where(x => !string.IsNullOrWhiteSpace(x)));
}
