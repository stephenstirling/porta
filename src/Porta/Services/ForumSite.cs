using System.Text.RegularExpressions;

namespace Porta.Services;

/// <summary>
/// The XenForo forum that forum search uses, from the address and name in Porta's settings. The address can be the
/// forum itself ("forum.example.com", "https://example.com/community/") or one of its sections
/// ("https://forum.example.com/forums/gardens.15/"), and then only that section is searched. Only https forums.
/// Porta names no forum itself: with no address set, forum search is off and its switch is hidden.
/// </summary>
public sealed record ForumSite(string Root, string Host, int? Section, string DisplayName)
{
    private static readonly Regex SectionPath = new(@"/forums/(?:[^/]*\.)?(?<id>\d+)/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The forum for <paramref name="address"/>, or null when it isn't an https web address.</summary>
    public static ForumSite? From(string? address, string? name)
    {
        var text = (address ?? "").Trim();
        if (text.Length == 0) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Contains('.') || uri.UserInfo.Length > 0 || !uri.IsDefaultPort)
            return null;

        var path = uri.AbsolutePath;
        int? section = null;
        var match = SectionPath.Match(path);
        if (match.Success && int.TryParse(match.Groups["id"].Value, out var id))
        {
            section = id;
            path = path[..match.Index];
        }
        else
        {
            // A forum page address ("…/forums/", "…/index.php") stands for the forum itself.
            path = Regex.Replace(path, @"/(forums/?|index\.php)$", "/", RegexOptions.IgnoreCase);
        }
        var root = $"https://{uri.Host}{path.TrimEnd('/')}";
        var shown = (name ?? "").Trim();
        return new ForumSite(root, uri.Host, section, shown.Length > 0 ? shown : uri.Host);
    }

    /// <summary>
    /// XenForo's search action (not /search/?q=, which only shows the empty form): it runs the search and forwards to the
    /// results page, newest first (o=date), in the chosen section when there is one. Used for the browser button too.
    /// </summary>
    public string SearchUrl(string query) =>
        $"{Root}/search/search?keywords={SearchText.ForWeb(query)}&o=date" +
        (Section is { } s ? $"&nodes%5B%5D={s}" : "");

    /// <summary>The forum's threads through Google limited to the forum, for a row that opens in the browser.</summary>
    public string GoogleUrl(string query) =>
        "https://www.google.com/search?q=" + Uri.EscapeDataString($"site:{Root["https://".Length..]}/threads ") + SearchText.ForWeb(query);

    /// <summary>Base for the relative links on the forum's pages ("posts/301/").</summary>
    public Uri BaseUri => new(Root + "/");

    /// <summary>
    /// The forum's own host, or its parent domain and that domain's other hosts (a forum at forum.example.com may
    /// forward to example.com or www.example.com), so a search that was redirected elsewhere is refused.
    /// </summary>
    public bool IsOwnHost(string host)
    {
        if (host.Equals(Host, StringComparison.OrdinalIgnoreCase)) return true;
        var labels = Host.Split('.');
        if (labels.Length < 3) return host.EndsWith("." + Host, StringComparison.OrdinalIgnoreCase);
        var parent = string.Join('.', labels.Skip(1));
        return host.Equals(parent, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + parent, StringComparison.OrdinalIgnoreCase);
    }
}
