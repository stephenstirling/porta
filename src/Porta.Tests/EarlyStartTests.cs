using System.Runtime.CompilerServices;
using Porta.Interop;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Porta takes the Win key before it loads its menu, and gives it back when loading fails.</summary>
public class EarlyStartTests
{
    [Fact]
    public void A_tap_while_loading_opens_the_menu_once_when_it_is_ready()
    {
        var wait = new WinKeyWait();
        Assert.True(wait.TakesKey);
        Assert.False(wait.Tap());
        Assert.False(wait.Tap()); // impatient: still one opening, not an open and a close
        Assert.True(wait.MenuReady());
        Assert.False(wait.MenuReady());
        Assert.True(wait.Tap()); // from now on each tap acts at once
    }

    [Fact]
    public void Without_a_tap_the_menu_stays_closed_when_it_is_ready()
    {
        var wait = new WinKeyWait();
        Assert.False(wait.MenuReady());
        Assert.True(wait.TakesKey);
    }

    [Fact]
    public void When_loading_fails_or_takes_too_long_Windows_gets_the_key_until_the_menu_is_ready_after_all()
    {
        var wait = new WinKeyWait();
        wait.Tap();
        Assert.True(wait.GiveUpLoading());
        Assert.False(wait.TakesKey);
        Assert.False(wait.MenuReady()); // the old tap is forgotten: Windows' Start may be open by now
        Assert.True(wait.TakesKey);
        Assert.True(wait.Tap());
    }

    [Fact]
    public void The_time_limit_does_nothing_once_the_menu_is_ready()
    {
        var wait = new WinKeyWait();
        wait.MenuReady();
        Assert.False(wait.GiveUpLoading());
        Assert.True(wait.TakesKey);
    }

    [Fact]
    public void The_hook_goes_in_after_the_one_copy_check_and_the_settings_and_before_any_UI()
    {
        InOrder(Source("Program.cs"), "if (!instance.IsCurrent)", "SettingsProblem.Load(App.Settings)", "Interop.WinKey.Take(", "Application.Start(");
    }

    [Fact]
    public void Everything_the_first_menu_does_not_need_waits_until_the_menu_can_open()
    {
        var app = Source("App.xaml.cs");
        InOrder(app, "try { BuildMenu(); }", "WinKey.MenuReady(", "Catalog.LoadAsync()", "CreateTrayIcon);", "ApplyExplorerContextMenuSetting", "Games.RefreshIfStale(");
        InOrder(app, "WinKey.MenuReady(", "\"search link and Explorer search entry\", ApplyExplorerContextMenuSetting", "\"sign-in entry\", ApplyStartAtSignIn");
        // A menu that can't be built gives the key back before Porta closes.
        InOrder(app, "couldn't build the menu window, Porta is closing", "WinKey.Release();", "Exit();");
    }

    [Fact]
    public void The_tray_icon_does_not_put_Porta_in_efficiency_mode()
    {
        // The library's default drops the whole process, and every app started from the menu, to the lowest priority.
        Assert.Contains("_tray.ForceCreate(enablesEfficiencyMode: false);", Source("App.xaml.cs"));
        Assert.DoesNotContain("ForceCreate()", Source("App.xaml.cs"));
    }

    [Fact]
    public void Releases_are_compiled_ahead_of_time() =>
        Assert.Contains("<PublishReadyToRun>true</PublishReadyToRun>", Source("Porta.csproj"));

    [Fact]
    public void Log_lines_say_how_long_each_step_and_Windows_took()
    {
        Assert.Equal("start:   312 ms  Win key hook in", StartTimes.StepLine("Win key hook in", TimeSpan.FromMilliseconds(312.4)));
        var signIn = new DateTime(2026, 1, 2, 8, 0, 0);
        Assert.Equal("start: signed in at 08:00:00.0, Windows launched Porta at 08:01:19.2 (79.2 s later)",
            StartTimes.SignInLine(signIn, signIn.AddSeconds(79.2)));
    }

    private static void InOrder(string text, params string[] parts)
    {
        int at = -1;
        foreach (var part in parts)
        {
            int next = text.IndexOf(part, at + 1, StringComparison.Ordinal);
            Assert.True(next > at, $"\"{part}\" is missing or too early");
            at = next;
        }
    }

    private static string Source(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", file));
}
