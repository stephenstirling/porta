using Xunit;
using Porta.Models;
using Porta.Services;

namespace Porta.Tests;

public sealed class SearchQualityTests
{
    [Fact]
    public void Glass_appearance_defaults_are_centralized_and_valid()
    {
        var settings = new PortaSettings();

        Assert.Equal(PortaSettings.DefaultGlassStrength, settings.GlassStrength);
        Assert.Equal(PortaSettings.DefaultGlassOpacity, settings.GlassOpacity);
        Assert.Equal(PortaSettings.DefaultGlassTint, settings.GlassTint);
        Assert.InRange(settings.GlassStrength, 0, 100);
        Assert.InRange(settings.GlassOpacity, 5, 65);
    }

    [Theory]
    [InlineData("vsc", "Visual Studio Code")]
    [InlineData("calc", "Calculator")]
    [InlineData("pokemon", "Pokémon")]
    [InlineData("code visual", "Visual Studio Code")]
    [InlineData("calculater", "Calculator")]
    public void App_search_finds_expected_forgiving_matches(string query, string expected)
    {
        var apps = new[]
        {
            new AppEntry { Id = "other", Name = "Control Center" },
            new AppEntry { Id = "target", Name = expected },
            new AppEntry { Id = "unrelated", Name = "Unrelated App" }
        };

        var results = SearchService.Rank(apps, query);

        Assert.Contains(results, app => app.Name == expected);
        Assert.DoesNotContain(results, app => app.Name == "Unrelated App");
    }

    [Fact]
    public void App_search_does_not_match_letters_scattered_across_words()
    {
        var apps = new[]
        {
            new AppEntry { Id = "control", Name = "Control Center" },
            new AppEntry { Id = "notes", Name = "Notepad" }
        };

        var results = SearchService.Rank(apps, "note");

        Assert.Contains(results, app => app.Name == "Notepad");
        Assert.DoesNotContain(results, app => app.Name == "Control Center");
    }

    [Fact]
    public void Shared_ranking_orders_exact_matches_before_partial_matches()
    {
        var results = SearchCoordinator.Rank(
            new[] { "Visual Studio", "Visual Studio Code", "Code Visual Studio" },
            "Visual Studio",
            value => value);

        Assert.Equal("Visual Studio", results[0]);
    }

    [Fact]
    public void Shared_ranking_collapses_duplicate_identities_after_scoring()
    {
        var candidates = new[]
        {
            new Candidate("weak label", "same", new[] { "calculat" }),
            new Candidate("Calculator", "same", Array.Empty<string>()),
            new Candidate("Calculator Plus", "other", Array.Empty<string>())
        };

        var results = SearchCoordinator.Rank(
            candidates, "calculator", item => item.Name,
            aliases: item => item.Aliases,
            identity: item => item.Id);

        Assert.Equal(2, results.Count);
        Assert.Equal("Calculator", results[0].Name);
        Assert.Single(results.Where(item => item.Id == "same"));
    }

    [Fact]
    public void Shared_ranking_returns_empty_for_blank_query_or_zero_limit()
    {
        var candidates = new[] { "Calculator" };

        Assert.Empty(SearchCoordinator.Rank(candidates, " ", value => value));
        Assert.Empty(SearchCoordinator.Rank(candidates, "calc", value => value, max: 0));
    }

    [Theory]
    [InlineData("Google", "https://www.google.com/search?q=hello%20world")]
    [InlineData("Bing", "https://www.bing.com/search?q=hello%20world")]
    [InlineData("DuckDuckGo", "https://duckduckgo.com/?q=hello%20world")]
    public void Web_search_builds_encoded_provider_urls(string engine, string expected)
    {
        Assert.Equal(expected, WebSearch.UrlFor(engine, " hello world "));
    }

    [Fact]
    public void Unknown_web_engine_falls_back_to_google()
    {
        Assert.Equal(WebSearch.UrlFor("Google", "porta"), WebSearch.UrlFor("unknown", "porta"));
    }

    [Theory]
    [InlineData("People", "https://www.linkedin.com/search/results/people/?keywords=Jane%20Example")]
    [InlineData("Companies", "https://www.linkedin.com/search/results/companies/?keywords=Jane%20Example")]
    [InlineData("Jobs", "https://www.linkedin.com/jobs/search/?keywords=Jane%20Example")]
    [InlineData("Posts", "https://www.linkedin.com/search/results/content/?keywords=Jane%20Example")]
    public void LinkedIn_category_search_builds_encoded_provider_urls(string category, string expected)
    {
        var actual = category switch
        {
            "People" => SiteSearch.LinkedInPeople(" Jane Example "),
            "Companies" => SiteSearch.LinkedInCompanies(" Jane Example "),
            "Jobs" => SiteSearch.LinkedInJobs(" Jane Example "),
            "Posts" => SiteSearch.LinkedInPosts(" Jane Example "),
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("All", "https://www.linkedin.com/search/results/all/?keywords=Jane%20Example")]
    [InlineData("people", "https://www.linkedin.com/search/results/people/?keywords=Jane%20Example")]
    [InlineData("Jobs", "https://www.linkedin.com/jobs/search/?keywords=Jane%20Example")]
    [InlineData("nonsense", "https://www.linkedin.com/search/results/all/?keywords=Jane%20Example")]
    [InlineData(null, "https://www.linkedin.com/search/results/all/?keywords=Jane%20Example")]
    public void LinkedIn_row_opens_the_chosen_area_and_falls_back_to_all(string? area, string expected)
    {
        Assert.Equal(expected, SiteSearch.LinkedInFor(area, " Jane Example "));
    }

    [Fact]
    public void LinkedIn_search_area_defaults_to_all()
    {
        Assert.Equal("All", new PortaSettings().LinkedInSearchArea);
    }

    [Fact]
    public void Phun_search_url_encodes_query_and_applies_forum_filter()
    {
        var uri = new Uri(PhunSearch.BuildSearchUrl("Hilary Duff pregnant"));

        Assert.Equal("forum.phun.org", uri.Host);
        Assert.Equal("/search/", uri.AbsolutePath);
        Assert.Contains("q=Hilary%20Duff%20pregnant", uri.Query);
        Assert.Contains("o=date", uri.Query);
        Assert.Contains("c%5Bnode%5D=15", uri.Query);
    }

    private sealed record Candidate(string Name, string Id, string[] Aliases);
}
