using Microsoft.UI.Xaml;
using Porta.Models;
using Porta.Services;
using Porta.Services.Games;

namespace Porta;

/// <summary>The menu's side of the settings window: opening it, and doing at once what a changed setting asks for.</summary>
public sealed partial class MenuWindow
{
    private SettingsWindow? _settings; // only while it's open

    /// <summary>Why the early start couldn't be set up, for the line under its switch; null when all is well.</summary>
    internal string? StartEarlyProblem { get; private set; }

    /// <summary>Dark or light, as the menu is now.</summary>
    internal ElementTheme Theme => Root.RequestedTheme;

    private void PortaSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    /// <param name="key">A setting to go to; without one the window opens at its first section, or stays where it is.</param>
    private void OpenSettings(string? key = null)
    {
        HideMenu("Porta settings");
        if (_settings is null)
        {
            _settings = new SettingsWindow(this);
            _settings.Closed += (_, _) => _settings = null;
        }
        _settings.Open(key);
    }

    /// <summary>The tint, opacity and kind of glass from the settings. The screen isn't read again: that happens as the menu opens.</summary>
    private void ApplyGlassSettings()
    {
        var s = App.Settings.Current;
        _backdrop.Tint = _clearBackdrop.Tint = s.GlassTint;
        _backdrop.TintOpacity = _clearBackdrop.TintOpacity = s.GlassOpacity;
        Microsoft.UI.Xaml.Media.SystemBackdrop glass = s.GlassBlur ? _backdrop : _clearBackdrop;
        if (SystemBackdrop != glass) SystemBackdrop = glass;
        ApplyReadableGlass(); // the two kinds of glass cover differently at the same opacity
        ApplyWindowsUpdateRow(); // the badge's ring is the glass's colour
    }

    /// <summary>Called when a setting has been changed and saved. Switching something off also stops and forgets what it was doing.</summary>
    internal void SettingChanged(string key)
    {
        var s = App.Settings.Current;
        var typed = SearchBox.Text.Trim();
        if (!SearchText.MayGoOnline(typed)) typed = ""; // it is only used for the online searches below
        switch (key)
        {
            // Appearance
            case nameof(PortaSettings.Theme): FollowWindowsTheme(); break;
            case nameof(PortaSettings.AccentColor): ApplyAccent(); break;
            case nameof(PortaSettings.GlassTint):
            case nameof(PortaSettings.GlassOpacity):
            case nameof(PortaSettings.GlassBlur): ApplyGlassSettings(); break;
            case nameof(PortaSettings.KeepTextReadable):
                // On: from the next opening, because the screen can only be read while the menu is hidden.
                if (!s.KeepTextReadable) { _behind = null; _behindUnread = false; }
                ApplyReadableGlass();
                break;
            case nameof(PortaSettings.ColoredIcons): ApplyPanelIcons(); break;

            // Menu
            case nameof(PortaSettings.ShowRecentApps): RefreshRecentApps(); break;
            case nameof(PortaSettings.ShowRecent): ApplyLayoutSettings(); UpdatePinnedAndRecentSplit(); break;
            case nameof(PortaSettings.RecentPictureGrid): RefreshRecent(); RefreshPathRows(); break; // also switches previews on or off
            case nameof(PortaSettings.ShowUserFolderLink):
            case nameof(PortaSettings.ShowControlPanel):
            case nameof(PortaSettings.ShowClockCard):
            case nameof(PortaSettings.ShowLockButton):
            case nameof(PortaSettings.ShowSleepButton): ApplyLayoutSettings(); break;
            case nameof(PortaSettings.ShowUpdateOptions):
                ApplyLayoutSettings();
                if (s.ShowUpdateOptions) _ = RefreshUpdateOptionsAsync();
                break;
            case nameof(PortaSettings.ShowWindowsUpdateStatus):
                FitRail();
                ApplyWindowsUpdateRow();
                _ = RefreshWindowsUpdateRowAsync();
                break;
            case nameof(PortaSettings.ShowWeather):
                FitRail();
                ApplyWeatherRow();
                _ = RefreshWeatherRowAsync();
                break;
            case nameof(PortaSettings.WeatherPlace): // a new place or unit reads again straight away
            case nameof(PortaSettings.WeatherCelsius): _ = RefreshWeatherRowAsync(); break;
            case nameof(PortaSettings.WeatherWarnings):
                ApplyWeatherRow();
                _ = RefreshWeatherWarningsAsync();
                break;

            // Search this PC
            case nameof(PortaSettings.ShowQuickAnswers):
            case nameof(PortaSettings.OnlineCurrencyRates):
                if (!s.ShowQuickAnswers || !s.OnlineCurrencyRates) { _currencySearch?.Cancel(); CurrencyRates.Clear(); } // no more requests; rates forgotten
                RefreshQuickRows();
                break;
            case nameof(PortaSettings.SearchRecentFiles):
                if (s.SearchRecentFiles) RecentItems.Enable(); else StopRecentFiles();
                RefreshQuickRows(); // also re-lays out the "nothing matches" message
                break;
            case SettingsList.ExcludeFolders: RefreshRecent(); RefreshPathRows(); break;
            case nameof(PortaSettings.SearchArchiveContents): RefreshArchiveRows(); break;
            case nameof(PortaSettings.SearchEpicLibrary): break; // read by the next search
            case nameof(PortaSettings.SearchBattleNetGames):
                if (!s.SearchBattleNetGames) { _battleNet.Clear(); BattleNetSection.Visibility = Visibility.Collapsed; }
                break;

            // Search online
            case nameof(PortaSettings.SearchTheWeb):
            case nameof(PortaSettings.WebSearchEngine):
            case nameof(PortaSettings.SearchLinkedIn):
            case nameof(PortaSettings.LinkedInSearchArea):
            case nameof(PortaSettings.SearchAmazon): RefreshQuickRows(); break;
            case nameof(PortaSettings.SearchEbay):
                RefreshQuickRows();
                if (!s.SearchEbay) StopEbayListings();
                else if (typed.Length >= 3 && EbaySearch.HasKeys) _ = AddEbayListingsAsync(typed);
                break;
            case SettingsList.EbayKeys: StopEbayListings(); break; // the keys were removed
            case nameof(PortaSettings.SearchWikipedia):
                if (s.SearchWikipedia) { _ = LoadBattleNetPicturesAsync(); break; }
                _wikiSearch?.Cancel(); // stop anything in flight; nothing more is sent
                _wiki.Clear();
                WikiSection.Visibility = Visibility.Collapsed;
                _battleNetPictures?.Cancel(); // Battle.net rows take their pictures from Wikipedia too
                BattleNetCatalog.ForgetPictures();
                break;
            case nameof(PortaSettings.WikipediaPictures):
                if (!s.WikipediaPictures) DropWikiPictures(); // no more picture requests; saved pictures deleted
                else _ = LoadBattleNetPicturesAsync();
                break;
            case nameof(PortaSettings.SearchIMDb):
                if (!s.SearchIMDb) { _movieSearch?.Cancel(); _movies.Clear(); MoviesSection.Visibility = Visibility.Collapsed; }
                else if (typed.Length >= 3) _ = AddMediaResultsAsync(typed, MediaSearchProvider.Imdb);
                break;
            case nameof(PortaSettings.SearchYouTube):
                if (!s.SearchYouTube) { _youtubeSearch?.Cancel(); _youtube.Clear(); YouTubeSection.Visibility = Visibility.Collapsed; }
                else if (typed.Length >= 3) _ = AddMediaResultsAsync(typed, MediaSearchProvider.YouTube);
                break;
            case nameof(PortaSettings.EpicCoverImages):
                if (!s.EpicCoverImages) EpicCoverCache.ForgetCovers(App.Games.Games.Concat(EpicCatalogCache.Games));
                break;
            case nameof(PortaSettings.SearchForum):
                if (!s.SearchForum) StopForumSearch();
                else if (typed.Length >= 3) _ = AddForumResultsAsync(typed);
                RefreshQuickRows();
                break;
            case SettingsList.ForumButtons: // another forum, or none
                StopForumSearch();
                ShowForumLabels();
                RefreshQuickRows();
                break;

            // Opening
            case nameof(PortaSettings.StartAtSignIn): SetStartAtSignIn(s.StartAtSignIn == true); break;
            case nameof(PortaSettings.StartEarly): _ = SyncStartEarlyAsync(); break;
            case nameof(PortaSettings.OpenFromStartButton): App.ApplyStartButtonSetting(); break;
            case nameof(PortaSettings.CloseWhenClickedElsewhere): UpdateOutsideClickWatch(); break;
            case nameof(PortaSettings.SearchExplorerContextMenu): App.ApplyExplorerContextMenuSetting(); break;
            default: throw new ArgumentOutOfRangeException(nameof(key), key, "a setting the menu doesn't know");
        }
    }

    private void StopEbayListings()
    {
        _ebayListings?.Cancel();
        _ebay.Clear();
        EbaySection.Visibility = Visibility.Collapsed;
    }
}
