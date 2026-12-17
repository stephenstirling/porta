using Microsoft.UI.Xaml;
using Windows.UI;

namespace Porta.Models;

/// <summary>Dark or light for the menu: Windows' app mode, unless the Theme setting fixes one.</summary>
public static class ThemeChoice
{
    /// <summary>"Light" and "Dark" stay put; anything else ("System", the default) follows Windows.</summary>
    public static ElementTheme For(string? setting, bool windowsLight) => setting switch
    {
        "Light" => ElementTheme.Light,
        "Dark" => ElementTheme.Dark,
        _ => windowsLight ? ElementTheme.Light : ElementTheme.Dark,
    };

    /// <summary>
    /// Windows' app mode from its text colour (Microsoft's documented way to read it): dark text means light mode.
    /// </summary>
    public static bool IsLightMode(Color foreground) => 5 * foreground.G + 2 * foreground.R + foreground.B <= 8 * 128;
}
