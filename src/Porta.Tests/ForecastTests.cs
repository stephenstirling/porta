using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The weather row's most useful second line, and what the weather card shows.</summary>
public sealed class ForecastTests
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US"), German = CultureInfo.GetCultureInfo("de-DE"); // without this PC's own clock setting
    private static readonly DateTime Now = new(2026, 6, 15, 15, 10, 0);

    private static HourForecast At(int hour, int code, int? chance = 90) => new(Now.Date.AddHours(hour), 60, code, true, chance);

    private static WeatherReport Report(int code, double feels, params HourForecast[] hours) =>
        new(60, code, true, 65, 50, TemperatureUnit.Fahrenheit)
        {
            Forecast = new(TimeSpan.FromHours(-4), feels, 41, 8.4, 225, Now.Date.AddHours(6), Now.Date.AddHours(20.5), hours,
                Enumerable.Range(0, 7).Select(i => new DayForecast(Now.Date.AddDays(i), 70 + i, 50 + i, 3, 20)).ToArray()),
        };

    private static string Second(WeatherReport report, CultureInfo? culture = null) =>
        (ForecastText.Extra(report, Now, culture ?? Us)?.Short ?? "Townname") + " " + WeatherText.HighLow(report, Now.Date.AddHours(12)); // before mid-afternoon

    [Theory]
    [InlineData(63, "Rain 6 PM · H 65° L 50°")]
    [InlineData(53, "Rain 6 PM · H 65° L 50°")]
    [InlineData(73, "Snow 6 PM · H 65° L 50°")]
    [InlineData(95, "Storm 6 PM · H 65° L 50°")]
    public void Rain_snow_or_a_storm_starting_within_6_hours_comes_first(int code, string line)
    {
        Assert.Equal(line, Second(Report(3, 40, At(16, 3), At(17, 3), At(18, code)))); // even when it feels much colder
    }

    [Fact]
    public void Only_when_likely_and_within_6_hours()
    {
        Assert.Equal("Rain 6 PM · H 65° L 50°", Second(Report(3, 60, At(18, 63, 50))));
        Assert.Equal("Townname · H 65° L 50°", Second(Report(3, 60, At(18, 63, 49))));
        Assert.Equal("Rain 9 PM · H 65° L 50°", Second(Report(3, 60, At(21, 63))));
        Assert.Equal("Townname · H 65° L 50°", Second(Report(3, 60, At(22, 63))));
        Assert.Equal("Townname · H 65° L 50°", Second(Report(3, 60, At(15, 63)))); // an hour that has begun isn't coming
    }

    [Theory]
    [InlineData(63, "Rain until 8 PM · H 65° L 50°")]
    [InlineData(73, "Snow until 8 PM · H 65° L 50°")]
    [InlineData(95, "Storm until 8 PM · H 65° L 50°")]
    public void When_it_already_falls_the_row_says_when_it_stops(int code, string line)
    {
        Assert.Equal(line, Second(Report(code, 40, At(16, code), At(17, code), At(18, code), At(19, code), At(20, 3))));
        // Not within 6 hours: no promise, so the next most useful thing.
        Assert.Equal("Feels 40° · H 65° L 50°", Second(Report(code, 40, [.. Enumerable.Range(16, 7).Select(h => At(h, code)), At(23, 3)])));
    }

    [Fact]
    public void Rain_turning_into_something_else()
    {
        Assert.Equal("Snow 5 PM · H 65° L 50°", Second(Report(63, 60, At(16, 63), At(17, 73))));
        Assert.Equal("Storm 5 PM · H 65° L 50°", Second(Report(63, 60, At(16, 63), At(17, 95))));
        Assert.Equal("Storm until 5 PM · H 65° L 50°", Second(Report(95, 60, At(16, 95), At(17, 63))));
        Assert.Equal("Rain until 5 PM · H 65° L 50°", Second(Report(63, 60, At(16, 53), At(17, 3)))); // drizzle is still rain
    }

    [Fact]
    public void Feels_like_from_7_degrees_Fahrenheit_or_4_Celsius()
    {
        Assert.Equal("Feels 53° · H 65° L 50°", Second(Report(3, 53)));
        Assert.Equal("Feels 67° · H 65° L 50°", Second(Report(3, 67)));
        Assert.Equal("Townname · H 65° L 50°", Second(Report(3, 54)));
        Assert.Equal("Feels 56° · H 65° L 50°", Second(Report(3, 56) with { Unit = TemperatureUnit.Celsius }));
        Assert.Equal("Townname · H 65° L 50°", Second(Report(3, 57) with { Unit = TemperatureUnit.Celsius }));
        Assert.Equal("Townname · H 65° L 50°", Second(new WeatherReport(60, 3, true, 65, 50, TemperatureUnit.Fahrenheit))); // no forecast
    }

    [Fact]
    public void A_screen_reader_says_it_in_full()
    {
        Assert.Equal("Feels like 31 degrees", ForecastText.Extra(Report(3, 31), Now, Us)!.Spoken);
        Assert.Equal("Feels like -5 degrees", ForecastText.Extra(Report(3, -5), Now, Us)!.Spoken);
        Assert.Equal("Rain around 6 PM", ForecastText.Extra(Report(3, 60, At(18, 63)), Now, Us)!.Spoken);
        Assert.Equal("Rain until 6 PM", ForecastText.Extra(Report(63, 60, At(18, 3)), Now, Us)!.Spoken);
        Assert.Contains("extra.Spoken", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void The_high_and_low_always_stay_also_below_zero_in_Celsius_on_a_24_hour_clock()
    {
        var cold = Report(73, -18, At(20, 3)) with { Temperature = -10, High = -8, Low = -14, Unit = TemperatureUnit.Celsius };
        Assert.Equal("Snow until 20:00 · H -8° L -14°", Second(cold, German));
        Assert.Equal("Feels -18° · H -8° L -14°", Second(cold with { Code = 3, Forecast = cold.Forecast! with { Hours = [] } }, German));
        Assert.Contains("WeatherHighLow.Text = WeatherText.HighLow(now.Report, placeNow);", Source("MenuWindow.xaml.cs")); // whatever stands before it
    }

    [Fact]
    public void Times_follow_Windows_clock_and_words_are_right()
    {
        Assert.Equal("Rain 18:00 · H 65° L 50°", Second(Report(3, 60, At(18, 63)), German));
        Assert.Equal("12 PM", ForecastText.Hour(Now.Date.AddHours(12), Us));
        Assert.Equal("Updated just now", ForecastText.Updated(TimeSpan.FromSeconds(20)));
        Assert.Equal("Updated 10 min ago", ForecastText.Updated(TimeSpan.FromMinutes(10.9)));
        Assert.Equal("Updated 1 hour ago", ForecastText.Updated(TimeSpan.FromMinutes(61)));
        Assert.Equal("Updated 3 hours ago", ForecastText.Updated(TimeSpan.FromHours(3.5)));
        var forecast = Report(3, 60).Forecast!;
        Assert.Equal("8 mph SW", ForecastText.Wind(forecast, TemperatureUnit.Fahrenheit));
        Assert.Equal("8 km/h SW", ForecastText.Wind(forecast, TemperatureUnit.Celsius));
        Assert.Equal("N", ForecastText.Compass(359));
        Assert.Equal("", ForecastText.Chance(5));
        Assert.Equal("", ForecastText.Chance(null));
        Assert.Equal("6 PM, Rain, 60°, 90% chance of rain or snow", ForecastText.SpokenHour(At(18, 63), Us));
        Assert.Equal("Tomorrow, Cloudy, high 71°, low 51°, 20% chance of rain or snow", ForecastText.SpokenDay(forecast.Days[1], null, Now, Us));
    }

    [Fact]
    public void The_card_shows_the_next_8_hours_and_5_days_also_from_an_older_answer()
    {
        var forecast = Report(3, 60, Enumerable.Range(15, 24).Select(h => At(h, 3)).ToArray()).Forecast!;
        var hours = ForecastText.NextHours(forecast, Now.AddHours(3), 3);
        Assert.Equal(8, hours.Count);
        Assert.Equal(19, hours[0].Time.Hour);
        var days = ForecastText.NextDays(forecast, Now);
        Assert.Equal(5, days.Count);
        Assert.Equal("Tomorrow", ForecastText.DayName(days[0].Date, Now, Us));
        Assert.Equal("Wednesday", ForecastText.DayName(days[1].Date, Now, Us));
        Assert.Equal(5, ForecastText.NextDays(forecast, Now.AddHours(10)).Count); // past midnight
    }

    [Theory]
    [InlineData(63, 30, 100, 63)]    // likely enough: rain
    [InlineData(63, 29, 100, 3)]     // cloud
    [InlineData(53, 22, 60, 2)]      // sun and cloud
    [InlineData(53, 22, 30, 1)]      // mostly sunny
    [InlineData(73, 10, 10, 0)]      // sun
    [InlineData(95, 24, 85, 3)]
    [InlineData(95, 24, null, 3)]    // cloud cover not known
    [InlineData(63, null, 10, 63)]   // chance not known: nothing hidden
    [InlineData(2, 5, 100, 2)]       // not rain: as forecast
    public void The_hours_draw_rain_snow_and_storms_only_from_30_percent(int code, int? chance, int? clouds, int shown)
    {
        Assert.Equal(shown, ForecastText.Shown(code, chance, clouds));
        var forecast = Report(3, 60).Forecast! with { Hours = [new(Now.Date.AddHours(17), 60, code, true, chance, clouds)] };
        Assert.Equal((shown, chance), (ForecastText.NextHours(forecast, Now, 3).Single().Code, ForecastText.NextHours(forecast, Now, 3).Single().Chance)); // the percentage stays
    }

    // ---------- Days ----------

    private static readonly DateTime Tomorrow = Now.Date.AddDays(1);

    /// <summary>Tomorrow hour by hour: light from 6 to 20, with the clouds given for the day and for the night.</summary>
    private static HourForecast[] Hourly(int byDay, int byNight, Func<int, (int Code, int Chance)>? weather = null) =>
        Enumerable.Range(0, 24).Select(h => new HourForecast(Tomorrow.AddHours(h), 60, weather?.Invoke(h).Code ?? 3, h is >= 6 and <= 20, weather?.Invoke(h).Chance ?? 0, h is >= 6 and <= 20 ? byDay : byNight)).ToArray();

    private static DayForecast ShownDay(int code, int? chance, HourForecast[] hours) =>
        ForecastText.NextDays(Report(3, 60).Forecast! with { Days = [new(Tomorrow, 70, 50, code, chance)], Hours = hours }, Now).Single();

    [Theory]
    [InlineData(12, 0)]
    [InlineData(13, 1)]
    [InlineData(37, 1)]
    [InlineData(38, 2)]
    [InlineData(74, 2)]
    [InlineData(75, 3)]
    public void A_dry_day_goes_by_its_clouds_between_sunrise_and_sunset(int clouds, int shown)
    {
        foreach (int night in new[] { 0, 100 }) // clouds at night don't count
        {
            Assert.Equal(shown, ShownDay(3, 5, Hourly(clouds, night)).Code);      // "cloudy" is only the day's cloudiest hour
            Assert.Equal(shown, ShownDay(63, 29, Hourly(clouds, night)).Code);    // rain is unlikely
            Assert.Equal(63, ShownDay(63, 30, Hourly(clouds, night)).Code);
            Assert.Equal(63, ShownDay(63, null, Hourly(clouds, night)).Code);
        }
        Assert.Equal(2, ShownDay(2, 5, []).Code);  // no hours: as forecast
        Assert.Equal(3, ShownDay(63, 10, []).Code);
    }

    [Fact]
    public void Fog_is_drawn_only_for_a_day_that_is_mostly_foggy()
    {
        Assert.Equal(0, ShownDay(45, 0, Hourly(10, 10, h => (h < 9 ? 45 : 0, 0))).Code);
        Assert.Equal(45, ShownDay(45, 0, Hourly(100, 10, h => (h < 18 ? 45 : 0, 0))).Code);
    }

    [Theory]
    [InlineData(80, 90, 7, 11, "Morning", "Showers in the morning")]
    [InlineData(95, 90, 12, 17, "Afternoon", "Thunderstorms in the afternoon")]
    [InlineData(99, 90, 13, 14, "Afternoon", "Thunderstorms in the afternoon")]
    [InlineData(73, 90, 18, 23, "Evening", "Snow in the evening")]
    [InlineData(63, 90, 0, 5, "Before 6 AM", "Rain before 6 AM")]
    [InlineData(63, 90, 2, 9, "Until noon", "Rain until noon")]
    [InlineData(63, 90, 8, 15, "Until 6 PM", "Rain in the morning and afternoon")]
    [InlineData(65, 90, 14, 20, "From noon", "Heavy rain in the afternoon and evening")]
    [InlineData(80, 49, 19, 21, "Evening", "Possible showers in the evening")]
    [InlineData(63, 90, 8, 20, null, null)]  // three quarters: most of the day
    [InlineData(3, 90, 8, 9, null, null)]    // dry
    public void A_day_says_when_its_rain_is_likely(int code, int chance, int from, int to, string? line, string? spoken)
    {
        var hours = Hourly(90, 90, h => h >= from && h <= to ? (code, chance) : (63, 20)); // the rest is too unlikely to count
        Assert.Equal(line is null ? null : new DayTimes(line, spoken!), ForecastText.Times(new(Tomorrow, 70, 50, code, chance), hours, Us));
    }

    [Fact]
    public void Times_with_a_gap_a_24_hour_clock_and_a_storm_within_rain()
    {
        DayTimes? times(int code, Func<int, (int, int)> hour, CultureInfo culture) => ForecastText.Times(new(Tomorrow, 70, 50, code, 80), Hourly(90, 90, hour), culture);
        Assert.Equal(new DayTimes("On and off", "Rain in the morning and evening"), times(63, h => (h is 8 or 20 ? 63 : 3, 80), Us));
        Assert.Equal("Before 06:00", times(63, h => (h < 5 ? 63 : 3, 80), German)!.Short);
        Assert.Equal(new DayTimes("Afternoon", "Thunderstorms in the afternoon"), times(95, h => (h == 11 ? 63 : h == 13 ? 95 : 3, 80), Us)); // the storm's own time
        Assert.Null(times(95, h => (h == 13 ? 95 : 63, 80), Us)); // wet nearly all day: "Afternoon" would read as dry before
        var day = new DayForecast(Tomorrow, 70, 50, 80, 60);
        Assert.Equal("Tomorrow, Showers in the morning, high 70°, low 50°, 60% chance of rain or snow", ForecastText.SpokenDay(day, new("Morning", "Showers in the morning"), Now, Us));
        Assert.Contains("ToolTipService.SetToolTip(row, times.Spoken)", Source("MenuWindow.WeatherCard.cs"));
    }

    [Fact]
    public void The_row_the_card_and_the_day_list_use_the_same_words_and_pictures()
    {
        var row = Source("MenuWindow.xaml.cs");
        var card = Source("MenuWindow.WeatherCard.cs");
        Assert.Contains("ApplyWeatherIcon(WeatherText.KindFor(now.Report.Code), now.Report.IsDay);", row);
        Assert.Contains("CardIcon(kind, report.IsDay,", card);
        Assert.Contains("CardIcon(WeatherText.KindFor(hour.Code), hour.IsDay, WeatherArt.ListSize)", card);
        Assert.Contains("CardIcon(WeatherText.KindFor(day.Code), true, WeatherArt.ListSize)", card);
        int[] codes = [0, 1, 2, 3, 45, 48, 51, 53, 55, 56, 57, 61, 63, 65, 66, 67, 71, 73, 75, 77, 80, 81, 82, 85, 86, 95, 96, 99]; // all of Open-Meteo's
        foreach (int code in codes) // each picture's word is in what is said for it
        {
            string? word = WeatherText.KindFor(code) switch
            {
                WeatherKind.Showers or WeatherKind.SnowShowers => "showers", WeatherKind.Rain or WeatherKind.HeavyRain => code == 82 ? "showers" : "rain",
                WeatherKind.Snow or WeatherKind.HeavySnow => "snow", WeatherKind.Storm => "thunderstorm", WeatherKind.Fog => "fog", WeatherKind.Drizzle => "drizzle",
                WeatherKind.MostlySunny => "mostly", WeatherKind.PartlyCloudy => "partly", WeatherKind.Clear => "sunny", _ => "cloudy",
            };
            Assert.Contains(word, WeatherText.Words(code, true), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Rain_that_falls_now_is_never_hidden()
    {
        var forecast = Report(63, 60, At(16, 63, 20), At(17, 53, 10), At(18, 3, 5), At(19, 63, 20)).Forecast!;
        Assert.Equal([63, 53, 3, 3], ForecastText.NextHours(forecast, Now, 63).Select(h => h.Code)); // until its first dry hour
        Assert.Equal([3, 3, 3, 3], ForecastText.NextHours(forecast, Now, 3).Select(h => h.Code));   // dry now
    }

    [Fact]
    public void One_answer_holds_it_all_and_a_missing_detail_leaves_the_row_working()
    {
        const string answer = """
            {"utc_offset_seconds":-14400,
             "current":{"temperature_2m":55.2,"weather_code":63,"is_day":1,"apparent_temperature":48.4,"relative_humidity_2m":88,"wind_speed_10m":16.1,"wind_direction_10m":44},
             "hourly":{"time":["2026-06-15T15:00","2026-06-15T16:00"],"temperature_2m":[55,54],"weather_code":[63,3],"is_day":[1,1],"precipitation_probability":[90,null]},
             "daily":{"time":["2026-06-15"],"temperature_2m_max":[59],"temperature_2m_min":[46],"weather_code":[63],"precipitation_probability_max":[95],
                      "sunrise":["2026-06-15T05:40"],"sunset":["2026-06-15T20:31"]}}
            """;
        var report = OpenMeteo.ParseForecast(answer, TemperatureUnit.Fahrenheit)!;
        Assert.Equal("Feels like 48°", ForecastText.FeelsLike(report.Forecast!));
        Assert.Equal(new RowExtra("Rain until 4 PM", "Rain until 4 PM"), ForecastText.Extra(report, Now, Us));
        Assert.Null(report.Forecast!.Hours[1].Chance);
        Assert.Equal(new DateTime(2026, 6, 15, 20, 31, 0), report.Forecast.Sunset);
        var now = new WeatherNow(new(1, 2, "Townname", "US"), report, new DateTime(2026, 6, 15, 19, 0, 0, DateTimeKind.Utc));
        Assert.Equal(Now, now.PlaceTime(new DateTime(2026, 6, 15, 19, 10, 0, DateTimeKind.Utc))); // the place's clock, not the PC's

        var without = OpenMeteo.ParseForecast(answer.Replace("\"sunset\"", "\"other\""), TemperatureUnit.Fahrenheit)!;
        Assert.Null(without.Forecast);
        Assert.Equal("55° Rain", WeatherText.Headline(without));
    }

    [Fact]
    public void When_reading_fails_the_last_forecast_stays_for_a_while()
    {
        var at = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
        var last = new WeatherNow(new(1, 2, "Townname", "US"), Report(3, 60), at);
        Assert.Same(last, WeatherService.Next(last, WeatherResult.Failed, true, at.AddHours(3)));
        Assert.Null(WeatherService.Next(last, WeatherResult.Failed, true, at.AddHours(6)));
        Assert.Null(WeatherService.Next(last, WeatherResult.Failed, false, at.AddHours(1))); // another place or unit
        Assert.Null(WeatherService.Next(last, WeatherResult.NoPlace, true, at.AddHours(1)));
        var fresh = last with { ReadAt = at.AddHours(1) };
        Assert.Same(fresh, WeatherService.Next(last, new(fresh, false), false, at.AddHours(1)));
    }

    // ---------- The card in the menu ----------

    [Fact]
    public void The_card_opens_on_a_click_and_closes_without_closing_the_menu()
    {
        var xaml = Source("MenuWindow.xaml");
        var code = Source("MenuWindow.xaml.cs");
        var card = Source("MenuWindow.WeatherCard.cs");
        Assert.Contains("<Flyout x:Name=\"WeatherFlyout\">", xaml); // a flyout: Esc or a click beside it closes only itself
        Assert.Contains("if (WeatherService.Current is not null) OpenWeatherCard();", code);
        foreach (var hover in new[] { "PointerEntered", "PointerMoved" })
        {
            Assert.DoesNotContain(hover, card);
            Assert.DoesNotContain(hover, xaml[xaml.IndexOf("x:Name=\"WeatherRow\"", StringComparison.Ordinal)..xaml.IndexOf("x:Name=\"ClockCard\"", StringComparison.Ordinal)]);
        }
        Assert.Contains("WeatherFlyout.Hide();", code); // the menu takes its card along
        Assert.Contains("Launcher.Open(WeatherService.ClickUrl(now.Place, App.Settings.Current.WebSearchEngine));", card);
        Assert.DoesNotContain("RefreshIfStaleAsync", card); // it opens with what is known and fetches nothing
        Assert.Contains("if (_highContrast) return SimpleWeather(", card);
        Assert.DoesNotContain("CardTemperature.Foreground", card + Source("MenuWindow.WeatherAlerts.cs")); // out of date until the card opens
    }

    [Fact]
    public void Rain_chances_are_readable_on_the_card()
    {
        foreach (var (text, back) in new[] { (new Rgb(0x8F, 0xC0, 0xF5), new Rgb(0x2C, 0x2C, 0x2C)), (new Rgb(0x1F, 0x5F, 0x9F), new Rgb(0xF3, 0xF3, 0xF3)) })
            Assert.True(PanelIcons.Contrast(text, back) >= 4.5);
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("x:Key=\"PortaRainTextBrush\" Color=\"#8FC0F5\"", xaml);
        Assert.Contains("x:Key=\"PortaRainTextBrush\" Color=\"#1F5F9F\"", xaml);
    }

    private static string Source(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", file));
}
