using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Porta.Models;
using Porta.Services;

namespace Porta;

/// <summary>"Recent apps": one row of icons under Pinned, without the apps that are pinned. Gone when there are none.</summary>
public sealed partial class MenuWindow
{
    private readonly System.Collections.ObjectModel.ObservableCollection<RecentApp> _recentApps = [];
    private readonly Dictionary<string, RecentApp> _recentAppIcons = new(StringComparer.OrdinalIgnoreCase); // kept, so the icons are there when the menu opens

    private void RefreshRecentApps()
    {
        List<AppEntry> apps = [];
        if (App.Settings.Current.ShowRecentApps)
            apps = RecentApps.Pick(App.Catalog.Known, AppUsage.LastUsed, RecentApps.ReadWindows(),
                id => App.Settings.IsPinned(id) || App.Settings.IsHidden(id), RecentApps.Hidden, MenuLayout.RecentAppsThatFit(PinnedPanel.ActualWidth, RecentAppsLabel.ActualWidth));

        if (!apps.SequenceEqual(_recentApps.Select(a => a.App)))
        {
            _recentApps.Clear();
            foreach (var app in apps) _recentApps.Add(RecentAppFor(app));
            SavePinsSoon();
        }
        var shown = apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (RecentAppsRow.Visibility == shown) return;
        RecentAppsRow.Visibility = shown;
        UpdatePinnedAndRecentSplit();
    }

    private RecentApp RecentAppFor(AppEntry app)
    {
        if (_recentAppIcons.TryGetValue(app.Id, out var known) && ReferenceEquals(known.App, app)) return known;
        var item = _recentAppIcons[app.Id] = new RecentApp(app);
        App.Icons.RequestDrawnAt(item, app.ShellPath, MenuLayout.RecentAppIconSize);
        return item;
    }

    /// <summary>The menu moved to a screen with another scale.</summary>
    private void RedrawRecentApps()
    {
        foreach (var item in _recentAppIcons.Values) App.Icons.RequestDrawnAt(item, item.App.ShellPath, MenuLayout.RecentAppIconSize);
    }

    private void RecentApps_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is RecentApp item) Launch(item.App);
    }

    private void RecentApps_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not RecentApp item) return;
        ToolTipService.SetToolTip(args.ItemContainer, item.Name);
        AutomationProperties.SetName(args.ItemContainer, item.Name);
    }

    /// <summary>Right click, a long touch, the menu key or Shift+F10: an app's usual menu, and a way out of the row.</summary>
    private void RecentApps_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source) return;
        var item = (source as SelectorItem)?.Content as RecentApp ?? source.DataContext as RecentApp;
        if (item is null || RecentAppsList.ContainerFromItem(item) is not SelectorItem icon) return;
        var menu = AppMenu(item.App);
        var remove = new MenuFlyoutItem { Text = "Remove from Recent apps", Icon = new FontIcon { Glyph = "\uE711" } };
        remove.Click += (_, _) => RemoveRecentApp(item);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(remove);
        if (e.TryGetPosition(icon, out var point)) menu.ShowAt(icon, point);
        else menu.ShowAt(icon);
        e.Handled = true;
    }

    /// <summary>Only hides it here until it is opened again. The keyboard goes to the app that takes its place.</summary>
    private void RemoveRecentApp(RecentApp item)
    {
        int at = _recentApps.IndexOf(item);
        RecentApps.Hidden.Remove(item.App.Id, DateTime.UtcNow);
        RefreshRecentApps();
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            PinnedPanel.UpdateLayout();
            if (_recentApps.Count == 0 || RecentAppsList.ContainerFromIndex(Math.Clamp(at, 0, _recentApps.Count - 1)) is not SelectorItem next
                || !next.Focus(FocusState.Programmatic)) SearchBox.Focus(FocusState.Programmatic);
        });
    }
}
