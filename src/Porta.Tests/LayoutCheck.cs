using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Porta.Models;
using Porta.Services;
using Rect = Windows.Foundation.Rect;

/// <summary>.NET runs this before Main in the Porta.exe that SettingsLayoutTests starts. Porta's own Main never runs.</summary>
internal static class StartupHook
{
    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable(Porta.Tests.LayoutCheck.ReportFolder) is null) return;
        Porta.Services.PortaFolder.Path = Environment.GetEnvironmentVariable(Porta.Tests.LayoutCheck.ReportFolder)!; // not the user's own files
        var ui = new Thread(Environment.GetEnvironmentVariable(Porta.Tests.MenuGridCheck.Mode) is null ? Porta.Tests.LayoutCheck.Start : Porta.Tests.MenuGridCheck.Start);
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join(80_000);
        Environment.Exit(0);
    }
}

namespace Porta.Tests
{
    /// <summary>Opens the settings window at each size and page, and writes down what doesn't fit.</summary>
    internal sealed partial class LayoutCheck : App
    {
        public const string ReportFolder = "PORTA_LAYOUT_REPORT", TextSize = "PORTA_LAYOUT_TEXT", ScreenScale = "PORTA_LAYOUT_SCALE";
        private static readonly (int Width, int Height)[] Sizes = [(WindowPlace.MinWidth, WindowPlace.MinHeight), (WindowPlace.DefaultWidth, WindowPlace.DefaultHeight), (1143, 824), (1600, 900), (0, 0)]; // 0: maximized
        public static int Pages => Sizes.Length * (SettingsList.Sections.Length + 1);

        private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        private static readonly string Folder = Environment.GetEnvironmentVariable(ReportFolder)!;
        private readonly double _textSize = double.Parse(Environment.GetEnvironmentVariable(TextSize)!, CultureInfo.InvariantCulture);
        private readonly float _scale = float.Parse(Environment.GetEnvironmentVariable(ScreenScale)!, CultureInfo.InvariantCulture);
        private readonly string? _pictures = Environment.GetEnvironmentVariable("PORTA_LAYOUT_PICTURES"); // a folder, to look at the pages by eye
        private readonly HashSet<DependencyObject> _enlarged = []; // held on to, or .NET makes a new object for the same control and it grows again
        private SettingsWindow _window = null!;
        private FrameworkElement _root = null!; // all that is in the window
        private DesktopWindowXamlSource? _screen; // stands in for a screen with another scale
        private List<string> _problems = [];

        public static void Start()
        {
            try
            {
                WinRT.ComWrappersSupport.InitializeComWrappers();
                Application.Start(p =>
                {
                    SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                    _ = new LayoutCheck();
                });
            }
            catch (Exception ex) { Say(ex.ToString()); }
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            try { await MeasureAll(); }
            catch (Exception ex) { Say(ex.ToString()); }
            Environment.Exit(0);
        }

        private static void Say(string line) => File.AppendAllText(Path.Combine(Folder, "report.txt"), line + "\n");
        private T Part<T>(string name) => (T)typeof(SettingsWindow).GetField(name, Any)!.GetValue(_window)!;
        private void Call(string name) => typeof(SettingsWindow).GetMethod(name, Any)!.Invoke(_window, null);

        private async Task MeasureAll()
        {
            // Nothing here may reach the settings of a Porta that is used on this PC.
            typeof(SettingsStore).GetField("_folder", Any)!.SetValue(Settings, Folder);
            Settings.Current.WeatherPlace = "Springfield";
            Settings.Current.ForumAddress = "forum.example.com"; // so that its switch is listed

            // The window only asks the menu for its theme here, so an empty shell of one does.
            var menu = (MenuWindow)RuntimeHelpers.GetUninitializedObject(typeof(MenuWindow));
            GC.SuppressFinalize(menu);
            typeof(MenuWindow).GetField("Root", Any)!.SetValue(menu, new Grid { RequestedTheme = _textSize == 1.5 ? ElementTheme.Light : ElementTheme.Dark });
            _window = new SettingsWindow(menu);
            var presenter = (OverlappedPresenter)_window.AppWindow.Presenter;
            (presenter.PreferredMaximumWidth, presenter.PreferredMaximumHeight) = (5000, 5000); // larger than the build server's screen
            _window.Open();
            await Task.Delay(1200); // the first drawing
            _root = (FrameworkElement)_window.Content;
            if (_scale != 1)
            {
                _window.Content = null;
                _screen = new DesktopWindowXamlSource();
                _screen.Initialize(_window.AppWindow.Id);
                _screen.SiteBridge.OverrideScale = _scale;
                _screen.Content = _root;
                _screen.SiteBridge.Show();
            }

            int pages = 0;
            var search = Part<AutoSuggestBox>("SearchBox");
            foreach (var (width, height) in Sizes)
            {
                if (width == 0) presenter.Maximize(); else _window.AppWindow.Resize(new((int)(width * _scale), (int)(height * _scale)));
                await Task.Delay(100);
                var size = _window.AppWindow.ClientSize;
                _screen?.SiteBridge.MoveAndResize(new(0, 0, size.Width, size.Height));
                foreach (var section in SettingsList.Sections)
                {
                    _window.Open(section.Groups[0].Settings[0].Key);
                    pages += await MeasurePage($"{(width == 0 ? "maximized" : width)}, {section.Name}");
                }
                search.Text = "search"; // the longest list of results
                pages += await MeasurePage($"{(width == 0 ? "maximized" : width)}, results");
            }
            Say($"measured {pages} pages");
        }

        private async Task<int> MeasurePage(string page)
        {
            await Task.Delay(200);
            // A slow PC may still be moving things into place: a problem only counts when it stays.
            for (int look = 0; look < 6; look++)
            {
                EnlargeText(_root);
                Call("FitSections");
                Call("FitTitleBar");
                await Task.Delay(100 + 200 * look);
                _root.UpdateLayout();
                _problems = [];
                Look(page);
                if (_problems.Count == 0) break;
            }
            foreach (var problem in _problems) Say(problem);
            if (_pictures is not null) await Picture(_root, page);
            return 1;
        }

        private void Look(string page)
        {
            var root = _root;
            var (nav, bar, area) = (Part<NavigationView>("Nav"), Part<Grid>("Bar"), Part<Grid>("SearchArea"));
            Rect At(FrameworkElement e) => e.TransformToVisual(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            void Problem(FrameworkElement e, string what) => _problems.Add($"{page}: {Name(e)} {what} ({At(e).Left:0}..{At(e).Right:0} in {root.ActualWidth:0})");

            foreach (var e in Inside(root).OfType<FrameworkElement>().Where(IsShown))
            {
                if (e is not (TextBlock or Control or Border) || Inside<ScrollBar>(e) || e is ScrollBar) continue;
                if (Inside<TextBox>(e) || Inside<PasswordBox>(e) || Inside<Slider>(e)) continue; // those keep their text inside themselves
                if (At(e).Right > root.ActualWidth + 1) Problem(e, "passes the right edge");
                if (e is not (TextBlock or ButtonBase or ToggleSwitch or ComboBox or TextBox or PasswordBox or AutoSuggestBox or Slider)) continue;
                if (At(e).Left < -1) Problem(e, "passes the left edge");
                if (e is TextBlock { IsTextTrimmed: true }) Problem(e, "is shortened");
                var slot = LayoutInformation.GetLayoutSlot(e);
                if (e.DesiredSize.Width > slot.Width + 1 || e.DesiredSize.Height > slot.Height + 1) Problem(e, $"is cut off: needs {e.DesiredSize.Width:0}x{e.DesiredSize.Height:0}, has {slot.Width:0}x{slot.Height:0}");
            }

            // The page starts 24 from the section list, and the search box with it.
            double list = nav.DisplayMode == NavigationViewDisplayMode.Expanded ? nav.OpenPaneLength : nav.CompactPaneLength;
            var cards = Part<StackPanel>("Page").Children.OfType<Border>().ToList();
            if (cards.Count == 0) _problems.Add($"{page}: no settings");
            foreach (var card in cards)
                if (Math.Abs(At(card).Left - list - 25) > 1.5) Problem(card, $"doesn't start 24 from the section list, which ends at {list:0}");
            if (Math.Abs(At(area).Left - list - 25) > 1.5) Problem(area, "isn't in line with the page");
            double buttons = _window.AppWindow.TitleBar.RightInset / root.XamlRoot.RasterizationScale;
            if (At(area).Right > root.ActualWidth - buttons) Problem(area, "is under the window's buttons");
            if (At(area).Bottom > bar.ActualHeight) Problem(area, "is taller than the title bar");
            // It takes clicks itself; the rest of the title bar drags the window.
            var clicks = InputNonClientPointerSource.GetForWindowId(_window.AppWindow.Id).GetRegionRects(NonClientRegionKind.Passthrough);
            if (clicks.Length != 1 || Math.Abs(clicks[0].X / root.XamlRoot.RasterizationScale - At(area).Left) > 1.5) Problem(area, "doesn't take clicks where it is");
        }

        /// <summary>
        /// Windows' text size belongs to the whole PC, so a test can't change it; this makes every text larger by itself. Windows
        /// enlarges headings less than this, so the test is the harder of the two.
        /// </summary>
        private void EnlargeText(DependencyObject from)
        {
            if (_textSize == 1) return;
            void Enlarge(DependencyObject e, double size, Action<double> set) { if (_enlarged.Add(e)) set(size * _textSize); }
            foreach (var e in Children(from))
            {
                switch (e)
                {
                    case FontIcon: continue; // icons are drawings
                    case TextBlock { IsTextScaleFactorEnabled: true } text: Enlarge(text, text.FontSize, s => text.FontSize = s); break;
                    case RadioButton: EnlargeText(e); break;
                    case ButtonBase or ToggleSwitch or ComboBox or TextBox or PasswordBox or AutoSuggestBox or NavigationViewItem:
                        var control = (Control)e;
                        Enlarge(control, control.FontSize, s => control.FontSize = s); // its own words follow
                        break;
                    default: EnlargeText(e); break;
                }
            }
        }

        private static IEnumerable<DependencyObject> Children(DependencyObject of)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++) yield return VisualTreeHelper.GetChild(of, i);
        }

        private static IEnumerable<DependencyObject> Inside(DependencyObject of) => Children(of).SelectMany(c => Inside(c).Prepend(c));

        private static bool Inside<T>(DependencyObject e)
        {
            for (var up = VisualTreeHelper.GetParent(e); up is not null; up = VisualTreeHelper.GetParent(up)) if (up is T) return true;
            return false;
        }

        private static bool IsShown(FrameworkElement e)
        {
            for (DependencyObject? up = e; up is not null; up = VisualTreeHelper.GetParent(up))
                if (up is UIElement { Visibility: Visibility.Collapsed } or UIElement { Opacity: 0 }) return false;
            return e.ActualWidth > 0;
        }

        private static string Name(FrameworkElement e) => e switch
        {
            TextBlock text => $"\"{text.Text}\"",
            ContentControl { Content: string words } => $"{e.GetType().Name} \"{words}\"",
            _ => $"{e.GetType().Name} {e.Name}{Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(e)}",
        };

        private async Task Picture(FrameworkElement root, string page)
        {
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(root);
            var name = $"{_scale * 100:0}-{_textSize * 100:0}-{page.Replace(", ", "-").Replace(" ", "")}_{bitmap.PixelWidth}x{bitmap.PixelHeight}.bgra";
            await File.WriteAllBytesAsync(Path.Combine(_pictures!, name), (await bitmap.GetPixelsAsync()).ToArray());
        }
    }
}
