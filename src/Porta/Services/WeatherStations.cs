using System.Text.Json;
using System.Text.RegularExpressions;
using Porta.Models;

namespace Porta.Services;

/// <summary>A weather station near the place.</summary>
public sealed record WeatherStation(string Id, string Name, double Miles);

/// <summary>What a station measured. OnlyLowClouds: an automatic station saw no clouds, but can't see high ones.</summary>
public sealed record StationReading(string Station, DateTimeOffset At, double Celsius, double FeelsCelsius, int Code, bool OnlyLowClouds = false);

/// <summary>
/// The latest reading of the nearest National Weather Service station, for places in the US: temperature, sky and "feels
/// like". Stations too far away, old readings and ones with a value missing are skipped; with none left Open-Meteo's
/// current weather is used. Only the rough coordinates are sent, to find the map square, its stations and their readings.
/// </summary>
public static partial class WeatherStations
{
    public const double MaxMiles = 25;
    public const int MaxTried = 3;
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(90);

    /// <summary>The weather doesn't wait longer than this for a reading.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(6);

    private const string Service = "https://api.weather.gov/";
    private static readonly HttpClient Http = OpenMeteo.CreateClient();
    private static (string Url, IReadOnlyList<WeatherStation> Stations)? _known; // they don't move: asked once per place

    [GeneratedRegex("^[A-Za-z0-9]{3,10}$")]
    private static partial Regex StationId();

    public static string PointUrl(WeatherPlace place) => Service + "points/" + NationalWeatherService.Point(place, ",");

    public static string LatestUrl(WeatherStation station) => $"{Service}stations/{station.Id}/observations/latest";

    /// <summary>The reading to show for the place, or null. Never throws.</summary>
    public static async Task<StationReading?> ReadAsync(WeatherPlace place)
    {
        if (!NationalWeatherService.Covers(place)) return null;
        using var limit = new CancellationTokenSource(Limit);
        try
        {
            var url = PointUrl(place);
            if (_known is not { } known || known.Url != url)
            {
                var stations = await FindAsync(place, get);
                if (stations.Count == 0) Log.Write($"weather: no weather station within {MaxMiles:0} miles, using Open-Meteo");
                _known = known = (url, stations);
            }
            return await LatestAsync(known.Stations, get, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            Log.Write("weather: couldn't read a weather station, using Open-Meteo: " + ex.Message);
            return null;
        }
        Task<string> get(string url) => Http.GetStringAsync(url, limit.Token);
    }

    /// <summary>The nearest stations that aren't too far away. Throws when the answer isn't complete.</summary>
    public static async Task<IReadOnlyList<WeatherStation>> FindAsync(WeatherPlace place, Func<string, Task<string>> get)
    {
        using var point = JsonDocument.Parse(await get(PointUrl(place)));
        var list = point.RootElement.GetProperty("properties").GetProperty("observationStations").GetString();
        if (list is null || !list.StartsWith(Service, StringComparison.Ordinal)) throw new InvalidDataException("the answer names no stations");
        return ParseStations(await get(list), place);
    }

    public static IReadOnlyList<WeatherStation> ParseStations(string json, WeatherPlace place)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("features").EnumerateArray().Select(f =>
        {
            var spot = f.GetProperty("geometry").GetProperty("coordinates"); // longitude first
            var p = f.GetProperty("properties");
            return new WeatherStation(p.GetProperty("stationIdentifier").GetString() ?? "", p.GetProperty("name").GetString() ?? "",
                Miles(place.Latitude, place.Longitude, spot[1].GetDouble(), spot[0].GetDouble()));
        }).Where(s => s.Miles <= MaxMiles && StationId().IsMatch(s.Id)).OrderBy(s => s.Miles).Take(MaxTried).ToArray();
    }

    /// <summary>The first usable reading, nearest station first. One station failing leaves the next.</summary>
    public static async Task<StationReading?> LatestAsync(IReadOnlyList<WeatherStation> stations, Func<string, Task<string>> get, DateTime utcNow)
    {
        for (int i = 0; i < stations.Count; i++)
        {
            string why;
            try
            {
                if (Parse(await get(LatestUrl(stations[i])), stations[i].Name, utcNow, out why) is { } reading) return reading;
            }
            catch (HttpRequestException ex) { why = ex.Message; }
            Log.Write($"weather: station {i + 1} of {stations.Count} skipped: {why}"); // not its name: that says where the user is
        }
        return null;
    }

    /// <summary>A station's latest reading, or null and why it can't be used.</summary>
    public static StationReading? Parse(string json, string station, DateTime utcNow, out string why)
    {
        why = "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var p = doc.RootElement.GetProperty("properties");
            var at = p.GetProperty("timestamp").GetDateTimeOffset();
            var age = utcNow - at.UtcDateTime;
            if (age > MaxAge || age < TimeSpan.FromMinutes(-10)) { why = $"its reading is {age.TotalMinutes:0} minutes old"; return null; }
            if (Value(p, "temperature", "degC") is not { } temperature) { why = "no temperature"; return null; }
            if (Sky(p, out bool onlyLow) is not { } code) { why = "no sky"; return null; }
            // Neither is given when it feels like the temperature, but also when the wind or humidity wasn't measured.
            var feels = Value(p, "heatIndex", "degC") ?? Value(p, "windChill", "degC");
            if (feels is null && ((temperature <= 10 && Value(p, "windSpeed", null) is null) || (temperature >= 26 && Value(p, "relativeHumidity", null) is null)))
            {
                why = "no wind or humidity for \"feels like\"";
                return null;
            }
            return new(station, at, temperature, feels ?? temperature, code, onlyLow);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            why = "its answer was missing something";
            return null;
        }
    }

    /// <summary>A measured value, or null when it is missing, was rejected by the service's own check or is in another unit.</summary>
    private static double? Value(JsonElement p, string name, string? unit) =>
        p.TryGetProperty(name, out var q) && q.ValueKind == JsonValueKind.Object
        && q.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number
        && Text(q, "qualityControl") != "X" && (unit is null || Text(q, "unitCode")?.EndsWith(unit, StringComparison.Ordinal) == true)
            ? value.GetDouble() : null;

    private static string? Text(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The weather as one of Open-Meteo's codes: what falls first, then fog, then the clouds. Null when the station says neither.</summary>
    private static int? Sky(JsonElement p, out bool onlyLow)
    {
        onlyLow = false;
        int? worst = null;
        if (p.TryGetProperty("presentWeather", out var weather) && weather.ValueKind == JsonValueKind.Array)
        {
            var here = weather.EnumerateArray().Where(w => !(w.TryGetProperty("inVicinity", out var near) && near.ValueKind == JsonValueKind.True)).ToArray();
            bool hail = here.Any(w => Text(w, "weather") == "hail");
            foreach (var w in here)
                if (CodeFor(Text(w, "weather"), Text(w, "intensity"), Text(w, "modifier"), hail) is { } code && (worst is null || Rank(code) > Rank(worst.Value))) worst = code;
        }
        if (worst is not null) return worst;
        if (!p.TryGetProperty("cloudLayers", out var layers) || layers.ValueKind != JsonValueKind.Array) return null;
        var amounts = layers.EnumerateArray().Select(l => Text(l, "amount")).ToArray();
        int? clouds = amounts.Max(a => a switch { "SKC" or "CLR" => 0, "FEW" => 1, "SCT" => 2, "BKN" or "OVC" or "VV" => 3, _ => (int?)null });
        onlyLow = clouds == 0 && amounts.Contains("CLR");
        return clouds;
    }

    private static int? CodeFor(string? weather, string? intensity, string? modifier, bool hail)
    {
        int by(int light, int plain, int heavy) => intensity switch { "light" => light, "heavy" => heavy, _ => plain };
        bool freezing = modifier == "freezing", showers = modifier == "showers";
        return weather switch
        {
            "thunderstorms" => hail ? 96 : 95,
            "hail" => 96,
            "rain" when freezing => by(66, 66, 67),
            "rain" when showers => by(80, 81, 82),
            "rain" => by(61, 63, 65),
            "drizzle" when freezing => by(56, 56, 57),
            "drizzle" => by(51, 53, 55),
            "ice_pellets" => 66,
            "snow" when modifier is "blowing" or "low_drifting" => null, // from the ground, not the sky
            "snow" when showers => by(85, 85, 86),
            "snow" => by(71, 73, 75),
            "snow_grains" or "snow_pellets" => 77,
            "fog" when modifier is "patches" or "shallow" or "partial" => null,
            "fog" => 45,
            _ => null, // mist, haze, smoke: the clouds say more
        };
    }

    /// <summary>Of several at once the one that matters most is shown.</summary>
    private static int Rank(int code) => code switch { >= 95 => 5, 56 or 57 or 66 or 67 => 4, >= 71 and <= 77 or 85 or 86 => 3, >= 61 => 2, >= 51 => 1, _ => 0 };

    private static double Miles(double lat1, double lon1, double lat2, double lon2)
    {
        static double rad(double d) => d * Math.PI / 180;
        double a = Math.Pow(Math.Sin(rad(lat2 - lat1) / 2), 2) + Math.Cos(rad(lat1)) * Math.Cos(rad(lat2)) * Math.Pow(Math.Sin(rad(lon2 - lon1) / 2), 2);
        return 2 * 3958.8 * Math.Asin(Math.Sqrt(a));
    }

    /// <summary>The report with the station's temperature, sky and "feels like"; the forecast stays Open-Meteo's.</summary>
    public static WeatherReport Apply(WeatherReport report, StationReading reading)
    {
        double unit(double celsius) => report.Unit == TemperatureUnit.Celsius ? celsius : celsius * 9 / 5 + 32;
        double temperature = unit(reading.Celsius);
        // Automatic stations see no clouds above about 12,000 feet.
        bool cloudier = reading.OnlyLowClouds && report.Clouds is { } clouds && ForecastText.CodeFor(clouds) >= 2;
        return report with
        {
            Temperature = temperature,
            Code = cloudier ? ForecastText.CodeFor(report.Clouds) : reading.Code,
            High = Math.Max(report.High, temperature), // never a high below the temperature measured today
            Low = Math.Min(report.Low, temperature),
            Station = reading.Station,
            At = report.Forecast is { } f ? DateTime.SpecifyKind(reading.At.UtcDateTime + f.UtcOffset, DateTimeKind.Unspecified) : null,
            Forecast = report.Forecast is { } forecast ? forecast with { FeelsLike = unit(reading.FeelsCelsius) } : null,
        };
    }
}
