namespace Porta.Models;

/// <summary>
/// The glass maths: how much of the wallpaper the tint covers for a Glass opacity, and how opacities saved by older
/// Porta versions move onto today's range. Coverage was measured over the wallpaper: only the acrylic's luminosity
/// layer covers it, and Windows doesn't let any app change the blur itself, so opacity is the one real control.
/// </summary>
public static class GlassLook
{
    /// <summary>
    /// How much of the wallpaper the tint covers, 0 to 1. Opacity 0 is the clearest glass (about 2.5%), 100 the most
    /// covered (about 62%), so some wallpaper always shows. The gentle curve (power 1.25) takes small steps at the
    /// clear end.
    /// </summary>
    public static float Coverage(int opacity) =>
        0.025f + 0.6f * MathF.Pow(Math.Clamp(opacity, 0, 100) / 100f, 1.25f);

    /// <summary>
    /// With "Blur behind menu" off, the tint's alpha never goes below this, chosen so the wallpaper shows clearly. Over
    /// mid-tone wallpaper white text keeps about 4.6:1 (the usual minimum for small text is 4.5:1); over bright areas
    /// it drops (about 2:1 over a bright wallpaper, 1.2:1 over pure white) until the opacity is raised. About 80%
    /// would keep 4.5:1 even over white.
    /// </summary>
    public const float ClearFloor = 0.10f;

    /// <summary>Tint alpha at opacity 100 with "Blur behind menu" off.</summary>
    public const float ClearTop = 0.90f;

    /// <summary>
    /// The tint's alpha, 0 to 1, with "Blur behind menu" off: the opacity slider runs from <see cref="ClearFloor"/>
    /// at 0 to <see cref="ClearTop"/> at 100. The curve (power 0.75) keeps the middle where the earlier straight line
    /// from 25% had it (opacity 45 is 54% either way), so saved settings look the same; only the clear end goes lower.
    /// </summary>
    public static float ClearAlpha(int opacity) =>
        ClearFloor + (ClearTop - ClearFloor) * MathF.Pow(Math.Clamp(opacity, 0, 100) / 100f, 0.75f);

    /// <summary>The opacity, in the slider's steps of 5, whose coverage is closest to <paramref name="coverage"/>.</summary>
    public static int OpacityForCoverage(float coverage)
    {
        float share = Math.Clamp((coverage - 0.025f) / 0.6f, 0f, 1f);
        return RoundToStep(100f * MathF.Pow(share, 1f / 1.25f));
    }

    /// <summary>
    /// Version 4 -> 5: Glass strength was removed. It only scaled the coverage (0.75x at 0, 1.35x at 100, capped at
    /// 65%), so the opacity that gives the same coverage on its own keeps the look.
    /// </summary>
    public static int FoldStrength(int opacity, int strength) =>
        OpacityForCoverage(Math.Min(Coverage(opacity) * (0.75f + 0.6f * strength / 100f), 0.65f));

    /// <summary>
    /// Version 3 -> 4: moves an opacity saved for the version 3 range (about 3% to 90% coverage, straight line) to the
    /// same place on the version 4 range: the share of the old range it covered becomes the same share of the new one.
    /// </summary>
    public static int OpacityOnNewRange(int oldOpacity) =>
        RoundToStep(100f * MathF.Pow(Math.Clamp(oldOpacity, 0, 100) / 100f, 1f / 1.25f));

    /// <summary>
    /// Version 2 -> 3: the opacity (on the version 3 range) that gives the look Porta had before opacity worked:
    /// coverage then came from strength alone (0.04 + 0.56 x strength, dark theme).
    /// </summary>
    public static int OpacityMatchingOldLook(int strength)
    {
        float old = 0.04f + 0.56f * strength / 100f;
        return RoundToStep((old / (0.75f + 0.6f * strength / 100f) - 0.03f) / 0.87f * 100f);
    }

    private static int RoundToStep(float opacity) => Math.Clamp((int)MathF.Round(opacity / 5f) * 5, 0, 100);
}
