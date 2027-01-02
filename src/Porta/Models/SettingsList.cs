using Porta.Services;

namespace Porta.Models;

public enum SettingKind { Switch, Choice, Slider, Text, Secret, Part }

/// <summary>
/// One line of the settings window. <see cref="Key"/> is the name in <see cref="PortaSettings"/>. A <see cref="SettingKind.Part"/>
/// is a line without a value of its own (a button, the version), and a text without <see cref="Set"/> is saved by its button.
/// </summary>
public sealed record Setting(string Key, string Title, SettingKind Kind)
{
    public string? Note { get; init; }
    public string[] Choices { get; init; } = [];
    public string Placeholder { get; init; } = "";
    /// <summary>More words the search box finds it by.</summary>
    public string Words { get; init; } = "";
    /// <summary>bool for a switch, the place in <see cref="Choices"/> for a choice, 0 to 100 for a slider, or text.</summary>
    public Func<PortaSettings, object>? Get { get; init; }
    public Action<PortaSettings, object>? Set { get; init; }
    /// <summary>Greyed out while this is false: the setting it depends on is off.</summary>
    public Func<PortaSettings, bool>? EnabledWhen { get; init; }
    /// <summary>Lines that only work together, such as boxes and their Save button: a search that finds one lists them all.</summary>
    public string? Together { get; init; }
    /// <summary>Not listed while this is false.</summary>
    public Func<PortaSettings, bool>? ShownWhen { get; init; }
}

public sealed record SettingsGroup(string? Title, Setting[] Settings);
public sealed record SettingsSection(string Name, string Glyph, string About, SettingsGroup[] Groups);

/// <summary>Everything in the settings window, in its six sections: names, explanations, and how each value is read and saved.</summary>
public static class SettingsList
{
    public const string Sample = "Sample", ResetAppearance = "ResetAppearance", ExcludeFolders = "ExcludeFolders", EbayKeys = "EbayKeys",
        ForumButtons = "ForumButtons", Version = "Version", Updates = "Updates", EbayAppId = "EbayAppId", EbayCertId = "EbayCertId";

    public static readonly string[] Tints = ["Midnight", "Slate", "Plum", "Warm", "Frost", "Wallpaper"];

    public static readonly SettingsSection[] Sections =
    [
        new("Appearance", "\uE790", "How the menu looks. The sample shows your changes as you make them.",
        [
            new(null,
            [
                Part(Sample, ""),
                Choice(nameof(PortaSettings.Theme), "Mode", ["Dark", "Light", "Follow Windows"],
                    s => ThemeChoice.ToPicker(s.Theme), (s, i) => s.Theme = ThemeChoice.FromPicker(i)) with { Words = "theme" },
                Choice(nameof(PortaSettings.AccentColor), "Accent color", ["Porta blue", "Windows accent"],
                    s => s.AccentColor == Accent.Windows ? 1 : 0, (s, i) => s.AccentColor = i == 1 ? Accent.Windows : null) with
                    { Words = "colour highlight", Note = "For the search outline, selection, switches and links. Made lighter or darker where it would be hard to read." },
                Choice(nameof(PortaSettings.GlassTint), "Tint color", Tints,
                    s => Math.Max(0, Array.IndexOf(Tints, s.GlassTint)), (s, i) => s.GlassTint = Tints[i]) with { Words = "colour glass" },
                new(nameof(PortaSettings.GlassOpacity), "Glass opacity", SettingKind.Slider)
                    { Get = s => s.GlassOpacity, Set = (s, v) => s.GlassOpacity = (int)v, Words = "transparency clear frosted" },
                Switch(nameof(PortaSettings.GlassBlur), "Blur behind menu", s => s.GlassBlur, (s, on) => s.GlassBlur = on,
                    "Turn it off to make the menu truly see-through: the wallpaper shows sharp behind it."),
                Switch(nameof(PortaSettings.KeepTextReadable), "Keep text readable on bright backgrounds", s => s.KeepTextReadable, (s, on) => s.KeepTextReadable = on,
                    "When the menu opens over something that would hide its text (a white window in dark mode, a dark one in light mode), the glass gets just thick enough to read. Porta looks at the colors behind the menu as it opens, in memory only; nothing is saved or sent."),
                Switch(nameof(PortaSettings.ColoredIcons), "Colored icons", s => s.ColoredIcons, (s, on) => s.ColoredIcons = on) with { Words = "coloured" },
                Part(ResetAppearance, "Reset appearance", "Sets everything on this page back to how Porta comes. Your other settings stay as they are.") with { Words = "defaults" },
            ]),
        ]),
        new("Menu", "\uE8A9", "What the menu shows.",
        [
            new("Recent",
            [
                Switch(nameof(PortaSettings.ShowRecentApps), "Show recent apps", s => s.ShowRecentApps, (s, on) => s.ShowRecentApps = on,
                    "A row of the apps you opened last and haven't pinned. Apps opened outside Porta are included while “track app launches” is on in Windows' privacy settings. Kept only on this PC."),
                Switch(nameof(PortaSettings.ShowRecent), "Show recent files", s => s.ShowRecent, (s, on) => s.ShowRecent = on) with { Words = "items" },
                Choice(nameof(PortaSettings.RecentPictureGrid), "Recent files as", ["Pictures and list", "List only", "Small icons, no previews"],
                    s => !s.ShowRecentPreviews ? 2 : s.RecentPictureGrid ? 0 : 1,
                    (s, i) => (s.ShowRecentPreviews, s.RecentPictureGrid) = (i != 2, i != 1)) with
                    { Words = "show previews thumbnails photos videos grid tiles", Note = "Pictures and videos as a grid, or everything in one list. “No previews” also covers recent files in search." },
            ]),
            new("Right panel",
            [
                Switch(nameof(PortaSettings.ShowUserFolderLink), "Show my folder link", s => s.ShowUserFolderLink, (s, on) => s.ShowUserFolderLink = on),
                Switch(nameof(PortaSettings.ShowControlPanel), "Show Control Panel", s => s.ShowControlPanel, (s, on) => s.ShowControlPanel = on),
                Switch(nameof(PortaSettings.ShowWindowsUpdateStatus), "Show Windows Update status", s => s.ShowWindowsUpdateStatus, (s, on) => s.ShowWindowsUpdateStatus = on),
                Switch(nameof(PortaSettings.ShowClockCard), "Show clock card", s => s.ShowClockCard, (s, on) => s.ShowClockCard = on) with { Words = "time date" },
            ]),
            new("Power",
            [
                Switch(nameof(PortaSettings.ShowLockButton), "Show lock button", s => s.ShowLockButton, (s, on) => s.ShowLockButton = on),
                Switch(nameof(PortaSettings.ShowSleepButton), "Show sleep button", s => s.ShowSleepButton, (s, on) => s.ShowSleepButton = on),
                Switch(nameof(PortaSettings.ShowUpdateOptions), "Show update options in the power menu", s => s.ShowUpdateOptions, (s, on) => s.ShowUpdateOptions = on),
            ]),
            new("Weather",
            [
                Switch(nameof(PortaSettings.ShowWeather), "Show weather", s => s.ShowWeather, (s, on) => s.ShowWeather = on),
                new(nameof(PortaSettings.WeatherPlace), "ZIP code or city (when location is off)", SettingKind.Text)
                {
                    Placeholder = "e.g. 12345", EnabledWhen = s => s.ShowWeather, Words = "town",
                    Get = s => s.WeatherPlace ?? "", Set = (s, v) => s.WeatherPlace = string.IsNullOrWhiteSpace((string)v) ? null : ((string)v).Trim(),
                },
                Choice(nameof(PortaSettings.WeatherCelsius), "Temperature", ["Fahrenheit (°F)", "Celsius (°C)"],
                    s => WeatherText.UnitFor(s.WeatherCelsius, System.Globalization.RegionInfo.CurrentRegion) == TemperatureUnit.Celsius ? 1 : 0,
                    (s, i) => s.WeatherCelsius = i == 1) with { EnabledWhen = s => s.ShowWeather },
                Switch(nameof(PortaSettings.WeatherWarnings), "Weather warnings (US)", s => s.WeatherWarnings, (s, on) => s.WeatherWarnings = on,
                    "From the National Weather Service, checked when the menu opens. Don’t rely on Porta for urgent warnings.") with { EnabledWhen = s => s.ShowWeather },
            ]),
        ]),
        new("Search this PC", "\uE721", "Read on this PC only.",
        [
            new(null,
            [
                Switch(nameof(PortaSettings.ShowQuickAnswers), "Quick answers", s => s.ShowQuickAnswers, (s, on) => s.ShowQuickAnswers = on) with { Words = "math maths calculator units" },
                Switch(nameof(PortaSettings.SearchRecentFiles), "Search recent files and folders", s => s.SearchRecentFiles, (s, on) => s.SearchRecentFiles = on),
                Part(ExcludeFolders, "Excluded folders", "These folders, and everything inside them, stay out of Recent files, here and in search."),
                Switch(nameof(PortaSettings.SearchArchiveContents), "Search inside archives", s => s.SearchArchiveContents, (s, on) => s.SearchArchiveContents = on,
                    "Finds files inside archives in the folders chosen in Arca (Options › Search inside archives). Read from this PC only."),
                Switch(nameof(PortaSettings.SearchEpicLibrary), "Epic library", s => s.SearchEpicLibrary, (s, on) => s.SearchEpicLibrary = on) with { Words = "games" },
                Switch(nameof(PortaSettings.SearchBattleNetGames), "Search Battle.net games", s => s.SearchBattleNetGames, (s, on) => s.SearchBattleNetGames = on),
            ]),
        ]),
        new("Search online", "\uE774", "These use services on the internet.",
        [
            new("Web",
            [
                Switch(nameof(PortaSettings.SearchTheWeb), "Search the web", s => s.SearchTheWeb, (s, on) => s.SearchTheWeb = on,
                    "Nothing is sent until you click the Search the web row (or press Enter with nothing else to open). Then Google, or the engine you pick here, receives your search words."),
                Choice(nameof(PortaSettings.WebSearchEngine), "Web search engine", WebSearch.Engines,
                    s => Array.IndexOf(WebSearch.Engines, WebSearch.Normalize(s.WebSearchEngine)), (s, i) => s.WebSearchEngine = WebSearch.Engines[i]) with { EnabledWhen = s => s.SearchTheWeb },
            ]),
            new("Previews as you type",
            [
                Switch(nameof(PortaSettings.SearchWikipedia), "Search Wikipedia", s => s.SearchWikipedia, (s, on) => s.SearchWikipedia = on),
                Switch(nameof(PortaSettings.WikipediaPictures), "Wikipedia pictures", s => s.WikipediaPictures, (s, on) => s.WikipediaPictures = on) with { EnabledWhen = s => s.SearchWikipedia },
                Switch(nameof(PortaSettings.SearchIMDb), "IMDb movies, TV and people", s => s.SearchIMDb, (s, on) => s.SearchIMDb = on),
                Switch(nameof(PortaSettings.SearchYouTube), "YouTube video previews", s => s.SearchYouTube, (s, on) => s.SearchYouTube = on,
                    "When you pause typing, IMDb previews ask IMDb, and YouTube previews ask Bing and then YouTube. Off by default; when off, nothing is sent."),
                Switch(nameof(PortaSettings.EpicCoverImages), "Epic cover images", s => s.EpicCoverImages, (s, on) => s.EpicCoverImages = on) with { Words = "games" },
                Switch(nameof(PortaSettings.OnlineCurrencyRates), "Online currency rates", s => s.OnlineCurrencyRates, (s, on) => s.OnlineCurrencyRates = on) with { EnabledWhen = s => s.ShowQuickAnswers },
            ]),
            new("LinkedIn, Amazon and eBay",
            [
                Switch(nameof(PortaSettings.SearchLinkedIn), "Search LinkedIn", s => s.SearchLinkedIn, (s, on) => s.SearchLinkedIn = on,
                    "LinkedIn, Amazon and eBay add browser search rows. The LinkedIn row opens the area you choose: All, People, Companies, Jobs or Posts."),
                Choice(nameof(PortaSettings.LinkedInSearchArea), "LinkedIn search area", SiteSearch.LinkedInAreas,
                    s => Array.IndexOf(SiteSearch.LinkedInAreas, SiteSearch.NormalizeLinkedInArea(s.LinkedInSearchArea)), (s, i) => s.LinkedInSearchArea = SiteSearch.LinkedInAreas[i]) with { EnabledWhen = s => s.SearchLinkedIn },
                Switch(nameof(PortaSettings.SearchAmazon), "Search Amazon", s => s.SearchAmazon, (s, on) => s.SearchAmazon = on),
                Switch(nameof(PortaSettings.SearchEbay), "Search eBay", s => s.SearchEbay, (s, on) => s.SearchEbay = on,
                    "Optional: with your own free eBay developer keys (developer.ebay.com, a Production keyset), eBay listings show with photos and prices as you type. What you type is then sent to eBay when you pause."),
                new(EbayAppId, "eBay App ID (Client ID)", SettingKind.Text) { Together = EbayKeys },
                new(EbayCertId, "eBay Cert ID (Client Secret)", SettingKind.Secret) { Together = EbayKeys },
                Part(EbayKeys, "eBay keys") with { Together = EbayKeys },
            ]),
            new("Forum",
            [
                Switch(nameof(PortaSettings.SearchForum), "Forum search", s => s.SearchForum, (s, on) => s.SearchForum = on,
                    "Adds a browser search row, and lists the five newest matching posts of your forum (title, snippet, forum and date; no pictures) a second after you stop typing, at most one search every 10 seconds; its browser button opens the full results.")
                    with { ShownWhen = s => ForumSite.From(s.ForumAddress, s.ForumName) is not null },
                new(nameof(PortaSettings.ForumAddress), "Forum address", SettingKind.Text)
                {
                    Placeholder = "forum.example.com", Together = ForumButtons, Get = s => s.ForumAddress,
                    Note = "Forum search works with XenForo forums. Enter the forum's address, or one of its sections to search only that, and the name the menu should use.",
                },
                new(nameof(PortaSettings.ForumName), "Forum name", SettingKind.Text) { Placeholder = "Shown in the menu", Together = ForumButtons, Get = s => s.ForumName },
                Part(ForumButtons, "Forum") with { Together = ForumButtons },
            ]),
        ]),
        new("Opening", "\uE7E8", "How Porta starts, opens and closes.",
        [
            new("Signing in",
            [
                Switch(nameof(PortaSettings.StartAtSignIn), "Start Porta when I sign in", s => s.StartAtSignIn == true, (s, on) => s.StartAtSignIn = on) with { Words = "startup" },
                Switch(nameof(PortaSettings.StartEarly), "Start as early as possible", s => s.StartEarly, (s, on) => s.StartEarly = on,
                    "Starts Porta ahead of your other startup apps, with a Windows scheduled task. Doesn't need administrator rights.") with { EnabledWhen = s => s.StartAtSignIn == true },
            ]),
            new("Opening and closing",
            [
                Switch(nameof(PortaSettings.OpenFromStartButton), "Open Porta from the Start button", s => s.OpenFromStartButton, (s, on) => s.OpenFromStartButton = on),
                Switch(nameof(PortaSettings.CloseWhenClickedElsewhere), "Close when I click elsewhere", s => s.CloseWhenClickedElsewhere, (s, on) => s.CloseWhenClickedElsewhere = on),
                Switch(nameof(PortaSettings.SearchExplorerContextMenu), "Search with Porta in File Explorer", s => s.SearchExplorerContextMenu, (s, on) => s.SearchExplorerContextMenu = on,
                    "Right-clicking a file or folder finds it in Porta. Its path stays on this PC and goes to no online search."),
            ]),
        ]),
        new("About", "\uE946", "Version and updates.",
        [
            new(null, [Part(Version, "Version") with { Words = "what's new" }, Part(Updates, "Updates") with { Words = "integra" }]),
        ]),
    ];

    public static IEnumerable<Setting> All => Sections.SelectMany(s => s.Groups).SelectMany(g => g.Settings);

    /// <summary>The settings matching every word typed, by name, explanation, choices, group or section, with their section.</summary>
    public static List<(SettingsSection Section, List<Setting> Settings)> Find(string query, PortaSettings settings)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<(SettingsSection, List<Setting>)>();
        if (words.Length == 0) return found;
        foreach (var section in Sections)
        {
            var hits = section.Groups.SelectMany(g => g.Settings.Where(s => Matches(section, g, s))).ToList();
            var together = hits.Select(s => s.Together).OfType<string>().ToHashSet();
            hits = section.Groups.SelectMany(g => g.Settings).Where(s => hits.Contains(s) || (s.Together is { } t && together.Contains(t))).ToList();
            if (hits.Count > 0) found.Add((section, hits));
        }
        return found;

        bool Matches(SettingsSection section, SettingsGroup group, Setting s)
        {
            if (s.Key == Sample || s.ShownWhen?.Invoke(settings) == false) return false;
            var text = string.Join(' ', [section.Name, group.Title ?? "", s.Title, s.Note ?? "", s.Words, .. s.Choices]);
            return words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        }
    }

    /// <summary>What "Reset appearance" sets back to how Porta comes: every setting on the Appearance page, and nothing else.</summary>
    public static readonly string[] ResetKeys =
        [.. Sections.Single(s => s.Name == "Appearance").Groups.SelectMany(g => g.Settings).Where(s => s.Set is not null).Select(s => s.Key)];

    /// <summary>Resets <see cref="ResetKeys"/> and returns those that changed.</summary>
    public static List<string> Reset(PortaSettings settings)
    {
        var fresh = new PortaSettings();
        var changed = new List<string>();
        foreach (var key in ResetKeys)
        {
            var property = typeof(PortaSettings).GetProperty(key)!;
            if (Equals(property.GetValue(settings), property.GetValue(fresh))) continue;
            property.SetValue(settings, property.GetValue(fresh));
            changed.Add(key);
        }
        return changed;
    }

    private static Setting Switch(string key, string title, Func<PortaSettings, bool> get, Action<PortaSettings, bool> set, string? note = null) =>
        new(key, title, SettingKind.Switch) { Get = s => get(s), Set = (s, v) => set(s, (bool)v), Note = note };

    private static Setting Choice(string key, string title, string[] choices, Func<PortaSettings, int> get, Action<PortaSettings, int> set) =>
        new(key, title, SettingKind.Choice) { Choices = choices, Get = s => get(s), Set = (s, v) => set(s, (int)v) };

    private static Setting Part(string key, string title, string? note = null) => new(key, title, SettingKind.Part) { Note = note };
}
