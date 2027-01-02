using System.Globalization;
using Porta.Models;
using Windows.Devices.Geolocation;

namespace Porta.Services;

/// <summary>The weather row's last answer: where, and the weather there.</summary>
public sealed record WeatherNow(WeatherPlace Place, WeatherReport Report, DateTime ReadAt)
{
    /// <summary>The clock at the place, which may be in another time zone than the PC.</summary>
    public DateTime PlaceTime(DateTime utcNow) => DateTime.SpecifyKind(utcNow + (Report.Forecast?.UtcOffset ?? TimeSpan.Zero), DateTimeKind.Unspecified);
}

/// <summary>
/// A reading: the weather, or "needs a place" (location off or refused and no usable ZIP code or city: the row asks
/// for one), or neither (something failed: the row hides).
/// </summary>
public sealed record WeatherResult(WeatherNow? Now, bool NeedsPlace)
{
    public static readonly WeatherResult Failed = new(null, false), NoPlace = new(null, true);
}

/// <summary>Where to read the weather for, or that there's no place to use.</summary>
public sealed record PlaceLookup(WeatherPlace? Place, bool NeedsPlace);

/// <summary>
/// The weather for the right panel. The place comes from Windows' location service (so it follows the PC when it
/// moves), or, when location is off or refused, from the ZIP code or city typed in settings; never from the internet
/// connection. Read in the background at most every 30 minutes; the last answer stays on screen meanwhile.
/// </summary>
public static class WeatherService
{
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(30);

    /// <summary>When reading fails, the last answer stays (the card says how old it is) until it is this old.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromHours(6);

    private static Task? _running;
    private static DateTime _triedAt;
    private static string? _key;

    /// <summary>The last weather read, or null (nothing yet, no place, or reading has failed for hours).</summary>
    public static WeatherNow? Current { get; private set; }

    /// <summary>Location is off or refused and there's no usable ZIP code or city: the row says "Set your location".</summary>
    public static bool NeedsPlace { get; private set; }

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
        bool sameSettings = _key == key;
        _key = key;
        _triedAt = DateTime.UtcNow;
        return _running = RefreshAsync(typed, unit, sameSettings);
    }

    private static async Task RefreshAsync(string? typed, TemperatureUnit unit, bool sameSettings)
    {
        var result = await ReadAsync(WindowsLocationAsync, OpenMeteo.GeocodeAsync, OpenMeteo.ForecastAsync,
                                     TownName, typed, RegionInfo.CurrentRegion.TwoLetterISORegionName, unit, WeatherStations.ReadAsync);
        (Current, NeedsPlace) = (Next(Current, result, sameSettings, DateTime.UtcNow), result.NeedsPlace);
    }

    /// <summary>What to show after a reading: the new weather; after a failure the last one, if it's for the same settings and not too old.</summary>
    public static WeatherNow? Next(WeatherNow? last, WeatherResult result, bool sameSettings, DateTime now) =>
        result.Now ?? (!result.NeedsPlace && sameSettings && last is not null && now - last.ReadAt < KeepFor ? last : null);

    /// <summary>
    /// Finds the place (Windows' location first, then the typed ZIP code or city) and reads its weather. No place gives
    /// NoPlace (the row asks for one); any failure gives Failed (the row hides), and the reason is logged.
    /// <paramref name="station"/> gives a measured reading near the place or null, and never throws.
    /// </summary>
    public static async Task<WeatherResult> ReadAsync(
        Func<Task<(double Latitude, double Longitude)?>> windowsLocation,
        Func<string, string, Task<WeatherPlace?>> geocode,
        Func<WeatherPlace, TemperatureUnit, Task<WeatherReport?>> forecast,
        Func<double, double, (string Name, string Country)?> townName,
        string? typed, string country, TemperatureUnit unit,
        Func<WeatherPlace, Task<StationReading?>>? station = null)
    {
        try
        {
            var lookup = await FindPlaceAsync(windowsLocation, geocode, townName, typed, country);
            if (lookup.Place is not { } place) return lookup.NeedsPlace ? WeatherResult.NoPlace : WeatherResult.Failed;
            var measuring = station?.Invoke(place); // at the same time
            var report = await forecast(place, unit);
            if (report is null)
            {
                Log.Write("weather: Open-Meteo's answer was missing something");
                return WeatherResult.Failed;
            }
            if (measuring is not null && await measuring is { } reading) report = WeatherStations.Apply(report, reading);
            return new WeatherResult(new WeatherNow(place, report, DateTime.UtcNow), NeedsPlace: false);
        }
        catch (Exception ex)
        {
            Log.Write("weather: couldn't read it: " + ex.Message);
            return WeatherResult.Failed;
        }
    }

    /// <summary>
    /// Windows' location, named from the built-in town list; else the typed ZIP code or city; else "needs a place" (also
    /// when the typed one isn't found, so it can be corrected).
    /// </summary>
    public static async Task<PlaceLookup> FindPlaceAsync(
        Func<Task<(double Latitude, double Longitude)?>> windowsLocation,
        Func<string, string, Task<WeatherPlace?>> geocode,
        Func<double, double, (string Name, string Country)?> townName,
        string? typed, string country)
    {
        if (await windowsLocation() is { } spot)
        {
            double lat = OpenMeteo.Rough(spot.Latitude), lon = OpenMeteo.Rough(spot.Longitude);
            if (townName(lat, lon) is { } town) return new PlaceLookup(new WeatherPlace(lat, lon, town.Name, town.Country), false);
            Log.Write("weather: no town found near the location");
        }
        if (string.IsNullOrWhiteSpace(typed))
        {
            Log.Write("weather: location is off or refused and no ZIP code or city is set");
            return new PlaceLookup(null, NeedsPlace: true);
        }
        var found = await geocode(typed.Trim(), country);
        if (found is null)
        {
            Log.Write("weather: Open-Meteo didn't find the ZIP code or city in settings");
            return new PlaceLookup(null, NeedsPlace: true);
        }
        return new PlaceLookup(found with { Latitude = OpenMeteo.Rough(found.Latitude), Longitude = OpenMeteo.Rough(found.Longitude) }, false);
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
    /// Where "Full forecast" goes: a weather search for the place in the user's chosen search engine, with the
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
