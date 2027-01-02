using System.Text.Json.Serialization;

namespace Porta.Models;

/// <summary>Everything Porta saves. Stored as JSON in %LocalAppData%\Porta\settings.json.</summary>
public sealed class PortaSettings
{
    /// <summary>Settings layout version. 2: the menu got its new look (Recent, clock card and lock button became switches, glass default changed). 3: glass opacity sets how much the tint covers. 4: a more see-through opacity range. 5: Glass strength folded into opacity.</summary>
    public int Version { get; set; } = 6;
    public bool FirstRunDone { get; set; }

    // General
    public bool OpenWithWinKey { get; set; } = true;

    /// <summary>
    /// Start Porta when this user signs in to Windows (an entry in HKCU\...\Run). Null until answered: a new copy asks
    /// once in the menu; settings saved by an older Porta are switched on, with a one-time notice.
    /// </summary>
    public bool? StartAtSignIn { get; set; }

    /// <summary>"Start as early as possible": while StartAtSignIn is on, a sign-in task starts Porta ahead of the Run entries.</summary>
    public bool StartEarly { get; set; }

    /// <summary>The menu's "Porta is turned off in Windows startup" line was dismissed for good.</summary>
    public bool StartupOffLineDismissed { get; set; }

    /// <summary>A click on the taskbar's Start button opens Porta instead of Windows' Start menu. When off, Porta doesn't watch the mouse at all.</summary>
    public bool OpenFromStartButton { get; set; } = true;

    /// <summary>Register per-user File Explorer context-menu commands for searching selected files and folders with Porta.</summary>
    public bool SearchExplorerContextMenu { get; set; } = true;
    /// <summary>The Recent section under the pinned apps. Off by default; there was no switch for it before, so older files are switched off when they are read (see SettingsStore.Migrate).</summary>
    public bool ShowRecent { get; set; } = false;

    /// <summary>The "Recent apps" row under the pinned apps. While it's off, nothing is read for it.</summary>
    public bool ShowRecentApps { get; set; } = true;

    /// <summary>Real previews (photos, video frames, documents) in Recent and recent files in search, like File Explorer. When off, no file is read for them.</summary>
    public bool ShowRecentPreviews { get; set; } = true;

    /// <summary>Recent pictures and videos as a grid of tiles above the list. Only with previews on, so nobody who has them off gets them.</summary>
    public bool RecentPictureGrid { get; set; } = true;

    /// <summary>The user's name in the right-hand list opens their folder.</summary>
    public bool ShowUserFolderLink { get; set; } = true;

    /// <summary>Coloured icons in the right-hand list ("Colored icons"); plain outlines when off, and in Windows' high contrast mode.</summary>
    public bool ColoredIcons { get; set; } = true;

    /// <summary>Control Panel in the right-hand list.</summary>
    public bool ShowControlPanel { get; set; } = true;

    /// <summary>The status line under Windows Update in the right-hand list (Up to date, Updates available, ...).</summary>
    public bool ShowWindowsUpdateStatus { get; set; } = true;

    /// <summary>
    /// The weather row under Windows Update. On by default (settings from before version 6 are switched on too); while
    /// it's off, Porta never asks for the location and sends nothing to Open-Meteo.
    /// </summary>
    public bool ShowWeather { get; set; } = true;

    /// <summary>
    /// Weather warnings on the weather row, for places in the US. On by default; while it (or the weather) is off,
    /// Porta sends nothing to the National Weather Service.
    /// </summary>
    public bool WeatherWarnings { get; set; } = true;

    /// <summary>The ZIP code or city for the weather when Windows' location is off or refused.</summary>
    public string? WeatherPlace { get; set; }

    /// <summary>Celsius (true) or Fahrenheit (false); null follows the region (Fahrenheit in the US).</summary>
    public bool? WeatherCelsius { get; set; }

    /// <summary>The clock and date card at the bottom of the right-hand panel.</summary>
    public bool ShowClockCard { get; set; } = false;

    /// <summary>A lock button beside the power button. Lock is always in the power menu.</summary>
    public bool ShowLockButton { get; set; } = false;

    /// <summary>A sleep button beside the power button, on unless turned off. Sleep is always in the power menu too.</summary>
    public bool ShowSleepButton { get; set; } = true;

    /// <summary>
    /// While Windows has updates waiting, the power menu (and search) offer "Update and restart" and "Update and shut down"
    /// above plain Restart and Shut down, and the power button gets an orange dot. When off, the menu looks as before.
    /// </summary>
    public bool ShowUpdateOptions { get; set; } = true;

    /// <summary>Hide the menu when focus moves to something else (another app, the desktop, the taskbar). When off, only Esc or the Win key closes it.</summary>
    public bool CloseWhenClickedElsewhere { get; set; } = true;

    /// <summary>Apps hidden from All apps (by app id). They still appear in search.</summary>
    public List<string> HiddenApps { get; set; } = [];

    // Search
    /// <summary>Show Steam store results for games that aren't installed (asks Steam online).</summary>
    public bool SearchSteamStore { get; set; } = true;

    /// <summary>Show GOG store results for games that aren't installed, when GOG Galaxy is (asks GOG online).</summary>
    public bool SearchGogStore { get; set; } = true;

    /// <summary>Show Wikipedia articles for what's typed (asks Wikipedia online). When off, nothing is sent.</summary>
    public bool SearchWikipedia { get; set; } = true;

    /// <summary>Show IMDb title and people previews, asked of IMDb's suggestion list. Off by default; when off, nothing is sent.</summary>
    public bool SearchIMDb { get; set; } = false;

    /// <summary>Offer a "Search Amazon" row. Nothing is sent until the row is opened in the browser.</summary>
    public bool SearchAmazon { get; set; } = false;

    /// <summary>
    /// Offer a "Search eBay" row, which sends nothing until opened. With eBay keys saved (EbaySearch), listings with
    /// photos and prices also show as you type, which sends what's typed to eBay.
    /// </summary>
    public bool SearchEbay { get; set; } = false;

    /// <summary>Show YouTube video previews, found by sending what's typed to Bing. Off by default; when off, nothing is sent.</summary>
    public bool SearchYouTube { get; set; } = false;

    /// <summary>Show games from the Epic launcher's local catalog cache (read on this PC only, never online).</summary>
    public bool SearchEpicLibrary { get; set; } = true;

    /// <summary>Download Epic cover pictures for the Epic results being shown. When off, nothing is downloaded.</summary>
    public bool EpicCoverImages { get; set; } = true;
    /// <summary>Show article pictures on Wikipedia rows (downloaded from upload.wikimedia.org). Only matters while Search Wikipedia is on.</summary>
    public bool WikipediaPictures { get; set; } = true;

    /// <summary>Show Battle.net games from Porta's own list in search (installed ones play, the rest open their page). Nothing goes online.</summary>
    public bool SearchBattleNetGames { get; set; } = true;

    /// <summary>
    /// Search recent files and folders by name (read from the Windows Recent folder and Quick access on this PC, never
    /// online). Off until switched on.
    /// </summary>
    public bool SearchRecentFiles { get; set; } = false;

    /// <summary>Search file names and paths inside archives indexed by Arca (local SQLite catalog only).</summary>
    public bool SearchArchiveContents { get; set; } = false;

    /// <summary>Folders hidden from recent files and folders search, together with everything inside them.</summary>
    public List<string> ExcludedFolders { get; set; } = [];

    /// <summary>A calculation or conversion typed in search gets one answer row at the top (maths and units are fully local).</summary>
    public bool ShowQuickAnswers { get; set; } = true;

    /// <summary>Let currency conversions fetch exchange rates (Frankfurter, European Central Bank). Off until switched on.</summary>
    public bool OnlineCurrencyRates { get; set; } = false;

    /// <summary>A "Search the web" row at the bottom of search results. Nothing is sent until it is clicked.</summary>
    public bool SearchTheWeb { get; set; } = true;

    /// <summary>Offer a "Search LinkedIn" row. Nothing is sent until the row is opened in the browser.</summary>
    public bool SearchLinkedIn { get; set; } = false;
    /// <summary>Which LinkedIn page the LinkedIn row opens: All, People, Companies, Jobs or Posts.</summary>
    public string LinkedInSearchArea { get; set; } = "All";

    /// <summary>
    /// Forum search: a browser row and, as you type, the newest matching posts of the XenForo forum at
    /// <see cref="ForumAddress"/>. Off by default, and its switch is hidden until an address is set.
    /// </summary>
    public bool SearchForum { get; set; } = false;
    /// <summary>The forum, or one of its sections, that forum search uses (ForumSite). Empty by default: Porta names no forum.</summary>
    public string ForumAddress { get; set; } = "";
    /// <summary>What the menu calls the forum ("Search … for"); empty means the forum's address.</summary>
    public string ForumName { get; set; } = "";

    /// <summary>
    /// Which search engine that row opens in the browser: Google, DuckDuckGo or Bing. Null until the user picks one,
    /// which means Google; a saved pick is always kept.
    /// </summary>
    public string? WebSearchEngine { get; set; }

    // Appearance (used from milestone 2)
    public string Theme { get; set; } = "System";
    /// <summary>"Windows" for Windows' accent color; null for Porta blue.</summary>
    public string? AccentColor { get; set; }

    /// <summary>
    /// Only read from settings saved before version 5, when a Glass strength slider scaled the opacity; migration folds
    /// it into GlassOpacity and clears it, so it is no longer written. Missing means that version's default, 42.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? GlassStrength { get; set; }
    public const int DefaultGlassOpacity = 45; // about 25% of the wallpaper covered: frosted, wallpaper showing, text readable
    public const string DefaultGlassTint = "Midnight";
    /// <summary>Named acrylic tint preset: Midnight, Slate, Plum, Warm, Frost or Wallpaper (neutral: the wallpaper's colours show).</summary>
    public string GlassTint { get; set; } = DefaultGlassTint;
    /// <summary>How much the tint covers the wallpaper: 0 clearest, 100 nearly solid.</summary>
    public int GlassOpacity { get; set; } = DefaultGlassOpacity;
    /// <summary>"Blur behind menu": on is Windows' frosted glass; off is a flat see-through tint, wallpaper sharp behind it.</summary>
    public bool GlassBlur { get; set; } = true;
    /// <summary>
    /// "Keep text readable on bright backgrounds": as the menu opens, the colours behind it are read (in memory only) and
    /// the glass is made just thick enough for its text to keep 4.5:1 contrast (Readability). On by default.
    /// </summary>
    public bool KeepTextReadable { get; set; } = true;

    /// <summary>Where the settings window was last; null until it has been opened.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WindowPlace? SettingsWindow { get; set; }

    // Start button (used from milestone 2)
    public bool ReplaceStartButton { get; set; } = true;
    public string StartIcon { get; set; } = "Keyhole";
    public string StartIconSize { get; set; } = "Medium";
    public string? CustomStartIconPath { get; set; }

    // Profiles: each has its own pinned apps and folders
    public string ActiveProfile { get; set; } = "Personal";
    public List<Profile> Profiles { get; set; } = [new Profile { Name = "Personal" }];
}

public sealed class Profile
{
    public string Name { get; set; } = "";
    public List<PinItem> Pins { get; set; } = [];
}

/// <summary>A pinned app, a folder of pinned apps, or a group heading (see <see cref="PinLayout"/>).</summary>
public sealed class PinItem
{
    public string Kind { get; set; } = "App";      // "App", "Folder" or "Group"
    public string? AppId { get; set; }              // for apps
    public string? Name { get; set; }               // for folders and groups
    public List<PinItem>? Children { get; set; }    // for folders
}
