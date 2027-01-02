using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The weather now from the nearest station, Open-Meteo's as the fallback, tonight's low, and sunset and sunrise between the hours.</summary>
public sealed class MeasuredWeatherTests
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US"), German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly DateTime UtcNow = new(2026, 1, 5, 21, 0, 0, DateTimeKind.Utc);
    private static readonly WeatherPlace Springfield = new(39.80123, -89.64001, "Springfield", "US");

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative)).Replace("\r\n", "\n");

    private static object Q(double? value, string unit = "wmoUnit:degC", string check = "V") => new { unitCode = unit, value, qualityControl = check };
    private static object Phenomenon(string weather, string? intensity = null, string? modifier = null, bool near = false) => new { intensity, modifier, weather, rawString = "", inVicinity = near };

    private static string Observation(double? temperature = 5, string[]? clouds = null, object[]? weather = null, int minutesOld = 7, double? heat = null, double? chill = null,
        double? wind = 11, double? humidity = 60, string check = "V") => JsonSerializer.Serialize(new
        {
            properties = new
            {
                timestamp = UtcNow.AddMinutes(-minutesOld).ToString("yyyy-MM-ddTHH:mm:ss+00:00", CultureInfo.InvariantCulture),
                temperature = Q(temperature, check: check), windChill = Q(chill), heatIndex = Q(heat), windSpeed = Q(wind, "wmoUnit:km_h-1"), relativeHumidity = Q(humidity, "wmoUnit:percent"),
                presentWeather = weather ?? [],
                cloudLayers = (clouds ?? ["FEW"]).Select(a => new { @base = new { value = 900 }, amount = a }).ToArray(),
            },
        });

    private static StationReading? Read(string json) => WeatherStations.Parse(json, "Test Airport", UtcNow, out _);

    // ---------- Stations ----------

    private static string Stations(params (string Id, double Lat, double Lon)[] list) => JsonSerializer.Serialize(new
    {
        features = list.Select(s => new { geometry = new { coordinates = new[] { s.Lon, s.Lat } }, properties = new { stationIdentifier = s.Id, name = s.Id + " Airport" } }).ToArray(),
    });

    [Fact]
    public async Task Only_rough_coordinates_are_sent_and_the_three_nearest_stations_within_25_miles_are_kept()
    {
        var asked = new List<string>();
        var found = await WeatherStations.FindAsync(Springfield, url =>
        {
            asked.Add(url);
            return Task.FromResult(asked.Count == 1 ? """{"properties":{"observationStations":"https://api.weather.gov/gridpoints/AAA/1,2/stations"}}"""
                : Stations(("KFAR", 40.3, -89.64), ("KBBB", 39.9, -89.64), ("KAAA", 39.85, -89.67), ("../x", 39.8, -89.64), ("KDDD", 40.0, -89.6), ("KCCC", 39.95, -89.64)));
        });
        Assert.Equal(["https://api.weather.gov/points/39.8,-89.64", "https://api.weather.gov/gridpoints/AAA/1,2/stations"], asked);
        Assert.Equal(["KAAA", "KBBB", "KCCC"], found.Select(s => s.Id));
        Assert.InRange(found[0].Miles, 3, 5);
        Assert.Equal("https://api.weather.gov/stations/KAAA/observations/latest", WeatherStations.LatestUrl(found[0]));
    }

    [Fact]
    public async Task An_address_elsewhere_is_never_followed_and_places_outside_the_US_ask_nothing()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => WeatherStations.FindAsync(Springfield, _ => Task.FromResult("""{"properties":{"observationStations":"https://example.com/stations"}}""")));
        Assert.Null(await WeatherStations.ReadAsync(new(52.52, 13.41, "Townname", "DE")));
        Assert.Null(await WeatherStations.ReadAsync(new(52.52, 13.41, "Townname", null)));
        Assert.Contains("if (!NationalWeatherService.Covers(place)) return null;\n", Source(Path.Combine("Services", "WeatherStations.cs")));
    }

    [Fact]
    public async Task A_station_that_fails_is_old_or_misses_a_value_leaves_the_next_nearest()
    {
        WeatherStation[] stations = [new("K1", "One", 2), new("K2", "Two", 5), new("K3", "Three", 9)];
        Task<StationReading?> With(params string?[] answers) => WeatherStations.LatestAsync(stations, url =>
            answers[Array.FindIndex(stations, s => WeatherStations.LatestUrl(s) == url)] is { } json ? Task.FromResult(json) : throw new HttpRequestException("404"), UtcNow);
        Assert.Equal("One", (await With(Observation(), Observation(), Observation()))!.Station);
        Assert.Equal("Two", (await With(Observation(minutesOld: 91), Observation(), Observation()))!.Station);
        Assert.Equal("Three", (await With(null, Observation(temperature: null), Observation()))!.Station);
        Assert.Null(await With(null, "{}", "not json"));
    }

    [Fact]
    public void A_reading_needs_to_be_fresh_and_complete()
    {
        Assert.NotNull(Read(Observation(minutesOld: 90)));
        Assert.Null(Read(Observation(minutesOld: 91)));
        Assert.Null(Read(Observation(temperature: null)));
        Assert.Null(Read(Observation(check: "X"))); // rejected by the service itself
        Assert.Null(Read(Observation(clouds: [])));  // no sky
        Assert.Null(Read(Observation(temperature: 5, wind: null))); // "feels like" can't be known
        Assert.Null(Read(Observation(temperature: 30, humidity: null)));
        Assert.NotNull(Read(Observation(temperature: 18, wind: null, humidity: null))); // here it makes no difference
    }

    [Fact]
    public void Feels_like_is_the_heat_index_or_the_wind_chill_or_the_temperature()
    {
        Assert.Equal(35, Read(Observation(temperature: 31, heat: 35))!.FeelsCelsius);
        Assert.Equal(-3, Read(Observation(temperature: 2, chill: -3))!.FeelsCelsius);
        Assert.Equal(15, Read(Observation(temperature: 15))!.FeelsCelsius);
    }

    [Fact]
    public void The_sky_and_what_falls_become_Portas_own_words()
    {
        int Clouds(params string[] layers) => Read(Observation(clouds: layers))!.Code;
        Assert.Equal((0, 0, 1, 2, 3, 3, 3), (Clouds("CLR"), Clouds("SKC"), Clouds("FEW"), Clouds("FEW", "SCT"), Clouds("SCT", "BKN"), Clouds("OVC"), Clouds("VV")));

        string Words(params object[] weather) => WeatherText.Words(Read(Observation(clouds: ["OVC"], weather: weather))!.Code, true);
        Assert.Equal("Light rain", Words(Phenomenon("rain", "light")));
        Assert.Equal("Heavy rain", Words(Phenomenon("rain", "heavy"), Phenomenon("fog_mist")));
        Assert.Equal("Freezing rain", Words(Phenomenon("rain", "light", "freezing")));
        Assert.Equal("Showers", Words(Phenomenon("rain", null, "showers")));
        Assert.Equal("Snow", Words(Phenomenon("snow"), Phenomenon("rain")));
        Assert.Equal("Snow showers", Words(Phenomenon("snow", "light", "showers")));
        Assert.Equal("Thunderstorm", Words(Phenomenon("rain", "heavy"), Phenomenon("thunderstorms")));
        Assert.Equal("Fog", Words(Phenomenon("fog")));
        Assert.Equal("Cloudy", Words(Phenomenon("thunderstorms", near: true), Phenomenon("fog_mist"), Phenomenon("haze")));
        Assert.Equal("Cloudy", Words(Phenomenon("snow", null, "blowing")));
        Assert.Equal(63, Read(Observation(clouds: [], weather: [Phenomenon("rain")]))!.Code); // rain says enough about the sky
    }

    // ---------- On the report ----------

    private static WeatherReport Estimate(TemperatureUnit unit = TemperatureUnit.Fahrenheit, int? clouds = 90) => new(44, 3, true, 45, 27, unit)
    {
        Clouds = clouds, At = new DateTime(2026, 1, 5, 15, 45, 0),
        Forecast = new(TimeSpan.FromHours(-6), 30, 71, 8, 225, new(2026, 1, 5, 7, 19, 0), new(2026, 1, 5, 16, 42, 0),
            Enumerable.Range(0, 72).Select(i => new DateTime(2026, 1, 5).AddHours(i)).Select(t => new HourForecast(t, t.Hour is >= 9 and <= 20 ? 40 : t.Day == 5 ? 27 : t.Hour == 5 ? 28 : 30, 0, t.Hour is > 7 and < 17, 0, 0)).ToArray(),
            [new(new(2026, 1, 5), 45, 27, 3, 0), new(new(2026, 1, 6), 48, 26, 3, 0), new(new(2026, 1, 7), 50, 31, 3, 0)])
        {
            SunTimes = [new(new(2026, 1, 5, 7, 19, 0), true), new(new(2026, 1, 6, 7, 19, 0), true), new(new(2026, 1, 5, 16, 42, 0), false), new(new(2026, 1, 6, 16, 43, 0), false)],
        },
    };

    [Fact]
    public void The_station_gives_temperature_sky_and_feels_like_and_the_card_says_so()
    {
        var measured = WeatherStations.Apply(Estimate(), Read(Observation(temperature: 10, chill: 5, clouds: ["SCT"]))!);
        Assert.Equal((50, 2, 41), (measured.Temperature, measured.Code, measured.Forecast!.FeelsLike));
        Assert.Equal(50, measured.High); // not lower than what is measured now
        Assert.Equal("Measured at 2:53 PM · National Weather Service", ForecastText.Source(measured, Us).Replace('\u202F', ' '));
        Assert.Equal("Measured at 14:53 · National Weather Service", ForecastText.Source(measured, German));
        Assert.Equal(Estimate().Forecast!.Days, measured.Forecast.Days); // the forecast stays as it was
        Assert.Equal(10, WeatherStations.Apply(Estimate(TemperatureUnit.Celsius), Read(Observation(temperature: 10))!).Temperature);

        Assert.Equal("Estimated at 3:45 PM · Open-Meteo", ForecastText.Source(Estimate(), Us).Replace('\u202F', ' '));
        Assert.Equal("Estimated · Open-Meteo", ForecastText.Source(Estimate() with { At = null }, Us));
    }

    [Theory]
    [InlineData("CLR", 90, 3)] // an automatic station can't see high clouds
    [InlineData("CLR", 38, 2)]
    [InlineData("CLR", 37, 0)]
    [InlineData("CLR", null, 0)]
    [InlineData("SKC", 90, 0)] // a person looked
    [InlineData("FEW", 90, 1)]
    public void Clear_from_an_automatic_station_gives_way_to_clouds_Open_Meteo_reports(string amount, int? clouds, int code) =>
        Assert.Equal(code, WeatherStations.Apply(Estimate(clouds: clouds), Read(Observation(clouds: [amount]))!).Code);

    [Fact]
    public async Task Without_a_usable_reading_the_estimate_is_shown()
    {
        Task<WeatherResult> With(Func<WeatherPlace, Task<StationReading?>>? station) => WeatherService.ReadAsync(
            () => Task.FromResult<(double, double)?>(null), (_, _) => Task.FromResult<WeatherPlace?>(Springfield), (_, _) => Task.FromResult<WeatherReport?>(Estimate()),
            (_, _) => null, "12345", "US", TemperatureUnit.Fahrenheit, station);
        Assert.Null((await With(_ => Task.FromResult<StationReading?>(null))).Now!.Report.Station);
        WeatherPlace? asked = null;
        var measured = await With(p => { asked = p; return Task.FromResult(Read(Observation())); });
        Assert.Equal("Test Airport", measured.Now!.Report.Station);
        Assert.Equal((39.8, -89.64), (asked!.Latitude, asked.Longitude)); // already rounded
    }

    [Theory]
    [InlineData(0, 50, "Partly cloudy")]
    [InlineData(1, 90, "Cloudy")]
    [InlineData(3, 5, "Sunny")]
    [InlineData(0, 20, "Mostly sunny")]
    [InlineData(63, 5, "Rain")]
    [InlineData(45, 5, "Fog")]
    [InlineData(0, null, "Sunny")]
    public void Open_Meteos_own_sky_follows_its_cloud_cover(int code, int? clouds, string words) => Assert.Equal(words, WeatherText.Words(ForecastText.Now(code, clouds), true));

    [Fact]
    public void Open_Meteos_answer_gives_the_time_the_clouds_and_every_sunset()
    {
        const string Json = """
            {"utc_offset_seconds":-21600,
             "current":{"time":"2026-01-05T12:45","temperature_2m":44,"weather_code":0,"is_day":1,"apparent_temperature":40,"relative_humidity_2m":71,"wind_speed_10m":8,"wind_direction_10m":225,"cloud_cover":55},
             "hourly":{"time":["2026-01-05T13:00"],"temperature_2m":[44],"weather_code":[0],"is_day":[1],"precipitation_probability":[0],"cloud_cover":[50]},
             "daily":{"time":["2026-01-05","2026-01-06"],"temperature_2m_max":[45,46],"temperature_2m_min":[27,28],"weather_code":[0,0],"precipitation_probability_max":[0,0],
                      "sunrise":["2026-01-05T07:19","2026-01-06T07:19"],"sunset":["2026-01-05T16:42","2026-01-06T16:43"]}}
            """;
        var report = OpenMeteo.ParseForecast(Json, TemperatureUnit.Fahrenheit)!;
        Assert.Equal((2, 55, new DateTime(2026, 1, 5, 12, 45, 0)), (report.Code, report.Clouds, report.At));
        Assert.Equal(4, report.Forecast!.SunTimes.Count);
        Assert.NotNull(OpenMeteo.ParseForecast(Json.Replace(",\"cloud_cover\":55", ""), TemperatureUnit.Fahrenheit)); // without it, as before
    }

    // ---------- Tonight ----------

    [Theory]
    [InlineData(5, 14, 59, "· H 45° L 27°")]
    [InlineData(5, 15, 0, "· H 45° Tonight 27°")]
    [InlineData(5, 23, 59, "· H 45° Tonight 28°")]
    [InlineData(6, 0, 30, "· H 48° L 26°")] // past midnight with the evening's answer: the new day
    public void From_3_PM_the_low_is_tonights(int day, int hour, int minute, string line) =>
        Assert.Equal(line, WeatherText.HighLow(Estimate(), new DateTime(2026, 1, day, hour, minute, 0)));

    [Fact]
    public void Tonight_needs_every_hour_until_morning_and_is_said_in_full()
    {
        var now = new DateTime(2026, 1, 5, 23, 0, 0);
        var report = Estimate();
        Assert.Contains("tonight's low 28°", WeatherText.Spoken("Springfield", report, now));
        Assert.Contains(", low 27°", WeatherText.Spoken("Springfield", report, now.Date.AddHours(9)));
        var shorter = report with { Forecast = report.Forecast! with { Hours = report.Forecast.Hours.Where(h => h.Time < now.AddHours(4)).ToArray() } };
        Assert.False(ForecastText.Today(shorter, now).Tonight);
        Assert.False(ForecastText.Today(report with { Forecast = null }, now).Tonight);
    }

    // ---------- Sunset and sunrise ----------

    private static string List(int day, int hour, int minute) => string.Join(" ", ForecastText.HourList(Estimate().Forecast!, new DateTime(2026, 1, day, hour, minute, 0), 0)
        .Select(s => s.Sun is { } sun ? (sun.Rises ? "Sunrise " : "Sunset ") + ForecastText.ShortTime(sun.Time, Us) : s.Hour!.Time.Hour.ToString(Us)));

    [Fact]
    public void Sunset_and_sunrise_take_one_of_the_eight_places_in_order_of_time()
    {
        Assert.Equal("16 Sunset 4:42 17 18 19 20 21 22", List(5, 15, 53));
        Assert.Equal("6 7 Sunrise 7:19 8 9 10 11 12", List(6, 5, 53));
        Assert.Equal("17 18 19 20 21 22 23 0", List(5, 16, 50)); // it has set
        Assert.Equal("10 11 12 13 14 15 16 Sunset 4:42", List(5, 9, 30)); // the last place
        Assert.Equal("9 10 11 12 13 14 15 16", List(5, 8, 30));
        Assert.Equal("16:42", ForecastText.ShortTime(new(2026, 1, 5, 16, 42, 0), German));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_sun_on_the_horizon_stands_out_and_sunrise_differs_from_sunset(bool light)
    {
        var back = light ? new Rgb(0xF3, 0xF3, 0xF3) : new Rgb(0x2C, 0x2C, 0x2C);
        foreach (int px in new[] { 24, 30, 36 })
        {
            var rise = WeatherArt.Horizon(true, light, (back, back), px);
            Assert.All(rise.Parts, p => Assert.All(p.Fill.Stops, s => Assert.True(PanelIcons.Contrast(s.Colour, back) >= 3)));
            Assert.NotEqual(rise.Parts[0].Data, WeatherArt.Horizon(false, light, (back, back), px).Parts[0].Data);
            Assert.InRange(rise.Right, 0, px);
        }
        Assert.NotEqual(WeatherShapes.Horizon(true), WeatherShapes.Horizon(false)); // high contrast
    }

    [Fact]
    public void No_picture_has_a_glow()
    {
        Assert.DoesNotContain("Glow(", Source(Path.Combine("Models", "WeatherArt.cs")));
        foreach (bool light in new[] { true, false })
            foreach (int px in new[] { 24, 34, 51, 96, 144 })
                Assert.DoesNotContain(WeatherArt.For(WeatherKind.Clear, true, light, (new(0x2C, 0x2C, 0x2C), new(0x2C, 0x2C, 0x2C)), px).Parts, p => p.Fill.Round || p.Opacity < 1); // flat
    }

    [Fact]
    public void Readings_follow_Show_weather_and_the_README_says_so()
    {
        Assert.DoesNotContain("WeatherWarnings", Source(Path.Combine("Services", "WeatherService.cs")) + Source(Path.Combine("Services", "WeatherStations.cs")));
        Assert.Contains("if (!App.Settings.Current.ShowWeather) return;\n        ApplyWeatherRow();\n        await WeatherService.RefreshIfStaleAsync(", Source("MenuWindow.xaml.cs"));
        var readme = Source(Path.Combine("..", "..", "README.md"));
        Assert.Contains("The **Weather warnings** switch doesn't turn these readings off", readme);
        Assert.DoesNotContain("With this switch, or **Show weather**, off, nothing is sent there.", readme);
    }
}
