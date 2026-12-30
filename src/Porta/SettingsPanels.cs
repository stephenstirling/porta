using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Porta;

/// <summary>One line of a card: the words on the left and the control on the right, or under the words when both don't fit.</summary>
public sealed partial class SettingRow : Panel
{
    private const double Gap = 20, GapBelow = 8, FewestWords = 180; // narrower than this, the words wrap into a thin column
    private bool _below;

    public SettingRow(FrameworkElement words, FrameworkElement control)
    {
        Children.Add(words);
        Children.Add(control);
    }

    protected override Size MeasureOverride(Size available)
    {
        var (words, control) = (Children[0], Children[1]);
        var anyHeight = new Size(available.Width, double.PositiveInfinity);
        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double needed = Math.Min(words.DesiredSize.Width, FewestWords);
        control.Measure(anyHeight);
        double taken = control.DesiredSize.Width > 0 ? control.DesiredSize.Width + Gap : 0; // nothing for a hidden button
        _below = taken > 0 && available.Width - taken < needed;
        words.Measure(_below ? anyHeight : new Size(Math.Max(0, available.Width - taken), double.PositiveInfinity));
        return _below
            ? new Size(Math.Max(words.DesiredSize.Width, control.DesiredSize.Width), words.DesiredSize.Height + GapBelow + control.DesiredSize.Height)
            : new Size(words.DesiredSize.Width + taken, Math.Max(words.DesiredSize.Height, control.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (words, control) = (Children[0], Children[1]);
        double width = Math.Min(control.DesiredSize.Width, final.Width);
        if (_below)
        {
            words.Arrange(new Rect(0, 0, final.Width, words.DesiredSize.Height));
            control.Arrange(new Rect(0, words.DesiredSize.Height + GapBelow, width, control.DesiredSize.Height));
        }
        else
        {
            words.Arrange(new Rect(0, 0, Math.Max(0, final.Width - (width > 0 ? width + Gap : 0)), final.Height));
            control.Arrange(new Rect(final.Width - width, 0, width, final.Height));
        }
        return final;
    }
}

/// <summary>Controls side by side, continuing on the next row when the width runs out.</summary>
public sealed partial class WrapRow(double spacing) : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children) child.Measure(new Size(available.Width, double.PositiveInfinity));
        return Place(available.Width, null);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Place(final.Width, (child, at) => child.Arrange(at));
        return final;
    }

    private Size Place(double width, Action<UIElement, Rect>? put)
    {
        double y = 0, widest = 0;
        var row = new List<UIElement>();
        double taken = 0;
        void EndRow()
        {
            if (row.Count == 0) return;
            double x = 0, height = row.Max(c => c.DesiredSize.Height);
            foreach (var child in row)
            {
                put?.Invoke(child, new Rect(x, y, child.DesiredSize.Width, height));
                x += child.DesiredSize.Width + spacing;
            }
            widest = Math.Max(widest, taken);
            y += height + spacing;
            row.Clear();
            taken = 0;
        }
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            double next = child.DesiredSize.Width + (row.Count > 0 ? spacing : 0);
            if (row.Count > 0 && taken + next > width + 0.5) // half a pixel for rounding
            {
                EndRow();
                next = child.DesiredSize.Width;
            }
            row.Add(child);
            taken += next;
        }
        EndRow();
        return new Size(widest, Math.Max(0, y - spacing));
    }
}
