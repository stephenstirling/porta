using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// Forum search: the forum from settings, the results address, reading a XenForo 1 results page, and spacing out
/// searches. The forum is made up (forum.example.com); Porta names no real forum.
/// </summary>
public sealed class ForumSearchTests
{
    private static readonly ForumSite Site = ForumSite.From("https://forum.example.com/forums/outdoor-spaces.15/", "Example forum")!;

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
        var uri = new Uri(Site.SearchUrl("  garden lantern "));

        Assert.Equal("forum.example.com", uri.Host);
        Assert.Equal("/search/search", uri.AbsolutePath);   // runs the search; /search/ alone is the empty form
        Assert.Contains("keywords=garden%20lantern", uri.Query);
        Assert.Contains("o=date", uri.Query);                // newest first
        Assert.Contains("nodes%5B%5D=15", uri.Query);        // only the section in the address
    }

    [Fact]
    public void Results_show_title_snippet_forum_and_date_newest_first()
    {
        var html = Page(
            Result(301, "Pictures", "Garden lanterns at dusk", "Warm light along the <em class=\"highlight\">garden</em> path [IMG] .", "Outdoor Spaces", 15, "Dec 12, 2026 at 11:22 AM"),
            Result(302, "Video", "Kettle on the garden stove", "A short clip of the <em class=\"highlight\">garden</em> kitchen.", "Outdoor Spaces", 15, "Dec 8, 2026 at 7:38 AM"));

        var results = ForumSearch.ParseHtml(html, Site);

        Assert.Equal(2, results.Count);
        var first = results[0];
        Assert.Equal("Garden lanterns at dusk", first.Title);                   // the prefix label isn't part of it
        Assert.Equal("https://forum.example.com/posts/301/", first.Url);           // opens the thread at that post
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

        var results = ForumSearch.ParseHtml(Page(rows.ToArray()), Site);

        Assert.Equal(5, results.Count);
        Assert.Equal("Garden lantern number 1", results[0].Title);
    }

    [Fact]
    public void A_page_without_results_gives_none()
    {
        Assert.Empty(ForumSearch.ParseHtml(Page(), Site));
        Assert.Empty(ForumSearch.ParseHtml("<html><body>Just a moment...</body></html>", Site));
    }

    [Fact]
    public void Links_away_from_the_forum_are_ignored()
    {
        var html = Page(Result(501, "Pictures", "Garden lanterns", "A lantern.", "Outdoor Spaces", 15, "Dec 1, 2026 at 9:00 AM")
            .Replace("href=\"posts/501/\"", "href=\"https://elsewhere.example/posts/501/\""));

        Assert.Empty(ForumSearch.ParseHtml(html, Site));
    }

    [Fact]
    public void Under_the_mouse_only_the_title_looks_like_a_link()
    {
        var xaml = Source("MenuWindow.xaml");
        var row = Regex.Match(xaml, "<DataTemplate x:Key=\"ForumRowTemplate\".*?</DataTemplate>", RegexOptions.Singleline).Value;

        // The row shows the hand pointer and reacts to the mouse coming and going.
        Assert.Contains("<local:HandCursorGrid", row);
        foreach (var e in new[] { "PointerEntered=\"ForumRow_PointerEntered\"", "PointerExited=\"ForumRow_PointerExited\"",
                                  "PointerCanceled=\"ForumRow_PointerExited\"", "PointerCaptureLost=\"ForumRow_PointerExited\"" })
            Assert.Contains(e, row);

        // Only the title is named, and it carries the accent colour (periwinkle) for the hover.
        Assert.Single(Regex.Matches(row, "x:Name="));
        Assert.Matches(@"x:Name=""ForumTitle"" Text=""\{x:Bind Title\}""[^>]*Tag=""\{ThemeResource AccentTextFillColorPrimaryBrush\}""", row);

        // Entering underlines it in that colour; leaving puts both back.
        var code = Source("MenuWindow.xaml.cs");
        var enter = Regex.Match(code, @"void ForumRow_PointerEntered\(.*?\n    }", RegexOptions.Singleline).Value;
        var leave = Regex.Match(code, @"void ForumRow_PointerExited\(.*?\n    }", RegexOptions.Singleline).Value;
        Assert.Contains("FindName(\"ForumTitle\")", enter);
        Assert.Contains("TextDecorations.Underline", enter);
        Assert.Contains("title.Foreground = accent", enter);
        Assert.Contains("TextDecorations.None", leave);
        Assert.Contains("ClearValue(TextBlock.ForegroundProperty)", leave);

        Assert.Contains("InputSystemCursorShape.Hand", Source("HandCursorGrid.cs"));
    }

    [Theory]
    [InlineData("forum.example.com", "https://forum.example.com", null)]
    [InlineData("https://forum.example.com/", "https://forum.example.com", null)]
    [InlineData("https://forum.example.com/forums/", "https://forum.example.com", null)]
    [InlineData("https://example.com/community/index.php", "https://example.com/community", null)]
    [InlineData("https://forum.example.com/forums/outdoor-spaces.15/", "https://forum.example.com", 15)]
    [InlineData("forum.example.com/forums/15/", "https://forum.example.com", 15)]
    public void The_forum_comes_from_the_address_in_settings(string address, string root, int? section)
    {
        var site = ForumSite.From(address, "")!;

        Assert.Equal(root, site.Root);
        Assert.Equal(section, site.Section);
        Assert.Equal(new Uri(root).Host, site.DisplayName);          // no name given: the address is shown
        Assert.Equal(section is null, !site.SearchUrl("garden").Contains("nodes"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://forum.example.com")]
    [InlineData("ftp://forum.example.com")]
    [InlineData("localhost")]
    [InlineData("https://someone:secret@forum.example.com")]
    [InlineData("https://forum.example.com:8443")]
    public void No_forum_without_a_usable_https_address(string address)
    {
        Assert.Null(ForumSite.From(address, "Example forum"));
    }

    [Fact]
    public void Off_and_with_no_forum_until_an_address_is_set()
    {
        var settings = new PortaSettings();

        Assert.False(settings.SearchForum);
        Assert.Equal("", settings.ForumAddress);
        Assert.Null(ForumSite.From(settings.ForumAddress, settings.ForumName));
    }

    [Fact]
    public void The_menu_uses_the_name_from_settings()
    {
        Assert.Equal("Example forum", Site.DisplayName);
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("Add(true, forum.DisplayName, forum.GoogleUrl(query))", code);
        var labels = Regex.Match(code, @"void ShowForumLabels\(.*?\n    }", RegexOptions.Singleline).Value;
        Assert.Contains("ForumHeader.Text = $\"From {name}\"", labels);
        Assert.Contains("ForumBrowserButton.Content = $\"Search {name} in browser\"", labels);
        // The switch stays hidden until there is a forum.
        var shown = SettingsList.All.Single(s => s.Key == nameof(PortaSettings.SearchForum)).ShownWhen!;
        Assert.False(shown(new PortaSettings()));
        Assert.True(shown(new PortaSettings { ForumAddress = "forum.example.com" }));
    }

    [Fact]
    public void The_browser_row_searches_the_forums_threads_through_google()
    {
        var uri = new Uri(Site.GoogleUrl(" garden "));

        Assert.Equal("www.google.com", uri.Host);
        Assert.Equal("site:forum.example.com/threads garden", Uri.UnescapeDataString(uri.Query["?q=".Length..]));
    }

    [Theory]
    [InlineData("forum.example.com", true)]
    [InlineData("example.com", true)]                 // the forum may forward to its main site
    [InlineData("www.example.com", true)]
    [InlineData("elsewhere.example", false)]
    [InlineData("example.com.elsewhere.example", false)]
    public void A_search_redirected_away_from_the_forum_is_refused(string host, bool own)
    {
        Assert.Equal(own, Site.IsOwnHost(host));
    }

    [Fact]
    public void A_one_time_import_fills_in_the_forum_once_and_is_deleted()
    {
        var folder = Directory.CreateTempSubdirectory("porta-forum-").FullName;
        try
        {
            var file = Path.Combine(folder, "forum-import.json");
            File.WriteAllText(file, """{ "SearchForum": true, "ForumAddress": "https://forum.example.com/forums/15/", "ForumName": "Example forum" }""");
            var settings = new PortaSettings();

            Assert.True(SettingsStore.ApplyForumImport(settings, folder));
            Assert.True(settings.SearchForum);
            Assert.Equal("https://forum.example.com/forums/15/", settings.ForumAddress);
            Assert.Equal("Example forum", settings.ForumName);
            Assert.False(File.Exists(file));                                   // used once
            Assert.False(SettingsStore.ApplyForumImport(settings, folder));     // nothing left to take

            // A forum already chosen in Porta is never replaced.
            File.WriteAllText(file, """{ "SearchForum": true, "ForumAddress": "https://other.example.com", "ForumName": "Other" }""");
            Assert.False(SettingsStore.ApplyForumImport(settings, folder));
            Assert.Equal("https://forum.example.com/forums/15/", settings.ForumAddress);
            Assert.False(File.Exists(file));
        }
        finally { Directory.Delete(folder, recursive: true); }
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

        Assert.Equal(ForumSearch.PageKind.Results, ForumSearch.Classify(html, ForumSearch.ParseHtml(html, Site).Count));
    }

    [Fact]
    public void A_no_results_page_with_the_sign_in_box_is_no_results_not_a_login_page()
    {
        var html = $"""
            <html><head><title>Example Forum</title></head><body>{SignInBox}
            <div class="titleBar"><h1>Search Forums</h1></div>
            <div class="importantMessage">No results found.</div>
            </body></html>
            """;

        Assert.Empty(ForumSearch.ParseHtml(html, Site));
        Assert.Equal(ForumSearch.PageKind.NoResults, ForumSearch.Classify(html, 0));
    }

    [Theory]
    [InlineData("<title>Log in | Forum</title>", "<form action=\"login/login\" method=\"post\" class=\"xenForm\" id=\"pageLogin\"><input type=\"password\" name=\"password\" /></form>")]
    [InlineData("<title>Forum</title>", "<div class=\"errorPanel\">You must be logged-in to do that.</div>")]
    public void A_real_login_page_is_a_login_page(string title, string body)
    {
        var html = $"<html><head>{title}</head><body>{body}</body></html>";

        Assert.Equal(ForumSearch.PageKind.Login, ForumSearch.Classify(html, 0));
    }

    [Fact]
    public void A_page_that_is_none_of_these_means_the_markup_changed()
    {
        var html = $"<html><head><title>Forum</title></head><body>{SignInBox}<ul class=\"newLayout\"><li>Garden lanterns</li></ul></body></html>";

        Assert.Equal(ForumSearch.PageKind.Unrecognized, ForumSearch.Classify(html, 0));
        Assert.Equal(ForumSearch.PageKind.Challenge, ForumSearch.Classify("<html><title>Just a moment...</title></html>", 0));
    }

    [Fact]
    public void Searches_are_at_least_ten_seconds_apart()
    {
        var last = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(TimeSpan.FromSeconds(10), ForumSearch.MinGap);
        Assert.Equal(TimeSpan.FromSeconds(7), ForumSearch.WaitBeforeNextRequest(last, last.AddSeconds(3)));
        Assert.Equal(TimeSpan.Zero, ForumSearch.WaitBeforeNextRequest(last, last.AddSeconds(10)));
        Assert.Equal(TimeSpan.Zero, ForumSearch.WaitBeforeNextRequest(DateTime.MinValue, last));   // the first search goes at once
    }
}
