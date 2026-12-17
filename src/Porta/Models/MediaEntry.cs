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
    /// <summary>An icon for the kind of row (IMDb: person, film, TV, game) shown instead of the letter; empty for none.</summary>
    public string CategoryGlyph { get; init; } = "";
    public Visibility GlyphVisibility => CategoryGlyph.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LetterVisibility => CategoryGlyph.Length > 0 ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// The icon for an IMDb row: a profile is a person; a title follows IMDb's kind ("TV series", "Movie", "Video game"),
    /// a film when that says nothing more. Empty for other sites, which keep the letter.
    /// </summary>
    public static string ImdbGlyph(string url, string? detail)
    {
        if (url.Contains("imdb.com/name/", StringComparison.OrdinalIgnoreCase)) return WikiCategory.Person;
        if (!url.Contains("imdb.com/title/", StringComparison.OrdinalIgnoreCase)) return "";
        var glyph = WikiCategory.GlyphFor(detail);
        return glyph is WikiCategory.Tv or WikiCategory.Game ? glyph : WikiCategory.Film;
    }
    public string Subtitle => string.IsNullOrWhiteSpace(Detail) ? Description : $"{Detail} · {Description}";
}
