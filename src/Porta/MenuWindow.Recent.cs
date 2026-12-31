using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Porta.Models;
using Porta.Services;
using VirtualKey = Windows.System.VirtualKey;

namespace Porta;

/// <summary>The Recent list: its tooltips, right-click menu, and hiding items. Hiding never touches a file or Windows' own list.</summary>
public sealed partial class MenuWindow
{
    private void RefreshRecent()
    {
        _recent.Clear();
        bool show = App.Settings.Current.ShowRecent;
        RecentHeader.Visibility = RecentList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            foreach (var item in RecentFiles.Load(_recentRows, App.Settings.Current.ExcludedFolders, RecentHidden.Current))
            {
                _recent.Add(item);
                App.Icons.RequestDrawnAt(item, item.LinkPath, MenuLayout.RecentIconSize);
                App.Icons.RequestPreview(item, item.TargetPath, MenuLayout.RecentIconSize);
            }
        }
        RecentEmpty.Visibility = show && _recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearRecentButton.Visibility = _recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Recent_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is RecentItem item) OpenRecent(item);
    }

    private void OpenRecent(RecentItem item)
    {
        HideMenu();
        Launcher.Open(item.LinkPath);
    }

    private void ShowRecentInFolder(RecentItem item)
    {
        HideMenu();
        Launcher.ShowInFolder(item.TargetPath);
    }

    private void Recent_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not RecentItem item) return;
        var tip = new StackPanel { Spacing = 2 };
        tip.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        foreach (var line in new[] { item.Folder, item.Opened })
            if (line.Length > 0) tip.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        ToolTipService.SetToolTip(args.ItemContainer, tip);
        AutomationProperties.SetName(args.ItemContainer, $"{item.Name}, {item.When}");
    }

    // ---------- Right-click menu ----------

    /// <summary>Right click, a long touch, the menu key or Shift+F10.</summary>
    private void Recent_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source) return;
        var item = (source as ListViewItem)?.Content as RecentItem ?? source.DataContext as RecentItem;
        if (item is null || RecentList.ContainerFromItem(item) is not ListViewItem row) return;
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
        Add("Open", "\uE8A7", "Enter", () => OpenRecent(item));
        Add("Show in folder", "\uED43", SearchShortcut.OpenLocationKeys, () => ShowRecentInFolder(item));
        Add("Copy path", "\uE8C8", "Ctrl+Shift+C", () => Copy(item.TargetPath));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Remove from Recent", "\uE711", "", () => HideFromRecent(item, () => RecentHidden.Current.Remove(item.TargetPath, DateTime.UtcNow)));
        if (item.FolderToHide is { } folder)
            Add($"Hide this folder from Recent ({RecentItem.FolderName(folder)})", "\uED1A", "", () => HideFromRecent(item, () => ExcludeFolder(folder)));
        return menu;
    }

    private static void ExcludeFolder(string folder)
    {
        var folders = App.Settings.Current.ExcludedFolders;
        if (RecentItems.IsExcluded(folder, folders.Select(RecentItems.NormalizeFolder).OfType<string>())) return;
        folders.Add(folder);
        App.Settings.Save();
    }

    /// <summary>Hides it, and moves the keyboard to the row that takes its place.</summary>
    private void HideFromRecent(RecentItem item, Action hide)
    {
        int at = _recent.IndexOf(item);
        hide();
        RefreshRecent();
        RefreshPathRows();
        _settings?.Refresh();
        // After the menu has closed and given the focus back.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            RecentList.UpdateLayout();
            if (_recent.Count > 0 && RecentList.ContainerFromIndex(Math.Clamp(at, 0, _recent.Count - 1)) is ListViewItem row) row.Focus(FocusState.Programmatic);
            else SearchBox.Focus(FocusState.Programmatic);
        });
    }

    /// <summary>The menu's shortcuts, on the row that has the keyboard.</summary>
    private bool RecentShortcut(VirtualKey key)
    {
        if (!IsKeyDown(VirtualKey.Control) || FocusManager.GetFocusedElement(Root.XamlRoot) is not ListViewItem { Content: RecentItem item }) return false;
        bool shift = IsKeyDown(VirtualKey.Shift);
        if (key == VirtualKey.Enter && !shift) ShowRecentInFolder(item);
        else if (key == VirtualKey.C && shift) Copy(item.TargetPath);
        else return false;
        return true;
    }

    private async void ClearRecent_Click(object sender, RoutedEventArgs e)
    {
        if (_confirmDialog is not null) return;
        _confirmDialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = "Clear Recent?",
            Content = "This empties the list in Porta. Your files and Windows' own recent list stay as they are. An item comes back when you open it again.",
            PrimaryButtonText = "Clear Recent",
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
