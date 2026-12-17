using System.Runtime.CompilerServices;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Icons with smooth edges: premultiplied for WinUI, and made at the exact pixel size they're drawn at.</summary>
public sealed class IconQualityTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Fact]
    public void Soft_edge_pixels_are_premultiplied()
    {
        // BGRA: an opaque pixel, a half see-through white edge pixel, a fully clear one with stray colour.
        var pixels = new byte[] { 10, 200, 90, 255, 255, 255, 255, 128, 40, 50, 60, 0 };

        ShellIcons.Premultiply(pixels);

        Assert.Equal(new byte[] { 10, 200, 90, 255 }, pixels[0..4]);     // opaque: unchanged
        Assert.Equal(new byte[] { 128, 128, 128, 128 }, pixels[4..8]);   // colour scaled by its alpha
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, pixels[8..12]);          // clear: no colour left
        for (int i = 0; i < pixels.Length; i += 4)
            Assert.True(Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) <= pixels[i + 3]);
    }

    [Theory]
    [InlineData(1.0, 34, 24, 28)]
    [InlineData(1.25, 43, 30, 35)]
    [InlineData(1.5, 51, 36, 42)]
    public void Icons_are_made_at_the_exact_pixel_size_they_are_drawn(double scale, int pinned, int row, int pathRow)
    {
        Assert.Equal(pinned, IconLoader.PixelsFor(MenuLayout.PinnedIconSize, scale));
        Assert.Equal(row, IconLoader.PixelsFor(MenuLayout.RowIconSize, scale));
        Assert.Equal(pathRow, IconLoader.PixelsFor(MenuLayout.PathRowIconSize, scale));
    }

    [Fact]
    public void Every_list_asks_for_its_own_drawn_size()
    {
        var xaml = Source("MenuWindow.xaml");
        Assert.Contains($"<Image Source=\"{{x:Bind App.Icon, Mode=OneWay}}\" Width=\"{MenuLayout.PinnedIconSize}\" Height=\"{MenuLayout.PinnedIconSize}\" />", xaml);
        Assert.Contains($"<Image Source=\"{{x:Bind SmallIcon, Mode=OneWay}}\" Width=\"{MenuLayout.RowIconSize}\" Height=\"{MenuLayout.RowIconSize}\" />", xaml);
        // Recent and files in search: hidden while a real preview shows in the icon's place
        Assert.Contains($"<Image Source=\"{{x:Bind Icon, Mode=OneWay}}\" Width=\"{MenuLayout.RowIconSize}\" Height=\"{MenuLayout.RowIconSize}\" Visibility=\"{{x:Bind NoPreviewVisibility, Mode=OneWay}}\" />", xaml);
        Assert.Contains($"<Image Source=\"{{x:Bind Icon, Mode=OneWay}}\" Width=\"{MenuLayout.PathRowIconSize}\" Height=\"{MenuLayout.PathRowIconSize}\" Visibility=\"{{x:Bind NoPreviewVisibility, Mode=OneWay}}\" />", xaml);

        var catalog = Source(Path.Combine("Services", "AppCatalog.cs"));
        Assert.Contains("RequestDrawnAt(app, app.ShellPath, MenuLayout.PinnedIconSize)", catalog);           // pinned
        Assert.Contains("RequestDrawnAt(app, app.ShellPath, MenuLayout.RowIconSize, small: true)", catalog); // All apps, search
        Assert.Contains("RequestDrawnAt(item, item.LinkPath, MenuLayout.RowIconSize)", Source("MenuWindow.xaml.cs"));                  // Recent
        Assert.Contains("RequestDrawnAt(entry, entry.FullPath, MenuLayout.PathRowIconSize)", Source(Path.Combine("Services", "RecentItems.cs"))); // files in search

        // A screen with another scale remakes them.
        Assert.Contains("App.Icons.SetScale(Native.ScaleAtPoint(pointer));", Source("MenuWindow.xaml.cs"));
        Assert.Contains("Icons.ScaleChanged += () => { if (Catalog.IsLoaded) Catalog.RequestIcons(); };", Source("App.xaml.cs"));
    }
}
