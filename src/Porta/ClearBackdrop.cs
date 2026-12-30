using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Porta.Interop;
using Porta.Models;
using Porta.Services;
using Windows.UI;

namespace Porta;

/// <summary>
/// "Blur behind menu" off: a flat, see-through tint with no blur, so the wallpaper shows sharp. Windows' acrylic always
/// blurs and apps can't change how much, so this replaces it with a plain colour brush. If Windows refuses, the error
/// is logged and <see cref="Failed"/> lets the window go back to the normal glass instead of closing Porta.
/// </summary>
internal sealed class ClearBackdrop : SystemBackdrop
{
    private static IntPtr _systemQueue; // kept for Porta's lifetime: the compositor needs it on this thread

    private Windows.UI.Composition.Compositor? _compositor;
    private Windows.UI.Composition.CompositionColorBrush? _brush;
    private ICompositionSupportsSystemBackdrop? _target;
    private FrameworkElement? _root;
    private string _tint = PortaSettings.DefaultGlassTint;
    private int _tintOpacity = PortaSettings.DefaultGlassOpacity;

    /// <summary>Windows didn't let the brush be made or attached; raised once, on the UI thread.</summary>
    public event Action? Failed;

    public string Tint
    {
        get => _tint;
        set { _tint = value; Apply(); }
    }

    public int TintOpacity
    {
        get => _tintOpacity;
        set { _tintOpacity = Math.Clamp(value, 0, 100); Apply(); }
    }

    private float _minCoverage;

    /// <summary>The least tint alpha that keeps the text readable over what is behind the menu (Readability); 0 for none.</summary>
    public float MinCoverage
    {
        get => _minCoverage;
        set { _minCoverage = Math.Clamp(value, 0f, 1f); Apply(); }
    }

    #pragma warning disable CA1031 // any failure here must leave the normal glass, never a closed Porta
    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        try
        {
            if (Windows.System.DispatcherQueue.GetForCurrentThread() is null && _systemQueue == IntPtr.Zero)
            {
                var options = new Native.DispatcherQueueOptions { Size = Marshal.SizeOf<Native.DispatcherQueueOptions>(), ThreadType = 2, ApartmentType = 2 };
                Marshal.ThrowExceptionForHR(Native.CreateDispatcherQueueController(options, out _systemQueue));
            }
            _compositor ??= new Windows.UI.Composition.Compositor();
            _brush = _compositor.CreateColorBrush();
            _target = connectedTarget;
            _root = xamlRoot.Content as FrameworkElement;
            if (_root is not null) _root.ActualThemeChanged += OnThemeChanged;
            Apply();
            connectedTarget.SystemBackdrop = _brush;
            Log.Write("glass created: no blur (Blur behind menu is off)");
        }
        catch (Exception ex)
        {
            Log.Write("couldn't draw the menu without blur, using the normal glass: " + ex.Message);
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()?.TryEnqueue(() => Failed?.Invoke());
        }
    }

    /// <summary>
    /// Windows' default settings for the glass changed (light or dark). Porta uses its own, and the built-in handling fails
    /// for a menu that is hidden at that moment, as it is while the settings window switches the mode.
    /// </summary>
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot) { }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        if (_root is not null) _root.ActualThemeChanged -= OnThemeChanged;
        try { if (_target is not null) disconnectedTarget.SystemBackdrop = null; }
        catch (Exception ex) { Log.Write("no-blur background not removed cleanly: " + ex.Message); }
        _brush?.Dispose();
        _brush = null;
        _target = null;
        _root = null;
    }
    #pragma warning restore CA1031

    private void OnThemeChanged(FrameworkElement sender, object args) => Apply();

    private void Apply()
    {
        if (_brush is null) return;
        var light = _root?.ActualTheme == ElementTheme.Light;
        var tint = PanelBackdrop.TintColor(_tint, light);
        var alpha = MathF.Max(GlassLook.ClearAlpha(_tintOpacity), _minCoverage);
        _brush.Color = Color.FromArgb((byte)MathF.Ceiling(255 * alpha), tint.R, tint.G, tint.B);
    }
}
