using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using Microsoft.UI.Xaml.Media.Imaging;
using Porta.Interop;
using Porta.Services;

namespace Porta;

public partial class App : Application
{
    public static SettingsStore Settings { get; } = new();
    public static AppCatalog Catalog { get; } = new();
    public static IconLoader Icons { get; private set; } = null!;
    public static DispatcherQueue UiDispatcher { get; private set; } = null!;
    public static Services.Games.GameLibrary Games { get; } = new();

    /// <summary>Optional query supplied by another Stirling app through the local search URI.</summary>
    public static string? InitialSearchQuery { get; set; }

    /// <summary>Where "Buy me a coffee" links go, in the tray menu and (from milestone 2) Settings › About.</summary>
    public const string DonateUrl = "https://buymeacoffee.com/stephenstirling";

    private static App? _current;
    private MenuWindow? _menu;
    private readonly StartButtonHook _startButton = new();
    private TaskbarIcon? _tray;
    private Windows.UI.ViewManagement.UISettings? _uiSettings; // kept alive so theme-change events keep firing

    public App()
    {
        InitializeComponent();
        _current = this;
        // Porta lives in the background; hiding the menu must not quit the app.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += OnUnhandledException;
        // An error on a background thread ends Porta whatever is done here; at least porta.log says why.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("unexpected error in the background, Porta is closing: " + e.ExceptionObject);
    }

    /// <summary>
    /// An error nothing else caught, from an event handler or callback on the UI thread (a slider, the glass, a
    /// settings switch): log it and keep running, so one part going wrong can't close Porta and leave the Win key dead.
    /// </summary>
    private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        Log.Write("unexpected error, Porta kept running: " + (e.Exception?.ToString() ?? e.Message));
        e.Handled = true;
    }

    /// <summary>Settings from an older Porta just had "Start Porta when I sign in" switched on: say so once in the menu.</summary>
    public static bool StartupNoticePending { get; set; }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Program.Main has read the settings and taken the Win key. First what the menu needs, then the rest.
        StartTimes.Mark("Windows UI loaded");
        try { BuildMenu(); }
#pragma warning disable CA1031 // any failure here, reported with its cause, beats an unexplained crash
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Without its window Porta can't work: say why in porta.log, give the Win key back and quit, so the normal
            // Start menu works.
            Log.Write("couldn't build the menu window, Porta is closing: " + ex);
            WinKey.Release();
            Exit();
            return;
        }

        bool tapWaiting = WinKey.MenuReady(() => _menu!.DispatcherQueue.TryEnqueue(() =>
        {
            if (Settings.Current.OpenWithWinKey) _menu.Toggle();
        }));
        StartTimes.Mark("menu ready, the Win key opens it");
        if (tapWaiting) UiDispatcher.TryEnqueue(() =>
        {
            _menu!.ShowMenu();
            StartTimes.Mark("menu opened: Win was pressed while Porta was loading");
        });

        _startButton.MenuVisible = () => _menu!.IsOpen;
        _menu!.ClosedOnPurpose += _startButton.Guard.ClosedOnPurpose;
        _startButton.StartClicked += OnStartClicked;
        Settings.Restored += () => _menu!.DispatcherQueue.TryEnqueue(ApplyStartButtonSetting);
        Settings.Restored += () =>
        {
            Settings.Current.StartAtSignIn ??= true; // a backup from before the switch existed: an existing setup
            Settings.Save();
            ApplyStartAtSignIn();
            _ = SyncSignInTaskAsync(askedByUser: true);
        };
        Settings.Restored += ApplyExplorerContextMenuSetting;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _startButton.Dispose();
        LaterStep("Start button hook", ApplyStartButtonSetting);

        await UiIdleAsync(); // a menu that is opening goes first
        // The sign-in task starts Porta before Explorer: no taskbar to put an icon in yet, and no complete app list.
        await TaskbarReadyAsync();
        // The app list is read on its own thread, so it starts now and the rest is done meanwhile.
        // First in line: Quick access, read next by the same thread, can hold folders on a sleeping network drive.
        var apps = Catalog.LoadAsync();
        LaterStep("recent files for search", () => { if (Settings.Current.SearchRecentFiles) RecentItems.Enable(); });
        Task recentRead = Task.CompletedTask;
        if (Settings.Current is { ShowRecent: true, ShowRecentPreviews: true, RecentPictureGrid: true }) recentRead = RecentFiles.Warm();
        LaterStep("recent pictures", () => _menu!.WatchRecent(recentRead));
        LaterStep("tray icon", CreateTrayIcon);
        LaterStep("search link and Explorer search entry", ApplyExplorerContextMenuSetting);
        LaterStep("sign-in entry", ApplyStartAtSignIn);
        _ = SyncSignInTaskAsync(askedByUser: false);

        // An error here would skip OnUnhandledException (it comes back through the dispatcher) and close Porta.
        // Without the app list the menu still opens, with pins, search and power.
        try
        {
            await apps;
            StartTimes.Mark($"app list read ({Catalog.Apps.Count} apps)");
        }
#pragma warning disable CA1031 // logged; one missing list must not end Porta
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Write("couldn't read the installed apps: " + ex);
        }
        Games.RefreshIfStale(Catalog.Apps);
        StartTimes.Mark("games search started; weather and update checks wait for the first opening");
        if (InitialSearchQuery is { Length: > 0 } query)
        {
            InitialSearchQuery = null;
            _menu!.ShowMenu(query);
        }
    }

    /// <summary>On the hook's thread, which holds the mouse up: only hands the work on.</summary>
    private void OnStartClicked(StartButtonHook.StartClick click)
    {
        var guard = _startButton.Guard;
        _ = Task.Run(() => WatchStartClickAsync(click.Id));
        _menu!.DispatcherQueue.TryEnqueue(() =>
        {
            if (guard.StillWanted(click.Id)) guard.Handled(click.Id, opens: _menu.ToggleFromStart(click.Time, click.Touch));
        });
    }

    /// <summary>The safety net: a click on Start that Porta kept must open the menu, or the next one goes to Windows.</summary>
    private async Task WatchStartClickAsync(int click)
    {
        var guard = _startButton.Guard;
        Log.Write("Start clicked");
        await Task.Delay(StartClickGuard.Limit).ConfigureAwait(false);
        if (guard.Check(click, _menu!.IsOpen)) return;

        Log.Write($"Start clicked, but the menu isn't open after {StartClickGuard.Limit.TotalMilliseconds:0} ms: opening it again");
        _menu.DispatcherQueue.TryEnqueue(() =>
        {
            if (guard.IsLatest(click) && !_menu.IsOpen) _menu.ShowMenu();
        });
        await Task.Delay(StartClickGuard.Limit).ConfigureAwait(false);
        if (!guard.Check(click, _menu.IsOpen)) Log.Write("the menu still isn't open: the next click on Start goes to Windows");
    }

    /// <summary>Only what the first menu needs.</summary>
    private void BuildMenu()
    {
        if (Settings.Current.StartAtSignIn is null && Settings.LoadedExistingFile)
        {
            StartupNoticePending = true;
            Settings.Current.StartAtSignIn = true;
            Settings.Save();
        }
        UiDispatcher = DispatcherQueue.GetForCurrentThread();
        Interop.Native.GetCursorPos(out var pointer);
        Icons = new IconLoader(UiDispatcher, Interop.Native.ScaleAtPoint(pointer));
        Icons.ScaleChanged += () => { if (Catalog.IsLoaded) Catalog.RequestIcons(); };
        Catalog.Preload(PinCache.Current.Read());
        _menu = new MenuWindow();
    }

    /// <summary>Something the menu works without: when it fails, porta.log says so and the other steps go on.</summary>
    private static void LaterStep(string name, Action step)
    {
        try
        {
            step();
            StartTimes.Mark(name);
        }
#pragma warning disable CA1031 // logged; one missing extra must not stop the others
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Write($"couldn't set up the {name}: {ex}");
        }
    }

    /// <summary>Completes when the UI thread has nothing more urgent to do.</summary>
    private static Task UiIdleAsync()
    {
        var idle = new TaskCompletionSource();
        if (!UiDispatcher.TryEnqueue(DispatcherQueuePriority.Low, idle.SetResult)) idle.SetResult();
        return idle.Task;
    }

    /// <summary>
    /// Every start re-points the sign-in entry at this exe (Integra puts each version in its own folder), or removes it
    /// when switched off. Not yet answered (a new copy): nothing is written until the question in the menu is answered.
    /// </summary>
    public static void ApplyStartAtSignIn()
    {
        if (Settings.Temporary) return;
        if (Settings.Current.StartAtSignIn is bool on) StartupRegistration.Apply(on);
    }

    /// <summary>Whether the sign-in task may start Porta, by Porta's settings and Windows' Startup switch.</summary>
    public static bool EarlyStartWanted() =>
        SignInTask.Wanted(Settings.Current.StartAtSignIn, Settings.Current.StartEarly, StartupRegistration.IsTurnedOffInWindows());

    /// <summary>Creates, renews or removes the sign-in task in the background. Null when done, otherwise what to tell the user.</summary>
    public static Task<string?> SyncSignInTaskAsync(bool askedByUser) => Settings.Temporary
        ? Task.FromResult<string?>(askedByUser ? SettingsStore.NotNow : null)
        : Sta.Shell(() => SignInTask.Sync(EarlyStartWanted, askedByUser)); // "dynamic" COM, so on that one thread

    /// <summary>Completes when Explorer's taskbar exists: at once, except right after sign-in. After a minute Porta goes on without it.</summary>
    private static async Task TaskbarReadyAsync()
    {
        if (Interop.Native.TaskbarExists()) return;
        for (int i = 0; i < 240 && !Interop.Native.TaskbarExists(); i++) await Task.Delay(250);
        await Task.Delay(500); // it takes icons a moment after it appears
        StartTimes.Mark("taskbar there");
    }

    /// <summary>Installs the Start button hook, or removes it completely, to match "Open Porta from the Start button".</summary>
    public static void ApplyStartButtonSetting()
    {
        var hook = _current?._startButton;
        if (hook is null) return;
        if (Settings.Current.OpenFromStartButton) hook.Start(); else hook.Stop();
    }

    /// <summary>The search link, and the File Explorer search commands or their removal. Only the installed copy changes them.</summary>
    public static void ApplyExplorerContextMenuSetting()
    {
        if (!Settings.Temporary) WindowsLinks.Apply(Settings.Current.SearchExplorerContextMenu);
    }

    /// <summary>Called when the user starts Porta again while it is already running.</summary>
    public static void ShowMenuFromAnotherLaunch(AppActivationArguments activation)
    {
        var query = PortaSearchProtocol.QueryFromActivation(activation);
        _current?._menu?.DispatcherQueue.TryEnqueue(() => _current._menu?.ShowMenu(query));
    }

    private void CreateTrayIcon()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem { Text = "Open Porta", Command = new RelayCommand(() => _menu?.ShowMenu()) });
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Back up settings…", Command = new RelayCommand(() => _ = BackUpSettingsAsync()) });
        menu.Items.Add(new MenuFlyoutItem { Text = "Restore settings…", Command = new RelayCommand(() => _ = RestoreSettingsAsync()) });
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem
        {
            Text = "Buy me a coffee",
            Command = new RelayCommand(() => Launcher.Open(DonateUrl)),
        });
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Exit Porta", Command = new RelayCommand(ExitPorta) });

        _tray = new TaskbarIcon
        {
            ToolTipText = PortaVersion.Line,
            IconSource = TrayIconForTheme(),
            LeftClickCommand = new RelayCommand(() => _menu?.Toggle(fromMouse: true)),
            NoLeftClickDelay = true,
            ContextMenuMode = ContextMenuMode.PopupMenu,
            ContextFlyout = menu,
        };
        // Not in efficiency mode, the library's default: that gives Porta, and every app started from the menu, Windows'
        // lowest priority, so the menu would come last whenever the PC is busy.
        _tray.ForceCreate(enablesEfficiencyMode: false);

        // The tray icon is single-colour: white on a dark taskbar, black on a light one.
        _uiSettings = new Windows.UI.ViewManagement.UISettings();
        _uiSettings.ColorValuesChanged += (_, _) => _menu?.DispatcherQueue.TryEnqueue(() =>
        {
            if (_tray is not null) _tray.IconSource = TrayIconForTheme();
        });
    }

    private static BitmapImage TrayIconForTheme()
    {
        var file = TaskbarIsLight() ? "PortaTrayBlack.ico" : "PortaTrayWhite.ico";
        return new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", file)));
    }

    /// <summary>The taskbar follows Windows mode (not app mode), stored per user in the registry.</summary>
    private static bool TaskbarIsLight()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
    }

    // ---------- Backup and restore (moves to Settings › General once that window exists) ----------

    private async Task BackUpSettingsAsync()
    {
        if (_menu is null || NotWithoutSettings()) return;
        var picker = new Windows.Storage.Pickers.FileSavePicker
        {
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"Porta settings {DateTime.Now:yyyy-MM-dd}",
        };
        picker.FileTypeChoices.Add("Porta settings backup", [".portabackup"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _menu.Hwnd);

        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            Settings.ExportTo(file.Path);
            Notify("Settings backed up", file.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("Couldn't back up settings", ex.Message);
        }
    }

    /// <summary>Started without the user's settings: a backup would hold the standard ones, and a restore would replace the user's own.</summary>
    private bool NotWithoutSettings()
    {
        if (Settings.Temporary) Notify("Not available right now", SettingsStore.NotNow);
        return Settings.Temporary;
    }

    private async Task RestoreSettingsAsync()
    {
        if (_menu is null || NotWithoutSettings()) return;
        var picker = new Windows.Storage.Pickers.FileOpenPicker
        {
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeFilter.Add(".portabackup");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _menu.Hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        try
        {
            Settings.ImportFrom(file.Path);
            Notify("Settings restored", "Your previous settings were kept as settings.before-restore.json.");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Notify("Couldn't restore settings", ex.Message);
        }
    }

    private void Notify(string title, string message) =>
        _tray?.ShowNotification(title, message);

    /// <summary>Closes Porta (UI thread). Used by `Porta.exe --quit`.</summary>
    public static void Quit() => _current?.ExitPorta();

    private void ExitPorta()
    {
        WinKey.Release();
        _startButton.Dispose(); // now, not when the process ends: a closing Porta must not keep clicks it can't answer
        _tray?.Dispose();
        CrashWatch.Stop(); // Exit means exit
        Exit();
    }
}
