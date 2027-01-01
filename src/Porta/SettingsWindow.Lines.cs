using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Porta.Models;
using Porta.Services;
using VirtualKey = Windows.System.VirtualKey;

namespace Porta;

/// <summary>The settings window's lines: a control for each kind of setting, and the few with buttons of their own.</summary>
public sealed partial class SettingsWindow
{
    private Line Build(Setting setting) => setting.Key switch
    {
        SettingsList.Sample => SampleLine(setting),
        SettingsList.ResetAppearance => ButtonLine(setting, "Reset", ResetAppearance, "Reset appearance to defaults"),
        SettingsList.ExcludeFolders => ButtonLine(setting, "Choose folders…", () => _ = ChooseExcludedFoldersAsync(), "Choose excluded folders"),
        SettingsList.EbayKeys => EbayKeysLine(setting),
        SettingsList.ForumButtons => ForumLine(setting),
        SettingsList.Version => VersionLine(setting),
        SettingsList.Updates => UpdatesLine(setting),
        nameof(PortaSettings.StartAtSignIn) => StartAtSignInLine(setting),
        nameof(PortaSettings.StartEarly) => StartEarlyLine(setting),
        _ => ValueLine(setting),
    };

    // ---------- Building blocks ----------

    private Border Box(UIElement content) => new() { Style = (Style)Root.Resources["SettingsLine"], Child = content };

    private TextBlock Note(string text) => new() { Style = (Style)Root.Resources["SettingsNote"], Text = text };

    /// <summary>The name with its explanation under it, and room for more notes.</summary>
    private StackPanel Words(string title, string? note = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        words.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
        if (note is not null) words.Children.Add(Note(note));
        return words;
    }

    private static SettingRow Beside(FrameworkElement words, FrameworkElement control)
    {
        control.VerticalAlignment = VerticalAlignment.Center;
        return new(words, control);
    }

    private static Button MakeButton(string text, Action click, string? name = null)
    {
        var button = new Button { Content = text };
        if (name is not null) AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private static WrapRow Side(params UIElement[] controls)
    {
        var side = new WrapRow(8);
        foreach (var control in controls) side.Children.Add(control);
        return side;
    }

    private static void ShowText(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---------- Settings with a value ----------

    private Line ValueLine(Setting setting, StackPanel? words = null, Action? update = null)
    {
        var (view, input, fill) = Editor(setting);
        AutomationProperties.SetName(input, setting.Title);
        if (setting.Note is not null) AutomationProperties.SetHelpText(input, setting.Note);
        fill?.Invoke();
        return new(setting, Box(Beside(words ?? Words(setting.Title, setting.Note), view)), input, fill) { Update = update };
    }

    private (FrameworkElement View, Control Input, Action? Fill) Editor(Setting setting)
    {
        T Saved<T>() => (T)setting.Get!(App.Settings.Current);
        switch (setting.Kind)
        {
            case SettingKind.Switch:
                var toggle = new ToggleSwitch { OnContent = "On", OffContent = "Off", MinWidth = 84, IsOn = Saved<bool>() };
                toggle.Toggled += (_, _) => Change(setting, toggle.IsOn);
                return (toggle, toggle, () => toggle.IsOn = Saved<bool>());
            case SettingKind.Slider:
                var slider = new Slider { Minimum = 0, Maximum = 100, StepFrequency = 5, Width = 180, Value = Saved<int>() };
                slider.ValueChanged += (_, e) => Change(setting, (int)e.NewValue);
                var (clear, frosted) = (Note("Clear"), Note("Frosted"));
                clear.VerticalAlignment = frosted.VerticalAlignment = VerticalAlignment.Center;
                return (Side(clear, slider, frosted), slider, () => slider.Value = Saved<int>());
            case SettingKind.Choice when setting.Key == nameof(PortaSettings.Theme):
                string[] glyphs = ["\uE708", "\uE706", "\uE770"];
                return Strip(setting, i => new FontIcon { Glyph = glyphs[i], FontSize = 13 });
            case SettingKind.Choice when setting.Key == nameof(PortaSettings.AccentColor):
                SolidColorBrush[] dots = [new(), new()];
                void Paint()
                {
                    var (blue, windows) = (Accent.PortaBlue, MenuWindow.WindowsAccent);
                    dots[0].Color = Windows.UI.Color.FromArgb(255, blue.R, blue.G, blue.B);
                    dots[1].Color = Windows.UI.Color.FromArgb(255, windows.R, windows.G, windows.B);
                }
                return Strip(setting, i => new Microsoft.UI.Xaml.Shapes.Ellipse
                {
                    Width = 12, Height = 12, Fill = dots[i], VerticalAlignment = VerticalAlignment.Center,
                    Stroke = new SolidColorBrush(Microsoft.UI.Colors.White), StrokeThickness = 1,
                }, Paint);
            case SettingKind.Choice:
                var list = new ComboBox { MinWidth = 150, ItemsSource = setting.Choices, SelectedIndex = Saved<int>() };
                list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) Change(setting, list.SelectedIndex); };
                return (list, list, () => list.SelectedIndex = Saved<int>());
            case SettingKind.Secret:
                var secret = new PasswordBox { Width = 200 };
                return (secret, secret, null);
            case SettingKind.Text:
                var box = new TextBox { Width = 200, PlaceholderText = setting.Placeholder, Text = setting.Get is null ? "" : Saved<string>() };
                if (setting.Set is not null)
                {
                    box.LostFocus += (_, _) => Change(setting, box.Text.Trim());
                    box.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { Change(setting, box.Text.Trim()); e.Handled = true; } };
                }
                return (box, box, setting.Get is null ? null : () => box.Text = Saved<string>());
            default:
                throw new InvalidOperationException(setting.Key);
        }
    }

    private (FrameworkElement, Control, Action?) Strip(Setting setting, Func<int, UIElement> picture, Action? repaint = null)
    {
        var strip = new WrapRow(2) { Margin = new Thickness(2) };
        var buttons = setting.Choices.Select((choice, i) =>
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            content.Children.Add(picture(i));
            content.Children.Add(new TextBlock { Text = choice });
            var button = new RadioButton { Style = (Style)Root.Resources["SettingsSegment"], GroupName = setting.Key, Content = content };
            AutomationProperties.SetName(button, choice);
            button.Checked += (_, _) => Change(setting, i);
            strip.Children.Add(button);
            return button;
        }).ToArray();
        var frame = new ContentControl
        {
            IsTabStop = false,
            Content = new Border { Style = (Style)Root.Resources["SettingsStrip"], Child = strip },
        };
        return (frame, frame, () =>
        {
            repaint?.Invoke();
            buttons[(int)setting.Get!(App.Settings.Current)].IsChecked = true;
        });
    }

    // ---------- Settings with notes or buttons of their own ----------

    private Line ButtonLine(Setting setting, string text, Action click, string name)
    {
        var button = MakeButton(text, click, name);
        return new(setting, Box(Beside(Words(setting.Title, setting.Note), button)), button, null);
    }

    /// <summary>Switched off in Windows' own list: says so, and never switches it back on behind the user's back.</summary>
    private Line StartAtSignInLine(Setting setting)
    {
        var words = Words(setting.Title);
        var off = new StackPanel();
        off.Children.Add(Note("Windows has Porta's startup turned off. Turn it back on in Settings > Apps > Startup."));
        var open = new HyperlinkButton { Content = "Open Startup settings", Padding = new Thickness(0, 4, 0, 4) };
        open.Click += (_, _) => Launcher.Open(StartupRegistration.WindowsStartupSettings);
        off.Children.Add(open);
        words.Children.Add(off);
        return ValueLine(setting, words, () => off.Visibility =
            App.Settings.Current.StartAtSignIn == true && StartupRegistration.IsTurnedOffInWindows() ? Visibility.Visible : Visibility.Collapsed);
    }

    private Line StartEarlyLine(Setting setting)
    {
        var words = Words(setting.Title, setting.Note);
        var problem = Note("");
        problem.Style = (Style)Root.Resources["SettingsProblem"];
        words.Children.Add(problem);
        return ValueLine(setting, words, () => ShowText(problem, App.Settings.Current.StartEarly ? _menu.StartEarlyProblem : null));
    }

    private TextBox TextBoxOf(string key) => (TextBox)_lines.Find(l => l.Setting.Key == key)!.Input!;

    private Line EbayKeysLine(Setting setting)
    {
        var words = Words(setting.Title);
        var status = Note("");
        words.Children.Add(status);
        void ShowStatus() => status.Text = EbaySearch.HasKeys
            ? "Keys saved in Windows Credential Manager. Listings show while Search eBay is on."
            : "No keys saved: Search eBay opens eBay in your browser.";
        ShowStatus();
        var save = MakeButton("Save keys", () =>
        {
            var id = TextBoxOf(SettingsList.EbayAppId);
            var secret = (PasswordBox)_lines.Find(l => l.Setting.Key == SettingsList.EbayCertId)!.Input!;
            if (id.Text.Trim().Length == 0 || secret.Password.Trim().Length == 0)
            {
                status.Text = "Enter both the App ID and the Cert ID.";
                return;
            }
            EbaySearch.SaveKeys(id.Text, secret.Password);
            id.Text = "";
            secret.Password = "";
            ShowStatus();
        });
        var remove = MakeButton("Remove keys", () =>
        {
            EbaySearch.SaveKeys("", "");
            _menu.SettingChanged(setting.Key);
            ShowStatus();
        });
        return new(setting, Box(Beside(words, Side(save, remove))), null, null);
    }

    /// <summary>Saves or forgets the forum; its switch is only listed once there is a usable address.</summary>
    private Line ForumLine(Setting setting)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var status = Note("");
        words.Children.Add(status);
        void Set(string address, string name, string said)
        {
            var settings = App.Settings.Current;
            (settings.ForumAddress, settings.ForumName) = (address, name);
            if (address.Length == 0) settings.SearchForum = false;
            App.Settings.Save();
            _menu.SettingChanged(setting.Key);
            status.Text = said;
            Refresh();
        }
        var save = MakeButton("Save forum", () =>
        {
            var address = TextBoxOf(nameof(PortaSettings.ForumAddress)).Text.Trim();
            var name = TextBoxOf(nameof(PortaSettings.ForumName)).Text.Trim();
            if (ForumSite.From(address, name) is null)
                status.Text = "Porta can't use that address. Enter the forum's web address, such as forum.example.com (https only).";
            else Set(address, name, App.Settings.Current.SearchForum ? "Saved." : "Saved. Turn on Forum search to use it.");
        });
        var remove = MakeButton("Remove forum", () =>
        {
            TextBoxOf(nameof(PortaSettings.ForumAddress)).Text = "";
            TextBoxOf(nameof(PortaSettings.ForumName)).Text = "";
            Set("", "", "Forum removed.");
        });
        return new(setting, Box(Beside(words, Side(save, remove))), null, null);
    }

    // ---------- About ----------

    /// <summary>Which Porta this is: "Porta 0.5.5"; a test build also says so, with its commit and build time.</summary>
    private Line VersionLine(Setting setting)
    {
        var copy = MakeButton("Copy", CopyVersion, "Copy the version");
        var whatsNew = MakeButton("What's new", () => { if (PortaVersion.WhatsNewUrl is { } page) Launcher.Open(page); });
        whatsNew.Visibility = PortaVersion.WhatsNewUrl is null ? Visibility.Collapsed : Visibility.Visible;
        return new(setting, Box(Beside(Words(PortaVersion.Line), Side(copy, whatsNew))), copy, null);
    }

    private static void CopyVersion()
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

    private static int _openingIntegra;
    private string? _integraStatus;

    /// <summary>Says who keeps Porta up to date (Porta never updates itself); looked at again whenever the window comes to the front.</summary>
    private Line UpdatesLine(Setting setting)
    {
        var words = Words(setting.Title);
        var (note, status) = (Note(""), Note(""));
        words.Children.Add(note);
        words.Children.Add(status);
        AutomationProperties.SetLiveSetting(status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var button = new Button { Content = "Open Integra's updates" };
        button.Click += async (_, _) => await OpenIntegraAsync(button);
        return new(setting, Box(Beside(words, button)), null, null)
        {
            Update = () =>
            {
                bool found = Integra.ExePath() is not null;
                note.Text = Integra.InstalledThisCopy
                    ? "Updates come from Integra, which installed Porta. It checks for new versions and installs them."
                    : found
                        ? "Porta doesn't update itself. Install it from Integra to get new versions automatically."
                        : "Porta doesn't update itself. Integra, the suite's installer, can install and update it.";
                button.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
                button.IsEnabled = Volatile.Read(ref _openingIntegra) == 0;
                ShowText(status, _integraStatus);
            },
        };
    }

    /// <summary>"Opening Integra..." from the click on, then the reason if it fails: under the button, where it's always seen.</summary>
    private void ShowOpenIntegraStatus(string? text)
    {
        _integraStatus = text;
        Refresh();
    }

    private async Task OpenIntegraAsync(Button button)
    {
        // A second click must not launch another process while the first handshake is in progress.
        if (Interlocked.Exchange(ref _openingIntegra, 1) != 0) return;
        ShowOpenIntegraStatus("Opening Integra…");
        try
        {
            Integra.LetRunningIntegraComeForward();
            if (!Integra.TryOpen(out Process? integraProcess, out var error, Integra.UpdatesArgument))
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
                    Log.Write("Integra started but doesn't report readiness (an older Integra).");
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
            ShowOpenIntegraStatus(null);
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
            Interlocked.Exchange(ref _openingIntegra, 0);
            Refresh();
        }
    }

    // ---------- Excluded folders ----------

    /// <summary>A small window to list the folders to hide: type or paste a path, Add; or remove one.</summary>
    private async Task ChooseExcludedFoldersAsync()
    {
        var list = new ListView { SelectionMode = ListViewSelectionMode.None, MaxHeight = 220 };
        var empty = new TextBlock { Text = "No folders excluded.", Opacity = 0.7, Margin = new Thickness(0, 4, 0, 4) };
        var input = new TextBox { PlaceholderText = @"Folder path, for example D:\Private" };
        var add = new Button { Content = "Add" };
        var message = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Microsoft.UI.Colors.OrangeRed) };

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
                    _menu.SettingChanged(SettingsList.ExcludeFolders);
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
            if (path is null || !Path.IsPathRooted(path))
            {
                message.Text = @"Enter a full folder path, such as D:\Private.";
                return;
            }
            message.Text = "";
            if (!App.Settings.Current.ExcludedFolders.Any(p => string.Equals(RecentItems.NormalizeFolder(p), path, StringComparison.OrdinalIgnoreCase)))
            {
                App.Settings.Current.ExcludedFolders.Add(path);
                App.Settings.Save();
                _menu.SettingChanged(SettingsList.ExcludeFolders);
            }
            input.Text = "";
            Refresh();
        }

        add.Click += (_, _) => TryAdd();
        input.KeyDown += (_, k) => { if (k.Key == VirtualKey.Enter) { TryAdd(); k.Handled = true; } };
        Refresh();

        var inputRow = new Grid { ColumnSpacing = 8 };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(add, 1);
        inputRow.Children.Add(input);
        inputRow.Children.Add(add);
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock
        {
            Text = "Files and folders inside these folders never show up in Recent files or in recent files and folders search.",
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(list);
        content.Children.Add(empty);
        content.Children.Add(inputRow);
        content.Children.Add(message);

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = "Exclude folders",
            Content = content,
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }

    // ---------- The sample of the menu ----------

    /// <summary>A small menu over a made-up wallpaper, with the glass as it is set: the window itself stays solid.</summary>
    private Line SampleLine(Setting setting)
    {
        static TextBlock Fixed(TextBlock text) { text.IsTextScaleFactorEnabled = false; return text; } // a picture: its words don't grow with Windows' text
        Rgb[] wallpaper = [new(0xE0, 0xA3, 0x5C), new(0xC8, 0x65, 0x5A), new(0x5B, 0x7F, 0xB8), new(0x7F, 0xB7, 0xA3), new(0xF0, 0xEA, 0xD9)];
        double[] ends = [0.18, 0.34, 0.58, 0.78, 1];
        static Windows.UI.Color Opaque(Rgb c) => Windows.UI.Color.FromArgb(255, c.R, c.G, c.B);
        var stripes = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0.25) };
        for (int i = 0; i < wallpaper.Length; i++)
        {
            stripes.GradientStops.Add(new GradientStop { Color = Opaque(wallpaper[i]), Offset = i == 0 ? 0 : ends[i - 1] });
            stripes.GradientStops.Add(new GradientStop { Color = Opaque(wallpaper[i]), Offset = ends[i] });
        }
        // What the glass blurs: the same colours running into each other.
        var blurred = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0.25) };
        for (int i = 1; i < 4; i++) blurred.GradientStops.Add(new GradientStop { Color = Opaque(wallpaper[i]), Offset = (i - 1) / 2.0 });

        var blur = new Border { Background = blurred };
        var tint = new Border();
        var (rail, left, right) = (new Border { Opacity = 1 }, new StackPanel { Padding = new Thickness(10) }, new StackPanel { Padding = new Thickness(12, 12, 8, 8), Spacing = 8 });
        var search = new Border { Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 0), Child = Fixed(new() { Text = "Search apps and files", FontSize = 10 }) };
        left.Children.Add(search);
        var apps = new Grid { Margin = new Thickness(0, 12, 0, 0), RowSpacing = 9 };
        (string Name, string Glyph, Rgb Colour)[] made =
        [
            ("Browser", "\uE774", new(0x2F, 0x73, 0xC4)), ("Mail", "\uE715", new(0x35, 0x8A, 0xB4)), ("Calendar", "\uE787", new(0xC4, 0x64, 0x4C)),
            ("Photos", "\uE8B9", new(0x44, 0x93, 0x78)), ("Notes", "\uE70B", new(0xBF, 0x90, 0x2E)), ("Maps", "\uE707", new(0x3C, 0x89, 0x98)),
        ];
        for (int i = 0; i < 3; i++) apps.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 2; i++) apps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < made.Length; i++)
        {
            var app = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center };
            app.Children.Add(new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Opaque(made[i].Colour)),
                Child = new FontIcon { Glyph = made[i].Glyph, FontSize = 12, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
            });
            app.Children.Add(Fixed(new() { Text = made[i].Name, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center }));
            Grid.SetColumn(app, i % 3);
            Grid.SetRow(app, i / 3);
            apps.Children.Add(app);
        }
        left.Children.Add(apps);

        var menu = new Grid { Width = 300, Height = 158, CornerRadius = new CornerRadius(7, 7, 0, 0), VerticalAlignment = VerticalAlignment.Bottom, BorderThickness = new Thickness(1, 1, 1, 0) };
        menu.ColumnDefinitions.Add(new ColumnDefinition());
        menu.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
        Grid.SetColumnSpan(blur, 2);
        Grid.SetColumnSpan(tint, 2);
        Grid.SetColumn(rail, 1);
        Grid.SetColumn(right, 1);
        foreach (var part in new UIElement[] { blur, tint, rail, left, right }) menu.Children.Add(part);
        var wall = new Grid { Height = 172, Background = stripes, CornerRadius = new CornerRadius(7, 7, 0, 0), IsHitTestVisible = false };
        wall.Children.Add(menu);
        AutomationProperties.SetName(wall, "Sample of the menu");
        AutomationProperties.SetAccessibilityView(menu, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);

        void Paint()
        {
            var settings = App.Settings.Current;
            bool light = Root.ActualTheme == ElementTheme.Light;
            var colour = PanelBackdrop.TintColor(settings.GlassTint, light);
            float cover = settings.GlassBlur ? GlassLook.Coverage(settings.GlassOpacity) : GlassLook.ClearAlpha(settings.GlassOpacity);
            blur.Visibility = settings.GlassBlur ? Visibility.Visible : Visibility.Collapsed;
            tint.Background = new SolidColorBrush(Windows.UI.Color.FromArgb((byte)Math.Round(cover * 255), colour.R, colour.G, colour.B));
            rail.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(light ? (byte)0x38 : (byte)0x0D, 255, 255, 255));
            search.Background = new SolidColorBrush(light ? Windows.UI.Color.FromArgb(0x24, 0x0F, 0x14, 0x28) : Windows.UI.Color.FromArgb(0x80, 0, 0, 0));
            menu.BorderBrush = new SolidColorBrush(light ? Windows.UI.Color.FromArgb(0x21, 0, 0, 0) : Windows.UI.Color.FromArgb(0x1F, 255, 255, 255));
            right.Children.Clear();
            var panel = PanelIcons.Panel(wallpaper[1..4], new Rgb(colour.R, colour.G, colour.B), light, cover);
            bool colored = PanelIcons.Show(settings.ColoredIcons, PanelBackdrop.HighContrast() == true);
            foreach (var (name, icon, glyph) in new[] { ("Documents", PanelIcons.Documents, "\uE8A5"), ("Pictures", PanelIcons.Pictures, "\uE8B9"), ("PC", PanelIcons.Pc, "\uE7F4"), ("Settings", PanelIcons.Settings, "\uE713") })
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Height = 20 };
                row.Children.Add(colored ? MenuWindow.DrawIcon(icon, panel, light) : new FontIcon { Glyph = glyph, FontSize = 15, Width = 18 });
                row.Children.Add(Fixed(new() { Text = name, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }));
                right.Children.Add(row);
            }
        }
        return new(setting, new Border { Child = wall }, null, null) { Update = Paint };
    }
}
