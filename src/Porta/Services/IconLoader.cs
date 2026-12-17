using System.Collections.Concurrent;
using Microsoft.UI.Dispatching;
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
