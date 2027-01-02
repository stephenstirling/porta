using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Porta.Models;
using Porta.Services;
using Rect = Windows.Foundation.Rect;

namespace Porta.Tests;

/// <summary>
/// Opens the real menu window with made-up recent files and measures the picture grid. The window is the point: inside the
/// frame Windows puts around it there is less room than the menu's 700, which a plain 700 wide test area doesn't show.
/// </summary>
internal sealed partial class MenuGridCheck : App
{
    public const string Mode = "PORTA_LAYOUT_MENU", Done = "measured the menu";
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static readonly string Folder = Environment.GetEnvironmentVariable(LayoutCheck.ReportFolder)!;
    private readonly float _scale = float.Parse(Environment.GetEnvironmentVariable(LayoutCheck.ScreenScale)!, CultureInfo.InvariantCulture);
    private MenuWindow _menu = null!;
    private Grid _root = null!;

    public static void Start()
    {
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(p =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                _ = new MenuGridCheck();
            });
        }
        catch (Exception ex) { Say(ex.ToString()); }
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { await Measure(); Say(Done); }
        catch (Exception ex) { Say(ex.ToString()); }
        Environment.Exit(0);
    }

    private static void Say(string line) => File.AppendAllText(Path.Combine(Folder, "report.txt"), line + "\n");
    private T Part<T>(string name) => (T)typeof(MenuWindow).GetField(name, Any)!.GetValue(_menu)!;

    private async Task Measure()
    {
        // Nothing here may reach the settings or the recent files of a Porta that is used on this PC.
        typeof(SettingsStore).GetField("_folder", Any)!.SetValue(Settings, Folder);
        (Settings.Current.ShowWeather, Settings.Current.ShowRecent, Settings.Current.ShowRecentPreviews, Settings.Current.RecentPictureGrid) = (false, true, true, true);
        MakeRecent();
        MakeApps();
        typeof(App).GetMethod("BuildMenu", Any)!.Invoke(this, null);
        _menu = (MenuWindow)typeof(App).GetField("_menu", Any)!.GetValue(this)!;
        _root = Part<Grid>("Root");
        await RecentFiles.Warm();
        await BeforeTheListIsRead();
        _menu.AppWindow.MoveAndResize(new(0, 0, MenuLayout.MenuWidth, MenuLayout.MenuHeight));
        _menu.AppWindow.Show(false);
        await Task.Delay(800);
        var inside = _menu.AppWindow.ClientSize;
        if (inside.Width >= MenuLayout.MenuWidth) Say($"the window has no frame here ({inside.Width} inside), so this measures nothing new");

        DesktopWindowXamlSource? screen = null;
        if (_scale != 1)
        {
            _menu.Content = null;
            screen = new DesktopWindowXamlSource();
            screen.Initialize(_menu.AppWindow.Id);
            screen.SiteBridge.OverrideScale = _scale;
            screen.Content = _root;
            screen.SiteBridge.Show();
        }
        int frame = MenuLayout.MenuHeight - inside.Height;
        if (screen is not null) _resize = h => screen.SiteBridge.MoveAndResize(new(0, 0, (int)(inside.Width * _scale), (int)(h * _scale)));
        else _resize = h => _menu.AppWindow.Resize(new(MenuLayout.MenuWidth, h + frame));
        foreach (int narrower in new[] { 0, 7, 24 })
        {
            if (screen is not null) screen.SiteBridge.MoveAndResize(new(0, 0, (int)((inside.Width - narrower) * _scale), (int)(inside.Height * _scale)));
            else _menu.AppWindow.Resize(new(MenuLayout.MenuWidth - narrower, MenuLayout.MenuHeight));
            await Task.Delay(300);
            typeof(MenuWindow).GetMethod("RefreshRecent", Any)!.Invoke(_menu, null);
            await Look($"{narrower} narrower");
        }

        await NoticeWithoutRecent(inside.Height);

        // A file is opened while Porta runs: Windows adds its shortcut, and tells Porta on another thread. An error there ends Porta.
        typeof(MenuWindow).GetMethod("WatchRecent", Any)!.Invoke(_menu, [Task.CompletedTask]);
        for (int i = 0; i < 10; i++)
        {
            File.WriteAllText(Path.Combine(RecentFiles.Folder, $"Opened now {i}.txt.lnk"), "x");
            await Task.Delay(150);
        }
    }

    /// <summary>With Recent files off, Pinned must follow when the menu gets lower: a notice under the pins was below the menu's edge.</summary>
    private async Task NoticeWithoutRecent(int height)
    {
        Settings.Current.ShowRecent = false;
        typeof(MenuWindow).GetMethod("RefreshRecent", Any)!.Invoke(_menu, null);
        _resize(height + 300);
        await Task.Delay(400);
        _resize(height);
        var notice = Part<InfoBar>("SettingsInfoBar");
        (notice.Title, notice.Message) = MenuWindow.SettingsNotice(true, false, null)!.Value;
        notice.IsOpen = true;
        string problem = "";
        for (int look = 0; look < 6; look++)
        {
            await Task.Delay(100 + 200 * look);
            _root.UpdateLayout();
            var at = notice.TransformToVisual(_root).TransformBounds(new Rect(0, 0, notice.ActualWidth, notice.ActualHeight));
            problem = at.Height > 40 && at.Bottom <= _root.ActualHeight ? "" : $"the notice is at {at.Top:0} to {at.Bottom:0} in a menu {_root.ActualHeight:0} high";
            if (problem.Length == 0) break;
        }
        if (problem.Length > 0) Say("without Recent files: " + problem);
        await Look("notice", measure: false);
        notice.IsOpen = false;
        Settings.Current.ShowRecent = true;
        typeof(MenuWindow).GetMethod("RefreshRecent", Any)!.Invoke(_menu, null);
    }

    private Action<int> _resize = _ => { };

    /// <summary>The menu right after a start: Windows hasn't listed the apps, and only the cache knows the pins.</summary>
    private async Task BeforeTheListIsRead()
    {
        _menu.AppWindow.MoveAndResize(new(0, 0, MenuLayout.MenuWidth, MenuLayout.MenuHeight));
        _menu.AppWindow.Show(false);
        await Task.Delay(300);
        var sections = Part<System.Collections.ObjectModel.ObservableCollection<PinSection>>("_sections");
        List<PinTile> Tiles() => sections.SelectMany(s => s.Tiles).ToList();
        var saved = Tiles();
        if (Catalog.IsLoaded) Say("the app list was there already, so this shows nothing");
        if (!saved.Select(t => t.Name).SequenceEqual(Names.Take(5))) Say("before the app list: pins " + string.Join(", ", saved.Select(t => t.Name)));
        if (saved.Count > 0 && saved[0].App?.Icon is null) Say("before the app list: a pin without its saved icon");
        var loading = Part<TextBlock>("PinsLoading");
        if (loading.Visibility == Visibility.Visible) Say("it says the apps are loading while pins show");
        if (!Part<System.Collections.ObjectModel.ObservableCollection<RecentApp>>("_recentApps").Any(a => a.Name == "Maps")) Say("before the app list: the saved recent app is missing");

        // No pin known yet: it says so, and the line has room.
        var pins = Settings.ActiveProfile.Pins.ToList();
        Settings.ActiveProfile.Pins.Clear();
        Settings.ActiveProfile.Pins.Add(new PinItem { Kind = "App", AppId = "Sample.Unknown" });
        typeof(MenuWindow).GetMethod("RebuildPinned", Any)!.Invoke(_menu, null);
        _root.UpdateLayout();
        if (loading.Visibility != Visibility.Visible || Part<ScrollViewer>("PinnedScroller").ActualHeight < loading.ActualHeight) Say("an empty Pinned says nothing while the apps load");
        Settings.ActiveProfile.Pins.Clear();
        Settings.ActiveProfile.Pins.AddRange(pins);
        typeof(MenuWindow).GetMethod("RebuildPinned", Any)!.Invoke(_menu, null);

        // The list arrives, with the sixth pin: the apps that were showing keep their icons.
        saved = Tiles();
        Catalog.Use(Names.Select(n => new AppEntry { Name = n, Id = IdOf(n) }));
        var after = Tiles();
        if (!after.Select(t => t.Name).SequenceEqual(Names.Take(6))) Say("after the app list: pins " + string.Join(", ", after.Select(t => t.Name)));
        if (saved.Zip(after).Any(t => t.First.App != t.Second.App)) Say("the app list replaced pins that were showing");
        if (!Settings.ActiveProfile.Pins.SequenceEqual(pins)) Say("the pins in the settings changed");
        if (loading.Visibility == Visibility.Visible) Say("it still says the apps are loading");
    }

    private async Task Look(string at, bool measure = true)
    {
        List<string> problems = [];
        for (int look = 0; measure && look < 6; look++) // a slow PC may still be moving things into place
        {
            await Task.Delay(100 + 200 * look);
            _root.UpdateLayout();
            problems = Problems();
            if (problems.Count == 0) break;
        }
        foreach (var problem in problems) Say($"{at}: {problem}");
        if (Environment.GetEnvironmentVariable("PORTA_LAYOUT_PICTURES") is not { } pictures) return;
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(_root);
        await File.WriteAllBytesAsync(Path.Combine(pictures, $"menu-{_scale * 100:0}-{at}_{bitmap.PixelWidth}x{bitmap.PixelHeight}.bgra"), (await bitmap.GetPixelsAsync()).ToArray());
    }

    private List<string> Problems()
    {
        var problems = new List<string>();
        var (grid, list, panel) = (Part<GridView>("RecentTiles"), Part<ListView>("RecentList"), Part<Grid>("PinnedPanel"));
        Rect At(FrameworkElement e) => e.TransformToVisual(panel).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        var tiles = Inside(grid).OfType<GridViewItem>().Select(At).ToList();
        var rows = tiles.GroupBy(t => Math.Round(t.Top)).OrderBy(g => g.Key).ToList();
        if (!rows.Select(r => r.Count()).SequenceEqual([4, 4])) problems.Add($"rows of {string.Join(" and ", rows.Select(r => r.Count()))}, not two of 4, in a panel {panel.ActualWidth:0.##} wide");
        if (tiles.Count == 0) return problems;
        double strip = panel.ActualWidth - tiles.Max(t => t.Right);
        if (strip is < -0.5 or > 4) problems.Add($"{strip:0.##} left over on the right");
        if (Math.Abs(tiles[0].Width - tiles.Max(t => t.Width)) > 0.1 || tiles.Any(t => t.Height != MenuLayout.TileHeight)) problems.Add("the tiles differ in size");
        var window = At(grid);
        foreach (var t in tiles)
            if (t.Bottom > window.Bottom + 0.5 && t.Top < window.Bottom) problems.Add("a row is cut off");
        double gap = At(list).Top - tiles.Max(t => t.Bottom);
        if (Math.Abs(gap - MenuLayout.UnderTiles) > 1) problems.Add($"{gap:0.##} between the tiles and the list, not {MenuLayout.UnderTiles}");
        if (Inside(list).OfType<ListViewItem>().Count(i => At(i).Bottom <= panel.ActualHeight + 0.5) < 3) problems.Add("fewer than three files in the list");

        // Above: four pins and two, then the recent apps in one row.
        var pins = Inside(Part<ScrollViewer>("PinnedScroller")).OfType<GridViewItem>().ToList();
        var pinRows = pins.Select(At).GroupBy(t => Math.Round(t.Top)).OrderBy(g => g.Key).Select(g => g.Count()).ToList();
        if (!pinRows.SequenceEqual([4, 2])) problems.Add($"pins in rows of {string.Join(" and ", pinRows)}, not 4 and 2");
        var icons = pins.Select(p => At((FrameworkElement)Inside(p).First(d => d is Grid { Width: 40 })).Top).GroupBy(top => Math.Round(top)).Count();
        if (icons != 2) problems.Add($"the pins' icons are at {icons} heights, not 2");
        foreach (var name in pins.SelectMany(Inside).OfType<TextBlock>().Where(t => t.IsTextTrimmed)) problems.Add($"the name {name.Text} is cut off");
        var (row, appList) = (At(Part<Grid>("RecentAppsRow")), Part<ListView>("RecentAppsList"));
        var apps = Enumerable.Range(0, appList.Items.Count).Select(appList.ContainerFromIndex).OfType<ListViewItem>().Select(At).ToList(); // not the spare ones Windows keeps
        int fit = MenuLayout.RecentAppsThatFit(panel.ActualWidth, 0);
        if (apps.Count != fit || fit < 6) problems.Add($"{apps.Count} recent apps where {fit} fit");
        if (apps.Any(a => a.Right > panel.ActualWidth + 0.5 || Math.Abs(a.Top - row.Top) > 0.5 || a.Bottom > row.Bottom + 0.5)) problems.Add("a recent app is cut off");
        if (pins.Count > 0 && row.Top < pins.Max(p => At(p).Bottom) || row.Bottom > At(Part<Grid>("RecentHeader")).Top + 0.5) problems.Add("the recent apps overlap something");
        foreach (var v in Inside(panel).OfType<ScrollViewer>().Where(v => v.ScrollableHeight > 0.5 || v.ScrollableWidth > 0.5)) problems.Add($"{v.Name} scrolls");
        return problems;
    }

    private static IEnumerable<DependencyObject> Inside(DependencyObject of)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++)
        {
            var child = VisualTreeHelper.GetChild(of, i);
            yield return child;
            foreach (var deeper in Inside(child)) yield return deeper;
        }
    }

    private static readonly string[] Names = ["File Explorer", "Notes", "Visual Code Workshop", "Spreadsheets", "Photo Album", "Terminal", "Mail", "Calendar",
        "Music", "Maps", "Calculator", "Paint", "Recorder", "Clock", "Camera", "Chess"];
    private static string IdOf(string name) => "Sample." + name.Replace(" ", "");

    /// <summary>Sixteen made-up apps, all of them used. Six are pinned; the cache of the last start knows five of them and a recent one.</summary>
    private static void MakeApps()
    {
        var used = Names.Select((name, i) => (name, i)).ToDictionary(n => IdOf(n.name),
            n => new AppUsage.Entry { Count = 1, LastUsed = DateTimeOffset.UtcNow.AddMinutes(-n.i) }, StringComparer.OrdinalIgnoreCase);
        typeof(AppUsage).GetField("_entries", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, used);
        RecentApps.Hidden = new RecentHidden(Path.Combine(Folder, "recent-apps-hidden.json"));
        Settings.Current.FirstRunDone = true;
        Settings.ActiveProfile.Pins.Clear();
        Settings.ActiveProfile.Pins.AddRange(Names.Take(6).Select(n => new PinItem { Kind = "App", AppId = IdOf(n) }));
        PinCache.Current = new PinCache(Path.Combine(Folder, "pins-cache.json"));
        PinCache.Current.Write(Names.Take(5).Append("Maps").Select(n => (IdOf(n), n, (ShellIcons.Pixels?)new ShellIcons.Pixels(Enumerable.Repeat((byte)200, 40 * 40 * 4).ToArray(), 40, 40))));
    }

    /// <summary>Ten pictures in folders of their own, and six other files, with shortcuts as Windows makes them.</summary>
    private static void MakeRecent()
    {
        var links = Directory.CreateDirectory(Path.Combine(Folder, "Recent")).FullName;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        for (int i = 0; i < 16; i++)
        {
            var folder = Directory.CreateDirectory(Path.Combine(Folder, $"Folder {i}")).FullName;
            var file = Path.Combine(folder, i < 10 ? $"Picture {i}.bmp" : $"Document {i}.txt");
            if (i < 10) File.WriteAllBytes(file, Bitmap(i)); else File.WriteAllText(file, "x");
            var link = Path.Combine(links, Path.GetFileName(file) + ".lnk");
            dynamic shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = file;
            shortcut.Save();
            File.SetLastWriteTime(link, DateTime.Now.AddHours(-1 - i));
        }
        RecentFiles.Folder = links;
    }

    /// <summary>A 120 x 80 bitmap with a slope of color.</summary>
    private static byte[] Bitmap(int number)
    {
        const int width = 120, height = 80, start = 54;
        var file = new byte[start + width * height * 3];
        void Put(int at, int value) => BitConverter.GetBytes(value).CopyTo(file, at);
        (file[0], file[1]) = ((byte)'B', (byte)'M');
        Put(2, file.Length); Put(10, start); Put(14, 40); Put(18, width); Put(22, height);
        (file[26], file[28]) = (1, 24);
        for (int i = 0; i < width * height; i++)
            (file[start + i * 3], file[start + i * 3 + 1], file[start + i * 3 + 2]) = ((byte)(i % width * 2), (byte)(number * 25), (byte)(i / width * 3));
        return file;
    }
}
