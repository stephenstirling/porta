using System.Runtime.CompilerServices;
using System.Text.Json;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>The weather row's place in the right panel, its settings, and the README's privacy note.</summary>
public sealed class WeatherRowTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    private static string Readme([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "README.md"));

    [Fact]
    public void The_row_sits_under_Windows_Update_built_the_same_way()
    {
        var xaml = Source("MenuWindow.xaml");
        int update = xaml.IndexOf("<Button x:Name=\"WindowsUpdateRow\" Style=\"{StaticResource RailButton}\"", StringComparison.Ordinal);
        int weather = xaml.IndexOf("<Button x:Name=\"WeatherRow\" Style=\"{StaticResource RailButton}\"", StringComparison.Ordinal);
        int listEnd = xaml.IndexOf("</ScrollViewer>", weather, StringComparison.Ordinal);
        Assert.True(update > 0 && weather > update && listEnd > weather); // in the scrolling list: Sleep and Power stay put
        Assert.Equal(-1, xaml.IndexOf("<Button ", update + 10, weather - update - 10, StringComparison.Ordinal)); // directly below

        var row = xaml[weather..xaml.IndexOf("</Button>", weather, StringComparison.Ordinal)];
        Assert.Contains("Orientation=\"Horizontal\" Spacing=\"14\"", row);
        Assert.Contains("<Grid x:Name=\"WeatherIcon\" Width=\"18\" Height=\"18\" VerticalAlignment=\"Center\" />", row);
        Assert.Contains("FontSize=\"11\" LineHeight=\"14\"", row); // like "Up to date"
        Assert.Contains("Foreground=\"{ThemeResource TextFillColorTertiaryBrush}\"", row);
        Assert.Contains("Visibility=\"Collapsed\"", row); // hidden until there is weather, and on failure
    }

    [Fact]
    public void Settings_on_by_default_backed_up_and_reset()
    {
        var fresh = new PortaSettings();
        Assert.True(fresh.ShowWeather);
        Assert.Null(fresh.WeatherPlace);
        Assert.Null(fresh.WeatherCelsius);

        // Backups save the whole settings file, so these come back with it.
        var copy = JsonSerializer.Deserialize<PortaSettings>(JsonSerializer.Serialize(
            new PortaSettings { ShowWeather = false, WeatherPlace = "12345", WeatherCelsius = true }))!;
        Assert.False(copy.ShowWeather); // a saved "off" is kept
        Assert.Equal("12345", copy.WeatherPlace);
        Assert.True(copy.WeatherCelsius);

        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("Header=\"Show weather\"", xaml);
        Assert.Contains("x:Name=\"WeatherPlaceBox\"", xaml);
        Assert.Contains("x:Name=\"WeatherUnitPicker\"", xaml);

        var code = Source("MenuWindow.xaml.cs");
        var reset = code[code.IndexOf("private void ResetGlassAppearance_Click", StringComparison.Ordinal)..];
        reset = reset[..reset.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Contains("ShowWeatherToggle.IsOn = true;", reset);
        Assert.Contains("App.Settings.Current.WeatherCelsius = null;", reset);
        Assert.Contains("if (!App.Settings.Current.ShowWeather) return;", code); // off: no location, nothing sent
    }

    [Fact]
    public void Existing_settings_that_never_set_it_get_weather_on()
    {
        var older = JsonSerializer.Deserialize<PortaSettings>("""{ "Version": 5, "GlassOpacity": 30 }""")!;
        Porta.Services.SettingsStore.Migrate(older);
        Assert.True(older.ShowWeather);
        Assert.Equal(6, older.Version);

        var chosenOff = JsonSerializer.Deserialize<PortaSettings>("""{ "Version": 6, "ShowWeather": false }""")!;
        Porta.Services.SettingsStore.Migrate(chosenOff);
        Assert.False(chosenOff.ShowWeather); // turned off since: stays off
    }

    [Fact]
    public void Read_in_the_background_only_once_the_menu_opens()
    {
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = RefreshWeatherRowAsync());", code);
        // Nothing reads the weather (or asks for the location) at startup: only opening the menu, the switch, or a
        // changed ZIP code or unit in the settings pop-up does.
        var callers = System.Text.RegularExpressions.Regex.Matches(code, @"RefreshWeatherRowAsync\(\)").Count;
        Assert.Equal(5, callers); // the definition, opening the menu, the switch, the ZIP code box, the unit
        var startup = code[..code.IndexOf("private void OnCatalogLoaded", StringComparison.Ordinal)];
        Assert.DoesNotContain("RefreshWeatherRowAsync", startup[..startup.IndexOf("DispatcherQueuePriority.Low, () => _ = RefreshWindowsUpdateRowAsync", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Set_your_location_opens_the_settings_at_the_ZIP_code_box()
    {
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("PaletteFlyout.ShowAt(PaletteButton);", code);
        Assert.Contains("WeatherPlaceBox.Focus(FocusState.Programmatic);", code);
        Assert.Contains("Opened=\"PaletteFlyout_Opened\"", Source("MenuWindow.xaml"));
    }

    [Fact]
    public void The_README_says_what_is_sent()
    {
        var readme = Readme();
        Assert.Contains("**Only rough coordinates or the ZIP code are sent, to Open-Meteo, and nothing else.**", readme);
        Assert.Contains("(`ShowWeather`, **on** by default", readme);
        Assert.Contains("To turn it off", readme);
        Assert.Contains("never guessed from your internet connection", readme);
        Assert.Contains("GeoNames", readme);
    }
}
