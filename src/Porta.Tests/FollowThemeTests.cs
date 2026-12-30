using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Porta.Models;
using Xunit;
using Color = Windows.UI.Color;

namespace Porta.Tests;

/// <summary>Porta goes dark or light with Windows, without a restart, and keeps the chosen tint and opacity.</summary>
public sealed class FollowThemeTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Theory]
    [InlineData("System", true, ElementTheme.Light)]
    [InlineData("System", false, ElementTheme.Dark)]
    [InlineData(null, false, ElementTheme.Dark)]
    [InlineData("Light", false, ElementTheme.Light)]  // a fixed choice stays put
    [InlineData("Dark", true, ElementTheme.Dark)]
    public void The_menu_follows_Windows_unless_a_theme_is_fixed(string? setting, bool windowsLight, ElementTheme expected)
    {
        Assert.Equal(expected, ThemeChoice.For(setting, windowsLight));
    }

    [Theory]
    [InlineData(0, "Dark")]
    [InlineData(1, "Light")]
    [InlineData(2, "System")]
    public void The_mode_choice_uses_the_Theme_setting(int line, string setting)
    {
        Assert.Equal(setting, ThemeChoice.FromPicker(line));
        Assert.Equal(line, ThemeChoice.ToPicker(setting));
        Assert.Equal(2, ThemeChoice.ToPicker("something else"));
        var items = Regex.Matches(Regex.Match(Source("MenuWindow.xaml"), "x:Name=\"ModePicker\".*?</ComboBox>", RegexOptions.Singleline).Value, "Content=\"([^\"]+)\"").Select(m => m.Groups[1].Value);
        Assert.Equal(["Dark", "Light", "Follow Windows"], items);
        Assert.Contains("ModePicker.SelectedIndex = ThemeChoice.ToPicker(\"System\");", Source("MenuWindow.xaml.cs")); // Reset appearance
    }

    [Fact]
    public void Nothing_of_Portas_own_moves_with_Windows_animation_effects_off()
    {
        var code = Source("MenuWindow.xaml.cs");
        int off = code.IndexOf("if (!animate)", StringComparison.Ordinal), start = code.IndexOf("visual.StartAnimation(\"Opacity\", fade);", StringComparison.Ordinal);
        Assert.True(off > 0 && off < start);
        Assert.Contains("return;", code[off..start]);
        Assert.Contains("bool animate = _uiSettings.AnimationsEnabled;", code); // read on each opening
        Assert.Contains("if (windows.AnimationsEnabled) To(item, scale, animate: true); else To(item, 1, animate: false);", Source("PinFeel.cs"));
        // Those two are the only places that animate anything themselves.
        var files = Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(Path.Combine(Here(), "..", "Porta", "App.xaml.cs")))!, "*.cs").Where(f => File.ReadAllText(f).Contains(".StartAnimation(")).Select(Path.GetFileName).Order();
        Assert.Equal(["MenuWindow.xaml.cs", "PinFeel.cs"], files);
    }

    private static string Here([CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    [Fact]
    public void Windows_mode_is_read_from_its_text_colour()
    {
        Assert.True(ThemeChoice.IsLightMode(Color.FromArgb(255, 0, 0, 0)));        // black text: light mode
        Assert.False(ThemeChoice.IsLightMode(Color.FromArgb(255, 255, 255, 255))); // white text: dark mode
    }

    [Fact]
    public void Changes_apply_live_and_the_glass_keeps_its_tint_and_opacity()
    {
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("_uiSettings.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(FollowWindowsTheme);", code);
        Assert.Contains("if (Root.RequestedTheme != theme) Root.RequestedTheme = theme;", code);
        // Dialogs open in the menu's own theme.
        Assert.Equal(Regex.Matches(code, "new ContentDialog").Count, Regex.Matches(code, "RequestedTheme = Root.ActualTheme").Count);

        // The glass redoes its colours on a theme change from the saved tint and opacity, not from defaults.
        var glass = Source("PanelBackdrop.cs");
        Assert.Contains("_root.ActualThemeChanged += OnThemeChanged;", glass);
        Assert.Contains("var tint = TintColor(_tint, IsLight);", glass);
        // ... raised only where the text needs it (Keep text readable).
        Assert.Contains("var coverage = MathF.Max(GlassLook.Coverage(_tintOpacity), _minCoverage);", glass);
        Assert.Contains("_root.ActualThemeChanged += OnThemeChanged;", Source("ClearBackdrop.cs"));
    }
}
