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
    private KeyboardHook? _hook;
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
        Log.Write($"Porta {typeof(App).Assembly.GetName().Version?.ToString(3)} started from {AppContext.BaseDirectory}");
        try { PortaSearchProtocol.Register(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        { Log.Write("couldn't register its search URI: " + ex.Message); }

        Settings.Load();
        ApplyExplorerContextMenuSetting();
        if (Settings.Current.StartAtSignIn is null && Settings.LoadedExistingFile)
        {
            StartupNoticePending = true;
            Settings.Current.StartAtSignIn = true;
            Settings.Save();
        }
        ApplyStartAtSignIn();
        UiDispatcher = DispatcherQueue.GetForCurrentThread();
        Interop.Native.GetCursorPos(out var pointer);
        Icons = new IconLoader(UiDispatcher, Interop.Native.ScaleAtPoint(pointer));
        Icons.ScaleChanged += () => { if (Catalog.IsLoaded) Catalog.RequestIcons(); };

        // Without its window Porta can't work: say why in porta.log and quit before taking the Win key,
        // so the normal Start menu keeps working.
        try { _menu = new MenuWindow(); }
#pragma warning disable CA1031 // any failure here, reported with its cause, beats an unexplained crash
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Write("couldn't build the menu window, Porta is closing: " + ex);
            Exit();
            return;
        }

        _hook = new KeyboardHook();
        _hook.WinKeyTapped += () => _menu.DispatcherQueue.TryEnqueue(() =>
        {
            if (Settings.Current.OpenWithWinKey) _menu.Toggle();
        });
        _hook.ShouldIntercept = () => Settings.Current.OpenWithWinKey;
        _hook.Install();
        // Windows drops the hook when the process ends however it ends; this also releases it on a normal exit path.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _hook?.Dispose();

        _startButton.StartClicked += () => _menu.DispatcherQueue.TryEnqueue(() => _menu.Toggle(fromMouse: true)); // same guard as the tray icon: the click may already have closed it
        Settings.Restored += () => _menu.DispatcherQueue.TryEnqueue(ApplyStartButtonSetting);
        Settings.Restored += () =>
        {
            Settings.Current.StartAtSignIn ??= true; // a backup from before the switch existed: an existing setup
            Settings.Save();
            ApplyStartAtSignIn();
        };
        Settings.Restored += ApplyExplorerContextMenuSetting;
        ApplyStartButtonSetting();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _startButton.Dispose();

        CreateTrayIcon();

        // An error here would skip OnUnhandledException (it comes back through the dispatcher) and close Porta.
        // Without the app list the menu still opens, with pins, search and power.
        try { await Catalog.LoadAsync(); }
#pragma warning disable CA1031 // logged; one missing list must not end Porta
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Write("couldn't read the installed apps: " + ex);
        }
        Games.RefreshIfStale(Catalog.Apps);
        if (InitialSearchQuery is { Length: > 0 } query)
        {
            InitialSearchQuery = null;
            _menu.ShowMenu(query);
        }
    }

    /// <summary>
    /// Every start re-points the sign-in entry at this exe (Integra puts each version in its own folder), or removes it
    /// when switched off. Not yet answered (a new copy): nothing is written until the question in the menu is answered.
    /// </summary>
    public static void ApplyStartAtSignIn()
    {
        if (Settings.Current.StartAtSignIn is bool on) StartupRegistration.Apply(on);
    }

    /// <summary>Installs the Start button hook, or removes it completely, to match "Open Porta from the Start button".</summary>
    public static void ApplyStartButtonSetting()
    {
        var hook = _current?._startButton;
        if (hook is null) return;
        if (Settings.Current.OpenFromStartButton) hook.Start(); else hook.Stop();
    }

    /// <summary>Registers or removes the per-user File Explorer search commands.</summary>
    public static void ApplyExplorerContextMenuSetting() =>
        ExplorerContextMenuRegistration.Apply(Settings.Current.SearchExplorerContextMenu);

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
        _tray.ForceCreate();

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
        if (_menu is null) return;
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

    private async Task RestoreSettingsAsync()
    {
        if (_menu is null) return;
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
        _hook?.Dispose();
        _tray?.Dispose();
        Exit();
    }
}
