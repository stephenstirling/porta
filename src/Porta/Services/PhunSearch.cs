using System.Net;
using System.Text;
using HtmlAgilityPack;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Reads only the public XenForo search-result page. If Phun requires a login, blocks the request, or changes its
/// markup, the lookup returns no cards and Porta's existing browser-search row remains available.
/// </summary>
public static class PhunSearch
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(3);
    private static readonly Dictionary<string, (DateTime At, List<PhunEntry> Results)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private const int MaxHtmlBytes = 4 * 1024 * 1024;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(7) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Porta/0.1 (https://github.com/stephenstirling/porta)");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        return client;
    }

    public static async Task<List<PhunEntry>> SearchAsync(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 3) return [];
        lock (Cache)
        {
            if (Cache.TryGetValue(query, out var hit) && DateTime.UtcNow - hit.At < CacheFor) return hit.Results;
        }

        try
        {
            var url = "https://forum.phun.org/search/?" +
                      "q=" + Uri.EscapeDataString(query) + "&o=date&c%5Bnode%5D=15";
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return [];
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri is not { Scheme: "https", Host: "forum.phun.org" }) return [];
            if (response.Content.Headers.ContentLength > MaxHtmlBytes) return [];

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxHtmlBytes) return [];
                buffer.Write(chunk, 0, read);
            }

            var html = Encoding.UTF8.GetString(buffer.ToArray());
            var document = new HtmlDocument();
            document.LoadHtml(html);
            var results = Parse(document);
            lock (Cache)
            {
                if (Cache.Count > 100) Cache.Clear();
                Cache[query] = (DateTime.UtcNow, results);
            }
            return results;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException)
        {
            Log.Write("Phun search unavailable: " + ex.Message);
            return [];
        }
    }

    private static List<PhunEntry> Parse(HtmlDocument document)
    {
        var results = new List<PhunEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var links = document.DocumentNode.SelectNodes("//a[contains(@href, '/threads/')]");
        if (links is null) return results;

        foreach (var link in links)
        {
            var href = WebUtility.HtmlDecode(link.GetAttributeValue("href", "")).Trim();
            if (!Uri.TryCreate(new Uri("https://forum.phun.org/"), href, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                !uri.Host.Equals("forum.phun.org", StringComparison.OrdinalIgnoreCase) ||
                !uri.AbsolutePath.Contains("/threads/", StringComparison.OrdinalIgnoreCase)) continue;

            var title = Clean(link.InnerText) ?? "";
            if (title.Length < 3 || !seen.Add(uri.GetLeftPart(UriPartial.Path))) continue;

            var row = link.Ancestors().FirstOrDefault(n =>
                HasClass(n, "block-row") || HasClass(n, "contentRow") || HasClass(n, "structItem"));
            row ??= link.ParentNode;
            string? FindText(string className) =>
                Clean(row.SelectSingleNode($".//*[contains(concat(' ', normalize-space(@class), ' '), ' {className} ')]")?.InnerText);

            var image = row.SelectSingleNode(".//img");
            var imageUrl = image?.GetAttributeValue("data-src", null) ?? image?.GetAttributeValue("src", null);
            string? thumbnailUrl = null;
            if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var imageUri) && imageUri.Scheme == Uri.UriSchemeHttps &&
                (imageUri.Host.Equals("forum.phun.org", StringComparison.OrdinalIgnoreCase) || imageUri.Host.Equals("phun.org", StringComparison.OrdinalIgnoreCase)))
                thumbnailUrl = imageUri.AbsoluteUri;

            results.Add(new PhunEntry
            {
                Title = title,
                Url = uri.AbsoluteUri,
                Author = FindText("username") ?? FindText("contentRow-minor"),
                Posted = FindText("u-dt"),
                Forum = FindText("contentRow-fader") ?? FindText("structItem-minor"),
                Replies = FindText("pairs"),
                Snippet = FindText("contentRow-snippet") ?? FindText("structItem-snippet"),
                ThumbnailUrl = thumbnailUrl
            });
            if (results.Count == 5) break;
        }
        return results;
    }

    private static bool HasClass(HtmlNode node, string name) =>
        node.GetAttributeValue("class", "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(name, StringComparer.OrdinalIgnoreCase);

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = HtmlEntity.DeEntitize(value);
        return System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
    }
}
