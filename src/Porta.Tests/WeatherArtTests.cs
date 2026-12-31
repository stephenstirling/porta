using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Models;
using Xunit;
using Xunit.Abstractions;

namespace Porta.Tests;

/// <summary>The coloured weather pictures: room around the row's one, contrast on every glass, and sharp at every scale.</summary>
public sealed class WeatherArtTests(ITestOutputHelper output)
{
    private static readonly WeatherKind[] Kinds = Enum.GetValues<WeatherKind>();
    private static readonly double[] Scales = [1, 1.25, 1.5, 1.75, 2];
    private static readonly (Rgb, Rgb) Dark = (new(0x1B, 0x1F, 0x29), new(0x1B, 0x1F, 0x29)), Light = (new(0xEA, 0xF0, 0xF6), new(0xEA, 0xF0, 0xF6));

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative)).Replace("\r\n", "\n");

    [Fact]
    public void On_the_row_every_part_keeps_6_px_from_the_text_and_stays_off_the_highlights_edge()
    {
        // The row's highlight starts 12 px left of the icon slot (the row's padding) and is 52 px high.
        Assert.Matches("x:Key=\"RailButton\"[\\s\\S]*?Property=\"Padding\" Value=\"12,0\"", Source("MenuWindow.xaml"));
        double most = 0, nearest = 99;
        foreach (var kind in Kinds)
            foreach (bool day in new[] { true, false })
                foreach (bool light in new[] { true, false })
                    foreach (double scale in Scales)
                    {
                        int px = WeatherArt.Pixels(WeatherArt.RowSize, scale);
                        var picture = WeatherArt.For(kind, day, light, light ? Light : Dark, px);
                        int left = WeatherArt.RowLeft(picture, px, scale);
                        string what = $"{kind}, day {day}, light {light}, {scale:P0}";
                        Assert.True((left + picture.Right) / scale <= WeatherArt.TextFrom - WeatherArt.TextGap + 0.001, what);
                        nearest = Math.Min(nearest, (left + picture.Left) / scale + 12);
                        most = Math.Max(most, (WeatherArt.Centred(px, scale) - left) / scale);
                        Assert.InRange(WeatherArt.Centred(px, scale) / scale + 17, 0, 52); // and above and below it has 9 px
                    }
        output.WriteLine($"moved left by at most {most:0.##} px; the highlight's edge is at least {nearest:0.##} px away");
        Assert.True(nearest >= 1 && most <= 2, $"{nearest} {most}");
    }

    [Theory]
    [MemberData(nameof(PanelIconTests.Looks), MemberType = typeof(PanelIconTests))]
    public void Every_outline_keeps_3_to_1_on_every_tint_with_blur_on_and_off(string tint, bool light, bool blur)
    {
        double lowest = 99;
        string where = "";
        foreach (int opacity in new[] { 0, 25, PortaSettings.DefaultGlassOpacity, 75, 100 })
            foreach (var (background, behind) in PanelIconTests.Backgrounds)
            {
                var panel = PanelIconTests.PanelFor(behind, tint, light, blur, opacity);
                foreach (var kind in Kinds)
                    foreach (bool day in new[] { true, false })
                        foreach (var stop in WeatherArt.For(kind, day, light, panel, 34).Parts.Where(p => p.Outline).SelectMany(p => p.Fill.Stops))
                        {
                            var seen = stop.Seen; // under its highlight or shadow
                            double contrast = Math.Min(PanelIcons.Contrast(seen, panel.Darkest), PanelIcons.Contrast(seen, panel.Lightest));
                            if (contrast < lowest) (lowest, where) = (contrast, $"{kind}, day {day}, over {background}, opacity {opacity}");
                        }
            }
        output.WriteLine($"{tint,-9} {(light ? "light" : "dark"),-5} blur {(blur ? "on " : "off")}: lowest {lowest:0.00} ({where})");
        Assert.True(lowest >= 3, $"{lowest:0.00}: {where}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void On_the_card_too_and_no_colour_is_as_strong_as_the_badges(bool light)
    {
        var back = light ? new Rgb(0xF3, 0xF3, 0xF3) : new Rgb(0x2C, 0x2C, 0x2C);
        Assert.Contains("CardDark = new(0x2C, 0x2C, 0x2C), CardLight = new(0xF3, 0xF3, 0xF3)", Source("MenuWindow.WeatherCard.cs"));
        double badge = new[] { UpdateBadge.Orange, UpdateBadge.Red, UpdateBadge.Green }.Min(b =>
        {
            var c = StatusColours.Badge(b, light);
            return PanelIconTests.Strength(new Rgb(c.R, c.G, c.B));
        });
        foreach (int px in new[] { 24, 36, 96, 144 })
            foreach (var kind in Kinds)
                foreach (bool day in new[] { true, false })
                    foreach (var part in WeatherArt.For(kind, day, light, (back, back), px).Parts)
                    {
                        if (part.Outline)
                            Assert.All(part.Fill.Stops, s => Assert.True(PanelIcons.Contrast(s.Seen, back) >= 3, $"{kind} {px}"));
                        if (part.Opacity == 1)
                            Assert.All(part.Fill.Stops.Where(s => s.Alpha == 1), s => Assert.True(PanelIconTests.Strength(s.Colour) < badge, $"{kind} {s.Colour}"));
                    }
    }

    [Fact]
    public void Every_weather_has_its_own_picture_by_day_and_night_in_dark_and_light()
    {
        foreach (int px in new[] { 24, 34, 96 })
        {
            string Drawn(WeatherKind k, bool day, bool light) => string.Join("|", WeatherArt.For(k, day, light, light ? Light : Dark, px).Parts.Select(p => p.Data + p.Fill.Stops[0].Colour));
            var all = Kinds.SelectMany(k => new[] { Drawn(k, true, false), Drawn(k, false, false), Drawn(k, true, true), Drawn(k, false, true) }).ToArray();
            Assert.Equal(all.Length, all.Distinct().Count());
        }
        foreach (var part in Kinds.SelectMany(k => WeatherArt.For(k, false, true, Light, 51).Parts))
        {
            Assert.Matches(new Regex(@"^F1( ?[MLHVACQZ][-\d., ]*)+$"), part.Data); // no NaN, no decimal commas
            Assert.Equal(part.Fill.Stops.OrderBy(s => s.At), part.Fill.Stops);
        }
    }

    [Theory]
    [InlineData(1, 34, 24, 96)]
    [InlineData(1.25, 42, 30, 120)]
    [InlineData(1.5, 51, 36, 144)]
    public void Each_size_is_drawn_for_its_own_pixels_with_cloud_bases_on_whole_ones(double scale, int row, int list, int large)
    {
        Assert.Equal((row, list, large), (WeatherArt.Pixels(WeatherArt.RowSize, scale), WeatherArt.Pixels(WeatherArt.ListSize, scale), WeatherArt.Pixels(WeatherArt.LargeSize, scale)));
        foreach (int px in new[] { row, list, large })
        {
            var clouds = WeatherArt.For(WeatherKind.Cloudy, true, false, Dark, px).Parts.Where(p => p.Outline).ToArray();
            Assert.Equal(2, clouds.Length); // the back one darker
            Assert.True(PanelIcons.Contrast(clouds[0].Fill.Stops[0].Colour, clouds[1].Fill.Stops[0].Colour) >= 1.5);
            Assert.All(clouds, c => Assert.Matches(@"^F1 M[\d.]+,\d+ H", c.Data));
        }
        // More room, more detail.
        int Details(int px) => WeatherArt.For(WeatherKind.Clear, false, false, Dark, px).Parts.Count;
        Assert.True(Details(list) <= Details(row) && Details(row) < Details(large));
    }

    [Fact]
    public void High_contrast_has_simple_shapes_with_a_gap_and_the_plain_icon_keeps_its_size()
    {
        foreach (var kind in Kinds) Assert.StartsWith("F1 M", WeatherShapes.For(kind, true));
        Assert.Equal(Kinds.Length, Kinds.Select(k => WeatherShapes.For(k, true)).Distinct().Count());
        foreach (var kind in Kinds) // only what shows the sun or moon differs at night
            Assert.Equal(kind is WeatherKind.Clear or WeatherKind.MostlySunny or WeatherKind.PartlyCloudy or WeatherKind.Showers or WeatherKind.SnowShowers, WeatherShapes.For(kind, true) != WeatherShapes.For(kind, false));

        var row = Source("MenuWindow.xaml.cs");
        Assert.Contains("if (!colored)\n        {\n            foreach (var layer in WeatherText.Icon(kind, isDay)) WeatherIcon.Children.Add(WeatherIconPart(layer));\n            return;", row);
        Assert.Contains("if (_highContrast) icon = SimpleWeather(kind, isDay, size);", row);
        Assert.Contains("if (_weatherIcon == wanted) return;", row); // opening the menu again draws nothing
    }
}
