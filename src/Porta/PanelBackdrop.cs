using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Porta.Models;
using Porta.Services;
using Windows.UI;

namespace Porta;

/// <summary>
/// Desktop acrylic tinted to Porta's panel colours (design/Main.dc.html): a deep tint in dark mode,
/// a soft white in light mode, with the wallpaper's colour still showing through.
/// The built-in DesktopAcrylicBackdrop only uses the fixed system tints.
/// </summary>
internal sealed class PanelBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private FrameworkElement? _root;

    // Porta's own configuration instead of GetDefaultSystemBackdropConfiguration: for the menu window the
    // default one kept reporting IsInputActive = false even while the menu was the active foreground
    // window, so acrylic only ever drew its solid fallback colour. The menu hides as soon as it loses
    // focus, so whenever it's visible it is active.
    private readonly SystemBackdropConfiguration _config = new() { IsInputActive = true };

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        // Thin is Windows' lighter, more see-through acrylic recipe.
        _controller = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Thin };
        _controller.SetSystemBackdropConfiguration(_config);
        bool added = _controller.AddSystemBackdropTarget(connectedTarget);
        Log.Write($"glass created: desktop acrylic ({_controller.Kind}), supported {DesktopAcrylicController.IsSupported()}, " +
                  $"attached {added}, state {_controller.State}");
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _controller.StateChanged += (_, _) => queue?.TryEnqueue(() => LogState("changed"));

        _root = xamlRoot.Content as FrameworkElement;
        if (_root is not null) _root.ActualThemeChanged += OnThemeChanged;
        ApplyTheme();
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        if (_root is not null) _root.ActualThemeChanged -= OnThemeChanged;
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
    }

    private void OnThemeChanged(FrameworkElement sender, object args) => ApplyTheme();

    /// <summary>
    /// Called each time the menu opens. Tells the glass again that the window is active (Windows can reset that while
    /// the menu is hidden), and notes in the log when the glass is showing its solid stand-in colour, with the Windows
    /// settings that cause that, so a flat panel can be explained from the log.
    /// </summary>
    public void OnShown()
    {
        if (_controller is null) return;
        _config.IsInputActive = true;
        _controller.SetSystemBackdropConfiguration(_config);
        if (_controller.State != SystemBackdropState.Active) LogState("on open");
    }

    private SystemBackdropState? _loggedState;

    #pragma warning disable CA1031 // Logging must never end Porta: an error thrown from a Windows callback closes the app.
    private void LogState(string when)
    {
        try { LogStateCore(when); }
        catch (Exception ex)
        {
            try { Log.Write($"glass {when}: state not logged ({ex.GetType().Name})"); }
            catch (Exception) { /* nothing more to do */ }
        }
    }

    private static string EnergySaver()
    {
        try { return Windows.System.Power.PowerManager.EnergySaverStatus.ToString(); }
        catch (Exception) { return "unknown"; }
    }

    private static bool? HighContrast()
    {
        try { return new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast; }
        catch (Exception) { return null; }
    }
#pragma warning restore CA1031

    private void LogStateCore(string when)
    {
        if (_controller is null) return;
        var state = _controller.State;
        if (state == _loggedState && when != "on open") return;
        _loggedState = state;
        Log.Write($"glass {when}: {state}; Windows transparency effects {OnOff(TransparencyEnabled())}, " +
                  $"energy saver {EnergySaver()}, " +
                  $"high contrast {OnOff(HighContrast())}, " +
                  $"strength {_strength}, theme {_config.Theme}");
    }

    private static string OnOff(bool? value) => value switch { true => "on", false => "off", null => "unknown" };

    private static bool? TransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is int value ? value != 0 : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private int _strength = PortaSettings.DefaultGlassStrength;
    private string _tint = "Midnight";
    private int _tintOpacity = PortaSettings.DefaultGlassOpacity;

    public string Tint
    {
        get => _tint;
        set { _tint = value; ApplyTheme(); }
    }

    public int TintOpacity
    {
        get => _tintOpacity;
        set { _tintOpacity = Math.Clamp(value, 0, 100); ApplyTheme(); }
    }

    /// <summary>Glass strength, 0 (clearest) to 100 (most frosted). Applies immediately.</summary>
    public int Strength
    {
        get => _strength;
        set { _strength = Math.Clamp(value, 0, 100); ApplyTheme(); }
    }

    private bool IsLight => _root?.ActualTheme == ElementTheme.Light ||
                            (_root is null && Application.Current.RequestedTheme == ApplicationTheme.Light);

    /// <summary>
    /// Our own configuration doesn't follow the theme by itself, and custom tints replace the theme
    /// defaults, so both are set again whenever the theme changes.
    /// </summary>
    private void ApplyTheme()
    {
        _config.Theme = IsLight ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark;
        if (_controller is null) return;

        // Measured over the wallpaper: only the luminosity layer covers it (0.5 hides about half, 0.9 about 90%);
        // TintOpacity barely shows, even at 1. So opacity sets the coverage and strength frosts it a little more or
        // less. (Windows doesn't let the blur itself be changed.)
        var tint = _tint switch
        {
            "Slate" => Color.FromArgb(255, 0x32, 0x43, 0x58),
            "Plum" => Color.FromArgb(255, 0x4A, 0x2B, 0x50),
            "Warm" => Color.FromArgb(255, 0x55, 0x38, 0x2B),
            "Frost" => Color.FromArgb(255, 0xD8, 0xE3, 0xF0),
            _ => Color.FromArgb(255, 0x12, 0x14, 0x1C)
        };
        if (IsLight && _tint == "Midnight")
            tint = Color.FromArgb(255, 0xF7, 0xF7, 0xFA);
        _controller.TintColor = tint;
        var coverage = Coverage(_tintOpacity, _strength);
        _controller.TintOpacity = coverage;
        _controller.LuminosityOpacity = coverage;
        _controller.FallbackColor = IsLight
            ? Color.FromArgb(255, 0xF3, 0xF3, 0xF6)
            : tint;
    }

    /// <summary>
    /// How much of the wallpaper the tint covers, 0 to 1. Opacity 0 is the clearest glass (about 2.5%), 100 the most
    /// covered (about 62%, never over 65%, so some wallpaper always shows). The gentle curve (power 1.25) takes small
    /// steps at the clear end. Strength scales it from 0.75x (0) to 1.35x (100); the default 42 is 1x.
    /// </summary>
    public static float Coverage(int opacity, int strength) =>
        Math.Clamp((0.025f + 0.6f * MathF.Pow(opacity / 100f, 1.25f)) * (0.75f + 0.6f * strength / 100f), 0.02f, 0.65f);

    /// <summary>
    /// Moves an opacity saved for the version 3 range (about 3% to 90% coverage, straight line) to the same place on
    /// today's range: the share of the old range it covered becomes the same share of the new one. Steps of 5.
    /// </summary>
    public static int OpacityOnNewRange(int oldOpacity)
    {
        float share = Math.Clamp(oldOpacity, 0, 100) / 100f;
        float opacity = 100f * MathF.Pow(share, 1f / 1.25f);
        return Math.Clamp((int)MathF.Round(opacity / 5f) * 5, 0, 100);
    }

    /// <summary>
    /// The opacity (on the version 3 range) that gives the look Porta had before opacity worked: coverage then came
    /// from strength alone (0.04 + 0.56 x strength, dark theme). Rounded to the slider's steps of 5.
    /// </summary>
    public static int OpacityMatchingOldLook(int strength)
    {
        float old = 0.04f + 0.56f * strength / 100f;
        float opacity = (old / (0.75f + 0.6f * strength / 100f) - 0.03f) / 0.87f * 100f;
        return Math.Clamp((int)MathF.Round(opacity / 5f) * 5, 0, 100);
    }
}
