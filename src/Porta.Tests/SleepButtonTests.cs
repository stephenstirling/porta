using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The Sleep button beside the power button: on by default, can be hidden, back on with Reset. Never sleeps the PC.</summary>
public sealed class SleepButtonTests
{
    private static PortaSettings Load(string json)
    {
        var settings = JsonSerializer.Deserialize<PortaSettings>(json)!;
        SettingsStore.Migrate(settings);
        return settings;
    }

    [Fact]
    public void It_is_on_for_new_settings()
    {
        Assert.True(new PortaSettings().ShowSleepButton);
    }

    [Theory]
    [InlineData("""{ }""")]
    [InlineData("""{ "Version": 1 }""")]
    [InlineData("""{ "Version": 5, "GlassOpacity": 45, "ShowLockButton": true }""")]
    public void Settings_from_before_the_button_load_with_it_on(string json)
    {
        Assert.True(Load(json).ShowSleepButton);
    }

    [Fact]
    public void Hiding_it_is_kept()
    {
        var saved = JsonSerializer.Serialize(new PortaSettings { ShowSleepButton = false });
        Assert.False(Load(saved).ShowSleepButton);
    }

    [Fact]
    public void The_button_has_a_name_and_tooltip_and_sleeps_straight_away()
    {
        var xaml = Source("MenuWindow.xaml");
        var button = Regex.Match(xaml, "<Button x:Name=\"SleepButton\"[^>]*>").Value;
        var whole = Regex.Match(xaml, "<Button x:Name=\"SleepButton\".*?</Button>", RegexOptions.Singleline).Value;

        Assert.Contains("Click=\"Sleep_Click\"", button);                 // the same action as Sleep in the power menu
        Assert.Contains("AutomationProperties.Name=\"Sleep\"", button);   // read out by screen readers
        Assert.Contains("ToolTipService.ToolTip=\"Put the PC to sleep\"", button);

        // The left half of the split pill: the moon and the word, rounded on the left (radius half the height).
        Assert.Contains("<TextBlock Text=\"Sleep\"", whole);
        Assert.Contains("Glyph=\"&#xE708;\"", whole);
        var height = int.Parse(Regex.Match(button, @"Height=""(\d+)""").Groups[1].Value);
        Assert.InRange(height, 32, 36);
        int r = height / 2;
        Assert.Contains($"CornerRadius=\"{r},0,0,{r}\"", button);
        Assert.Contains("Style=\"{StaticResource RailIconButton}\"", button); // the power button's look, its own Tab stop
        Assert.DoesNotContain("Flyout", whole);

        // The right half: the power button with its menu, update dot and name, rounded on the right, the same height.
        var power = Regex.Match(xaml, "<Button x:Name=\"PowerButton\"[^>]*>").Value;
        var powerWhole = Regex.Match(xaml, "<Button x:Name=\"PowerButton\".*?</Button>", RegexOptions.Singleline).Value;
        Assert.Contains($"Height=\"{height}\" CornerRadius=\"0,{r},{r},0\"", power);
        Assert.Contains("AutomationProperties.Name=\"Power options\"", power);
        Assert.Contains("ToolTipService.ToolTip=\"Power options\"", power);
        Assert.Contains("x:Name=\"UpdateDot\"", powerWhole);
        Assert.Contains("<MenuFlyout Placement=\"Top\" Opening=\"PowerFlyout_Opening\">", powerWhole);

        // One shared pill: a fill under both halves with the same rounding, and a thin divider between them.
        var pill = Regex.Match(xaml, "<Grid x:Name=\"PowerPill\".*?<Button x:Name=\"PowerButton\"", RegexOptions.Singleline).Value;
        Assert.Contains($"x:Name=\"PowerPillFill\" Grid.ColumnSpan=\"3\" CornerRadius=\"{r}\"", pill);
        Assert.Matches("x:Name=\"PowerPillDivider\" Grid.Column=\"1\" Width=\"1\"", pill);

        // Lock stays a separate button to the left, outside the pill.
        Assert.True(xaml.IndexOf("x:Name=\"LockButton\"") < xaml.IndexOf("x:Name=\"PowerPill\""));
        Assert.DoesNotContain("LockButton", pill);

        // The power menu still has its own Sleep.
        Assert.Contains("<MenuFlyoutItem Text=\"Sleep\" Click=\"Sleep_Click\">", xaml);
    }

    [Fact]
    public void With_the_sleep_button_off_the_power_button_is_round_on_its_own()
    {
        var code = Source("MenuWindow.xaml.cs");
        var apply = Regex.Match(code, @"void ApplySleepPill\(bool showSleep\).*?\n    }", RegexOptions.Singleline).Value;

        foreach (var part in new[] { "SleepButton", "PowerPillDivider", "PowerPillFill" })
            Assert.Contains($"{part}.Visibility = visibility;", apply);
        Assert.Contains("PowerButton.Width = showSleep ? double.NaN : 40;", apply);   // 40 x 40 px, as before
        Assert.Contains("PowerButton.Height = showSleep ? 34 : 40;", apply);
        Assert.Contains("PowerButton.Padding = showSleep ? new Thickness(10, 0, 12, 0) : new Thickness(0);", apply);
        Assert.Contains("new CornerRadius(10)", apply);                                // RailIconButton's own rounding
        Assert.Contains("ApplySleepPill(s.ShowSleepButton);", code);
    }

    [Fact]
    public void The_pill_is_evenly_padded_and_the_bottom_row_lines_up()
    {
        var xaml = Source("MenuWindow.xaml");
        var sleep = Regex.Match(xaml, "<Button x:Name=\"SleepButton\".*?</Button>", RegexOptions.Singleline).Value;
        var power = Regex.Match(xaml, "<Button x:Name=\"PowerButton\".*?<Button.Flyout>", RegexOptions.Singleline).Value;

        // Equal space each side of the divider (12 px), and the same 14 px to each rounded end.
        Assert.Contains("Padding=\"14,0,12,0\"", sleep);
        Assert.Contains("Spacing=\"8\"", sleep);
        Assert.Contains("Padding=\"10,0,12,0\"", power);               // + 2 px inside the 18 px box = 12 and 14
        Assert.Contains("<Grid Width=\"18\" Height=\"18\">", power);
        Assert.Contains("<FontIcon Glyph=\"&#xE7E8;\" FontSize=\"14\" />", power);
        Assert.Contains("<FontIcon Glyph=\"&#xE708;\" FontSize=\"14\"", sleep);
        Assert.Contains("<FontIcon Glyph=\"&#xE790;\" FontSize=\"14\" />", xaml);   // the palette icon: the same size

        // The palette icon starts where the Documents icon does: panel padding 12 + button padding 12 = 24 px,
        // and panel padding 12 + margin 3 + (32 - 14) / 2 inside the button = 24 px.
        Assert.Contains("<Grid Padding=\"12,58,12,14\" RowSpacing=\"4\">", xaml);
        Assert.Contains("<Setter Property=\"Padding\" Value=\"12,0\" />", xaml);
        Assert.Matches("Width=\"32\" Height=\"32\" Opacity=\"0.6\" Margin=\"3,0,0,0\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\"", xaml);
        Assert.Equal(12 + 12, 12 + 3 + (32 - 14) / 2);

        // The pill ends at the panel's right margin, on the same centre line as the palette button.
        Assert.Contains("<StackPanel Grid.Column=\"2\" Orientation=\"Horizontal\" Spacing=\"4\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Center\">", xaml);
    }

    [Fact]
    public void Reset_appearance_turns_it_back_on()
    {
        var code = Source("MenuWindow.xaml.cs");
        var reset = Regex.Match(code, @"void ResetGlassAppearance_Click\(.*?\n    }", RegexOptions.Singleline).Value;
        Assert.Contains("ShowSleepToggle.IsOn = true;", reset);
    }

    [Fact]
    public void Sleep_asks_for_sleep_and_passes_each_switch_as_one_byte()
    {
        // Native is internal to Porta, so it's found by name.
        var native = typeof(PortaSettings).Assembly.GetType("Porta.Interop.Native", throwOnError: true)!;
        var method = native.GetMethod("SetSuspendState", BindingFlags.Public | BindingFlags.Static)!;

        // SetSuspendState takes and returns BOOLEAN (1 byte); a 4-byte BOOL could misread the result.
        Assert.All(method.GetParameters(), p => Assert.Equal(UnmanagedType.U1, p.GetCustomAttribute<MarshalAsAttribute>()?.Value));
        Assert.Equal(UnmanagedType.U1, method.ReturnParameter.GetCustomAttribute<MarshalAsAttribute>()?.Value);
        Assert.Equal("hibernate", method.GetParameters()[0].Name);

        // Launcher.Sleep passes hibernate: false.
        Assert.Contains("Native.SetSuspendState(hibernate: false,", Source(Path.Combine("Services", "Launcher.cs")));
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));
}
