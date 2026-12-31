using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Windows.Security.Credentials;

namespace Porta.Services;

/// <summary>
/// eBay listings with photos and prices from eBay's official Browse API, using keys from the person's own free eBay
/// developer account (developer.ebay.com: a Production keyset's App ID and Cert ID). The keys live in Windows'
/// Credential Manager, never in settings.json. Without keys this does nothing and Porta keeps its "Search eBay" row.
/// </summary>
public static class EbaySearch
{
    private const string VaultResource = "Porta eBay keys";
    private const string Marketplace = "EBAY_US";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static (string Token, DateTime Expires)? _token;

    public static bool HasKeys => ReadKeys() is not null;

    /// <summary>Stores the keys, replacing any before; empty values remove them.</summary>
    public static void SaveKeys(string appId, string certId)
    {
        var vault = new PasswordVault();
        foreach (var old in Stored(vault)) vault.Remove(old);
        _token = null;
        if (appId.Trim().Length > 0 && certId.Trim().Length > 0)
            vault.Add(new PasswordCredential(VaultResource, appId.Trim(), certId.Trim()));
    }

    public static async Task<List<MediaSearchResult>> SearchAsync(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 3 || !SearchText.MayGoOnline(query)) return [];
        var token = await TokenAsync(ct).ConfigureAwait(false);
        if (token is null) return [];

        var url = "https://api.ebay.com/buy/browse/v1/item_summary/search?limit=4&q=" + SearchText.ForWeb(query);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-EBAY-C-MARKETPLACE-ID", Marketplace);
        using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) _token = null;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        return ParseItems(json.RootElement);
    }

    /// <summary>Listings from a Browse API search answer ("itemSummaries"); ones without a title or link are skipped.</summary>
    internal static List<MediaSearchResult> ParseItems(JsonElement root)
    {
        var results = new List<MediaSearchResult>();
        if (!root.TryGetProperty("itemSummaries", out var items) || items.ValueKind != JsonValueKind.Array) return results;
        foreach (var item in items.EnumerateArray())
        {
            var title = Text(item, "title");
            var link = Text(item, "itemWebUrl");
            if (title is null || link is null || !link.StartsWith("https://", StringComparison.Ordinal)) continue;
            var image = item.TryGetProperty("image", out var picture) ? Text(picture, "imageUrl") : null;
            var price = item.TryGetProperty("price", out var amount) ? Price(amount) : null;
            var detail = string.Join(" · ", new[] { price, Text(item, "condition") }.Where(p => p is not null));
            results.Add(new MediaSearchResult(title, "", link,
                image is not null && image.StartsWith("https://", StringComparison.Ordinal) ? image : null,
                detail.Length > 0 ? detail : "eBay listing"));
        }
        return results;
    }

    private static string? Price(JsonElement amount)
    {
        if (!decimal.TryParse(Text(amount, "value"), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) return null;
        var currency = Text(amount, "currency");
        return currency == "USD" ? value.ToString("$#,0.00", CultureInfo.InvariantCulture) : $"{currency} {value:0.00}";
    }

    /// <summary>An application token (client credentials grant), reused until shortly before eBay says it expires.</summary>
    private static async Task<string?> TokenAsync(CancellationToken ct)
    {
        if (_token is { } cached && DateTime.UtcNow < cached.Expires) return cached.Token;
        var keys = ReadKeys();
        if (keys is null) return null;
        await TokenLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_token is { } again && DateTime.UtcNow < again.Expires) return again.Token;
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.ebay.com/identity/v1/oauth2/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["scope"] = "https://api.ebay.com/oauth/api_scope",
                }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(keys.Value.AppId + ":" + keys.Value.CertId)));
            using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log.Write($"eBay refused the saved keys ({(int)response.StatusCode}); check them in Settings.");
                return null;
            }
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            var token = Text(json.RootElement, "access_token");
            if (token is null) return null;
            var lifetime = json.RootElement.TryGetProperty("expires_in", out var seconds) && seconds.TryGetInt32(out var s) ? s : 3600;
            _token = (token, DateTime.UtcNow.AddSeconds(Math.Max(60, lifetime - 120)));
            return token;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private static (string AppId, string CertId)? ReadKeys()
    {
        try
        {
            var stored = Stored(new PasswordVault()).FirstOrDefault();
            if (stored is null) return null;
            stored.RetrievePassword();
            return (stored.UserName, stored.Password);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // FindAllByResource throws when nothing is stored rather than returning an empty list.
    private static IReadOnlyList<PasswordCredential> Stored(PasswordVault vault)
    {
        try { return vault.FindAllByResource(VaultResource); }
        catch (System.Runtime.InteropServices.COMException) { return []; }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
