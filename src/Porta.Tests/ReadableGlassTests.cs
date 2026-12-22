using System.Runtime.CompilerServices;
using Porta.Models;
using Xunit;
using Xunit.Abstractions;

namespace Porta.Tests;

/// <summary>
/// "Keep text readable on bright backgrounds": over white, mid-grey and dark backgrounds, in dark and light mode, with
/// Blur on and off, for the Midnight and Wallpaper tints, on a normal screen and with HDR on, the glass keeps 4.5:1 and
/// stays as chosen wherever it can.
/// </summary>
public sealed class ReadableGlassTests(ITestOutputHelper output)
{
    // PanelBackdrop.TintColor's colours.
    private static Rgb Tint(string tint, bool light) => (tint, light) switch
    {
        ("Wallpaper", true) => new(0xFA, 0xFA, 0xFA),
        ("Wallpaper", false) => new(0x10, 0x10, 0x10),
        (_, true) => new(0xF7, 0xF7, 0xFA),
        _ => new(0x12, 0x14, 0x1C),
    };

    private static readonly (string Name, Rgb Colour)[] Backgrounds =
        [("white", new(255, 255, 255)), ("mid-grey", new(128, 128, 128)), ("dark", new(32, 32, 32))];

    private static float Chosen(bool blur, int opacity) => blur ? GlassLook.Coverage(opacity) : GlassLook.ClearAlpha(opacity);

    public static TheoryData<string, bool, bool, int, bool> Looks()
    {
        var data = new TheoryData<string, bool, bool, int, bool>();
        foreach (var hdr in new[] { false, true })
            foreach (var tint in new[] { "Midnight", "Wallpaper" })
                foreach (var light in new[] { false, true })
                    foreach (var blur in new[] { true, false })
                        foreach (var opacity in new[] { 0, PortaSettings.DefaultGlassOpacity })
                            data.Add(tint, light, blur, opacity, hdr);
        return data;
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void Text_keeps_4_5_to_1_and_the_chosen_look_stays_where_it_is_readable(string tint, bool light, bool blur, int opacity, bool hdr)
    {
        var colour = Tint(tint, light);
        float chosen = Chosen(blur, opacity);
        foreach (var (name, background) in Backgrounds)
        {
            float cover = Readability.CoverFor([background], colour, light, chosen, hdr);
            double before = Readability.Contrast(background, colour, light, chosen, hdr);
            double after = Readability.Contrast(background, colour, light, cover, hdr);
            output.WriteLine($"HDR {(hdr ? "on " : "off")} {tint,-9} {(light ? "light" : "dark"),-5} blur {(blur ? "on " : "off")} opacity {opacity,3} over {name,-8}: " +
                             $"cover {chosen:P0} -> {cover:P0}, contrast {before:0.0}:1 -> {after:0.0}:1");

            Assert.True(cover >= chosen);                                      // never clearer than chosen
            Assert.True(after >= Readability.TargetContrast, $"{name}: {after:0.00}:1");
            if (before >= Readability.TargetContrast) Assert.Equal(chosen, cover); // readable already: the chosen look
            else Assert.True(Readability.Contrast(background, colour, light, cover - 0.02f, hdr) < Readability.TargetContrast,
                             $"{name}: {cover:P0} is more than just enough");
        }
    }

    [Fact]
    public void Over_dark_backgrounds_in_dark_mode_the_clearest_glass_stays_clear()
    {
        foreach (var blur in new[] { true, false })
        {
            float chosen = Chosen(blur, 0);
            foreach (var hdr in new[] { false, true })
            {
                Assert.Equal(chosen, Readability.CoverFor([new(32, 32, 32)], Tint("Midnight", false), false, chosen, hdr));
                Assert.Equal(chosen, Readability.CoverFor([new(255, 255, 255)], Tint("Midnight", true), true, chosen, hdr)); // light mode over white
            }
        }
    }

    [Fact]
    public void A_white_window_behind_part_of_the_menu_counts_not_just_the_average()
    {
        // A third of the area is a white window, the rest dark wallpaper: the average is mid-grey, but the text over
        // the white part must still be readable.
        var behind = Enumerable.Repeat(new Rgb(20, 20, 20), 170).Concat(Enumerable.Repeat(new Rgb(255, 255, 255), 86)).ToArray();
        var tint = Tint("Midnight", false);
        float chosen = Chosen(true, PortaSettings.DefaultGlassOpacity);

        float cover = Readability.CoverFor(behind, tint, false, chosen, hdr: false);

        Assert.True(Readability.Contrast(new(255, 255, 255), tint, false, cover, hdr: false) >= Readability.TargetContrast);
    }

    [Fact]
    public void When_the_screen_cannot_be_read_the_floor_is_readable_over_white_or_black()
    {
        foreach (var hdr in new[] { false, true })
            foreach (var light in new[] { false, true })
                foreach (var blur in new[] { true, false })
                {
                    var tint = Tint("Wallpaper", light);
                    float chosen = Chosen(blur, 0);
                    float floor = Readability.CoverFor(null, tint, light, chosen, hdr);
                    var hardest = light ? new Rgb(0, 0, 0) : new Rgb(255, 255, 255);

                    Assert.Equal(floor, Readability.CoverFor([], tint, light, chosen, hdr));
                    Assert.True(Readability.Contrast(hardest, tint, light, floor, hdr) >= Readability.TargetContrast);
                    output.WriteLine($"floor, HDR {(hdr ? "on" : "off")}, {(light ? "light" : "dark")} mode, blur {(blur ? "on" : "off")}: cover {floor:P0}");
                }
    }

    [Fact]
    public void A_tint_close_to_the_text_colour_gets_the_most_readable_glass_it_can()
    {
        var frost = new Rgb(0xD8, 0xE3, 0xF0); // a pale tint under white text: 4.5:1 can't be reached
        float chosen = Chosen(true, PortaSettings.DefaultGlassOpacity);

        float cover = Readability.CoverOver(new(32, 32, 32), frost, false, chosen, hdr: false);

        Assert.Equal(chosen, cover); // thicker pale glass over a dark background would only be harder to read
    }

    [Fact]
    public void A_normal_screen_needs_less_glass_over_white_than_one_with_HDR_on()
    {
        var tint = Tint("Midnight", false);
        float chosen = Chosen(true, PortaSettings.DefaultGlassOpacity);
        var white = new Rgb(255, 255, 255);

        float normal = Readability.CoverOver(white, tint, false, chosen, hdr: false);
        float hdr = Readability.CoverOver(white, tint, false, chosen, hdr: true);

        Assert.True(normal < hdr, $"{normal:P0} vs {hdr:P0}");
        Assert.True(Readability.Contrast(white, tint, false, normal, hdr: false) >= Readability.TargetContrast);
        Assert.True(Readability.Contrast(white, tint, false, hdr, hdr: true) >= Readability.TargetContrast);
        // Unknown counts as HDR: the menu asks for the screen's HDR state and falls back to the stricter mixing.
        Assert.Contains("DisplayHdr.IsOnAt(place.X + size.Width / 2, place.Y + size.Height / 2) ?? true", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void On_by_default_and_read_while_the_menu_is_still_hidden()
    {
        Assert.True(new PortaSettings().KeepTextReadable);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<PortaSettings>("{}")!.KeepTextReadable); // older settings files

        var code = Source("MenuWindow.xaml.cs");
        int read = code.IndexOf("ReadBehindMenu(); // while the menu is still hidden", StringComparison.Ordinal);
        Assert.True(read > code.IndexOf("PlaceAboveTaskbar();\n", StringComparison.Ordinal) || read > code.IndexOf("PlaceAboveTaskbar();\r\n", StringComparison.Ordinal));
        Assert.True(read < code.IndexOf("AppWindow.Show(true);", StringComparison.Ordinal));
        Assert.Contains("if (App.Settings.Current.KeepTextReadable)", code); // the screen isn't read when it's off

        // Plain GDI: no Windows.Graphics.Capture (which draws a capture border), and nothing written anywhere.
        var sample = Source(Path.Combine("Interop", "ScreenSample.cs"));
        Assert.Contains("StretchBlt(", sample);
        Assert.DoesNotContain("Graphics.Capture", sample);
        Assert.DoesNotContain("File.", sample);
        Assert.Contains("Header=\"Keep text readable on bright backgrounds\"", Source("MenuWindow.xaml"));
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));
}
