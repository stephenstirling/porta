using Microsoft.UI.Xaml;
using Porta.Models;
using Porta.Services;

namespace Porta;

/// <summary>Pinned before Windows has listed the installed apps: from Porta's own small cache, never empty without a word.</summary>
public sealed partial class MenuWindow
{
    /// <summary>At the start. Pins the cache doesn't know, as on the first start with it, are asked of Windows one by one.</summary>
    private void ShowSavedPins()
    {
        RebuildPinned();
        var missing = PinnedIds().Where(id => !App.Catalog.TryGet(id, out _)).ToList();
        StartTimes.Mark($"saved pins shown ({missing.Count} of {PinnedIds().Count()} not in the cache)");
        if (missing.Count > 0) _ = LookUpPinsAsync(missing);
    }

    private async Task LookUpPinsAsync(List<string> ids)
    {
        // A thread of its own: the shared one is reading the whole list, which is what takes long.
        var found = await Sta.Run(() => ids.Select(id => (Id: id, Name: ShellIcons.NameOf("shell:AppsFolder\\" + id))).Where(a => a.Name is not null).ToList());
        if (App.Catalog.IsLoaded || found.Count == 0) return;
        var apps = found.ConvertAll(a => new AppEntry { Id = a.Id, Name = a.Name! });
        App.Catalog.Preload(apps);
        foreach (var app in apps) App.Icons.RequestDrawnAt(app, app.ShellPath, MenuLayout.PinnedIconSize);
        RebuildPinned();
        StartTimes.Mark($"{found.Count} more pins shown");
    }

    private static IEnumerable<string> PinnedIds() =>
        Pins.SelectMany(p => p.Kind == PinLayout.Folder ? p.Children ?? [] : [p]).Select(p => p.AppId).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>"Loading your apps…" instead of an empty Pinned, for a first start.</summary>
    private void ShowPinsLoading()
    {
        bool waiting = !App.Catalog.IsLoaded && (PinnedIds().Any() || !App.Settings.Current.FirstRunDone) && _sections.All(s => s.Tiles.Count == 0);
        PinsLoading.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Whether Pinned shows exactly what it should, so it needn't be built again.</summary>
    private bool PinsAreShown()
    {
        var wanted = PinLayout.Sections(Pins).ToList();
        if (wanted.Count != _sections.Count) return false;
        foreach (var (section, shown) in wanted.Zip(_sections))
        {
            var tiles = section.Items.Select(Tile).OfType<PinTile>().ToList();
            if (section.Header != shown.Header || tiles.Count != shown.Tiles.Count) return false;
            if (tiles.Zip(shown.Tiles).Any(t => t.First.Pin != t.Second.Pin || t.First.App != t.Second.App || !t.First.Apps.SequenceEqual(t.Second.Apps))) return false;
        }
        return true;
    }

    private string _savedPins = "";

    /// <summary>Saves the pinned and recent apps for the next start: once per start, and when they change. In the background.</summary>
    private async void SavePinsSoon()
    {
        if (!App.Catalog.IsLoaded || App.Settings.Temporary) return;
        int size = IconLoader.PixelsFor(MenuLayout.PinnedIconSize, App.Icons.Scale);
        var apps = PinnedIds().Select(id => App.Catalog.TryGet(id, out var app) ? app : null).OfType<AppEntry>()
            .Concat(_recentApps.Select(a => a.App)).Distinct().Select(a => (a.Id, a.Name, a.ShellPath)).ToList();
        var now = size + "|" + string.Join("|", apps.Select(a => a.Id + "=" + a.Name));
        if (now == _savedPins) return;
        _savedPins = now;
        await Task.Delay(2000); // several changes in a row are saved once
        if (now != _savedPins) return;
        var cache = PinCache.Current;
        _ = Sta.Run(() =>
        {
            cache.Write(apps.Select(a => (a.Id, a.Name, ShellIcons.GetPixels(a.ShellPath, size))));
            return true;
        });
    }
}
