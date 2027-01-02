using System.Globalization;
using Microsoft.UI.Xaml;

namespace Porta.Models;

public enum WeatherKind { Clear, MostlySunny, PartlyCloudy, Cloudy, Fog, Drizzle, Showers, Rain, HeavyRain, SnowShowers, Snow, HeavySnow, Storm }

public enum TemperatureUnit { Fahrenheit, Celsius }

/// <summary>
/// One symbol of a weather icon. The icon font the other rows use has only a sun, a moon, a cloud and a lightning
/// bolt, so the rest are built from its own shapes: a cloud with a drop, flake or bolt under it, the sun or moon behind
/// a cloud. Size is in pixels of the 18 px icon box; Tint picks its soft colour; OffsetX nudges a symbol sideways
/// (two raindrops).
/// </summary>
public sealed record IconLayer(string Glyph, double Size, HorizontalAlignment Horizontal, VerticalAlignment Vertical,
                               WeatherTint Tint, double OffsetX = 0);

/// <summary>The weather now and today's high and low, in the unit they were asked for.</summary>
public sealed record WeatherReport(double Temperature, int Code, bool IsDay, double High, double Low, TemperatureUnit Unit)
{
    /// <summary>The hours, days and details for the card; null when Open-Meteo left any of it out (the row still works).</summary>
    public WeatherForecast? Forecast { get; init; }

    /// <summary>The cloud cover now in percent, from Open-Meteo.</summary>
    public int? Clouds { get; init; }

    /// <summary>The station that measured the weather now; null when it is Open-Meteo's estimate.</summary>
    public string? Station { get; init; }

    /// <summary>When the weather now was measured or estimated, in the place's own time.</summary>
    public DateTime? At { get; init; }
}

/// <summary>What the weather row shows, worked out from Open-Meteo's answer (WMO weather codes).</summary>
public static class WeatherText
{
    public const string Sun = "\uE706", Moon = "\uE708", Cloud = "\uE753", Bolt = "\uE945", Drop = "\uEB42",
                        Flake = "\uEDAD", Waves = "\uEDA8";

    /// <summary>
    /// Porta's own cloud, drawn instead of the font's outline-only one so it can have a soft fill: a flat base and three
    /// round bumps, in an 18 x 18 box laid out like the font's (about 15 wide and 10 tall, resting on y = 14).
    /// </summary>
    public const string CloudShape = "M4.6,14 L13.6,14 A3.1,3.1 0 0 0 13.14,7.83 A4.6,4.6 0 0 0 4.03,8.05 A3,3 0 0 0 4.6,14 Z";

    /// <summary>The cloud's outline at 18 px, as thin as the font's own strokes.</summary>
    public const double CloudStroke = 1.5;

    public static WeatherKind KindFor(int code) => code switch
    {
        0 => WeatherKind.Clear,
        1 => WeatherKind.MostlySunny,
        2 => WeatherKind.PartlyCloudy,
        45 or 48 => WeatherKind.Fog,
        >= 51 and <= 57 => WeatherKind.Drizzle,
        65 or 67 or 82 => WeatherKind.HeavyRain,
        >= 61 and <= 66 => WeatherKind.Rain,
        80 or 81 => WeatherKind.Showers,
        75 or 86 => WeatherKind.HeavySnow,
        >= 71 and <= 77 => WeatherKind.Snow,
        85 => WeatherKind.SnowShowers,
        >= 95 and <= 99 => WeatherKind.Storm,
        _ => WeatherKind.Cloudy, // 3 (overcast) and anything new
    };

    /// <summary>A short condition, as on Windows' own weather.</summary>
    public static string Words(int code, bool isDay) => code switch
    {
        0 => isDay ? "Sunny" : "Clear",
        1 => isDay ? "Mostly sunny" : "Mostly clear",
        2 => "Partly cloudy",
        3 => "Cloudy",
        45 or 48 => "Fog",
        56 or 57 => "Freezing drizzle",
        >= 51 and <= 55 => "Drizzle",
        61 => "Light rain",
        63 => "Rain",
        65 => "Heavy rain",
        66 or 67 => "Freezing rain",
        80 or 81 => "Showers",
        82 => "Heavy showers",
        71 => "Light snow",
        73 => "Snow",
        75 => "Heavy snow",
        77 => "Snow grains",
        85 => "Snow showers",
        86 => "Heavy snow showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm, hail",
        _ => "Cloudy",
    };

    /// <summary>The plain symbols ("Colored icons" off) for an 18 px icon box; at night, clear and partly cloudy use the moon.</summary>
    public static IReadOnlyList<IconLayer> Icon(WeatherKind kind, bool isDay)
    {
        var (light, lightTint) = isDay ? (Sun, WeatherTint.Sun) : (Moon, WeatherTint.Moon);
        const HorizontalAlignment Left = HorizontalAlignment.Left, Right = HorizontalAlignment.Right, Centre = HorizontalAlignment.Center;
        const VerticalAlignment Top = VerticalAlignment.Top, Bottom = VerticalAlignment.Bottom, Middle = VerticalAlignment.Center;
        const WeatherTint C = WeatherTint.Cloud;
        return kind switch
        {
            WeatherKind.Clear => [new(light, 18, Centre, Middle, lightTint)],
            WeatherKind.MostlySunny or WeatherKind.PartlyCloudy => [new(light, isDay ? 11 : 10, Right, Top, lightTint), new(Cloud, 14, Left, Bottom, C)],
            WeatherKind.Fog => [new(Waves, 15, Centre, Middle, WeatherTint.Fog)],
            WeatherKind.Drizzle => [new(Cloud, 15, Centre, Top, C), new(Drop, 5, Centre, Bottom, WeatherTint.Rain)],
            WeatherKind.Rain or WeatherKind.HeavyRain or WeatherKind.Showers => [new(Cloud, 15, Centre, Top, C), new(Drop, 5, Centre, Bottom, WeatherTint.Rain, -2.5),
                                 new(Drop, 5, Centre, Bottom, WeatherTint.Rain, 2.5)],
            WeatherKind.Snow or WeatherKind.HeavySnow or WeatherKind.SnowShowers => [new(Cloud, 15, Centre, Top, C), new(Flake, 6, Centre, Bottom, WeatherTint.Snow)],
            WeatherKind.Storm => [new(Cloud, 15, Centre, Top, C), new(Bolt, 7, Centre, Bottom, WeatherTint.Bolt)],
            _ => [new(Cloud, 18, Centre, Middle, C)],
        };
    }

    /// <summary>
    /// Fahrenheit where the region uses it (the US), Celsius elsewhere, unless the setting picks one
    /// (<paramref name="celsius"/>: null = by region).
    /// </summary>
    public static TemperatureUnit UnitFor(bool? celsius, RegionInfo region) =>
        celsius switch
        {
            true => TemperatureUnit.Celsius,
            false => TemperatureUnit.Fahrenheit,
            null => region.IsMetric ? TemperatureUnit.Celsius : TemperatureUnit.Fahrenheit,
        };

    /// <summary>"41°": whole degrees, never "-0°".</summary>
    public static string Degrees(double value)
    {
        var whole = (int)Math.Round(value, MidpointRounding.AwayFromZero);
        return whole.ToString(CultureInfo.CurrentCulture) + "°";
    }

    /// <summary>First line: "41° Partly cloudy".</summary>
    public static string Headline(WeatherReport report) => $"{Degrees(report.Temperature)} {Words(report.Code, report.IsDay)}";

    /// <summary>"· H 45° L 32°", or from mid-afternoon "· H 45° Tonight 28°": shown in full after the town, which is shortened when it's too long.</summary>
    public static string HighLow(WeatherReport report, DateTime placeNow)
    {
        var range = ForecastText.Today(report, placeNow);
        return $"· H {Degrees(range.High)} {(range.Tonight ? "Tonight" : "L")} {Degrees(range.Low)}";
    }

    /// <summary>The row when there's no place to use: location off or refused, and no ZIP code or city set.</summary>
    public const string NoPlaceHeadline = "Weather", NoPlaceDetails = "Set your location";

    /// <summary>What a screen reader says for the row.</summary>
    public static string Spoken(string place, WeatherReport report, DateTime placeNow)
    {
        var range = ForecastText.Today(report, placeNow);
        return $"Weather in {place}: {Headline(report)}, high {Degrees(range.High)}, {(range.Tonight ? "tonight's low" : "low")} {Degrees(range.Low)}";
    }
}
