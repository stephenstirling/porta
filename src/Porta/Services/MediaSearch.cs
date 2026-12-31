using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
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
/// IMDb title and people previews, and YouTube video previews. Neither site's pages are downloaded (both refuse automated reading):
/// IMDb answers from the suggestion list its own search box uses, which carries posters; YouTube videos are found
/// through Bing's results and then named by YouTube's public oEmbed service, which gives the channel. Neither the
/// IMDb list nor Bing's RSS output is a documented service, so a change on their side shows up as no results.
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
        if (query.Length < 3 || !SearchText.MayGoOnline(query)) return [];
        var cacheKey = provider + "|" + query.ToLowerInvariant();
        if (Cache.TryGetValue(cacheKey, out var cached) && DateTime.UtcNow - cached.At < CacheDuration)
            return cached.Results;

        var results = provider == MediaSearchProvider.Imdb
            ? await ImdbAsync(query, ct).ConfigureAwait(false)
            : await YouTubeAsync(query, ct).ConfigureAwait(false);

        Cache[cacheKey] = (DateTime.UtcNow, results);
        if (Cache.Count > 200)
            foreach (var key in Cache.Keys.Take(40)) Cache.TryRemove(key, out _);
        return results;
    }

    private static async Task<List<MediaSearchResult>> ImdbAsync(string query, CancellationToken ct)
    {
        var url = "https://v3.sg.media-imdb.com/suggestion/x/" + SearchText.ForWeb(query.ToLowerInvariant()) + ".json";
        using var response = await Http.GetAsync(url, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        return ParseImdbSuggestions(json.RootElement);
    }

    /// <summary>
    /// Titles and people from IMDb's suggestion list ("d"), in IMDb's own order, so searching a name shows the person's
    /// profile first and a film title shows the film. Keywords and other entries are skipped.
    /// </summary>
    internal static List<MediaSearchResult> ParseImdbSuggestions(JsonElement root)
    {
        var results = new List<MediaSearchResult>();
        if (!root.TryGetProperty("d", out var items) || items.ValueKind != JsonValueKind.Array) return results;
        foreach (var item in items.EnumerateArray())
        {
            var id = Text(item, "id");
            var name = Text(item, "l");
            if (id is null || name is null) continue;
            var poster = item.TryGetProperty("i", out var image) ? SmallPoster(Text(image, "imageUrl")) : null;
            if (Regex.IsMatch(id, "^tt[0-9]+$", RegexOptions.None, RegexTimeout))
            {
                var year = item.TryGetProperty("y", out var y) && y.TryGetInt32(out var number) ? number.ToString() : null;
                var kind = Text(item, "q") switch { "feature" => "Movie", null => null, var q => char.ToUpper(q[0]) + q[1..] };
                var detail = string.Join(" · ", new[] { year, kind }.Where(part => !string.IsNullOrEmpty(part)));
                results.Add(new MediaSearchResult(name, Text(item, "s") ?? "", $"https://www.imdb.com/title/{id}/",
                    poster, detail.Length > 0 ? detail : "IMDb title"));
            }
            else if (Regex.IsMatch(id, "^nm[0-9]+$", RegexOptions.None, RegexTimeout))
            {
                // "s" is the person's main job and best-known title, e.g. "Actress, <title> (2001-2004)".
                results.Add(new MediaSearchResult(name, Text(item, "s") ?? "", $"https://www.imdb.com/name/{id}/",
                    poster, "IMDb profile"));
            }
            if (results.Count == 4) break;
        }
        return results;
    }

    /// <summary>IMDb's images take their size in the address; a small one loads fast and is all a row shows.</summary>
    internal static string? SmallPoster(string? url) =>
        url is not null && url.StartsWith("https://", StringComparison.Ordinal)
            ? Regex.Replace(url, @"\._V1_[^/]*\.jpg$", "._V1_UY148_.jpg", RegexOptions.None, RegexTimeout)
            : null;

    private static async Task<List<MediaSearchResult>> YouTubeAsync(string query, CancellationToken ct)
    {
        var searchUrl = "https://www.bing.com/search?format=rss&q=" + SearchText.ForWeb(query) + Uri.EscapeDataString(" site:youtube.com/watch");
        using var response = await Http.GetAsync(searchUrl, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        var found = XDocument.Parse(xml).Descendants("item").Take(12)
            .Select(item => (
                Title: WebUtility.HtmlDecode((string?)item.Element("title") ?? "").Trim(),
                Description: WebUtility.HtmlDecode(StripTags((string?)item.Element("description") ?? "")).Trim(),
                Link: ((string?)item.Element("link") ?? "").Trim()))
            .Where(x => x.Title.Length > 0 && ResultUri(x.Link, MediaSearchProvider.YouTube) is not null)
            .DistinctBy(x => x.Link, StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .ToList();

        var named = await Task.WhenAll(found.Select(x => OEmbedAsync(x.Link, ct))).ConfigureAwait(false);
        return found.Select((x, i) => new MediaSearchResult(
                named[i]?.Title ?? CleanTitle(x.Title, " - YouTube"),
                Limit(x.Description, 180),
                x.Link,
                named[i]?.Thumbnail ?? YouTubeThumbnail(ResultUri(x.Link, MediaSearchProvider.YouTube)!),
                named[i]?.Channel ?? "YouTube video"))
            .ToList();
    }

    /// <summary>A video's own title, channel and still from YouTube's public oEmbed service; null when it doesn't answer.</summary>
    private static async Task<(string? Title, string? Channel, string? Thumbnail)?> OEmbedAsync(string videoUrl, CancellationToken ct)
    {
        try
        {
            var url = "https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(videoUrl);
            using var response = await Http.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            var thumbnail = Text(json.RootElement, "thumbnail_url");
            return (Text(json.RootElement, "title"), Text(json.RootElement, "author_name"),
                thumbnail is not null && thumbnail.StartsWith("https://", StringComparison.Ordinal) ? thumbnail : null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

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

    private static string CleanTitle(string title, string suffix) =>
        title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? title[..^suffix.Length].TrimEnd() : title;

    private static string StripTags(string value) => Regex.Replace(value, "<[^>]+>", " ", RegexOptions.None, RegexTimeout);

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..(max - 1)].TrimEnd() + "…";
}
