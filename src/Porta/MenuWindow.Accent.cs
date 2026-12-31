using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Porta.Models;
using Porta.Services;
using Windows.UI.ViewManagement;
using Color = Windows.UI.Color;

namespace Porta;

/// <summary>"Accent color": recolors the shared brushes, so the menu and the settings window follow at once.</summary>
public sealed partial class MenuWindow
{
    private static readonly string[] AccentBrushes =
    [
        "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush",
        "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
        "AccentFillColorSelectedTextBackgroundBrush", "TextControlElevationBorderFocusedBrush",
    ];
    private static readonly string[] OnAccentBrushes =
        ["TextOnAccentFillColorPrimaryBrush", "TextOnAccentFillColorSecondaryBrush", "TextOnAccentFillColorSelectedTextBrush"];

    /// <summary>Windows' own accent color, before Porta fits it to the menu.</summary>
    internal static Rgb WindowsAccent => new UISettings().GetColorValue(UIColorType.Accent) is var c ? new(c.R, c.G, c.B) : default;

    /// <summary>For dark and light mode together, so nothing is left to do when the mode changes. High contrast keeps Windows' colors.</summary>
    private void ApplyAccent()
    {
        Rgb? windows = App.Settings.Current.AccentColor == Accent.Windows ? WindowsAccent : null;
        var controls = Application.Current.Resources.MergedDictionaries[0];
        foreach (bool light in new[] { false, true })
        {
            var (color, on) = Accent.For(windows, light);
            var mode = light ? "Light" : "Default";
            Recolor(controls, mode, AccentBrushes, color);
            Recolor(controls, mode, OnAccentBrushes, on);
            Recolor(SearchBox.Resources, mode, ["TextControlElevationBorderFocusedBrush", "TextControlBorderBrushFocused"], color);
            Recolor(ResultsStack.Resources, mode, ["ListViewItemBackgroundSelected", "ListViewItemBackgroundSelectedPointerOver", "ListViewItemBackgroundSelectedPressed"], color);
        }
        _settings?.Refresh(); // the color shown beside "Windows accent"
    }

    private static void Recolor(ResourceDictionary resources, string mode, string[] keys, Rgb rgb)
    {
        var color = Color.FromArgb(255, rgb.R, rgb.G, rgb.B);
        var themed = resources.ThemeDictionaries.TryGetValue(mode, out var found) ? found as ResourceDictionary : null;
        foreach (var key in keys)
        {
            if (themed is null || !themed.TryGetValue(key, out var brush)) Log.Write($"accent color: no {key} for {mode}");
            else if (brush is SolidColorBrush solid) solid.Color = color;
            else if (brush is GradientBrush gradient) gradient.GradientStops[0].Color = color; // the line under a box being typed in
        }
    }
}
