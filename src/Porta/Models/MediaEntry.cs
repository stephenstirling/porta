using Microsoft.UI.Xaml;

namespace Porta.Models;

/// <summary>A movie or product found through web search, with optional artwork and metadata.</summary>
public sealed class MediaEntry : IconItem
{
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Url { get; init; }
    public string? ImageUrl { get; init; }
    public string? Detail { get; init; }
    public string Initial => Title.Length > 0 ? char.ToUpperInvariant(Title[0]).ToString() : "?";
    public Visibility ImageVisibility => Icon is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility InitialVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;
    public string Subtitle => string.IsNullOrWhiteSpace(Detail) ? Description : $"{Detail} · {Description}";
}
