using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Porta.Interop;
using Porta.Models;
using Porta.Services;
using VirtualKey = Windows.System.VirtualKey;
using WinRT.Interop;

namespace Porta;

/// <summary>
/// Porta's settings: six sections and a search box, drawn from <see cref="SettingsList"/>. Made when it's opened and gone
/// when it's closed, so the menu carries none of it. Each change is saved at once and handed to the menu.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private readonly MenuWindow _menu;
    private readonly IntPtr _hwnd;
    private readonly List<Line> _lines = []; // the settings on the page now
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _saveSoon;
    private SettingsSection _section = SettingsList.Sections[0];
    private bool _filling; // putting saved values into the controls must not count as the user changing them
    private bool _closed;

    /// <summary>One setting on the page, with what brings it up to date.</summary>
    private sealed record Line(Setting Setting, Border Box, Control? Input, Action? Fill)
    {
        public Action? Update { get; init; } // notes that depend on more than settings
    }

    public SettingsWindow(MenuWindow menu)
    {
        _menu = menu;
        InitializeComponent();
        _hwnd = WindowNative.GetWindowHandle(this);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Porta.ico"));
        BarIcon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "Porta-256.png"))) { DecodePixelWidth = 32 };

        _saveSoon = DispatcherQueue.CreateTimer();
        _saveSoon.Interval = TimeSpan.FromMilliseconds(400);
        _saveSoon.IsRepeating = false;
        _saveSoon.Tick += (_, _) => App.Settings.Save();

        Root.ActualThemeChanged += (_, _) => { FollowTitleBarTheme(); Refresh(); };
        Root.SizeChanged += (_, _) => FitTitleBar();
        Root.Loaded += (_, _) => FitTitleBar();
        Nav.DisplayModeChanged += (_, _) => FitTitleBar();
        SearchArea.SizeChanged += (_, _) => LetSearchBeClicked();
        FollowTheme();
        foreach (var section in SettingsList.Sections)
        {
            var item = new NavigationViewItem { Content = section.Name, Icon = new FontIcon { Glyph = section.Glyph }, Tag = section };
            ToolTipService.SetToolTip(item, section.Name);
            Nav.MenuItems.Add(item);
        }
        Nav.SelectedItem = Nav.MenuItems[0];
        FitSections();

        RestorePlace();
        AppWindow.Changed += (_, e) => { if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange) RememberPlace(); };
        AppWindow.Closing += (_, _) => SaveTypedText(); // the box being typed in never loses focus when its window closes
        // Back from Windows' Startup settings, or Integra was just installed: those notes may have changed.
        Activated += (_, e) => 
        {
            bool front = e.WindowActivationState != WindowActivationState.Deactivated;
            BarTitle.Opacity = front ? 1 : 0.6;
            if (front) Refresh();
        };
        Closed += (_, _) =>
        {
            _closed = true;
            if (!_saveSoon.IsRunning) return;
            _saveSoon.Stop();
            App.Settings.Save();
        };
    }

    public IntPtr Hwnd => _hwnd;

    /// <summary>Opens the window or brings it to the front, at one setting if asked.</summary>
    public void Open(string? key = null)
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        Activate();
        Native.ForceForeground(_hwnd);
        if (key is null) return;
        SearchBox.Text = "";
        Nav.SelectedItem = Nav.MenuItems[Array.FindIndex(SettingsList.Sections, s => s.Groups.Any(g => g.Settings.Any(x => x.Key == key)))];
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_lines.Find(l => l.Setting.Key == key) is not { Input: { } input }) return;
            input.StartBringIntoView();
            input.Focus(FocusState.Programmatic);
        });
    }

    /// <summary>The same dark or light as the menu.</summary>
    public void FollowTheme()
    {
        if (Root.RequestedTheme != _menu.Theme) Root.RequestedTheme = _menu.Theme;
        FollowTitleBarTheme();
    }

    private void FollowTitleBarTheme() =>
        AppWindow.TitleBar.PreferredTheme = Root.ActualTheme == ElementTheme.Light ? TitleBarTheme.Light : TitleBarTheme.Dark;

    /// <summary>The settings were replaced (a restored backup): shows the new ones.</summary>
    public void Reload()
    {
        FollowTheme();
        _lines.Clear(); // text still in the old boxes mustn't replace what was restored
        ShowPage();
    }

    // ---------- Fitting the window ----------

    /// <summary>The section list is wide enough for its names in Windows' text size, and only icons when the page needs the room.</summary>
    private void FitSections()
    {
        double names = Nav.MenuItems.OfType<NavigationViewItem>().Max(i => TextWidth((string)i.Content, i.FontSize));
        Nav.OpenPaneLength = Math.Max(204, Math.Ceiling(names) + 76); // the icon before the name, and room after it
        Nav.ExpandedModeThresholdWidth = Nav.OpenPaneLength + 476;
    }

    /// <summary>
    /// Starts the search box where the page starts, as wide as Windows' own buttons allow. Worked out from the section list's
    /// width, not from where the page is on screen: that moves while the list opens and closes.
    /// </summary>
    private void FitTitleBar()
    {
        if (_closed || Root.XamlRoot is null) return;
        double sections = Nav.DisplayMode == NavigationViewDisplayMode.Expanded ? Nav.OpenPaneLength : Nav.CompactPaneLength;
        double left = sections + 1 + Page.Padding.Left; // 1: the list's edge
        double buttons = AppWindow.TitleBar.RightInset / Root.XamlRoot.RasterizationScale + 48; // and room to drag the window by
        SearchArea.Margin = new Thickness(left, 0, 0, 0);
        SearchArea.Width = Math.Clamp(Root.ActualWidth - left - buttons, 120, 420);
        BarTitle.Visibility = BarTitle.Margin.Left + TextWidth(BarTitle.Text, BarTitle.FontSize) + 8 <= left ? Visibility.Visible : Visibility.Collapsed;
        ShowSearchHint();
        DispatcherQueue.TryEnqueue(LetSearchBeClicked); // once it has its new place
    }

    /// <summary>The title bar drags the window; the search box in it takes clicks itself.</summary>
    private void LetSearchBeClicked()
    {
        if (_closed || Root.XamlRoot is null) return;
        double scale = Root.XamlRoot.RasterizationScale;
        var box = SearchArea.TransformToVisual(Root).TransformBounds(new(0, 0, SearchArea.ActualWidth, SearchArea.ActualHeight));
        Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough,
            [new((int)(box.X * scale), (int)(box.Y * scale), (int)Math.Ceiling(box.Width * scale), (int)Math.Ceiling(box.Height * scale))]);
    }

    /// <summary>"Ctrl+F" shows in the empty box, when there is room beside "Search settings".</summary>
    private void ShowSearchHint()
    {
        double words = TextWidth(SearchBox.PlaceholderText, SearchBox.FontSize) + TextWidth(SearchHint.Text, SearchHint.FontSize);
        SearchHint.Visibility = SearchBox.Text.Length == 0 && SearchArea.Width - words > 70 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static double TextWidth(string text, double size)
    {
        var block = new TextBlock { Text = text, FontSize = size };
        block.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        return block.DesiredSize.Width;
    }

    // ---------- Pages and search ----------

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        if ((e.SelectedItem as NavigationViewItem)?.Tag is not SettingsSection section) return;
        _section = section;
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";
        ShowPage();
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (_closed) return;
        ShowSearchHint();
        if (Query.Length == 0)
        {
            if (Nav.SelectedItem is null) Nav.SelectedItem = Nav.MenuItems[Array.IndexOf(SettingsList.Sections, _section)];
            return;
        }
        Nav.SelectedItem = null;
        ShowPage();
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        FrameworkElementAutomationPeer.CreatePeerForElement(SearchBox)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.MostRecent, CountText(_lines.Count), "settings-found");
    }

    private string Query => SearchBox.Text.Trim();

    private static string CountText(int count) => count switch { 0 => "No settings found", 1 => "1 setting found", _ => $"{count} settings found" };

    private void ShowPage()
    {
        SaveTypedText();
        _lines.Clear();
        Page.Children.Clear();
        if (Query.Length == 0)
        {
            AddHeading(_section.Name, _section.About);
            foreach (var group in _section.Groups) AddCard(group.Title, group.Settings);
        }
        else
        {
            var found = SettingsList.Find(Query, App.Settings.Current);
            AddHeading("Search results", CountText(found.Sum(f => f.Settings.Count)));
            foreach (var (section, settings) in found) AddCard(section.Name, settings);
            if (found.Count == 0) Page.Children.Add(new TextBlock { Text = "No setting matches. Try a shorter word.", TextWrapping = TextWrapping.Wrap });
        }
        Refresh();
    }

    private void AddHeading(string title, string about)
    {
        var heading = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        Page.Children.Add(heading);
        var line = Note(about);
        line.FontSize = 13;
        line.Margin = new Thickness(0, 2, 0, 14);
        Page.Children.Add(line);
    }

    private void AddCard(string? title, IEnumerable<Setting> settings)
    {
        if (title is not null)
        {
            var heading = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) };
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            Page.Children.Add(heading);
        }
        var lines = new StackPanel();
        foreach (var setting in settings)
        {
            var line = Build(setting);
            _lines.Add(line);
            lines.Children.Add(line.Box);
#if DEBUG
            if (setting.Key == nameof(PortaSettings.WeatherWarnings)) lines.Children.Add(Box(Beside(Words("Sample warning (test build only)"), _menu.SampleWarningPicker())));
#endif
        }
        Page.Children.Add(new Border { Style = (Style)Root.Resources["SettingsCard"], Child = lines });
    }

    /// <summary>Brings the page in line with the settings: values, what is greyed out or hidden, and the notes.</summary>
    public void Refresh()
    {
        if (_closed) return;
        var settings = App.Settings.Current;
        _filling = true;
        try
        {
            foreach (var line in _lines)
            {
                bool enabled = line.Setting.EnabledWhen?.Invoke(settings) != false;
                if (line.Input is not null) line.Input.IsEnabled = enabled;
                line.Box.Visibility = line.Setting.ShownWhen?.Invoke(settings) == false ? Visibility.Collapsed : Visibility.Visible;
                if (line.Setting.Set is not null && line.Input?.FocusState != FocusState.Unfocused && line.Input is TextBox) continue; // being typed in
                if (line.Setting.Set is not null) line.Fill?.Invoke();
                line.Update?.Invoke();
            }
            // A thin line between settings, none above the first one of a card.
            foreach (var card in Page.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>())
            {
                bool first = true;
                foreach (var box in card.Children.OfType<Border>().Where(b => b.Visibility == Visibility.Visible))
                {
                    box.BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0);
                    first = false;
                }
            }
        }
        finally { _filling = false; }
    }

    // ---------- Changing a setting ----------

    private void Change(Setting setting, object value)
    {
        var settings = App.Settings.Current;
        if (_filling || setting.Get!(settings).Equals(value)) return;
        setting.Set!(settings, value);
        if (setting.Kind == SettingKind.Slider) _saveSoon.Start(); // once, after the last step of a drag
        else App.Settings.Save();
        _menu.SettingChanged(setting.Key);
        Refresh();
    }

    /// <summary>Text is saved when its box loses focus or on Enter; this is for a page or window that goes away first.</summary>
    private void SaveTypedText()
    {
        foreach (var line in _lines.ToList())
            if (line.Setting is { Kind: SettingKind.Text, Set: not null } && line.Input is TextBox box) Change(line.Setting, box.Text.Trim());
    }

    private void ResetAppearance()
    {
        var changed = SettingsList.Reset(App.Settings.Current);
        App.Settings.Save();
        foreach (var key in changed) _menu.SettingChanged(key);
        Refresh();
    }

    // ---------- Keyboard ----------

    private void Find_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = true;
        SearchBox.Focus(FocusState.Keyboard);
    }

    /// <summary>Esc clears the search; without one it closes the window.</summary>
    private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape) return;
        e.Handled = true;
        if (SearchBox.Text.Length > 0) { SearchBox.Text = ""; SearchBox.Focus(FocusState.Keyboard); }
        else Close();
    }

    // ---------- Size and position ----------

    private void RestorePlace()
    {
        var saved = App.Settings.Current.SettingsWindow;
        Native.GetCursorPos(out var pointer);
        DisplayArea? screen = null;
        if (saved is not null) screen = DisplayArea.GetFromRect(new(saved.X, saved.Y, saved.Width, saved.Height), DisplayAreaFallback.None);
        screen ??= DisplayArea.GetFromPoint(new(pointer.X, pointer.Y), DisplayAreaFallback.Primary);
        var area = (screen.WorkArea.X, screen.WorkArea.Y, screen.WorkArea.Width, screen.WorkArea.Height);
        double scale = Native.ScaleAtPoint(new() { X = area.X + area.Width / 2, Y = area.Y + area.Height / 2 });
        var (x, y, width, height) = WindowPlace.Fit(saved, area, scale);
        AppWindow.Move(new(x, y)); // first, so that Windows' own resizing for the screen's scale comes before the size
        AppWindow.MoveAndResize(new(x, y, width, height));
        if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
        presenter.PreferredMinimumWidth = Math.Min((int)(WindowPlace.MinWidth * scale), area.Width);
        presenter.PreferredMinimumHeight = Math.Min((int)(WindowPlace.MinHeight * scale), area.Height);
        if (saved?.Maximized == true) presenter.Maximize();
    }

    private void RememberPlace()
    {
        if (_closed || AppWindow.Presenter is not OverlappedPresenter presenter || presenter.State == OverlappedPresenterState.Minimized) return;
        var settings = App.Settings.Current;
        WindowPlace now;
        if (presenter.State == OverlappedPresenterState.Maximized)
        {
            // Keeps the size to go back to.
            now = (settings.SettingsWindow ?? new(AppWindow.Position.X, AppWindow.Position.Y, WindowPlace.DefaultWidth, WindowPlace.DefaultHeight)) with { Maximized = true };
        }
        else
        {
            var (at, size) = (AppWindow.Position, AppWindow.Size);
            double scale = Native.ScaleAtPoint(new() { X = at.X + size.Width / 2, Y = at.Y + size.Height / 2 });
            now = new(at.X, at.Y, (int)Math.Round(size.Width / scale), (int)Math.Round(size.Height / scale));
        }
        if (settings.SettingsWindow == now) return;
        settings.SettingsWindow = now;
        _saveSoon.Start(); // once, after the last step of a move
    }
}
