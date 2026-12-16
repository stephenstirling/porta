using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Porta.Tests;

/// <summary>The search box's magnifier: Porta's own drawing, filled with a gradient that suits both themes.</summary>
public sealed class SearchIconTests
{
    private static string Xaml([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", "MenuWindow.xaml"));

    [Fact]
    public void The_magnifier_is_drawn_as_shapes_at_the_same_size()
    {
        var icon = Regex.Match(Xaml(), "<Path x:Name=\"SearchIcon\".*?</Path>", RegexOptions.Singleline).Value;

        Assert.Contains("Width=\"14\" Height=\"14\"", icon);                       // the size of the glyph it replaces
        Assert.Contains("Stroke=\"{ThemeResource PortaSearchIconBrush}\"", icon);
        Assert.Contains("<EllipseGeometry", icon);
        Assert.Contains("<LineGeometry", icon);
        Assert.Contains("IsHitTestVisible=\"False\"", icon);                       // clicks still reach the search box
        Assert.DoesNotContain("Glyph=\"&#xE721;\"", Xaml());                       // the old font glyph is gone
    }

    [Theory]
    [InlineData("Default", "#8AA8FF", "#9FD6FF")]   // dark: periwinkle to a lighter blue
    [InlineData("Light", "#5F7EE0", "#2F86D8")]     // light: deeper, at least 3:1 over white
    public void Each_theme_has_its_own_gradient(string theme, string from, string to)
    {
        var dictionary = Regex.Match(Xaml(), $"<ResourceDictionary x:Key=\"{theme}\">.*?</ResourceDictionary>", RegexOptions.Singleline).Value;
        var brush = Regex.Match(dictionary, "<LinearGradientBrush x:Key=\"PortaSearchIconBrush\".*?</LinearGradientBrush>", RegexOptions.Singleline).Value;

        Assert.Contains($"<GradientStop Color=\"{from}\" Offset=\"0\" />", brush);
        Assert.Contains($"<GradientStop Color=\"{to}\" Offset=\"1\" />", brush);
        if (theme == "Light")
            foreach (var colour in new[] { from, to })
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
