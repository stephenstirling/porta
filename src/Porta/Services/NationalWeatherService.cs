using System.Globalization;
using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Weather warnings for places in the US from the National Weather Service (api.weather.gov): official, free, no key, no
/// account. Only the rough coordinates are sent. Asked at most every 30 minutes, and only when the menu opens.
/// </summary>
public static class NationalWeatherService
{
    private static readonly HttpClient Http = OpenMeteo.CreateClient();

    // The US and its territories, as country codes.
    private static readonly HashSet<string> Covered = new(StringComparer.OrdinalIgnoreCase) { "US", "PR", "VI", "GU", "AS", "MP" };

    private static Task? _running;
    private static WeatherPlace? _place;
    private static AlertCheck? _check;

    /// <summary>Whether the service covers the place. Elsewhere, or when the country isn't known, it is never contacted.</summary>
    public static bool Covers(WeatherPlace place) => place.Country is { } country && Covered.Contains(country);

    public static string AlertsUrl(WeatherPlace place) => "https://api.weather.gov/alerts/active?point=" + Point(place, ",");

    /// <summary>The official page for the place, with its warnings in full.</summary>
    public static string PageUrl(WeatherPlace place) => "https://forecast.weather.gov/MapClick.php?lat=" + Point(place, "&lon=");

    private static string Point(WeatherPlace place, string between) =>
        OpenMeteo.Rough(place.Latitude).ToString("0.##", CultureInfo.InvariantCulture) + between +
        OpenMeteo.Rough(place.Longitude).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>What is known for the place, or null when nothing has been asked for it.</summary>
    public static AlertCheck? For(WeatherPlace place) => SamePlace(_place, place) ? _check : null;

    /// <summary>Asks again if the last try for this place is 30 minutes old; otherwise returns at once. UI thread. Never throws.</summary>
    public static async Task RefreshIfStaleAsync(WeatherPlace place)
    {
        if (!Covers(place)) return;
        if (_running is { IsCompleted: false }) await _running;
        var now = DateTime.UtcNow;
        if (!IsStale(For(place), now)) return;
        await (_running = ReadAsync(place, now));
    }

    public static bool IsStale(AlertCheck? check, DateTime now) => check is null || now - check.TriedAt >= WeatherService.RefreshAfter;

    private static async Task ReadAsync(WeatherPlace place, DateTime now)
    {
        IReadOnlyList<WeatherAlert>? alerts = null;
        try
        {
            alerts = Parse(await Http.GetStringAsync(AlertsUrl(place)));
            if (alerts is null) Log.Write("weather warnings: the National Weather Service's answer was missing something");
        }
        catch (Exception ex)
        {
            Log.Write("weather warnings: couldn't read them: " + ex.Message);
        }
        (_check, _place) = (Next(For(place), alerts, now), place);
    }

    /// <summary>After a failure (no alerts list) the last answer stays, marked as failed: never as "no warnings".</summary>
    public static AlertCheck Next(AlertCheck? last, IReadOnlyList<WeatherAlert>? alerts, DateTime now) =>
        alerts is not null ? new(alerts, now, now) : new(last?.Alerts ?? [], last?.ReadAt, now);

    private static bool SamePlace(WeatherPlace? a, WeatherPlace b) => a is not null && Point(a, ",") == Point(b, ",");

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
