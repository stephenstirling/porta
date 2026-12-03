namespace Porta.Services;

/// <summary>Public LinkedIn search URL construction. Porta opens these in the user's browser and does not scrape profiles.</summary>
public static class LinkedInSearch
{
    public enum SearchScope { People, Companies, Jobs, Posts }

    public sealed record ScopeOption(SearchScope Scope, string Label);

    public static readonly ScopeOption[] Scopes =
    [
        new(SearchScope.People, "People"),
        new(SearchScope.Companies, "Companies"),
        new(SearchScope.Jobs, "Jobs"),
        new(SearchScope.Posts, "Posts"),
    ];

    /// <summary>Builds a public LinkedIn search URL. The browser handles sign-in and access restrictions.</summary>
    public static string UrlFor(SearchScope scope, string query)
    {
        var keywords = Uri.EscapeDataString(query.Trim());
        var path = scope switch
        {
            SearchScope.People => "search/results/people/",
            SearchScope.Companies => "search/results/companies/",
            SearchScope.Jobs => "jobs/search/",
            SearchScope.Posts => "search/results/content/",
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        return $"https://www.linkedin.com/{path}?keywords={keywords}";
    }
}
