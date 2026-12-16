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
}
