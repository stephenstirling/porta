namespace Porta.Models;

/// <summary>
/// The one color of the search outline, selection, switches and links: Porta blue or Windows' accent color, lighter (dark
/// mode) or darker (light mode) where it would be hard to read.
/// </summary>
public static class Accent
{
    public const string Windows = "Windows"; // PortaSettings.AccentColor; anything else is Porta blue
    /// <summary>How strongly the color tints a selected row.</summary>
    public const double Selection = 0.20;
    private const double Readable = 4.5;

    public static readonly Rgb PortaBlue = PanelIcons.From(0x8AA8FF);
    private static readonly Rgb PortaBlueLight = PanelIcons.From(0x4A66C4), Ink = PanelIcons.From(0x10131B), White = new(255, 255, 255);

    /// <summary>What it is read on: the menu's glass, then the settings window's cards.</summary>
    public static Rgb[] Panels(bool light) => light ? [new(234, 240, 246), White] : [new(27, 31, 41), PanelIcons.From(0x282C36)];

    /// <summary>The color to use and the text color on it. <paramref name="windows"/> is Windows' accent, or null for Porta blue.</summary>
    public static (Rgb Color, Rgb TextOnIt) For(Rgb? windows, bool light)
    {
        var color = Fit(windows ?? (light ? PortaBlueLight : PortaBlue), light);
        return (color, PanelIcons.Contrast(color, Ink) > PanelIcons.Contrast(color, White) ? Ink : White);
    }

    internal static bool IsReadable(Rgb color, bool light)
    {
        var panels = Panels(light);
        return panels.All(p => PanelIcons.Contrast(color, p) >= Readable)
            && PanelIcons.Contrast(color, PanelIcons.Mix(panels[0], color, Selection)) >= Readable; // rows are only selected in the menu
    }

    /// <summary>Only the lightness moves (in OKLCH), so the color stays recognizable.</summary>
    private static Rgb Fit(Rgb start, bool light)
    {
        if (IsReadable(start, light)) return start;
        var (l, chroma, hue) = ToLch(start);
        var color = start;
        do
        {
            l += light ? -0.005 : 0.005;
            color = FromLch(l, chroma, hue);
        }
        while (!IsReadable(color, light) && l is > 0 and < 1);
        return color;
    }

    private static (double L, double C, double H) ToLch(Rgb c)
    {
        static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        double A = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, B = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, Math.Sqrt(A * A + B * B), Math.Atan2(B, A));
    }

    /// <summary>With less chroma where the screen can't show that much at this lightness.</summary>
    private static Rgb FromLch(double L, double C, double H)
    {
        for (; ; C *= 0.96)
        {
            double a = C * Math.Cos(H), b = C * Math.Sin(H);
            double l = Math.Pow(L + 0.3963377774 * a + 0.2158037573 * b, 3), m = Math.Pow(L - 0.1055613458 * a - 0.0638541728 * b, 3),
                s = Math.Pow(L - 0.0894841775 * a - 1.2914855480 * b, 3);
            double[] rgb = [4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
                -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s];
            if (C >= 0.002 && rgb.Any(v => v is < -0.0005 or > 1.0005)) continue;
            var bytes = rgb.Select(v => Math.Clamp(v, 0, 1))
                .Select(v => (byte)Math.Round(255 * (v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055))).ToArray();
            return new(bytes[0], bytes[1], bytes[2]);
        }
    }
}
