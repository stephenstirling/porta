using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Porta.Models;
using Xunit;
using Xunit.Abstractions;

namespace Porta.Tests;

/// <summary>"Colored icons" in the right panel: size, contrast on every glass, the setting, Reset appearance and high contrast mode.</summary>
public sealed class PanelIconTests(ITestOutputHelper output)
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative)).Replace("\r\n", "\n");

    private static string Method(string code, string name)
    {
        var body = code[code.IndexOf(name, StringComparison.Ordinal)..];
        return body[..body.IndexOf("\n    }", StringComparison.Ordinal)];
    }

    private static readonly (string Name, PanelIcon Icon)[] Icons = typeof(PanelIcons)
        .GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(PanelIcon))
        .Select(f => (f.Name, (PanelIcon)f.GetValue(null)!)).ToArray();

    public static readonly string[] Tints = ["Midnight", "Slate", "Plum", "Warm", "Frost", "Wallpaper"];

    private static Rgb Tint(string name, bool light)
    {
        // From the source of PanelBackdrop.TintColor, so a changed tint is checked too: the first line that fits, as in C#.
        var lines = Method(Source("PanelBackdrop.cs"), "public static Color TintColor").Split('\n');
        var line = lines.First(l => l.Contains("FromArgb") &&
            (l.Contains($"\"{name}\"") || l.TrimStart().StartsWith('_')) && (light || !l.Contains("when light")));
        var c = Regex.Matches(line, "0x([0-9A-F]{2})").Select(m => Convert.ToByte(m.Groups[1].Value, 16)).ToArray();
        return new Rgb(c[0], c[1], c[2]);
    }

    private static readonly (string Name, Rgb[] Behind)[] Backgrounds =
    [
        ("white", [new(255, 255, 255)]), ("black", [new(0, 0, 0)]), ("mid-grey", [new(128, 128, 128)]),
        ("dark blue", [new(0x26, 0x36, 0x4A)]), ("light blue", [new(0xA9, 0xC3, 0xDC)]), ("orange", [new(0xE0, 0x80, 0x30)]),
        ("green", [new(0x30, 0xA0, 0x50)]),
    ];

    /// <summary>The panel over a background, with the glass as Porta sets it: "Keep text readable" on.</summary>
    private static (Rgb Darkest, Rgb Lightest) PanelFor(Rgb[] behind, string tint, bool light, bool blur, int opacity)
    {
        float At(int o) => blur ? GlassLook.Coverage(o) : GlassLook.ClearAlpha(o);
        var colour = Tint(tint, light);
        float clear = Readability.CoverFor(behind, colour, light, At(0));
        float cover = Math.Max(At(opacity), Readability.OnSlider(opacity, clear, At(0), At(100), At(opacity)));
        return PanelIcons.Panel(behind, colour, light, cover);
    }

    public static TheoryData<string, bool, bool> Looks()
    {
        var data = new TheoryData<string, bool, bool>();
        foreach (var tint in Tints)
            foreach (var light in new[] { false, true })
                foreach (var blur in new[] { true, false }) data.Add(tint, light, blur);
        return data;
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void Every_outline_keeps_3_to_1_on_every_tint_with_blur_on_and_off(string tint, bool light, bool blur)
    {
        double lowest = 99;
        string where = "";
        foreach (int opacity in new[] { 0, 25, PortaSettings.DefaultGlassOpacity, 75, 100 })
            foreach (var (background, behind) in Backgrounds)
            {
                var panel = PanelFor(behind, tint, light, blur, opacity);
                foreach (var (name, icon) in Icons)
                {
                    var colours = PanelIcons.Colours(icon, panel, light);
                    var edges = PanelIcons.Edges(icon, panel, light);
                    var shades = PanelIcons.Shades(icon, panel, light);
                    for (int i = 0; i < colours.Length; i++)
                    {
                        if (shades[i] is { } shade && edges[i] is null)
                            lowest = Math.Min(lowest, Math.Min(PanelIcons.Contrast(shade, panel.Darkest), PanelIcons.Contrast(shade, panel.Lightest)));
                        if (edges[i] is { } edge) colours[i] = edge; // the thin outline stands out for a bright fill
                        double contrast = icon.Parts[i].On is int under
                            ? PanelIcons.Contrast(colours[i], colours[under]) * 2 // details: 1.5:1 on the shape under them is enough
                            : Math.Min(PanelIcons.Contrast(colours[i], panel.Darkest), PanelIcons.Contrast(colours[i], panel.Lightest));
                        if (contrast < lowest) (lowest, where) = (contrast, $"{name} part {i} over {background}, opacity {opacity}");
                    }
                }
            }
        output.WriteLine($"{tint,-9} {(light ? "light" : "dark"),-5} blur {(blur ? "on " : "off")}: lowest {lowest:0.00} ({where})");
        Assert.True(lowest >= 3, $"{lowest:0.00}: {where}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_an_everyday_background_the_colours_are_the_approved_ones(bool light)
    {
        var panel = PanelFor([PanelIcons.UnreadBackground(light, readingFailed: false)], "Midnight", light, true, PortaSettings.DefaultGlassOpacity);
        foreach (var (name, icon) in Icons)
        {
            var colours = PanelIcons.Colours(icon, panel, light);
            for (int i = 0; i < colours.Length; i++)
            {
                int hex = light ? icon.Parts[i].Light : icon.Parts[i].Dark;
                int off = new[] { colours[i].R - (hex >> 16), colours[i].G - (hex >> 8 & 255), colours[i].B - (hex & 255) }.Max(Math.Abs);
                Assert.True(off <= 6, $"{name} part {i}: {off}"); // the sun is a hair darker in light mode, for its 3:1
            }
        }
    }

    [Fact]
    public void No_icon_is_as_strong_a_colour_as_the_badges()
    {
        foreach (var light in new[] { false, true })
        {
            double badge = new[] { UpdateBadge.Orange, UpdateBadge.Red, UpdateBadge.Green }.Min(b =>
            {
                var c = StatusColours.Badge(b, light);
                return Strength(new Rgb(c.R, c.G, c.B));
            });
            foreach (var tint in Tints)
                foreach (var (background, behind) in Backgrounds)
                    foreach (var (name, icon) in Icons)
                        foreach (var colour in PanelIcons.Colours(icon, PanelFor(behind, tint, light, true, 45), light)
                                     .Concat(PanelIcons.Edges(icon, PanelFor(behind, tint, light, true, 45), light).OfType<Rgb>())
                                     .Concat(PanelIcons.Shades(icon, PanelFor(behind, tint, light, true, 45), light).OfType<Rgb>()))
                            Assert.True(Strength(colour) < badge, $"{name} on {tint} over {background}, light {light}: {Strength(colour):0.000} >= {badge:0.000}");
        }
    }

    /// <summary>How strong a colour is: its OKLab chroma.</summary>
    private static double Strength(Rgb c)
    {
        static double lin(byte b) { double v = b / 255.0; return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        double r = lin(c.R), g = lin(c.G), b = lin(c.B);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        double A = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, B = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s;
        return Math.Sqrt(A * A + B * B);
    }

    [Fact]
    public void Drawings_fill_18_pixels_like_the_plain_icons_and_stay_inside_their_box()
    {
        Assert.Equal((20, 18), (PanelIcons.Box, PanelIcons.Slot));
        foreach (var (name, icon) in Icons)
        {
            var points = icon.Parts.SelectMany(p => Points(p.Data).Concat(p.Cut is null ? [] : Points(p.Cut))).ToList();
            double left = points.Min(p => p.X), right = points.Max(p => p.X), top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
            output.WriteLine($"{name,-16} {right - left:0.0} x {bottom - top:0.0}  ({left:0.0},{top:0.0}) to ({right:0.0},{bottom:0.0})");
            Assert.True(left >= 0 && top >= -0.01 && right <= 20 && bottom <= 20.01, name);
            if (!WeatherIcons.Contains(icon)) // clouds and the moon: their arcs reach past their end points
                Assert.InRange(Math.Max(right - left, bottom - top), 16, 20);
            Assert.All(icon.Parts, p => Assert.StartsWith("F1 M", p.Data)); // overlapping shapes add up instead of cutting holes
        }
    }

    /// <summary>The end points of a path that only uses absolute M, L, H, V, A, C and Z.</summary>
    private static IEnumerable<(double X, double Y)> Points(string data)
    {
        double x = 0, y = 0;
        foreach (Match m in Regex.Matches(data[3..], "([MLHVACZ])([^MLHVACZ]*)"))
        {
            var n = Regex.Matches(m.Groups[2].Value, @"-?[\d.]+").Select(v => double.Parse(v.Value, CultureInfo.InvariantCulture)).ToArray();
            switch (m.Groups[1].Value)
            {
                case "H": x = n[0]; break;
                case "V": y = n[0]; break;
                case "Z": continue;
                default: (x, y) = (n[^2], n[^1]); break;
            }
            yield return (x, y);
        }
    }

    private static readonly PanelIcon[] WeatherIcons = Enum.GetValues<WeatherKind>()
        .SelectMany(k => new[] { PanelIcons.Weather(k, true), PanelIcons.Weather(k, false) }).Distinct().ToArray();

    [Fact]
    public void Weather_icons_are_shaded_and_Cloudy_is_two_clouds_with_the_back_one_darker()
    {
        Assert.Equal(10, WeatherIcons.Length);
        Assert.All(WeatherIcons.SelectMany(i => i.Parts), p => Assert.True(p.DarkTo is not null && p.LightTo is not null));

        Assert.Equal(2, PanelIcons.Cloud.Parts.Length);
        foreach (var light in new[] { false, true })
        {
            var panel = PanelFor([PanelIcons.UnreadBackground(light, false)], "Midnight", light, true, PortaSettings.DefaultGlassOpacity);
            var colours = PanelIcons.Colours(PanelIcons.Cloud, panel, light);
            Assert.True(PanelIcons.Contrast(colours[0], colours[1]) >= 1.5 && colours[0].G < colours[1].G); // back, front
        }
        // In one colour the shapes behind keep a gap, or two clouds would be one blob.
        foreach (var icon in new[] { PanelIcons.Cloud, PanelIcons.SunBehindCloud, PanelIcons.MoonBehindCloud }) Assert.NotNull(icon.Parts[0].Cut);
        Assert.Contains("_highContrast ? part.Cut ?? part.Data : part.Data", Source("MenuWindow.WeatherCard.cs"));
        Assert.Contains("CardIcon(PanelIcons.Weather(kind, now.Report.IsDay), PanelIcons.Box)", Source("MenuWindow.xaml.cs")); // the row too
    }

    [Fact]
    public void Every_weather_has_a_drawing_and_night_has_the_moon()
    {
        foreach (var kind in Enum.GetValues<WeatherKind>()) Assert.NotEmpty(PanelIcons.Weather(kind, true).Parts);
        Assert.Same(PanelIcons.Sun, PanelIcons.Weather(WeatherKind.Clear, true));
        Assert.Same(PanelIcons.Moon, PanelIcons.Weather(WeatherKind.Clear, false));
        Assert.Same(PanelIcons.MoonBehindCloud, PanelIcons.Weather(WeatherKind.PartlyCloudy, false));
        Assert.Same(PanelIcons.Rain, PanelIcons.Weather(WeatherKind.Rain, false));
    }

    [Fact]
    public void In_light_mode_the_sun_and_moon_are_gold_with_a_thin_darker_outline()
    {
        var white = (new Rgb(255, 255, 255), new Rgb(255, 255, 255));
        foreach (var icon in new[] { PanelIcons.Sun, PanelIcons.SunBehindCloud, PanelIcons.Moon, PanelIcons.MoonBehindCloud })
        {
            int part = Array.FindIndex(icon.Parts, p => p.Edge is not null);
            var gold = PanelIcons.Colours(icon, white, true)[part];
            Assert.True(gold.R >= 0xE0 && gold.G >= 0xA0 && gold.B < 0x60, $"{gold}"); // bright and warm, not brown
            Assert.True(PanelIcons.Contrast(PanelIcons.Edges(icon, white, true)[part]!.Value, white.Item1) >= 3);
            Assert.All(PanelIcons.Edges(icon, (new(20, 24, 32), new(30, 34, 42)), false), Assert.Null); // dark mode is as before
        }
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void Warning_text_is_readable_on_every_tint(string tint, bool light, bool blur)
    {
        foreach (var (background, behind) in Backgrounds)
        {
            var panel = PanelFor(behind, tint, light, blur, PortaSettings.DefaultGlassOpacity);
            foreach (var (dark, lightColour) in new[] { (AlertText.WarningDark, AlertText.WarningLight), (AlertText.CalmDark, AlertText.CalmLight) })
            {
                var c = PanelIcons.TextColour(dark, lightColour, panel, light);
                double contrast = Math.Min(PanelIcons.Contrast(c, panel.Darkest), PanelIcons.Contrast(c, panel.Lightest));
                Assert.True(contrast >= 4.4, $"{contrast:0.00} over {background}");
            }
        }
    }

    [Fact]
    public void Only_what_is_behind_the_right_panel_counts()
    {
        // 4 x 2 patches: the left half black, the right half white; the panel is the right 40%.
        Rgb black = new(0, 0, 0), white = new(255, 255, 255);
        Rgb[] patches = [black, black, white, white, black, black, white, white];
        Assert.All(PanelIcons.BehindPanel(patches, 4, 0.4), p => Assert.Equal(white, p));
        Assert.Equal(8, PanelIcons.BehindPanel(patches, 4, 1).Count);
    }

    // ---------- Setting, Reset appearance, high contrast ----------

    [Fact]
    public void The_setting_is_on_by_default_and_saved()
    {
        Assert.True(new PortaSettings().ColoredIcons);
        Assert.True(JsonSerializer.Deserialize<PortaSettings>("{}")!.ColoredIcons); // settings from earlier versions
        var off = JsonSerializer.Serialize(new PortaSettings { ColoredIcons = false });
        Assert.False(JsonSerializer.Deserialize<PortaSettings>(off)!.ColoredIcons);
        Assert.Contains("x:Name=\"ColoredIconsToggle\" Header=\"Colored icons\"", Source("MenuWindow.xaml"));
        var toggled = Method(Source("MenuWindow.PanelIcons.cs"), "void ColoredIconsToggle_Toggled");
        Assert.Contains("App.Settings.Save();", toggled);
        Assert.Contains("ApplyPanelIcons();", toggled); // at once, no restart
        Assert.Contains("ColoredIconsToggle.IsOn = s.ColoredIcons;", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void Reset_appearance_turns_it_back_on() =>
        Assert.Contains("ColoredIconsToggle.IsOn = true;", Method(Source("MenuWindow.xaml.cs"), "void ResetGlassAppearance_Click"));

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]   // high contrast mode wins over the setting
    [InlineData(false, true, false)]
    public void High_contrast_mode_always_uses_the_plain_icons(bool setting, bool highContrast, bool colored)
    {
        Assert.Equal(colored, PanelIcons.Show(setting, highContrast));
        Assert.Contains("PanelIcons.Show(App.Settings.Current.ColoredIcons, highContrast)", Source("MenuWindow.PanelIcons.cs"));
        // Checked each time the menu opens, and there the two status icons drop their own colours too.
        Assert.Contains("ApplyPanelIcons();", Method(Source("MenuWindow.xaml.cs"), "private void ApplyReadableGlass()"));
        Assert.Contains("if (_highContrast) WindowsUpdateIcon.ClearValue(IconElement.ForegroundProperty);", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void The_bottom_buttons_stay_plain_and_the_panel_width_matches()
    {
        var code = Source("MenuWindow.PanelIcons.cs");
        foreach (var button in new[] { "PaletteButton", "SleepButton", "PowerButton", "LockButton" }) Assert.DoesNotContain(button, code);
        Assert.Contains("PanelWidth = 280", code);
        Assert.Contains("<ColumnDefinition Width=\"280\" />", Source("MenuWindow.xaml"));
    }
}
