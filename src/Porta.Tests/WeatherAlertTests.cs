using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Weather warnings: what is asked, what the row and card say, and what happens when the check fails.</summary>
public sealed class WeatherAlertTests
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateTime Now = new(2026, 6, 15, 19, 10, 0, DateTimeKind.Utc); // 3:10 PM at the place
    private static readonly TimeSpan There = TimeSpan.FromHours(-4);

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 6, day, hour, minute, 0, There);

    private static WeatherAlert Alert(string name, DateTimeOffset? ends = null, int severity = 2, DateTimeOffset? expires = null) =>
        new(name, AlertText.LevelFor(name, severity), severity, ends ?? At(15, 20), expires);

    private static AlertCheck Good(params WeatherAlert[] alerts) => new(alerts, Now, Now);

    [Theory]
    [InlineData("Tornado Warning", 0, AlertLevel.Warning)]
    [InlineData("Civil Emergency Message", 1, AlertLevel.Warning)]
    [InlineData("Tornado Watch", 0, AlertLevel.Watch)]
    [InlineData("Winter Weather Advisory", 2, AlertLevel.Advisory)]
    [InlineData("Air Quality Alert", 4, AlertLevel.Advisory)]
    [InlineData("Rip Current Statement", 2, AlertLevel.Statement)]
    [InlineData("Severe Weather Statement", 1, AlertLevel.Advisory)] // severe: not left to the card alone
    public void The_level_comes_from_the_official_name(string name, int severity, AlertLevel level) =>
        Assert.Equal(level, AlertText.LevelFor(name, severity));

    [Fact]
    public void The_most_serious_one_takes_over_the_row()
    {
        var check = Good(Alert("Rip Current Statement"), Alert("Heat Advisory"), Alert("Flood Watch"), Alert("Flood Warning"), Alert("Tornado Warning", severity: 0));
        Assert.Equal(new AlertLine(AlertLevel.Warning, "Tornado Warning", 3), AlertText.Line(check, Now)); // the statement isn't counted
        Assert.Equal("Tornado Warning and 3 more", AlertText.Line(check, Now)!.Spoken);
        Assert.Equal(["Tornado Warning", "Flood Warning", "Flood Watch", "Heat Advisory", "Rip Current Statement"], AlertText.Active(check, Now).Select(a => a.Event));
        Assert.Null(AlertText.Line(Good(Alert("Rip Current Statement")), Now));
        Assert.Null(AlertText.Line(Good(), Now));
        Assert.Null(AlertText.Line(null, Now)); // off, outside the US, or not asked yet
        Assert.Single(AlertText.Active(Good(Alert("Flood Watch"), Alert("Flood Watch")), Now));
    }

    [Fact]
    public void It_goes_when_it_has_ended()
    {
        var check = Good(Alert("Tornado Warning", At(15, 16)));
        Assert.NotNull(AlertText.Line(check, Now));
        Assert.Null(AlertText.Line(check, Now.AddHours(1)));
    }

    [Fact]
    public void The_card_says_when_it_ends_in_the_places_time()
    {
        string Until(DateTimeOffset? ends) => AlertText.Until(new("X Warning", AlertLevel.Warning, 1, ends, null), Now, Us);
        Assert.Equal("Until 5:45 PM today", Until(At(15, 17, 45)));
        Assert.Equal("Until 6 AM tomorrow", Until(At(16, 6)));
        Assert.Equal("Until 6 PM Thursday", Until(At(18, 18)));
        Assert.Equal("Until 6 PM June 25", Until(At(25, 18)));
        Assert.Equal("End time not given", Until(null));
    }

    [Fact]
    public void A_failed_check_never_looks_like_no_warnings()
    {
        var never = NationalWeatherService.Next(null, null, Now);
        Assert.True(never.Failed);
        Assert.True(AlertText.CardSaysFailed(never, Now)); // the card says it straight away
        Assert.Null(AlertText.Line(never, Now));           // the row only after an hour of failures, see WeatherAlertRetryTests
        Assert.Equal("There may be some. Last tried 10 min ago.", AlertText.FailedDetail(never, Now.AddMinutes(10)));

        // The last answer was "none": that isn't known any more either.
        Assert.Null(AlertText.Line(NationalWeatherService.Next(null, [], Now), Now));
        Assert.True(AlertText.CardSaysFailed(NationalWeatherService.Next(Good(), null, Now.AddMinutes(30)), Now.AddMinutes(30)));
        Assert.False(AlertText.CardSaysFailed(Good(), Now));

        // A known warning stays until it ends, with the time of the last check; after that it's unknown again.
        var known = Good(Alert("Tornado Warning", At(15, 17, 45)));
        var failed = NationalWeatherService.Next(known, null, Now.AddMinutes(40));
        Assert.Equal("Tornado Warning", AlertText.Line(failed, Now.AddMinutes(40))!.Text);
        Assert.Equal("Until 5:45 PM today · last checked 40 min ago", AlertText.Detail(failed.Alerts[0], failed, Now.AddMinutes(40), Us));
        Assert.False(AlertText.CardSaysFailed(failed, Now.AddMinutes(40))); // the warning itself says how old it is
        Assert.True(AlertText.CardSaysFailed(failed, Now.AddHours(3)));

        // With only a statement known, the card still says that it couldn't check.
        Assert.True(AlertText.CardSaysFailed(NationalWeatherService.Next(Good(Alert("Rip Current Statement")), null, Now.AddMinutes(30)), Now.AddMinutes(30)));
    }

    [Theory]
    [InlineData("US", true)]
    [InlineData("PR", true)]
    [InlineData("CA", false)]
    [InlineData("GB", false)]
    [InlineData(null, false)]
    public void Only_places_in_the_US_are_asked_about(string? country, bool covered) =>
        Assert.Equal(covered, NationalWeatherService.Covers(new(1, 2, "Townname", country)));

    [Fact]
    public void Only_the_rounded_location_is_sent_at_most_every_30_minutes()
    {
        var place = new WeatherPlace(40.12345, -75.40001, "Townname", "US");
        Assert.Equal("https://api.weather.gov/alerts/active?point=40.12,-75.4", NationalWeatherService.AlertsUrl(place));
        Assert.Equal("https://forecast.weather.gov/MapClick.php?lat=40.12&lon=-75.4", NationalWeatherService.PageUrl(place));
        Assert.True(NationalWeatherService.IsStale(null, Now));
        Assert.False(NationalWeatherService.IsStale(Good(), Now.AddMinutes(29)));
        Assert.True(NationalWeatherService.IsStale(Good(), Now.AddMinutes(30)));
        Assert.False(NationalWeatherService.IsStale(NationalWeatherService.Next(null, null, Now), Now.AddMinutes(29))); // also after a failure
    }

    [Fact]
    public void Reading_the_answer()
    {
        const string answer = """
            {"type":"FeatureCollection","features":[
              {"properties":{"event":"Winter Storm Warning","severity":"Severe","status":"Actual","messageType":"Update","ends":"2026-06-15T18:00:00-04:00","expires":"2026-06-15T16:00:00-04:00"}},
              {"properties":{"event":"Air Quality Alert","severity":"Unknown","status":"Actual","messageType":"Alert","ends":null,"expires":"2026-06-15T20:00:00-04:00"}},
              {"properties":{"event":"Tornado Warning","severity":"Extreme","status":"Test","messageType":"Alert"}},
              {"properties":{"event":"Flood Watch","severity":"Severe","status":"Actual","messageType":"Cancel"}}]}
            """;
        Assert.Equal(
            [new("Winter Storm Warning", AlertLevel.Warning, 1, At(15, 18), At(15, 16)), new("Air Quality Alert", AlertLevel.Advisory, 4, null, At(15, 20))],
            NationalWeatherService.Parse(answer)!);
        Assert.Empty(NationalWeatherService.Parse("""{"features":[]}""")!);
        foreach (var broken in new[] { "", "{}", "<html>", """{"features":[{}]}""", """{"features":[{"properties":{"severity":"Severe"}}]}""", """{"features":null}""" })
            Assert.Null(NationalWeatherService.Parse(broken)); // counts as a failed check, not as "none"
    }

    [Fact]
    public void The_setting_is_on_by_default_and_off_sends_nothing()
    {
        Assert.True(new PortaSettings().WeatherWarnings);
        Assert.True(JsonSerializer.Deserialize<PortaSettings>("{}")!.WeatherWarnings);
        Assert.False(JsonSerializer.Deserialize<PortaSettings>(JsonSerializer.Serialize(new PortaSettings { WeatherWarnings = false }))!.WeatherWarnings);
        var code = Source("MenuWindow.WeatherAlerts.cs");
        Assert.Contains("if (!App.Settings.Current.WeatherWarnings || WeatherService.Current is not { } now) return;", code);
        Assert.Contains("if (!Covers(place)) return;", Source(Path.Combine("Services", "NationalWeatherService.cs")));
        Assert.Equal("Weather warnings (US)", SettingsList.All.Single(s => s.Key == nameof(PortaSettings.WeatherWarnings)).Title);
        var readme = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "README.md"));
        Assert.Contains("(`WeatherWarnings`, **on** by default", readme);
        Assert.Contains("`api.weather.gov`", readme);
    }

    [Fact]
    public void Warnings_differ_by_shape_too_and_a_long_town_keeps_its_high_and_low()
    {
        Assert.NotEqual(AlertText.Triangle, AlertText.Circle);
        var report = new WeatherReport(49, 45, true, 58, 44, TemperatureUnit.Fahrenheit);
        Assert.Equal("· H 58° L 44°", WeatherText.HighLow(report, new DateTime(2026, 6, 15, 12, 0, 0)));
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("x:Name=\"WeatherHeadline\" TextTrimming=\"CharacterEllipsis\" MaxWidth=\"180\" HorizontalAlignment=\"Left\"", xaml); // or a long line under it pushes it aside
        foreach (var name in new[] { "WeatherHighLow", "CardHighLow" })
        {
            int at = xaml.IndexOf($"x:Name=\"{name}\"", StringComparison.Ordinal);
            Assert.DoesNotContain("TextTrimming", xaml[at..xaml.IndexOf("/>", at, StringComparison.Ordinal)]);
        }
    }

    [Fact]
    public void The_sample_warning_is_only_in_test_builds()
    {
        var sample = Source("MenuWindow.SampleWarning.cs").Trim();
        Assert.StartsWith("#if DEBUG", sample);
        Assert.EndsWith("#endif", sample);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(sample, "#endif").Count); // the whole file
        Assert.Contains("new(\"Sample: \" + name", sample); // marked on the row and the card
        Assert.DoesNotContain("Settings.Save", sample);
        var script = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "tools", "Build-Release.ps1"));
        Assert.Contains("-c Release", script); // releases leave it out
    }

    private static string Here([CallerFilePath] string here = "") => here;

    private static string Source(string file) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta", file));
}
