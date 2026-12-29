using System.Globalization;

namespace Porta.Models;

/// <summary>One hour of the forecast, in the place's own time. Chance is the chance of rain or snow and Clouds the cloud cover, both in percent, if known.</summary>
public sealed record HourForecast(DateTime Time, double Temperature, int Code, bool IsDay, int? Chance, int? Clouds = null);

/// <summary>One day of the forecast.</summary>
public sealed record DayForecast(DateTime Date, double High, double Low, int Code, int? Chance, int? Clouds = null);

/// <summary>What the weather card shows beyond the row. Times are the place's own; UtcOffset turns the PC's clock into them.</summary>
public sealed record WeatherForecast(TimeSpan UtcOffset, double FeelsLike, int Humidity, double Wind, int WindFrom,
    DateTime Sunrise, DateTime Sunset, IReadOnlyList<HourForecast> Hours, IReadOnlyList<DayForecast> Days);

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
    /// The weather to draw and say for an hour or day in the lists: unlikely rain, snow or storms give way to the cloud
    /// cover. An unknown chance hides nothing.
    /// </summary>
    public static int Shown(int code, int? chance, int? clouds) =>
        Falling(code) is null || chance is null or >= ShownPercent ? code : clouds switch { < 25 => 0, < 75 => 2, _ => 3 };

    /// <summary>How far ahead the row looks.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromHours(6);

    /// <summary>How many hours and days the card shows.</summary>
    public const int Hours = 8, Days = 5;

    /// <summary>"Feels like" is worth the line from this difference: 7° Fahrenheit, about 4° Celsius.</summary>
    public static int FeelsDifferent(TemperatureUnit unit) => unit == TemperatureUnit.Celsius ? 4 : 7;

    private static string? Falling(int code) => WeatherText.KindFor(code) switch
    {
        WeatherKind.Drizzle or WeatherKind.Rain => "Rain",
        WeatherKind.Snow => "Snow",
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

    /// <summary>The days after today, as the card shows them.</summary>
    public static IReadOnlyList<DayForecast> NextDays(WeatherForecast forecast, DateTime placeNow) =>
        forecast.Days.Where(d => d.Date.Date > placeNow.Date).OrderBy(d => d.Date).Take(Days)
            .Select(d => d with { Code = Shown(d.Code, d.Chance, d.Clouds) }).ToArray();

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

    public static string SpokenDay(DayForecast d, DateTime placeNow, CultureInfo culture) =>
        $"{DayName(d.Date, placeNow, culture)}, {WeatherText.Words(d.Code, true)}, high {WeatherText.Degrees(d.High)}, low {WeatherText.Degrees(d.Low)}{SpokenChance(d.Chance)}";

    private static string SpokenChance(int? percent) => percent >= 10 ? $", {percent}% chance of rain or snow" : "";

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
