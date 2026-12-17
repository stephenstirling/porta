using System.Runtime.CompilerServices;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>"Recently added" in All apps: apps new in the last 7 days, up to 3, and the letter headings it sits above.</summary>
public sealed class RecentlyAddedTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    private static AppEntry App(string name) => new() { Id = name.ToLowerInvariant(), Name = name };

    [Fact]
    public void Up_to_three_apps_from_the_last_seven_days_newest_first()
    {
        AppEntry[] apps = [App("Garden"), App("Kettle"), App("Lantern"), App("Meadow"), App("Orchard")];
        var seen = new Dictionary<string, DateTime>
        {
            ["garden"] = Now.AddDays(-8),     // too old
            ["kettle"] = Now.AddDays(-1),
            ["lantern"] = Now.AddHours(-2),
            ["meadow"] = Now.AddDays(-6),
            ["orchard"] = Now.AddDays(-3),
        };
        Assert.Equal(["Lantern", "Kettle", "Orchard"], AppsSeen.RecentlyAdded(apps, seen, Now).Select(a => a.Name));
        Assert.Empty(AppsSeen.RecentlyAdded(apps, new Dictionary<string, DateTime>(), Now));
    }

    [Fact]
    public void Apps_there_the_first_time_count_as_old_and_one_that_appears_later_is_new()
    {
        // The first time, everything already installed counts as old: never "recently added".
        var first = AppsSeen.Update(null, ["garden", "kettle"], Now);
        Assert.All(first.Values, at => Assert.Equal(DateTime.MinValue, at));

        var later = Now.AddDays(10);
        var second = AppsSeen.Update(first, ["garden", "kettle", "lantern"], later);
        Assert.Equal(first["kettle"], second["kettle"]);    // updated or not, the first date stays
        Assert.Equal(later, second["lantern"]);             // new since last time
        Assert.Equal(["lantern"], AppsSeen.RecentlyAdded([App("Garden"), App("Kettle"), App("Lantern")], second, later).Select(a => a.Id));

        var third = AppsSeen.Update(second, ["garden", "lantern"], later);
        Assert.False(third.ContainsKey("kettle"));          // uninstalled: forgotten, so a reinstall is new again
    }

    [Fact]
    public void Recently_added_sits_above_the_letters_with_its_own_tile_in_the_letter_grid()
    {
        var group = new AppGroup(AppGroup.RecentlyAddedKey, [App("Lantern")], tile: "New");
        Assert.Equal("Recently added", group.Key);
        Assert.Equal("New", group.Tile);
        Assert.Equal("G", new AppGroup("G", [App("Garden")]).Tile);

        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("groups.Insert(0, new AppGroup(AppGroup.RecentlyAddedKey, recent, tile: \"New\"));", code);
        Assert.Contains("var recent = _recentlyAdded.Where(a => !App.Settings.IsHidden(a.Id)).ToList();", code); // hidden apps stay hidden
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("<SemanticZoom x:Name=\"AllAppsZoom\"", xaml);          // letter headings open the letter grid
        Assert.Contains("ToolTipService.ToolTip=\"Jump to a letter\"", xaml);
        Assert.Contains("Text=\"{Binding Group.Tile}\"", xaml);
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));
}
