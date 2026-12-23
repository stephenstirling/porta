using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// "Open Integra's updates": says "Opening Integra..." at once, passes a running Integra the right to come to the front,
/// closes the menu only once Integra's window is really in front, and shows any failure in the settings panel itself.
/// </summary>
public class OpenIntegraTests
{
    [Fact]
    public async Task Waiting_for_Integra_in_front_stops_as_soon_as_it_is()
    {
        Assert.True(await Integra.WaitUntilInFrontAsync(42, () => 42, TimeSpan.FromSeconds(3)));

        int checks = 0;
        Assert.True(await Integra.WaitUntilInFrontAsync(42, () => ++checks < 3 ? 7 : 42, TimeSpan.FromSeconds(3)));
        Assert.Equal(3, checks);
    }

    [Fact]
    public async Task Integra_kept_behind_other_windows_is_reported_after_the_timeout()
    {
        var started = DateTime.UtcNow;
        Assert.False(await Integra.WaitUntilInFrontAsync(42, () => 7, TimeSpan.FromMilliseconds(200)));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void The_status_line_is_in_the_settings_panel_under_the_button()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml"));
        int flyout = xaml.IndexOf("x:Name=\"PaletteFlyout\"", StringComparison.Ordinal);
        int flyoutEnd = xaml.IndexOf("</Flyout>", flyout, StringComparison.Ordinal);
        int button = xaml.IndexOf("x:Name=\"OpenIntegraButton\"", StringComparison.Ordinal);
        int status = xaml.IndexOf("x:Name=\"OpenIntegraStatus\"", StringComparison.Ordinal);
        Assert.True(flyout < button && button < status && status < flyoutEnd);
    }

    [Fact]
    public void The_click_says_Opening_Integra_first_and_every_failure_goes_to_the_status_line()
    {
        var menu = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml.cs")).Replace("\r\n", "\n");
        var click = menu[menu.IndexOf("private async void OpenIntegra_Click", StringComparison.Ordinal)..];
        click = click[..click.IndexOf("\n    }\n", StringComparison.Ordinal)];
        int opening = click.IndexOf("ShowOpenIntegraStatus(\"Opening Integra", StringComparison.Ordinal);
        int letForward = click.IndexOf("Integra.LetRunningIntegraComeForward()", StringComparison.Ordinal);
        int start = click.IndexOf("Integra.TryOpen(", StringComparison.Ordinal);
        Assert.True(opening > 0 && opening < letForward && letForward < start);
        Assert.Contains("Integra.WaitUntilInFrontAsync(", click);
        Assert.DoesNotContain("ShowMessageAsync", click); // a dialog over the open panel may never be seen
        Assert.Equal(5, click.Split("ShowOpenIntegraStatus(").Length - 1); // opening, can't start, not ready, kept behind, exception
    }

    private static string SourceDir([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
