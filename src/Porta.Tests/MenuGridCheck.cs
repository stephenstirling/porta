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
        typeof(App).GetMethod("BuildMenu", Any)!.Invoke(this, null);
        _menu = (MenuWindow)typeof(App).GetField("_menu", Any)!.GetValue(this)!;
        _root = Part<Grid>("Root");
        await RecentFiles.Warm();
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
        foreach (int narrower in new[] { 0, 7, 24 })
        {
            if (screen is not null) screen.SiteBridge.MoveAndResize(new(0, 0, (int)((inside.Width - narrower) * _scale), (int)(inside.Height * _scale)));
            else _menu.AppWindow.Resize(new(MenuLayout.MenuWidth - narrower, MenuLayout.MenuHeight));
            await Task.Delay(300);
            typeof(MenuWindow).GetMethod("RefreshRecent", Any)!.Invoke(_menu, null);
            await Look($"{narrower} narrower");
        }
    }

    private async Task Look(string at)
    {
        List<string> problems = [];
        for (int look = 0; look < 6; look++) // a slow PC may still be moving things into place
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
        if (Inside(list).OfType<ListViewItem>().Count() < 2) problems.Add("fewer than two files in the list");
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
