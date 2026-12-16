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

        // A pill: the moon and the word, fully rounded (corner radius half the height).
        Assert.Contains("<TextBlock Text=\"Sleep\"", whole);
        Assert.Contains("Glyph=\"&#xE708;\"", whole);
        var height = int.Parse(Regex.Match(button, @"Height=""(\d+)""").Groups[1].Value);
        Assert.Contains($"CornerRadius=\"{height / 2}\"", button);
        Assert.Contains("Style=\"{StaticResource RailIconButton}\"", button); // looks like the power button, reachable with Tab
        Assert.DoesNotContain("Flyout", button);

        // The power menu still has its own Sleep.
        Assert.Contains("<MenuFlyoutItem Text=\"Sleep\" Click=\"Sleep_Click\">", xaml);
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
