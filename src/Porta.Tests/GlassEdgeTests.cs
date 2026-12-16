using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Porta.Tests;

/// <summary>The menu's edge: a very faint line instead of a bright rim, and a soft, light shadow.</summary>
public sealed class GlassEdgeTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Theory]
    [InlineData("Default", 0.05)]
    [InlineData("Light", 0.04)]
    public void The_edge_line_is_very_faint(string theme, double most)
    {
        var dictionary = Regex.Match(Source("MenuWindow.xaml"), $"<ResourceDictionary x:Key=\"{theme}\">.*?</ResourceDictionary>", RegexOptions.Singleline).Value;
        var opacity = Regex.Match(dictionary, "<SolidColorBrush x:Key=\"PortaHairlineBrush\" Color=\"#[0-9A-F]{6}\" Opacity=\"([0-9.]+)\" />").Groups[1].Value;

        Assert.InRange(double.Parse(opacity, CultureInfo.InvariantCulture), 0.01, most);
    }

    [Fact]
    public void The_shadow_is_soft_and_light()
    {
        var shadow = Source(Path.Combine("Interop", "ShadowWindow.cs"));

        Assert.Contains("double blur = 32 * scale, offset = 8 * scale;", shadow);   // was 22 and 6
        Assert.Contains("double peak = lightTheme ? 0.14 : 0.24;", shadow);         // was 0.22 and 0.34
    }
}
