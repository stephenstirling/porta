namespace Porta.Models;

/// <summary>A screen colour, 0 to 255 per channel.</summary>
public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>
/// "Keep text readable on bright backgrounds": how much the glass must cover what is behind the menu so its text keeps
/// <see cref="TargetContrast"/> (the usual minimum for small text). The glass is treated as the tint laid over the
/// background at a coverage of 0 to 1. On a normal screen Windows mixes the two in sRGB; with HDR on it mixes in linear
/// light, which veils a bright background less, so there (or when HDR can't be told) both are worked out and the worse
/// one counts. The chosen look is never made clearer, only thicker where it must be.
/// </summary>
public static class Readability
{
    public const double TargetContrast = 4.5;

    /// <summary>Of the sampled patches behind the menu, the glass is fitted to this share; the brightest few may fall short.</summary>
    public const double Share = 0.95;

    /// <summary>Main text in dark mode is white; in light mode it is black at 89% (TextFillColorPrimary), over the glass.</summary>
    private const double LightTextAlpha = 0xE4 / 255.0;

    /// <summary>
    /// The coverage for the patches behind the menu: the chosen one when it is readable already, otherwise just enough
    /// more. No patches means the screen couldn't be read, and the <see cref="Floor"/> applies.
    /// </summary>
    public static float CoverFor(IReadOnlyList<Rgb>? behind, Rgb tint, bool light, float chosen, bool hdr)
    {
        if (behind is null || behind.Count == 0) return Floor(tint, light, chosen, hdr);
        var needed = behind.Select(b => CoverOver(b, tint, light, chosen, hdr)).Order().ToArray();
        return needed[Math.Clamp((int)Math.Ceiling(Share * needed.Length) - 1, 0, needed.Length - 1)];
    }

    /// <summary>The least span from "Clear" to "Frosted" once Clear has been made readable, so every slider step shows.</summary>
    public const float MinSpan = 0.30f;

    /// <summary>
    /// The coverage for the Glass opacity slider at <paramref name="opacity"/> when "Clear" has to be thicker to be
    /// readable: the slider then runs from <paramref name="readableClear"/> (as clear as can still be read) to at least
    /// <see cref="MinSpan"/> above it, up to solid, in even steps. When the clearest glass is readable already (dark
    /// backgrounds) it is exactly the chosen look, <paramref name="chosen"/>.
    /// </summary>
    /// <param name="clear">The coverage at opacity 0 without readability; <paramref name="frosted"/> the same at 100.</param>
    public static float OnSlider(int opacity, float readableClear, float clear, float frosted, float chosen)
    {
        if (readableClear <= clear + 0.005f) return chosen;
        float top = MathF.Max(frosted, MathF.Min(1f, readableClear + MinSpan));
        return readableClear + (top - readableClear) * Math.Clamp(opacity, 0, 100) / 100f;
    }

    /// <summary>
    /// The safety net when the screen can't be read: readable over the hardest background there is, white behind white
    /// text (dark mode) or black behind dark text (light mode).
    /// </summary>
    public static float Floor(Rgb tint, bool light, float chosen, bool hdr) =>
        CoverOver(light ? new Rgb(0, 0, 0) : new Rgb(255, 255, 255), tint, light, chosen, hdr);

    /// <summary>
    /// The least coverage, at or above <paramref name="chosen"/>, at which text over <paramref name="background"/>
    /// keeps the target contrast; where no coverage reaches it (a tint close to the text colour), the most readable one.
    /// </summary>
    public static float CoverOver(Rgb background, Rgb tint, bool light, float chosen, bool hdr)
    {
        chosen = Math.Clamp(chosen, 0f, 1f);
        if (Contrast(background, tint, light, chosen, hdr) >= TargetContrast) return chosen;
        if (Contrast(background, tint, light, 1f, hdr) < TargetContrast)
        {
            float best = chosen;
            for (int step = 1; step <= 20; step++)
            {
                float c = chosen + (1f - chosen) * step / 20f;
                if (Contrast(background, tint, light, c, hdr) > Contrast(background, tint, light, best, hdr) + 0.01) best = c;
            }
            return best;
        }
        float low = chosen, high = 1f;
        for (int i = 0; i < 14; i++)
        {
            float mid = (low + high) / 2f;
            if (Contrast(background, tint, light, mid, hdr) >= TargetContrast) high = mid; else low = mid;
        }
        return MathF.Min(1f, MathF.Ceiling(high * 100f) / 100f);
    }

    /// <summary>The contrast of the menu's main text over the glass: mixed in sRGB, or with HDR the worse of both ways.</summary>
    public static double Contrast(Rgb background, Rgb tint, bool light, float cover, bool hdr)
    {
        double srgb = ContrastOver(MixSrgb(background, tint, cover), light);
        return hdr ? Math.Min(srgb, ContrastOver(MixLinear(background, tint, cover), light)) : srgb;
    }

    private static double ContrastOver(double[] glass, bool light)
    {
        double glassL = Luminance(glass);
        // Light mode text is black at 89%, so a little of the glass shows through it.
        double textL = light ? Luminance(glass.Select(v => v * (1 - LightTextAlpha)).ToArray()) : 1.0;
        return (Math.Max(glassL, textL) + 0.05) / (Math.Min(glassL, textL) + 0.05);
    }

    /// <summary>The glass colour, 0 to 1 per sRGB channel, mixed in sRGB.</summary>
    private static double[] MixSrgb(Rgb b, Rgb t, float c) =>
        [Mix(b.R, t.R, c) / 255, Mix(b.G, t.G, c) / 255, Mix(b.B, t.B, c) / 255];

    /// <summary>The glass colour, 0 to 1 per sRGB channel, mixed in linear light.</summary>
    private static double[] MixLinear(Rgb b, Rgb t, float c) =>
        [ToSrgb(Mix(ToLinear(b.R / 255.0), ToLinear(t.R / 255.0), c)),
         ToSrgb(Mix(ToLinear(b.G / 255.0), ToLinear(t.G / 255.0), c)),
         ToSrgb(Mix(ToLinear(b.B / 255.0), ToLinear(t.B / 255.0), c))];

    private static double Mix(double background, double tint, float cover) => background + (tint - background) * cover;

    /// <summary>WCAG relative luminance of an sRGB colour (0 to 1 per channel).</summary>
    public static double Luminance(double[] srgb) =>
        0.2126 * ToLinear(srgb[0]) + 0.7152 * ToLinear(srgb[1]) + 0.0722 * ToLinear(srgb[2]);

    private static double ToLinear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    private static double ToSrgb(double v) => v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
}
