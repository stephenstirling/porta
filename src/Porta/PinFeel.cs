using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;

namespace Porta;

/// <summary>
/// A pinned icon grows 2 px under the pointer and dips 2 px while pressed. Only for looks, and drawn by Windows' compositor:
/// the app opens on the click itself, without waiting for it. With Windows' "Animation effects" off nothing moves, and the
/// tile's background alone shows the hover and the press.
/// </summary>
internal static class PinFeel
{
    private const float Hover = 42f / 40, Press = 38f / 40;
    private static readonly TimeSpan Time = TimeSpan.FromMilliseconds(120);

    private static readonly DependencyProperty AttachedProperty =
        DependencyProperty.RegisterAttached("Attached", typeof(bool), typeof(PinFeel), new PropertyMetadata(false));

    public static void Attach(SelectorItem item, Windows.UI.ViewManagement.UISettings windows)
    {
        if ((bool)item.GetValue(AttachedProperty)) { To(item, 1, animate: false); return; } // the same tile for another app
        item.SetValue(AttachedProperty, true);
        bool over = false;
        void Move(float scale) { if (windows.AnimationsEnabled) To(item, scale, animate: true); else To(item, 1, animate: false); }
        void On(RoutedEvent what, Action then) => item.AddHandler(what, new PointerEventHandler((_, _) => then()), handledEventsToo: true);
        On(UIElement.PointerEnteredEvent, () => { over = true; Move(Hover); });
        On(UIElement.PointerExitedEvent, () => { over = false; Move(1); });
        On(UIElement.PointerPressedEvent, () => Move(Press));
        On(UIElement.PointerReleasedEvent, () => Move(over ? Hover : 1));
        On(UIElement.PointerCanceledEvent, () => { over = false; Move(1); });     // a drag has started
        On(UIElement.PointerCaptureLostEvent, () => Move(over ? Hover : 1));
        item.Unloaded += (_, _) => { over = false; To(item, 1, animate: false); };
    }

    private static void To(SelectorItem item, float scale, bool animate)
    {
        if (Icon(item) is not { } icon) return;
        var visual = ElementCompositionPreview.GetElementVisual(icon);
        visual.CenterPoint = new((float)icon.ActualWidth / 2, (float)icon.ActualHeight / 2, 0);
        if (!animate)
        {
            visual.StopAnimation("Scale");
            visual.Scale = new(1, 1, 1);
            return;
        }
        var move = visual.Compositor.CreateVector3KeyFrameAnimation(); // from wherever it is now
        move.InsertKeyFrame(1, new(scale, scale, 1), visual.Compositor.CreateCubicBezierEasingFunction(new(0.2f, 0f), new(0f, 1f)));
        move.Duration = Time;
        visual.StartAnimation("Scale", move);
    }

    /// <summary>The tile's icon: the first thing in PinTileTemplate's stack, above the name.</summary>
    private static FrameworkElement? Icon(SelectorItem item) =>
        item.ContentTemplateRoot is Microsoft.UI.Xaml.Controls.Grid { Children: [Microsoft.UI.Xaml.Controls.StackPanel { Children: [FrameworkElement icon, ..] }, ..] } ? icon : null;
}
