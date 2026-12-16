using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Porta.Tests;

/// <summary>The search box's magnifier: Porta's own drawing in two colours, a periwinkle lens and a teal-green handle.</summary>
public sealed class SearchIconTests
{
    private static string Xaml([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", "MenuWindow.xaml"));

    [Fact]
    public void The_magnifier_is_drawn_as_shapes_at_the_same_size()
    {
        var icon = Regex.Match(Xaml(), "<Grid x:Name=\"SearchIcon\".*?</Grid>", RegexOptions.Singleline).Value;

        Assert.Contains("Width=\"14\" Height=\"14\"", icon);                       // the size of the glyph it replaced
        Assert.Contains("IsHitTestVisible=\"False\"", icon);                       // clicks still reach the search box
        Assert.Contains("<Path Fill=\"{ThemeResource PortaSearchLensFillBrush}\"", icon);
        Assert.Contains("<Path Stroke=\"{ThemeResource PortaSearchLensBrush}\"", icon);
        Assert.Contains("<Path Stroke=\"{ThemeResource PortaSearchHandleBrush}\"", icon);
        Assert.DoesNotContain("GradientBrush", icon);                              // two solid colours, not a blend
        Assert.DoesNotContain("Glyph=\"&#xE721;\"", Xaml());                       // the old font glyph is gone
    }

    [Theory]
    [InlineData("Default", "#8AA8FF", "#3CCFB4")]   // dark: periwinkle lens, teal-green handle
    [InlineData("Light", "#4F6BD8", "#0B7F70")]     // light: a deeper pair, at least 3:1 over white
    public void Each_theme_has_its_own_pair(string theme, string lens, string handle)
    {
        var dictionary = Regex.Match(Xaml(), $"<ResourceDictionary x:Key=\"{theme}\">.*?</ResourceDictionary>", RegexOptions.Singleline).Value;

        Assert.Contains($"<SolidColorBrush x:Key=\"PortaSearchLensBrush\" Color=\"{lens}\" />", dictionary);
        Assert.Contains($"<SolidColorBrush x:Key=\"PortaSearchHandleBrush\" Color=\"{handle}\" />", dictionary);
        Assert.Matches("<SolidColorBrush x:Key=\"PortaSearchLensFillBrush\" Color=\"#[0-9A-F]{6}\" Opacity=\"0\\.[0-9]+\" />", dictionary);
        if (theme == "Light")
            foreach (var colour in new[] { lens, handle })
                Assert.True(ContrastOverWhite(colour) >= 3.0, $"{colour}: {ContrastOverWhite(colour):0.00}:1");
    }

    private static double ContrastOverWhite(string hex)
    {
        double Channel(int i)
        {
            double c = Convert.ToInt32(hex.Substring(1 + 2 * i, 2), 16) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        double luminance = 0.2126 * Channel(0) + 0.7152 * Channel(1) + 0.0722 * Channel(2);
        return 1.05 / (luminance + 0.05);
    }
}
