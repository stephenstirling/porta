using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The Phun forum search: the results address, reading a XenForo 1 results page, and spacing out searches.</summary>
public sealed class PhunSearchTests
{
    /// <summary>One result as the forum's search page lays it out (made-up words; the avatar is ignored).</summary>
    private static string Result(int post, string prefix, string title, string snippet, string forum, int forumId, string date) => $"""
        <li id="post-{post}" class="searchResult post primaryContent" data-author="member{post}">
          <div class="listBlock posterAvatar"><a href="members/member{post}.{post}/" class="avatar"><img src="https://cdn.example/avatar.png" width="48" height="48" alt="member{post}" /></a></div>
          <div class="listBlock main">
            <div class="titleText">
              <span class="contentType">Post</span>
              <h3 class="title"><a href="posts/{post}/"><span class="prefix prefixGreen">{prefix}</span>{title}</a></h3>
            </div>
            <blockquote class="snippet"><a href="posts/{post}/">{snippet}</a></blockquote>
            <div class="meta">
              Post #3, <a href="members/member{post}.{post}/" class="username" dir="auto">member{post}</a>,
              <abbr class="DateTime" data-time="1797000000">{date}</abbr>
              in forum: <a href="forums/{forum.ToLowerInvariant().Replace(' ', '-')}.{forumId}/">{forum}</a>
            </div>
          </div>
        </li>
        """;

    private static string Page(params string[] results) => $"""
        <html><head><title>Search Results for Query: garden | Forum</title></head><body>
        <div class="login_bar"><form id="login" action="login/login"><input name="login" /></form></div>
        <ol class="searchResultsList">{string.Concat(results)}</ol>
        </body></html>
        """;

    [Fact]
    public void The_browser_button_opens_the_results_newest_first_not_the_empty_form()
    {
        var uri = new Uri(PhunSearch.BuildSearchUrl("  garden lantern "));

        Assert.Equal("forum.phun.org", uri.Host);
        Assert.Equal("/search/search", uri.AbsolutePath);   // runs the search; /search/ alone is the empty form
        Assert.Contains("keywords=garden%20lantern", uri.Query);
        Assert.Contains("o=date", uri.Query);                // newest first
        Assert.Contains("nodes%5B%5D=15", uri.Query);        // the same forum section as before
    }

    [Fact]
    public void Results_show_title_snippet_forum_and_date_newest_first()
    {
        var html = Page(
            Result(301, "Pictures", "Garden lanterns at dusk", "Warm light along the <em class=\"highlight\">garden</em> path [IMG] .", "Outdoor Spaces", 15, "Dec 12, 2026 at 11:22 AM"),
            Result(302, "Video", "Kettle on the garden stove", "A short clip of the <em class=\"highlight\">garden</em> kitchen.", "Outdoor Spaces", 15, "Dec 8, 2026 at 7:38 AM"));

        var results = PhunSearch.ParseHtml(html);

        Assert.Equal(2, results.Count);
        var first = results[0];
        Assert.Equal("Garden lanterns at dusk", first.Title);                   // the prefix label isn't part of it
        Assert.Equal("https://forum.phun.org/posts/301/", first.Url);           // opens the thread at that post
        Assert.Equal("Warm light along the garden path", first.Snippet);         // no picture markers
        Assert.Equal("Outdoor Spaces", first.Forum);
        Assert.Equal("Dec 12, 2026 at 11:22 AM", first.Posted);
        Assert.Null(first.Author);                                               // no member names
        Assert.Equal("Dec 12, 2026 at 11:22 AM · Outdoor Spaces", first.Metadata);
        Assert.Equal("Kettle on the garden stove", results[1].Title);           // the forum's order: newest first
    }

    [Fact]
    public void At_most_five_results()
    {
        var rows = Enumerable.Range(1, 8).Select(i =>
            Result(400 + i, "Pictures", $"Garden lantern number {i}", "A lantern.", "Outdoor Spaces", 15, $"Dec {20 - i}, 2026 at 9:00 AM"));

        var results = PhunSearch.ParseHtml(Page(rows.ToArray()));

        Assert.Equal(5, results.Count);
        Assert.Equal("Garden lantern number 1", results[0].Title);
    }

    [Fact]
    public void A_page_without_results_gives_none()
    {
        Assert.Empty(PhunSearch.ParseHtml(Page()));
        Assert.Empty(PhunSearch.ParseHtml("<html><body>Just a moment...</body></html>"));
    }

    [Fact]
    public void Links_away_from_the_forum_are_ignored()
    {
        var html = Page(Result(501, "Pictures", "Garden lanterns", "A lantern.", "Outdoor Spaces", 15, "Dec 1, 2026 at 9:00 AM")
            .Replace("href=\"posts/501/\"", "href=\"https://elsewhere.example/posts/501/\""));

        Assert.Empty(PhunSearch.ParseHtml(html));
    }

    [Fact]
    public void Under_the_mouse_only_the_title_looks_like_a_link()
    {
        var xaml = Source("MenuWindow.xaml");
        var row = Regex.Match(xaml, "<DataTemplate x:Key=\"PhunRowTemplate\".*?</DataTemplate>", RegexOptions.Singleline).Value;

        // The row shows the hand pointer and reacts to the mouse coming and going.
        Assert.Contains("<local:HandCursorGrid", row);
        foreach (var e in new[] { "PointerEntered=\"PhunRow_PointerEntered\"", "PointerExited=\"PhunRow_PointerExited\"",
                                  "PointerCanceled=\"PhunRow_PointerExited\"", "PointerCaptureLost=\"PhunRow_PointerExited\"" })
            Assert.Contains(e, row);

        // Only the title is named, and it carries the accent colour (periwinkle) for the hover.
        Assert.Single(Regex.Matches(row, "x:Name="));
        Assert.Matches(@"x:Name=""PhunTitle"" Text=""\{x:Bind Title\}""[^>]*Tag=""\{ThemeResource AccentTextFillColorPrimaryBrush\}""", row);

        // Entering underlines it in that colour; leaving puts both back.
        var code = Source("MenuWindow.xaml.cs");
        var enter = Regex.Match(code, @"void PhunRow_PointerEntered\(.*?\n    }", RegexOptions.Singleline).Value;
        var leave = Regex.Match(code, @"void PhunRow_PointerExited\(.*?\n    }", RegexOptions.Singleline).Value;
        Assert.Contains("FindName(\"PhunTitle\")", enter);
        Assert.Contains("TextDecorations.Underline", enter);
        Assert.Contains("title.Foreground = accent", enter);
        Assert.Contains("TextDecorations.None", leave);
        Assert.Contains("ClearValue(TextBlock.ForegroundProperty)", leave);

        Assert.Contains("InputSystemCursorShape.Hand", Source("HandCursorGrid.cs"));
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    /// <summary>The sign-in box every page shows a guest at the top (made-up markup in the forum's layout).</summary>
    private const string SignInBox = """
        <div id="loginBar"><form action="login/login" method="post" class="xenForm" id="login">
          <h3>Log in or Sign up</h3><input type="text" name="login" /><input type="password" name="password" />
        </form></div>
        """;

    [Fact]
    public void A_results_page_with_the_sign_in_box_counts_as_results()
    {
        var html = Page(Result(601, "Pictures", "Garden lanterns", "A lantern.", "Outdoor Spaces", 15, "Dec 1, 2026 at 9:00 AM"))
            .Replace("<body>", "<body>" + SignInBox);

        Assert.Equal(PhunSearch.PageKind.Results, PhunSearch.Classify(html, PhunSearch.ParseHtml(html).Count));
    }

    [Fact]
    public void A_no_results_page_with_the_sign_in_box_is_no_results_not_a_login_page()
    {
        var html = $"""
            <html><head><title>Phun.org Forum</title></head><body>{SignInBox}
            <div class="titleBar"><h1>Search Forums</h1></div>
            <div class="importantMessage">No results found.</div>
            </body></html>
            """;

        Assert.Empty(PhunSearch.ParseHtml(html));
        Assert.Equal(PhunSearch.PageKind.NoResults, PhunSearch.Classify(html, 0));
    }

    [Theory]
    [InlineData("<title>Log in | Forum</title>", "<form action=\"login/login\" method=\"post\" class=\"xenForm\" id=\"pageLogin\"><input type=\"password\" name=\"password\" /></form>")]
    [InlineData("<title>Forum</title>", "<div class=\"errorPanel\">You must be logged-in to do that.</div>")]
    public void A_real_login_page_is_a_login_page(string title, string body)
    {
        var html = $"<html><head>{title}</head><body>{body}</body></html>";

        Assert.Equal(PhunSearch.PageKind.Login, PhunSearch.Classify(html, 0));
    }

    [Fact]
    public void A_page_that_is_none_of_these_means_the_markup_changed()
    {
        var html = $"<html><head><title>Forum</title></head><body>{SignInBox}<ul class=\"newLayout\"><li>Garden lanterns</li></ul></body></html>";

        Assert.Equal(PhunSearch.PageKind.Unrecognized, PhunSearch.Classify(html, 0));
        Assert.Equal(PhunSearch.PageKind.Challenge, PhunSearch.Classify("<html><title>Just a moment...</title></html>", 0));
    }

    [Fact]
    public void Searches_are_at_least_ten_seconds_apart()
    {
        var last = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(TimeSpan.FromSeconds(10), PhunSearch.MinGap);
        Assert.Equal(TimeSpan.FromSeconds(7), PhunSearch.WaitBeforeNextRequest(last, last.AddSeconds(3)));
        Assert.Equal(TimeSpan.Zero, PhunSearch.WaitBeforeNextRequest(last, last.AddSeconds(10)));
        Assert.Equal(TimeSpan.Zero, PhunSearch.WaitBeforeNextRequest(DateTime.MinValue, last));   // the first search goes at once
    }
}
