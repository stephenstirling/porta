namespace Porta.Services;

/// <summary>
/// Search pages on shopping and people sites, opened in the browser. Porta sends nothing itself and reads none of
/// these sites: their terms forbid automated reading, and they block it. Each site's own page does the searching.
/// </summary>
public static class SiteSearch
{
    /// <summary>LinkedIn's all-results page, whose own tabs narrow to People, Companies, Jobs or Posts.</summary>
    public static string LinkedIn(string query) => LinkedInCategory("all", query);

    public static string LinkedInPeople(string query) => LinkedInCategory("people", query);
    public static string LinkedInCompanies(string query) => LinkedInCategory("companies", query);
    public static string LinkedInJobs(string query) =>
        "https://www.linkedin.com/jobs/search/?keywords=" + Uri.EscapeDataString(query.Trim());
    public static string LinkedInPosts(string query) => LinkedInCategory("content", query);

    private static string LinkedInCategory(string category, string query) =>
        $"https://www.linkedin.com/search/results/{category}/?keywords={Uri.EscapeDataString(query.Trim())}";

    public static string Amazon(string query) =>
        "https://www.amazon.com/s?k=" + Uri.EscapeDataString(query.Trim());

    public static string Ebay(string query) =>
        "https://www.ebay.com/sch/i.html?_nkw=" + Uri.EscapeDataString(query.Trim());

    /// <summary>
    /// The Phun forum's threads, through Google limited to the forum: the forum's own search needs an account.
    /// </summary>
    public static string Phun(string query) =>
        "https://www.google.com/search?q=" + Uri.EscapeDataString("site:forum.phun.org/threads " + query.Trim());
}
