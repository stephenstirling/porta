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
        var updated = "Forecast: Open-Meteo, u" + ForecastText.Updated(DateTime.UtcNow - now.ReadAt)[1..];
        var source = ForecastText.Source(report, culture);

        var kind = WeatherText.KindFor(report.Code);
        CardPicture.Child = CardIcon(kind, report.IsDay, _highContrast ? 80 : WeatherArt.LargeSize);
        CardTemperature.Text = WeatherText.Degrees(report.Temperature);
        CardCondition.Text = WeatherText.Words(report.Code, report.IsDay);
        CardFeelsLike.Text = forecast is null ? "" : ForecastText.FeelsLike(forecast);
        CardPlace.Text = now.Place.Name;
        var today = ForecastText.Today(report, place);
        CardHighLow.Text = $"High {WeatherText.Degrees(today.High)} · {(today.Tonight ? "Tonight" : "Low")} {WeatherText.Degrees(today.Low)}";
        CardSource.Text = source;
        ToolTipService.SetToolTip(CardSource, report.Station is { Length: > 0 } station ? "Weather station: " + station : null);
        BuildCardAlerts(now);
        CardUpdated.Text = updated;
        // Read as one sentence; the pieces are for the eye.
        AutomationProperties.SetName(CardTemperature,
            $"{WeatherText.Spoken(now.Place.Name, report, place)}. {CardFeelsLike.Text}. {source}. {updated}");

        CardForecast.Visibility = forecast is null ? Visibility.Collapsed : Visibility.Visible;
        CardHours.Children.Clear();
        CardHours.ColumnDefinitions.Clear();
        CardDays.Children.Clear();
        if (forecast is null) return;

        foreach (var slot in ForecastText.HourList(forecast, place, report.Code))
        {
            if (slot.Sun is { } sun) { AddHourColumn(SunColumn(sun, culture)); continue; }
            var hour = slot.Hour!;
            var time = CardText(ForecastText.Hour(hour.Time, culture), 11, "CardSecondary", ForecastText.SpokenHour(hour, culture));
            var column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            column.Children.Add(time);
            column.Children.Add(CardIcon(WeatherText.KindFor(hour.Code), hour.IsDay, WeatherArt.ListSize));
            column.Children.Add(CardText(WeatherText.Degrees(hour.Temperature), 12));
            column.Children.Add(CardText(ForecastText.Chance(hour.Chance), 11, "CardRain"));
            AddHourColumn(column);
        }

        var days = ForecastText.NextDays(forecast, place);
        double coldest = days.Select(d => d.Low).DefaultIfEmpty().Min(), hottest = days.Select(d => d.High).DefaultIfEmpty().Max();
        var times = days.Select(d => ForecastText.Times(d, forecast.Hours, culture)).ToArray();
        double height = times.Any(t => t is not null) ? 36 : 30; // room for "Morning" under the day's name
        for (int i = 0; i < days.Count; i++) CardDays.Children.Add(DayRow(days[i], times[i], height, place, coldest, hottest, culture));

        CardWind.Text = ForecastText.Wind(forecast, report.Unit);
        CardHumidity.Text = $"{forecast.Humidity}%";
        CardSunrise.Text = forecast.Sunrise.ToString("t", culture);
        CardSunset.Text = forecast.Sunset.ToString("t", culture);
        AutomationProperties.SetName(CardWind, "Wind " + CardWind.Text);
        AutomationProperties.SetName(CardHumidity, "Humidity " + CardHumidity.Text);
        AutomationProperties.SetName(CardSunrise, "Sunrise " + CardSunrise.Text);
        AutomationProperties.SetName(CardSunset, "Sunset " + CardSunset.Text);
    }

    private void AddHourColumn(StackPanel column)
    {
        foreach (var child in column.Children.OfType<TextBlock>()) child.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(column, CardHours.ColumnDefinitions.Count);
        CardHours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        CardHours.Children.Add(column);
    }

    /// <summary>A sunrise or sunset between the hours: its time, the sun on the horizon and the word.</summary>
    private StackPanel SunColumn(SunTime sun, CultureInfo culture)
    {
        var word = sun.Rises ? "Sunrise" : "Sunset";
        var column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        column.Children.Add(CardText(ForecastText.ShortTime(sun.Time, culture), 11, "CardSecondary", $"{word} at {sun.Time.ToString("t", culture)}"));
        column.Children.Add(SunIcon(sun.Rises));
        var name = CardText(word, 11, "CardSecondary");
        name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        name.LineHeight = 16; // level with the temperatures
        column.Children.Add(name);
        return column;
    }

    private FrameworkElement SunIcon(bool rises)
    {
        if (_highContrast) return SimpleShape(WeatherShapes.Horizon(rises), WeatherArt.ListSize);
        int pixels = WeatherArt.Pixels(WeatherArt.ListSize, IconScale);
        var back = IsLight ? CardLight : CardDark;
        return DrawWeather(WeatherArt.Horizon(rises, IsLight, (back, back), pixels), pixels, IconScale);
    }

    private bool IsLight => Root.ActualTheme == ElementTheme.Light;

    /// <summary>Name with when rain is likely under it, icon, rain chance, low, a bar from low to high on the five days' scale, high.</summary>
    private Grid DayRow(DayForecast day, DayTimes? times, double height, DateTime place, double coldest, double hottest, CultureInfo culture)
    {
        var row = new Grid { Height = height, ColumnSpacing = 6, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) }; // the tooltip shows all along it
        if (times is not null) ToolTipService.SetToolTip(row, times.Spoken);
        foreach (var width in new[] { new GridLength(78), new(26), new(38), new(34), new GridLength(1, GridUnitType.Star), new(34) })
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

        var name = new StackPanel { Children = { CardText(ForecastText.DayName(day.Date, place, culture), 13, spoken: ForecastText.SpokenDay(day, times, place, culture)) } };
        if (times is not null) name.Children.Add(CardText(times.Short, 11, "CardSecondary"));
        foreach (var line in name.Children.OfType<TextBlock>())
        {
            line.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            line.LineHeight = line.FontSize + 2;
        }

        FrameworkElement[] cells =
        [
            name, CardIcon(WeatherText.KindFor(day.Code), true, WeatherArt.ListSize), chance, low, bar, high,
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

    /// <summary>What the card's pictures are drawn on: about the colour of a Windows pop-up.</summary>
    private static readonly Rgb CardDark = new(0x2C, 0x2C, 0x2C), CardLight = new(0xF3, 0xF3, 0xF3);

    /// <summary>The weather on the card: coloured, or one colour in high contrast mode.</summary>
    private FrameworkElement CardIcon(WeatherKind kind, bool isDay, double size)
    {
        if (_highContrast) return SimpleWeather(kind, isDay, size);
        int pixels = WeatherArt.Pixels(size, IconScale);
        var back = IsLight ? CardLight : CardDark;
        return DrawWeather(WeatherArt.For(kind, isDay, IsLight, (back, back), pixels), pixels, IconScale);
    }

    private Viewbox SimpleWeather(WeatherKind kind, bool isDay, double size) => SimpleShape(WeatherShapes.For(kind, isDay), size);

    private Viewbox SimpleShape(string data, double size) => new()
    {
        Width = size, Height = size,
        Child = new Canvas
        {
            Width = WeatherShapes.Box, Height = WeatherShapes.Box,
            Children = { new Microsoft.UI.Xaml.Shapes.Path { Data = Shape(data), Fill = WeatherRow.Foreground } },
        },
    };

    /// <summary>The screen's scale, for pictures drawn in its own pixels.</summary>
    private double IconScale => Root.XamlRoot?.RasterizationScale ?? 1;

    /// <summary>Puts a picture on screen. It is drawn in the screen's own pixels, so one of them is one pixel at every scale.</summary>
    internal static Canvas DrawWeather(WeatherPicture picture, int pixels, double scale)
    {
        var shapes = new Canvas { RenderTransform = new ScaleTransform { ScaleX = 1 / scale, ScaleY = 1 / scale } };
        foreach (var part in picture.Parts)
        {
            var shape = new Microsoft.UI.Xaml.Shapes.Path { Data = Shape(part.Data), Opacity = part.Opacity };
            if (part.Stroke > 0) (shape.Stroke, shape.StrokeThickness, shape.StrokeLineJoin) = (ArtBrush(part.Fill), part.Stroke, PenLineJoin.Round);
            else shape.Fill = ArtBrush(part.Fill);
            shapes.Children.Add(shape);
        }
        return new Canvas { Width = pixels / scale, Height = pixels / scale, IsHitTestVisible = false, Children = { shapes } };
    }

    private static Brush ArtBrush(ArtFill fill)
    {
        static Windows.UI.Color colour(ArtStop s) => Windows.UI.Color.FromArgb((byte)Math.Round(s.Alpha * 255), s.Colour.R, s.Colour.G, s.Colour.B);
        if (fill.Stops.Length == 1) return new SolidColorBrush(colour(fill.Stops[0]));
        if (!fill.Round)
        {
            var down = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(fill.X, fill.Y) };
            foreach (var stop in fill.Stops) down.GradientStops.Add(new GradientStop { Color = colour(stop), Offset = stop.At });
            return down;
        }
        var round = new RadialGradientBrush { Center = new(fill.X, fill.Y), RadiusX = fill.Radius, RadiusY = fill.Radius };
        foreach (var stop in fill.Stops) round.GradientStops.Add(new GradientStop { Color = colour(stop), Offset = stop.At });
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
