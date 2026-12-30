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

    /// <summary>The Mode picker's choices in its order: Dark, Light, Follow Windows.</summary>
    private static readonly string[] Picker = ["Dark", "Light", "System"];

    public static string FromPicker(int index) => index is 0 or 1 ? Picker[index] : "System";

    /// <summary>The picker's line for a saved setting; anything unknown follows Windows, as it does in <see cref="For"/>.</summary>
    public static int ToPicker(string? setting) => Array.IndexOf(Picker, setting) is var i and >= 0 ? i : 2;

    /// <summary>
    /// Windows' app mode from its text colour (Microsoft's documented way to read it): dark text means light mode.
    /// </summary>
    public static bool IsLightMode(Color foreground) => 5 * foreground.G + 2 * foreground.R + foreground.B <= 8 * 128;
}
