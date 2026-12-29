using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The Windows Update row in the right panel and its status line.</summary>
public sealed class WindowsUpdateRowTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Theory]
    [InlineData(false, 0, WindowsUpdateState.UpToDate, "Up to date", UpdateBadge.Green)]
    [InlineData(false, 3, WindowsUpdateState.UpdatesAvailable, "Updates available", UpdateBadge.Orange)]
    [InlineData(true, 0, WindowsUpdateState.RestartRequired, "Restart required", UpdateBadge.Red)]
    [InlineData(true, 2, WindowsUpdateState.RestartRequired, "Restart required", UpdateBadge.Red)] // the restart comes first
    public void Each_status_has_its_words_and_badge(bool restart, int available, WindowsUpdateState state, string words, UpdateBadge badge)
    {
        Assert.Equal(state, WindowsUpdateRowText.From(restart, available));
        Assert.Equal(words, WindowsUpdateRowText.Status(state));
        Assert.Equal(badge, WindowsUpdateRowText.Badge(state));
    }

    [Fact]
    public void Checking_shows_while_the_first_answer_is_read()
    {
        Assert.Equal("Checking…", WindowsUpdateRowText.Status(WindowsUpdateState.Checking));
        Assert.Equal(UpdateBadge.None, WindowsUpdateRowText.Badge(WindowsUpdateState.Checking));
        Assert.Equal(WindowsUpdateState.Checking, WindowsUpdateCheck.Current); // nothing read in the tests
    }

    [Fact]
    public async Task A_failure_shows_no_status_line()
    {
        Assert.Equal(WindowsUpdateState.Unknown, WindowsUpdateRowText.From(true, null)); // Windows Update couldn't say
        Assert.Null(WindowsUpdateRowText.Status(WindowsUpdateState.Unknown));
        Assert.Equal(UpdateBadge.None, WindowsUpdateRowText.Badge(WindowsUpdateState.Unknown));

        Assert.Equal(WindowsUpdateState.Unknown, await WindowsUpdateCheck.ReadAsync(
            () => throw new InvalidOperationException("service stopped"), () => Task.FromResult<int?>(0)));
        Assert.Equal(WindowsUpdateState.Unknown, await WindowsUpdateCheck.ReadAsync(
            () => Task.FromResult(false), () => Task.FromException<int?>(new TimeoutException())));
        Assert.Equal(WindowsUpdateState.UpdatesAvailable, await WindowsUpdateCheck.ReadAsync(
            () => Task.FromResult(false), () => Task.FromResult<int?>(1)));
    }

    [Fact]
    public void Read_at_most_every_30_minutes()
    {
        var at = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(WindowsUpdateCheck.IsStale(WindowsUpdateState.Checking, at, at));
        Assert.False(WindowsUpdateCheck.IsStale(WindowsUpdateState.UpToDate, at, at.AddMinutes(29)));
        Assert.True(WindowsUpdateCheck.IsStale(WindowsUpdateState.UpToDate, at, at.AddMinutes(30)));
        Assert.False(WindowsUpdateCheck.IsStale(WindowsUpdateState.Unknown, at, at.AddMinutes(5))); // a failure isn't retried every opening
    }

    [Fact]
    public void Read_again_when_Windows_has_searched_or_installed_since()
    {
        const string before = "2026-06-15T12:00:00|2026-06-14T09:00:00";
        Assert.False(WindowsUpdateCheck.HasMoved(before, before));
        Assert.True(WindowsUpdateCheck.HasMoved(before, "2026-06-15T12:20:00|2026-06-14T09:00:00")); // searched
        Assert.True(WindowsUpdateCheck.HasMoved(before, "2026-06-15T12:00:00|2026-06-15T12:21:00")); // installed
        Assert.True(WindowsUpdateCheck.HasMoved(null, before));   // it couldn't say last time
        Assert.False(WindowsUpdateCheck.HasMoved(before, null));  // it can't say now: keep the 30 minutes

        // The times are read before the count, so an install that finishes during the count is noticed next time.
        var check = Source("Services/WindowsUpdateCheck.cs");
        int times = check.IndexOf("await Sta.Shell(LastActivity)", StringComparison.Ordinal);
        Assert.True(times > 0 && times < check.IndexOf("Sta.Shell(CountAvailable)", StringComparison.Ordinal));
    }

    [Fact]
    public void Read_again_after_a_click_on_the_row()
    {
        var code = Source("MenuWindow.xaml.cs");
        var click = code[code.IndexOf("private void WindowsUpdate_Click", StringComparison.Ordinal)..];
        Assert.Contains("WindowsUpdateCheck.ReadAgainNextTime();", click[..click.IndexOf("\n    }", StringComparison.Ordinal)]);
        Assert.Contains("if (!_readAgain && !IsStale(", Source("Services/WindowsUpdateCheck.cs"));
    }

    [Fact]
    public void Optional_updates_are_not_counted()
    {
        Assert.Contains("BrowseOnly=0", WindowsUpdateCheck.WaitingUpdates);
        Assert.Contains("IsInstalled=0 and IsHidden=0 and Type='Software'", WindowsUpdateCheck.WaitingUpdates);
        Assert.Contains("searcher.Search(WaitingUpdates)", Source("Services/WindowsUpdateCheck.cs"));
        Assert.Equal(UpdateBadge.Green, WindowsUpdateRowText.Badge(WindowsUpdateRowText.From(false, 0))); // only optional ones: "Up to date"
    }

    [Fact]
    public void Only_reads_and_only_on_the_shared_thread()
    {
        var check = Source("Services/WindowsUpdateCheck.cs");
        Assert.Contains("searcher.Online = false;", check);
        Assert.Contains("Sta.Shell(CountAvailable)", check);
        foreach (var verb in new[] { "CreateUpdateDownloader", "CreateUpdateInstaller", ".Download(", ".Install(", "Commit(", "Restart", "DetectNow", "BeginSearch", "Online = true" })
            Assert.DoesNotContain(verb, check);
        var power = Source("Services/UpdateStatus.cs");
        Assert.Contains("return _check = Sta.Shell(() => IsPending = Check());", power); // the power dot's check, reused
        Assert.DoesNotContain("Task.Run", power);
    }

    [Fact]
    public void The_row_matches_the_others_and_sits_after_Run()
    {
        var xaml = Source("MenuWindow.xaml");
        int run = xaml.IndexOf("<TextBlock Text=\"Run…\" />", StringComparison.Ordinal);
        int row = xaml.IndexOf("<Button x:Name=\"WindowsUpdateRow\" Style=\"{StaticResource RailButton}\"", StringComparison.Ordinal);
        int listEnd = xaml.IndexOf("</ScrollViewer>", row, StringComparison.Ordinal);
        Assert.True(run > 0 && row > run && listEnd > row); // in the scrolling list, so Sleep and Power stay put at any scale
        var rowXaml = xaml[row..xaml.IndexOf("</Button>", row, StringComparison.Ordinal)];
        Assert.Contains("<FontIcon x:Name=\"WindowsUpdateIcon\" Glyph=\"&#xE895;\" FontSize=\"18\" />", rowXaml); // the sync symbol, the same size
        Assert.Contains("Spacing=\"14\"", rowXaml);
        Assert.Contains("<Grid Width=\"18\" Height=\"18\" VerticalAlignment=\"Center\">", rowXaml); // centred on the two lines
        Assert.DoesNotContain("Height=\"38\"", rowXaml); // its height comes from RowLayout, one or two lines
        Assert.Contains("<Grid x:Name=\"WindowsUpdateBadge\" Width=\"11\" Height=\"11\"", rowXaml); // the badge, with its ring
        Assert.DoesNotContain("<Ellipse", rowXaml[rowXaml.IndexOf("<StackPanel VerticalAlignment=\"Center\">", StringComparison.Ordinal)..]); // no dot on the status line

        var code = Source("MenuWindow.xaml.cs");
        Assert.Contains("Launcher.Open(\"ms-settings:windowsupdate\");", code);
        Assert.Contains("DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = RefreshWindowsUpdateRowAsync());", code);
    }

    [Fact]
    public void The_setting_is_on_by_default_and_reset_with_the_appearance()
    {
        Assert.True(new PortaSettings().ShowWindowsUpdateStatus);
        Assert.Contains("Header=\"Show Windows Update status\"", Source("MenuWindow.xaml"));
        var code = Source("MenuWindow.xaml.cs");
        var reset = code[code.IndexOf("private void ResetGlassAppearance_Click", StringComparison.Ordinal)..];
        Assert.Contains("ShowWindowsUpdateStatusToggle.IsOn = true;", reset[..reset.IndexOf("\n    }", StringComparison.Ordinal)]);
    }
}
