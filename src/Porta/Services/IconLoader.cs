using System.Collections.Concurrent;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using Porta.Models;

namespace Porta.Services;

/// <summary>Loads icons one by one on a background thread so the menu never waits for them.</summary>
public sealed class IconLoader
{
    private enum Slot { IfEmpty, Main, Small }

    private readonly BlockingCollection<(IconItem Item, string Path, int Size, Slot Slot)> _queue = new();
    private readonly DispatcherQueue _ui;

    public IconLoader(DispatcherQueue ui, double scale)
    {
        _ui = ui;
        Scale = scale;
        var worker = new Thread(Work) { IsBackground = true, Name = "Porta icons" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    /// <summary>The display scale icons are made for: the screen the menu opens on.</summary>
    public double Scale { get; private set; }

    /// <summary>The menu opened on a screen with another scale: icons drawn with <see cref="RequestDrawnAt"/> should be made again.</summary>
    public event Action? ScaleChanged;

    public void SetScale(double scale)
    {
        if (Math.Abs(scale - Scale) < 0.01) return;
        Scale = scale;
        ScaleChanged?.Invoke();
    }

    /// <summary>
    /// The pixel size for an icon drawn <paramref name="dips"/> across at <paramref name="scale"/>: 34 at 100%, 43 at 125%,
    /// 51 at 150%. Halves round up, as WinUI's layout rounding does (42.5 is drawn 43 px wide).
    /// </summary>
    public static int PixelsFor(double dips, double scale) => (int)Math.Round(dips * scale, MidpointRounding.AwayFromZero);

    /// <summary>A pixel size of its own (covers, badges); only fills an empty icon, as a store cover may come first.</summary>
    public void Request(IconItem item, string path, int size = 64) => _queue.Add((item, path, size, Slot.IfEmpty));

    /// <summary>
    /// An icon drawn <paramref name="dips"/> across: Windows makes it at exactly that many pixels for the current scale,
    /// from the icon's own artwork, so it's shown 1:1 and never shrunk on screen. <paramref name="small"/> fills
    /// <see cref="IconItem.SmallIcon"/> (an app's row icon) instead of the main one.
    /// </summary>
    public void RequestDrawnAt(IconItem item, string path, double dips, bool small = false) =>
        _queue.Add((item, path, PixelsFor(dips, Scale), small ? Slot.Small : Slot.Main));

    // ---------- Previews (Recent and recent files in search) ----------

    /// <summary>Previews made this session, so a row shows last time's at once when the menu opens. UI thread only.</summary>
    private readonly Dictionary<(string Path, int Width, int Height), WriteableBitmap> _previewsShown = [];

    /// <summary>Windows' answers by file, size and last change, so an unchanged file is never read again. Shell thread only.</summary>
    private static readonly Dictionary<(string Path, int Width, int Height), (DateTime Written, ShellIcons.Pixels? Pixels)> PreviewCache = [];

    /// <summary>
    /// Whether a preview may be looked for at all: the setting is on and the path is a local file path. Network paths
    /// are left alone so a sleeping drive is never woken. Reads nothing, so with the setting off no file is touched.
    /// </summary>
    public static bool MayPreview(string? path, bool settingOn) =>
        settingOn && !string.IsNullOrWhiteSpace(path) && !path.StartsWith(@"\\", StringComparison.Ordinal) && Path.IsPathFullyQualified(path);

    /// <summary>
    /// A real preview drawn <paramref name="dips"/> across, made by Windows at exactly that many pixels for the current
    /// scale, on the shared shell thread (one at a time, never on several threads). The row keeps its icon until the
    /// preview arrives, and for files without one. Turning the setting off takes previews away.
    /// With <paramref name="heightDips"/> it is cut to a tile of that shape, otherwise square.
    /// </summary>
    public void RequestPreview(IconItem item, string? path, double dips, double? heightDips = null)
    {
        if (!MayPreview(path, App.Settings.Current.ShowRecentPreviews))
        {
            item.PreviewPixels = 0;
            item.Preview = null;
            return;
        }
        var size = PixelsFor(dips, Scale);
        if (item.PreviewPixels == size) return; // asked already
        item.PreviewPixels = size;
        var height = heightDips is { } h ? PixelsFor(h, Scale) : size;
        var key = (path!, size, height);
        item.Preview = _previewsShown.GetValueOrDefault(key); // last time's at once; checked again below

        _ = Sta.Shell(() => LoadPreview(path!, size, height)).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            var (pixels, changed) = t.Result;
            _ui.TryEnqueue(() =>
            {
                if (item.PreviewPixels != size) return; // asked again at another size meanwhile
                if (pixels is null)
                {
                    _previewsShown.Remove(key);
                    item.Preview = null;
                    return;
                }
                if (changed || !_previewsShown.TryGetValue(key, out var bitmap))
                {
                    if (_previewsShown.Count > 300) _previewsShown.Clear();
                    bitmap = ShellIcons.ToBitmap(pixels);
                    _previewsShown[key] = bitmap;
                }
                item.Preview = bitmap;
            });
        }, TaskScheduler.Default);
    }

    /// <summary>Runs on the shell thread. Folders and missing files have no preview; unchanged files come from the cache.</summary>
    private static (ShellIcons.Pixels? Pixels, bool Changed) LoadPreview(string path, int width, int height)
    {
        try
        {
            if (!File.Exists(path)) return (null, true);
            var written = File.GetLastWriteTimeUtc(path);
            if (PreviewCache.TryGetValue((path, width, height), out var hit) && hit.Written == written) return (hit.Pixels, false);
            var pixels = width == height ? ShellIcons.GetThumbnailPixels(path, width) : ShellIcons.GetTilePixels(path, width, height);
            if (PreviewCache.Count > 300) PreviewCache.Clear();
            PreviewCache[(path, width, height)] = (written, pixels);
            return (pixels, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, true);
        }
    }

    private void Work()
    {
        foreach (var (item, path, size, slot) in _queue.GetConsumingEnumerable())
        {
            var pixels = ShellIcons.GetPixels(path, size);
            if (pixels is not null)
                _ui.TryEnqueue(() =>
                {
                    switch (slot)
                    {
                        case Slot.Small: item.SmallIcon = ShellIcons.ToBitmap(pixels); break;
                        case Slot.Main: item.Icon = ShellIcons.ToBitmap(pixels); break;
                        // A store cover may have arrived while this executable icon was loading.
                        default: if (item.Icon is null) item.Icon = ShellIcons.ToBitmap(pixels); break;
                    }
                });
        }
    }
}
