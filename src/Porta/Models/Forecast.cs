using System.Globalization;

namespace Porta.Models;

/// <summary>One hour of the forecast, in the place's own time. Chance is the chance of rain or snow and Clouds the cloud cover, both in percent, if known.</summary>
public sealed record HourForecast(DateTime Time, double Temperature, int Code, bool IsDay, int? Chance, int? Clouds = null);

/// <summary>One day of the forecast.</summary>
public sealed record DayForecast(DateTime Date, double High, double Low, int Code, int? Chance);

/// <summary>When a day's rain, snow or storm is likely: "Morning" for the eye, "Showers in the morning" in full.</summary>
public sealed record DayTimes(string Short, string Spoken);

/// <summary>What the weather card shows beyond the row. Times are the place's own; UtcOffset turns the PC's clock into them.</summary>
public sealed record WeatherForecast(TimeSpan UtcOffset, double FeelsLike, int Humidity, double Wind, int WindFrom,
    DateTime Sunrise, DateTime Sunset, IReadOnlyList<HourForecast> Hours, IReadOnlyList<DayForecast> Days)
{
    /// <summary>Every sunrise and sunset of the forecast.</summary>
    public IReadOnlyList<SunTime> SunTimes { get; init; } = [new(Sunrise, true), new(Sunset, false)];
}

/// <summary>A sunrise, or else a sunset, in the place's own time.</summary>
public sealed record SunTime(DateTime Time, bool Rises);

/// <summary>One place in the card's hourly list: an hour, or a sunrise or sunset between two.</summary>
public sealed record HourSlot(HourForecast? Hour, SunTime? Sun);

/// <summary>Today's high, and today's low or the one of the coming night.</summary>
public sealed record TodayRange(double High, double Low, bool Tonight);

/// <summary>What takes the town's place on the row, before the high and low: short for the eye, in full for a screen reader.</summary>
public sealed record RowExtra(string Short, string Spoken);

/// <summary>The row's second line and the card's words, worked out from the forecast. No Windows calls, so it can be tested.</summary>
public static class ForecastText
{
    /// <summary>Rain or snow counts when the hour's weather is rain or snow and it's at least this likely.</summary>
    public const int LikelyPercent = 50;

    /// <summary>The card's lists draw rain, snow or a storm from this chance; below it, the sun or cloud that fits.</summary>
    public const int ShownPercent = 30;

    /// <summary>
    /// The weather to draw and say for an hour in the card's list: unlikely rain, snow or storms give way to the cloud
    /// cover. An unknown chance hides nothing.
    /// </summary>
    public static int Shown(int code, int? chance, int? clouds) =>
        Falling(code) is null || chance is null or >= ShownPercent ? code : CodeFor(clouds);

    /// <summary>The weather code for a cloud cover in percent: sunny, mostly sunny, partly cloudy or cloudy.</summary>
    public static int CodeFor(int? clouds) => clouds switch { < 13 => 0, < 38 => 1, < 75 => 2, _ => 3 };

    /// <summary>The weather now from Open-Meteo: in dry weather by its cloud cover, so a partly cloudy sky is never "Sunny".</summary>
    public static int Now(int code, int? clouds) => code is >= 0 and <= 3 && clouds is not null ? CodeFor(clouds) : code;

    /// <summary>From this hour until midnight the low is the one still to come: the coldest hour up to 8 AM.</summary>
    public const int TonightFrom = 15, TonightUntil = 8;

    public static TodayRange Today(WeatherReport report, DateTime placeNow)
    {
        double high = report.High, low = report.Low;
        // An answer from before midnight: the new day's own values.
        if (report.Forecast is { Days: [var first, ..] } f && first.Date.Date != placeNow.Date && f.Days.FirstOrDefault(d => d.Date.Date == placeNow.Date) is { } today)
            (high, low) = (today.High, today.Low);
        if (placeNow.Hour < TonightFrom || report.Forecast is not { } forecast) return new(high, low, false);
        var until = placeNow.Date.AddDays(1).AddHours(TonightUntil);
        var night = forecast.Hours.Where(h => h.Time > placeNow && h.Time <= until).ToArray();
        return night.Length == 0 || night.Max(h => h.Time) < until ? new(high, low, false) : new(high, night.Min(h => h.Temperature), true);
    }

    /// <summary>"Measured at 3:53 PM · National Weather Service", or "Estimated at 3:45 PM · Open-Meteo": where the weather now comes from.</summary>
    public static string Source(WeatherReport report, CultureInfo culture)
    {
        var at = report.At is { } time ? " at " + time.ToString("t", culture) : "";
        return report.Station is null ? $"Estimated{at} · Open-Meteo" : $"Measured{at} · National Weather Service";
    }

    /// <summary>
    /// The same for a day. The forecast's code is the day's most notable hour, so a dry day goes by its average cloud cover
    /// between sunrise and sunset instead (fog stays when most of those hours have it).
    /// </summary>
    private static int ShownDay(DayForecast day, IReadOnlyList<HourForecast> hours)
    {
        bool falls = Falling(day.Code) is not null;
        if (falls && day.Chance is null or >= ShownPercent) return day.Code;
        var daylight = hours.Where(h => h.Time.Date == day.Date.Date && h.IsDay).ToArray();
        if (daylight.Length > 0 && daylight.Count(h => WeatherText.KindFor(h.Code) == WeatherKind.Fog) * 2 > daylight.Length) return 45;
        return daylight.Average(h => h.Clouds) is { } clouds ? CodeFor((int)Math.Round(clouds, MidpointRounding.AwayFromZero)) : falls ? 3 : day.Code;
    }

    /// <summary>How far ahead the row looks.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromHours(6);

    /// <summary>How many hours and days the card shows.</summary>
    public const int Hours = 8, Days = 5;

    /// <summary>"Feels like" is worth the line from this difference: 7° Fahrenheit, about 4° Celsius.</summary>
    public static int FeelsDifferent(TemperatureUnit unit) => unit == TemperatureUnit.Celsius ? 4 : 7;

    private static string? Falling(int code) => WeatherText.KindFor(code) switch
    {
        WeatherKind.Drizzle or WeatherKind.Showers or WeatherKind.Rain or WeatherKind.HeavyRain => "Rain",
        WeatherKind.SnowShowers or WeatherKind.Snow or WeatherKind.HeavySnow => "Snow",
        WeatherKind.Storm => "Storm",
        _ => null,
    };

    /// <summary>
    /// The one most useful thing, or null for the town; the high and low follow either. Rain, snow or a storm starting or ending within
    /// 6 hours, then "Feels like" when it differs enough.
    /// </summary>
    public static RowExtra? Extra(WeatherReport report, DateTime placeNow, CultureInfo culture)
    {
        if (report.Forecast is not { } forecast) return null;
        var now = Falling(report.Code);
        foreach (var hour in forecast.Hours.Where(h => h.Time > placeNow && h.Time <= placeNow + Ahead).OrderBy(h => h.Time))
        {
            var then = hour.Chance is null or >= LikelyPercent ? Falling(hour.Code) : null;
            if (then == now) continue;
            var at = Hour(hour.Time, culture);
            // A storm easing into rain is the end of the storm, not the start of rain.
            return now is not null && (then is null || (now == "Storm" && then == "Rain"))
                ? new($"{now} until {at}", $"{now} until {at}") : new($"{then} {at}", $"{then} around {at}");
        }
        int feels = Whole(forecast.FeelsLike);
        return Math.Abs(feels - Whole(report.Temperature)) >= FeelsDifferent(report.Unit)
            ? new($"Feels {WeatherText.Degrees(forecast.FeelsLike)}", $"Feels like {feels} degrees") : null;
    }

    public static string FeelsLike(WeatherForecast forecast) => $"Feels like {WeatherText.Degrees(forecast.FeelsLike)}";

    /// <summary>
    /// The hours still to come, also when the forecast is a few hours old, as the card shows them (<see cref="Shown"/>).
    /// What falls now is never hidden: the wet hours straight after it stay as they are.
    /// </summary>
    public static IReadOnlyList<HourForecast> NextHours(WeatherForecast forecast, DateTime placeNow, int codeNow)
    {
        bool falling = Falling(codeNow) is not null;
        var hours = new List<HourForecast>();
        foreach (var hour in forecast.Hours.Where(h => h.Time > placeNow).OrderBy(h => h.Time).Take(Hours))
        {
            falling = falling && Falling(hour.Code) is not null;
            hours.Add(falling ? hour : hour with { Code = Shown(hour.Code, hour.Chance, hour.Clouds) });
        }
        return hours;
    }

    /// <summary>The next hours with the sunrise or sunset between them, which takes one of the places.</summary>
    public static IReadOnlyList<HourSlot> HourList(WeatherForecast forecast, DateTime placeNow, int codeNow)
    {
        var hours = NextHours(forecast, placeNow, codeNow);
        if (hours.Count == 0) return [];
        return hours.Select(h => (h.Time, Slot: new HourSlot(h, null)))
            .Concat(forecast.SunTimes.Where(s => s.Time > placeNow && s.Time <= hours[^1].Time).Select(s => (s.Time, Slot: new HourSlot(null, s))))
            .OrderBy(x => x.Time).ThenBy(x => x.Slot.Sun is null).Take(Hours).Select(x => x.Slot).ToArray();
    }

    /// <summary>"4:42", or "16:42" where Windows uses a 24-hour clock: the word under it says which half of the day.</summary>
    public static string ShortTime(DateTime time, CultureInfo culture) =>
        culture.DateTimeFormat.ShortTimePattern.Contains('H') ? time.ToString("t", culture) : time.ToString("h:mm", culture);

    /// <summary>The days after today, as the card shows them.</summary>
    public static IReadOnlyList<DayForecast> NextDays(WeatherForecast forecast, DateTime placeNow) =>
        forecast.Days.Where(d => d.Date.Date > placeNow.Date).OrderBy(d => d.Date).Take(Days)
            .Select(d => d with { Code = ShownDay(d, forecast.Hours) }).ToArray();

    /// <summary>
    /// When the rain, snow or storm a day is drawn with is likely, from its hours. Null for a dry day, and for one that is wet
    /// in three or four of its quarters: that is most of the day.
    /// </summary>
    public static DayTimes? Times(DayForecast day, IReadOnlyList<HourForecast> hours, CultureInfo culture)
    {
        if (Falling(day.Code) is not { } what) return null;
        var wet = hours.Where(h => h.Time.Date == day.Date.Date && Falling(h.Code) is not null && h.Chance is null or >= ShownPercent).ToArray();
        static int[] Quarters(IEnumerable<HourForecast> list) => list.Select(h => h.Time.Hour / 6).Distinct().Order().ToArray();
        if (Quarters(wet).Length > 2) return null;
        string six = Hour(day.Date.Date.AddHours(6), culture), evening = Hour(day.Date.Date.AddHours(18), culture);
        // The times of what is drawn: a storm's own hours, not those of the rain around it.
        (string Short, string When)? times = Quarters(wet.Where(h => Falling(h.Code) == what)) switch
        {
            [0] => ($"Before {six}", $"before {six}"),
            [1] => ("Morning", "in the morning"),
            [2] => ("Afternoon", "in the afternoon"),
            [3] => ("Evening", "in the evening"),
            [0, 1] => ("Until noon", "until noon"),
            [1, 2] => ($"Until {evening}", "in the morning and afternoon"),
            [2, 3] => ("From noon", "in the afternoon and evening"),
            [0, 2] => ("On and off", $"before {six} and in the afternoon"),
            [0, 3] => ("On and off", $"before {six} and in the evening"),
            [1, 3] => ("On and off", "in the morning and evening"),
            _ => null,
        };
        if (times is not { } t) return null;
        var words = what == "Storm" ? "Thunderstorms" : WeatherText.Words(day.Code, true);
        return new(t.Short, $"{(day.Chance < LikelyPercent ? "Possible " + words.ToLowerInvariant() : words)} {t.When}");
    }

    public static string DayName(DateTime day, DateTime placeNow, CultureInfo culture) =>
        day.Date == placeNow.Date.AddDays(1) ? "Tomorrow" : culture.TextInfo.ToTitleCase(culture.DateTimeFormat.GetDayName(day.DayOfWeek));

    /// <summary>"6 PM", or "18:00" where Windows uses a 24-hour clock.</summary>
    public static string Hour(DateTime time, CultureInfo culture) =>
        culture.DateTimeFormat.ShortTimePattern.Contains('H') ? time.ToString("HH:mm", culture) : time.ToString("h tt", culture);

    /// <summary>"Updated 10 min ago".</summary>
    public static string Updated(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1)) return "Updated just now";
        if (age < TimeSpan.FromHours(1)) return $"Updated {(int)age.TotalMinutes} min ago";
        int hours = (int)age.TotalHours;
        return hours == 1 ? "Updated 1 hour ago" : $"Updated {hours} hours ago";
    }

    /// <summary>"8 mph SW": where the wind comes from; miles with Fahrenheit, kilometres with Celsius.</summary>
    public static string Wind(WeatherForecast forecast, TemperatureUnit unit) =>
        $"{Whole(forecast.Wind)} {(unit == TemperatureUnit.Celsius ? "km/h" : "mph")} {Compass(forecast.WindFrom)}";

    public static string Compass(int degrees) =>
        new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" }[(int)Math.Round(((degrees % 360) + 360) % 360 / 45.0, MidpointRounding.AwayFromZero) % 8];

    /// <summary>Rain chances under 10% are left out.</summary>
    public static string Chance(int? percent) => percent >= 10 ? $"{percent}%" : "";

    public static string SpokenHour(HourForecast h, CultureInfo culture) =>
        $"{Hour(h.Time, culture)}, {WeatherText.Words(h.Code, h.IsDay)}, {WeatherText.Degrees(h.Temperature)}{SpokenChance(h.Chance)}";

    public static string SpokenDay(DayForecast d, DayTimes? times, DateTime placeNow, CultureInfo culture) =>
        $"{DayName(d.Date, placeNow, culture)}, {times?.Spoken ?? WeatherText.Words(d.Code, true)}, high {WeatherText.Degrees(d.High)}, low {WeatherText.Degrees(d.Low)}{SpokenChance(d.Chance)}";

    private static string SpokenChance(int? percent) => percent >= 10 ? $", {percent}% chance of rain or snow" : "";

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
