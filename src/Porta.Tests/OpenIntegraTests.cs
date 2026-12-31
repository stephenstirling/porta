using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// "Open Integra's updates": says "Opening Integra..." at once, passes a running Integra the right to come to the front,
/// waits until Integra's window is really in front, and shows any failure in the settings window itself.
/// </summary>
[Trait(RecordingTestFramework.Timing, "")]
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
    public void The_status_line_is_in_the_settings_window_beside_the_button()
    {
        var window = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "SettingsWindow.Lines.cs"));
        var line = window[window.IndexOf("private Line UpdatesLine(", StringComparison.Ordinal)..window.IndexOf("private void ShowOpenIntegraStatus(", StringComparison.Ordinal)];
        Assert.Contains("words.Children.Add(status);", line);
        Assert.Contains("Content = \"Open Integra's updates\"", line);
        Assert.Contains("AutomationLiveSetting.Polite", line); // a screen reader says it as it changes
    }

    [Fact]
    public void The_click_says_Opening_Integra_first_and_every_failure_goes_to_the_status_line()
    {
        var menu = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "SettingsWindow.Lines.cs")).Replace("\r\n", "\n");
        var click = menu[menu.IndexOf("private async Task OpenIntegraAsync", StringComparison.Ordinal)..];
        click = click[..click.IndexOf("\n    }\n", StringComparison.Ordinal)];
        int opening = click.IndexOf("ShowOpenIntegraStatus(\"Opening Integra", StringComparison.Ordinal);
        int letForward = click.IndexOf("Integra.LetRunningIntegraComeForward()", StringComparison.Ordinal);
        int start = click.IndexOf("Integra.TryOpen(", StringComparison.Ordinal);
        Assert.True(opening > 0 && opening < letForward && letForward < start);
        Assert.Contains("Integra.WaitUntilInFrontAsync(", click);
        Assert.DoesNotContain("ShowMessageAsync", click); // a dialog over the open panel may never be seen
        Assert.Equal(6, click.Split("ShowOpenIntegraStatus(").Length - 1); // opening, can't start, not ready, kept behind, cleared, exception
    }

    private static string SourceDir([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
