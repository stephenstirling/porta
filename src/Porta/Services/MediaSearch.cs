using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Porta.Services;

public sealed record MediaSearchResult(
    string Title,
    string Description,
    string Url,
    string? ImageUrl,
    string? Detail);

/// <summary>
/// Lightweight IMDb and Amazon previews from public web search results. Search is performed through
/// Bing's RSS endpoint; result-page metadata is optional enrichment, never required for a result.
/// No account, API key, browser automation, or page scraping is required for the search itself.
/// </summary>
public static class MediaSearch
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly ConcurrentDictionary<string, (DateTime At, List<MediaSearchResult> Results)> Cache = new();
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(3);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; PortaSearch/1.0)");
        return client;
    }

    public static Task<List<MediaSearchResult>> SearchMoviesAsync(string query, CancellationToken ct) =>
        SearchAsync(query, "site:imdb.com/title", "imdb.com", ct);

    public static Task<List<MediaSearchResult>> SearchProductsAsync(string query, CancellationToken ct) =>
        SearchAsync(query, "site:amazon.com", "amazon.com", ct);

    private static async Task<List<MediaSearchResult>> SearchAsync(string query, string qualifier, string allowedHost, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 3) return [];
        var cacheKey = allowedHost + "|" + query.ToLowerInvariant();
        if (Cache.TryGetValue(cacheKey, out var cached) && DateTime.UtcNow - cached.At < CacheDuration)
            return cached.Results;

        var searchUrl = "https://www.bing.com/search?format=rss&q=" + Uri.EscapeDataString(query + " " + qualifier);
        using var response = await Http.GetAsync(searchUrl, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var feed = XDocument.Parse(xml);
        var items = feed.Descendants("item").Take(8).Select(item =>
        {
            var title = WebUtility.HtmlDecode((string?)item.Element("title") ?? "").Trim();
            var description = WebUtility.HtmlDecode(StripTags((string?)item.Element("description") ?? "")).Trim();
            var link = ((string?)item.Element("link") ?? "").Trim();
            return (title, description, link);
        })
        .Where(x => !string.IsNullOrWhiteSpace(x.title) && IsAllowedResultUrl(x.link, allowedHost))
        .DistinctBy(x => x.link, StringComparer.OrdinalIgnoreCase)
        .Take(4)
        .ToList();

        var results = await Task.WhenAll(items.Select(async item =>
        {
            var metadata = await ReadMetadataAsync(item.link, ct).ConfigureAwait(false);
            var title = string.IsNullOrWhiteSpace(metadata.Title) ? item.title : metadata.Title!;
            var description = string.IsNullOrWhiteSpace(metadata.Description) ? item.description : metadata.Description!;
            var detail = allowedHost == "imdb.com"
                ? ExtractMovieDetail(item.title + " " + item.description + " " + description)
                : metadata.Price ?? ExtractPrice(item.title + " " + item.description + " " + description);
            return new MediaSearchResult(title, Limit(description, 180), item.link, metadata.Image, detail);
        })).ConfigureAwait(false);

        var final = results.ToList();
        Cache[cacheKey] = (DateTime.UtcNow, final);
        if (Cache.Count > 150)
            foreach (var key in Cache.Keys.Take(30)) Cache.TryRemove(key, out _);
        return final;
    }

    private static bool IsAllowedResultUrl(string value, string allowedHost) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.Equals(allowedHost, StringComparison.OrdinalIgnoreCase) ||
         uri.Host.EndsWith("." + allowedHost, StringComparison.OrdinalIgnoreCase)) &&
        (allowedHost == "imdb.com"
            ? uri.AbsolutePath.StartsWith("/title/", StringComparison.OrdinalIgnoreCase)
            : uri.AbsolutePath.Contains("/dp/", StringComparison.OrdinalIgnoreCase) ||
              uri.AbsolutePath.Contains("/gp/product/", StringComparison.OrdinalIgnoreCase) ||
              uri.AbsolutePath.Contains("/gp/aw/d/", StringComparison.OrdinalIgnoreCase));

    private static async Task<(string? Title, string? Description, string? Image, string? Price)> ReadMetadataAsync(string url, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is > 1_500_000) return default;
            var html = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (html.Length > 1_500_000) html = html[..1_500_000];
            var tags = Regex.Matches(html, "<meta\\b[^>]*>", RegexOptions.IgnoreCase);
            string? Find(params string[] keys)
            {
                foreach (Match tag in tags)
                {
                    var name = Attribute(tag.Value, "property") ?? Attribute(tag.Value, "name");
                    if (name is null || !keys.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                    var content = Attribute(tag.Value, "content");
                    if (!string.IsNullOrWhiteSpace(content)) return WebUtility.HtmlDecode(content);
                }
                return null;
            }
            var image = Find("og:image", "twitter:image");
            if (!Uri.TryCreate(image, UriKind.Absolute, out var imageUri) || imageUri.Scheme != Uri.UriSchemeHttps) image = null;
            var price = Find("product:price:amount", "og:price:amount", "price");
            var currency = Find("product:price:currency", "og:price:currency");
            if (decimal.TryParse(price, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount))
                price = (currency is null ? "" : currency + " ") + amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            else price = null;
            return (Find("og:title", "twitter:title"), Find("og:description", "description", "twitter:description"), image, price);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or RegexMatchTimeoutException or UriFormatException)
        {
            return default;
        }
    }

    private static string? Attribute(string tag, string name)
    {
        var match = Regex.Match(tag, @"\b" + Regex.Escape(name) + @"\s*=\s*(['""])(.*?)\1", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? match.Groups[2].Value : null;
    }

    private static string StripTags(string value) => Regex.Replace(value, "<[^>]+>", " ");
    private static string Limit(string value, int max) => value.Length <= max ? value : value[..(max - 1)].TrimEnd() + "…";

    private static string? ExtractPrice(string value)
    {
        var match = Regex.Match(value, @"(?:USD\\s*)?\\$\\s?([0-9,]+(?:\\.[0-9]{2})?)", RegexOptions.IgnoreCase);
        return match.Success ? "$" + match.Groups[1].Value : null;
    }

    private static string? ExtractMovieDetail(string value)
    {
        var year = Regex.Match(value, @"\b(?:19|20)\d{2}\b");
        var rating = Regex.Match(value, @"\b([0-9]\.[0-9])\s*/\s*10\b");
        if (year.Success && rating.Success) return year.Value + " · IMDb " + rating.Groups[1].Value + "/10";
        if (year.Success) return year.Value;
        return rating.Success ? "IMDb " + rating.Groups[1].Value + "/10" : "IMDb title";
    }
}
