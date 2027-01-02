using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Porta.Models;
using Porta.Services;
using VirtualKey = Windows.System.VirtualKey;

namespace Porta;

/// <summary>Recent, a grid of pictures above a list: its tooltips, right-click menu, and hiding items. Hiding never touches a file or Windows' own list.</summary>
public sealed partial class MenuWindow
{
    private readonly System.Collections.ObjectModel.ObservableCollection<RecentItem> _recentTiles = [];

    private void RefreshRecent()
    {
        var s = App.Settings.Current;
        bool show = s.ShowRecent;
        List<RecentItem> tiles = [], files = [];
        if (show && s.ShowRecentPreviews && s.RecentPictureGrid)
        {
            (tiles, files) = RecentFiles.LoadWithPictures(_recentRows, s.ExcludedFolders, RecentHidden.Current);
            var (tileRows, listRows) = MenuLayout.SplitRecent(_recentSpace, tiles.Count, files.Count);
            if (tileRows == 0 && tiles.Count > 0) (tiles, files) = ([], RecentFiles.Load(_recentRows, s.ExcludedFolders, RecentHidden.Current));
            tiles = tiles.Take(tileRows * RecentPictures.Columns).ToList();
            files = files.Take(listRows).ToList();
        }
        else if (show) files = RecentFiles.Load(_recentRows, s.ExcludedFolders, RecentHidden.Current);

        // Every tile has its place and size from the start; the pictures follow.
        RecentTiles.Visibility = tiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        int tileRowsShown = (tiles.Count + RecentPictures.Columns - 1) / RecentPictures.Columns;
        RecentTiles.Height = Math.Max(0, MenuLayout.TilesHeight(tileRowsShown) - MenuLayout.UnderTiles); // the space under them is its margin, so no more than whole rows can show
        FitTiles();
        RecentHeader.Visibility = RecentList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _recentTiles.Clear();
        foreach (var item in tiles)
        {
            App.Icons.RequestPreview(item, item.TargetPath, TileCell - MenuLayout.TileGapX, MenuLayout.TileHeight - (item.IsSession ? MenuLayout.SessionEdge : 0));
            _recentTiles.Add(item);
        }
        _recent.Clear();
        foreach (var item in files)
        {
            _recent.Add(item);
            App.Icons.RequestDrawnAt(item, item.LinkPath, MenuLayout.RecentIconSize);
            App.Icons.RequestPreview(item, item.TargetPath, MenuLayout.RecentIconSize);
        }
        int count = tiles.Count + files.Count;
        RecentEmpty.Visibility = show && count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearRecentButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private double TileCell => MenuLayout.TileCellWidth(PinnedPanel.ActualWidth, Root.XamlRoot?.RasterizationScale ?? 1);

    private void RecentTiles_SizeChanged(object sender, SizeChangedEventArgs e) => FitTiles();

    private void FitTiles()
    {
        if (PinnedPanel.ActualWidth > 0 && RecentTiles.ItemsPanelRoot is ItemsWrapGrid panel) panel.ItemWidth = TileCell;
    }

    /// <summary>
    /// Looks at Recent again while the menu is closed, a moment after a file was opened, so that pictures that belong together
    /// are already on one tile when the menu opens.
    /// </summary>
    internal async void WatchRecent(Task read)
    {
        if (!Directory.Exists(RecentFiles.Folder)) return;
        var soon = DispatcherQueue.CreateTimer();
        (soon.Interval, soon.IsRepeating) = (TimeSpan.FromSeconds(2), false);
        soon.Tick += (_, _) => PrepareRecent();
        _recentWatcher = new FileSystemWatcher(RecentFiles.Folder, "*.lnk") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
        // Not TryEnqueue(soon.Start): a method of a Windows object is passed on as that object, which isn't a callback. That
        // throws here, on the watcher's own thread, and ends Porta.
        FileSystemEventHandler changed = (_, _) => DispatcherQueue.TryEnqueue(() => soon.Start());
        _recentWatcher.Created += changed;
        _recentWatcher.Changed += changed;
        _recentWatcher.EnableRaisingEvents = true;
        await Task.WhenAny(read); // the shortcuts are being read in the background
        PrepareRecent();
    }

    private FileSystemWatcher? _recentWatcher;

    private void PrepareRecent()
    {
        var s = App.Settings.Current;
        if (!IsOpen && s is { ShowRecent: true, ShowRecentPreviews: true, RecentPictureGrid: true })
            _ = RecentFiles.LoadWithPictures(_recentRows, s.ExcludedFolders, RecentHidden.Current);
    }

    /// <summary>The picture fades in, unless Windows' "Animation effects" is off.</summary>
    private void TilePicture_Loaded(object sender, RoutedEventArgs e) =>
        ((UIElement)sender).OpacityTransition = _uiSettings.AnimationsEnabled ? new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) } : null;

    private void Recent_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is RecentItem item) OpenRecent(item);
    }

    private void OpenRecent(RecentItem item)
    {
        HideMenu();
        Launcher.Open(item.OpensFolder ? item.Folder : item.LinkPath);
    }

    private void ShowRecentInFolder(RecentItem item)
    {
        HideMenu();
        if (item.OpensFolder) Launcher.Open(item.Folder);
        else Launcher.ShowInFolder(item.TargetPath);
    }

    private void Recent_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not RecentItem item) return;
        var tip = new StackPanel { Spacing = 2 };
        tip.Children.Add(new TextBlock { Text = item.TileTitle, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        foreach (var line in new[] { item.Folder, item.Opened })
            if (line.Length > 0) tip.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        ToolTipService.SetToolTip(args.ItemContainer, tip);
        AutomationProperties.SetName(args.ItemContainer, ReferenceEquals(sender, RecentTiles) ? item.TileSpoken : $"{item.Name}, {item.When}");
    }

    // ---------- Right-click menu ----------

    /// <summary>Right click, a long touch, the menu key or Shift+F10.</summary>
    private void Recent_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source) return;
        var item = (source as SelectorItem)?.Content as RecentItem ?? source.DataContext as RecentItem;
        if (item is null || ((ListViewBase)sender).ContainerFromItem(item) is not SelectorItem row) return;
        if (e.TryGetPosition(row, out var point)) RecentMenu(item).ShowAt(row, point);
        else RecentMenu(item).ShowAt(row);
        e.Handled = true;
    }

    private MenuFlyout RecentMenu(RecentItem item)
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, string keys, Action act)
        {
            var line = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, KeyboardAcceleratorTextOverride = keys };
            line.Click += (_, _) => act();
            menu.Items.Add(line);
        }
        if (item.OpensFolder)
        {
            Add("Open folder", "\uE8B7", "Enter", () => OpenRecent(item));
            Add("Copy folder path", "\uE8C8", "Ctrl+Shift+C", () => CopyRecent(item));
        }
        else
        {
            Add("Open", "\uE8A7", "Enter", () => OpenRecent(item));
            Add("Show in folder", "\uED43", SearchShortcut.OpenLocationKeys, () => ShowRecentInFolder(item));
            Add("Copy path", "\uE8C8", "Ctrl+Shift+C", () => CopyRecent(item));
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(item.IsSession ? $"Remove these {item.Session.Count} from Recent files" : "Remove from Recent files", "\uE711", "",
            () => HideFromRecent(item, () => RecentHidden.Current.Remove(item.IsSession ? item.Session.Select(p => p.TargetPath) : [item.TargetPath], DateTime.UtcNow)));
        if (item.FolderToHide is { } folder)
            Add($"Hide this folder from Recent files ({RecentItem.FolderName(folder)})", "\uED1A", "", () => HideFromRecent(item, () => ExcludeFolder(folder)));
        return menu;
    }

    private void CopyRecent(RecentItem item) => Copy(item.OpensFolder ? item.Folder : item.TargetPath);

    private static void ExcludeFolder(string folder)
    {
        var folders = App.Settings.Current.ExcludedFolders;
        if (RecentItems.IsExcluded(folder, folders.Select(RecentItems.NormalizeFolder).OfType<string>())) return;
        folders.Add(folder);
        App.Settings.Save();
    }

    /// <summary>Hides it, and moves the keyboard to the tile or row that takes its place.</summary>
    private void HideFromRecent(RecentItem item, Action hide)
    {
        int at = _recentTiles.IndexOf(item) is >= 0 and var tile ? tile : _recentTiles.Count + _recent.IndexOf(item);
        hide();
        RefreshRecent();
        RefreshPathRows();
        _settings?.Refresh();
        // After the menu has closed and given the focus back.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            PinnedPanel.UpdateLayout();
            int left = _recentTiles.Count + _recent.Count;
            if (left == 0 || !FocusRecent(Math.Clamp(at, 0, left - 1), FocusState.Programmatic)) SearchBox.Focus(FocusState.Programmatic);
        });
    }

    /// <summary>Counts the tiles first, then the list.</summary>
    private bool FocusRecent(int at, FocusState how)
    {
        var container = at < _recentTiles.Count ? RecentTiles.ContainerFromIndex(at) : RecentList.ContainerFromIndex(at - _recentTiles.Count);
        return container is SelectorItem item && item.Focus(how);
    }

    /// <summary>The arrow keys among the tiles, down into the list and back up. Without tiles the list does it all itself.</summary>
    private bool MoveInRecent(VirtualKey key)
    {
        if (_recentTiles.Count == 0 || FocusManager.GetFocusedElement(Root.XamlRoot) is not SelectorItem { Content: RecentItem item }) return false;
        int tile = _recentTiles.IndexOf(item);
        int at = tile >= 0 ? tile : _recentTiles.Count + _recent.IndexOf(item);
        if (at > _recentTiles.Count) return false;
        var arrow = key switch
        {
            VirtualKey.Left => RecentPictures.Arrow.Left,
            VirtualKey.Right => RecentPictures.Arrow.Right,
            VirtualKey.Up => RecentPictures.Arrow.Up,
            _ => RecentPictures.Arrow.Down,
        };
        FocusRecent(RecentPictures.Step(at, _recentTiles.Count, _recentTiles.Count + _recent.Count, arrow), FocusState.Keyboard);
        return true;
    }

    /// <summary>The menu's shortcuts, on the row that has the keyboard.</summary>
    private bool RecentShortcut(VirtualKey key)
    {
        if (!IsKeyDown(VirtualKey.Control) || FocusManager.GetFocusedElement(Root.XamlRoot) is not SelectorItem { Content: RecentItem item }) return false;
        bool shift = IsKeyDown(VirtualKey.Shift);
        if (key == VirtualKey.Enter && !shift) ShowRecentInFolder(item);
        else if (key == VirtualKey.C && shift) CopyRecent(item);
        else return false;
        return true;
    }

    private async void ClearRecent_Click(object sender, RoutedEventArgs e)
    {
        if (_confirmDialog is not null) return;
        _confirmDialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = "Clear Recent files?",
            Content = "This empties the list in Porta. Your files and Windows' own recent list stay as they are. An item comes back when you open it again.",
            PrimaryButtonText = "Clear Recent files",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        var answer = await _confirmDialog.ShowAsync();
        _confirmDialog = null;
        if (answer != ContentDialogResult.Primary) return;
        RecentHidden.Current.Clear(DateTime.UtcNow);
        RefreshRecent();
        RefreshPathRows();
        SearchBox.Focus(FocusState.Programmatic);
    }
}
