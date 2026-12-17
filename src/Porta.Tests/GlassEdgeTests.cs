using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Porta.Tests;

/// <summary>The picture's thin ring stays very faint. (The menu's own edge and shadow are Windows': MenuLayoutTests.)</summary>
public sealed class GlassEdgeTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Theory]
    [InlineData("Default", 0.05)]
    [InlineData("Light", 0.04)]
    public void The_ring_line_is_very_faint(string theme, double most)
    {
        var dictionary = Regex.Match(Source("MenuWindow.xaml"), $"<ResourceDictionary x:Key=\"{theme}\">.*?</ResourceDictionary>", RegexOptions.Singleline).Value;
        var opacity = Regex.Match(dictionary, "<SolidColorBrush x:Key=\"PortaHairlineBrush\" Color=\"#[0-9A-F]{6}\" Opacity=\"([0-9.]+)\" />").Groups[1].Value;

        Assert.InRange(double.Parse(opacity, CultureInfo.InvariantCulture), 0.01, most);
    }

    [Fact]
    public void The_border_is_a_fixed_faint_grey_never_the_accent_colour()
    {
        var menu = Source("MenuWindow.xaml.cs");
        var apply = Regex.Match(menu, @"void ApplyBorderColour\(\).*?\n    }", RegexOptions.Singleline).Value;
        var colours = Regex.Matches(apply, @"SetBorderColour\(_hwnd, 0x([0-9A-F]{2}), 0x([0-9A-F]{2}), 0x([0-9A-F]{2})\)");

        Assert.Equal(2, colours.Count);   // light and dark
        foreach (Match colour in colours)
        {
            var rgb = Enumerable.Range(1, 3).Select(g => Convert.ToInt32(colour.Groups[g].Value, 16)).ToArray();
            Assert.True(rgb.Max() - rgb.Min() <= 16, $"{colour.Value}: a neutral grey, not a colour");
        }
        // Set when the menu is made, when the theme changes, and each time it opens (accent settings may change meanwhile).
        Assert.Equal(3, Regex.Matches(menu, @"ApplyBorderColour\(\);").Count);
        Assert.Contains("Root.ActualThemeChanged += (_, _) => ApplyBorderColour();", menu);
    }
}
