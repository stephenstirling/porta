namespace Porta.Models;

/// <summary>
/// A neat icon for a Wikipedia row that has no picture anywhere, chosen from the article's short description
/// ("2010 American TV series", "Estonian football club"), which comes with the search at no extra cost.
/// Glyphs are from Windows' own icon font (Segoe Fluent Icons), like the rest of the menu.
/// </summary>
public static class WikiCategory
{
    public const string Tv = "\uE7F4", Film = "\uE8B2", Music = "\uE8D6", Game = "\uE7FC", Sport = "\uE7C1",
                        Place = "\uE707", Person = "\uE77B", Book = "\uE8F1", Business = "\uE821", Article = "\uE8A5";

    // First match wins, so the more specific kinds come first ("video game" before "game"; a TV film is a film).
    private static readonly (string Glyph, string[] Words)[] Kinds =
    [
        (Game, ["video game", "board game", "card game", "game series"]),
        (Tv, ["tv series", "television series", "tv program", "television program", "tv show", "television show", "sitcom", "miniseries", "mini-series", "episode", "tv channel", "television channel", "soap opera"]),
        (Film, ["film", "movie", "documentary"]),
        (Music, ["album", "song", "single by", "band", "singer", "musician", "rapper", "composer", "music", "orchestra"]),
        (Sport, ["football", "soccer", "rugby", "cricket", "basketball", "baseball", "hockey", "tennis", "golf", "sports", "athlete", "olympic", "club", "team", "player", "racing", "boxer", "wrestler"]),
        (Book, ["novel", "book", "comic", "manga", "magazine", "newspaper", "poem", "short story"]),
        (Business, ["company", "corporation", "brand", "manufacturer", "retailer", "airline", "bank", "business"]),
        (Place, ["city", "town", "village", "county", "country", "capital", "province", "state of", "region", "river", "lake", "mountain", "island", "park", "neighborhood", "neighbourhood", "district", "municipality", "street", "bridge", "building", "station"]),
        (Person, ["actor", "actress", "politician", "writer", "author", "artist", "painter", "scientist", "businessman", "businesswoman", "journalist", "poet", "director", "producer", "comedian", "model", "philosopher", "engineer", "born ", "(born", "died ", "person"]),
    ];

    /// <summary>The icon for <paramref name="description"/>; the plain article icon when nothing matches.</summary>
    public static string GlyphFor(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return Article;
        var text = " " + description.ToLowerInvariant() + " ";
        foreach (var (glyph, words) in Kinds)
            foreach (var word in words)
                if (text.Contains(word, StringComparison.Ordinal)) return glyph;
        return Article;
    }
}
