using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Porta.Services;

/// <summary>
/// Starts Porta again when it closes unexpectedly. A crash ends the whole process, so a second, windowless Porta.exe
/// (<see cref="WatchSwitch"/>) waits for that and says why in porta.log. Exit Porta and --quit stop it first, and ending Porta from
/// outside, such as in Task Manager, leaves Porta closed too. One watcher stays with Porta over its restarts, so it can count them.
/// </summary>
public static class CrashWatch
{
    /// <summary>Followed by the process id: of the Porta to watch, or of the watcher that started this one again.</summary>
    public const string WatchSwitch = "--watch", RestartedSwitch = "--restarted";

    /// <summary>The exit code of a restarted Porta that found another one running.</summary>
    public const int NotNeeded = 80;

    public const int MaxRestarts = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10), Pause = TimeSpan.FromSeconds(1);

    private const string StopName = @"Local\Porta.StopWatching"; // "Local\" = this Windows sign-in session

    private static EventWaitHandle? _stop; // kept by Porta too, so it is there before the watcher is
    private static Task<Process?>? _watcher;

    // ---------- In Porta ----------

    /// <summary>Has this copy watched: by the watcher that started it again, or by a new one.</summary>
    public static void Start(string[] args)
    {
        _stop ??= new EventWaitHandle(false, EventResetMode.ManualReset, StopName);
        if (Id(args, RestartedSwitch) is { } id && Find(id) is { } known)
        {
            _watcher = Task.FromResult<Process?>(known);
            return;
        }
        _stop.Reset();
        _watcher = Task.Run(() =>
        {
            try { return Launch(Environment.ProcessPath!, $"{WatchSwitch} {Environment.ProcessId}"); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Write("Porta won't start itself again after a crash: " + ex.Message);
                return null;
            }
        });
    }

    /// <summary>Porta is closing on purpose. Returns once the watcher is gone (at most about a second), so nothing of Porta is left running.</summary>
    public static void Stop()
    {
        _stop?.Set();
        try { if (_watcher?.Wait(1000) == true) _watcher.Result?.WaitForExit(1000); }
        catch (Exception ex) when (ex is AggregateException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>
    /// For a restarted Porta, after <see cref="Cli.Claim"/>: --quit came while it was starting. The watcher holds the signal as long
    /// as it lives, so no signal means it was stopped too. Together with the order in --quit, one of the two always sees the other.
    /// </summary>
    public static bool Stopped()
    {
        if (!EventWaitHandle.TryOpenExisting(StopName, out var stop)) return true;
        _stop = stop;
        return stop.WaitOne(0);
    }

    /// <summary>For --quit: Porta doesn't start again, whether it runs, has just crashed or is starting again.</summary>
    public static void StopWaiting()
    {
        if (!EventWaitHandle.TryOpenExisting(StopName, out var stop)) return;
        using (stop) stop.Set();
    }

    // ---------- In the watcher ----------

    /// <summary>The whole life of the watcher process, or null when <paramref name="args"/> don't ask for one.</summary>
    public static int? TryWatch(string[] args)
    {
        if (!args.Any(a => a.Equals(WatchSwitch, StringComparison.OrdinalIgnoreCase))) return null;
        if (Id(args, WatchSwitch) is not { } id || Find(id) is not { } porta) return 0;
        if (!EventWaitHandle.TryOpenExisting(StopName, out var stop)) return 0; // gone already
        using (stop)
            Watch(porta, stop, StartAgain,
                () => Cli.IsRunning() || GetSystemMetrics(ShuttingDown) != 0, Log.Write, Pause, () => TimeSpan.FromMilliseconds(Environment.TickCount64));
        return 0;
    }

    /// <summary>Starts this version again. When Integra has another one by now, that starts instead, with a watcher of its own, and this one is done (null).</summary>
    private static Process? StartAgain()
    {
        var exe = Environment.ProcessPath!;
        if (StartupRegistration.CopyToStart(exe) is not { } copy)
        {
            Log.Write("Porta isn't started again: Integra's list doesn't say which version is installed");
            return null;
        }
        if (copy.Equals(Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase))
            return Launch(copy, $"{StartupRegistration.StartupSwitch} {RestartedSwitch} {Environment.ProcessId}");
        Log.Write("Integra has installed another version: starting that one");
        Launch(copy, StartupRegistration.StartupSwitch).Dispose();
        return null;
    }

    /// <param name="stop">Set when Porta closes on purpose.</param>
    /// <param name="start">Starts Porta again; null when there is nothing more to watch.</param>
    /// <param name="leaveIt">After the pause: another Porta runs, or Windows is shutting down.</param>
    /// <param name="clock">Only goes forward.</param>
    public static void Watch(Process porta, WaitHandle stop, Func<Process?> start, Func<bool> leaveIt, Action<string> log, TimeSpan pause, Func<TimeSpan> clock)
    {
        var restarts = new Queue<TimeSpan>();
        while (true)
        {
            int code;
            using (porta)
            {
                using var ended = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(porta.SafeHandle.DangerousGetHandle(), ownsHandle: false) };
                if (WaitHandle.WaitAny([stop, ended]) == 0) return;
                code = porta.ExitCode;
            }
            if (code == NotNeeded) return;
            if (!Unexpected(code))
            {
                log($"Porta was ended from outside, such as in Task Manager (exit code {Name(code)}): it stays closed");
                return;
            }
            while (restarts.TryPeek(out var first) && clock() - first >= Window) restarts.Dequeue();
            if (restarts.Count == MaxRestarts)
            {
                log($"Porta closed unexpectedly: {Reason(code)}. It was started again {MaxRestarts} times in {Window.TotalMinutes:0} minutes, so now it stays closed");
                return;
            }
            log($"Porta closed unexpectedly: {Reason(code)}. Starting it again ({restarts.Count + 1} of {MaxRestarts} in {Window.TotalMinutes:0} minutes)");
            if (stop.WaitOne(pause) || leaveIt()) return;
            restarts.Enqueue(clock());
            try
            {
                if (start() is not { } again) return;
                porta = again;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
            {
                log("couldn't start Porta again: " + ex.Message);
                return;
            }
        }
    }

    /// <summary>
    /// Windows gives a crash an error code of its own, with the highest bit set. 0 is Porta ending without having been told to. Anything else
    /// is another program ending Porta: 1 from Task Manager, -1 from PowerShell.
    /// </summary>
    public static bool Unexpected(int code) => code is 0 or < -1;

    private static string Reason(int code) => unchecked((uint)code) switch
    {
        0 => "it ended by itself, see the lines above",
        0xE0434352 => $"an error in Porta, see the lines above ({Name(code)})",
        0xC0000005 => $"a forbidden memory access ({Name(code)})",
        0xC00000FD => $"out of stack space ({Name(code)})",
        0xC000027B or 0xC0000409 or 0x80131623 => $"an error that can't be handled ({Name(code)})",
        _ => $"error {Name(code)}",
    };

    private static string Name(int code) => code is >= -1 and < 1000 ? code.ToString(CultureInfo.InvariantCulture) : $"0x{code:X8}";

    private static int? Id(string[] args, string name)
    {
        int at = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
    }

    /// <summary>The Porta with this process id, if it is still there and not another program by now.</summary>
    private static Process? Find(int id)
    {
        try
        {
            var found = Process.GetProcessById(id);
            using var me = Process.GetCurrentProcess();
            if (!found.ProcessName.Equals(me.ProcessName, StringComparison.OrdinalIgnoreCase)) return null;
            _ = found.SafeHandle; // opened now, so its exit code can be read later
            return found;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static Process Launch(string exe, string arguments) =>
        Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! })
        ?? throw new InvalidOperationException("Windows started nothing");

    private const int ShuttingDown = 0x2000; // SM_SHUTTINGDOWN

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
