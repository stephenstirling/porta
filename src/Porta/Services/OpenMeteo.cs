using System.Globalization;
using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

/// <summary>A place to show the weather for: rough coordinates and the name to show.</summary>
public sealed record WeatherPlace(double Latitude, double Longitude, string Name, string? Country);

/// <summary>
/// Open-Meteo (open-meteo.com): free, no key, no account. Only rough coordinates (or the typed ZIP code or city, to
/// find it) are sent; nothing else.
/// </summary>
public static class OpenMeteo
{
    private static readonly HttpClient Http = CreateClient();

    internal static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Porta/{typeof(OpenMeteo).Assembly.GetName().Version?.ToString(3) ?? "0"}");
        return client;
    }

    /// <summary>Coordinates rounded to two decimals (about a kilometre), so the exact spot never leaves the PC.</summary>
    public static double Rough(double degrees) => Math.Round(degrees, 2, MidpointRounding.AwayFromZero);

    public static string ForecastUrl(double latitude, double longitude, TemperatureUnit unit) =>
        FormattableString.Invariant(
            $"https://api.open-meteo.com/v1/forecast?latitude={Rough(latitude):0.##}&longitude={Rough(longitude):0.##}") +
        "&current=temperature_2m,weather_code,is_day,apparent_temperature,relative_humidity_2m,wind_speed_10m,wind_direction_10m,cloud_cover" +
        "&hourly=temperature_2m,weather_code,is_day,precipitation_probability,cloud_cover" +
        "&daily=temperature_2m_max,temperature_2m_min,weather_code,precipitation_probability_max,sunrise,sunset" +
        $"&temperature_unit={(unit == TemperatureUnit.Celsius ? "celsius" : "fahrenheit&wind_speed_unit=mph")}" +
        "&timezone=auto&forecast_hours=168&forecast_days=7"; // every hour of the days on the card, also for an older answer

    /// <summary>
    /// The search for a typed ZIP code or city. A ZIP code alone is looked up in the PC's own country; for "Town, State"
    /// only the town is searched (Open-Meteo searches names and postal codes).
    /// </summary>
    public static string? GeocodeUrl(string typed, string country)
    {
        var name = typed.Split(',')[0].Trim();
        if (name.Length < 2) return null;
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count=1&language=en&format=json";
        return name.All(c => char.IsAsciiDigit(c) || c == '-' || c == ' ') ? url + $"&countryCode={country}" : url;
    }

    /// <summary>The forecast answer, or null if it's missing a value.</summary>
    public static WeatherReport? ParseForecast(string json, TemperatureUnit unit)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var now = root.GetProperty("current");
            var daily = root.GetProperty("daily");
            int? clouds = now.TryGetProperty("cloud_cover", out var cover) && cover.ValueKind == JsonValueKind.Number ? (int)Math.Round(cover.GetDouble()) : null;
            return new WeatherReport(
                now.GetProperty("temperature_2m").GetDouble(),
                ForecastText.Now(now.GetProperty("weather_code").GetInt32(), clouds),
                now.GetProperty("is_day").GetInt32() == 1,
                daily.GetProperty("temperature_2m_max")[0].GetDouble(),
                daily.GetProperty("temperature_2m_min")[0].GetDouble(),
                unit)
            {
                Forecast = ParseDetails(root, now, daily), Clouds = clouds,
                At = now.TryGetProperty("time", out var time) && DateTime.TryParse(time.GetString(), CultureInfo.InvariantCulture, out var at) ? at : null,
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException)
        {
            return null;
        }
    }

    private static WeatherForecast? ParseDetails(JsonElement root, JsonElement now, JsonElement daily)
    {
        try
        {
            var hourly = root.GetProperty("hourly");
            static DateTime Time(JsonElement e) => DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture);
            static int? Percent(JsonElement e) => e.ValueKind == JsonValueKind.Number ? (int)Math.Round(e.GetDouble()) : null;
            static int? Clouds(JsonElement group, string name, int i) =>
                group.TryGetProperty(name, out var list) && list.GetArrayLength() > i ? Percent(list[i]) : null;
            var hours = hourly.GetProperty("time").EnumerateArray().Select((t, i) => new HourForecast(Time(t),
                hourly.GetProperty("temperature_2m")[i].GetDouble(), hourly.GetProperty("weather_code")[i].GetInt32(),
                hourly.GetProperty("is_day")[i].GetInt32() == 1, Percent(hourly.GetProperty("precipitation_probability")[i]), Clouds(hourly, "cloud_cover", i))).ToArray();
            var days = daily.GetProperty("time").EnumerateArray().Select((t, i) => new DayForecast(Time(t),
                daily.GetProperty("temperature_2m_max")[i].GetDouble(), daily.GetProperty("temperature_2m_min")[i].GetDouble(),
                daily.GetProperty("weather_code")[i].GetInt32(), Percent(daily.GetProperty("precipitation_probability_max")[i]))).ToArray();
            return new WeatherForecast(TimeSpan.FromSeconds(root.GetProperty("utc_offset_seconds").GetInt32()),
                now.GetProperty("apparent_temperature").GetDouble(), (int)Math.Round(now.GetProperty("relative_humidity_2m").GetDouble()),
                now.GetProperty("wind_speed_10m").GetDouble(), (int)Math.Round(now.GetProperty("wind_direction_10m").GetDouble()),
                Time(daily.GetProperty("sunrise")[0]), Time(daily.GetProperty("sunset")[0]), hours, days)
            {
                SunTimes = [.. daily.GetProperty("sunrise").EnumerateArray().Select(t => new SunTime(Time(t), true)),
                            .. daily.GetProperty("sunset").EnumerateArray().Select(t => new SunTime(Time(t), false))],
            };
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException or ArgumentNullException)
        {
            return null;
        }
    }

    /// <summary>The first place found for a typed ZIP code or city, or null.</summary>
    public static WeatherPlace? ParseGeocode(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0) return null;
            var first = results[0];
            return new WeatherPlace(
                first.GetProperty("latitude").GetDouble(),
                first.GetProperty("longitude").GetDouble(),
                first.GetProperty("name").GetString() ?? "",
                first.TryGetProperty("country_code", out var cc) ? cc.GetString() : null);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    public static async Task<WeatherReport?> ForecastAsync(WeatherPlace place, TemperatureUnit unit) =>
        ParseForecast(await Http.GetStringAsync(ForecastUrl(place.Latitude, place.Longitude, unit)), unit);

    public static async Task<WeatherPlace?> GeocodeAsync(string typed, string country) =>
        GeocodeUrl(typed, country) is { } url ? ParseGeocode(await Http.GetStringAsync(url)) : null;
}
