using Microsoft.UI.Xaml.Media;

namespace Porta.Models;

/// <summary>A public Phun thread returned by the forum search page.</summary>
public sealed class PhunEntry
{
    public required string Title { get; init; }
    public required string Url { get; init; }
    public string? Author { get; init; }
    public string? Posted { get; init; }
    public string? Forum { get; init; }
    public string? Replies { get; init; }
    public string? Snippet { get; init; }
    public string? ThumbnailUrl { get; init; }
    public ImageSource? Thumbnail { get; set; }
    public string Metadata => string.Join(" · ", new[] { Author, Posted, Forum, Replies }.Where(x => !string.IsNullOrWhiteSpace(x)));
}
