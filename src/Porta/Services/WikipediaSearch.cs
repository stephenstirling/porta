using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Porta.Services;

public sealed record WikiResult(string Title, string? Description, string Url, string? ThumbnailUrl, bool IsDisambiguation = false);

/// <summary>
/// Wikipedia articles for search, from Wikimedia's REST title search on the Wikipedia that matches the
/// Windows display language (English if that has none). Online; Settings can turn it off.
/// </summary>
public static class WikipediaSearch
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);
    private static readonly Dictionary<string, (DateTime At, List<WikiResult> Results)> Cache = [];

    /// <summary>Why the last lookup failed, for diagnosis; search itself stays quiet.</summary>
    public static string? LastError { get; private set; }

    /// <summary>The same client (and User-Agent) for article pictures.</summary>
    internal static HttpClient Client => Http;

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        // Wikimedia asks every client to identify itself with a way to reach its author.
        var version = typeof(WikipediaSearch).Assembly.GetName().Version?.ToString(3) ?? "0";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Porta/{version} (https://github.com/stephenstirling/porta)");
        return http;
    }

    /// <summary>Two- or three-letter Wikipedia language code from the Windows display language.</summary>
    public static string Language
    {
        get
        {
            var code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return code.Length is 2 or 3 && code.All(char.IsAsciiLetterLower) && code != "iv" ? code : "en";
        }
    }

    /// <summary>Up to 3 articles. Empty on no network, timeouts or errors. Throws only when cancelled.</summary>
    public static async Task<List<WikiResult>> SearchAsync(string query, CancellationToken ct, bool pictures = false)
    {
        if (!SearchText.MayGoOnline(query)) return [];
        var lang = Language;
        var results = await SearchSiteAsync(lang, query, pictures, ct).ConfigureAwait(false);
        if ((results is null || results.Count == 0) && lang != "en")
            results = await SearchSiteAsync("en", query, pictures, ct).ConfigureAwait(false);
        return results ?? [];
    }

    private static async Task<List<WikiResult>?> SearchSiteAsync(string lang, string query, bool pictures, CancellationToken ct)
    {
        var key = lang + "|" + (pictures ? "p|" : "t|") + query.Trim().ToLowerInvariant();
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < CacheFor) return hit.Results;
        }

        try
        {
            // Title search matches the start of article titles, so "wardogs" finds nothing for "War Dogs (2016 film)".
            // When it comes back empty, Wikipedia's full-text search (spelling, spacing and word order forgiven) is asked.
            var q = SearchText.ForWeb(query);
            var response = await Http.GetFromJsonAsync<SearchResponse>($"https://{lang}.wikipedia.org/w/rest.php/v1/search/title?q={q}&limit=3", ct).ConfigureAwait(false);
            if (response?.Pages is not { Count: > 0 })
                response = await Http.GetFromJsonAsync<SearchResponse>($"https://{lang}.wikipedia.org/w/rest.php/v1/search/page?q={q}&limit=3", ct).ConfigureAwait(false);
            var results = (response?.Pages ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p.Title) && !string.IsNullOrWhiteSpace(p.Key))
                .Select(p => new WikiResult(
                    p.Title!,
                    string.IsNullOrWhiteSpace(p.Description) ? null : p.Description,
                    $"https://{lang}.wikipedia.org/wiki/{Uri.EscapeDataString(p.Key!)}",
                    pictures ? Absolute(p.Thumbnail?.Url) : null))
                .ToList();

            // Disambiguation pages ("Python: topics referred to by the same term") go after real articles.
            // The same request also asks for each article's picture (96 px) when pictures are on.
            var (disambiguation, thumbnails, wikidata) = await DisambiguationTitlesAsync(lang, results, pictures, ct).ConfigureAwait(false);

            // Articles with no picture of their own: their Wikidata item's image, logo or poster (one request for all).
            var missing = results
                .Where(r => !disambiguation.Contains(r.Title) && PictureOrNull(thumbnails.GetValueOrDefault(r.Title) ?? r.ThumbnailUrl) is null)
                .Select(r => wikidata.GetValueOrDefault(r.Title))
                .OfType<string>().Distinct().ToList();
            if (pictures && missing.Count > 0)
            {
                var fromWikidata = await WikidataPicturesAsync(missing, ct).ConfigureAwait(false);
                foreach (var (title, id) in wikidata)
                    if (fromWikidata.TryGetValue(id, out var picture)) thumbnails.TryAdd(title, picture);
            }

            results = results
                .Select(r => r with
                {
                    ThumbnailUrl = PictureOrNull(thumbnails.GetValueOrDefault(r.Title) ?? r.ThumbnailUrl),
                    IsDisambiguation = disambiguation.Contains(r.Title),
                })
                .OrderBy(r => r.IsDisambiguation).ToList(); // stable: keeps the rest in order
            lock (Cache)
            {
                if (Cache.Count > 200) Cache.Clear();
                Cache[key] = (DateTime.UtcNow, results);
            }
            LastError = null;
            return results;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // a newer search replaced this one
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            LastError = $"{lang}.wikipedia.org: {ex.GetType().Name}: {ex.Message}";
            Log.Write("Wikipedia search failed: " + LastError);
            return null;
        }
    }

    /// <summary>
    /// Which of these articles are disambiguation pages, from their "disambiguation" page property (one small
    /// request, which also asks for 96 px pictures when <paramref name="pictures"/> is on). If that fails, falls
    /// back to the title or the standard English description, and the pictures from the search itself.
    /// </summary>
    private static async Task<(HashSet<string> Disambiguation, Dictionary<string, string> Thumbnails, Dictionary<string, string> Wikidata)> DisambiguationTitlesAsync(
        string lang, List<WikiResult> results, bool pictures, CancellationToken ct)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var thumbnails = new Dictionary<string, string>(StringComparer.Ordinal);
        var wikidata = new Dictionary<string, string>(StringComparer.Ordinal); // article title -> its Wikidata item
        if (results.Count == 0) return (found, thumbnails, wikidata);
        try
        {
            var titles = string.Join("|", results.Select(r => r.Title));
            var url = $"https://{lang}.wikipedia.org/w/api.php?action=query&prop=pageprops{(pictures ? "|pageimages" : "")}&ppprop=disambiguation{(pictures ? "|wikibase_item" : "")}" +
                      (pictures ? "&piprop=thumbnail&pithumbsize=96&pilicense=any" : "") +
                      $"&redirects=1&format=json&formatversion=2&titles={Uri.EscapeDataString(titles)}";
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct).ConfigureAwait(false));
            if (doc.RootElement.TryGetProperty("query", out var query) && query.TryGetProperty("pages", out var pages))
            {
                foreach (var page in pages.EnumerateArray())
                {
                    if (page.TryGetProperty("pageprops", out var props) && props.TryGetProperty("disambiguation", out _) &&
                        page.TryGetProperty("title", out var title) && title.GetString() is { } t)
                        found.Add(t);
                    if (pictures && page.TryGetProperty("title", out var pt) && pt.GetString() is { } pageTitle &&
                        page.TryGetProperty("thumbnail", out var thumb) && thumb.TryGetProperty("source", out var source) &&
                        source.GetString() is { } picture)
                        thumbnails[pageTitle] = picture;
                    if (pictures && page.TryGetProperty("title", out var wt) && wt.GetString() is { } itemTitle &&
                        page.TryGetProperty("pageprops", out var itemProps) && itemProps.TryGetProperty("wikibase_item", out var item) &&
                        item.GetString() is { } id)
                        wikidata[itemTitle] = id;
                }
            }
            return (found, thumbnails, wikidata);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            foreach (var r in results)
            {
                if (r.Title.EndsWith("(disambiguation)", StringComparison.OrdinalIgnoreCase) ||
                    r.Description == "Topics referred to by the same term")
                    found.Add(r.Title);
            }
            return (found, thumbnails, wikidata);
        }
    }

    /// <summary>Wikidata's picture properties, in the order they're tried: image, logo, poster.</summary>
    private static readonly string[] WikidataPictureProperties = ["P18", "P154", "P3383"];

    /// <summary>
    /// Pictures from Wikidata for articles that have none of their own: one wbgetentities request for all of them.
    /// Each item's image, else its logo, else its poster, as a 120 px Wikimedia Commons thumbnail (Wikimedia only serves
    /// its standard thumbnail sizes, and 120 is the one just above a row's picture box). Quiet on failure.
    /// </summary>
    private static async Task<Dictionary<string, string>> WikidataPicturesAsync(List<string> ids, CancellationToken ct)
    {
        try
        {
            var url = "https://www.wikidata.org/w/api.php?action=wbgetentities&props=claims&format=json&ids=" +
                      Uri.EscapeDataString(string.Join("|", ids.Take(10)));
            return WikidataPictures(await Http.GetStringAsync(url, ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            Log.Write("no Wikidata pictures: " + ex.Message);
            return [];
        }
    }

    /// <summary>Item id -> picture, from a wbgetentities answer (kept apart from the network for tests).</summary>
    public static Dictionary<string, string> WikidataPictures(string json, int width = 120)
    {
        var pictures = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("entities", out var entities)) return pictures;
        foreach (var entity in entities.EnumerateObject())
        {
            if (!entity.Value.TryGetProperty("claims", out var claims)) continue;
            foreach (var property in WikidataPictureProperties)
            {
                if (!claims.TryGetProperty(property, out var values) || values.GetArrayLength() == 0) continue;
                var value = values[0].GetProperty("mainsnak");
                if (value.TryGetProperty("datavalue", out var data) && data.TryGetProperty("value", out var file) &&
                    file.ValueKind == JsonValueKind.String && CommonsThumbnail(file.GetString()!, width) is { } picture)
                {
                    pictures[entity.Name] = picture;
                    break;
                }
            }
        }
        return pictures;
    }

    /// <summary>
    /// The thumbnail link for a Wikimedia Commons file, built the way Commons stores it (folders from the MD5 of the
    /// file name), on upload.wikimedia.org, so no extra request is needed. Null for kinds with no simple thumbnail.
    /// </summary>
    public static string? CommonsThumbnail(string fileName, int width)
    {
        var name = fileName.Trim().Replace(' ', '_');
        if (name.Length == 0) return null;
        name = char.ToUpperInvariant(name[0]) + name[1..]; // Commons file names start with a capital
        var ext = Path.GetExtension(name).ToLowerInvariant();
        var suffix = ext switch
        {
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" => "",
            ".svg" => ".png", // vector files come back as PNG
            _ => null,         // PDF, TIFF, video... no simple thumbnail
        };
        if (suffix is null) return null;
        var hash = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(name)));
        var escaped = Uri.EscapeDataString(name);
        return PictureOrNull($"https://upload.wikimedia.org/wikipedia/commons/thumb/{hash[0]}/{hash[..2]}/{escaped}/{width}px-{escaped}{suffix}");
    }

    private static readonly Dictionary<string, string?> FallbackCache = [];

    /// <summary>The width of the thumbnails Battle.net rows ask for: a standard Wikimedia size, sharp when filling a 92 px box on a high-DPI screen.</summary>
    private const int BattleNetThumbWidth = 250;

    /// <summary>
    /// A picture for one article the main request found none for. One small request to the article's REST
    /// summary. Disambiguation pages and articles that really have no picture give null. The link goes through
    /// the same rule as every other picture: rewritten to https://upload.wikimedia.org, anything else dropped.
    /// Silent on any failure, including offline.
    /// </summary>
    public static async Task<string?> FallbackPictureAsync(string articleUrl, CancellationToken ct, int thumbWidth = 120)
    {
        var cacheKey = thumbWidth + "|" + articleUrl;
        lock (FallbackCache)
        {
            if (FallbackCache.TryGetValue(cacheKey, out var known)) return known;
        }
        try
        {
            if (!Uri.TryCreate(articleUrl, UriKind.Absolute, out var article) || article.Scheme != Uri.UriSchemeHttps ||
                !article.Host.EndsWith(".wikipedia.org", StringComparison.OrdinalIgnoreCase) ||
                !article.AbsolutePath.StartsWith("/wiki/", StringComparison.Ordinal))
                return null;

            var summaryUrl = $"https://{article.Host}/api/rest_v1/page/summary/{article.AbsolutePath["/wiki/".Length..]}";
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(summaryUrl, ct).ConfigureAwait(false));
            var root = doc.RootElement;

            string? picture = null;
            if (!(root.TryGetProperty("type", out var type) && type.GetString() == "disambiguation") &&
                root.TryGetProperty("thumbnail", out var thumb) && thumb.TryGetProperty("source", out var source))
                picture = SmallPicture(source.GetString(), thumb.TryGetProperty("width", out var w) && w.TryGetInt32(out var width) ? width : 0, thumbWidth);

            lock (FallbackCache)
            {
                if (FallbackCache.Count > 200) FallbackCache.Clear();
                FallbackCache[cacheKey] = picture;
            }
            return picture;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or UriFormatException)
        {
            Log.Write("no fallback Wikipedia picture: " + ex.Message);
            return null; // not remembered, so a later search can try again
        }
    }

    /// <summary>
    /// The summary's picture can be the full-size original. A 120 px thumbnail of the same file is asked for
    /// instead (unless the file is smaller than that), so rows never download a big image.
    /// </summary>
    private static string? SmallPicture(string? url, int width, int thumbWidth = 120)
    {
        var picture = PictureOrNull(url);
        if (picture is null) return null;
        var path = new Uri(picture).AbsolutePath; // /wikipedia/<project>/<h>/<hh>/<File.ext> for an original
        if (path.Contains("/thumb/", StringComparison.Ordinal) || width is > 0 && width < thumbWidth) return picture;

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries); // wikipedia, project, h, hh, File.ext
        if (parts.Length != 5) return null;
        var file = parts[4];
        var ext = Path.GetExtension(file).ToLowerInvariant();
        var thumbName = ext switch
        {
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" => $"{thumbWidth}px-{file}",
            ".svg" => $"{thumbWidth}px-{file}.png", // vector files come back as PNG
            _ => null,                     // PDF, TIFF, video... no simple thumbnail: keep the letter tile
        };
        return thumbName is null
            ? null
            : PictureOrNull($"https://upload.wikimedia.org/wikipedia/{parts[1]}/thumb/{parts[2]}/{parts[3]}/{file}/{thumbName}");
    }

    private static readonly Dictionary<string, string?> TitlePictures = [];

    /// <summary>
    /// The lead picture link for each of these English Wikipedia article titles (null when an article has none), in
    /// one request: the same pageimages lookup as the search rows (pilicense=any, so non-free covers and logos count),
    /// following redirects such as "Overwatch 2", and the article summary for any title it found nothing for. Every link
    /// goes through <see cref="WikiPictureCache.Normalize"/>: https://upload.wikimedia.org only. Answers are kept for the
    /// session. Returns null when the request failed (offline), so the caller can try again later.
    /// </summary>
    public static async Task<Dictionary<string, string?>?> PicturesForTitlesAsync(IEnumerable<string> titles, CancellationToken ct)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        var missing = new List<string>();
        lock (TitlePictures)
        {
            foreach (var title in titles.Distinct(StringComparer.Ordinal))
            {
                if (TitlePictures.TryGetValue(title, out var known)) result[title] = known;
                else missing.Add(title);
            }
        }
        if (missing.Count == 0) return result;

        try
        {
            var url = "https://en.wikipedia.org/w/api.php?action=query&prop=pageimages&piprop=thumbnail&pithumbsize=" + BattleNetThumbWidth + "&pilicense=any" +
                      "&redirects=1&format=json&formatversion=2&titles=" + Uri.EscapeDataString(string.Join("|", missing));
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct).ConfigureAwait(false));
            var query = doc.RootElement.GetProperty("query");

            // A requested title may be tidied ("normalized") and then redirected before it reaches its page.
            var moved = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in new[] { "normalized", "redirects" })
                if (query.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var m in list.EnumerateArray())
                        if (m.TryGetProperty("from", out var from) && m.TryGetProperty("to", out var to) && from.GetString() is { } f && to.GetString() is { } t)
                            moved[f] = t;

            var pictures = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var page in query.GetProperty("pages").EnumerateArray())
                if (page.TryGetProperty("title", out var pt) && pt.GetString() is { } pageTitle)
                    pictures[pageTitle] = page.TryGetProperty("thumbnail", out var thumb) && thumb.TryGetProperty("source", out var source)
                        ? PictureOrNull(source.GetString())
                        : null;

            foreach (var title in missing)
            {
                var final = title;
                for (int hops = 0; hops < 3 && moved.TryGetValue(final, out var next); hops++) final = next;
                result[title] = pictures.GetValueOrDefault(final);
            }

            // Nothing from pageimages: ask the article's own summary, as search rows do.
            foreach (var title in missing.Where(t => result[t] is null))
                result[title] = await FallbackPictureAsync("https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')), ct, BattleNetThumbWidth).ConfigureAwait(false);

            lock (TitlePictures)
            {
                if (TitlePictures.Count > 200) TitlePictures.Clear();
                foreach (var title in missing) TitlePictures[title] = result[title];
            }
            LastError = null;
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or NotSupportedException)
        {
            LastError = $"en.wikipedia.org: {ex.GetType().Name}: {ex.Message}";
            Log.Write("Wikipedia pictures for Battle.net failed: " + LastError);
            return null;
        }
    }

    /// <summary>Only https://upload.wikimedia.org pictures are ever passed on.</summary>
    private static string? PictureOrNull(string? url) => WikiPictureCache.Normalize(url);

    /// <summary>Thumbnails come as protocol-relative links ("//thumb.wikimedia.org/…").</summary>
    private static string? Absolute(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null : url.StartsWith("//") ? "https:" + url : url;

    private sealed record SearchResponse([property: JsonPropertyName("pages")] List<Page>? Pages);

    private sealed record Page(
        [property: JsonPropertyName("key")] string? Key,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("description")] string? Description,
        [property: JsonPropertyName("thumbnail")] Thumb? Thumbnail);

    private sealed record Thumb([property: JsonPropertyName("url")] string? Url);
}
