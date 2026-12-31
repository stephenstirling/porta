using Porta.Models;
using Xunit;

namespace Porta.Tests;

public class AccentTests
{
    public static TheoryData<int> Colors => [0x0078D4, 0x1B2A5C, 0x038387, 0x107C10, 0xFFD400, 0xDA3B01, 0xC42B2B, 0x744DA9, 0x5D5A58, 0x000000, 0xFFFFFF, 0xFF00FF, 0x00FF00];

    [Theory]
    [MemberData(nameof(Colors))]
    public void Any_Windows_accent_becomes_readable_in_both_modes(int hex) => Check(PanelIcons.From(hex));

    [Fact]
    public void Porta_blue_is_readable_on_a_selected_row_and_keeps_its_color_in_dark_mode()
    {
        Check(null);
        Assert.Equal(Accent.PortaBlue, Accent.For(null, light: false).Color);
    }

    private static void Check(Rgb? windows)
    {
        foreach (bool light in new[] { false, true })
        {
            var (color, on) = Accent.For(windows, light);
            var panel = Accent.Panels(light)[0];
            Assert.All(Accent.Panels(light), p => Assert.True(PanelIcons.Contrast(color, p) >= 4.5));
            var row = PanelIcons.Mix(panel, color, Accent.Selection);
            Assert.True(PanelIcons.Contrast(color, row) >= 4.5);
            Assert.True(PanelIcons.Contrast(light ? new(0, 0, 0) : new(255, 255, 255), row) >= 4.5); // the row's own text
            Assert.True(PanelIcons.Contrast(color, on) >= 4.5); // on a switch or a button
        }
    }

    [Fact]
    public void A_readable_color_is_left_alone()
    {
        var pale = PanelIcons.From(0xFFD400);
        Assert.Equal(pale, Accent.For(pale, light: false).Color);
    }

    [Fact]
    public void Windows_accent_is_a_choice_and_Porta_blue_the_default()
    {
        var setting = SettingsList.All.Single(s => s.Key == nameof(PortaSettings.AccentColor));
        var settings = new PortaSettings();
        Assert.Equal(0, setting.Get!(settings));
        setting.Set!(settings, 1);
        Assert.Equal(Accent.Windows, settings.AccentColor);
    }
}
