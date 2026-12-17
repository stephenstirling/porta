using System.Runtime.CompilerServices;
using Porta.Models;
using Xunit;

namespace Porta.Tests;

/// <summary>Ctrl+Shift+Enter (run as administrator) and Ctrl+Enter (open file location) on search results.</summary>
public sealed class SearchShortcutTests
{
    private static readonly AppEntry Garden = new() { Id = @"{6D809377-6AF0-444B-8957-A3773F02200E}\Garden\garden.exe", Name = "Garden Planner" };
    private static readonly PathEntry Notes = new() { Name = "notes.txt", FullPath = @"C:\Users\someone\Documents\notes.txt", IsFolder = false };
    private static readonly WikiEntry Article = new() { Title = "Lantern", Url = "https://en.wikipedia.org/wiki/Lantern" };

    [Fact]
    public void The_keys_choose_the_action()
    {
        Assert.Equal(EnterAction.Open, SearchShortcut.For(Garden, ctrl: false, shift: false));
        Assert.Equal(EnterAction.RunAsAdministrator, SearchShortcut.For(Garden, ctrl: true, shift: true));
        Assert.Equal(EnterAction.OpenFileLocation, SearchShortcut.For(Garden, ctrl: true, shift: false));
        Assert.Equal(EnterAction.OpenFileLocation, SearchShortcut.For(Notes, ctrl: true, shift: false));
        // Files can't run as administrator from here, and other rows just do their usual thing.
        Assert.Equal(EnterAction.Open, SearchShortcut.For(Notes, ctrl: true, shift: true));
        Assert.Equal(EnterAction.Open, SearchShortcut.For(Article, ctrl: true, shift: false));
        Assert.Equal(EnterAction.Open, SearchShortcut.For(Garden, ctrl: false, shift: true));
    }

    [Fact]
    public void Tooltips_show_the_shortcuts()
    {
        Assert.Equal("Garden Planner\nCtrl+Shift+Enter: run as administrator\nCtrl+Enter: open file location",
            SearchShortcut.AppTooltip("Garden Planner", hasFileLocation: true));
        Assert.Equal("Garden Planner\nCtrl+Shift+Enter: run as administrator", SearchShortcut.AppTooltip("Garden Planner", hasFileLocation: false));
        Assert.Equal(@"C:\Users\someone\Documents\notes.txt" + "\nCtrl+Enter: show in folder", SearchShortcut.PathTooltip(Notes.FullPath));
    }

    [Fact]
    public void The_shortcuts_are_wired_to_the_search_box_and_the_result_rows()
    {
        var code = Source("MenuWindow.xaml.cs");
        int command = code.IndexOf("case VirtualKey.Enter when searching && CommandRunner.IsCommand(SearchBox.Text):", StringComparison.Ordinal);
        int ctrl = code.IndexOf("case VirtualKey.Enter when searching && IsKeyDown(VirtualKey.Control):", StringComparison.Ordinal);
        int plain = code.IndexOf("case VirtualKey.Enter when searching:", StringComparison.Ordinal);
        Assert.True(command > 0 && command < ctrl && ctrl < plain); // "> command" lines keep their own Ctrl+Shift+Enter
        Assert.Contains("switch (SearchShortcut.For(item, ctrl, shift))", code);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(Source("MenuWindow.xaml"),
            "ContainerContentChanging=\"SearchRow_ContainerContentChanging\"").Count);
    }

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));
}
