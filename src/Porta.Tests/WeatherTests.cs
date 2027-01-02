using System.Globalization;
using Microsoft.UI.Xaml;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The weather row: where, what it shows, which unit, how often it's read, and failures.</summary>
public sealed class WeatherTests
{
    private static readonly WeatherPlace Typed = new(40.123, -75.456, "Townname", "US");
    private static readonly WeatherReport Mild = new(41.4, 2, true, 45.2, 31.6, TemperatureUnit.Fahrenheit);

    private static Task<(double, double)?> LocationOff() => Task.FromResult<(double, double)?>(null);
    private static Task<(double, double)?> LocationAt(double lat, double lon) => Task.FromResult<(double, double)?>((lat, lon));
    private static (string, string)? NearestIs(double lat, double lon) => ("Hilltown", "US");

    // ---------- Where ----------

    [Fact]
    public async Task Windows_location_comes_first_and_is_named_from_the_town_list()
    {
        int geocoded = 0;
        var found = await WeatherService.FindPlaceAsync(() => LocationAt(40.71234, -74.00678),
            (_, _) => { geocoded++; return Task.FromResult<WeatherPlace?>(Typed); }, NearestIs, typed: "12345", country: "US");
        Assert.Equal(new PlaceLookup(new WeatherPlace(40.71, -74.01, "Hilltown", "US"), false), found); // rough coordinates only
        Assert.Equal(0, geocoded); // the typed ZIP code isn't needed
    }

    [Fact]
    public async Task Location_off_or_refused_falls_back_to_the_typed_ZIP_code_or_city()
    {
        string? asked = null;
        var found = await WeatherService.FindPlaceAsync(LocationOff,
            (typed, country) => { asked = $"{typed}/{country}"; return Task.FromResult<WeatherPlace?>(Typed); }, NearestIs, " 12345 ", "US");
        Assert.Equal("12345/US", asked);
        Assert.Equal(new PlaceLookup(new WeatherPlace(40.12, -75.46, "Townname", "US"), false), found); // rounded before it's ever sent
    }

    [Fact]
    public async Task No_location_and_nothing_typed_asks_for_a_place()
    {
        var none = new PlaceLookup(null, NeedsPlace: true);
        Assert.Equal(none, await WeatherService.FindPlaceAsync(LocationOff, (_, _) => throw new InvalidOperationException("not asked"), NearestIs, "  ", "US"));
        Assert.Equal(none, await WeatherService.FindPlaceAsync(LocationOff, (_, _) => Task.FromResult<WeatherPlace?>(null), NearestIs, "00000", "US"));
        Assert.Equal(WeatherResult.NoPlace, await WeatherService.ReadAsync(LocationOff, (_, _) => Task.FromResult<WeatherPlace?>(null),
            (_, _) => throw new InvalidOperationException("not asked"), NearestIs, null, "US", TemperatureUnit.Fahrenheit));
        Assert.Equal("Weather", WeatherText.NoPlaceHeadline);
        Assert.Equal("Set your location", WeatherText.NoPlaceDetails);
    }

    [Fact]
    public void The_location_is_never_guessed_from_the_internet_connection()
    {
        var code = File.ReadAllText(Path.Combine(SourceDir(), "Services", "WeatherService.cs")) +
                   File.ReadAllText(Path.Combine(SourceDir(), "Services", "OpenMeteo.cs"));
        foreach (var word in new[] { "ipapi", "ipinfo", "ip-api", "geoip", "/ip", "freegeoip" })
            Assert.DoesNotContain(word, code, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Geolocator.RequestAccessAsync()", code);
    }

    // ---------- What it shows ----------

    [Theory]
    [InlineData(0, true, WeatherKind.Clear, "\uE706", "Sunny")]
    [InlineData(0, false, WeatherKind.Clear, "\uE708", "Clear")]
    [InlineData(2, true, WeatherKind.PartlyCloudy, "\uE706\uE753", "Partly cloudy")]
    [InlineData(1, true, WeatherKind.MostlySunny, "\uE706\uE753", "Mostly sunny")]
    [InlineData(1, false, WeatherKind.MostlySunny, "\uE708\uE753", "Mostly clear")]
    [InlineData(3, true, WeatherKind.Cloudy, "\uE753", "Cloudy")]
    [InlineData(45, true, WeatherKind.Fog, "\uEDA8", "Fog")]
    [InlineData(53, true, WeatherKind.Drizzle, "\uE753\uEB42", "Drizzle")]
    [InlineData(63, false, WeatherKind.Rain, "\uE753\uEB42\uEB42", "Rain")]
    [InlineData(65, true, WeatherKind.HeavyRain, "\uE753\uEB42\uEB42", "Heavy rain")]
    [InlineData(67, true, WeatherKind.HeavyRain, "\uE753\uEB42\uEB42", "Freezing rain")]
    [InlineData(81, true, WeatherKind.Showers, "\uE753\uEB42\uEB42", "Showers")]
    [InlineData(82, true, WeatherKind.HeavyRain, "\uE753\uEB42\uEB42", "Heavy showers")]
    [InlineData(75, true, WeatherKind.HeavySnow, "\uE753\uEDAD", "Heavy snow")]
    [InlineData(85, true, WeatherKind.SnowShowers, "\uE753\uEDAD", "Snow showers")]
    [InlineData(86, true, WeatherKind.HeavySnow, "\uE753\uEDAD", "Heavy snow showers")]
    [InlineData(73, true, WeatherKind.Snow, "\uE753\uEDAD", "Snow")]
    [InlineData(95, false, WeatherKind.Storm, "\uE753\uE945", "Thunderstorm")]
    public void Each_condition_has_its_icon_and_words(int code, bool day, WeatherKind kind, string glyphs, string words)
    {
        Assert.Equal(kind, WeatherText.KindFor(code));
        var icon = WeatherText.Icon(kind, day);
        Assert.Equal(glyphs, string.Concat(icon.Select(l => l.Glyph)));
        Assert.All(icon, l => Assert.InRange(l.Size, 5, 18)); // inside the 18 px box, like the other rows' icons
        Assert.Equal(words, WeatherText.Words(code, day));
    }

    [Fact]
    public void Night_versions_only_for_clear_and_partly_cloudy()
    {
        foreach (WeatherKind kind in Enum.GetValues<WeatherKind>())
        {
            bool moonAtNight = WeatherText.Icon(kind, isDay: false).Any(l => l.Glyph == WeatherText.Moon);
            Assert.Equal(kind is WeatherKind.Clear or WeatherKind.MostlySunny or WeatherKind.PartlyCloudy, moonAtNight);
            Assert.DoesNotContain(WeatherText.Icon(kind, isDay: true), l => l.Glyph == WeatherText.Moon);
        }
        Assert.Equal(WeatherKind.Cloudy, WeatherText.KindFor(42)); // a code Open-Meteo adds later still shows something
    }

    [Fact]
    public void The_two_lines()
    {
        Assert.Equal("41° Partly cloudy", WeatherText.Headline(Mild));
        Assert.Equal("Townname · H 45° L 32°", "Townname " + WeatherText.HighLow(Mild, new DateTime(2026, 1, 5, 12, 0, 0)));
        Assert.Equal("0°", WeatherText.Degrees(-0.4));
        Assert.Equal("-3°", WeatherText.Degrees(-2.5));
    }

    // ---------- Units ----------

    [Fact]
    public void Fahrenheit_in_the_US_unless_Celsius_is_chosen()
    {
        Assert.Equal(TemperatureUnit.Fahrenheit, WeatherText.UnitFor(null, new RegionInfo("US")));
        Assert.Equal(TemperatureUnit.Celsius, WeatherText.UnitFor(null, new RegionInfo("DE")));
        Assert.Equal(TemperatureUnit.Celsius, WeatherText.UnitFor(true, new RegionInfo("US")));
        Assert.Equal(TemperatureUnit.Fahrenheit, WeatherText.UnitFor(false, new RegionInfo("DE")));
        Assert.Contains("temperature_unit=fahrenheit", OpenMeteo.ForecastUrl(1, 2, TemperatureUnit.Fahrenheit));
        Assert.Contains("temperature_unit=celsius", OpenMeteo.ForecastUrl(1, 2, TemperatureUnit.Celsius));
    }

    // ---------- Open-Meteo ----------

    [Fact]
    public void Only_rough_coordinates_or_the_typed_text_are_sent()
    {
        Assert.Equal("https://api.open-meteo.com/v1/forecast?latitude=40.71&longitude=-74.01&current=temperature_2m,weather_code,is_day,apparent_temperature,relative_humidity_2m,wind_speed_10m,wind_direction_10m,cloud_cover" +
                     "&hourly=temperature_2m,weather_code,is_day,precipitation_probability,cloud_cover" +
                     "&daily=temperature_2m_max,temperature_2m_min,weather_code,precipitation_probability_max,sunrise,sunset" +
                     "&temperature_unit=fahrenheit&wind_speed_unit=mph&timezone=auto&forecast_hours=168&forecast_days=7",
            OpenMeteo.ForecastUrl(40.71234, -74.00678, TemperatureUnit.Fahrenheit));
        Assert.Equal("https://geocoding-api.open-meteo.com/v1/search?name=12345&count=1&language=en&format=json&countryCode=US",
            OpenMeteo.GeocodeUrl("12345", "US"));
        Assert.Equal("https://geocoding-api.open-meteo.com/v1/search?name=Townname&count=1&language=en&format=json",
            OpenMeteo.GeocodeUrl("Townname, ST", "US"));
        Assert.Null(OpenMeteo.GeocodeUrl(" ", "US"));
    }

    [Fact]
    public void Answers_are_read_and_bad_ones_give_nothing()
    {
        const string forecast = """
            {"current":{"temperature_2m":41.4,"weather_code":2,"is_day":1},
             "daily":{"temperature_2m_max":[45.2],"temperature_2m_min":[31.6]}}
            """;
        Assert.Equal(Mild, OpenMeteo.ParseForecast(forecast, TemperatureUnit.Fahrenheit));
        Assert.Null(OpenMeteo.ParseForecast("{\"current\":{}}", TemperatureUnit.Fahrenheit));
        Assert.Null(OpenMeteo.ParseForecast("not json", TemperatureUnit.Fahrenheit));

        const string geocode = """{"results":[{"name":"Townname","latitude":40.123,"longitude":-75.456,"country_code":"US"}]}""";
        Assert.Equal(Typed, OpenMeteo.ParseGeocode(geocode));
        Assert.Null(OpenMeteo.ParseGeocode("{}"));
        Assert.Null(OpenMeteo.ParseGeocode("{\"results\":[]}"));
    }

    // ---------- Caching and failure ----------

    [Fact]
    public void Read_at_most_every_30_minutes_or_when_the_settings_change()
    {
        var at = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
        var key = WeatherService.KeyFor("12345", TemperatureUnit.Fahrenheit);
        Assert.True(WeatherService.IsStale(null, key, at, at));                       // never read
        Assert.False(WeatherService.IsStale(key, key, at, at.AddMinutes(29)));
        Assert.True(WeatherService.IsStale(key, key, at, at.AddMinutes(30)));
        Assert.True(WeatherService.IsStale(key, WeatherService.KeyFor("12345", TemperatureUnit.Celsius), at, at.AddMinutes(1)));
        Assert.True(WeatherService.IsStale(key, WeatherService.KeyFor("Townname", TemperatureUnit.Fahrenheit), at, at.AddMinutes(1)));
        Assert.Null(WeatherService.Current); // nothing read in the tests: the row stays hidden
        Assert.False(WeatherService.NeedsPlace);
    }

    [Fact]
    public async Task Any_failure_gives_nothing_so_the_row_hides()
    {
        Task<WeatherReport?> Good(WeatherPlace p, TemperatureUnit u) => Task.FromResult<WeatherReport?>(Mild);
        Task<WeatherPlace?> Find(string t, string c) => Task.FromResult<WeatherPlace?>(Typed);

        var ok = await WeatherService.ReadAsync(LocationOff, Find, Good, NearestIs, "12345", "US", TemperatureUnit.Fahrenheit);
        Assert.False(ok.NeedsPlace);
        Assert.Equal(Mild, ok.Now!.Report);
        Assert.Equal("Townname", ok.Now.Place.Name);

        Assert.Equal(WeatherResult.Failed, await WeatherService.ReadAsync(LocationOff, Find, (_, _) => throw new HttpRequestException("offline"),
            NearestIs, "12345", "US", TemperatureUnit.Fahrenheit));
        Assert.Equal(WeatherResult.Failed, await WeatherService.ReadAsync(LocationOff, Find, (_, _) => Task.FromResult<WeatherReport?>(null),
            NearestIs, "12345", "US", TemperatureUnit.Fahrenheit));
        Assert.Equal(WeatherResult.Failed, await WeatherService.ReadAsync(() => throw new UnauthorizedAccessException(), Find, Good,
            NearestIs, "12345", "US", TemperatureUnit.Fahrenheit));
        Assert.Equal(WeatherResult.Failed, await WeatherService.ReadAsync(LocationOff, (_, _) => throw new TaskCanceledException(), Good,
            NearestIs, "12345", "US", TemperatureUnit.Fahrenheit));
    }

    [Fact]
    public void Full_forecast_searches_the_weather_for_the_place()
    {
        Assert.Equal("https://www.google.com/search?q=weather%20Townname%2C%20United%20States", WeatherService.ClickUrl(Typed, null));
        Assert.Equal("https://www.bing.com/search?q=weather%20Townname", WeatherService.ClickUrl(Typed with { Country = null }, "Bing"));
    }

    private static string SourceDir([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta");
}
