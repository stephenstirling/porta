using System.Globalization;
using Porta.Models;
using Windows.Devices.Geolocation;

namespace Porta.Services;

/// <summary>The weather row's last answer: where, and the weather there.</summary>
public sealed record WeatherNow(WeatherPlace Place, WeatherReport Report, DateTime ReadAt);

/// <summary>
/// The weather for the right panel. The place comes from Windows' location service (so it follows the PC when it
/// moves), or, when location is off or refused, from the ZIP code or city typed in settings; never from the internet
/// connection. Read in the background at most every 30 minutes; the last answer stays on screen meanwhile.
/// </summary>
public static class WeatherService
{
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(30);

    private static Task? _running;
    private static DateTime _triedAt;
    private static string? _key;

    /// <summary>The last weather read, or null (nothing yet, or the last try failed: the row hides).</summary>
    public static WeatherNow? Current { get; private set; }

    /// <summary>True when nothing has been tried yet, the settings changed, or the last try is 30 minutes old.</summary>
    public static bool IsStale(string? lastKey, string key, DateTime triedAt, DateTime now) =>
        lastKey != key || now - triedAt >= RefreshAfter;

    /// <summary>What a reading depends on: a change of unit or typed place reads again straight away.</summary>
    public static string KeyFor(string? typed, TemperatureUnit unit) => $"{unit}|{typed?.Trim()}";

    /// <summary>Reads the weather again if it's stale; otherwise returns at once. UI thread. Never throws.</summary>
    public static Task RefreshIfStaleAsync(string? typed, TemperatureUnit unit)
    {
        if (_running is { IsCompleted: false }) return _running;
        var key = KeyFor(typed, unit);
        if (!IsStale(_key, key, _triedAt, DateTime.UtcNow)) return Task.CompletedTask;
        _key = key;
        _triedAt = DateTime.UtcNow;
        return _running = RefreshAsync(typed, unit);
    }

    private static async Task RefreshAsync(string? typed, TemperatureUnit unit)
    {
        Current = await ReadAsync(WindowsLocationAsync, OpenMeteo.GeocodeAsync, OpenMeteo.ForecastAsync,
                                  TownName, typed, RegionInfo.CurrentRegion.TwoLetterISORegionName, unit);
    }

    /// <summary>
    /// Finds the place (Windows' location first, then the typed ZIP code or city) and reads its weather. Any failure gives
    /// null, so the row hides, and the reason is logged.
    /// </summary>
    public static async Task<WeatherNow?> ReadAsync(
        Func<Task<(double Latitude, double Longitude)?>> windowsLocation,
        Func<string, string, Task<WeatherPlace?>> geocode,
        Func<WeatherPlace, TemperatureUnit, Task<WeatherReport?>> forecast,
        Func<double, double, (string Name, string Country)?> townName,
        string? typed, string country, TemperatureUnit unit)
    {
        try
        {
            var place = await FindPlaceAsync(windowsLocation, geocode, townName, typed, country);
            if (place is null) return null;
            var report = await forecast(place, unit);
            if (report is null)
            {
                Log.Write("weather: Open-Meteo's answer was missing something");
                return null;
            }
            return new WeatherNow(place, report, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            Log.Write("weather: couldn't read it: " + ex.Message);
            return null;
        }
    }

    /// <summary>Windows' location, named from the built-in town list; else the typed ZIP code or city; else nothing.</summary>
    public static async Task<WeatherPlace?> FindPlaceAsync(
        Func<Task<(double Latitude, double Longitude)?>> windowsLocation,
        Func<string, string, Task<WeatherPlace?>> geocode,
        Func<double, double, (string Name, string Country)?> townName,
        string? typed, string country)
    {
        if (await windowsLocation() is { } spot)
        {
            double lat = OpenMeteo.Rough(spot.Latitude), lon = OpenMeteo.Rough(spot.Longitude);
            if (townName(lat, lon) is { } town) return new WeatherPlace(lat, lon, town.Name, town.Country);
            Log.Write("weather: no town found near the location");
        }
        if (string.IsNullOrWhiteSpace(typed))
        {
            Log.Write("weather: location is off or refused and no ZIP code or city is set");
            return null;
        }
        var found = await geocode(typed.Trim(), country);
        if (found is null) Log.Write("weather: Open-Meteo didn't find the ZIP code or city in settings");
        return found is null ? null : found with { Latitude = OpenMeteo.Rough(found.Latitude), Longitude = OpenMeteo.Rough(found.Longitude) };
    }

    private static (string Name, string Country)? TownName(double latitude, double longitude) =>
        TownFinder.Nearest(latitude, longitude) is { } town ? (town.Name, town.Country) : null;

    /// <summary>
    /// Windows' location service, if Porta may use it (Windows may ask once). Null when location is off, refused or
    /// doesn't answer in time.
    /// </summary>
    private static async Task<(double Latitude, double Longitude)?> WindowsLocationAsync()
    {
        try
        {
            var access = await Geolocator.RequestAccessAsync();
            if (access != GeolocationAccessStatus.Allowed)
            {
                Log.Write($"weather: Windows location is {access}; using the ZIP code or city from settings");
                return null;
            }
            var locator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
            var position = await locator.GetGeopositionAsync(RefreshAfter, TimeSpan.FromSeconds(10));
            var point = position.Coordinate.Point.Position;
            return (point.Latitude, point.Longitude);
        }
        catch (Exception ex)
        {
            Log.Write("weather: Windows location didn't answer: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Where clicking the row goes: a weather search for the place in the user's chosen search engine, with the
    /// country's name so a town that exists in several countries finds the right one.
    /// </summary>
    public static string ClickUrl(WeatherPlace place, string? engine)
    {
        string? countryName = null;
        if (place.Country is { Length: 2 } code)
            try { countryName = new RegionInfo(code).EnglishName; }
            catch (ArgumentException) { }
        return WebSearch.UrlFor(engine, countryName is null ? $"weather {place.Name}" : $"weather {place.Name}, {countryName}");
    }
}
