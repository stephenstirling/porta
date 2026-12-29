using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Porta.Models;
using Porta.Services;

namespace Porta;

/// <summary>The weather card: opens from the weather row with the last known forecast. Preview: design/WeatherCard.preview.html.</summary>
public sealed partial class MenuWindow
{
    private void OpenWeatherCard()
    {
        if (WeatherService.Current is not { } now) return;
        BuildWeatherCard(now);
        // Beside the row, over the left pane; Windows moves it up or down to stay inside the menu.
        WeatherFlyout.ShowAt(WeatherRow, new FlyoutShowOptions { Placement = FlyoutPlacementMode.LeftEdgeAlignedBottom });
    }

    /// <summary>A newer forecast, a new theme or new settings while the card is open.</summary>
    private void RefreshOpenWeatherCard()
    {
        if (!WeatherFlyout.IsOpen) return;
        if (App.Settings.Current.ShowWeather && WeatherService.Current is { } now) BuildWeatherCard(now);
        else WeatherFlyout.Hide();
    }

    private void BuildWeatherCard(WeatherNow now)
    {
        var culture = CultureInfo.CurrentCulture;
        var report = now.Report;
        var forecast = report.Forecast;
        var place = now.PlaceTime(DateTime.UtcNow);
        var updated = ForecastText.Updated(DateTime.UtcNow - now.ReadAt);

        var kind = WeatherText.KindFor(report.Code);
        CardPicture.Child = _highContrast ? CardIcon(PanelIcons.Weather(kind, report.IsDay), 80) : LargePicture(WeatherPicture.For(kind, report.IsDay, IsLight));
        CardTemperature.Text = WeatherText.Degrees(report.Temperature);
        CardCondition.Text = WeatherText.Words(report.Code, report.IsDay);
        CardFeelsLike.Text = forecast is null ? "" : ForecastText.FeelsLike(forecast);
        CardPlace.Text = now.Place.Name;
        CardHighLow.Text = WeatherText.HighLow(report);
        BuildCardAlerts(now);
        CardUpdated.Text = updated;
        // Read as one sentence; the pieces are for the eye.
        AutomationProperties.SetName(CardTemperature,
            $"{WeatherText.Spoken(now.Place.Name, report)}. {CardFeelsLike.Text}. {updated}");

        CardForecast.Visibility = forecast is null ? Visibility.Collapsed : Visibility.Visible;
        CardHours.Children.Clear();
        CardHours.ColumnDefinitions.Clear();
        CardDays.Children.Clear();
        if (forecast is null) return;

        foreach (var hour in ForecastText.NextHours(forecast, place, report.Code))
        {
            var time = CardText(ForecastText.Hour(hour.Time, culture), 11, "CardSecondary", ForecastText.SpokenHour(hour, culture));
            var column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            column.Children.Add(time);
            column.Children.Add(CardIcon(PanelIcons.Weather(WeatherText.KindFor(hour.Code), hour.IsDay), 20));
            column.Children.Add(CardText(WeatherText.Degrees(hour.Temperature), 12));
            column.Children.Add(CardText(ForecastText.Chance(hour.Chance), 11, "CardRain"));
            foreach (var child in column.Children.OfType<TextBlock>()) child.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(column, CardHours.ColumnDefinitions.Count);
            CardHours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            CardHours.Children.Add(column);
        }

        var days = ForecastText.NextDays(forecast, place);
        double coldest = days.Select(d => d.Low).DefaultIfEmpty().Min(), hottest = days.Select(d => d.High).DefaultIfEmpty().Max();
        foreach (var day in days) CardDays.Children.Add(DayRow(day, place, coldest, hottest, culture));

        CardWind.Text = ForecastText.Wind(forecast, report.Unit);
        CardHumidity.Text = $"{forecast.Humidity}%";
        CardSunrise.Text = forecast.Sunrise.ToString("t", culture);
        CardSunset.Text = forecast.Sunset.ToString("t", culture);
        AutomationProperties.SetName(CardWind, "Wind " + CardWind.Text);
        AutomationProperties.SetName(CardHumidity, "Humidity " + CardHumidity.Text);
        AutomationProperties.SetName(CardSunrise, "Sunrise " + CardSunrise.Text);
        AutomationProperties.SetName(CardSunset, "Sunset " + CardSunset.Text);
    }

    private bool IsLight => Root.ActualTheme == ElementTheme.Light;

    /// <summary>Name, icon, rain chance, low, a bar from low to high on the five days' scale, high.</summary>
    private Grid DayRow(DayForecast day, DateTime place, double coldest, double hottest, CultureInfo culture)
    {
        var row = new Grid { Height = 30, ColumnSpacing = 6 };
        foreach (var width in new[] { new GridLength(80), new(22), new(40), new(34), new GridLength(1, GridUnitType.Star), new(34) })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        var low = CardText(WeatherText.Degrees(day.Low), 13, "CardSecondary");
        var high = CardText(WeatherText.Degrees(day.High), 13);
        var chance = CardText(ForecastText.Chance(day.Chance), 11, "CardRain");
        low.HorizontalAlignment = high.HorizontalAlignment = chance.HorizontalAlignment = HorizontalAlignment.Right;

        double span = Math.Max(hottest - coldest, 1);
        var bar = new Grid { VerticalAlignment = VerticalAlignment.Center };
        foreach (var share in new[] { day.Low - coldest, Math.Max(day.High - day.Low, span * 0.04), hottest - day.High })
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(share, 0), GridUnitType.Star) });
        var track = new Border { Style = CardStyle("CardTrack") };
        Grid.SetColumnSpan(track, 3);
        var range = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = RangeBrush() };
        Grid.SetColumn(range, 1);
        bar.Children.Add(track);
        bar.Children.Add(range);

        FrameworkElement[] cells =
        [
            CardText(ForecastText.DayName(day.Date, place, culture), 13, spoken: ForecastText.SpokenDay(day, place, culture)),
            CardIcon(PanelIcons.Weather(WeatherText.KindFor(day.Code), true), 20), chance, low, bar, high,
        ];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i].VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        return row;
    }

    private Style CardStyle(string key) => (Style)WeatherCard.Resources[key];

    /// <summary>Text on the card. Without <paramref name="spoken"/> screen readers skip it: its hour or day is read as one sentence.</summary>
    private TextBlock CardText(string text, double size, string style = "CardPrimary", string? spoken = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, Style = CardStyle(_highContrast ? "CardPrimary" : style) };
        if (spoken is null) AutomationProperties.SetAccessibilityView(block, AccessibilityView.Raw);
        else AutomationProperties.SetName(block, spoken);
        return block;
    }

    private Brush RangeBrush() => _highContrast ? WeatherRow.Foreground : new LinearGradientBrush
    {
        StartPoint = new(0, 0), EndPoint = new(1, 0),
        GradientStops =
        {
            new GradientStop { Color = Colour(IsLight ? 0x3F74B8 : 0x6FA3E0), Offset = 0 },
            new GradientStop { Color = Colour(IsLight ? 0xA07414 : 0xDCB452), Offset = 1 },
        },
    };

    /// <summary>A right-panel drawing in its own colours, on the card.</summary>
    private Viewbox CardIcon(PanelIcon icon, double size)
    {
        var canvas = new Canvas { Width = PanelIcons.Box, Height = PanelIcons.Box };
        foreach (var part in icon.Parts)
            canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = Shape(_highContrast ? part.Cut ?? part.Data : part.Data),
                Fill = _highContrast ? WeatherRow.Foreground
                    : Shaded(Colour(IsLight ? part.Light : part.Dark), (IsLight ? part.LightTo : part.DarkTo) is int to ? Colour(to) : null),
                Stroke = part.Edge is int edge && IsLight && !_highContrast ? new SolidColorBrush(Colour(edge)) : null,
                StrokeThickness = part.Edge is not null && IsLight && !_highContrast ? PanelIcons.EdgeWidth : 0,
            });
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    private static Canvas LargePicture(IReadOnlyList<PicturePart> parts)
    {
        var canvas = new Canvas { Width = WeatherPicture.Box, Height = WeatherPicture.Box };
        foreach (var part in parts)
            canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = Shape(part.Data),
                Fill = PictureBrush(part.Fill),
                Opacity = part.Opacity,
                RenderTransform = new CompositeTransform { TranslateX = part.X, TranslateY = part.Y, ScaleX = part.Scale, ScaleY = part.Scale, Rotation = part.Turn },
            });
        return canvas;
    }

    private static Brush PictureBrush(PictureFill fill)
    {
        if (fill.Colours.Length == 1) return new SolidColorBrush(Colour(fill.Colours[0]));
        if (!fill.Round)
            return new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(0.25, 1),
                GradientStops = { new GradientStop { Color = Colour(fill.Colours[0]), Offset = 0 }, new GradientStop { Color = Colour(fill.Colours[1]), Offset = 1 } },
            };
        var round = new RadialGradientBrush { Center = new(0.36, 0.32), RadiusX = 0.8, RadiusY = 0.8 };
        double[] at = [0, 0.55, 1];
        for (int i = 0; i < at.Length; i++) round.GradientStops.Add(new GradientStop { Color = Colour(fill.Colours[i]), Offset = at[i] });
        return round;
    }

    private static Geometry Shape(string data) => (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Geometry), data);

    private static Windows.UI.Color Colour(int hex) => Windows.UI.Color.FromArgb(255, (byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    /// <summary>What clicking the weather row used to do.</summary>
    private void FullForecast_Click(object sender, RoutedEventArgs e)
    {
        if (WeatherService.Current is not { } now) return;
        HideMenu();
        Launcher.Open(WeatherService.ClickUrl(now.Place, App.Settings.Current.WebSearchEngine));
    }
}
