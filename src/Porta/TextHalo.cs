using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace Porta;

/// <summary>
/// Wraps one TextBlock and draws a soft dark halo behind its letters (a drop shadow shaped by the text itself), so light
/// text stays readable where bright wallpaper shows through the glass. Only the area right around the letters gets
/// darker, so plain glass is left alone. Dark theme only: in light mode the text is dark and needs no halo.
/// The text's mask is as wide as the TextBlock, so a TextBlock that stretches must be left-aligned or centered.
/// </summary>
public sealed partial class TextHalo : Grid
{
    // Measured over this PC's wallpaper at the default glass: one shadow, even at full strength, left the brightest
    // pinned name at 3.9:1; two stacked at 0.8 reach 4.6:1 and still read as a soft shadow, not a smudge.
    private const float BlurRadius = 8f;
    private const float HaloOpacity = 0.8f;
    private const int Layers = 2;

    // A canvas behind the text carries the shadow; a visual set on the TextBlock itself would draw over the letters.
    private readonly Canvas _host = new() { IsHitTestVisible = false };
    private readonly List<DropShadow> _shadows = [];
    private TextBlock? _text;
    private ContainerVisual? _halo;

    public TextHalo()
    {
        Children.Add(_host); // first child, so it is drawn before (under) the text added from XAML
        Loaded += OnLoaded;
        ActualThemeChanged += (_, _) => ApplyTheme();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_halo is not null) return; // list rows load again when recycled; the halo follows the text by itself
        _text = Children.OfType<TextBlock>().FirstOrDefault();
        if (_text is null) return;

        var compositor = ElementCompositionPreview.GetElementVisual(_host).Compositor;
        _halo = compositor.CreateContainerVisual();
        var mask = _text.GetAlphaMask(); // follows the text as it changes
        for (int i = 0; i < Layers; i++)
        {
            var shadow = compositor.CreateDropShadow();
            shadow.Mask = mask;
            shadow.Color = Colors.Black;
            shadow.BlurRadius = BlurRadius;
            var sprite = compositor.CreateSpriteVisual();
            sprite.Shadow = shadow;
            sprite.RelativeSizeAdjustment = Vector2.One;
            _halo.Children.InsertAtTop(sprite);
            _shadows.Add(shadow);
        }
        ElementCompositionPreview.SetElementChildVisual(_host, _halo);

        _text.SizeChanged += (_, _) => Place();
        SizeChanged += (_, _) => Place();
        Place();
        ApplyTheme();
    }

    private void Place()
    {
        if (_text is null || _halo is null) return;
        var origin = _text.TransformToVisual(_host).TransformPoint(default);
        _halo.Offset = new Vector3((float)origin.X, (float)origin.Y, 0);
        _halo.Size = new Vector2((float)_text.ActualWidth, (float)_text.ActualHeight);
    }

    private void ApplyTheme()
    {
        foreach (var shadow in _shadows) shadow.Opacity = ActualTheme == ElementTheme.Dark ? HaloOpacity : 0f;
    }
}
