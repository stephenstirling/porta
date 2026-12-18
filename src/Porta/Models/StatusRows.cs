using Windows.UI;

namespace Porta.Models;

/// <summary>
/// Spacing for the right panel's rows. Every row has the same space above and below its text: a one-line row is 38 px,
/// and a two-line row (Windows Update, Weather) is taller by exactly its small second line, so the gap between rows
/// stays the same. Sizes are in Windows' scaled pixels, so this holds at 100%, 125% and 150%.
/// </summary>
public static class RowLayout
{
    public const double RowHeight = 38;
    public const double StatusFontSize = 11, StatusLineHeight = 14;
    public const double TwoLineRowHeight = RowHeight + StatusLineHeight;

    public static double HeightFor(bool twoLines) => twoLines ? TwoLineRowHeight : RowHeight;

    /// <summary>The space above (and below) text of the given height in a row: the same for one- and two-line rows.</summary>
    public static double Gap(bool twoLines, double firstLineHeight) =>
        (HeightFor(twoLines) - firstLineHeight - (twoLines ? StatusLineHeight : 0)) / 2;
}

/// <summary>What the weather icon's parts are, for their colours.</summary>
public enum WeatherTint { Sun, Moon, Cloud, Rain, Snow, Bolt, Fog }

/// <summary>
/// The small badge on the Windows Update icon: orange for new updates, red for a restart, a green check when up to date;
/// none while checking or when the status couldn't be read.
/// </summary>
public enum UpdateBadge { None, Orange, Red, Green }

/// <summary>
/// Soft colours for the status rows' icons, like Windows' own weather and Settings icons, with darker matching ones in
/// light mode. Each has at least 3:1 contrast against the panel (Windows' dark and light surfaces).
/// </summary>
public static class StatusColours
{
    public static readonly Color DarkPanel = Rgb(0x20, 0x20, 0x20), LightPanel = Rgb(0xF3, 0xF3, 0xF3);

    public static Color Weather(WeatherTint tint, bool light) => (tint, light) switch
    {
        (WeatherTint.Sun, false) => Rgb(0xFF, 0xB9, 0x38),   // warm orange-yellow
        (WeatherTint.Sun, true) => Rgb(0xB4, 0x5F, 0x00),
        (WeatherTint.Moon, false) => Rgb(0xF5, 0xE6, 0xA3),  // pale yellow
        (WeatherTint.Moon, true) => Rgb(0x85, 0x6A, 0x00),
        (WeatherTint.Cloud, false) => Rgb(0xA8, 0xBE, 0xDA), // light blue-grey outline (the fill: CloudFill)
        (WeatherTint.Cloud, true) => Rgb(0x4A, 0x68, 0x8C),  // darker blue-grey
        (WeatherTint.Rain, false) => Rgb(0x5C, 0xA8, 0xFF),  // blue
        (WeatherTint.Rain, true) => Rgb(0x1F, 0x6F, 0xD1),
        (WeatherTint.Snow, false) => Rgb(0xFF, 0xFF, 0xFF),  // white
        (WeatherTint.Snow, true) => Rgb(0x4F, 0x7A, 0xA3),   // icy blue-grey: white doesn't show on light
        (WeatherTint.Bolt, false) => Rgb(0xFF, 0xD4, 0x3B),  // yellow
        (WeatherTint.Bolt, true) => Rgb(0x9A, 0x6A, 0x00),
        (WeatherTint.Fog, false) => Rgb(0xA8, 0xBE, 0xDA),   // the cloud's blue-grey
        _ => Rgb(0x4A, 0x68, 0x8C),
    };

    /// <summary>The cloud's soft, partly see-through pale blue-grey fill.</summary>
    public static Color CloudFill(bool light) =>
        light ? Color.FromArgb(0x46, 0x4A, 0x68, 0x8C) : Color.FromArgb(0x73, 0x6E, 0x8D, 0xB5);

    /// <summary>The sync arrows: a soft blue, like the Windows Settings icon.</summary>
    public static Color UpdateIcon(bool light) => light ? Rgb(0x00, 0x67, 0xC0) : Rgb(0x4C, 0xC2, 0xFF);

    /// <summary>The badge's colour; the power button's dot uses the same colours.</summary>
    public static Color Badge(UpdateBadge badge, bool light) => (badge, light) switch
    {
        (UpdateBadge.Orange, false) => Rgb(0xF7, 0x8C, 0x2A),
        (UpdateBadge.Orange, true) => Rgb(0xB8, 0x4D, 0x00),
        (UpdateBadge.Red, false) => Rgb(0xFF, 0x63, 0x5A),
        (UpdateBadge.Red, true) => Rgb(0xC4, 0x2B, 0x1C),
        (UpdateBadge.Green, false) => Rgb(0x6C, 0xCB, 0x5F),
        _ => Rgb(0x0F, 0x7B, 0x0F),                          // green, light mode
    };

    /// <summary>WCAG contrast ratio between two colours (1 to 21).</summary>
    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * channel(c.R) + 0.7152 * channel(c.G) + 0.0722 * channel(c.B);
    }

    /// <summary>
    /// The ring around the badge: the right panel's own colour (the glass tint, with the panel's thin white layer on
    /// top: 5% in dark mode, 22% in light), so the badge looks cut out of the arrows.
    /// </summary>
    public static Color BadgeRing(Color tint, bool light)
    {
        double white = light ? 0.22 : 0.05;
        byte mix(byte c) => (byte)Math.Round(c + (255 - c) * white);
        return Rgb(mix(tint.R), mix(tint.G), mix(tint.B));
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromArgb(255, r, g, b);
}
