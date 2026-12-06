using System.Net;
using System.Text;
using HtmlAgilityPack;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Reads public XenForo search results only. No login, cookies, browser session or scraping of thread contents.
/// If the forum blocks anonymous requests or changes its markup, no preview cards are returned and the
/// existing browser-search fallback remains available.
/// </summary>
public static class PhunSearch
{
    private const string ForumHost = "forum.phun.org";
    private const int MaxHtmlBytes = 4 * 1024 * 1024;
    private const int MaxResults = 5;
    private static readonly HttpClient Http = CreateClient();
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(3);
    private static readonly Dictionary<string, (DateTime At, List<PhunEntry> Results)> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Porta/0.1 (+https://github.com/stephenstirling/porta)");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.8");
        return client;
    }

    public static string BuildSearchUrl(string query) =>
        $"https://{ForumHost}/search/?q={Uri.EscapeDataString(query.Trim())}&o=date&c%5Bnode%5D=15";

    public static async Task<List<PhunEntry>> SearchAsync(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 3) return [];

        lock (Cache)
        {
            if (Cache.TryGetValue(query, out var hit) && DateTime.UtcNow - hit.At < CacheFor)
                return hit.Results.ToList();
        }

        try
        {
            // XenForo's search route accepts the query and node filter without needing a session.
            var url = BuildSearchUrl(query);
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                Log.Write($"Phun preview unavailable: forum returned {(int)response.StatusCode}.");
                return [];
            }

            response.EnsureSuccessStatusCode();
            var finalUri = response.RequestMessage?.RequestUri;
            if (finalUri is null || !IsForumHost(finalUri.Host) || finalUri.Scheme != Uri.UriSchemeHttps)
            {
                Log.Write("Phun preview unavailable: search redirected away from the forum.");
                return [];
            }

            if (response.Content.Headers.ContentLength is > MaxHtmlBytes)
            {
                Log.Write("Phun preview unavailable: search response exceeded the size limit.");
                return [];
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxHtmlBytes)
                {
                    Log.Write("Phun preview unavailable: search response exceeded the size limit.");
                    return [];
                }
                buffer.Write(chunk, 0, read);
            }

            var html = DecodeHtml(buffer.ToArray(), response.Content.Headers.ContentType?.CharSet);
            var results = ParseHtml(html);

            if (results.Count == 0 && LooksLikeLoginPage(html))
                Log.Write("Phun preview unavailable: Phun returned a login page for anonymous search.");
            else if (results.Count == 0 && LooksLikeChallengePage(html))
                Log.Write("Phun preview unavailable: Phun returned an anti-bot challenge.");
            else if (results.Count == 0)
                Log.Write("Phun preview returned no recognized thread results; the forum markup may have changed.");

            lock (Cache)
            {
                if (Cache.Count >= 100) Cache.Clear();
                Cache[query] = (DateTime.UtcNow, results.ToList());
            }

            return results;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                       or InvalidOperationException or UriFormatException)
        {
            Log.Write("Phun preview request failed: " + ex.Message);
            return [];
        }
    }

    // Kept separate from network access so markup handling can be exercised against saved XenForo fixtures.
    internal static List<PhunEntry> ParseHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var results = new List<PhunEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = document.DocumentNode.SelectNodes(
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' block-row ') or " +
            "contains(concat(' ', normalize-space(@class), ' '), ' structItem ')]");

        if (rows is not null)
        {
            foreach (var row in rows)
            {
                var link = FindThreadLink(row);
                if (link is not null) AddResult(row, link, results, seen);
                if (results.Count >= MaxResults) return results;
            }
        }

        // Older XenForo themes do not always wrap search results in the standard row classes.
        if (results.Count < MaxResults)
        {
            var links = document.DocumentNode.SelectNodes("//a[contains(@href, '/threads/')]");
            if (links is not null)
            {
                foreach (var link in links)
                {
                    var row = link.Ancestors().FirstOrDefault(n =>
                        HasClass(n, "contentRow") || HasClass(n, "block-row") || HasClass(n, "structItem"))
                        ?? link.ParentNode;
                    if (row is not null) AddResult(row, link, results, seen);
                    if (results.Count >= MaxResults) break;
                }
            }
        }

        return results;
    }

    private static HtmlNode? FindThreadLink(HtmlNode row)
    {
        var preferred = row.SelectSingleNode(
            ".//a[contains(@href, '/threads/') and (" +
            "contains(concat(' ', normalize-space(@class), ' '), ' contentRow-title ') or " +
            "contains(concat(' ', normalize-space(@class), ' '), ' PreviewTooltip ') or " +
            "contains(concat(' ', normalize-space(@class), ' '), ' title '))]");
        return preferred ?? row.SelectSingleNode(".//a[contains(@href, '/threads/')]");
    }

    private static void AddResult(HtmlNode row, HtmlNode link, List<PhunEntry> results, HashSet<string> seen)
    {
        var href = WebUtility.HtmlDecode(link.GetAttributeValue("href", "")).Trim();
        if (!Uri.TryCreate(new Uri($"https://{ForumHost}/"), href, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals(ForumHost, StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.Contains("/threads/", StringComparison.OrdinalIgnoreCase))
            return;

        var title = Clean(link.InnerText);
        if (string.IsNullOrWhiteSpace(title))
            title = Clean(link.GetAttributeValue("title", "")) ?? Clean(link.GetAttributeValue("aria-label", ""));
        if (string.IsNullOrWhiteSpace(title) || title.Length < 3) return;

        var canonical = uri.GetLeftPart(UriPartial.Path);
        if (!seen.Add(canonical)) return;

        var image = row.SelectSingleNode(".//img");
        var thumbnail = new[]
            {
                image?.GetAttributeValue("data-src", null),
                image?.GetAttributeValue("data-lazy-src", null),
                image?.GetAttributeValue("data-original", null),
                image?.GetAttributeValue("src", null),
                FirstSrcSetUrl(image?.GetAttributeValue("srcset", null))
            }
            .Select(NormalizeImageUrl)
            .FirstOrDefault(value => value is not null);

        var author = FirstText(row, "username", "contentRow-minor", "structItem-minor");
        var posted = FirstText(row, "u-dt", "DateTime");
        var forum = FirstText(row, "contentRow-fader", "structItem-minor");
        var replies = FirstText(row, "pairs", "structItem-cell--meta");
        var snippet = FirstText(row, "contentRow-snippet", "structItem-snippet", "bbWrapper");

        results.Add(new PhunEntry
        {
            Title = title,
            Url = uri.AbsoluteUri,
            Author = author,
            Posted = posted,
            Forum = forum,
            Replies = replies,
            Snippet = snippet,
            ThumbnailUrl = thumbnail
        });
    }

    private static string? FirstText(HtmlNode row, params string[] classes)
    {
        foreach (var className in classes)
        {
            var node = row.SelectSingleNode(
                $".//*[contains(concat(' ', normalize-space(@class), ' '), ' {className} ')]");
            var value = Clean(node?.InnerText);
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    private static string? NormalizeImageUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return null;

        value = WebUtility.HtmlDecode(value.Trim());
        if (value.StartsWith("//", StringComparison.Ordinal)) value = "https:" + value;
        if (!Uri.TryCreate(new Uri($"https://{ForumHost}/"), value, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !IsForumHost(uri.Host))
            return null;
        return uri.AbsoluteUri;
    }

    private static string? FirstSrcSetUrl(string? srcSet)
    {
        if (string.IsNullOrWhiteSpace(srcSet)) return null;
        return srcSet.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .FirstOrDefault(part => !string.IsNullOrWhiteSpace(part));
    }

    private static bool IsForumHost(string host) =>
        host.Equals("phun.org", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".phun.org", StringComparison.OrdinalIgnoreCase);

    private static bool HasClass(HtmlNode node, string name) =>
        node.GetAttributeValue("class", "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(name, StringComparer.OrdinalIgnoreCase);

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return System.Text.RegularExpressions.Regex.Replace(HtmlEntity.DeEntitize(value), @"\s+", " ").Trim();
    }

    private static bool LooksLikeLoginPage(string html) =>
        html.Contains("login_form", StringComparison.OrdinalIgnoreCase) ||
        html.Contains("Log in or Sign up", StringComparison.OrdinalIgnoreCase) ||
        (html.Contains("login", StringComparison.OrdinalIgnoreCase) && html.Contains("name=", StringComparison.OrdinalIgnoreCase));

    private static bool LooksLikeChallengePage(string html) =>
        html.Contains("Just a moment", StringComparison.OrdinalIgnoreCase) ||
        html.Contains("Attention Required", StringComparison.OrdinalIgnoreCase) ||
        html.Contains("cf-chl-", StringComparison.OrdinalIgnoreCase);

    private static string DecodeHtml(byte[] bytes, string? charset)
    {
        var encoding = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try { encoding = Encoding.GetEncoding(charset.Trim('"', '\'')); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { }
        }
        return encoding.GetString(bytes);
    }
}
