using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using System.Web;
using System.Xml.Linq;

namespace Porta.Services;

public enum MediaSearchProvider { Imdb, YouTube }

public sealed record MediaSearchResult(
    string Title,
    string Description,
    string Url,
    string? ImageUrl,
    string? Detail);

/// <summary>
/// IMDb title and YouTube video previews, built only from Bing's results for what was typed. One request to Bing
/// per search; the result pages themselves are never fetched, since those sites refuse automated reading.
/// Bing's RSS output is not a documented service, so a change on Bing's side shows up as no results, not an error.
/// </summary>
public static class MediaSearch
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly ConcurrentDictionary<string, (DateTime At, List<MediaSearchResult> Results)> Cache = new();
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; PortaSearch/1.0)");
        return client;
    }

    public static async Task<List<MediaSearchResult>> SearchAsync(string query, MediaSearchProvider provider, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 3) return [];
        var cacheKey = provider + "|" + query.ToLowerInvariant();
        if (Cache.TryGetValue(cacheKey, out var cached) && DateTime.UtcNow - cached.At < CacheDuration)
            return cached.Results;

        var qualifier = provider == MediaSearchProvider.Imdb ? "site:imdb.com/title" : "site:youtube.com/watch";
        var searchUrl = "https://www.bing.com/search?format=rss&q=" + Uri.EscapeDataString(query + " " + qualifier);
        using var response = await Http.GetAsync(searchUrl, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        var results = XDocument.Parse(xml).Descendants("item").Take(12)
            .Select(item => (
                Title: WebUtility.HtmlDecode((string?)item.Element("title") ?? "").Trim(),
                Description: WebUtility.HtmlDecode(StripTags((string?)item.Element("description") ?? "")).Trim(),
                Link: ((string?)item.Element("link") ?? "").Trim()))
            .Where(x => x.Title.Length > 0 && ResultUri(x.Link, provider) is not null)
            .DistinctBy(x => x.Link, StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .Select(x => provider == MediaSearchProvider.Imdb
                ? new MediaSearchResult(CleanTitle(x.Title, " - IMDb"), Limit(x.Description, 180), x.Link, null,
                    MovieDetail(x.Title + " " + x.Description))
                : new MediaSearchResult(CleanTitle(x.Title, " - YouTube"), Limit(x.Description, 180), x.Link,
                    YouTubeThumbnail(ResultUri(x.Link, provider)!), "YouTube video"))
            .ToList();

        Cache[cacheKey] = (DateTime.UtcNow, results);
        if (Cache.Count > 200)
            foreach (var key in Cache.Keys.Take(40)) Cache.TryRemove(key, out _);
        return results;
    }

    /// <summary>The result's address when it is a title or video page on the provider's own site, otherwise null.</summary>
    internal static Uri? ResultUri(string value, MediaSearchProvider provider)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        var host = provider == MediaSearchProvider.Imdb ? "imdb.com" : "youtube.com";
        if (!uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase) &&
            !uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase)) return null;
        var path = uri.AbsolutePath;
        var page = provider == MediaSearchProvider.Imdb
            ? path.StartsWith("/title/", StringComparison.OrdinalIgnoreCase)
            : path.Equals("/watch", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase);
        return page ? uri : null;
    }

    /// <summary>YouTube's own still for a video, from the id in its address; no request to YouTube's page.</summary>
    internal static string? YouTubeThumbnail(Uri uri)
    {
        var id = uri.AbsolutePath.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase)
            ? uri.AbsolutePath["/shorts/".Length..].Trim('/')
            : HttpUtility.ParseQueryString(uri.Query)["v"];
        return id is not null && Regex.IsMatch(id, "^[A-Za-z0-9_-]{11}$", RegexOptions.None, RegexTimeout)
            ? $"https://i.ytimg.com/vi/{id}/mqdefault.jpg"
            : null;
    }

    /// <summary>Year and IMDb rating when Bing's snippet has them.</summary>
    internal static string MovieDetail(string value)
    {
        var year = Regex.Match(value, @"\b(?:19|20)\d{2}\b", RegexOptions.None, RegexTimeout);
        var rating = Regex.Match(value, @"\b([0-9]\.[0-9])\s*/\s*10\b", RegexOptions.None, RegexTimeout);
        if (year.Success && rating.Success) return year.Value + " · IMDb " + rating.Groups[1].Value + "/10";
        if (year.Success) return year.Value;
        return rating.Success ? "IMDb " + rating.Groups[1].Value + "/10" : "IMDb title";
    }

    private static string CleanTitle(string title, string suffix) =>
        title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? title[..^suffix.Length].TrimEnd() : title;

    private static string StripTags(string value) => Regex.Replace(value, "<[^>]+>", " ", RegexOptions.None, RegexTimeout);

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..(max - 1)].TrimEnd() + "…";
}
