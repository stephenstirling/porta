using System.Runtime.CompilerServices;
using Porta.Interop;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Typing "hdr" offers "Turn HDR on/off" for each HDR-capable screen. Nothing here switches HDR.</summary>
public sealed class HdrToggleTests
{
    private static HdrDisplay Screen(string name, bool on) => new(name, 1, 0, 7, on, NewApi: true);

    [Theory]
    [InlineData("hdr", true)]
    [InlineData("HD", true)]
    [InlineData(" hdr on", true)]
    [InlineData("high dynamic range", true)]
    [InlineData("h", false)]
    [InlineData("hardware", false)]
    public void Hdr_rows_show_for_hdr_words(string query, bool expected) =>
        Assert.Equal(expected, SystemCatalog.AsksForHdr(query));

    [Fact]
    public void One_row_per_screen_saying_what_it_will_do()
    {
        var one = SystemCatalog.HdrEntries([Screen("Desk Monitor", on: false)]);
        Assert.Equal("Turn HDR on", Assert.Single(one).Name);
        Assert.Equal("Display · HDR is off", one[0].Subtitle);

        var two = SystemCatalog.HdrEntries([Screen("Desk Monitor", on: true), Screen("Side Monitor", on: false)]);
        Assert.Equal(["Turn HDR off: Desk Monitor", "Turn HDR on: Side Monitor"], two.Select(e => e.Name));
        Assert.All(two, e => Assert.Equal(SystemKind.Hdr, e.Kind));
        Assert.Empty(SystemCatalog.HdrEntries([]));
    }

    [Fact]
    public void Windows_answers_are_read_bit_by_bit()
    {
        Assert.Equal((true, true), DisplayHdr.FromColorInfo2(0x10 | 0x20 | 0x1 | 0x2));
        Assert.Equal((true, false), DisplayHdr.FromColorInfo2(0x10 | 0x1));
        Assert.Equal((false, false), DisplayHdr.FromColorInfo2(0x1 | 0x40)); // wide colour only, no HDR
        Assert.Equal((true, true), DisplayHdr.FromColorInfo(0x1 | 0x2));
        Assert.Equal((false, true), DisplayHdr.FromColorInfo(0x1 | 0x2 | 0x4)); // wide colour forced: not an HDR screen
    }

    [Fact]
    public void Reading_the_screens_works_and_changes_nothing()
    {
        var before = DisplayHdr.List();
        var again = DisplayHdr.List();
        Assert.Equal(before, again); // reading twice gives the same answer; no screen was switched
    }

    [Fact]
    public void Clicking_a_row_switches_that_screen_and_Porta_never_renders_in_hdr()
    {
        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("int error = DisplayHdr.Set(screen, !screen.IsOn);", code);
        Assert.Contains("foreach (var entry in SystemCatalog.HdrEntries(DisplayHdr.List())) _system.Add(entry);", code);
        Assert.DoesNotContain("DisplayHdr.Set", Source("App.xaml.cs"));
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));
}
