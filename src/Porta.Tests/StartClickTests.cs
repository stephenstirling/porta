using System.Runtime.CompilerServices;
using Porta.Interop;
using Xunit;

namespace Porta.Tests;

/// <summary>A click on Start that Porta keeps from Windows opens the menu, or the next click goes to Windows.</summary>
public class StartClickTests
{
    private static readonly Func<bool> Visible = () => true, Hidden = () => false;

    [Fact]
    public void A_click_that_opens_the_menu_is_fine_and_the_next_one_is_Portas_too()
    {
        var guard = new StartClickGuard();
        int click = guard.Take(Hidden)!.Value;
        guard.Handled(click, opens: true);
        Assert.True(guard.Check(click, menuVisible: true));
        Assert.NotNull(guard.Take(Visible));
    }

    [Theory]
    [InlineData(true)]  // the menu opened and vanished, or Windows never showed it
    [InlineData(false)] // Porta was too busy to answer, or opening failed
    public void When_the_menu_is_not_there_the_next_click_goes_to_Windows_and_only_that_one(bool handled)
    {
        var guard = new StartClickGuard();
        int click = guard.Take(Hidden)!.Value;
        if (handled) guard.Handled(click, opens: true);
        Assert.False(guard.Check(click, menuVisible: false));
        Assert.Null(guard.Take(Hidden));
        Assert.NotNull(guard.Take(Hidden));
    }

    [Fact]
    public void When_the_second_try_opens_the_menu_the_next_click_closes_it_as_usual()
    {
        var guard = new StartClickGuard();
        int click = guard.Take(Hidden)!.Value;
        Assert.False(guard.Check(click, menuVisible: false));
        Assert.NotNull(guard.Take(Visible)); // even before the second check

        guard = new StartClickGuard();
        click = guard.Take(Hidden)!.Value;
        Assert.False(guard.Check(click, menuVisible: false));
        Assert.True(guard.Check(click, menuVisible: true));
        Assert.NotNull(guard.Take(Hidden));
    }

    [Fact]
    public void A_click_that_closes_the_menu_and_a_menu_the_user_closed_are_not_failures()
    {
        var guard = new StartClickGuard();
        int click = guard.Take(Visible)!.Value;
        guard.Handled(click, opens: false);
        Assert.True(guard.Check(click, menuVisible: false));

        click = guard.Take(Hidden)!.Value;
        guard.Handled(click, opens: true);
        guard.ClosedOnPurpose(); // Escape, or an app started, within half a second
        Assert.True(guard.Check(click, menuVisible: false));
        Assert.NotNull(guard.Take(Hidden));
    }

    [Fact]
    public void A_click_answered_too_late_does_nothing_and_a_click_that_went_to_Windows_ends_the_second_try()
    {
        var guard = new StartClickGuard();
        int click = guard.Take(Hidden)!.Value;
        Assert.True(guard.StillWanted(click));
        guard.Check(click, menuVisible: false);
        Assert.False(guard.StillWanted(click));
        Assert.True(guard.IsLatest(click));
        Assert.Null(guard.Take(Hidden)); // Windows' menu opens now
        Assert.False(guard.IsLatest(click));
    }

    [Fact]
    public void Of_two_quick_clicks_only_the_last_is_checked()
    {
        var guard = new StartClickGuard();
        int first = guard.Take(Hidden)!.Value, second = guard.Take(Visible)!.Value;
        guard.Handled(first, opens: true);
        guard.Handled(second, opens: false);
        Assert.True(guard.Check(first, menuVisible: false));
        Assert.True(guard.Check(second, menuVisible: false));
    }

    [Fact]
    public void Only_the_press_that_closed_the_menu_is_ignored_not_any_click_shortly_after()
    {
        Assert.True(StartClickGuard.ClosedTheMenu(5000, touch: false, closingClickTime: 5000, msSinceFocusClosed: 1));
        Assert.False(StartClickGuard.ClosedTheMenu(5200, touch: false, closingClickTime: 5000, msSinceFocusClosed: 200));
        Assert.False(StartClickGuard.ClosedTheMenu(5200, touch: false, closingClickTime: null, msSinceFocusClosed: 100));
        Assert.True(StartClickGuard.ClosedTheMenu(5200, touch: true, closingClickTime: null, msSinceFocusClosed: 200));
        Assert.False(StartClickGuard.ClosedTheMenu(5600, touch: true, closingClickTime: null, msSinceFocusClosed: 600));
    }

    [Fact]
    public void Open_or_closed_is_asked_of_Windows_not_remembered()
    {
        var menu = Source("MenuWindow.xaml.cs");
        Assert.DoesNotContain("_isOpen", menu);
        Assert.Contains("public bool IsOpen => Native.IsOnScreen(_hwnd);", menu);
        // One place shows the window and one place hides it for good, so each is logged.
        Assert.Single(Matches(menu, "AppWindow.Show("));
        Assert.Contains("\"menu shown\"", menu);
        Assert.Contains("\"menu hidden: \" + reason", menu);
        Assert.Contains("\"Start clicked\"", Source("App.xaml.cs"));
        Assert.Contains("the button moved to", Source("Interop/StartButtonHook.cs"));
    }

    [Fact]
    public void A_closing_Porta_gives_the_Start_button_back_at_once()
    {
        var app = Source("App.xaml.cs");
        var exit = app[app.IndexOf("private void ExitPorta()", StringComparison.Ordinal)..];
        Assert.InRange(exit.IndexOf("_startButton.Dispose();", StringComparison.Ordinal), 1, exit.IndexOf(" Exit();", StringComparison.Ordinal));
    }

    private static IEnumerable<int> Matches(string text, string part)
    {
        for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + 1, StringComparison.Ordinal)) yield return i;
    }

    private static string Source(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", file));
}
