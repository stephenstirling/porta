using System.Runtime.CompilerServices;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>Even spacing in the right panel, the weather icon colours, and the Windows Update badge.</summary>
public sealed class StatusRowsTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    // ---------- Spacing ----------

    [Fact]
    public void Two_line_rows_are_taller_by_their_small_line_so_every_gap_is_the_same()
    {
        Assert.Equal(38, RowLayout.RowHeight);
        Assert.Equal(14, RowLayout.StatusLineHeight);
        Assert.Equal(52, RowLayout.TwoLineRowHeight);
        Assert.Equal(38, RowLayout.HeightFor(twoLines: false));
        Assert.Equal(52, RowLayout.HeightFor(twoLines: true));
        // Whatever the first line's height, the space above and below the text matches a one-line row's.
        foreach (var firstLine in new[] { 18.0, 18.62, 19.0, 20.0 })
            Assert.Equal(RowLayout.Gap(false, firstLine), RowLayout.Gap(true, firstLine), 6);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void The_gap_stays_the_same_at_each_scaling(double scale)
    {
        // At each scale, a two-line row is the one-line row plus its small line, so the gaps match to the pixel's rounding.
        double one = Math.Round(RowLayout.RowHeight * scale), two = Math.Round(RowLayout.TwoLineRowHeight * scale);
        Assert.InRange(two - one - RowLayout.StatusLineHeight * scale, -1, 1);
    }

    [Fact]
    public void The_rows_use_the_spacing_and_centre_their_icons()
    {
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("<Setter Property=\"Height\" Value=\"38\" />", xaml); // RailButton: every one-line row
        Assert.Contains("<Button x:Name=\"WeatherRow\" Style=\"{StaticResource RailButton}\" Height=\"52\"", xaml);
        Assert.Contains("<Grid x:Name=\"WeatherIcon\" Width=\"18\" Height=\"18\" VerticalAlignment=\"Center\" />", xaml);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(xaml,
            "FontSize=\"11\" LineHeight=\"14\"").Count); // every small line is 14 px (Weather: town, high and low, warning, "+2")
        Assert.Contains("WindowsUpdateRow.Height = RowLayout.HeightFor(twoLines: status is not null);", Source("MenuWindow.xaml.cs"));
        Assert.DoesNotContain("Spacing=\"0\" VerticalAlignment=\"Top\">\r\n                <Button Margin", xaml); // no extra margins between rows
    }

    // ---------- Weather icon colours ----------

    [Theory]
    [InlineData(0, true, "Sun")]                    // clear by day: the sun
    [InlineData(0, false, "Moon")]                  // clear at night: the moon
    [InlineData(1, true, "Sun Cloud")]              // mostly clear by day
    [InlineData(2, false, "Moon Cloud")]            // partly cloudy at night
    [InlineData(3, true, "Cloud")]
    [InlineData(3, false, "Cloud")]                 // cloudy: no sun or moon, day or night
    [InlineData(45, false, "Fog")]
    [InlineData(55, true, "Cloud Rain")]            // drizzle: one drop
    [InlineData(65, false, "Cloud Rain Rain")]      // rain: two drops
    [InlineData(82, true, "Cloud Rain Rain")]       // showers
    [InlineData(75, true, "Cloud Snow")]
    [InlineData(86, false, "Cloud Snow")]           // snow showers
    [InlineData(99, true, "Cloud Bolt")]            // thunderstorm
    public void Each_condition_and_time_of_day_has_its_coloured_parts(int code, bool day, string tints)
    {
        var icon = WeatherText.Icon(WeatherText.KindFor(code), day);
        Assert.Equal(tints, string.Join(' ', icon.Select(l => l.Tint)));
    }

    [Fact]
    public void Soft_colours_with_at_least_3_to_1_contrast_in_both_modes()
    {
        foreach (var tint in Enum.GetValues<WeatherTint>())
        {
            Assert.True(StatusColours.Contrast(StatusColours.Weather(tint, light: false), StatusColours.DarkPanel) >= 3, $"{tint} dark");
            Assert.True(StatusColours.Contrast(StatusColours.Weather(tint, light: true), StatusColours.LightPanel) >= 3, $"{tint} light");
            Assert.NotEqual(StatusColours.Weather(tint, false), StatusColours.Weather(tint, true)); // light mode has its own, darker
        }
        foreach (var light in new[] { false, true })
        {
            var panel = light ? StatusColours.LightPanel : StatusColours.DarkPanel;
            Assert.True(StatusColours.Contrast(StatusColours.UpdateIcon(light), panel) >= 3);
            Assert.True(StatusColours.Contrast(StatusColours.Badge(UpdateBadge.Orange, light), panel) >= 3);
            Assert.True(StatusColours.Contrast(StatusColours.Badge(UpdateBadge.Red, light), panel) >= 3);
            Assert.True(StatusColours.Contrast(StatusColours.Badge(UpdateBadge.Green, light), panel) >= 3);
        }
        var sun = StatusColours.Weather(WeatherTint.Sun, false);
        Assert.True(sun.R > sun.G && sun.G > sun.B);                       // warm orange-yellow
        var rain = StatusColours.Weather(WeatherTint.Rain, false);
        Assert.True(rain.B > rain.R && rain.B > rain.G);                   // blue
        Assert.Equal(255, StatusColours.Weather(WeatherTint.Snow, false).B); // white snow (dark mode)
        Assert.Equal(1.0, StatusColours.Contrast(sun, sun), 6);
    }

    // ---------- Windows Update badge ----------

    [Theory]
    [InlineData(WindowsUpdateState.UpToDate, false, UpdateBadge.Green)]       // a green check
    [InlineData(WindowsUpdateState.Checking, false, UpdateBadge.None)]
    [InlineData(WindowsUpdateState.Unknown, false, UpdateBadge.None)]
    [InlineData(WindowsUpdateState.UpdatesAvailable, false, UpdateBadge.Orange)]
    [InlineData(WindowsUpdateState.RestartRequired, false, UpdateBadge.Red)]
    [InlineData(WindowsUpdateState.UpToDate, true, UpdateBadge.Red)]          // the power check found a restart since
    [InlineData(WindowsUpdateState.UpdatesAvailable, true, UpdateBadge.Red)]
    [InlineData(WindowsUpdateState.Checking, true, UpdateBadge.Red)]
    [InlineData(WindowsUpdateState.Unknown, true, UpdateBadge.None)]          // reading failed: no status at all
    public void The_badge_follows_the_status_in_step_with_the_power_dot(WindowsUpdateState state, bool restartPending, UpdateBadge badge)
    {
        Assert.Equal(badge, WindowsUpdateRowText.Badge(WindowsUpdateRowText.InStep(state, restartPending)));
    }

    [Fact]
    public void The_power_dot_uses_the_same_red_and_refreshes_the_row()
    {
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("UpdateDot.Fill = new SolidColorBrush(StatusColours.Badge(badge, Root.ActualTheme == ElementTheme.Light));", code);
        Assert.Contains("? WindowsUpdateRowText.PowerDot(WindowsUpdateRowText.InStep(WindowsUpdateCheck.Current, UpdateStatus.IsPending))", code);
        Assert.Contains("UpdateBadge.Orange => \"Power (updates available)\"", code);
        var apply = code[code.IndexOf("private void ApplyUpdateOptions()", StringComparison.Ordinal)..];
        Assert.Contains("ApplyWindowsUpdateRow();", apply[..apply.IndexOf("\n    }", StringComparison.Ordinal)]);
        Assert.Contains("var state = WindowsUpdateRowText.InStep(WindowsUpdateCheck.Current, UpdateStatus.IsPending);", code);
        Assert.Contains("WindowsUpdateIcon.Foreground = new SolidColorBrush(StatusColours.UpdateIcon(light));", code);
        // The colours change with dark and light mode.
        Assert.Contains("Root.ActualThemeChanged += (_, _) => { ApplyWindowsUpdateRow(); ApplyWeatherRow(); ApplyUpdateOptions(); };", code);
    }

    // ---------- The coloured cloud ----------

    [Fact]
    public void The_cloud_is_blue_grey_with_a_soft_see_through_fill()
    {
        foreach (var light in new[] { false, true })
        {
            var line = StatusColours.Weather(WeatherTint.Cloud, light);
            Assert.True(line.B > line.R && line.B > line.G);                     // blue-grey, not white or plain grey
            var fill = StatusColours.CloudFill(light);
            Assert.InRange(fill.A, 0x20, 0xA0);                                  // partly transparent
            Assert.True(fill.B > fill.R);
            Assert.Equal(line, StatusColours.Weather(WeatherTint.Fog, light));  // fog lines in the same blue-grey
        }
        Assert.True(StatusColours.Contrast(StatusColours.Weather(WeatherTint.Cloud, true), StatusColours.LightPanel) >= 3);
        Assert.True(StatusColours.Contrast(StatusColours.Weather(WeatherTint.Cloud, false), StatusColours.DarkPanel) >= 3);
    }

    [Fact]
    public void Every_cloud_uses_the_same_filled_shape()
    {
        // Each icon with a cloud (cloudy, partly cloudy, drizzle, rain, snow, storm) has one cloud layer, drawn as the shape.
        foreach (var code in new[] { 1, 2, 3, 53, 63, 73, 95 })
            Assert.Single(WeatherText.Icon(WeatherText.KindFor(code), true), l => l.Glyph == WeatherText.Cloud && l.Tint == WeatherTint.Cloud);
        Assert.StartsWith("M", WeatherText.CloudShape);
        Assert.EndsWith("Z", WeatherText.CloudShape);
        var code2 = Source("MenuWindow.xaml.cs");
        Assert.Contains("FrameworkElement part = layer.Glyph == WeatherText.Cloud", code2);
        Assert.Contains("Fill = new SolidColorBrush(StatusColours.CloudFill(light)),", code2);
        Assert.Contains("StrokeThickness = WeatherText.CloudStroke,", code2);
        Assert.DoesNotContain("Glyph = WeatherText.Cloud", code2); // "Set your location" draws the same shape too
    }

    [Theory]
    [InlineData(WindowsUpdateState.RestartRequired, false, UpdateBadge.Red)]
    [InlineData(WindowsUpdateState.UpdatesAvailable, false, UpdateBadge.Orange)]
    [InlineData(WindowsUpdateState.UpToDate, false, UpdateBadge.None)]      // up to date: no dot on the power button
    [InlineData(WindowsUpdateState.Checking, false, UpdateBadge.None)]
    [InlineData(WindowsUpdateState.UpdatesAvailable, true, UpdateBadge.Red)]
    public void The_power_dot_is_red_for_a_restart_and_orange_for_updates(WindowsUpdateState state, bool pending, UpdateBadge dot)
    {
        Assert.Equal(dot, WindowsUpdateRowText.PowerDot(WindowsUpdateRowText.InStep(state, pending)));
        if (dot != UpdateBadge.None)
            Assert.NotEqual(StatusColours.Badge(UpdateBadge.Red, false), StatusColours.Badge(UpdateBadge.Orange, false));
    }

    // ---------- Where the badge sits ----------

    private static (double Left, double Top, double Right, double Bottom) Margin(string margin)
    {
        var v = margin.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return (v[0], v[1], v[2], v[3]);
    }

    [Fact]
    public void The_badge_sits_at_the_bottom_right_like_Windows_own_icon()
    {
        var xaml = Source("MenuWindow.xaml");
        var badge = xaml[xaml.IndexOf("<Grid x:Name=\"WindowsUpdateBadge\"", StringComparison.Ordinal)..];
        badge = badge[..badge.IndexOf("</Grid>", StringComparison.Ordinal)];
        Assert.Contains("Width=\"11\" Height=\"11\"", badge);
        Assert.Contains("HorizontalAlignment=\"Left\" VerticalAlignment=\"Top\"", badge);
        var m = Margin(System.Text.RegularExpressions.Regex.Match(badge, "Margin=\"([^\"]+)\"").Groups[1].Value);

        const double icon = 18, box = 11, ring = 1.5;
        double dot = box - 2 * ring;
        Assert.InRange(dot / icon, 0.40, 0.50);                          // about 45% of the icon
        double centre = m.Left + box / 2;
        Assert.Equal(m.Left, m.Top);                                     // on the diagonal
        Assert.InRange(centre, icon - 3, icon);                          // near the icon's bottom-right corner
        Assert.True(m.Left < icon - dot / 2);                            // overlapping the arrows
        Assert.Equal(icon, m.Left + box + m.Right);                      // room past the icon's box, so it isn't clipped
        Assert.Equal(icon, m.Top + box + m.Bottom);
        Assert.Equal(Math.Floor(m.Left), m.Left);                        // whole pixels: lined up at 100%, 125% and 150%
        Assert.Contains("<Ellipse x:Name=\"WindowsUpdateBadgeDot\" StrokeThickness=\"1.5\" />", badge);

        // The check and the "!" are centred in the dot.
        foreach (var name in new[] { "WindowsUpdateBadgeCheck", "WindowsUpdateBadgeMark" })
        {
            var path = badge[badge.IndexOf(name, StringComparison.Ordinal)..];
            var data = System.Text.RegularExpressions.Regex.Match(path, "Data=\"([^\"]+)\"").Groups[1].Value;
            var points = System.Text.RegularExpressions.Regex.Matches(data, @"([\d.]+),([\d.]+)")
                .Select(p => (X: double.Parse(p.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                              Y: double.Parse(p.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))).ToList();
            Assert.InRange((points.Min(p => p.X) + points.Max(p => p.X)) / 2, box / 2 - 0.2, box / 2 + 0.2);
            Assert.InRange((points.Min(p => p.Y) + points.Max(p => p.Y)) / 2, box / 2 - 0.2, box / 2 + 0.2);
            Assert.Contains("Stroke=\"White\"", path);
        }

        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("WindowsUpdateBadgeDot.Stroke = new SolidColorBrush(StatusColours.BadgeRing(tint, light));", code);
        Assert.Contains("WindowsUpdateBadgeMark.Visibility = badge == UpdateBadge.Orange ? Visibility.Visible : Visibility.Collapsed;", code);
        var picker = Source("MenuWindow.Settings.cs").Replace("\r\n", "\n");
        picker = picker[picker.IndexOf("private void ApplyGlassSettings()", StringComparison.Ordinal)..];
        Assert.Contains("ApplyWindowsUpdateRow();", picker[..picker.IndexOf("\n    }", StringComparison.Ordinal)]); // a new tint redoes the ring
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_ring_is_the_panels_own_colour(bool light)
    {
        // The default glass tint (PanelBackdrop.TintColor)
        var tint = light ? Windows.UI.Color.FromArgb(255, 0xF7, 0xF7, 0xFA) : Windows.UI.Color.FromArgb(255, 0x12, 0x14, 0x1C);
        var ring = StatusColours.BadgeRing(tint, light);
        double white = light ? 0.22 : 0.05;                               // the panel's white layer (PortaRailBrush)
        Assert.Equal(Math.Round(tint.R + (255 - tint.R) * white), ring.R);
        Assert.Equal(255, ring.A);
        foreach (var badge in new[] { UpdateBadge.Green, UpdateBadge.Orange, UpdateBadge.Red })
            Assert.True(StatusColours.Contrast(StatusColours.Badge(badge, light), ring) >= 3); // the dot stands out from its ring
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("<SolidColorBrush x:Key=\"PortaRailBrush\" Color=\"#FFFFFF\" Opacity=\"" + (light ? "0.22" : "0.05") + "\" />", xaml);
    }
}
