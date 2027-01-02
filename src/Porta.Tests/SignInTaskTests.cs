using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Xml.Linq;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>"Start as early as possible": a sign-in task beside the Run entry, ruled by the same switches.</summary>
public class SignInTaskTests
{
    private const string Exe = @"C:\Users\some one\AppData\Local\Integra\Apps\porta\1.0.0\R&D\Porta.exe";
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private static readonly DateTime Until = new(2027, 1, 31, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Off_by_default() => Assert.False(new PortaSettings().StartEarly);

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)] // the setting is off
    [InlineData(false, true, false, false)] // "Start Porta when I sign in" is off
    [InlineData(null, true, false, false)]  // ... or not answered yet
    [InlineData(true, true, true, false)]   // Windows' own Startup switch is off
    public void Every_switch_must_be_on(bool? startAtSignIn, bool early, bool offInWindows, bool wanted) =>
        Assert.Equal(wanted, SignInTask.Wanted(startAtSignIn, early, offInWindows));

    [Fact]
    public void The_task_starts_at_this_users_sign_in_with_no_delay_normal_priority_and_no_limits()
    {
        var task = XElement.Parse(SignInTask.Xml(Exe, Sid, Until));
        string? Value(string name) => task.Descendants().SingleOrDefault(e => e.Name.LocalName == name)?.Value;
        var trigger = Assert.Single(task.Elements().Single(e => e.Name.LocalName == "Triggers").Elements());
        Assert.Equal("LogonTrigger", trigger.Name.LocalName);
        Assert.Contains(trigger.Elements(), e => e.Name.LocalName == "UserId" && e.Value == Sid);
        Assert.Null(Value("Delay"));
        Assert.Equal("5", Value("Priority"));
        Assert.Equal("LeastPrivilege", Value("RunLevel")); // never administrator
        Assert.Equal("PT0S", Value("ExecutionTimeLimit"));
        Assert.Equal("false", Value("DisallowStartIfOnBatteries"));
        Assert.Equal("false", Value("StopIfGoingOnBatteries"));
        Assert.Equal(Exe, Value("Command"));
        Assert.Equal("--startup --early", Value("Arguments"));
        // Not renewed for 30 days (Porta is gone): Windows removes it.
        Assert.Equal("2027-01-31T08:00:00Z", Value("EndBoundary"));
        Assert.Equal("PT0S", Value("DeleteExpiredTaskAfter"));
    }

    [Fact]
    public void Only_the_installed_copy_touches_the_task()
    {
        // The tests run from a build folder, so this copy may not, whatever is asked.
        Assert.NotNull(SignInTask.Sync(() => throw new InvalidOperationException("must not get this far"), askedByUser: true));
        Assert.Null(SignInTask.Sync(() => throw new InvalidOperationException("must not get this far"), askedByUser: false));
        Assert.Equal(1, SignInTask.Cleanup());
    }

    [Fact]
    public void A_start_by_the_task_checks_the_switches_before_it_takes_the_Win_key_and_a_second_start_exits()
    {
        var program = Source("Program.cs");
        InOrder(program, "SignInTask.CleanupSwitch", "if (early && Services.StartupRegistration.IsTurnedOffInWindows())", "if (atSignIn && Cli.IsRunning()) return alreadyRunning;", "IntegraCurrentCopy()", "AppInstance.FindOrRegisterForKey",
            "if (atSignIn) return alreadyRunning;", "SettingsProblem.Load(App.Settings)", "if (early && !App.Settings.Temporary && !App.EarlyStartWanted())", "Interop.WinKey.Take(");
        // An old version hands over to the current one with the same switches.
        Assert.Contains("early ? $\"{Services.StartupRegistration.StartupSwitch} {Services.SignInTask.EarlySwitch}\"", program);
    }

    [Fact]
    public void Every_start_and_both_switches_bring_the_task_in_line()
    {
        var app = Source("App.xaml.cs");
        Assert.Contains("_ = SyncSignInTaskAsync(askedByUser: false);", app);
        Assert.Contains("Sta.Shell(() => SignInTask.Sync(EarlyStartWanted, askedByUser));", app); // see Sta.Shell: other threads can break the app list
        var apply = app[app.IndexOf("public static void ApplyStartAtSignIn()", StringComparison.Ordinal)..];
        Assert.Contains("StartupRegistration.Apply(on);", apply[..400]);
        var menu = Source("MenuWindow.xaml.cs");
        InOrder(menu, "private void SetStartAtSignIn(bool on)", "App.ApplyStartAtSignIn();", "_ = SyncStartEarlyAsync();");
        InOrder(menu, "private async Task SyncStartEarlyAsync()", "App.SyncSignInTaskAsync(askedByUser: true);", "StartEarlyProblem = problem;");
        InOrder(Source("MenuWindow.Settings.cs"), "case nameof(PortaSettings.StartAtSignIn): SetStartAtSignIn(", "case nameof(PortaSettings.StartEarly): _ = SyncStartEarlyAsync();");
        Assert.Equal("Start as early as possible", SettingsList.All.Single(s => s.Key == nameof(PortaSettings.StartEarly)).Title);
    }

    [Fact]
    public void Before_the_taskbar_exists_the_tray_icon_and_the_app_list_wait_for_it()
    {
        var app = Source("App.xaml.cs");
        InOrder(app, "WinKey.MenuReady(", "await TaskbarReadyAsync();", "Catalog.LoadAsync()", "CreateTrayIcon);");
    }

    /// <summary>Set PORTA_TASK_TEST=1 to run it: a real task, under a test name, that never starts anything.</summary>
    [LiveTaskFact]
    public void Windows_accepts_the_task_from_a_normal_user_keeps_a_disabled_one_and_removes_it()
    {
        using var user = WindowsIdentity.GetCurrent();
        var sid = user.User!.Value;
        var name = "Porta test (safe to delete) " + Guid.NewGuid().ToString("N");
        // The exe doesn't exist, so a sign-in during the test starts nothing.
        string Xml(string version) => SignInTask.Xml($@"C:\no such folder\{version}\Porta.exe", sid, DateTime.UtcNow.AddMinutes(10));
        try
        {
            Assert.Null(SignInTask.Read(name));
            SignInTask.Remove(name); // nothing there: no error
            SignInTask.Write(name, Xml("1"), enable: false);
            Assert.Contains(@"\1\Porta.exe", SignInTask.Read(name));
            SignInTask.Write(name, Xml("2"), enable: false); // after an update
            Assert.Contains(@"\2\Porta.exe", SignInTask.Read(name));
            Assert.Contains("<Priority>5</Priority>", SignInTask.Read(name));

            // Disabled in Task Scheduler: a start leaves it so, moving the switch in Porta turns it on again.
            SignInTask.Write(name, Xml("2").Replace("<Settings>", "<Settings><Enabled>false</Enabled>"), enable: true);
            SignInTask.Write(name, Xml("3"), enable: false);
            Assert.Contains(@"\2\Porta.exe", SignInTask.Read(name));
            SignInTask.Write(name, Xml("3"), enable: true);
            Assert.Contains(@"\3\Porta.exe", SignInTask.Read(name));
        }
        finally { SignInTask.Remove(name); }
        Assert.Null(SignInTask.Read(name));
    }

    private sealed class LiveTaskFactAttribute : FactAttribute
    {
        public LiveTaskFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("PORTA_TASK_TEST") != "1") Skip = "Uses Task Scheduler; set PORTA_TASK_TEST=1 to run it.";
        }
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
