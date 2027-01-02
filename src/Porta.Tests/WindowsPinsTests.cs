using System.Runtime.CompilerServices;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>On the first start only, Porta offers to copy the pins from Windows' own Start menu, in order.</summary>
public sealed class WindowsPinsTests
{
    private static readonly AppEntry Garden = new() { Id = "Example.Garden_abc123!App", Name = "Garden Planner" };
    private static readonly AppEntry Kettle = new() { Id = @"{6D809377-6AF0-444B-8957-A3773F02200E}\Kettle\kettle.exe", Name = "Kettle" };
    private static readonly AppEntry Lantern = new() { Id = "Example.Lantern", Name = "Lantern Notes" };
    private static readonly AppEntry[] Installed = [Garden, Kettle, Lantern];

    [Fact]
    public void Pins_come_over_in_Windows_order_and_missing_ones_are_skipped()
    {
        const string json = """
            {"pinnedList":[
              {"desktopAppLink":"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Lantern Notes.lnk"},
              {"packagedAppId":"Example.Gone_xyz!App"},
              {"packagedAppId":"example.garden_ABC123!App"},
              {"desktopAppId":"{6D809377-6AF0-444B-8957-A3773F02200E}\\Kettle\\kettle.exe"},
              {"packagedAppId":"Example.Garden_abc123!App"},
              {"secondaryTile":"something else"}
            ]}
            """;
        var pins = WindowsPins.Match(json, Installed, expand: path => path.Replace("%APPDATA%", @"C:\Users\someone\AppData\Roaming"));
        Assert.Equal(["Lantern Notes", "Garden Planner", "Kettle"], pins.Select(a => a.Name)); // no repeats
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"pinnedList\":\"nope\"}")]
    public void Unreadable_answers_offer_nothing(string json) => Assert.Empty(WindowsPins.Match(json, Installed));

    [Fact]
    public void Offered_only_on_the_first_start_with_no_saved_pins()
    {
        var store = Source("Services/SettingsStore.cs");
        Assert.Contains("if (Current.FirstRunDone) return false;", store);
        Assert.Contains("bool noPinsYet = ActiveProfile.Pins.Count == 0;", store);
        Assert.Contains("return noPinsYet && !Temporary;", store);

        var menu = Source("MenuWindow.xaml.cs");
        Assert.Contains("if (firstStart) _ = OfferWindowsPinsAsync();", menu);
        Assert.DoesNotContain("WindowsPinsOffered", menu); // nothing saved: the offer can't come back on a later start
        Assert.Contains("App.Settings.ReplacePinsWith(_windowsPins);", menu);
        Assert.Contains("x:Name=\"WindowsPinsInfoBar\"", Source("MenuWindow.xaml"));
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));
}
