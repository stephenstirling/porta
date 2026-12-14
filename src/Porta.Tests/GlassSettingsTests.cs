using System.Text.Json;
using Xunit;
using Porta.Models;
using Porta.Services;

namespace Porta.Tests;

public sealed class GlassSettingsTests
{
    private static PortaSettings LoadOld(string json)
    {
        var settings = JsonSerializer.Deserialize<PortaSettings>(json)!;
        SettingsStore.Migrate(settings);
        return settings;
    }

    [Theory]
    // Version 4 (strength still a slider): the same coverage from opacity alone.
    [InlineData(4, 45, 45, 45)]   // strength 45 is ~1x: the look stays at opacity 45
    [InlineData(4, 42, 20, 20)]   // the version 4 defaults keep their look
    [InlineData(4, 100, 0, 5)]    // 2.5% x 1.35 = 3.4%: the nearest step above clear
    [InlineData(4, 0, 50, 40)]    // weaker strength: lighter glass, so a lower opacity
    [InlineData(4, 100, 100, 100)]
    // Version 2 (released): strength set the look; it moves through every step to the same place.
    [InlineData(2, 55, 40, 50)]
    [InlineData(2, 42, 12, 40)]   // the version 2 defaults
    // Version 1: the old default strength 30 counts as the default.
    [InlineData(1, 30, 12, 40)]
    public void Old_settings_with_a_strength_load_and_fold_it_into_opacity(int version, int strength, int opacity, int expected)
    {
        var settings = LoadOld($$"""{ "Version": {{version}}, "GlassStrength": {{strength}}, "GlassOpacity": {{opacity}}, "GlassTint": "Frost" }""");

        Assert.Equal(expected, settings.GlassOpacity);
        Assert.Equal("Frost", settings.GlassTint);
        Assert.Equal(5, settings.Version);
        Assert.Null(settings.GlassStrength);
    }

    [Fact]
    public void A_folded_strength_is_no_longer_saved()
    {
        var settings = LoadOld("""{ "Version": 4, "GlassStrength": 45, "GlassOpacity": 45 }""");

        Assert.DoesNotContain("GlassStrength", JsonSerializer.Serialize(settings));
    }

    [Fact]
    public void Current_settings_are_left_alone()
    {
        var settings = LoadOld("""{ "Version": 5, "GlassOpacity": 35 }""");

        Assert.Equal(35, settings.GlassOpacity);
    }

    [Theory]
    [InlineData("""{ "Version": 4, "GlassStrength": 45, "GlassOpacity": 45 }""")]
    [InlineData("""{ "Version": 2, "GlassStrength": 55, "GlassOpacity": 40 }""")]
    [InlineData("""{ "Version": 5, "GlassOpacity": 45 }""")]
    public void Old_settings_load_with_blur_on(string json)
    {
        Assert.True(LoadOld(json).GlassBlur);
    }

    [Fact]
    public void Without_blur_white_text_stays_readable_over_mid_tone_wallpaper_at_every_opacity()
    {
        for (int opacity = 0; opacity <= 100; opacity += 5)
        {
            // Midnight (luma about 20) over a mid-grey wallpaper (128), blended as the window draws it. Over bright or
            // white areas the clearest settings fall below 4.5:1 by choice: see GlassLook.ClearFloor.
            double background = (1 - GlassLook.ClearAlpha(opacity)) * 128 + GlassLook.ClearAlpha(opacity) * 20;
            Assert.True(WhiteTextContrast(background) >= 4.5, $"opacity {opacity}: {WhiteTextContrast(background):0.00}:1");
        }
        Assert.Equal(GlassLook.ClearFloor, GlassLook.ClearAlpha(0));
        Assert.Equal(GlassLook.ClearTop, GlassLook.ClearAlpha(100));
    }

    private static double WhiteTextContrast(double luma)
    {
        double c = luma / 255;
        double linear = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        return 1.05 / (linear + 0.05);
    }

    [Fact]
    public void Coverage_runs_from_clear_to_mostly_covered()
    {
        Assert.InRange(GlassLook.Coverage(0), 0.02f, 0.03f);
        Assert.InRange(GlassLook.Coverage(100), 0.60f, 0.65f);
        for (int opacity = 0; opacity <= 100; opacity += 5)
            Assert.Equal(opacity, GlassLook.OpacityForCoverage(GlassLook.Coverage(opacity)));
    }
}
