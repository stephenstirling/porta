using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Porta.Models;
using Porta.Services;

namespace Porta;

/// <summary>Weather warnings on the weather row and card. Preview: design/WeatherCard.preview.html.</summary>
public sealed partial class MenuWindow
{
    /// <summary>What is known about warnings there; null with the setting off or outside the US.</summary>
    private static AlertCheck? AlertsFor(WeatherNow now)
    {
        if (!App.Settings.Current.WeatherWarnings) return null;
#if DEBUG
        if (_sampleWarning is not null) return _sampleWarning;
#endif
        return NationalWeatherService.Covers(now.Place) ? NationalWeatherService.For(now.Place) : null;
    }

    /// <summary>"Sample: " in front of "Couldn't check for warnings" while a test build shows a made-up one; the others carry it themselves.</summary>
    private static string SampleMark(AlertLevel? level)
    {
#if DEBUG
        if (_sampleWarning is not null && level is null) return "Sample: ";
#endif
        return "";
    }

    private async Task RefreshWeatherWarningsAsync()
    {
        if (!App.Settings.Current.WeatherWarnings || WeatherService.Current is not { } now) return;
        await NationalWeatherService.RefreshIfStaleAsync(now.Place);
        ApplyWeatherRow();
    }

    /// <summary>Puts a warning in place of the row's second line, or the usual line back. Returns what to say for it.</summary>
    private string? ApplyWeatherAlertLine(WeatherNow? now)
    {
        var line = now is null ? null : AlertText.Line(AlertsFor(now), DateTime.UtcNow);
        WeatherAlertLine.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        WeatherPlainLine.Visibility = line is null ? Visibility.Visible : Visibility.Collapsed;
        if (line is null) return null;

        var brush = _highContrast ? WeatherRow.Foreground : line.Level is { } level ? AlertBrush(level, onPanel: true) : WeatherDetails.Foreground;
        WeatherAlertIcon.Child = AlertIcon(line.Level, 11, brush);
        WeatherAlertName.Text = SampleMark(line.Level) + line.Text;
        WeatherAlertMore.Text = line.More == 0 ? "" : $"+{line.More}";
        WeatherAlertName.Foreground = WeatherAlertMore.Foreground = brush;
        WeatherAlertName.FontWeight = WeatherAlertMore.FontWeight =
            line.Level == AlertLevel.Warning ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        return SampleMark(line.Level) + line.Spoken;
    }

    /// <summary>The alert's colour; on the right panel it is fitted to the glass, like the icons, so it stays readable on every tint.</summary>
    private Brush AlertBrush(AlertLevel level, bool onPanel)
    {
        var (dark, light) = level == AlertLevel.Warning ? (AlertText.WarningDark, AlertText.WarningLight) : (AlertText.CalmDark, AlertText.CalmLight);
        if (!onPanel) return new SolidColorBrush(Colour(IsLight ? light : dark));
        var c = PanelIcons.TextColour(dark, light, _panelColours, IsLight);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255, c.R, c.G, c.B));
    }

    private static Viewbox AlertIcon(AlertLevel? level, double size, Brush brush) => new()
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas
        {
            Width = 20, Height = 20,
            Children = { new Microsoft.UI.Xaml.Shapes.Path { Data = Shape(level == AlertLevel.Warning ? AlertText.Triangle : AlertText.Circle), Fill = brush } },
        },
    };

    /// <summary>Every active alert at the top of the card, most serious first, or that Porta couldn't check.</summary>
    private void BuildCardAlerts(WeatherNow now)
    {
        CardAlerts.Children.Clear();
        if (AlertsFor(now) is { } check)
        {
            var utcNow = DateTime.UtcNow;
            foreach (var alert in AlertText.Active(check, utcNow))
                CardAlerts.Children.Add(AlertBox(now.Place, alert.Level, alert.Event, AlertText.Detail(alert, check, utcNow, CultureInfo.CurrentCulture)));
            if (AlertText.Line(check, utcNow) is { Level: null } unknown)
                CardAlerts.Children.Add(AlertBox(now.Place, null, SampleMark(null) + unknown.Text, AlertText.FailedDetail(check, utcNow)));
        }
        CardAlerts.Visibility = CardAlerts.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private Border AlertBox(WeatherPlace place, AlertLevel? level, string title, string detail)
    {
        var brush = _highContrast || level is null ? CardTemperature.Foreground : AlertBrush(level.Value, onPanel: false);
        var name = new TextBlock { Text = title, FontSize = 14, Foreground = brush, TextWrapping = TextWrapping.Wrap };
        if (level is not null) name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        AutomationProperties.SetName(name, $"{title}. {detail}");
        var under = CardText(detail, 12, "CardSecondary");
        under.TextWrapping = TextWrapping.Wrap;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, under } };

        var details = new HyperlinkButton { Content = "Details", FontSize = 12, Padding = new Thickness(6, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(details, $"{title}: details from the National Weather Service");
        details.Click += (_, _) =>
        {
            HideMenu();
            Launcher.Open(NationalWeatherService.PageUrl(place));
        };

        var grid = new Grid { ColumnSpacing = 10 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(details, 2);
        grid.Children.Add(AlertIcon(level, 20, brush));
        grid.Children.Add(text);
        grid.Children.Add(details);

        var box = new Border { Style = CardStyle(_highContrast || level is null ? "CardAlertPlain" : "CardAlert"), Child = grid };
        if (_highContrast) box.BorderBrush = brush;
        else if (level is not null) box.Background = new SolidColorBrush(level == AlertLevel.Warning
            ? Windows.UI.Color.FromArgb(0x2B, 0xFF, 0x5A, 0x5A) : Windows.UI.Color.FromArgb(0x1C, 0xD0, 0xA0, 0x40));
        return box;
    }

    private void WeatherWarningsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.WeatherWarnings == WeatherWarningsToggle.IsOn) return;
        App.Settings.Current.WeatherWarnings = WeatherWarningsToggle.IsOn;
        App.Settings.Save();
        ApplyWeatherRow();
        _ = RefreshWeatherWarningsAsync();
    }
}
