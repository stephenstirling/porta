using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>The settings window: every setting of the old pop-up is there, reads and saves its own value, and is found by the search box.</summary>
public class SettingsWindowTests
{
    /// <summary>What the pop-up had, plus Mode. A setting that goes missing from the window fails here.</summary>
    private static readonly string[] FromThePopUp =
    [
        "Theme", "GlassOpacity", "GlassBlur", "KeepTextReadable", "GlassTint", "ColoredIcons", "CloseWhenClickedElsewhere", "OpenFromStartButton",
        "SearchExplorerContextMenu", "StartAtSignIn", "StartEarly", "ShowRecent", "RecentPictureGrid", "ShowUserFolderLink", "ShowControlPanel",
        "ShowWindowsUpdateStatus", "ShowWeather", "WeatherPlace", "WeatherCelsius", "WeatherWarnings", "ShowClockCard", "ShowLockButton", "ShowSleepButton",
        "ShowUpdateOptions", "SearchWikipedia", "SearchIMDb", "SearchYouTube", "WikipediaPictures", "SearchEpicLibrary", "EpicCoverImages",
        "SearchBattleNetGames", "SearchRecentFiles", "SearchArchiveContents", "ShowQuickAnswers", "OnlineCurrencyRates", "SearchTheWeb", "WebSearchEngine",
        "SearchLinkedIn", "LinkedInSearchArea", "SearchAmazon", "SearchEbay", "EbayAppId", "EbayCertId", "ForumAddress", "ForumName", "SearchForum",
    ];

    public static TheoryData<string> Saved => new(SettingsList.All.Where(s => s.Set is not null).Select(s => s.Key));

    [Fact]
    public void All_45_settings_of_the_pop_up_and_the_ones_added_since_are_in_the_window_once()
    {
        Assert.Equal(46, FromThePopUp.Length);
        Assert.Equal(FromThePopUp.Append("AccentColor").Append("ShowRecentApps").Order(), SettingsList.All.Where(s => s.Kind != SettingKind.Part).Select(s => s.Key).Order());
        Assert.Equal(["Appearance", "Menu", "Search this PC", "Search online", "Opening", "About"], SettingsList.Sections.Select(s => s.Name));
        foreach (var button in new[] { SettingsList.ResetAppearance, SettingsList.ExcludeFolders, SettingsList.EbayKeys, SettingsList.ForumButtons, SettingsList.Version, SettingsList.Updates })
            Assert.Single(SettingsList.All, s => s.Key == button);
    }

    [Theory]
    [MemberData(nameof(Saved))]
    public void Each_setting_changes_only_itself_and_survives_saving(string key)
    {
        var setting = SettingsList.All.Single(s => s.Key == key);
        object[] values = setting.Kind switch
        {
            SettingKind.Switch => [true, false],
            SettingKind.Slider => [0, 45, 100],
            SettingKind.Text => ["Springfield", ""],
            _ => Enumerable.Range(0, setting.Choices.Length).Cast<object>().ToArray(),
        };
        var before = Values(new PortaSettings());
        foreach (var value in values)
        {
            var settings = new PortaSettings();
            setting.Set!(settings, value);
            var read = JsonSerializer.Deserialize<PortaSettings>(JsonSerializer.Serialize(settings))!;
            Assert.Equal(value, setting.Get!(read));
            Assert.Equal(before.Where(p => !Own(p.Key)), Values(read).Where(p => !Own(p.Key))); // nothing else moved
        }

        // "Recent as" also switches previews on or off.
        bool Own(string name) => name == key || (key == nameof(PortaSettings.RecentPictureGrid) && name == nameof(PortaSettings.ShowRecentPreviews));
        static Dictionary<string, string> Values(PortaSettings s) =>
            typeof(PortaSettings).GetProperties().ToDictionary(p => p.Name, p => JsonSerializer.Serialize(p.GetValue(s)));
    }

    [Theory]
    [MemberData(nameof(Saved))]
    public void The_menu_acts_on_each_setting(string key) =>
        Assert.Contains($"case nameof(PortaSettings.{key}):", Source("MenuWindow.Settings.cs"));

    [Fact]
    public void A_setting_greys_out_with_the_one_it_depends_on()
    {
        var off = new PortaSettings { ShowWeather = false, SearchTheWeb = false, SearchWikipedia = false, SearchLinkedIn = false, SearchRecentFiles = false, ShowQuickAnswers = false, StartAtSignIn = null };
        var on = new PortaSettings { SearchLinkedIn = true, SearchRecentFiles = true, StartAtSignIn = true };
        string[] depend = ["WeatherPlace", "WeatherCelsius", "WeatherWarnings", "WebSearchEngine", "WikipediaPictures", "LinkedInSearchArea", "OnlineCurrencyRates", "StartEarly"];
        Assert.Equal(depend.Order(), SettingsList.All.Where(s => s.EnabledWhen is not null).Select(s => s.Key).Order());
        Assert.All(SettingsList.All.Where(s => s.EnabledWhen is not null), s => Assert.True(!s.EnabledWhen!(off) && s.EnabledWhen(on)));
    }

    [Fact]
    public void Reset_appearance_resets_the_Appearance_page_and_nothing_else()
    {
        Assert.Equal(["Theme", "AccentColor", "GlassTint", "GlassOpacity", "GlassBlur", "KeepTextReadable", "ColoredIcons"], SettingsList.ResetKeys);
        static PortaSettings Others() => new()
        {
            ShowSleepButton = false, ShowRecentPreviews = false, ShowWindowsUpdateStatus = false, ShowWeather = false, WeatherWarnings = false,
            WeatherCelsius = true, WeatherPlace = "Springfield", ShowClockCard = true, SearchTheWeb = false,
        };
        var settings = Others();
        (settings.Theme, settings.GlassOpacity, settings.GlassTint, settings.GlassBlur, settings.KeepTextReadable, settings.ColoredIcons, settings.AccentColor) = ("Dark", 90, "Plum", false, false, false, "Windows");
        Assert.Equal(SettingsList.ResetKeys, SettingsList.Reset(settings));
        Assert.Equal(JsonSerializer.Serialize(Others()), JsonSerializer.Serialize(settings));
        Assert.Empty(SettingsList.Reset(settings));
    }

    /// <summary>American spelling in everything on show: the settings, and any text in the code or the XAML. Search words and names in the code don't count.</summary>
    [Fact]
    public void Visible_text_uses_American_spelling()
    {
        var british = new Regex(@"colour|\bgrey|\bcentred?\b|behaviour|favourite|licence|cancelled|labelled|neighbour|\bmaths\b|(organ|recogn|personal|custom|minim|maxim|synchron)is(e|ing|ation)", RegexOptions.IgnoreCase);
        Assert.All(SettingsList.Sections, s => Assert.DoesNotMatch(british, s.Name + s.About));
        Assert.All(SettingsList.All, s => Assert.DoesNotMatch(british, string.Join(' ', [s.Title, s.Note ?? "", s.Placeholder, .. s.Choices])));
        var app = Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta");
        foreach (var file in Directory.GetFiles(app, "*.xaml"))
            foreach (Match text in Regex.Matches(File.ReadAllText(file), "(Text|Content|Header|PlaceholderText|ToolTipService.ToolTip|AutomationProperties.Name|AutomationProperties.HelpText)=\"([^\"{]*)\""))
                Assert.DoesNotMatch(british, text.Groups[2].Value);
    }

    [Theory]
    [InlineData("celsius", "WeatherCelsius")]                       // a choice
    [InlineData("  WIKIPEDIA   pictures ", "WikipediaPictures")]     // every word, in any case
    [InlineData("administrator", "StartEarly")]                      // an explanation
    [InlineData("startup", "StartAtSignIn")]
    [InlineData("tint color", "GlassTint")]                          // either spelling
    [InlineData("app id", "EbayAppId")]
    public void The_search_box_finds_a_setting(string typed, string key) =>
        Assert.Contains(SettingsList.Find(typed, new PortaSettings()).SelectMany(f => f.Settings), s => s.Key == key);

    [Fact]
    public void A_search_lists_boxes_with_their_save_button_and_nothing_for_nonsense()
    {
        var keys = SettingsList.Find("cert", new PortaSettings()).Single().Settings.Select(s => s.Key).ToList();
        Assert.Equal(["EbayAppId", "EbayCertId", SettingsList.EbayKeys], keys);
        Assert.Empty(SettingsList.Find("zzz", new PortaSettings()));
        Assert.Empty(SettingsList.Find("  ", new PortaSettings()));
        // The forum's switch is only listed once there is a forum.
        Assert.DoesNotContain(SettingsList.Find("forum search", new PortaSettings()).SelectMany(f => f.Settings), s => s.Key == "SearchForum");
        Assert.Contains(SettingsList.Find("forum search", new PortaSettings { ForumAddress = "forum.example.com" }).SelectMany(f => f.Settings), s => s.Key == "SearchForum");
    }

    // ---------- Size and position ----------

    private static readonly (int, int, int, int) Screen = (0, 0, 1920, 1032);

    [Fact]
    public void The_window_opens_where_it_was_at_the_same_size_on_any_scale()
    {
        Assert.Equal((100, 50, 900, 700), WindowPlace.Fit(new(100, 50, 900, 700), Screen, 1));
        Assert.Equal((100, 50, 1350, 1032), WindowPlace.Fit(new(100, 50, 900, 700), Screen, 1.5)); // never taller than the screen
        Assert.Equal((-300, 50, 900, 700), WindowPlace.Fit(new(-300, 50, 900, 700), Screen, 1)); // partly off the side, as it was left
        Assert.Equal((2000, 80, 900, 700), WindowPlace.Fit(new(2000, 80, 900, 700), (1920, 0, 2560, 1392), 1)); // a second screen
    }

    [Theory]
    [InlineData(5000, 50)]   // its screen is gone
    [InlineData(100, 1020)]  // the title bar would be under the taskbar
    [InlineData(100, -400)]  // ... or above the screen
    [InlineData(1900, 50)]   // too little left to drag it by
    public void A_window_that_could_not_be_reached_opens_in_the_middle(int x, int y) =>
        Assert.Equal((510, 166, 900, 700), WindowPlace.Fit(new(x, y, 900, 700), Screen, 1));

    [Fact]
    public void The_first_time_it_opens_in_the_middle_and_the_place_is_saved_with_the_settings()
    {
        Assert.Equal((570, 206, 780, 620), WindowPlace.Fit(null, Screen, 1));
        Assert.DoesNotContain("SettingsWindow", JsonSerializer.Serialize(new PortaSettings()));
        var place = new WindowPlace(1, 2, 800, 600, Maximized: true);
        Assert.Equal(place, JsonSerializer.Deserialize<PortaSettings>(JsonSerializer.Serialize(new PortaSettings { SettingsWindow = place }))!.SettingsWindow);
    }

    // ---------- The window itself ----------

    [Fact]
    public void The_button_opens_the_window_the_pop_up_is_gone_and_nothing_is_built_before()
    {
        var xaml = Source("MenuWindow.xaml");
        var button = xaml[xaml.IndexOf("<Button x:Name=\"PaletteButton\"", StringComparison.Ordinal)..];
        Assert.Contains("Click=\"PortaSettings_Click\"", button[..button.IndexOf('>')]);
        Assert.DoesNotContain("PaletteFlyout", xaml);
        Assert.DoesNotContain("<ToggleSwitch", xaml);
        var made = Directory.GetFiles(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta"), "*.cs").Sum(f => File.ReadAllText(f).Split("new SettingsWindow(").Length - 1);
        Assert.Equal(1, made); // in OpenSettings, so the menu's start and opening carry none of it
        Assert.Contains("_settings = new SettingsWindow(this);", Source("MenuWindow.Settings.cs"));
    }

    [Fact]
    public void The_menu_closes_when_the_settings_window_is_clicked() =>
        Assert.Contains("if (ForegroundIsPorta() && Native.GetForegroundWindow() != _settings?.Hwnd) return;", Source("MenuWindow.xaml.cs"));

    [Fact]
    public void It_is_solid_and_usable_with_the_keyboard_and_a_screen_reader()
    {
        var xaml = Source("SettingsWindow.xaml");
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(xaml, "x:Key=\"SettingsBackgroundBrush\" Color=\"(#[^\"]+)\""))
            Assert.Equal(7, m.Groups[1].Length); // no see-through part
        Assert.DoesNotContain("SystemBackdrop", xaml + Source("SettingsWindow.xaml.cs"));
        Assert.Contains("<KeyboardAccelerator Key=\"F\" Modifiers=\"Control\"", xaml);
        Assert.Contains("KeyboardAcceleratorPlacementMode=\"Hidden\"", xaml); // no "Ctrl+F" tooltip over the page
        Assert.Contains("x:Name=\"SearchHint\" Text=\"Ctrl+F\"", xaml);
        var code = Source("SettingsWindow.xaml.cs");
        Assert.Contains("RaiseNotificationEvent(", code); // the number of settings found
        Assert.Contains("AutomationHeadingLevel.Level1", code);
        var lines = Source("SettingsWindow.Lines.cs");
        Assert.Contains("AutomationProperties.SetName(input, setting.Title);", lines);
        Assert.Contains("AutomationProperties.SetHelpText(input, setting.Note);", lines);
    }

    private static string Source(string file) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta", file)).Replace("\r\n", "\n");
    private static string Here([CallerFilePath] string path = "") => path;
}
