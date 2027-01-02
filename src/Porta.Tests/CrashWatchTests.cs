using System.Diagnostics;
using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Porta starts again after closing unexpectedly, three times in ten minutes at most, and never after Exit.</summary>
public sealed class CrashWatchTests
{
    private const int Crash = unchecked((int)0xC0000005);

    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative)).Replace("\r\n", "\n");

    /// <summary>A real process that ends with this exit code.</summary>
    private static Process Ends(int code) => Process.Start(new ProcessStartInfo("cmd.exe", $"/c exit {code}") { UseShellExecute = false, CreateNoWindow = true })!;

    private static Process Stays() => Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;

    /// <summary>Watches processes that end with these codes, one after the other. Returns how many were started again, and the log.</summary>
    private static (int Started, List<string> Log) Run(int[] codes, Func<int, double>? minute = null, bool leaveIt = false, WaitHandle? stop = null, TimeSpan? pause = null)
    {
        int started = 0;
        var log = new List<string>();
        using var never = new ManualResetEvent(false);
        var first = Ends(codes[0]);
        _ = first.SafeHandle;
        CrashWatch.Watch(first, stop ?? never, () => Ends(codes[++started]), () => leaveIt, log.Add, pause ?? TimeSpan.Zero, () => TimeSpan.FromMinutes(minute?.Invoke(started) ?? 0));
        return (started, log);
    }

    [Fact]
    public void A_crash_starts_it_again_and_the_log_says_why()
    {
        var (started, log) = Run([Crash, 1]);
        Assert.Equal(1, started);
        Assert.Equal("Porta closed unexpectedly: a forbidden memory access (0xC0000005). Starting it again (1 of 3 in 10 minutes)", log[0]);
        Assert.Contains("ended from outside", log[1]);
    }

    [Fact]
    public void Three_times_in_ten_minutes_at_most()
    {
        var (started, log) = Run([Crash, Crash, Crash, Crash, Crash]);
        Assert.Equal(3, started);
        Assert.Contains("now it stays closed", log[^1]);
        Assert.Equal(7, Run([.. Enumerable.Repeat(Crash, 7), 1], n => n * 4).Started); // one every four minutes is never more than three
        Assert.Equal(3, Run([.. Enumerable.Repeat(Crash, 7), 1], n => n * 3).Started);
    }

    [Theory]
    [InlineData(unchecked((int)0xE0434352), true)]  // an error in Porta's own code
    [InlineData(unchecked((int)0xC000027B), true)]  // one in Windows' UI
    [InlineData(unchecked((int)0x80131623), true)]
    [InlineData(0, true)]                            // ended by itself: Exit Porta stops the watcher first
    [InlineData(1, false)]                           // Task Manager
    [InlineData(-1, false)]                          // PowerShell
    [InlineData(0x40010004, false)]                  // Windows, when signing out
    [InlineData(CrashWatch.NotNeeded, false)]
    public void Ending_it_from_outside_is_no_crash(int code, bool unexpected) => Assert.Equal(unexpected, CrashWatch.Unexpected(code));

    [Fact]
    public void Exit_means_exit()
    {
        using var stop = new ManualResetEvent(true);
        Assert.Equal(0, Run([0, 1], stop: stop).Started);
        Assert.Equal(0, Run([Crash, 1], stop: stop).Started);

        // While Porta runs, and during the pause before it would start again (--quit).
        using var later = new ManualResetEvent(false);
        using var running = Stays();
        try
        {
            _ = running.SafeHandle;
            var watching = Task.Run(() => CrashWatch.Watch(Process.GetProcessById(running.Id), later, () => throw new InvalidOperationException("started"), () => false, _ => { }, TimeSpan.Zero, () => default));
            Assert.False(watching.Wait(300));
            later.Set();
            Assert.True(watching.Wait(5000));
        }
        finally { running.Kill(); }
        using var during = new ManualResetEvent(false);
        using var timer = new Timer(_ => during.Set(), null, 700, Timeout.Infinite);
        Assert.Equal(0, Run([Crash, 1], stop: during, pause: TimeSpan.FromSeconds(30)).Started);
    }

    [Fact]
    public void Not_beside_another_Porta_or_while_Windows_shuts_down() => Assert.Equal(0, Run([Crash, 1], leaveIt: true).Started);

    [Fact]
    public void A_restarted_Porta_opens_no_menu_keeps_its_watcher_and_Exit_waits_for_it()
    {
        var program = Source("Program.cs");
        Assert.True(program.IndexOf("CrashWatch.TryWatch(args)", StringComparison.Ordinal) < program.IndexOf("AppInstance.FindOrRegisterForKey", StringComparison.Ordinal)); // the watcher is no second Porta
        Assert.True(program.IndexOf("WinKey.Take(", StringComparison.Ordinal) < program.IndexOf("CrashWatch.Start(args)", StringComparison.Ordinal)); // the Win key first
        Assert.Contains("{StartupRegistration.StartupSwitch} {RestartedSwitch} ", Source(Path.Combine("Services", "CrashWatch.cs")));
        Assert.Contains("CrashWatch.Stop(); // Exit means exit\n        Exit();", Source("App.xaml.cs"));
        Assert.Contains("CrashWatch.StopWaiting();", Source("Cli.cs"));
    }
}
