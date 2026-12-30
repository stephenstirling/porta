using System.Collections.ObjectModel;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Porta.Interop;
using Porta.Models;
using Porta.Services;
using Porta.Services.Games;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;
using Launcher = Porta.Services.Launcher;

namespace Porta;

/// <summary>The Start menu itself. Created once at startup and shown or hidden, never closed.</summary>
public sealed partial class MenuWindow : Window
{
    private const int MenuWidth = MenuLayout.MenuWidth;   // device-independent pixels
    private const int MenuHeight = MenuLayout.MenuHeight;
    private const int RightPaneWidth = MenuLayout.RightPaneWidth;
    private const int GapAboveTaskbar = MenuLayout.GapAboveTaskbar;

    private readonly IntPtr _hwnd;
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new(); // kept, so its change event keeps firing
    private readonly PanelBackdrop _backdrop;
    private readonly ClearBackdrop _clearBackdrop;
    private readonly ObservableCollection<RecentItem> _recent = [];
    private readonly ObservableCollection<AppEntry> _results = [];
    private readonly ObservableCollection<GameEntry> _games = [];
    private readonly ObservableCollection<GameEntry> _store = []; // Steam and GOG store results, shown below installed items
    private readonly ObservableCollection<SystemEntry> _system = []; // Windows tools, Settings pages, power actions
    private ContentDialog? _confirmDialog;
    private CancellationTokenSource? _storeSearch;
    private readonly ObservableCollection<GameEntry> _battleNet = []; // Battle.net games from Porta's list, between the Steam store rows and Wikipedia
    private readonly ObservableCollection<WikiEntry> _wiki = []; // Wikipedia articles, below the store results
    private CancellationTokenSource? _wikiSearch;
    private readonly ObservableCollection<ForumPost> _forum = [];
    private CancellationTokenSource? _forumSearch;

    /// <summary>The forum forum search uses, while it is switched on and its address is usable; otherwise null.</summary>
    private static ForumSite? Forum => App.Settings.Current.SearchForum
        ? ForumSite.From(App.Settings.Current.ForumAddress, App.Settings.Current.ForumName)
        : null;
    private readonly ObservableCollection<MediaEntry> _movies = [];
    private readonly ObservableCollection<MediaEntry> _youtube = [];
    private readonly ObservableCollection<MediaEntry> _ebay = [];
    private CancellationTokenSource? _ebayListings;
    private CancellationTokenSource? _movieSearch;
    private CancellationTokenSource? _youtubeSearch;
    private readonly ObservableCollection<QuickRow> _quick = []; // the calculation/conversion answer, on top
    private readonly ObservableCollection<QuickRow> _web = []; // "Search the web", at the bottom
    private CancellationTokenSource? _currencySearch;
    private CancellationTokenSource? _battleNetPictures;
    private List<GameEntry> _battleNetLoading = []; // rows showing the transparent "picture loading" placeholder
    private bool _loadingQuickSettings; // filling the pop-up from saved settings must not count as the user picking
    private readonly ObservableCollection<PathEntry> _paths = []; // recent files and folders, below apps, games and tools
    private readonly ObservableCollection<ArchiveEntry> _archives = [];
    private CancellationTokenSource? _archiveSearch;
    private ContentDialog? _excludeDialog;
    private DateTime _pictureStamp;
    private bool _dragging; // a pinned app is being dragged to a new place
    private long _shownAt; // Environment.TickCount64 when the menu last opened
    private Rgb[]? _behind; // the colours behind the menu when it last opened, in memory only (Keep text readable)
    private bool _behindUnread; // ... and the screen couldn't be read then, so the readability floor applies
    private int _readabilityLogs; // the first few openings log how long reading the screen took
    private long _closedByFocusAt; // ... and when focus loss last closed it (0 = never)
    private uint? _closedByClick; // the time of the click elsewhere that last closed it
    private readonly MouseHook _outsideClicks = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _focusTimer;
    private const int FocusGraceMs = 150; // focus loss this soon after opening is the menu still being activated
    private const int FocusCheckMs = 100; // wait this long after focus loss, in case it comes straight back

    public MenuWindow()
    {
        InitializeComponent();
#if DEBUG
        AddSampleWarningPicker(); // test builds only
#endif
        _hwnd = WindowNative.GetWindowHandle(this);

        _backdrop = new PanelBackdrop { Tint = App.Settings.Current.GlassTint, TintOpacity = App.Settings.Current.GlassOpacity };
        _clearBackdrop = new ClearBackdrop { Tint = App.Settings.Current.GlassTint, TintOpacity = App.Settings.Current.GlassOpacity };
        _clearBackdrop.Failed += () => { SystemBackdrop = _backdrop; GlassBlurToggle.IsOn = true; };
        SystemBackdrop = App.Settings.Current.GlassBlur ? _backdrop : _clearBackdrop;
        ExtendsContentIntoTitleBar = true;

        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false; // keep it out of Alt+Tab and the taskbar

        // Windows draws the frame: smooth rounded corners, its thin border and its shadow.
        int frame = Native.UseWindowsFrame(_hwnd);
        if (frame != 0) Log.Write($"Windows didn't take the rounded frame (error 0x{frame:X8}); the menu shows square corners");
        ApplyBorderColour();
        Root.ActualThemeChanged += (_, _) => ApplyBorderColour();
        Root.ActualThemeChanged += (_, _) => ApplyReadableGlass(); // the text and tint colours change with the theme
        Root.ActualThemeChanged += (_, _) => { ApplyWindowsUpdateRow(); ApplyWeatherRow(); ApplyUpdateOptions(); }; // icon colours
        // Dark or light follows Windows as it changes, with no restart. The glass and border redo their colours on
        // ActualThemeChanged, keeping the chosen tint and opacity.
        FollowWindowsTheme();
        _uiSettings.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(FollowWindowsTheme);
        // A plain tool window, so title-bar add-ons (e.g. DisplayFusion's buttons) don't draw over the menu.
        Native.MakeToolWindow(_hwnd);

        AppWindow.Closing += (_, e) => { e.Cancel = true; HideMenu("Alt+F4"); }; // Alt+F4 hides instead of quitting
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) OnFocusLost();
        };
        _focusTimer = DispatcherQueue.CreateTimer();
        _focusTimer.Interval = TimeSpan.FromMilliseconds(FocusCheckMs);
        _focusTimer.IsRepeating = false;
        _focusTimer.Tick += (_, _) => CheckFocus();
        _outsideClicks.ClickedElsewhere += time => DispatcherQueue.TryEnqueue(() => OnClickedElsewhere(time));

        PinnedSections.ItemsSource = _sections;
        FolderTiles.ItemsSource = _folderTiles;
        RecentList.ItemsSource = _recent;
        ResultsList.ItemsSource = _results;
        GamesList.ItemsSource = _games;
        StoreList.ItemsSource = _store;
        SystemList.ItemsSource = _system;
        WikiList.ItemsSource = _wiki;
        ForumList.ItemsSource = _forum;
        MoviesList.ItemsSource = _movies;
        YouTubeList.ItemsSource = _youtube;
        EbayList.ItemsSource = _ebay;
        ShowEbayKeyStatus();
        BattleNetList.ItemsSource = _battleNet;
        CloseElsewhereToggle.IsOn = App.Settings.Current.CloseWhenClickedElsewhere;
        StartButtonToggle.IsOn = App.Settings.Current.OpenFromStartButton;
        ExplorerContextMenuToggle.IsOn = App.Settings.Current.SearchExplorerContextMenu;
        SyncLayoutSwitches();
        BattleNetGamesToggle.IsOn = App.Settings.Current.SearchBattleNetGames;
        PathsList.ItemsSource = _paths;
        ArchiveList.ItemsSource = _archives;
        SearchArchivesToggle.IsOn = App.Settings.Current.SearchArchiveContents;
        RecentFilesToggle.IsOn = App.Settings.Current.SearchRecentFiles;
        ExcludeFoldersButton.IsEnabled = RecentFilesToggle.IsOn;
        if (App.Settings.Current.SearchRecentFiles) RecentItems.Enable();
        RecentItems.Loaded += () => DispatcherQueue.TryEnqueue(RefreshPathRows); // the list was rebuilt: show new matches
        QuickList.ItemsSource = _quick;
        WebList.ItemsSource = _web;
        LoadQuickSettings();
        WikipediaToggle.IsOn = App.Settings.Current.SearchWikipedia;
        IMDbToggle.IsOn = App.Settings.Current.SearchIMDb;
        AmazonToggle.IsOn = App.Settings.Current.SearchAmazon;
        EbayToggle.IsOn = App.Settings.Current.SearchEbay;
        YouTubeToggle.IsOn = App.Settings.Current.SearchYouTube;
        EpicLibraryToggle.IsOn = App.Settings.Current.SearchEpicLibrary;
        EpicCoversToggle.IsOn = App.Settings.Current.EpicCoverImages;
        WikipediaPicturesToggle.IsOn = App.Settings.Current.WikipediaPictures;
        WikipediaPicturesToggle.IsEnabled = WikipediaToggle.IsOn; // pictures only matter while Wikipedia search is on

        var name = Native.GetDisplayName();
        SetUserName(name);
        _ = LoadAccountAsync();

        App.Catalog.Loaded += OnCatalogLoaded;
        App.Settings.Restored += () => DispatcherQueue.TryEnqueue(() =>
        {
            RebuildPinned();
            if (App.Catalog.IsLoaded) RebuildAllApps();
            GlassOpacitySlider.Value = App.Settings.Current.GlassOpacity; // also updates the glass
            GlassTintPicker.SelectedIndex = TintIndex(App.Settings.Current.GlassTint);
            GlassBlurToggle.IsOn = App.Settings.Current.GlassBlur;
            KeepReadableToggle.IsOn = App.Settings.Current.KeepTextReadable;
            CloseElsewhereToggle.IsOn = App.Settings.Current.CloseWhenClickedElsewhere;
            UpdateOutsideClickWatch();
            StartButtonToggle.IsOn = App.Settings.Current.OpenFromStartButton;
            ExplorerContextMenuToggle.IsOn = App.Settings.Current.SearchExplorerContextMenu;
            SyncLayoutSwitches();
            WikipediaToggle.IsOn = App.Settings.Current.SearchWikipedia;
            IMDbToggle.IsOn = App.Settings.Current.SearchIMDb;
            AmazonToggle.IsOn = App.Settings.Current.SearchAmazon;
            EbayToggle.IsOn = App.Settings.Current.SearchEbay;
            YouTubeToggle.IsOn = App.Settings.Current.SearchYouTube;
            EpicLibraryToggle.IsOn = App.Settings.Current.SearchEpicLibrary;
            EpicCoversToggle.IsOn = App.Settings.Current.EpicCoverImages;
            RecentFilesToggle.IsOn = App.Settings.Current.SearchRecentFiles;
            ExcludeFoldersButton.IsEnabled = RecentFilesToggle.IsOn;
            if (RecentFilesToggle.IsOn) RecentItems.Enable(); else StopRecentFiles();
            RefreshPathRows(); // exclusions may have changed
            BattleNetGamesToggle.IsOn = App.Settings.Current.SearchBattleNetGames;
            if (!BattleNetGamesToggle.IsOn) { _battleNet.Clear(); BattleNetSection.Visibility = Visibility.Collapsed; }
            if (!EpicCoversToggle.IsOn) EpicCoverCache.ForgetCovers(App.Games.Games.Concat(EpicCatalogCache.Games));
            WikipediaPicturesToggle.IsOn = App.Settings.Current.WikipediaPictures;
            WikipediaPicturesToggle.IsEnabled = WikipediaToggle.IsOn;
            if (!App.Settings.Current.WikipediaPictures) DropWikiPictures();
            else if (!App.Settings.Current.SearchWikipedia) { _battleNetPictures?.Cancel(); BattleNetCatalog.ForgetPictures(); }
            LoadQuickSettings();
            RefreshArchiveRows();
        });
        try
        {
            GlassOpacitySlider.Value = App.Settings.Current.GlassOpacity;
            GlassTintPicker.SelectedIndex = TintIndex(App.Settings.Current.GlassTint);
            GlassBlurToggle.IsOn = App.Settings.Current.GlassBlur;
        }
#pragma warning disable CA1031 // a glass setting that won't apply leaves the default look, not a closed Porta
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Write("couldn't apply the saved glass settings: " + ex);
        }
    }

    /// <summary>Window handle, for file pickers opened from the tray menu.</summary>
    public IntPtr Hwnd => _hwnd;

    // ---------- Showing and hiding ----------

    /// <summary>
    /// Whether the menu is really on the screen, asked of Windows each time. A remembered "open" could be wrong after
    /// something else hid the window, and the next click would then only hide an invisible menu. Any thread.
    /// </summary>
    public bool IsOpen => Native.IsOnScreen(_hwnd);

    /// <summary>The user closed the menu, or started something from it; not raised when it only lost focus.</summary>
    public event Action? ClosedOnPurpose;

    public void Toggle(bool fromMouse = false)
    {
        if (IsOpen) HideMenu(fromMouse ? "tray icon clicked" : "Win key");
        else if (fromMouse && Environment.TickCount64 - _closedByFocusAt < 400) Log.Write("tray icon clicked: that click just closed the menu");
        else ShowMenu();
    }

    /// <summary>A click on the taskbar's Start button. True when it opens the menu.</summary>
    public bool ToggleFromStart(uint clickTime, bool touch)
    {
        if (IsOpen)
        {
            HideMenu("Start clicked");
            return false;
        }
        if (StartClickGuard.ClosedTheMenu(clickTime, touch, _closedByClick, Environment.TickCount64 - _closedByFocusAt))
        {
            Log.Write("Start clicked: that click just closed the menu");
            return false;
        }
        ShowMenu();
        return true;
    }

    public void ShowMenu(string? initialQuery = null)
    {
        // Icons are made for the scale of the screen the menu opens on; on another scale they're made again.
        Native.GetCursorPos(out var pointer);
        App.Icons.SetScale(Native.ScaleAtPoint(pointer));
        ResetView();
        if (!string.IsNullOrWhiteSpace(initialQuery)) SearchBox.Text = initialQuery.Trim();
        RefreshRecent();
        RefreshPictureIfChanged();
        if (App.Catalog.IsLoaded) App.Games.RefreshIfStale(App.Catalog.Apps);
        if (App.Settings.Current.SearchEpicLibrary) EpicCatalogCache.RefreshIfChanged(); // background, only if the file changed
        _ = RefreshUpdateOptionsAsync(); // background, at most once a minute
        // Windows Update row: after the menu is up, in the background, at most every 30 minutes.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = RefreshWindowsUpdateRowAsync());
        // Weather row: the same, at most every 30 minutes, showing the last weather meanwhile.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = RefreshWeatherRowAsync());
        ShowStartupQuestion();
        UpdateStartupNote();
        ClockText.Text = DateTime.Now.ToString("t");
        DateText.Text = DateTime.Now.ToString("dddd\nMMMM d");

        Native.MakeToolWindow(_hwnd); // again before placing: WinUI can restore its frame styles
        ApplyBorderColour(); // again on each opening, in case Windows' accent settings changed while it was hidden
        PlaceAboveTaskbar();
        ReadBehindMenu(); // while the menu is still hidden, on whichever screen it now opens
        if (Native.IsWindowVisible(_hwnd) && !IsOpen) AppWindow.Hide(); // still shown on another virtual desktop: hiding it first brings it to this one
        _shownAt = Environment.TickCount64;
        _dragging = false;
        AppWindow.Show(true);
        Native.ForceForeground(_hwnd);
        _backdrop.OnShown();
        PlayOpenAnimation();
        SearchBox.Focus(FocusState.Programmatic);
        _shownAt = Environment.TickCount64;
        UpdateOutsideClickWatch();
        Log.Write(IsOpen ? "menu shown" : "menu opened, but Windows doesn't show it");
    }

    /// <summary>
    /// "Keep text readable on bright backgrounds": reads the colours where the menu is about to open (it is still hidden,
    /// so this is what is behind it) and fits the glass to them. Each opening reads again, so a menu opened on another
    /// screen is fitted to that screen. With the setting off the screen isn't read at all.
    /// </summary>
    private void ReadBehindMenu()
    {
        _behind = null;
        _behindUnread = false;
        if (App.Settings.Current.KeepTextReadable)
        {
            var place = AppWindow.Position;
            var size = AppWindow.Size;
            var watch = System.Diagnostics.Stopwatch.StartNew();
#pragma warning disable CA1031 // a screen that can't be read leaves the readability floor, never a menu that won't open
            try { _behind = ScreenSample.Behind(place.X, place.Y, size.Width, size.Height); }
            catch (Exception ex) { Log.Write("couldn't read the colours behind the menu: " + ex.Message); }
#pragma warning restore CA1031
            watch.Stop();
            _behindUnread = _behind is null;
            if (_behindUnread || watch.Elapsed.TotalMilliseconds >= 20 || _readabilityLogs < 5)
            {
                _readabilityLogs++;
                Log.Write(_behindUnread
                    ? $"readable glass: the screen behind the menu couldn't be read ({watch.Elapsed.TotalMilliseconds:0.0} ms); the readability floor applies"
                    : $"readable glass: read the colours behind the menu in {watch.Elapsed.TotalMilliseconds:0.0} ms");
            }
        }
        ApplyReadableGlass();
    }

    /// <summary>
    /// Thickens the glass just enough for the text over what was behind the menu; the chosen look where it's readable.
    /// Over a bright background the Glass opacity slider runs from that readable minimum ("Clear") up to frosted, so
    /// each step still changes the glass; slider moves while the menu is open use the reading taken when it opened.
    /// </summary>
    private void ApplyReadableGlass()
    {
        if (_backdrop is null || _clearBackdrop is null) return;
        float minimum = 0f;
        if (App.Settings.Current.KeepTextReadable && (_behind is not null || _behindUnread))
        {
            bool light = Root.ActualTheme == ElementTheme.Light;
            var colour = PanelBackdrop.TintColor(_backdrop.Tint, light);
            var tint = new Rgb(colour.R, colour.G, colour.B);
            bool blur = SystemBackdrop == _backdrop;
            float At(int opacity) => blur ? GlassLook.Coverage(opacity) : GlassLook.ClearAlpha(opacity);
            float readableClear = Readability.CoverFor(_behind, tint, light, At(0));
            minimum = Readability.OnSlider(_backdrop.TintOpacity, readableClear, At(0), At(100), At(_backdrop.TintOpacity));
        }
        if (_backdrop.MinCoverage != minimum) _backdrop.MinCoverage = minimum;
        if (_clearBackdrop.MinCoverage != minimum) _clearBackdrop.MinCoverage = minimum;
        ApplyPanelIcons(); // their colours are fitted to the glass
    }

    /// <summary>
    /// Content fades in and rises 10 px over 150 ms. The acrylic behind it belongs to the window and appears at once. With
    /// Windows' "Animation effects" off, everything appears at once.
    /// </summary>
    private void PlayOpenAnimation()
    {
        var visual = ElementCompositionPreview.GetElementVisual(Root);
        bool animate = _uiSettings.AnimationsEnabled;
        foreach (var flyout in new Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase[] { AccountMenu, PaletteFlyout, WeatherFlyout })
            flyout.AreOpenCloseAnimationsEnabled = animate;
        if (!animate)
        {
            visual.StopAnimation("Opacity");
            visual.StopAnimation("Offset.Y");
            visual.Opacity = 1;
            visual.Offset = default;
            return;
        }
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new(0.2f, 0f), new(0f, 1f));
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, ease);
        fade.Duration = TimeSpan.FromMilliseconds(150);
        var rise = compositor.CreateScalarKeyFrameAnimation();
        rise.InsertKeyFrame(0f, 10f);
        rise.InsertKeyFrame(1f, 0f, ease);
        rise.Duration = TimeSpan.FromMilliseconds(150);
        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Offset.Y", rise);
    }

    /// <param name="reason">For porta.log; without one, the name of the method that closes the menu ("Run_Click").</param>
    public void HideMenu([System.Runtime.CompilerServices.CallerMemberName] string reason = "") => HideMenu(reason, onPurpose: true);

    private void HideMenu(string reason, bool onPurpose)
    {
        bool wasOpen = IsOpen;
        try
        {
            _confirmDialog?.Hide(); // don't leave a Restart/Shut down question waiting in the hidden menu
            _excludeDialog?.Hide();
            PaletteFlyout.Hide(); // its Closed handler saves the glass settings; hiding the window alone never closes it
            WeatherFlyout.Hide();
        }
        finally
        {
            _focusTimer.Stop();
            AppWindow.Hide();
            UpdateOutsideClickWatch();
        }
        if (wasOpen) Log.Write("menu hidden: " + reason);
        if (onPurpose) ClosedOnPurpose?.Invoke();
    }

    // ---------- Closing when focus moves elsewhere ----------

    /// <summary>The mouse watcher runs only while the menu is open and "Close when I click elsewhere" is on.</summary>
    private void UpdateOutsideClickWatch()
    {
        try
        {
            if (IsOpen && App.Settings.Current.CloseWhenClickedElsewhere) _outsideClicks.Install();
            else _outsideClicks.Uninstall();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Write("couldn't watch clicks: " + ex.Message); // focus loss still closes it
        }
    }

    /// <summary>The menu stopped being the active window. Checked again shortly, because focus often comes straight back.</summary>
    private void OnFocusLost()
    {
        if (IsOpen && App.Settings.Current.CloseWhenClickedElsewhere) _focusTimer.Start();
    }

    private void CheckFocus()
    {
        if (!IsOpen || !App.Settings.Current.CloseWhenClickedElsewhere) return;
        if (_dragging) { _focusTimer.Start(); return; } // look again when the drag is over
        // Still opening: Windows is handing the menu focus. Look again once that is done.
        if (Environment.TickCount64 - _shownAt < FocusGraceMs) { _focusTimer.Start(); return; }
        // The active window is one of Porta's own (palette pop-up, right-click menu, Exclude folders, a file picker).
        if (ForegroundIsPorta()) return;
        _closedByFocusAt = Environment.TickCount64; // so the tray icon click that caused this doesn't reopen it
        HideMenu("another window became active", onPurpose: false);
    }

    /// <summary>A click landed on another program's window, possibly one that never takes focus.</summary>
    private void OnClickedElsewhere(uint clickTime)
    {
        if (!IsOpen)
        {
            UpdateOutsideClickWatch(); // something else hid the menu: stop watching
            return;
        }
        if (!App.Settings.Current.CloseWhenClickedElsewhere || _dragging) return;
        if (Environment.TickCount64 - _shownAt < FocusGraceMs) return;
        _closedByFocusAt = Environment.TickCount64;
        _closedByClick = clickTime; // so the same click on Start doesn't reopen it
        HideMenu("clicked elsewhere");
    }

    private static bool ForegroundIsPorta()
    {
        var foreground = Native.GetForegroundWindow();
        return foreground != IntPtr.Zero
            && Native.GetWindowThreadProcessId(foreground, out uint process) != 0
            && process == (uint)Environment.ProcessId;
    }

    /// <summary>Opens centred above the taskbar on whichever screen the pointer is on.</summary>
    private void PlaceAboveTaskbar()
    {
        Native.GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest);
        double scale = Native.ScaleAtPoint(cursor);

        var work = area.WorkArea;
        int width = Math.Min((int)(MenuWidth * scale), work.Width);
        int height = Math.Min((int)(MenuHeight * scale), Math.Max(1, work.Height - (int)(GapAboveTaskbar * scale)));
        int x = work.X + (work.Width - width) / 2;
        int y = work.Y + work.Height - height - (int)(GapAboveTaskbar * scale);

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    /// <summary>
    /// A faint neutral border like Windows' Start menu, never the accent colour: light grey at low strength over the
    /// dark glass, a faint darker grey over the light glass. Set outright, so Windows' accent setting doesn't apply.
    /// </summary>
    private void ApplyBorderColour()
    {
        bool light = Root.ActualTheme == ElementTheme.Light;
        int result = light ? Native.SetBorderColour(_hwnd, 0xC9, 0xCC, 0xD3) : Native.SetBorderColour(_hwnd, 0x44, 0x46, 0x4E);
        if (result != 0 && !_borderColourLogged)
        {
            _borderColourLogged = true;
            Log.Write($"Windows didn't take the border colour (error 0x{result:X8})");
        }
    }

    private bool _borderColourLogged;

    private void ResetView()
    {
        if (_openFolder is not null) { CommitFolderName(); HideFolder(); }
        CancelGroupRename();
        SearchBox.Text = "";
        _showingAllApps = false;
        AllAppsZoom.IsZoomedInViewActive = true;
        ShowPanel(PinnedPanel);
    }

    private bool _showingAllApps; // Pinned or All apps, whichever the header shows when nothing is typed

    private void ShowPanel(UIElement panel)
    {
        PinnedPanel.Visibility = panel == PinnedPanel ? Visibility.Visible : Visibility.Collapsed;
        AllAppsZoom.Visibility = panel == AllAppsZoom ? Visibility.Visible : Visibility.Collapsed;
        SearchPanel.Visibility = panel == SearchPanel ? Visibility.Visible : Visibility.Collapsed;
        ViewHeader.Visibility = panel == SearchPanel ? Visibility.Collapsed : Visibility.Visible;
        ViewTitle.Text = _showingAllApps ? "All apps" : "Pinned";
        ViewToggleButton.Content = _showingAllApps ? "‹  Back" : "All apps  ›";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ViewToggleButton, _showingAllApps ? "Back to pinned apps" : "All apps");
    }

    // ---------- Data ----------

    private void OnCatalogLoaded()
    {
        bool firstStart = App.Settings.EnsureStarterPins(App.Catalog);
        RebuildPinned();
        if (firstStart) _ = OfferWindowsPinsAsync();

        RebuildAllApps();
        _ = LoadRecentlyAddedAsync();
    }

    private List<AppEntry> _recentlyAdded = [];

    /// <summary>Works out "Recently added" in the background (it reads a small file and, the first time, the Start menu).</summary>
    private async Task LoadRecentlyAddedAsync()
    {
        var apps = App.Catalog.Apps.ToList();
        var seen = await Task.Run(() => AppsSeen.LoadAndUpdate(apps));
        _recentlyAdded = AppsSeen.RecentlyAdded(apps, seen, DateTime.UtcNow);
        if (_recentlyAdded.Count > 0) RebuildAllApps();
    }

    /// <summary>A–Z list without the apps the user hid. Rebuilt after hiding or restoring.</summary>
    private void RebuildAllApps()
    {
        var groups = App.Catalog.Apps
            .Where(a => !App.Settings.IsHidden(a.Id))
            .GroupBy(a => GroupKey(a.Name))
            .OrderBy(g => g.Key == "#" ? "" : g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new AppGroup(g.Key, g))
            .ToList();
        var recent = _recentlyAdded.Where(a => !App.Settings.IsHidden(a.Id)).ToList();
        if (recent.Count > 0) groups.Insert(0, new AppGroup(AppGroup.RecentlyAddedKey, recent, tile: "New"));
        var view = new CollectionViewSource { IsSourceGrouped = true, Source = groups }.View;
        AllAppsList.ItemsSource = view;
        AllAppsLetters.ItemsSource = view.CollectionGroups; // the zoomed-out view: one tile per letter
    }

    private static string GroupKey(string name)
    {
        char c = name.Length > 0 ? char.ToUpperInvariant(name[0]) : '#';
        return char.IsLetter(c) ? c.ToString() : "#";
    }

    // ---------- Pinned: groups, folders, and dragging pins around ----------

    private readonly ObservableCollection<PinSection> _sections = [];
    private readonly ObservableCollection<PinTile> _folderTiles = [];
    private PinItem? _openFolder;         // the folder shown over the grid
    private PinSection? _editingSection;  // the group whose heading is being renamed
    private PinTile? _dragTile;           // the pin being dragged, in Pinned or in the open folder
    private bool _dragFromFolder, _droppedOutOfFolder;
    private PinTile? _hintTile;           // the tile showing where the dragged pin would land

    private static List<PinItem> Pins => App.Settings.ActiveProfile.Pins;

    private void RebuildPinned()
    {
        _hintTile = null;
        _sections.Clear();
        foreach (var section in PinLayout.Sections(Pins))
        {
            var view = new PinSection { Header = section.Header };
            foreach (var pin in section.Items)
                if (Tile(pin) is { } tile) view.Tiles.Add(tile);
            _sections.Add(view);
        }

        if (_openFolder is not null)
        {
            if (Pins.Contains(_openFolder) && _openFolder.Kind == PinLayout.Folder) RefreshFolderTiles();
            else HideFolder(); // it was ungrouped, or turned back into its last app
        }
        UpdatePinnedAndRecentSplit();
    }

    /// <summary>The tile for a pin: an installed app, or a folder with at least one installed app.</summary>
    private static PinTile? Tile(PinItem pin)
    {
        if (pin.Kind == PinLayout.Folder)
        {
            var apps = (pin.Children ?? [])
                .Select(c => c.AppId is not null && App.Catalog.TryGet(c.AppId, out var a) ? a : null)
                .OfType<AppEntry>().ToList();
            return apps.Count == 0 ? null : new PinTile { Pin = pin, Apps = apps };
        }
        return pin.AppId is not null && App.Catalog.TryGet(pin.AppId, out var app) ? new PinTile { Pin = pin, App = app } : null;
    }

    private void PinTile_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not PinTile tile) return;
        if (tile.IsFolder) OpenFolder(tile.Pin);
        else if (tile.App is { } app) Launch(app);
    }

    /// <summary>The three columns share each grid's width evenly, so they fill the panel at any size or scaling.</summary>
    private void PinTiles_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is GridView grid && grid.ItemsPanelRoot is ItemsWrapGrid panel)
            panel.ItemWidth = MenuLayout.PinnedCellWidth(e.NewSize.Width - grid.Padding.Left - grid.Padding.Right);
    }

    /// <summary>Screen readers say the app's name, or the folder's name and how many apps it holds.</summary>
    private void PinTiles_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is PinTile tile)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(args.ItemContainer, tile.AutomationName);
        PinFeel.Attach(args.ItemContainer, _uiSettings);
    }

    // ----- Folders -----

    private void OpenFolder(PinItem folder, bool rename = false)
    {
        CancelGroupRename();
        _openFolder = folder;
        RefreshFolderTiles();
        FolderNameBox.Text = folder.Name ?? PinLayout.DefaultFolderName;
        FolderOverlay.Visibility = Visibility.Visible;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_openFolder != folder) return;
            if (rename)
            {
                FolderNameBox.Focus(FocusState.Programmatic);
                FolderNameBox.SelectAll();
            }
            else (FolderTiles.ContainerFromIndex(0) as Control)?.Focus(FocusState.Programmatic);
        });
    }

    private void RefreshFolderTiles()
    {
        _folderTiles.Clear();
        foreach (var child in _openFolder?.Children ?? [])
            if (Tile(child) is { } tile) _folderTiles.Add(tile);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FolderCard,
            $"{_openFolder?.Name}, folder, {_folderTiles.Count} {(_folderTiles.Count == 1 ? "app" : "apps")}");
    }

    /// <summary>Closes the open folder, keeps its name, and puts the keyboard back on its tile.</summary>
    private void CloseFolder()
    {
        if (_openFolder is not { } folder) return;
        CommitFolderName();
        HideFolder();
        RebuildPinned();
        FocusPinTile(folder);
    }

    private void HideFolder()
    {
        _openFolder = null;
        FolderOverlay.Visibility = Visibility.Collapsed;
        _folderTiles.Clear();
    }

    private void CommitFolderName()
    {
        if (_openFolder is null) return;
        if (PinLayout.Rename(_openFolder, FolderNameBox.Text)) App.Settings.Save();
        else FolderNameBox.Text = _openFolder.Name ?? PinLayout.DefaultFolderName; // a blank name keeps the old one
    }

    private void FolderNameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        CommitFolderName();
        (FolderTiles.ContainerFromIndex(0) as Control)?.Focus(FocusState.Keyboard);
        e.Handled = true;
    }

    private void FolderNameBox_LostFocus(object sender, RoutedEventArgs e) => CommitFolderName();

    /// <summary>A click on the dimmed area around the folder closes it; clicks on the folder itself don't.</summary>
    private void FolderOverlay_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, FolderOverlay)) CloseFolder();
    }

    private void FocusPinTile(PinItem pin)
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            foreach (var section in _sections)
            {
                var tile = section.Tiles.FirstOrDefault(t => t.Pin == pin);
                if (tile is null) continue;
                var grid = FindDescendant<GridView>(PinnedSections.ContainerFromItem(section));
                (grid?.ContainerFromItem(tile) as Control)?.Focus(FocusState.Programmatic);
                return;
            }
        });
    }

    private static T? FindDescendant<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root is null) return null;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) return found;
            if (FindDescendant<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    // ----- Groups -----

    private void AddGroup()
    {
        var group = PinLayout.AddGroup(Pins);
        App.Settings.Save();
        RebuildPinned();
        StartGroupRename(group);
    }

    private void StartGroupRename(PinItem group)
    {
        CancelGroupRename();
        var section = _sections.FirstOrDefault(s => s.Header == group);
        if (section is null) return;
        section.IsEditing = true;
        _editingSection = section;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (FindDescendant<TextBox>(PinnedSections.ContainerFromItem(section)) is not { } box) return;
            box.Text = section.Name;
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
            box.StartBringIntoView();
        });
    }

    private void CancelGroupRename()
    {
        if (_editingSection is not { } section) return;
        _editingSection = null;
        section.IsEditing = false;
    }

    private void CommitGroupName(TextBox box)
    {
        if (box.DataContext is not PinSection { IsEditing: true, Header: { } group } section) return;
        _editingSection = null;
        section.IsEditing = false;
        if (PinLayout.Rename(group, box.Text)) App.Settings.Save();
        DispatcherQueue.TryEnqueue(RebuildPinned);
    }

    private void GroupName_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || sender is not TextBox box) return;
        var group = (box.DataContext as PinSection)?.Header;
        CommitGroupName(box);
        e.Handled = true;
        if (group is not null) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => FocusGroupHeader(group));
    }

    private void GroupName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) CommitGroupName(box);
    }

    private void FocusGroupHeader(PinItem group)
    {
        var section = _sections.FirstOrDefault(s => s.Header == group);
        FindDescendant<ContentControl>(PinnedSections.ContainerFromItem(section))?.Focus(FocusState.Programmatic);
    }

    /// <summary>F2 renames the focused folder or group (or the open folder). True when there was one.</summary>
    private bool RenameFocused()
    {
        if (_openFolder is not null)
        {
            FolderNameBox.Focus(FocusState.Programmatic);
            FolderNameBox.SelectAll();
            return true;
        }
        switch (FocusManager.GetFocusedElement(Root.XamlRoot))
        {
            case GridViewItem { Content: PinTile { IsFolder: true } tile }:
                OpenFolder(tile.Pin, rename: true);
                return true;
            case ContentControl { DataContext: PinSection { Header: { } group } }:
                StartGroupRename(group);
                return true;
            default:
                return false;
        }
    }

    // ----- Right-click menus -----

    private void PinTile_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not PinTile tile) return;
        var menu = tile.IsFolder ? FolderMenu(tile.Pin) : tile.App is { } app ? PinMenu(tile.Pin, app) : null;
        menu?.ShowAt(element, e.GetPosition(element));
        e.Handled = true;
    }

    private MenuFlyout FolderMenu(PinItem folder)
    {
        var rename = new MenuFlyoutItem { Text = "Rename", Icon = new FontIcon { Glyph = "\uE8AC" } };
        rename.Click += (_, _) => OpenFolder(folder, rename: true);
        var ungroup = new MenuFlyoutItem { Text = "Ungroup", Icon = new FontIcon { Glyph = "\uF168" } };
        ungroup.Click += (_, _) =>
        {
            PinLayout.Ungroup(Pins, folder);
            App.Settings.Save();
            RebuildPinned();
        };
        var menu = new MenuFlyout();
        menu.Items.Add(rename);
        menu.Items.Add(ungroup);
        return menu;
    }

    /// <summary>An app's usual menu, plus "Add to folder" and, inside a folder, "Remove from folder".</summary>
    private MenuFlyout PinMenu(PinItem pin, AppEntry app)
    {
        var menu = AppMenu(app);
        var inFolder = PinLayout.FolderOf(Pins, pin);

        var add = new MenuFlyoutSubItem { Text = "Add to folder", Icon = new FontIcon { Glyph = "\uE8B7" } };
        foreach (var folder in PinLayout.Folders(Pins).Where(f => f != inFolder).ToList())
        {
            var into = new MenuFlyoutItem { Text = folder.Name ?? PinLayout.DefaultFolderName };
            into.Click += (_, _) =>
            {
                PinLayout.AddToFolder(Pins, pin, folder);
                App.Settings.Save();
                RebuildPinned();
            };
            add.Items.Add(into);
        }
        if (add.Items.Count > 0) add.Items.Add(new MenuFlyoutSeparator());
        var newFolder = new MenuFlyoutItem { Text = "New folder", Icon = new FontIcon { Glyph = "\uE8F4" } };
        newFolder.Click += (_, _) =>
        {
            var folder = PinLayout.NewFolder(Pins, pin);
            App.Settings.Save();
            RebuildPinned();
            if (folder is not null) OpenFolder(folder, rename: true);
        };
        add.Items.Add(newFolder);
        int after = menu.Items.IndexOf(menu.Items.First(i => i.Tag as string == PinItemTag)) + 1;
        menu.Items.Insert(after, add);

        if (inFolder is not null)
        {
            var remove = new MenuFlyoutItem { Text = "Remove from folder", Icon = new FontIcon { Glyph = "\uE8DE" } };
            remove.Click += (_, _) =>
            {
                PinLayout.RemoveFromFolder(Pins, pin);
                App.Settings.Save();
                RebuildPinned();
            };
            menu.Items.Insert(after + 1, remove);
        }
        return menu;
    }

    private void PinHeader_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not PinSection { Header: { } group }) return;
        var rename = new MenuFlyoutItem { Text = "Rename group", Icon = new FontIcon { Glyph = "\uE8AC" } };
        rename.Click += (_, _) => StartGroupRename(group);
        var remove = new MenuFlyoutItem { Text = "Remove group", Icon = new FontIcon { Glyph = "\uE74D" } };
        remove.Click += (_, _) =>
        {
            PinLayout.RemoveGroup(Pins, group); // its apps stay, in the group above
            App.Settings.Save();
            RebuildPinned();
        };
        var menu = new MenuFlyout();
        menu.Items.Add(rename);
        menu.Items.Add(remove);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(AddGroupItem());
        menu.ShowAt(element, e.GetPosition(element));
        e.Handled = true;
    }

    /// <summary>Right-click on empty space in Pinned.</summary>
    private void PinnedArea_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.Handled) return;
        var menu = new MenuFlyout();
        menu.Items.Add(AddGroupItem());
        menu.ShowAt(PinnedScroller, e.GetPosition(PinnedScroller));
        e.Handled = true;
    }

    private MenuFlyoutItem AddGroupItem()
    {
        var item = new MenuFlyoutItem { Text = "Add group", Icon = new FontIcon { Glyph = "\uE710" } };
        item.Click += (_, _) => AddGroup();
        return item;
    }

    // ----- Dragging -----
    // In Pinned, Porta places a dropped pin itself: onto the middle of an app makes a folder, onto a folder adds to
    // it, near a tile's side puts it beside that tile, and on empty space or a heading puts it at that group's end.
    // Inside an open folder, Windows' own reordering moves apps; the dimmed area around the folder takes one out.

    private void PinTiles_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        _dragging = true;
        _dragTile = e.Items.FirstOrDefault() as PinTile;
        _dragFromFolder = ReferenceEquals(sender, FolderTiles);
        _droppedOutOfFolder = false;
        e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
    }

    private void PinTiles_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) => EndPinDrag();

    private void EndPinDrag()
    {
        _dragging = false;
        _dragTile = null;
        ShowHint(null, DropHint.None);
    }

    /// <summary>The tile under <paramref name="point"/> and where on it a drop would go; no tile means the group's end.</summary>
    private (PinTile? Tile, DropHint Hint) DropTarget(GridView grid, Windows.Foundation.Point point)
    {
        foreach (var tile in grid.Items.OfType<PinTile>())
        {
            if (grid.ContainerFromItem(tile) is not FrameworkElement box) continue;
            var b = box.TransformToVisual(grid).TransformBounds(new Windows.Foundation.Rect(0, 0, box.ActualWidth, box.ActualHeight));
            var bounds = new Windows.Foundation.Rect(b.X - 2, b.Y - 2, b.Width + 4, b.Height + 4); // the 2 px margins count too
            if (!bounds.Contains(point)) continue;
            if (tile == _dragTile) return (tile, DropHint.None);
            double across = (point.X - bounds.X) / Math.Max(1, bounds.Width);
            if (_dragTile is { IsFolder: false } && across is >= 0.25 and <= 0.75) return (tile, DropHint.Onto); // folders don't nest
            return (tile, across < 0.5 ? DropHint.Before : DropHint.After);
        }
        return (null, DropHint.None);
    }

    private void ShowHint(PinTile? tile, DropHint hint)
    {
        if (_hintTile is not null && _hintTile != tile) _hintTile.Hint = DropHint.None;
        _hintTile = tile;
        if (tile is not null) tile.Hint = hint;
    }

    private void PinTiles_DragOver(object sender, DragEventArgs e)
    {
        if (_dragTile is null || _dragFromFolder || sender is not GridView grid) return; // drags from outside Porta are ignored
        var (target, hint) = DropTarget(grid, e.GetPosition(grid));
        if (target == _dragTile)
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
            ShowHint(null, DropHint.None);
            return;
        }
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        e.DragUIOverride.IsGlyphVisible = false;
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.Caption = hint != DropHint.Onto ? "Move here" : target!.IsFolder ? $"Add to {target.Name}" : "Make a folder";
        ShowHint(target, hint);
    }

    private void PinTiles_DragLeave(object sender, DragEventArgs e) => ShowHint(null, DropHint.None);

    private void PinTiles_Drop(object sender, DragEventArgs e)
    {
        if (_dragTile is not { } dragged || _dragFromFolder || sender is not GridView grid) return;
        var (target, hint) = DropTarget(grid, e.GetPosition(grid));
        if (target == dragged) return;
        if (target is null) PinLayout.MoveToSectionEnd(Pins, dragged.Pin, (grid.DataContext as PinSection)?.Header);
        else if (hint == DropHint.Onto && target.IsFolder) PinLayout.AddToFolder(Pins, dragged.Pin, target.Pin);
        else if (hint == DropHint.Onto) PinLayout.MakeFolder(Pins, dragged.Pin, target.Pin);
        else PinLayout.Move(Pins, dragged.Pin, target.Pin, after: hint == DropHint.After);
        FinishPinDrop();
    }

    private void PinHeader_DragOver(object sender, DragEventArgs e)
    {
        if (_dragTile is null || _dragFromFolder || (sender as FrameworkElement)?.DataContext is not PinSection section) return;
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        e.DragUIOverride.IsGlyphVisible = false;
        e.DragUIOverride.Caption = $"Move to {section.Name}";
        ShowHint(null, DropHint.None);
    }

    private void PinHeader_Drop(object sender, DragEventArgs e)
    {
        if (_dragTile is not { } dragged || _dragFromFolder || (sender as FrameworkElement)?.DataContext is not PinSection section) return;
        PinLayout.MoveToSectionEnd(Pins, dragged.Pin, section.Header);
        FinishPinDrop();
    }

    /// <summary>Saves, and rebuilds Pinned once the drag has finished with the grid it came from.</summary>
    private void FinishPinDrop()
    {
        EndPinDrag();
        App.Settings.Save();
        DispatcherQueue.TryEnqueue(RebuildPinned);
    }

    private void FolderOverlay_DragOver(object sender, DragEventArgs e)
    {
        if (!_dragFromFolder || _dragTile is null || !ReferenceEquals(e.OriginalSource, FolderOverlay)) return;
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        e.DragUIOverride.IsGlyphVisible = false;
        e.DragUIOverride.Caption = "Take out of folder";
    }

    private void FolderOverlay_Drop(object sender, DragEventArgs e)
    {
        if (!_dragFromFolder || _dragTile is not { } dragged || !ReferenceEquals(e.OriginalSource, FolderOverlay)) return;
        PinLayout.RemoveFromFolder(Pins, dragged.Pin);
        App.Settings.Save();
        _droppedOutOfFolder = true;
    }

    /// <summary>After a drag inside the open folder: keeps the new order, or shows the app that was taken out.</summary>
    private void FolderTiles_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        EndPinDrag();
        if (_openFolder is null) return;
        if (_droppedOutOfFolder) _droppedOutOfFolder = false;
        else
        {
            PinLayout.SetFolderOrder(_openFolder, _folderTiles.Select(t => t.Pin));
            App.Settings.Save();
        }
        DispatcherQueue.TryEnqueue(RebuildPinned); // the folder tile's preview follows; a folder left with one app closes
    }

    private const double RecentHeaderHeight = 22; // the "Recent" heading and its margin

    private int _recentRows = MenuLayout.RecentMinRows;

    private void PinnedPanel_SizeChanged(object sender, SizeChangedEventArgs e) => UpdatePinnedAndRecentSplit();

    /// <summary>Gives the pinned grid the rows its pins need and Recent the rest, reloading Recent when its row count changes.</summary>
    private void UpdatePinnedAndRecentSplit()
    {
        if (PinnedPanel.ActualHeight <= 0) return;
        bool showRecent = App.Settings.Current.ShowRecent;
        double used = 3 * PinnedPanel.RowSpacing
                      + (showRecent ? RecentHeaderHeight : 0)
                      + PinnedNotices.ActualHeight;
        var content = MenuLayout.PinnedContentHeight(_sections.Select(s => (s.Header is not null, s.Tiles.Count)));
        var (grid, rows) = MenuLayout.SplitPinnedContentAndRecent(PinnedPanel.ActualHeight - used, content, showRecent);
        PinnedScroller.Height = grid;
        // The scroll bar only when the pins really don't fit; otherwise none at all, not even a thin one.
        PinnedScroller.VerticalScrollBarVisibility = MenuLayout.PinnedNeedsScroll(content, grid)
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        if (showRecent && rows != _recentRows)
        {
            _recentRows = rows;
            RefreshRecent();
        }
    }

    private void RefreshRecent()
    {
        _recent.Clear();
        bool show = App.Settings.Current.ShowRecent;
        RecentHeader.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        RecentList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        foreach (var item in RecentFiles.Load(_recentRows))
        {
            _recent.Add(item);
            App.Icons.RequestDrawnAt(item, item.LinkPath, MenuLayout.RowIconSize);
            App.Icons.RequestPreview(item, item.TargetPath, MenuLayout.RowIconSize);
        }
        if (_recent.Count == 0) RecentHeader.Visibility = Visibility.Collapsed;
    }

    // ---------- Search ----------

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchBox.Text.Trim();
        _navigated = false; // typing starts the highlight over at the top row
        SetSelected(null, null);
        _storeSearch?.Cancel();
        _archiveSearch?.Cancel();
        _archives.Clear();
        ArchiveSection.Visibility = Visibility.Collapsed;
        _store.Clear();
        StoreSection.Visibility = Visibility.Collapsed;
        _battleNet.Clear();
        BattleNetSection.Visibility = Visibility.Collapsed;
        _paths.Clear();
        PathsSection.Visibility = Visibility.Collapsed;
        _wikiSearch?.Cancel();
        _wiki.Clear();
        WikiSection.Visibility = Visibility.Collapsed;
        _forumSearch?.Cancel();
        _forum.Clear();
        ForumSection.Visibility = Visibility.Collapsed;
        _movieSearch?.Cancel();
        _youtubeSearch?.Cancel();
        _ebayListings?.Cancel();
        _movies.Clear();
        _youtube.Clear();
        _ebay.Clear();
        MoviesSection.Visibility = Visibility.Collapsed;
        YouTubeSection.Visibility = Visibility.Collapsed;
        EbaySection.Visibility = Visibility.Collapsed;
        _currencySearch?.Cancel();
        _battleNetPictures?.Cancel();
        _quick.Clear();
        _web.Clear();
        QuickList.Visibility = Visibility.Collapsed;
        WebList.Visibility = Visibility.Collapsed;
        if (query.Length == 0)
        {
            ShowPanel(_showingAllApps ? AllAppsZoom : PinnedPanel);
            return;
        }

        ShowPanel(SearchPanel);
        ResultsScroller.ChangeView(null, 0, null, disableAnimation: true);

        if (CommandRunner.IsCommand(query))
        {
            _games.Clear();
            _results.Clear();
            _system.Clear();
            _archives.Clear();
            ArchiveSection.Visibility = Visibility.Collapsed;
            SystemSection.Visibility = Visibility.Collapsed;
            var command = CommandRunner.CommandText(query);
            GamesSection.Visibility = Visibility.Collapsed;
            NoResultsText.Text = command.Length == 0
                ? "Type a command to run, like > notepad or > ping 1.1.1.1"
                : $"Enter runs “{command}” · Ctrl+Shift+Enter runs it as administrator";
            NoResultsText.Visibility = Visibility.Visible;
            return;
        }

        // Games first: installed games from every launcher.
        _games.Clear();
        var games = query.Length >= 2 ? App.Games.Search(query) : [];
        foreach (var g in games)
        {
            if (g.Icon is null && g.CoverPath is not null && File.Exists(g.CoverPath))
                g.Icon = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(g.CoverPath)) { DecodePixelWidth = 184 };
            _games.Add(g);
        }

        // Then Epic games from the launcher's local catalog cache (offline). The same game installed from
        // Epic is shown once; a Steam game with the same title still shows, each with its store label.
        if (query.Length >= 2 && App.Settings.Current.SearchEpicLibrary)
        {
            foreach (var g in GameLibrary.Rank(EpicCatalogCache.Games, query))
            {
                if (games.Any(x => x.Launcher == GameLauncher.Epic && x.Name.Equals(g.Name, StringComparison.Ordinal))) continue;
                _games.Add(g);
            }
        }

        // Epic covers: only for the results on screen.
        foreach (var g in _games) EpicCoverCache.Request(g);

        // App results, minus the shortcuts for games already shown above.
        _results.Clear();
        foreach (var app in SearchService.Rank(App.Catalog.Apps, query, usageBoost: AppUsage.Boost))
        {
            if (games.Any(g => g.Name.Equals(app.Name, StringComparison.OrdinalIgnoreCase) || g.Target == app.ShellPath)) continue;
            _results.Add(app);
        }

        // Windows tools, Settings pages and power actions, minus any already listed as an app.
        _system.Clear();
        if (SystemCatalog.AsksForHdr(query))
            foreach (var entry in SystemCatalog.HdrEntries(DisplayHdr.List())) _system.Add(entry);
        foreach (var entry in SystemCatalog.Search(query, UpdatesOffered))
        {
            if (_results.Any(a => a.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))) continue;
            _system.Add(entry);
        }

        AddPathRows(query);

        // Battle.net games from Porta's own list (offline): installed ones play, the others open their page.
        if (query.Length >= 2 && App.Settings.Current.SearchBattleNetGames)
            foreach (var g in BattleNetCatalog.Search(query, App.Games.Games, _games)) _battleNet.Add(g);

        AddQuickAnswer(query);
        AddWebRow(query);
        AddSiteSearchRows(query);

        UpdateSearchSections(query); // also puts the highlight on the top row
        _ = AddArchiveRowsAsync(query);
        _ = LoadBattleNetPicturesAsync(); // after the text is up

        if (query.Length >= 3)
            _ = AddStoreResultsAsync(query);
        if (query.Length >= 3 && App.Settings.Current.SearchWikipedia)
            _ = AddWikipediaResultsAsync(query);
        if (query.Length >= 3 && Forum is not null)
            _ = AddForumResultsAsync(query);
        if (query.Length >= 3 && App.Settings.Current.SearchIMDb)
            _ = AddMediaResultsAsync(query, MediaSearchProvider.Imdb);
        if (query.Length >= 3 && App.Settings.Current.SearchYouTube)
            _ = AddMediaResultsAsync(query, MediaSearchProvider.YouTube);
        if (query.Length >= 3 && App.Settings.Current.SearchEbay && EbaySearch.HasKeys)
            _ = AddEbayListingsAsync(query);
    }

    private void UpdateSearchSections(string query)
    {
        QuickList.Visibility = _quick.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        WebList.Visibility = _web.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        GamesSection.Visibility = _games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        SystemSection.Visibility = _system.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PathsSection.Visibility = _paths.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ArchiveSection.Visibility = _archives.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        StoreSection.Visibility = _store.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        BattleNetSection.Visibility = _battleNet.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        WikiSection.Visibility = _wiki.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool showForum = Forum is not null && query.Length >= 3;
        ForumSection.Visibility = _forum.Count > 0 || showForum ? Visibility.Visible : Visibility.Collapsed;
        ForumEmptyText.Visibility = _forum.Count == 0 && showForum ? Visibility.Visible : Visibility.Collapsed;
        MoviesSection.Visibility = _movies.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        YouTubeSection.Visibility = _youtube.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EbaySection.Visibility = _ebay.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        // "Nothing matches" only when every section is empty.
        bool none = _results.Count == 0 && _games.Count == 0 && _system.Count == 0 && _store.Count == 0 && _wiki.Count == 0 && _forum.Count == 0 && _movies.Count == 0 && _youtube.Count == 0 && _ebay.Count == 0 && _quick.Count == 0 && _battleNet.Count == 0 && _paths.Count == 0 && _archives.Count == 0;
        NoResultsText.Text = $"Nothing matches “{query}”";
        // The quick answer and web rows sit at the top when nothing else matched; keep the message below them.
        NoResultsText.Margin = new Thickness(0, 40 + 56 * (_quick.Count + _web.Count), 0, 0);
        NoResultsText.Visibility = none ? Visibility.Visible : Visibility.Collapsed;

        EnsureSelection();
    }

    /// <summary>
    /// Store results for games that aren't installed, from the stores whose launcher is on this PC (Steam, GOG), up to
    /// three in all. Online; each store has its own switch in settings, and one store failing leaves the other's rows.
    /// </summary>
    private async Task AddStoreResultsAsync(string query)
    {
        var settings = App.Settings.Current;
        var launchers = App.Games.Launchers;
        bool steam = settings.SearchSteamStore && launchers.Contains(GameLauncher.Steam);
        bool gog = settings.SearchGogStore && launchers.Contains(GameLauncher.Gog);
        if (!steam && !gog) return;

        _storeSearch?.Cancel();
        var cts = _storeSearch = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token); // wait for typing to pause
            HashSet<string> InstalledIds(GameLauncher launcher) => App.Games.Games
                .Where(g => g.Launcher == launcher && g.LauncherId is not null).Select(g => g.LauncherId!).ToHashSet();
            var searches = new List<Task<List<GameEntry>>>();
            if (steam) searches.Add(Quietly(SteamLibrary.SearchStoreAsync(query, InstalledIds(GameLauncher.Steam), cts.Token), cts.Token));
            if (gog) searches.Add(Quietly(GogLibrary.SearchStoreAsync(query, InstalledIds(GameLauncher.Gog), cts.Token), cts.Token));
            var found = await Task.WhenAll(searches);
            if (cts.IsCancellationRequested || SearchBox.Text.Trim() != query) return;

            _store.Clear();
            // Take turns between stores so one store's three rows don't hide the other's best match.
            var queue = Enumerable.Range(0, found.Max(f => f.Count))
                .SelectMany(i => found.Where(f => i < f.Count).Select(f => f[i]));
            foreach (var g in queue)
            {
                if (_store.Count == 3) break;
                // Skip a store result only for a game already shown from that same launcher; the same title from
                // another store stays, so both show with their labels.
                if (_games.Any(x => x.Launcher == g.Launcher && x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase)) ||
                    _results.Any(x => x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase))) continue;
                _store.Add(g);
                if (g.CoverPath is not null) g.Icon = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(g.CoverPath));
            }
            var stores = _store.Select(g => g.Launcher).Distinct().ToList();
            StoreHeader.Text = stores.Count == 1 ? $"From the {_store[0].LauncherName} store" : "From game stores";
            UpdateSearchSections(query);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>A store's rows, or none when it is offline, slow or changed: installed results are already showing.</summary>
    private static async Task<List<GameEntry>> Quietly(Task<List<GameEntry>> search, CancellationToken ct)
    {
        try { return await search; }
        catch (Exception) when (!ct.IsCancellationRequested) { return []; }
    }

    /// <summary>Searches an online provider without blocking local app, file or game results.</summary>
    private async Task AddMediaResultsAsync(string query, MediaSearchProvider provider)
    {
        var cts = new CancellationTokenSource();
        if (!MediaSearchOn(provider)) return;
        if (provider == MediaSearchProvider.Imdb) { _movieSearch?.Cancel(); _movieSearch = cts; }
        else { _youtubeSearch?.Cancel(); _youtubeSearch = cts; }
        try
        {
            await Task.Delay(350, cts.Token);
            var results = await MediaSearch.SearchAsync(query, provider, cts.Token);
            if (cts.IsCancellationRequested || SearchBox.Text.Trim() != query || !MediaSearchOn(provider)) return;
            var target = provider == MediaSearchProvider.Imdb ? _movies : _youtube;
            target.Clear();
            foreach (var result in results) target.Add(MediaRow(result));
            UpdateSearchSections(query);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or System.Xml.XmlException or InvalidOperationException
                                       or System.Text.Json.JsonException
                                       or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            Log.Write(provider + " search failed: " + ex.Message);
        }
    }

    /// <summary>eBay listings from eBay's own API, after typing pauses; only with the person's keys (EbaySearch).</summary>
    private async Task AddEbayListingsAsync(string query)
    {
        _ebayListings?.Cancel();
        var cts = _ebayListings = new CancellationTokenSource();
        try
        {
            await Task.Delay(350, cts.Token);
            var results = await EbaySearch.SearchAsync(query, cts.Token);
            if (cts.IsCancellationRequested || SearchBox.Text.Trim() != query || !App.Settings.Current.SearchEbay) return;
            _ebay.Clear();
            foreach (var result in results) _ebay.Add(MediaRow(result));
            UpdateSearchSections(query);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        {
            Log.Write("eBay search failed: " + ex.Message);
        }
    }

    private static MediaEntry MediaRow(MediaSearchResult result)
    {
        var entry = new MediaEntry
        {
            Title = result.Title, Description = result.Description, Url = result.Url, ImageUrl = result.ImageUrl, Detail = result.Detail,
            CategoryGlyph = MediaEntry.ImdbGlyph(result.Url, result.Detail),
        };
        if (entry.ImageUrl is not null)
        {
            try
            {
                var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage { DecodePixelWidth = 80 };
                bitmap.ImageFailed += (_, _) => entry.Icon = null;
                bitmap.UriSource = new Uri(entry.ImageUrl);
                entry.Icon = bitmap;
            }
            catch (Exception ex) when (ex is UriFormatException or ArgumentException) { }
        }
        return entry;
    }

    private void ShowEbayKeyStatus() =>
        EbayKeysStatus.Text = EbaySearch.HasKeys
            ? "Keys saved in Windows Credential Manager. Listings show while Search eBay is on."
            : "No keys saved: Search eBay opens eBay in your browser.";

    private void EbayKeys_Save(object sender, RoutedEventArgs e)
    {
        if (EbayAppIdBox.Text.Trim().Length == 0 || EbayCertIdBox.Password.Trim().Length == 0)
        {
            EbayKeysStatus.Text = "Enter both the App ID and the Cert ID.";
            return;
        }
        EbaySearch.SaveKeys(EbayAppIdBox.Text, EbayCertIdBox.Password);
        EbayAppIdBox.Text = "";
        EbayCertIdBox.Password = "";
        ShowEbayKeyStatus();
    }

    private void EbayKeys_Remove(object sender, RoutedEventArgs e)
    {
        EbaySearch.SaveKeys("", "");
        _ebayListings?.Cancel();
        _ebay.Clear();
        EbaySection.Visibility = Visibility.Collapsed;
        ShowEbayKeyStatus();
    }

    private static bool MediaSearchOn(MediaSearchProvider provider) =>
        provider == MediaSearchProvider.Imdb ? App.Settings.Current.SearchIMDb : App.Settings.Current.SearchYouTube;

    private void Media_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MediaEntry entry)
        {
            HideMenu();
            Launcher.Open(entry.Url);
        }
    }

    /// <summary>
    /// Wikipedia articles, after typing pauses. Runs beside the other results and never holds them up;
    /// offline, slow or failing lookups just show nothing. Nothing is sent when the setting is off.
    /// </summary>
    private async Task AddWikipediaResultsAsync(string query)
    {
        var cts = _wikiSearch = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token); // wait for typing to pause
            var pictures = App.Settings.Current.WikipediaPictures;
            var articles = await WikipediaSearch.SearchAsync(query, cts.Token, pictures);
            if (cts.IsCancellationRequested || SearchBox.Text.Trim() != query || !App.Settings.Current.SearchWikipedia) return;

            // Text first; the pictures follow one by one in the background.
            _wiki.Clear();
            foreach (var a in articles)
                _wiki.Add(new WikiEntry { Title = a.Title, Description = a.Description, Url = a.Url, ThumbnailUrl = pictures ? a.ThumbnailUrl : null, IsDisambiguation = a.IsDisambiguation });
            UpdateSearchSections(query);

            if (pictures)
                foreach (var entry in _wiki.ToList())
                    _ = entry.ThumbnailUrl is not null ? LoadWikiPictureAsync(entry, cts.Token) : LoadWikiFallbackPictureAsync(entry, cts.Token);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// One more try for a row with no picture: the article's own summary, in the background after the text is up.
    /// Disambiguation pages are skipped, and an article that really has no picture keeps its letter tile.
    /// </summary>
    private async Task LoadWikiFallbackPictureAsync(WikiEntry entry, CancellationToken ct)
    {
        try
        {
            if (entry.IsDisambiguation) return;
            var url = await WikipediaSearch.FallbackPictureAsync(entry.Url, ct); // continues on the UI thread
            if (url is null || ct.IsCancellationRequested || !_wiki.Contains(entry) ||
                !App.Settings.Current.SearchWikipedia || !App.Settings.Current.WikipediaPictures) return;
            entry.ThumbnailUrl = url;
            await LoadWikiPictureAsync(entry, ct);
        }
        catch (OperationCanceledException) { }
    }

    private async Task LoadWikiPictureAsync(WikiEntry entry, CancellationToken ct)
    {
        try
        {
            var path = await WikiPictureCache.GetFileAsync(entry.ThumbnailUrl!, ct); // continues on the UI thread
            if (path is null || ct.IsCancellationRequested || !_wiki.Contains(entry) ||
                !App.Settings.Current.SearchWikipedia || !App.Settings.Current.WikipediaPictures) return;

            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage { DecodePixelWidth = 96 };
            bitmap.ImageFailed += (_, _) => entry.Icon = null; // a bad picture brings the letter tile back
            bitmap.UriSource = new Uri(path);
            entry.Icon = bitmap;
        }
        catch (Exception ex) when (ex is OperationCanceledException or UriFormatException or ArgumentException) { }
    }

    /// <summary>Back to letter tiles, for when pictures or Wikipedia search are switched off.</summary>
    private void DropWikiPictures()
    {
        _battleNetPictures?.Cancel();
        BattleNetCatalog.ForgetPictures();
        foreach (var entry in _wiki) entry.Icon = null;
        WikiPictureCache.Clear();
    }

    private void WikipediaPicturesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.WikipediaPictures == WikipediaPicturesToggle.IsOn) return;
        App.Settings.Current.WikipediaPictures = WikipediaPicturesToggle.IsOn;
        App.Settings.Save();
        if (!WikipediaPicturesToggle.IsOn) DropWikiPictures(); // no more picture requests; saved pictures deleted
        else _ = LoadBattleNetPicturesAsync();
    }

    private async Task AddForumResultsAsync(string query)
    {
        _forumSearch?.Cancel();
        if (Forum is not { } site) return;
        var cts = new CancellationTokenSource();
        _forumSearch = cts;
        try
        {
            await Task.Delay(1000, cts.Token); // only once typing has paused for a second
            var results = await ForumSearch.SearchAsync(site, query, cts.Token);
            if (cts.IsCancellationRequested || !ReferenceEquals(_forumSearch, cts) ||
                SearchBox.Text.Trim() != query || Forum != site) return;

            _forum.Clear();
            foreach (var result in results) _forum.Add(result);
            UpdateSearchSections(query);
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_forumSearch, cts)) _forumSearch = null;
            cts.Dispose();
        }
    }

    private void OpenForumSearch_Click(object sender, RoutedEventArgs e)
    {
        var query = SearchBox.Text.Trim();
        if (query.Length < 3 || Forum is not { } site) return;
        HideMenu();
        Launcher.Open(site.SearchUrl(query));
    }

    /// <summary>The forum section's labels, with the name the person gave the forum in settings.</summary>
    private void ShowForumLabels()
    {
        var name = ForumSite.From(App.Settings.Current.ForumAddress, App.Settings.Current.ForumName)?.DisplayName ?? "the forum";
        ForumHeader.Text = $"From {name}";
        ForumEmptyText.Text = $"No forum previews for this search. You can still search {name} directly.";
        ForumBrowserButton.Content = $"Search {name} in browser";
    }

    /// <summary>The mouse is over a forum row: its title (only) looks like a link, underlined in the accent colour.</summary>
    private void ForumRow_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.FindName("ForumTitle") is not TextBlock title) return;
        title.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
        if (title.Tag is Brush accent) title.Foreground = accent;
    }

    private void ForumRow_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.FindName("ForumTitle") is not TextBlock title) return;
        title.TextDecorations = Windows.UI.Text.TextDecorations.None;
        title.ClearValue(TextBlock.ForegroundProperty);
    }

    private void Forum_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ForumPost thread) return;
        HideMenu();
        Launcher.Open(thread.Url);
    }

    private void Wiki_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is WikiEntry article) OpenWiki(article);
    }

    private void OpenWiki(WikiEntry article)
    {
        HideMenu();
        Launcher.Open(article.Url);
    }

    private void EpicLibraryToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchEpicLibrary == EpicLibraryToggle.IsOn) return;
        App.Settings.Current.SearchEpicLibrary = EpicLibraryToggle.IsOn;
        App.Settings.Save();
    }

    // ---------- Recent files and folders ----------

    private void AddPathRows(string query)
    {
        if (query.Length < 2 || !App.Settings.Current.SearchRecentFiles) return;
        foreach (var entry in RecentItems.Search(query, App.Settings.Current.ExcludedFolders)) _paths.Add(entry);
    }

    /// <summary>Redoes the recent files rows for what is typed (the list was rebuilt, or the exclusions changed).</summary>
    private void RefreshPathRows()
    {
        var query = SearchBox.Text.Trim();
        if (SearchPanel.Visibility != Visibility.Visible || query.Length == 0 || CommandRunner.IsCommand(query)) return;
        var before = _paths.Select(p => p.FullPath).ToList();
        _paths.Clear();
        AddPathRows(query);
        if (!before.SequenceEqual(_paths.Select(p => p.FullPath))) UpdateSearchSections(query);
    }

    private async Task AddArchiveRowsAsync(string query)
    {
        if (query.Length < 2 || !App.Settings.Current.SearchArchiveContents) return;
        var cancellation = new CancellationTokenSource();
        _archiveSearch = cancellation;
        try
        {
            await Task.Delay(140, cancellation.Token);
            var matches = await ArchiveCatalogSearch.SearchAsync(
                ArchiveCatalogSearch.DefaultCatalogPath, query, cancellation.Token);
            if (cancellation.IsCancellationRequested || SearchBox.Text.Trim() != query ||
                !App.Settings.Current.SearchArchiveContents) return;

            _archives.Clear();
            foreach (var match in matches) _archives.Add(match);
            UpdateSearchSections(query);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write("couldn't search Arca's archive catalog: " + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_archiveSearch, cancellation)) _archiveSearch = null;
            cancellation.Dispose();
        }
    }

    private void SearchArchivesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchArchiveContents == SearchArchivesToggle.IsOn) return;
        App.Settings.Current.SearchArchiveContents = SearchArchivesToggle.IsOn;
        App.Settings.Save();
        RefreshArchiveRows();
    }

    private void RefreshArchiveRows()
    {
        _archiveSearch?.Cancel();
        _archives.Clear();
        var query = SearchBox.Text.Trim();
        if (SearchPanel.Visibility == Visibility.Visible && query.Length >= 2 &&
            App.Settings.Current.SearchArchiveContents)
            _ = AddArchiveRowsAsync(query);
        else if (SearchPanel.Visibility == Visibility.Visible)
            UpdateSearchSections(query);
        else
            ArchiveSection.Visibility = Visibility.Collapsed;
    }

    private void Archive_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ArchiveEntry entry) OpenArchive(entry);
    }

    private void OpenArchive(ArchiveEntry entry)
    {
        HideMenu();
        try { Launcher.Open(entry.ArchivePath); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Log.Write("couldn't open archive " + entry.ArchivePath + ": " + ex.Message); }
    }

    private void StopRecentFiles()
    {
        RecentItems.Disable(); // stops watching the Recent folder and forgets the list
        _paths.Clear();
        PathsSection.Visibility = Visibility.Collapsed;
    }

    private void RecentFilesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchRecentFiles == RecentFilesToggle.IsOn) return;
        App.Settings.Current.SearchRecentFiles = RecentFilesToggle.IsOn;
        App.Settings.Save();
        ExcludeFoldersButton.IsEnabled = RecentFilesToggle.IsOn;
        if (RecentFilesToggle.IsOn) RecentItems.Enable(); else StopRecentFiles();
        RefreshQuickRows(); // also re-lays out the "nothing matches" message
    }

    private void Path_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PathEntry entry) OpenPath(entry);
    }

    private void OpenPath(PathEntry entry)
    {
        HideMenu();
        try
        {
            Launcher.Open(entry.FullPath);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write("couldn't open " + entry.FullPath + ": " + ex.Message);
        }
    }

    private void ShowInFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PathEntry entry) ShowInFolder(entry);
    }

    private void ShowInFolder(PathEntry entry)
    {
        HideMenu();
        try
        {
            // Explorer opens the folder with the file selected.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{entry.FullPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write("couldn't show " + entry.FullPath + ": " + ex.Message);
        }
    }

    /// <summary>A small window to list the folders to hide: type or paste a path, Add; or remove one.</summary>
    private async void ExcludeFolders_Click(object sender, RoutedEventArgs e)
    {
        PaletteFlyout.Hide();
        var list = new ListView { SelectionMode = ListViewSelectionMode.None, MaxHeight = 220 };
        var empty = new TextBlock { Text = "No folders excluded.", Opacity = 0.7, Margin = new Thickness(0, 4, 0, 4) };
        var input = new TextBox { PlaceholderText = @"Folder path, for example D:\Private", Width = 330 };
        var add = new Button { Content = "Add" };
        var message = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Colors.OrangeRed) };

        void Refresh()
        {
            list.Items.Clear();
            foreach (var path in App.Settings.Current.ExcludedFolders.ToList())
            {
                var remove = new Button { Content = "Remove", Padding = new Thickness(8, 2, 8, 2) };
                remove.Click += (_, _) =>
                {
                    App.Settings.Current.ExcludedFolders.Remove(path);
                    App.Settings.Save();
                    Refresh();
                    RefreshPathRows();
                };
                var row = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = path, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                list.Items.Add(row);
            }
            empty.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void TryAdd()
        {
            var path = RecentItems.NormalizeFolder(input.Text);
            if (path is null || !Path.IsPathRooted(path) || path.StartsWith(@"\\"))
            {
                message.Text = @"Enter a full folder path, such as D:\Private (network shares aren't searched anyway).";
                return;
            }
            message.Text = "";
            if (!App.Settings.Current.ExcludedFolders.Any(p => string.Equals(RecentItems.NormalizeFolder(p), path, StringComparison.OrdinalIgnoreCase)))
            {
                App.Settings.Current.ExcludedFolders.Add(path);
                App.Settings.Save();
                RefreshPathRows();
            }
            input.Text = "";
            Refresh();
        }

        add.Click += (_, _) => TryAdd();
        input.KeyDown += (_, k) => { if (k.Key == VirtualKey.Enter) { TryAdd(); k.Handled = true; } };
        Refresh();

        var inputRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        inputRow.Children.Add(input);
        inputRow.Children.Add(add);
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock
        {
            Text = "Files and folders inside these folders never show up in recent files and folders search.",
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(list);
        content.Children.Add(empty);
        content.Children.Add(inputRow);
        content.Children.Add(message);

        _excludeDialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = "Exclude folders",
            Content = content,
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.Close,
        };
        try { await _excludeDialog.ShowAsync(); }
        finally { _excludeDialog = null; }
    }

    /// <summary>
    /// Pictures for Battle.net rows that have no program icon: the lead picture of the game's Wikipedia article, in the
    /// background after the text shows, one request for all rows on screen. Only while "Search Battle.net games",
    /// "Wikipedia pictures" and "Search Wikipedia" are all on; nothing is requested otherwise, and nothing is ever
    /// downloaded from blizzard.com or battle.net. A missing or failed picture leaves the letter tile.
    /// </summary>
    private async Task LoadBattleNetPicturesAsync()
    {
        static bool Allowed() => App.Settings.Current is { SearchBattleNetGames: true, WikipediaPictures: true, SearchWikipedia: true };
        foreach (var old in _battleNetLoading) old.PictureLoading = false; // rows of an earlier search that was replaced
        _battleNetLoading = [];
        if (!Allowed()) return;
        var rows = _battleNet.Where(r => r.WikipediaTitle is not null && r.Icon is null && r.IconSource is null && !r.WikipediaPictureTried).ToList();
        if (rows.Count == 0) return;

        var cts = _battleNetPictures = new CancellationTokenSource();
        _battleNetLoading = rows;
        foreach (var row in rows) row.PictureLoading = true; // nothing behind the picture while it loads, not the gray letter tile
        try
        {
            await Task.Delay(300, cts.Token); // wait for typing to pause
            if (!Allowed()) return;
            var links = await WikipediaSearch.PicturesForTitlesAsync(rows.Select(r => r.WikipediaTitle!), cts.Token); // continues on the UI thread
            if (links is null) return; // offline: letter tiles stay, and the next search tries again

            foreach (var row in rows)
            {
                if (cts.IsCancellationRequested || !Allowed()) return;
                row.WikipediaPictureTried = true;
                if (!links.TryGetValue(row.WikipediaTitle!, out var link) || link is null) continue; // the article has no picture
                var path = await WikiPictureCache.GetFileAsync(link, cts.Token);
                if (path is null || cts.IsCancellationRequested || !Allowed() || row.Icon is not null) continue;

                var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage { DecodePixelWidth = 256 }; // the 250 px copy at full size
                bitmap.ImageFailed += (_, _) => { row.Icon = null; row.IconFromWikipedia = false; }; // a bad picture brings the letter tile back
                bitmap.ImageOpened += (_, _) => row.PictureShiftY = GameEntry.ShiftFor(bitmap.PixelWidth, bitmap.PixelHeight);
                bitmap.UriSource = new Uri(path);
                row.Icon = bitmap;
                row.IconFromWikipedia = true;
                row.PictureLoading = false;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or UriFormatException or ArgumentException) { }
        finally
        {
            // Done, failed or cancelled: rows without a picture get their letter tile back. A newer request clears the rest itself.
            if (ReferenceEquals(_battleNetPictures, cts))
            {
                foreach (var row in rows) row.PictureLoading = false;
                _battleNetLoading = [];
            }
        }
    }

    private void BattleNetGamesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchBattleNetGames == BattleNetGamesToggle.IsOn) return;
        App.Settings.Current.SearchBattleNetGames = BattleNetGamesToggle.IsOn;
        App.Settings.Save();
        if (!BattleNetGamesToggle.IsOn) { _battleNet.Clear(); BattleNetSection.Visibility = Visibility.Collapsed; }
    }

    private void EpicCoversToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.EpicCoverImages == EpicCoversToggle.IsOn) return;
        App.Settings.Current.EpicCoverImages = EpicCoversToggle.IsOn;
        App.Settings.Save();
        if (!EpicCoversToggle.IsOn) EpicCoverCache.ForgetCovers(App.Games.Games.Concat(EpicCatalogCache.Games));
    }

    // ---------- Quick answers and "Search the web" ----------

    private const string CalculatorGlyph = "\uE8EF";
    private const string GlobeGlyph = "\uE774";

    private static QuickRow RowFor(QuickAnswer a) => new()
    {
        Glyph = CalculatorGlyph,
        Title = a.Title,
        Subtitle = a.Subtitle,
        ActionText = a.CopyText is null ? "" : "Copy",
        CopyText = a.CopyText,
    };

    /// <summary>The one answer row for a calculation or conversion. Maths and units are local; currency needs the online switch.</summary>
    private void AddQuickAnswer(string query)
    {
        if (!App.Settings.Current.ShowQuickAnswers) return;
        switch (QuickAnswers.Evaluate(query, System.Globalization.CultureInfo.CurrentCulture))
        {
            case QuickAnswer answer:
                _quick.Add(RowFor(answer));
                break;
            case PendingCurrency pending when !App.Settings.Current.OnlineCurrencyRates:
                _quick.Add(new QuickRow
                {
                    Glyph = CalculatorGlyph,
                    Title = pending.Request.Expression,
                    Subtitle = "Turn on “Online currency rates” (glass-strength pop-up) to convert currencies. Nothing is sent until then.",
                });
                break;
            case PendingCurrency pending when CurrencyRates.TryGetFresh(out var table):
                _quick.Add(CurrencyRow(pending.Request, table));
                break;
            case PendingCurrency pending:
                _ = AddCurrencyAnswerAsync(query, pending.Request); // fetches the rates only now that one was typed
                break;
        }
    }

    private static QuickRow CurrencyRow(CurrencyRequest request, RateTable? table)
    {
        var answer = table is null ? null : CurrencyRates.Convert(request, table, System.Globalization.CultureInfo.CurrentCulture);
        if (answer is not null) return RowFor(answer);
        return new QuickRow
        {
            Glyph = CalculatorGlyph,
            Title = request.Expression,
            Subtitle = table is null ? "Couldn't get exchange rates. Check your connection." : "No exchange rate for that currency.",
        };
    }

    private async Task AddCurrencyAnswerAsync(string query, CurrencyRequest request)
    {
        var cts = _currencySearch = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token); // wait for typing to pause
            var table = await CurrencyRates.GetAsync(cts.Token);
            if (cts.IsCancellationRequested || SearchBox.Text.Trim() != query ||
                !App.Settings.Current.ShowQuickAnswers || !App.Settings.Current.OnlineCurrencyRates) return;

            _quick.Clear();
            _quick.Add(CurrencyRow(request, table));
            UpdateSearchSections(query);
        }
        catch (OperationCanceledException) { }
    }

    private void AddWebRow(string query)
    {
        if (!App.Settings.Current.SearchTheWeb || query.Length < 2) return;
        var engine = WebSearch.Normalize(App.Settings.Current.WebSearchEngine);
        _web.Add(new QuickRow
        {
            Glyph = GlobeGlyph,
            Title = $"Search the web for “{query}”",
            Subtitle = $"Opens {engine} in your browser",
            ActionText = "Search",
            WebQuery = query,
        });
    }

    /// <summary>
    /// One row per site search that is switched on, each opening that site's own search page in the browser.
    /// Nothing is sent to these sites until a row is opened (SiteSearch).
    /// </summary>
    private void AddSiteSearchRows(string query)
    {
        if (query.Length < 2) return;
        var settings = App.Settings.Current;
        void Add(bool on, string site, string url)
        {
            if (!on) return;
            _web.Add(new QuickRow
            {
                Glyph = GlobeGlyph,
                Title = $"Search {site} for “{query}”",
                Subtitle = $"Opens {site} in your browser",
                ActionText = "Search",
                WebUrl = url,
            });
        }
        var linkedInArea = SiteSearch.NormalizeLinkedInArea(settings.LinkedInSearchArea);
        Add(settings.SearchLinkedIn, linkedInArea == "All" ? "LinkedIn" : "LinkedIn " + linkedInArea.ToLowerInvariant(),
            SiteSearch.LinkedInFor(linkedInArea, query));
        // LinkedIn's own search narrowed to people, jobs or companies; like every row here, only a link opened in the browser.
        foreach (var area in SiteSearch.LinkedInFilterAreasBeside(linkedInArea))
            Add(settings.SearchLinkedIn, "LinkedIn " + area.ToLowerInvariant(), SiteSearch.LinkedInFor(area, query));
        Add(settings.SearchAmazon, "Amazon", SiteSearch.Amazon(query));
        Add(settings.SearchEbay, "eBay", SiteSearch.Ebay(query));
        if (Forum is { } forum) Add(true, forum.DisplayName, forum.GoogleUrl(query));
    }

    /// <summary>Redoes the quick and web rows for what is typed (after a switch or the engine changed).</summary>
    private void RefreshQuickRows()
    {
        var query = SearchBox.Text.Trim();
        if (SearchPanel.Visibility != Visibility.Visible || query.Length == 0 || CommandRunner.IsCommand(query)) return;
        _currencySearch?.Cancel();
        _quick.Clear();
        _web.Clear();
        AddQuickAnswer(query);
        AddWebRow(query);
        AddSiteSearchRows(query);
        UpdateSearchSections(query);
    }

    private void CopyAnswer(QuickRow row)
    {
        if (row.CopyText is null) return;
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(row.CopyText);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Windows.ApplicationModel.DataTransfer.Clipboard.Flush(); // still there after Porta closes
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            Log.Write("couldn't copy: " + ex.Message); // clipboard busy
            return;
        }
        HideMenu();
    }

    private void OpenWeb(QuickRow row)
    {
        if (row.WebUrl is null && row.WebQuery is null) return;
        var url = row.WebUrl ?? WebSearch.UrlFor(App.Settings.Current.WebSearchEngine, row.WebQuery!);
        HideMenu();
        try
        {
            Launcher.Open(url);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write("couldn't open the browser: " + ex.Message);
        }
    }

    private void Quick_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is QuickRow row) CopyAnswer(row);
    }

    private void Web_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is QuickRow row) OpenWeb(row);
    }

    /// <summary>Puts the saved choices into the pop-up's controls (at start and after a restore).</summary>
    private void LoadQuickSettings()
    {
        var s = App.Settings.Current;
        _loadingQuickSettings = true;
        QuickAnswersToggle.IsOn = s.ShowQuickAnswers;
        CurrencyRatesToggle.IsOn = s.OnlineCurrencyRates;
        CurrencyRatesToggle.IsEnabled = QuickAnswersToggle.IsOn; // rates only matter while quick answers are on
        WebSearchToggle.IsOn = s.SearchTheWeb;
        LinkedInSearchToggle.IsOn = s.SearchLinkedIn;
        LinkedInAreaBox.SelectedIndex = Array.IndexOf(SiteSearch.LinkedInAreas, SiteSearch.NormalizeLinkedInArea(s.LinkedInSearchArea));
        LinkedInAreaBox.IsEnabled = LinkedInSearchToggle.IsOn;
        ForumToggle.IsOn = s.SearchForum;
        ForumToggle.Visibility = ForumSite.From(s.ForumAddress, s.ForumName) is null ? Visibility.Collapsed : Visibility.Visible;
        ForumAddressBox.Text = s.ForumAddress;
        ForumNameBox.Text = s.ForumName;
        ShowForumLabels();
        WebEngineBox.SelectedIndex = Array.IndexOf(WebSearch.Engines, WebSearch.Normalize(s.WebSearchEngine));
        WebEngineBox.IsEnabled = WebSearchToggle.IsOn;
        SearchArchivesToggle.IsOn = s.SearchArchiveContents;
        _loadingQuickSettings = false;
        if (!s.OnlineCurrencyRates || !s.ShowQuickAnswers) CurrencyRates.Clear();
    }

    private void QuickAnswersToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowQuickAnswers == QuickAnswersToggle.IsOn) return;
        App.Settings.Current.ShowQuickAnswers = QuickAnswersToggle.IsOn;
        App.Settings.Save();
        CurrencyRatesToggle.IsEnabled = QuickAnswersToggle.IsOn;
        if (!QuickAnswersToggle.IsOn) { _currencySearch?.Cancel(); CurrencyRates.Clear(); }
        RefreshQuickRows();
    }

    private void CurrencyRatesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.OnlineCurrencyRates == CurrencyRatesToggle.IsOn) return;
        App.Settings.Current.OnlineCurrencyRates = CurrencyRatesToggle.IsOn;
        App.Settings.Save();
        if (!CurrencyRatesToggle.IsOn) { _currencySearch?.Cancel(); CurrencyRates.Clear(); } // no more requests; rates forgotten
        RefreshQuickRows();
    }

    // ---------- Layout switches (what the right-hand panel and the pinned view show) ----------

    /// <summary>Sets the menu dark or light from Windows' app mode (or the Theme setting, when it fixes one).</summary>
    private void FollowWindowsTheme()
    {
        var foreground = _uiSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Foreground);
        var theme = ThemeChoice.For(App.Settings.Current.Theme, ThemeChoice.IsLightMode(foreground));
        if (Root.RequestedTheme != theme) Root.RequestedTheme = theme;
        // The settings pop-up is open while its own Mode choice changes; an open pop-up keeps its old colours by itself.
        for (DependencyObject? up = ModePicker; up is not null; up = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(up))
            if (up is FlyoutPresenter presenter) presenter.RequestedTheme = theme;
    }

    private void ModePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var choice = ThemeChoice.FromPicker(ModePicker.SelectedIndex);
        if (ThemeChoice.ToPicker(App.Settings.Current.Theme) == ModePicker.SelectedIndex) return;
        App.Settings.Current.Theme = choice;
        App.Settings.Save();
        FollowWindowsTheme();
    }

    // ---------- The right panel's fit ----------

    private void Rail_SizeChanged(object sender, SizeChangedEventArgs e) => FitRail();

    /// <summary>
    /// Sets the gaps around the picture, name and dividers so that the rows need no scroll bar. Goes by the settings, not
    /// by what has arrived, so nothing moves when the weather or the update status comes in.
    /// </summary>
    private void FitRail()
    {
        if (Rail.ActualHeight <= 0) return;
        var s = App.Settings.Current;
        double rows = (7 + (s.ShowUserFolderLink ? 1 : 0) + (s.ShowControlPanel ? 1 : 0)) * RowLayout.RowHeight
                      + RowLayout.HeightFor(twoLines: s.ShowWindowsUpdateStatus) + (s.ShowWeather ? RowLayout.TwoLineRowHeight : 0);
        var fit = MenuLayout.FitRail(Rail.ActualHeight, rows, s.ShowClockCard, _uiSettings.TextScaleFactor);
        Rail.Padding = new Thickness(12, fit.Top, 12, fit.Bottom);
        AccountPanel.Spacing = fit.PictureGap;
        AccountPanel.Margin = new Thickness(0, 0, 0, fit.NameGap);
        FoldersDivider.Margin = SystemDivider.Margin = new Thickness(12, fit.DividerGap, 12, fit.DividerGap);
        AvatarRing.Width = AvatarRing.Height = fit.Ring;
        Avatar.Width = Avatar.Height = fit.Picture;
    }

    private void SetUserName(string name)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(AccountButton, $"Account options for {name}");
        UserNameText.Text = name;
        UserFolderText.Text = name;
        Avatar.DisplayName = name;
    }

    /// <summary>Sets the five layout switches from the saved settings and shows or hides the parts they control.</summary>
    private void SyncLayoutSwitches()
    {
        var s = App.Settings.Current;
        ShowRecentToggle.IsOn = s.ShowRecent;
        ShowRecentPreviewsToggle.IsOn = s.ShowRecentPreviews;
        ShowUserFolderToggle.IsOn = s.ShowUserFolderLink;
        ShowControlPanelToggle.IsOn = s.ShowControlPanel;
        ColoredIconsToggle.IsOn = s.ColoredIcons;
        ShowWindowsUpdateStatusToggle.IsOn = s.ShowWindowsUpdateStatus;
        ShowWeatherToggle.IsOn = s.ShowWeather;
        WeatherWarningsToggle.IsOn = s.WeatherWarnings;
        WeatherPlaceBox.Text = s.WeatherPlace ?? "";
        WeatherUnitPicker.SelectedIndex = WeatherUnit == TemperatureUnit.Celsius ? 1 : 0;
        ShowClockToggle.IsOn = s.ShowClockCard;
        ShowLockToggle.IsOn = s.ShowLockButton;
        ShowSleepToggle.IsOn = s.ShowSleepButton;
        ShowUpdateOptionsToggle.IsOn = s.ShowUpdateOptions;
        StartAtSignInToggle.IsOn = s.StartAtSignIn == true;
        StartEarlyToggle.IsOn = s.StartEarly;
        StartEarlyToggle.IsEnabled = s.StartAtSignIn == true;
        ApplyLayoutSettings();
    }

    private void ApplyLayoutSettings()
    {
        var s = App.Settings.Current;
        UserFolderRow.Visibility = s.ShowUserFolderLink ? Visibility.Visible : Visibility.Collapsed;
        ControlPanelRow.Visibility = s.ShowControlPanel ? Visibility.Visible : Visibility.Collapsed;
        ClockCard.Visibility = s.ShowClockCard ? Visibility.Visible : Visibility.Collapsed;
        LockButton.Visibility = s.ShowLockButton ? Visibility.Visible : Visibility.Collapsed;
        FitRail();
        ApplySleepPill(s.ShowSleepButton);
        ApplyUpdateOptions();
        ApplyPanelIcons();
        ApplyWindowsUpdateRow();
        ApplyWeatherRow();
        RefreshRecent();
    }

    private void ShowRecentToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowRecent == ShowRecentToggle.IsOn) return;
        App.Settings.Current.ShowRecent = ShowRecentToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
        UpdatePinnedAndRecentSplit();
    }

    private void ShowRecentPreviewsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowRecentPreviews == ShowRecentPreviewsToggle.IsOn) return;
        App.Settings.Current.ShowRecentPreviews = ShowRecentPreviewsToggle.IsOn;
        App.Settings.Save();
        RefreshRecent();
    }

    private void ShowUserFolderToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowUserFolderLink == ShowUserFolderToggle.IsOn) return;
        App.Settings.Current.ShowUserFolderLink = ShowUserFolderToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
    }

    private void ShowControlPanelToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowControlPanel == ShowControlPanelToggle.IsOn) return;
        App.Settings.Current.ShowControlPanel = ShowControlPanelToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
    }

    private void ShowWindowsUpdateStatusToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowWindowsUpdateStatus == ShowWindowsUpdateStatusToggle.IsOn) return;
        App.Settings.Current.ShowWindowsUpdateStatus = ShowWindowsUpdateStatusToggle.IsOn;
        App.Settings.Save();
        FitRail();
        ApplyWindowsUpdateRow();
        _ = RefreshWindowsUpdateRowAsync();
    }

    // ---------- Weather row ----------

    private static TemperatureUnit WeatherUnit =>
        WeatherText.UnitFor(App.Settings.Current.WeatherCelsius, System.Globalization.RegionInfo.CurrentRegion);

    /// <summary>Shows the last weather now, then reads it again in the background if it's 30 minutes old.</summary>
    private async Task RefreshWeatherRowAsync()
    {
        if (!App.Settings.Current.ShowWeather) return;
        ApplyWeatherRow();
        await WeatherService.RefreshIfStaleAsync(App.Settings.Current.WeatherPlace, WeatherUnit);
        ApplyWeatherRow();
        await RefreshWeatherWarningsAsync();
    }

    private void ApplyWeatherRow()
    {
        WeatherOptions.Visibility = App.Settings.Current.ShowWeather ? Visibility.Visible : Visibility.Collapsed;
        var now = App.Settings.Current.ShowWeather ? WeatherService.Current : null;
        bool askForPlace = App.Settings.Current.ShowWeather && WeatherService.NeedsPlace;
        WeatherRow.Visibility = now is null && !askForPlace ? Visibility.Collapsed : Visibility.Visible;
        WeatherIcon.Children.Clear();
        if (now is null)
        {
            RefreshOpenWeatherCard(); // nothing left to show in it
            if (!askForPlace) return;
            // Location off or refused and no ZIP code or city: the row asks for one.
            WeatherIcon.Children.Add(_coloredIcons ? ColoredIcon(PanelIcons.Cloud) : WeatherIconPart(
                new IconLayer(WeatherText.Cloud, 18, HorizontalAlignment.Center, VerticalAlignment.Center, WeatherTint.Cloud)));
            WeatherHeadline.Text = WeatherText.NoPlaceHeadline;
            WeatherDetails.Text = WeatherText.NoPlaceDetails;
            WeatherHighLow.Text = "";
            ApplyWeatherAlertLine(null);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(WeatherRow, $"{WeatherText.NoPlaceHeadline}: {WeatherText.NoPlaceDetails}");
            return;
        }

        var kind = WeatherText.KindFor(now.Report.Code);
        if (_coloredIcons) WeatherIcon.Children.Add(ColoredIcon(PanelIcons.Weather(kind, now.Report.IsDay)));
        else if (_highContrast)
        {
            // The same drawings as on the card, in the contrast theme's own colour.
            var plain = CardIcon(PanelIcons.Weather(kind, now.Report.IsDay), PanelIcons.Box);
            plain.Margin = new Thickness((PanelIcons.Slot - PanelIcons.Box) / 2);
            WeatherIcon.Children.Add(plain);
        }
        else foreach (var layer in WeatherText.Icon(kind, now.Report.IsDay)) WeatherIcon.Children.Add(WeatherIconPart(layer));
        WeatherHeadline.Text = WeatherText.Headline(now.Report);
        var extra = ForecastText.Extra(now.Report, now.PlaceTime(DateTime.UtcNow), System.Globalization.CultureInfo.CurrentCulture);
        WeatherDetails.Text = extra?.Short ?? now.Place.Name;
        WeatherHighLow.Text = WeatherText.HighLow(now.Report); // always there, and never shortened
        var alert = ApplyWeatherAlertLine(now);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(WeatherRow,
            (alert is null ? "" : alert + ". ") + WeatherText.Spoken(now.Place.Name, now.Report) + (extra is null ? "" : ". " + extra.Spoken));
        RefreshOpenWeatherCard();
    }

    /// <summary>
    /// One part of the weather icon in its colour. The cloud is Porta's own shape with a soft fill, in a box the size of
    /// the font's symbols so it sits where the font's cloud did; the rest are the font's symbols.
    /// </summary>
    private FrameworkElement WeatherIconPart(IconLayer layer)
    {
        bool light = Root.ActualTheme == ElementTheme.Light;
        // High contrast mode: the colour Windows' contrast theme gives the row.
        var colour = _highContrast ? WeatherRow.Foreground : new SolidColorBrush(StatusColours.Weather(layer.Tint, light));
        FrameworkElement part = layer.Glyph == WeatherText.Cloud
            ? new Viewbox
            {
                Width = layer.Size,
                Height = layer.Size,
                Child = new Grid
                {
                    Width = 18,
                    Height = 18,
                    Children =
                    {
                        new Microsoft.UI.Xaml.Shapes.Path
                        {
                            Data = (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Geometry), WeatherText.CloudShape),
                            Fill = new SolidColorBrush(StatusColours.CloudFill(light)),
                            Stroke = colour,
                            StrokeThickness = WeatherText.CloudStroke,
                            StrokeLineJoin = PenLineJoin.Round,
                        },
                    },
                },
            }
            : new FontIcon { Glyph = layer.Glyph, FontSize = layer.Size, Foreground = colour };
        part.HorizontalAlignment = layer.Horizontal;
        part.VerticalAlignment = layer.Vertical;
        part.RenderTransform = new TranslateTransform { X = layer.OffsetX };
        return part;
    }

    private void Weather_Click(object sender, RoutedEventArgs e)
    {
        if (WeatherService.Current is not null) OpenWeatherCard();
        else if (WeatherService.NeedsPlace)
        {
            // "Set your location": open Porta's settings at the ZIP code box.
            _focusWeatherPlace = true;
            PaletteFlyout.ShowAt(PaletteButton);
        }
    }

    private bool _focusWeatherPlace;

    private void PaletteFlyout_Opened(object? sender, object e)
    {
        if (!_focusWeatherPlace) return;
        _focusWeatherPlace = false;
        WeatherPlaceBox.StartBringIntoView();
        WeatherPlaceBox.Focus(FocusState.Programmatic);
    }

    private void ShowWeatherToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowWeather == ShowWeatherToggle.IsOn) return;
        App.Settings.Current.ShowWeather = ShowWeatherToggle.IsOn;
        App.Settings.Save();
        FitRail();
        ApplyWeatherRow();
        _ = RefreshWeatherRowAsync();
    }

    private void WeatherPlaceBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) { SaveWeatherPlace(); e.Handled = true; }
    }

    private void WeatherPlaceBox_LostFocus(object sender, RoutedEventArgs e) => SaveWeatherPlace();

    private void SaveWeatherPlace()
    {
        var typed = string.IsNullOrWhiteSpace(WeatherPlaceBox.Text) ? null : WeatherPlaceBox.Text.Trim();
        if (App.Settings.Current.WeatherPlace == typed) return;
        App.Settings.Current.WeatherPlace = typed;
        App.Settings.Save();
        _ = RefreshWeatherRowAsync(); // a new place reads again straight away
    }

    private void WeatherUnitPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WeatherUnitPicker.SelectedIndex < 0) return;
        bool celsius = WeatherUnitPicker.SelectedIndex == 1;
        if ((WeatherUnit == TemperatureUnit.Celsius) == celsius) return; // already showing it (also: the region's default)
        App.Settings.Current.WeatherCelsius = celsius;
        App.Settings.Save();
        _ = RefreshWeatherRowAsync(); // a new unit reads again straight away
    }

    // ---------- Windows Update row ----------

    /// <summary>Shows the last status now, then reads a new one in the background if it's 30 minutes old or Windows Update has been busy since.</summary>
    private async Task RefreshWindowsUpdateRowAsync()
    {
        if (!App.Settings.Current.ShowWindowsUpdateStatus) return;
        ApplyWindowsUpdateRow();
        await WindowsUpdateCheck.RefreshIfStaleAsync();
        ApplyWindowsUpdateRow();
    }

    private void ApplyWindowsUpdateRow()
    {
        bool showing = App.Settings.Current.ShowWindowsUpdateStatus;
        var state = WindowsUpdateRowText.InStep(WindowsUpdateCheck.Current, UpdateStatus.IsPending);
        var status = showing ? WindowsUpdateRowText.Status(state) : null;
        WindowsUpdateStatusText.Visibility = status is null ? Visibility.Collapsed : Visibility.Visible;
        WindowsUpdateStatusText.Text = status ?? "";
        WindowsUpdateRow.Height = RowLayout.HeightFor(twoLines: status is not null);
        bool light = Root.ActualTheme == ElementTheme.Light;
        WindowsUpdateIcon.Foreground = new SolidColorBrush(StatusColours.UpdateIcon(light));
        if (_highContrast) WindowsUpdateIcon.ClearValue(IconElement.ForegroundProperty); // the row's own colour
        WindowsUpdateIcon.Visibility = _coloredIcons ? Visibility.Collapsed : Visibility.Visible;
        WindowsUpdateColoredIcon.Children.Clear();
        if (_coloredIcons) WindowsUpdateColoredIcon.Children.Add(ColoredIcon(PanelIcons.WindowsUpdate));
        var badge = showing ? WindowsUpdateRowText.Badge(state) : UpdateBadge.None;
        WindowsUpdateBadge.Visibility = badge == UpdateBadge.None ? Visibility.Collapsed : Visibility.Visible;
        if (badge != UpdateBadge.None)
        {
            WindowsUpdateBadgeDot.Fill = new SolidColorBrush(StatusColours.Badge(badge, light));
            var tint = PanelBackdrop.TintColor(_backdrop?.Tint ?? App.Settings.Current.GlassTint, light);
            WindowsUpdateBadgeDot.Stroke = new SolidColorBrush(StatusColours.BadgeRing(tint, light));
        }
        WindowsUpdateBadgeCheck.Visibility = badge == UpdateBadge.Green ? Visibility.Visible : Visibility.Collapsed;
        WindowsUpdateBadgeMark.Visibility = badge == UpdateBadge.Orange ? Visibility.Visible : Visibility.Collapsed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(WindowsUpdateRow, status is null ? "Windows Update" : $"Windows Update, {status}");
    }

    private void WindowsUpdate_Click(object sender, RoutedEventArgs e)
    {
        WindowsUpdateCheck.ReadAgainNextTime();
        HideMenu();
        Launcher.Open("ms-settings:windowsupdate");
    }

    private void ShowClockToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowClockCard == ShowClockToggle.IsOn) return;
        App.Settings.Current.ShowClockCard = ShowClockToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
    }

    private void ShowLockToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowLockButton == ShowLockToggle.IsOn) return;
        App.Settings.Current.ShowLockButton = ShowLockToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
    }

    /// <summary>Sleep | Power as one split pill, or (sleep button off) the power button round on its own as before.</summary>
    private void ApplySleepPill(bool showSleep)
    {
        var visibility = showSleep ? Visibility.Visible : Visibility.Collapsed;
        SleepButton.Visibility = visibility;
        PowerPillDivider.Visibility = visibility;
        PowerPillFill.Visibility = visibility;
        PowerButton.Width = showSleep ? double.NaN : 40;
        PowerButton.Height = showSleep ? 34 : 40;
        PowerButton.Padding = showSleep ? new Thickness(10, 0, 12, 0) : new Thickness(0);
        PowerButton.CornerRadius = showSleep ? new CornerRadius(0, 17, 17, 0) : new CornerRadius(10);
    }

    private void ShowSleepToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowSleepButton == ShowSleepToggle.IsOn) return;
        App.Settings.Current.ShowSleepButton = ShowSleepToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
    }

    private void ShowUpdateOptionsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.ShowUpdateOptions == ShowUpdateOptionsToggle.IsOn) return;
        App.Settings.Current.ShowUpdateOptions = ShowUpdateOptionsToggle.IsOn;
        App.Settings.Save();
        ApplyLayoutSettings();
        if (ShowUpdateOptionsToggle.IsOn) _ = RefreshUpdateOptionsAsync();
    }

    // ---------- Copy Windows' pins (first start only) ----------

    private List<AppEntry> _windowsPins = [];

    /// <summary>
    /// Asks Windows for its Start pins and, if any are installed apps, offers to copy them. Called only on the first
    /// start, and the offer isn't saved, so it never comes back on a later start.
    /// </summary>
    private async Task OfferWindowsPinsAsync()
    {
        var json = await WindowsPins.ExportAsync();
        if (json is null) return;
        _windowsPins = WindowsPins.Match(json, App.Catalog.Apps.ToList());
        if (_windowsPins.Count == 0) return;
        WindowsPinsInfoBar.Title = _windowsPins.Count == 1
            ? "Copy your pin from Windows' Start menu?"
            : $"Copy your {_windowsPins.Count} pins from Windows' Start menu?";
        WindowsPinsInfoBar.Message = "They replace Porta's starter pins, in the same order.";
        WindowsPinsInfoBar.IsOpen = true;
    }

    private void WindowsPinsYes_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.ReplacePinsWith(_windowsPins);
        WindowsPinsInfoBar.IsOpen = false;
        RebuildPinned();
    }

    private void WindowsPinsNo_Click(object sender, RoutedEventArgs e) => WindowsPinsInfoBar.IsOpen = false;

    // ---------- Start Porta when I sign in ----------

    /// <summary>A new copy asks once; settings from an older Porta, already switched on, get a one-time notice instead.</summary>
    private void ShowStartupQuestion()
    {
        if (App.Settings.Current.StartAtSignIn is null)
        {
            StartupInfoBar.Title = "Start Porta when you sign in?";
            StartupInfoBar.Message = "Then Porta is your Start menu from the moment Windows starts.";
            StartupAnswerButtons.Visibility = Visibility.Visible;
            StartupInfoBar.IsClosable = false;
            StartupInfoBar.IsOpen = true;
        }
        else if (App.StartupNoticePending)
        {
            App.StartupNoticePending = false;
            StartupInfoBar.Title = "Porta now starts when you sign in";
            StartupInfoBar.Message = "To change it, use \u201cStart Porta when I sign in\u201d in the palette pop-up.";
            StartupAnswerButtons.Visibility = Visibility.Collapsed;
            StartupInfoBar.IsClosable = true;
            StartupInfoBar.IsOpen = true;
        }
    }

    private void StartupYes_Click(object sender, RoutedEventArgs e) => SetStartAtSignIn(true);
    private void StartupNo_Click(object sender, RoutedEventArgs e) => SetStartAtSignIn(false);

    private void StartAtSignInToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.StartAtSignIn == StartAtSignInToggle.IsOn) return;
        SetStartAtSignIn(StartAtSignInToggle.IsOn);
    }

    private void SetStartAtSignIn(bool on)
    {
        App.Settings.Current.StartAtSignIn = on;
        App.Settings.Save();
        App.ApplyStartAtSignIn();
        StartAtSignInToggle.IsOn = on;
        StartEarlyToggle.IsEnabled = on;
        _ = SyncStartEarlyAsync();
        StartupInfoBar.IsOpen = false;
        UpdateStartupNote();
    }

    private void StartEarlyToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.StartEarly == StartEarlyToggle.IsOn) return;
        App.Settings.Current.StartEarly = StartEarlyToggle.IsOn;
        App.Settings.Save();
        _ = SyncStartEarlyAsync();
    }

    /// <summary>Brings the sign-in task in line with the switches; says so under the switch when that didn't work.</summary>
    private async Task SyncStartEarlyAsync()
    {
        var problem = await App.SyncSignInTaskAsync(askedByUser: true);
        // Only worth saying when the early start is wanted; a removal that failed is harmless, Porta checks the switch itself.
        StartEarlyProblem.Text = problem ?? "";
        StartEarlyProblem.Visibility = problem is not null && App.Settings.Current.StartEarly ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateStartupNote()
    {
        bool offInWindows = App.Settings.Current.StartAtSignIn == true && StartupRegistration.IsTurnedOffInWindows();
        StartupOffInWindowsNote.Visibility = offInWindows ? Visibility.Visible : Visibility.Collapsed;
        StartupOffLine.Visibility = offInWindows && !App.Settings.Current.StartupOffLineDismissed ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The menu's line goes for good; the note in the palette pop-up stays while Windows has Porta switched off.</summary>
    private void StartupOffLineDismiss_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.Current.StartupOffLineDismissed = true;
        App.Settings.Save();
        StartupOffLine.Visibility = Visibility.Collapsed;
    }

    private void PaletteFlyout_Opening(object? sender, object e)
    {
        UpdateStartupNote();
        UpdateUpdatesNote();
        VersionText.Text = PortaVersion.Line;
        WhatsNewButton.Visibility = PortaVersion.WhatsNewUrl is null ? Visibility.Collapsed : Visibility.Visible;
        ModePicker.SelectedIndex = ThemeChoice.ToPicker(App.Settings.Current.Theme);
        GlassOpacitySlider.Value = App.Settings.Current.GlassOpacity;
        GlassBlurToggle.IsOn = App.Settings.Current.GlassBlur;
        GlassTintPicker.SelectedIndex = TintIndex(App.Settings.Current.GlassTint);
        KeepReadableToggle.IsOn = App.Settings.Current.KeepTextReadable;
    }

    /// <summary>Says who keeps Porta up to date. Checked on every opening: Integra can be installed while Porta runs.</summary>
    private void UpdateUpdatesNote()
    {
        var integraFound = Integra.ExePath() is not null;
        UpdatesNote.Text = Integra.InstalledThisCopy
            ? "Updates come from Integra, which installed Porta. It checks for new versions and installs them."
            : integraFound
                ? "Porta doesn't update itself. Install it from Integra to get new versions automatically."
                : "Porta doesn't update itself. Integra, the suite's installer, can install and update it.";
        OpenIntegraButton.Visibility = integraFound ? Visibility.Visible : Visibility.Collapsed;
        if (Volatile.Read(ref _openingIntegra) == 0) OpenIntegraStatus.Visibility = Visibility.Collapsed;
    }

    private int _openingIntegra;

    private async void OpenIntegra_Click(object sender, RoutedEventArgs e)
    {
        // A second click must not launch another process while the first handshake is in progress.
        if (Interlocked.Exchange(ref _openingIntegra, 1) != 0) return;
        OpenIntegraButton.IsEnabled = false;
        // Said at once, and any failure is said here too: a dialog over the open settings panel may never be seen.
        ShowOpenIntegraStatus("Opening Integra\u2026");

        try
        {
            Integra.LetRunningIntegraComeForward();
            if (!Integra.TryOpen(out System.Diagnostics.Process? integraProcess, out var error, Integra.UpdatesArgument))
            {
                ShowOpenIntegraStatus("Couldn't open Integra: " + error +
                    " If Integra is installed, try opening it from the Start menu or reinstalling it.");
                return;
            }

            Log.Write("waiting for Integra readiness.");
            using (integraProcess)
            {
                var readiness = await IntegraReadinessClient.WaitUntilReadyAsync(launchedProcess: integraProcess);
                if (readiness.Unconfirmed)
                    Log.Write("Integra started but doesn't report readiness (an older Integra); closing the menu.");
                else if (!readiness.IsReady)
                {
                    Log.Write("Integra readiness was not confirmed: " + readiness.Error);
                    ShowOpenIntegraStatus("Integra didn't finish starting: " + readiness.Error +
                        " Its startup log at %LOCALAPPDATA%\\Integra\\Logs\\startup.log says more.");
                    return;
                }
                else
                {
                    Log.Write($"Integra is ready (PID {readiness.ProcessId}, version {readiness.Version}).");
                    // "Ready" only means it runs. The menu stays (it's on top) until Integra's window is really in
                    // front, so Windows doesn't hand the front to the window behind the menu first.
                    if (readiness.ProcessId is int id)
                    {
                        Interop.Native.AllowSetForegroundWindow((uint)id);
                        if (!await Integra.WaitUntilInFrontAsync(id, Integra.ForegroundProcessId, TimeSpan.FromSeconds(3)))
                        {
                            Log.Write("Integra is running but its window didn't come to the front.");
                            ShowOpenIntegraStatus("Integra is open, but Windows kept it behind other windows. Click Integra on the taskbar.");
                            return;
                        }
                        Log.Write("Integra is in front.");
                    }
                }
            }
            OpenIntegraStatus.Visibility = Visibility.Collapsed;
            HideMenu();
            return;
        }
        catch (OperationCanceledException)
        {
            // The window is being torn down; there is no UI left to report to.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write("couldn't confirm Integra readiness: " + ex);
            ShowOpenIntegraStatus("Windows started Integra, but Porta couldn't confirm its window is ready: " + ex.Message +
                " Try opening Integra from the Start menu.");
        }
        finally
        {
            OpenIntegraButton.IsEnabled = true;
            Interlocked.Exchange(ref _openingIntegra, 0);
        }
    }

    private void CopyVersion_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(PortaVersion.Line);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Windows.ApplicationModel.DataTransfer.Clipboard.Flush(); // still there after Porta closes
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            Log.Write("couldn't copy the version: " + ex.Message); // another program is holding the clipboard
        }
    }

    private void WhatsNew_Click(object sender, RoutedEventArgs e)
    {
        if (PortaVersion.WhatsNewUrl is not { } page) return;
        HideMenu();
        Launcher.Open(page);
    }

    private void ShowOpenIntegraStatus(string text)
    {
        OpenIntegraStatus.Text = text;
        OpenIntegraStatus.Visibility = Visibility.Visible;
    }

    private void OpenStartupSettings_Click(object sender, RoutedEventArgs e)
    {
        HideMenu();
        Launcher.Open(StartupRegistration.WindowsStartupSettings);
    }

    // ---------- Update and restart / Update and shut down ----------

    /// <summary>Windows has updates waiting and the switch is on: offer the update actions.</summary>
    private static bool UpdatesOffered => App.Settings.Current.ShowUpdateOptions && UpdateStatus.IsPending;

    /// <summary>
    /// The power button's dot, while "Show update options" is on: the Windows Update row's badge (red for a restart,
    /// orange for updates available), from the same checks. "Up to date" needs no dot there.
    /// </summary>
    private static UpdateBadge PowerDotBadge => App.Settings.Current.ShowUpdateOptions
        ? WindowsUpdateRowText.PowerDot(WindowsUpdateRowText.InStep(WindowsUpdateCheck.Current, UpdateStatus.IsPending))
        : UpdateBadge.None;

    /// <summary>Asks Windows (or uses the answer from the last minute), then shows or hides the dot and the menu items.</summary>
    private async Task RefreshUpdateOptionsAsync()
    {
        if (!App.Settings.Current.ShowUpdateOptions) return;
        await UpdateStatus.CheckAsync();
        ApplyUpdateOptions();
    }

    private void ApplyUpdateOptions()
    {
        var shown = UpdatesOffered ? Visibility.Visible : Visibility.Collapsed;
        // The dot matches the Windows Update row's badge: red when a restart is waiting, orange when updates are
        // available (the row follows this check too, so the two stay in step).
        var badge = PowerDotBadge;
        UpdateDot.Visibility = badge == UpdateBadge.None ? Visibility.Collapsed : Visibility.Visible;
        if (badge != UpdateBadge.None)
            UpdateDot.Fill = new SolidColorBrush(StatusColours.Badge(badge, Root.ActualTheme == ElementTheme.Light));
        ApplyWindowsUpdateRow();
        UpdateRestartItem.Visibility = shown;
        UpdateShutDownItem.Visibility = shown;
        ToolTipService.SetToolTip(PowerButton, badge switch
        {
            UpdateBadge.Red => "Power (updates are waiting)",
            UpdateBadge.Orange => "Power (updates available)",
            _ => "Power",
        });
    }

    private void PowerFlyout_Opening(object? sender, object e)
    {
        ApplyUpdateOptions();
        _ = RefreshUpdateOptionsAsync();
    }

    private void UpdateAndRestart_Click(object sender, RoutedEventArgs e) => _ = OpenSystemAsync(PowerEntry(PowerAction.UpdateAndRestart));
    private void UpdateAndShutDown_Click(object sender, RoutedEventArgs e) => _ = OpenSystemAsync(PowerEntry(PowerAction.UpdateAndShutDown));

    private static SystemEntry PowerEntry(PowerAction action) => SystemCatalog.All.First(x => x.Power == action);

    /// <summary>Starts the update-and-restart or update-and-shut-down. With --simulate-pending-update it only says what would happen.</summary>
    private async Task RunUpdateActionAsync(SystemEntry entry)
    {
        var restart = entry.Power == PowerAction.UpdateAndRestart;
        if (UpdateStatus.Simulated)
        {
            await ShowMessageAsync("Simulated update", $"Porta would now install the waiting updates and {(restart ? "restart" : "shut down")}. " +
                "Nothing was done, because Porta was started with --simulate-pending-update.");
            return;
        }
        var error = restart ? Launcher.UpdateAndRestart() : Launcher.UpdateAndShutDown();
        if (error == 0) { HideMenu(); return; }
        await ShowMessageAsync("Windows didn't start it", $"Windows said no ({new System.ComponentModel.Win32Exception((int)error).Message}). " +
            "Try again, or use Settings > Windows Update.");
    }

    private async Task ShowMessageAsync(string title, string text)
    {
        _confirmDialog = new ContentDialog { XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme, Title = title, Content = text, CloseButtonText = "OK", DefaultButton = ContentDialogButton.Close };
        await _confirmDialog.ShowAsync();
        _confirmDialog = null;
    }

    private void CloseElsewhereToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.CloseWhenClickedElsewhere == CloseElsewhereToggle.IsOn) return;
        App.Settings.Current.CloseWhenClickedElsewhere = CloseElsewhereToggle.IsOn;
        App.Settings.Save();
        UpdateOutsideClickWatch();
    }

    private void StartButtonToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.OpenFromStartButton == StartButtonToggle.IsOn) return;
        App.Settings.Current.OpenFromStartButton = StartButtonToggle.IsOn;
        App.Settings.Save();
        App.ApplyStartButtonSetting();
    }

    private void ExplorerContextMenuToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchExplorerContextMenu == ExplorerContextMenuToggle.IsOn) return;
        App.Settings.Current.SearchExplorerContextMenu = ExplorerContextMenuToggle.IsOn;
        App.Settings.Save();
        App.ApplyExplorerContextMenuSetting();
    }

    private void WebSearchToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchTheWeb == WebSearchToggle.IsOn) return;
        App.Settings.Current.SearchTheWeb = WebSearchToggle.IsOn;
        App.Settings.Save();
        WebEngineBox.IsEnabled = WebSearchToggle.IsOn;
        RefreshQuickRows();
    }

    private void LinkedInSearchToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchLinkedIn == LinkedInSearchToggle.IsOn) return;
        App.Settings.Current.SearchLinkedIn = LinkedInSearchToggle.IsOn;
        App.Settings.Save();
        LinkedInAreaBox.IsEnabled = LinkedInSearchToggle.IsOn;
        RefreshQuickRows();
    }

    private void LinkedInAreaBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingQuickSettings || (LinkedInAreaBox.SelectedItem as ComboBoxItem)?.Content is not string chosen) return;
        var area = SiteSearch.NormalizeLinkedInArea(chosen);
        if (App.Settings.Current.LinkedInSearchArea == area) return;
        App.Settings.Current.LinkedInSearchArea = area;
        App.Settings.Save();
        RefreshQuickRows();
    }

    private void WebEngineBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingQuickSettings || (WebEngineBox.SelectedItem as ComboBoxItem)?.Content is not string engine) return;
        engine = WebSearch.Normalize(engine);
        if (App.Settings.Current.WebSearchEngine == engine) return;
        App.Settings.Current.WebSearchEngine = engine;
        App.Settings.Save();
        RefreshQuickRows();
    }

    private void WikipediaToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchWikipedia == WikipediaToggle.IsOn) return;
        App.Settings.Current.SearchWikipedia = WikipediaToggle.IsOn;
        App.Settings.Save();
        WikipediaPicturesToggle.IsEnabled = WikipediaToggle.IsOn;
        if (!WikipediaToggle.IsOn)
        {
            _wikiSearch?.Cancel(); // stop anything in flight; nothing more is sent
            _wiki.Clear();
            WikiSection.Visibility = Visibility.Collapsed;
            _battleNetPictures?.Cancel(); // Battle.net rows take their pictures from Wikipedia too
            BattleNetCatalog.ForgetPictures();
        }
        else _ = LoadBattleNetPicturesAsync();
    }

    private void IMDbToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchIMDb == IMDbToggle.IsOn) return;
        App.Settings.Current.SearchIMDb = IMDbToggle.IsOn;
        App.Settings.Save();
        if (!IMDbToggle.IsOn) { _movieSearch?.Cancel(); _movies.Clear(); MoviesSection.Visibility = Visibility.Collapsed; }
        else if (SearchBox.Text.Trim().Length >= 3) _ = AddMediaResultsAsync(SearchBox.Text.Trim(), MediaSearchProvider.Imdb);
    }

    private void ForumToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loadingQuickSettings || App.Settings.Current.SearchForum == ForumToggle.IsOn) return;
        App.Settings.Current.SearchForum = ForumToggle.IsOn;
        App.Settings.Save();
        if (!ForumToggle.IsOn) StopForumSearch();
        else if (SearchBox.Text.Trim().Length >= 3)
            _ = AddForumResultsAsync(SearchBox.Text.Trim());
        RefreshQuickRows();
    }

    private void StopForumSearch()
    {
        _forumSearch?.Cancel();
        _forumSearch = null;
        _forum.Clear();
        ForumSection.Visibility = Visibility.Collapsed;
    }

    /// <summary>Saves the forum's address and name; the Forum search switch appears once the address is usable.</summary>
    private void Forum_Save(object sender, RoutedEventArgs e)
    {
        var address = ForumAddressBox.Text.Trim();
        var name = ForumNameBox.Text.Trim();
        if (ForumSite.From(address, name) is null)
        {
            ForumStatus.Text = "Porta can't use that address. Enter the forum's web address, such as forum.example.com (https only).";
            return;
        }
        App.Settings.Current.ForumAddress = address;
        App.Settings.Current.ForumName = name;
        App.Settings.Save();
        StopForumSearch();
        ForumToggle.Visibility = Visibility.Visible;
        ForumStatus.Text = App.Settings.Current.SearchForum ? "Saved." : "Saved. Turn on Forum search below to use it.";
        ShowForumLabels();
        RefreshQuickRows();
    }

    /// <summary>Forgets the forum: forum search goes off and its switch is hidden again.</summary>
    private void Forum_Remove(object sender, RoutedEventArgs e)
    {
        App.Settings.Current.ForumAddress = "";
        App.Settings.Current.ForumName = "";
        App.Settings.Current.SearchForum = false;
        App.Settings.Save();
        StopForumSearch();
        _loadingQuickSettings = true;
        ForumToggle.IsOn = false;
        _loadingQuickSettings = false;
        ForumToggle.Visibility = Visibility.Collapsed;
        ForumAddressBox.Text = "";
        ForumNameBox.Text = "";
        ForumStatus.Text = "Forum removed.";
        ShowForumLabels();
        RefreshQuickRows();
    }

    private void AmazonToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchAmazon == AmazonToggle.IsOn) return;
        App.Settings.Current.SearchAmazon = AmazonToggle.IsOn;
        App.Settings.Save();
        RefreshQuickRows();
    }

    private void EbayToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchEbay == EbayToggle.IsOn) return;
        App.Settings.Current.SearchEbay = EbayToggle.IsOn;
        App.Settings.Save();
        RefreshQuickRows();
        if (!EbayToggle.IsOn) { _ebayListings?.Cancel(); _ebay.Clear(); EbaySection.Visibility = Visibility.Collapsed; }
        else if (SearchBox.Text.Trim().Length >= 3 && EbaySearch.HasKeys) _ = AddEbayListingsAsync(SearchBox.Text.Trim());
    }

    private void YouTubeToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.SearchYouTube == YouTubeToggle.IsOn) return;
        App.Settings.Current.SearchYouTube = YouTubeToggle.IsOn;
        App.Settings.Save();
        if (!YouTubeToggle.IsOn) { _youtubeSearch?.Cancel(); _youtube.Clear(); YouTubeSection.Visibility = Visibility.Collapsed; }
        else if (SearchBox.Text.Trim().Length >= 3) _ = AddMediaResultsAsync(SearchBox.Text.Trim(), MediaSearchProvider.YouTube);
    }

    private void System_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SystemEntry entry) _ = OpenSystemAsync(entry);
    }

    /// <summary>Opens a tool or Settings page, or runs a power action. Restart and Shut down ask first.</summary>
    private async Task OpenSystemAsync(SystemEntry entry)
    {
        if (entry.Hdr is { } screen)
        {
            int error = DisplayHdr.Set(screen, !screen.IsOn);
            if (error == 0) { HideMenu(); return; }
            Log.Write($"HDR: Windows refused to switch {screen.Name} (error {error})");
            await ShowMessageAsync("HDR didn't change", "Windows didn't switch HDR for this screen. Try Settings > System > Display > HDR.");
            return;
        }
        if (entry.Confirm)
        {
            _confirmDialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
                Title = $"{entry.Name} now?",
                Content = entry.IsUpdateAction
                    ? $"Windows installs the waiting updates, then {(entry.Power == PowerAction.UpdateAndRestart ? "restarts" : "turns off")}. Save your work first: apps with unsaved work will ask before closing."
                    : "Save your work first. Open apps will close.",
                PrimaryButtonText = entry.IsUpdateAction ? "Yes" : entry.Name,
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
            };
            var answer = await _confirmDialog.ShowAsync();
            _confirmDialog = null;
            if (answer != ContentDialogResult.Primary) return;
        }
        if (entry.IsUpdateAction)
        {
            await RunUpdateActionAsync(entry);
            return;
        }
        HideMenu();
        Launcher.OpenSystem(entry);
    }

    private void Game_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is GameEntry game) OpenGame(game);
    }

    private void OpenGame(GameEntry game)
    {
        HideMenu();
        GameLibrary.Launch(game);
    }

    // ---------- Account picture ----------

    private async Task LoadAccountAsync()
    {
        var name = await AccountPicture.GetDisplayNameAsync();
        SetUserName(name);

        var path = AccountPicture.FindPicturePath() ?? await AccountPicture.FetchWithUserApiAsync();
        SetPicture(path);
    }

    /// <summary>Picks up a new account picture the next time the menu opens.</summary>
    private void RefreshPictureIfChanged()
    {
        var path = AccountPicture.FindPicturePath();
        if (path is null) return;
        var stamp = File.GetLastWriteTimeUtc(path);
        if (stamp != _pictureStamp) SetPicture(path);
    }

    private void SetPicture(string? path)
    {
        if (path is null || !File.Exists(path)) return; // PersonPicture shows initials instead
        _pictureStamp = File.GetLastWriteTimeUtc(path);
        Avatar.ProfilePicture = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(path))
        {
            DecodePixelWidth = 128, // 64 px at 200%; plenty, and keeps memory low
        };
    }

    private void Root_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool searching = SearchPanel.Visibility == Visibility.Visible;

        switch (e.Key)
        {
            // Esc ends a group rename, then closes an open folder, before it clears the search or closes the menu.
            case VirtualKey.Escape when _editingSection is { Header: { } editing }:
                CancelGroupRename();
                FocusGroupHeader(editing);
                e.Handled = true;
                break;

            case VirtualKey.Escape when _openFolder is not null:
                CloseFolder();
                e.Handled = true;
                break;

            case VirtualKey.F2 when !searching && PinnedPanel.Visibility == Visibility.Visible:
                e.Handled = RenameFocused();
                break;

            case VirtualKey.Escape:
                if (SearchBox.Text.Length > 0) SearchBox.Text = "";
                else HideMenu();
                e.Handled = true;
                break;

            case VirtualKey.Enter when searching && CommandRunner.IsCommand(SearchBox.Text):
            {
                var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                    .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                    .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                var error = CommandRunner.Run(CommandRunner.CommandText(SearchBox.Text), asAdmin: ctrl && shift);
                if (error is null) HideMenu(); else NoResultsText.Text = error;
                e.Handled = true;
                break;
            }

            // Ctrl+Shift+Enter runs the highlighted app as administrator; Ctrl+Enter opens its (or a file's) location.
            case VirtualKey.Enter when searching && IsKeyDown(VirtualKey.Control):
                ActivateSelected(IsKeyDown(VirtualKey.Control), IsKeyDown(VirtualKey.Shift));
                e.Handled = true;
                break;

            case VirtualKey.Enter when searching:
                ActivateSelected();
                e.Handled = true;
                break;

            case VirtualKey.Down when searching:
                MoveSelection(1);
                e.Handled = true;
                break;

            case VirtualKey.Up when searching:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case VirtualKey.PageDown when searching:
                MoveSelection(PageSize());
                e.Handled = true;
                break;

            case VirtualKey.PageUp when searching:
                MoveSelection(-PageSize());
                e.Handled = true;
                break;

            // Home and End jump through the results; Ctrl+Home and Ctrl+End still move the cursor in the text.
            case VirtualKey.Home when searching && !IsKeyDown(VirtualKey.Control):
                MoveSelection(int.MinValue);
                e.Handled = true;
                break;

            case VirtualKey.End when searching && !IsKeyDown(VirtualKey.Control):
                MoveSelection(int.MaxValue);
                e.Handled = true;
                break;

            // Tab and Shift+Tab step between a row's own action and its second one ("Show in folder"). Focus stays
            // in the search box, so they never wander off into the rest of the menu while results are showing.
            case VirtualKey.Tab when searching && ReferenceEquals(FocusManager.GetFocusedElement(Root.XamlRoot), SearchBox):
                StepAction(back: IsKeyDown(VirtualKey.Shift));
                e.Handled = true;
                break;
        }
    }

    private static bool IsKeyDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    // ---------- Keyboard and mouse selection in search results ----------

    // The highlighted row is remembered as the result itself, so it stays put when rows are added around it or
    // pictures load. Every search list is in SelectionMode.Single, but only one of them has a selection at a time.
    private ListView? _selectedList;
    private object? _selectedItem;
    private bool _navigated; // the arrow keys or the mouse chose a row since the last typing

    private IEnumerable<ListView> SearchLists =>
        [QuickList, GamesList, ResultsList, SystemList, PathsList, ArchiveList, StoreList, BattleNetList, WikiList, WebList];

    /// <summary>Every row the keyboard can reach, top to bottom as they appear. Rows that only show a message are left out.</summary>
    private List<(ListView List, object Item)> NavRows()
    {
        var rows = new List<(ListView List, object Item)>();
        void Add(ListView list, System.Collections.IEnumerable items, Func<object, bool>? usable = null)
        {
            foreach (var item in items)
                if (usable is null || usable(item)) rows.Add((list, item));
        }

        Add(QuickList, _quick, r => r is QuickRow { CopyText: not null } or QuickRow { WebQuery: not null });
        Add(GamesList, _games);
        Add(ResultsList, _results);
        Add(SystemList, _system);
        Add(PathsList, _paths);
        Add(ArchiveList, _archives);
        Add(StoreList, _store);
        Add(BattleNetList, _battleNet);
        Add(WikiList, _wiki);
        Add(WebList, _web, r => r is QuickRow { WebQuery: not null });
        return rows;
    }

    private static int IndexOf(List<(ListView List, object Item)> rows, object? item)
    {
        if (item is null) return -1;
        return rows.FindIndex(r => ReferenceEquals(r.Item, item));
    }

    private void SetSelected(ListView? list, object? item)
    {
        if (_selectedItem is PathEntry old && !ReferenceEquals(old, item)) old.SecondaryActive = false;
        foreach (var other in SearchLists)
            if (!ReferenceEquals(other, list) && other.SelectedItem is not null) other.SelectedItem = null;
        if (list is not null && !ReferenceEquals(list.SelectedItem, item)) list.SelectedItem = item;
        _selectedList = list;
        _selectedItem = item;
    }

    /// <summary>
    /// After the rows change: the top row is highlighted until the user moves; after that the chosen row stays
    /// chosen, and falls back to the top row only if it has gone.
    /// </summary>
    private void EnsureSelection()
    {
        var rows = NavRows();
        if (rows.Count == 0) { SetSelected(null, null); return; }
        int at = IndexOf(rows, _selectedItem);
        if (!_navigated && at != 0)
        {
            SetSelected(rows[0].List, rows[0].Item);
            ResultsScroller.ChangeView(null, 0, null, disableAnimation: true);
        }
        else if (_navigated && at < 0 && _selectedItem is not null)
        {
            SetSelected(rows[0].List, rows[0].Item);
            ScrollSelectedIntoView();
        }
    }

    /// <summary>Down/Up by one, PageDown/PageUp by a screenful, Home/End to the ends (int.MinValue / int.MaxValue).</summary>
    private void MoveSelection(int step)
    {
        var rows = NavRows();
        if (rows.Count == 0) return;
        _navigated = true;
        int at = IndexOf(rows, _selectedItem);
        int next;
        if (step == int.MinValue) next = 0;
        else if (step == int.MaxValue) next = rows.Count - 1;
        else if (Math.Abs(step) == 1)
        {
            // One step wraps round at the bottom; at the top it goes back to the search box (no row highlighted).
            if (at < 0) next = step > 0 ? 0 : rows.Count - 1;
            else if (step > 0) next = at == rows.Count - 1 ? 0 : at + 1;
            else next = at == 0 ? -1 : at - 1;
        }
        else next = Math.Clamp((at < 0 ? (step > 0 ? -1 : rows.Count) : at) + step, 0, rows.Count - 1);

        if (next < 0)
        {
            SetSelected(null, null);
            ResultsScroller.ChangeView(null, 0, null, disableAnimation: true);
            return;
        }
        SetSelected(rows[next].List, rows[next].Item);
        ScrollSelectedIntoView(next == 0);
    }

    private int PageSize() => Math.Max(1, (int)(ResultsScroller.ViewportHeight / 56));

    /// <summary>Tab moves to the row's second action if it has one; Shift+Tab goes back to its main action.</summary>
    private void StepAction(bool back)
    {
        if (_selectedItem is PathEntry entry) entry.SecondaryActive = !back;
    }

    private void ActivateSelected(bool ctrl = false, bool shift = false)
    {
        var rows = NavRows();
        if (rows.Count == 0) return;
        int at = IndexOf(rows, _selectedItem);
        var item = rows[at < 0 ? 0 : at].Item; // nothing highlighted (Up from the top row): Enter takes the best match
        switch (SearchShortcut.For(item, ctrl, shift))
        {
            case EnterAction.RunAsAdministrator:
                Launch((AppEntry)item, asAdmin: true);
                break;
            case EnterAction.OpenFileLocation when item is PathEntry path:
                ShowInFolder(path);
                break;
            case EnterAction.OpenFileLocation:
                var app = (AppEntry)item;
                if (AppLocation.Find(app.Name, app.Id) is { } location)
                {
                    HideMenu();
                    Launcher.ShowInFolder(location);
                }
                break; // a Store app has no file location: nothing to open
            default:
                Activate(item, secondary: item is PathEntry { SecondaryActive: true });
                break;
        }
    }

    /// <summary>Search rows for apps, files and folders say which keyboard shortcuts they take.</summary>
    private void SearchRow_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        var tip = args.Item switch
        {
            AppEntry app => SearchShortcut.AppTooltip(app.Name, hasFileLocation: !AppLocation.IsStoreApp(app.Id)),
            PathEntry path => SearchShortcut.PathTooltip(path.FullPath),
            _ => null,
        };
        if (tip is not null) ToolTipService.SetToolTip(args.ItemContainer, tip);
    }

    /// <summary>What Enter does on a row: the same as clicking it, or its second action after Tab.</summary>
    private void Activate(object item, bool secondary)
    {
        switch (item)
        {
            case AppEntry app: Launch(app); break;
            case GameEntry game: OpenGame(game); break;
            case SystemEntry entry: _ = OpenSystemAsync(entry); break;
            case PathEntry path when secondary: ShowInFolder(path); break;
            case PathEntry path: OpenPath(path); break;
            case ArchiveEntry archive: OpenArchive(archive); break;
            case WikiEntry article: OpenWiki(article); break;
            case QuickRow { CopyText: not null } answer: CopyAnswer(answer); break;
            case QuickRow web: OpenWeb(web); break;
        }
    }

    /// <summary>
    /// Scrolls the results column to the highlighted row. The lists do not scroll by themselves (the whole column
    /// does). The first row of a section brings its heading along, and the very first row shows the column top.
    /// </summary>
    private void ScrollSelectedIntoView(bool veryFirst = false)
    {
        if (_selectedList is not { } list || _selectedItem is null) return;
        if (veryFirst)
        {
            ResultsScroller.ChangeView(null, 0, null, disableAnimation: true);
            return;
        }
        var row = list.ContainerFromItem(_selectedItem) as UIElement;
        if (row is null)
        {
            list.UpdateLayout();
            row = list.ContainerFromItem(_selectedItem) as UIElement;
            if (row is null) return;
        }
        double headingRoom = list.Items.Count > 0 && ReferenceEquals(list.Items[0], _selectedItem) ? 28 : 0;
        row.StartBringIntoView(new BringIntoViewOptions
        {
            AnimationDesired = false,
            TargetRect = new Windows.Foundation.Rect(0, -headingRoom, row.ActualSize.X, row.ActualSize.Y + headingRoom),
        });
    }

    /// <summary>Hovering a row highlights it, so the mouse and the keyboard share one highlight.</summary>
    private void Results_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is not ListViewItem container) continue;
            if (ItemsControl.ItemsControlFromItemContainer(container) is not ListView list) return;
            var item = list.ItemFromContainer(container);
            if (item is null || ReferenceEquals(item, _selectedItem)) return;
            if (!NavRows().Any(r => ReferenceEquals(r.Item, item))) return; // a message row: nothing to select
            _navigated = true;
            SetSelected(list, item);
            return;
        }
    }

    /// <summary>"All apps ›" shows the A–Z list; "‹ Back" returns to the pinned apps.</summary>
    private void ViewToggle_Click(object sender, RoutedEventArgs e)
    {
        if (SearchBox.Text.Trim().Length > 0) return;
        _showingAllApps = !_showingAllApps;
        AllAppsZoom.IsZoomedInViewActive = true; // always open at the apps, not the letters
        ShowPanel(_showingAllApps ? AllAppsZoom : PinnedPanel);
    }

    // ---------- Launching ----------

    private void Launch(AppEntry app, bool asAdmin = false)
    {
        HideMenu();
        Launcher.OpenApp(app, asAdmin);
        AppUsage.Record(app.Id);
    }

    private void App_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppEntry app) Launch(app);
    }

    private void Recent_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not RecentItem item) return;
        HideMenu();
        Launcher.Open(item.LinkPath);
    }

    private void Item_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not AppEntry app) return;
        AppMenu(app).ShowAt(element, e.GetPosition(element));
        e.Handled = true;
    }

    /// <summary>
    /// An app's right-click menu, the same in Pinned, All apps and search: Open, Run as administrator, Open file
    /// location (when Porta can find it), Pin to or Unpin from Porta, Hide from All apps, and Uninstall (Windows' own
    /// Installed apps page; Porta never uninstalls anything itself). Windows lets no other program pin to the taskbar
    /// or open another app's own settings page, so those aren't offered.
    /// </summary>
    private MenuFlyout AppMenu(AppEntry app)
    {
        var open = new MenuFlyoutItem { Text = "Open", Icon = new FontIcon { Glyph = "\uE8A7" } };
        open.Click += (_, _) => Launch(app);

        var admin = new MenuFlyoutItem { Text = "Run as administrator", Icon = new FontIcon { Glyph = "\uE7EF" } };
        admin.Click += (_, _) => Launch(app, asAdmin: true);

        bool pinned = App.Settings.IsPinned(app.Id);
        var pin = new MenuFlyoutItem
        {
            Text = pinned ? "Unpin from Porta" : "Pin to Porta",
            Icon = new FontIcon { Glyph = pinned ? "\uE77A" : "\uE718" },
            Tag = PinItemTag,
        };
        pin.Click += (_, _) =>
        {
            if (pinned) App.Settings.Unpin(app.Id); else App.Settings.Pin(app.Id);
            RebuildPinned();
        };

        bool hidden = App.Settings.IsHidden(app.Id);
        var hide = new MenuFlyoutItem
        {
            Text = hidden ? "Show in All apps" : "Hide from All apps",
            Icon = new FontIcon { Glyph = hidden ? "\uE7B3" : "\uED1A" },
        };
        hide.Click += (_, _) =>
        {
            App.Settings.SetHidden(app.Id, !hidden);
            RebuildAllApps();
        };

        var uninstall = new MenuFlyoutItem { Text = "Uninstall", Icon = new FontIcon { Glyph = "\uE74D" } };
        uninstall.Click += (_, _) =>
        {
            HideMenu();
            Launcher.OpenUninstallPage();
        };

        var menu = new MenuFlyout();
        menu.Items.Add(open);
        menu.Items.Add(admin);
        if (AppLocation.Find(app.Name, app.Id) is { } location)
        {
            var folder = new MenuFlyoutItem { Text = "Open file location", Icon = new FontIcon { Glyph = "\uED43" } };
            folder.Click += (_, _) =>
            {
                HideMenu();
                Launcher.ShowInFolder(location);
            };
            menu.Items.Add(folder);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(pin);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(hide);
        menu.Items.Add(uninstall);
        return menu;
    }

    /// <summary>Marks the Pin/Unpin item, so a pin's menu can put its folder items just after it.</summary>
    private const string PinItemTag = "pin";

    // ---------- Right-hand panel ----------

    // These also fire while InitializeComponent builds the controls (the opacity slider's Minimum="5" moves its
    // value off 0), before the glass exists; that crashed 0.3.7-0.3.9 at startup. The constructor sets them from
    // settings once the glass is made.

    /// <summary>Live preview while adjusting acrylic; preferences are saved when the flyout closes.</summary>
    private void GlassOpacitySlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_backdrop is not null) _backdrop.TintOpacity = (int)e.NewValue;
        if (_clearBackdrop is not null) _clearBackdrop.TintOpacity = (int)e.NewValue;
        ApplyReadableGlass();
    }

    private void GlassBlurToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_backdrop is null || _clearBackdrop is null) return;
        SystemBackdrop = GlassBlurToggle.IsOn ? _backdrop : _clearBackdrop;
        ApplyReadableGlass(); // the two kinds of glass cover differently at the same opacity
    }

    /// <summary>
    /// Saved at once. Turning it off goes back to the chosen look straight away; turning it on takes effect the next
    /// time the menu opens, because the screen can only be read while the menu is hidden.
    /// </summary>
    private void KeepReadableToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (App.Settings.Current.KeepTextReadable == KeepReadableToggle.IsOn) return;
        App.Settings.Current.KeepTextReadable = KeepReadableToggle.IsOn;
        App.Settings.Save();
        if (!KeepReadableToggle.IsOn) { _behind = null; _behindUnread = false; }
        ApplyReadableGlass();
    }

    private void GlassTintPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_backdrop is not null && GlassTintPicker.SelectedItem is ComboBoxItem item && item.Content is string tint)
        {
            _backdrop.Tint = tint;
            if (_clearBackdrop is not null) _clearBackdrop.Tint = tint;
            ApplyReadableGlass();
            ApplyWindowsUpdateRow(); // the badge's ring is the glass's colour
        }
    }

    private static int TintIndex(string? tint) => tint switch
    {
        "Slate" => 1, "Plum" => 2, "Warm" => 3, "Frost" => 4, "Wallpaper" => 5, _ => 0
    };

    /// <summary>Restores the shipped acrylic defaults; the existing change handlers update the live preview.</summary>
    private void ResetGlassAppearance_Click(object sender, RoutedEventArgs e)
    {
        ModePicker.SelectedIndex = ThemeChoice.ToPicker("System"); // saved by its handler
        GlassOpacitySlider.Value = PortaSettings.DefaultGlassOpacity;
        GlassTintPicker.SelectedIndex = TintIndex(PortaSettings.DefaultGlassTint);
        GlassBlurToggle.IsOn = true;
        KeepReadableToggle.IsOn = true; // saved by its Toggled handler
        ColoredIconsToggle.IsOn = true; // likewise
        ShowSleepToggle.IsOn = true; // saved by its Toggled handler
        ShowRecentPreviewsToggle.IsOn = true; // likewise
        ShowWindowsUpdateStatusToggle.IsOn = true; // likewise
        ShowWeatherToggle.IsOn = true; // likewise; the ZIP code or city is kept
        WeatherWarningsToggle.IsOn = true; // likewise
        App.Settings.Current.WeatherCelsius = null; // back to the region's unit
        App.Settings.Save();
        WeatherUnitPicker.SelectedIndex = WeatherUnit == TemperatureUnit.Celsius ? 1 : 0;
    }

    private void GlassFlyout_Closed(object sender, object e)
    {
        var current = App.Settings.Current;
        bool changed = current.GlassOpacity != _backdrop.TintOpacity ||
                       current.GlassTint != _backdrop.Tint ||
                       current.GlassBlur != GlassBlurToggle.IsOn;
        current.GlassBlur = GlassBlurToggle.IsOn;
        current.GlassOpacity = _backdrop.TintOpacity;
        current.GlassTint = _backdrop.Tint;
        if (changed) App.Settings.Save();
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        HideMenu();
        Launcher.OpenFolder((string)((Button)sender).Tag);
    }

    private void WindowsSettings_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.Open("ms-settings:"); }
    private void ControlPanel_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.Open("control.exe"); }
    private void Run_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.ShowRunDialog(); }
    private void Lock_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.Lock(); }
    private void Sleep_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.Sleep(); }
    private void SignOut_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.SignOut(); }

    // ---------- Account menu (the profile photo) ----------

    /// <summary>Sign out from the account menu asks first, since open apps close.</summary>
    private async void AccountSignOut_Click(object sender, RoutedEventArgs e)
    {
        if (_confirmDialog is not null) return;
        _confirmDialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = "Sign out now?",
            Content = "Save your work first. Open apps will close.",
            PrimaryButtonText = "Sign out",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        var answer = await _confirmDialog.ShowAsync();
        _confirmDialog = null;
        if (answer != ContentDialogResult.Primary) return;
        HideMenu();
        Launcher.SignOut();
    }

    private void SwitchUser_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.SwitchUser(); }

    private void AccountSettings_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.OpenAccountSettings(); }
    private void Restart_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.Restart(); }
    private void ShutDown_Click(object sender, RoutedEventArgs e) { HideMenu(); Launcher.ShutDown(); }
}
