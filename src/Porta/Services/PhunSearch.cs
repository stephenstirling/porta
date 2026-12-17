using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Reads public XenForo search results only. No login, cookies, browser session or scraping of thread contents.
/// If the forum blocks anonymous requests or changes its markup, no preview cards are returned and the
/// existing browser-search fallback remains available. The forum runs XenForo 1: guests may search, results come
/// newest first, and each result is one post (title, snippet, forum, date). At most one search every
/// <see cref="MinGap"/>, so the forum's own flood limit is never reached.
/// </summary>
public static class PhunSearch
{
    private const string ForumHost = "forum.phun.org";
    private const int MaxHtmlBytes = 4 * 1024 * 1024;
    private const int MaxResults = 5;
    private static readonly HttpClient Http = CreateClient();
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan MinGap = TimeSpan.FromSeconds(10);
    private static DateTime _lastRequest = DateTime.MinValue;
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

    /// <summary>
    /// XenForo's search action (not /search/?q=, which only shows the empty form): it runs the search and forwards to
    /// the results page, newest first (o=date), in forum section 15 (nodes[]=15). Used for the browser button too.
    /// </summary>
    public static string BuildSearchUrl(string query) =>
        $"https://{ForumHost}/search/search?keywords={Uri.EscapeDataString(query.Trim())}&o=date&nodes%5B%5D=15";

    /// <summary>How long to wait before the next search may go to the forum: nothing once <see cref="MinGap"/> has passed.</summary>
    public static TimeSpan WaitBeforeNextRequest(DateTime lastRequest, DateTime now)
    {
        var wait = lastRequest + MinGap - now;
        return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
    }

    public static async Task<List<PhunEntry>> SearchAsync(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 3) return [];

        lock (Cache)
        {
            if (Cache.TryGetValue(query, out var hit) && DateTime.UtcNow - hit.At < CacheFor)
                return hit.Results.ToList();
        }

        // Spaced out: a search typed soon after the last one waits (and is cancelled if the typing goes on).
        TimeSpan wait;
        lock (Cache) wait = WaitBeforeNextRequest(_lastRequest, DateTime.UtcNow);
        if (wait > TimeSpan.Zero) await Task.Delay(wait, ct).ConfigureAwait(false);
        lock (Cache) _lastRequest = DateTime.UtcNow;

        try
        {
            // XenForo's search action accepts the query and section filter without needing a session.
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

            switch (Classify(html, results.Count))
            {
                case PageKind.Login: Log.Write("Phun preview unavailable: Phun returned a login page for anonymous search."); break;
                case PageKind.Challenge: Log.Write("Phun preview unavailable: Phun returned an anti-bot challenge."); break;
                case PageKind.NoResults: Log.Write("Phun preview: no forum posts match this search."); break;
                case PageKind.Unrecognized: Log.Write("Phun preview returned no recognized thread results; the forum markup may have changed."); break;
            }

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

    // Kept separate from network access so markup handling can be exercised against made-up XenForo pages.
    public static List<PhunEntry> ParseHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var results = new List<PhunEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = document.DocumentNode.SelectNodes(
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' searchResult ') or " +
            "contains(concat(' ', normalize-space(@class), ' '), ' block-row ') or " +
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
            var links = document.DocumentNode.SelectNodes("//a[contains(@href, 'threads/') or contains(@href, 'posts/')]");
            if (links is not null)
            {
                foreach (var link in links)
                {
                    var row = link.Ancestors().FirstOrDefault(n =>
                        HasClass(n, "searchResult") || HasClass(n, "contentRow") || HasClass(n, "block-row") || HasClass(n, "structItem"))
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
        // XenForo 1 links are relative ("posts/123/", "threads/name.45/"), so no leading slash is required.
        const string Thread = "(contains(@href, 'threads/') or contains(@href, 'posts/'))";
        var preferred = row.SelectSingleNode(
            $".//a[{Thread} and (" +
            "contains(concat(' ', normalize-space(@class), ' '), ' contentRow-title ') or " +
            "contains(concat(' ', normalize-space(@class), ' '), ' PreviewTooltip ') or " +
            "contains(concat(' ', normalize-space(@class), ' '), ' title '))]")
            ?? row.SelectSingleNode($".//h3[contains(concat(' ', normalize-space(@class), ' '), ' title ')]//a[{Thread}]");
        return preferred ?? row.SelectSingleNode($".//a[{Thread}]");
    }

    private static void AddResult(HtmlNode row, HtmlNode link, List<PhunEntry> results, HashSet<string> seen)
    {
        var href = WebUtility.HtmlDecode(link.GetAttributeValue("href", "")).Trim();
        if (!Uri.TryCreate(new Uri($"https://{ForumHost}/"), href, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals(ForumHost, StringComparison.OrdinalIgnoreCase) ||
            !(uri.AbsolutePath.Contains("/threads/", StringComparison.OrdinalIgnoreCase) ||
              uri.AbsolutePath.Contains("/posts/", StringComparison.OrdinalIgnoreCase)))
            return;

        // The thread's prefix label ("Pictures", "Video", ...) isn't part of its title.
        foreach (var prefix in link.SelectNodes(".//span[contains(concat(' ', normalize-space(@class), ' '), ' prefix ')]")?.ToList() ?? [])
            prefix.Remove();
        var title = Clean(link.InnerText);
        if (string.IsNullOrWhiteSpace(title))
            title = Clean(link.GetAttributeValue("title", "")) ?? Clean(link.GetAttributeValue("aria-label", ""));
        if (string.IsNullOrWhiteSpace(title) || title.Length < 3) return;

        var canonical = uri.GetLeftPart(UriPartial.Path);
        if (!seen.Add(canonical)) return;

        // Title, snippet, forum and date only: no member names or pictures.
        var posted = FirstText(row, "u-dt", "DateTime");
        var forum = Clean(row.SelectSingleNode(".//*[contains(concat(' ', normalize-space(@class), ' '), ' meta ')]//a[contains(@href, 'forums/')]")?.InnerText)
                    ?? FirstText(row, "contentRow-fader");
        var snippet = WithoutImageMarkers(FirstText(row, "snippet", "contentRow-snippet", "structItem-snippet", "bbWrapper"));

        results.Add(new PhunEntry
        {
            Title = title,
            Url = uri.AbsoluteUri,
            Posted = posted,
            Forum = forum,
            Snippet = snippet,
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

    /// <summary>Drops the "[IMG]" placeholders the forum puts in snippets where pictures were.</summary>
    private static string? WithoutImageMarkers(string? snippet)
    {
        if (snippet is null) return null;
        var text = System.Text.RegularExpressions.Regex.Replace(snippet, @"\[IMG\]", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim().TrimEnd('.').Trim();
        return text.Length == 0 ? null : text;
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

    public enum PageKind { Results, NoResults, Login, Challenge, Unrecognized }

    /// <summary>
    /// What the forum sent back, for the log. Every page a guest sees has a sign-in box at the top ("Log in or Sign up",
    /// a password field), so that says nothing: a real login page is titled "Log in" or has the sign-in form as the page
    /// itself (pageLogin), or says the search needs signing in. "No results found" is a search that matched nothing.
    /// </summary>
    public static PageKind Classify(string html, int results)
    {
        if (results > 0) return PageKind.Results;
        if (LooksLikeLoginPage(html)) return PageKind.Login;
        if (LooksLikeChallengePage(html)) return PageKind.Challenge;
        if (html.Contains("No results found", StringComparison.OrdinalIgnoreCase)) return PageKind.NoResults;
        return PageKind.Unrecognized;
    }

    private static bool LooksLikeLoginPage(string html) =>
        Regex.IsMatch(html, @"<title>\s*Log in\b", RegexOptions.IgnoreCase) ||
        html.Contains("id=\"pageLogin\"", StringComparison.OrdinalIgnoreCase) ||
        html.Contains("You must be logged-in to do that", StringComparison.OrdinalIgnoreCase);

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
