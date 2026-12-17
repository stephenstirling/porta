using System.Runtime.CompilerServices;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Wikipedia rows without an article picture: Wikidata's picture, else an icon for the kind of article.</summary>
public sealed class WikiThumbnailTests
{
    [Fact]
    public void Commons_thumbnail_links_are_built_the_way_Commons_stores_files()
    {
        // Commons' own sample file lives in a/a9 (the MD5 of "Example.jpg" starts a9...).
        Assert.Equal("https://upload.wikimedia.org/wikipedia/commons/thumb/a/a9/Example.jpg/96px-Example.jpg",
            WikipediaSearch.CommonsThumbnail("Example.jpg", 96));
        // Spaces become underscores, the first letter a capital, and vector files come back as PNG.
        var logo = WikipediaSearch.CommonsThumbnail("garden lantern logo.svg", 96)!;
        Assert.EndsWith("/Garden_lantern_logo.svg/96px-Garden_lantern_logo.svg.png", logo);
        Assert.StartsWith("https://upload.wikimedia.org/wikipedia/commons/thumb/", logo);
        // No simple thumbnail for documents or video: the row keeps its icon.
        Assert.Null(WikipediaSearch.CommonsThumbnail("Lantern manual.pdf", 96));
        Assert.Null(WikipediaSearch.CommonsThumbnail("Lantern at dusk.webm", 96));
    }

    [Fact]
    public void Wikidata_gives_the_image_else_the_logo_else_the_poster()
    {
        static string Claim(string file) => $$"""[{ "mainsnak": { "datavalue": { "value": "{{file}}", "type": "string" } } }]""";
        var json = $$"""
            {
              "entities": {
                "Q101": { "claims": { "P18": {{Claim("Garden lantern.jpg")}}, "P154": {{Claim("Lantern logo.svg")}} } },
                "Q102": { "claims": { "P154": {{Claim("Kettle works logo.svg")}}, "P3383": {{Claim("Kettle poster.jpg")}} } },
                "Q103": { "claims": { "P3383": {{Claim("Meadow poster.jpg")}} } },
                "Q104": { "claims": { "P31": [] } }
              }
            }
            """;

        var pictures = WikipediaSearch.WikidataPictures(json);

        Assert.EndsWith("/120px-Garden_lantern.jpg", pictures["Q101"]);             // image first
        Assert.EndsWith("/120px-Kettle_works_logo.svg.png", pictures["Q102"]);      // then logo
        Assert.EndsWith("/120px-Meadow_poster.jpg", pictures["Q103"]);              // then poster
        Assert.False(pictures.ContainsKey("Q104"));                                // none: the category icon stays
        Assert.All(pictures.Values, p => Assert.StartsWith("https://upload.wikimedia.org/", p));
    }

    [Theory]
    [InlineData("2010 American TV series or program", WikiCategory.Tv)]
    [InlineData("2024 science fiction film", WikiCategory.Film)]
    [InlineData("2019 television film", WikiCategory.Film)]
    [InlineData("Studio album by a folk band", WikiCategory.Music)]
    [InlineData("2016 video game", WikiCategory.Game)]
    [InlineData("Estonian football club", WikiCategory.Sport)]
    [InlineData("Representative rugby union team", WikiCategory.Sport)]
    [InlineData("City in the north of the country", WikiCategory.Place)]
    [InlineData("River in central Europe", WikiCategory.Place)]
    [InlineData("American actor (born 1970)", WikiCategory.Person)]
    [InlineData("1998 novel", WikiCategory.Book)]
    [InlineData("Kitchenware company", WikiCategory.Business)]
    [InlineData("Device used to attract attention", WikiCategory.Article)]
    [InlineData(null, WikiCategory.Article)]
    public void Rows_without_any_picture_get_an_icon_for_their_kind(string? description, string glyph)
    {
        Assert.Equal(glyph, WikiCategory.GlyphFor(description));
        Assert.Equal(glyph, new WikiEntry { Title = "Garden lantern", Description = description, Url = "https://en.wikipedia.org/wiki/Garden_lantern" }.CategoryGlyph);
    }

    [Theory]
    [InlineData("https://www.imdb.com/name/nm0000001/", "IMDb profile", WikiCategory.Person)]
    [InlineData("https://www.imdb.com/title/tt0000001/", "2010 · Movie", WikiCategory.Film)]
    [InlineData("https://www.imdb.com/title/tt0000002/", "2015 · TV series", WikiCategory.Tv)]
    [InlineData("https://www.imdb.com/title/tt0000003/", "2012 · TV mini-series", WikiCategory.Tv)]
    [InlineData("https://www.imdb.com/title/tt0000004/", "2018 · Video game", WikiCategory.Game)]
    [InlineData("https://www.imdb.com/title/tt0000005/", "IMDb title", WikiCategory.Film)]
    [InlineData("https://www.youtube.com/watch?v=abc", "Garden channel", "")]
    public void IMDb_rows_without_a_picture_get_an_icon_for_their_kind(string url, string detail, string glyph)
    {
        Assert.Equal(glyph, MediaEntry.ImdbGlyph(url, detail));
    }

    [Fact]
    public void See_through_pictures_get_a_soft_light_tile_in_dark_mode_only()
    {
        var xaml = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta", "MenuWindow.xaml"));
        // Dark: a light tile under the picture. Light: transparent, since the glass is already light.
        Assert.Matches(@"x:Key=""PortaPictureTileBrush"" Color=""#E6E9F0""", xaml);
        Assert.Matches(@"x:Key=""PortaPictureTileBrush"" Color=""Transparent""", xaml);
        // The tile sits inside the picture box (1 px in), only while a picture is shown, so a photo covers it.
        Assert.Matches(@"x:Name=""WikiPictureTile"" CornerRadius=""6"" Margin=""1"" Background=""\{ThemeResource PortaPictureTileBrush\}""\s+Visibility=""\{x:Bind IconVisibility", xaml);
    }

    private static string Here([CallerFilePath] string path = "") => path;
}
