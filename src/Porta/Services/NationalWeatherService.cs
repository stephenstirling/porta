using System.Globalization;
using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Weather warnings for places in the US from the National Weather Service (api.weather.gov): official, free, no key, no
/// account. Only the rough coordinates are sent. Asked when the menu opens, at most every 30 minutes; a check that failed
/// is tried again up to three times in the next minutes (see <see cref="AlertChecker"/>).
/// </summary>
public static class NationalWeatherService
{
    private static readonly HttpClient Http = OpenMeteo.CreateClient();

    // The US and its territories, as country codes.
    private static readonly HashSet<string> Covered = new(StringComparer.OrdinalIgnoreCase) { "US", "PR", "VI", "GU", "AS", "MP" };

    private static readonly Lazy<AlertChecker> Checker = new(() => new(AskAsync, OnlineTime.Current, Task.Delay, () => DateTime.UtcNow));

    /// <summary>There is an answer, or a check failed. On the UI thread.</summary>
    public static event Action? Changed
    {
        add => Checker.Value.Changed += value;
        remove => Checker.Value.Changed -= value;
    }

    /// <summary>Whether the service covers the place. Elsewhere, or when the country isn't known, it is never contacted.</summary>
    public static bool Covers(WeatherPlace place) => place.Country is { } country && Covered.Contains(country);

    public static string AlertsUrl(WeatherPlace place) => "https://api.weather.gov/alerts/active?point=" + Point(place, ",");

    /// <summary>The official page for the place, with its warnings in full.</summary>
    public static string PageUrl(WeatherPlace place) => "https://forecast.weather.gov/MapClick.php?lat=" + Point(place, "&lon=");

    internal static string Point(WeatherPlace place, string between) =>
        OpenMeteo.Rough(place.Latitude).ToString("0.##", CultureInfo.InvariantCulture) + between +
        OpenMeteo.Rough(place.Longitude).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>What is known for the place, or null when nothing has been asked for it.</summary>
    public static AlertCheck? For(WeatherPlace place) => Checker.Value.For(place);

    /// <summary>Asks again if the last try for this place is 30 minutes old, and retries after a failure. UI thread. Never throws.</summary>
    /// <param name="wanted">Asked before every request, also the later ones.</param>
    public static async Task RefreshIfStaleAsync(WeatherPlace place, Func<bool> wanted)
    {
        if (!Covers(place)) return;
        await Checker.Value.RefreshIfStaleAsync(place, wanted);
    }

    public static bool IsStale(AlertCheck? check, DateTime now) => check is null || now - check.TriedAt >= WeatherService.RefreshAfter;

    private static async Task<IReadOnlyList<WeatherAlert>?> AskAsync(WeatherPlace place)
    {
        try
        {
            var alerts = Parse(await Http.GetStringAsync(AlertsUrl(place)));
            if (alerts is null) Log.Write("weather warnings: the National Weather Service's answer was missing something");
            return alerts;
        }
        catch (Exception ex)
        {
            Log.Write("weather warnings: couldn't read them: " + ex.Message);
            return null;
        }
    }

    /// <summary>After a failure (no alerts list) the last answer stays, marked as failed: never as "no warnings".</summary>
    /// <param name="awakeOnline">How long the PC has been awake and online so far.</param>
    public static AlertCheck Next(AlertCheck? last, IReadOnlyList<WeatherAlert>? alerts, DateTime now, TimeSpan awakeOnline = default)
    {
        if (alerts is not null) return new(alerts, now, now);
        var since = last is { Failed: true } ? last.FailingSince : awakeOnline;
        return new(last?.Alerts ?? [], last?.ReadAt, now, since, awakeOnline - since);
    }

    /// <summary>The real alerts in the answer (no tests or cancellations), or null when it isn't a complete answer.</summary>
    public static IReadOnlyList<WeatherAlert>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var alerts = new List<WeatherAlert>();
            foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                var p = feature.GetProperty("properties");
                if (Text(p, "status") is "Test" or "Exercise" or "System" or "Draft" || Text(p, "messageType") == "Cancel") continue;
                if (Text(p, "event") is not { Length: > 0 } name) return null;
                int severity = AlertText.SeverityFor(Text(p, "severity"));
                alerts.Add(new(name, AlertText.LevelFor(name, severity), severity, Time(p, "ends"), Time(p, "expires")));
            }
            return alerts;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateTimeOffset? Time(JsonElement p, string name) =>
        DateTimeOffset.TryParse(Text(p, name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
}
