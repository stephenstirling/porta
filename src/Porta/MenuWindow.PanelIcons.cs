using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Porta.Interop;
using Porta.Models;

namespace Porta;

/// <summary>"Colored icons": the right panel's icons, coloured (PanelIcons) or plain.</summary>
public sealed partial class MenuWindow
{
    private const double PanelWidth = 280; // the right column in MenuWindow.xaml

    private bool _coloredIcons, _highContrast;
    private (Rgb Darkest, Rgb Lightest) _panelColours;
    private bool? _iconsForLight; // the theme they were last drawn for; null before the first time
    private (StackPanel Row, FontIcon Plain, PanelIcon Colored)[]? _panelRows;

    /// <summary>
    /// Draws the right panel's icons for the glass as it is now: after each reading of what is behind the menu, and when the
    /// tint, opacity, blur, theme, setting or high contrast mode changes. Does nothing when none of that changed the colours.
    /// </summary>
    private void ApplyPanelIcons()
    {
        if (_backdrop is null) return;
        bool light = Root.ActualTheme == ElementTheme.Light;
        bool highContrast = PanelBackdrop.HighContrast() == true;
        bool colored = PanelIcons.Show(App.Settings.Current.ColoredIcons, highContrast);
        var panel = PanelColours(light);
        if (_iconsForLight == light && _highContrast == highContrast && _coloredIcons == colored && _panelColours == panel) return;
        (_iconsForLight, _highContrast, _coloredIcons, _panelColours) = (light, highContrast, colored, panel);

        _panelRows ??= new[]
        {
            (DocumentsContent, PanelIcons.Documents), (DownloadsContent, PanelIcons.Downloads), (MusicContent, PanelIcons.Music),
            (PicturesContent, PanelIcons.Pictures), (UserFolderContent, PanelIcons.UserFolder), (PcContent, PanelIcons.Pc),
            (ControlPanelContent, PanelIcons.ControlPanel), (SettingsContent, PanelIcons.Settings), (RunContent, PanelIcons.Run),
        }.Select(r => (r.Item1, (FontIcon)r.Item1.Children[0], r.Item2)).ToArray();
        // Both take up the same 18 x 18, so the text beside them never moves.
        foreach (var (row, plain, icon) in _panelRows) row.Children[0] = colored ? ColoredIcon(icon) : plain;
        ApplyWindowsUpdateRow();
        ApplyWeatherRow();
    }

    /// <summary>The right panel's darkest and lightest colour, from what was behind it when the menu opened.</summary>
    private (Rgb Darkest, Rgb Lightest) PanelColours(bool light)
    {
        var tint = PanelBackdrop.TintColor(_backdrop.Tint, light);
        float chosen = SystemBackdrop == _backdrop ? GlassLook.Coverage(_backdrop.TintOpacity) : GlassLook.ClearAlpha(_backdrop.TintOpacity);
        double share = Root.ActualWidth > PanelWidth ? PanelWidth / Root.ActualWidth : 1;
        var behind = _behind is not null
            ? PanelIcons.BehindPanel(_behind, ScreenSample.Grid, share)
            : [PanelIcons.UnreadBackground(light, _behindUnread)];
        return PanelIcons.Panel(behind, new Rgb(tint.R, tint.G, tint.B), light, Math.Max(chosen, _backdrop.MinCoverage));
    }

    /// <summary>The drawing in its colours. Its 20 px box reaches 1 px past each side of the 18 px it takes up in the row.</summary>
    private Canvas ColoredIcon(PanelIcon icon)
    {
        const double past = (PanelIcons.Slot - PanelIcons.Box) / 2;
        var canvas = new Canvas
        {
            Width = PanelIcons.Box, Height = PanelIcons.Box, Margin = new Thickness(past), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var colours = PanelIcons.Colours(icon, _panelColours, Root.ActualTheme == ElementTheme.Light);
        var shades = PanelIcons.Shades(icon, _panelColours, Root.ActualTheme == ElementTheme.Light);
        var edges = PanelIcons.Edges(icon, _panelColours, Root.ActualTheme == ElementTheme.Light);
        for (int i = 0; i < colours.Length; i++)
        {
            canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Geometry), icon.Parts[i].Data),
                Fill = Shaded(Opaque(colours[i]), shades[i] is { } to ? Opaque(to) : null),
                Stroke = edges[i] is { } edge ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, edge.R, edge.G, edge.B)) : null,
                StrokeThickness = edges[i] is null ? 0 : PanelIcons.EdgeWidth,
            });
        }
        return canvas;
    }

    private static Windows.UI.Color Opaque(Rgb c) => Windows.UI.Color.FromArgb(255, c.R, c.G, c.B);

    /// <summary>One colour, or a soft shade from the upper left to the lower side.</summary>
    private static Brush Shaded(Windows.UI.Color from, Windows.UI.Color? to) => to is not { } end ? new SolidColorBrush(from) : new LinearGradientBrush
    {
        StartPoint = new(0, 0), EndPoint = new(0.25, 1),
        GradientStops = { new GradientStop { Color = from, Offset = 0 }, new GradientStop { Color = end, Offset = 1 } },
    };

    private void ColoredIconsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ColoredIcons == ColoredIconsToggle.IsOn) return;
        App.Settings.Current.ColoredIcons = ColoredIconsToggle.IsOn;
        App.Settings.Save();
        ApplyPanelIcons();
    }
}
