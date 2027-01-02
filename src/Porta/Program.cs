using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Porta;

/// <summary>
/// Custom entry point so only one copy of Porta ever runs.
/// Launching Porta a second time just opens the menu in the running copy.
/// </summary>
public static class Program
{
    [DllImport("Microsoft.ui.xaml.dll")]
    private static extern void XamlCheckProcessRequirements();

    private static int? TryOpenExplorerSearch(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].Equals("--search-path", StringComparison.OrdinalIgnoreCase)) continue;
            if (i + 1 >= args.Length) return 2;
            var query = Services.ExplorerContextMenuRegistration.QueryFromPath(args[i + 1]);
            if (string.IsNullOrWhiteSpace(query)) return 2;
            try
            {
                Process.Start(new ProcessStartInfo(
                    "stirling-porta://search?q=" + Uri.EscapeDataString(query))
                {
                    UseShellExecute = true,
                });
                return 0;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or FileNotFoundException)
            {
                // Not the message: it repeats the path.
                Services.Log.Write($"couldn't open Explorer search activation: error 0x{ex.HResult:X8}");
                return 1;
            }
        }
        return null;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Services.StartTimes.Mark("Porta's own code running");

        // Explorer invokes this switch with the selected file or folder. Re-enter through the existing URI
        // activation path so an already-running Porta receives the query instead of opening a second instance.
        if (TryOpenExplorerSearch(args) is int searchExitCode) return searchExitCode;

        // --version, --status and --quit answer and exit before any UI or WinRT start-up.
        if (Cli.TryRun(args) is int exitCode) return exitCode;

        // The second, windowless Porta that starts a crashed one again.
        if (Services.CrashWatch.TryWatch(args) is int watched) return watched;

        // Integra runs this after installing, updating or going back a version. No window, and Porta doesn't start.
        if (args.Any(a => a.Equals(Services.WindowsLinks.RegisterSwitch, StringComparison.OrdinalIgnoreCase)))
            return Services.WindowsLinks.Apply(Services.SettingsStore.Peek()?.SearchExplorerContextMenu) ? 0 : 1;

        if (args.Any(a => a.Equals(Services.SignInTask.CleanupSwitch, StringComparison.OrdinalIgnoreCase))) return Services.SignInTask.Cleanup();

        // The sign-in task can't be seen in Windows' Startup settings, so Porta follows that switch for it.
        bool early = args.Any(a => a.Equals(Services.SignInTask.EarlySwitch, StringComparison.OrdinalIgnoreCase));
        if (early && Services.StartupRegistration.IsTurnedOffInWindows())
        {
            Services.Log.Write("started by the sign-in task, but Porta is turned off in Windows startup: closing");
            return 0;
        }

        App.InitialSearchQuery = PortaSearchProtocol.QueryFromArguments(args);

        // Hidden test switch: the update options show as if Windows had updates waiting, but only say what they would do.
        // (A copy already running ignores it, so close that one first.)
        Services.UpdateStatus.Simulated = args.Any(a => a.Equals("--simulate-pending-update", StringComparison.OrdinalIgnoreCase));

        WinRT.ComWrappersSupport.InitializeComWrappers();

        // Started at sign-in: an old version Integra has since replaced hands over to the current one.
        bool restarted = args.Any(a => a.Equals(Services.CrashWatch.RestartedSwitch, StringComparison.OrdinalIgnoreCase)); // after a crash; comes with --startup
        int alreadyRunning = restarted ? Services.CrashWatch.NotNeeded : 0;
        bool atSignIn = args.Any(a => a.Equals(Services.StartupRegistration.StartupSwitch, StringComparison.OrdinalIgnoreCase));
        // The second of the two sign-in starts. AppInstance below only sees copies of the same exe, and the task and the
        // Run entry could name two versions for a while.
        if (atSignIn && Cli.IsRunning()) return alreadyRunning;
        if (atSignIn && !restarted && Services.StartupRegistration.IntegraCurrentCopy() is { } current)
        {
            Process.Start(new ProcessStartInfo(current,
                early ? $"{Services.StartupRegistration.StartupSwitch} {Services.SignInTask.EarlySwitch}" : Services.StartupRegistration.StartupSwitch)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(current)!,
            });
            return 0;
        }

        var instance = AppInstance.FindOrRegisterForKey("Porta.Main");
        if (!instance.IsCurrent)
        {
            if (atSignIn) return alreadyRunning; // already running: a sign-in start must not open the menu
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // Redirect on a worker thread; waiting on the STA thread can deadlock.
            Task.Run(() => instance.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }

        // AppInstance only knows copies of this same exe; this also sees another version.
        bool first = Cli.Claim();
        if (atSignIn && !first) return alreadyRunning;
        if (restarted && Services.CrashWatch.Stopped()) return 0; // closed on purpose meanwhile, such as by Integra for an update

        Services.StartTimes.Mark("only copy running");

        // The Win key first, before anything slow. It needs the settings (it may be switched off there). A tap from
        // here on is remembered and opens the menu once it exists.
        try
        {
            if (!Services.SettingsProblem.Load(App.Settings))
            {
                Services.CrashWatch.StopWaiting(); // the user closed the message: not a crash to start again from
                return 0;
            }
            Services.StartTimes.Mark(early ? "settings read (started by the sign-in task)" : "settings read");
            if (early && !App.Settings.Temporary && !App.EarlyStartWanted())
            {
                Services.Log.Write("started by the sign-in task, but that is switched off in Porta: closing");
                return 0;
            }
            Interop.WinKey.Take(() => App.Settings.Current.OpenWithWinKey);
            Services.StartTimes.Mark("Win key hook in");
        }
        finally
        {
            Services.Log.Write($"Porta {typeof(App).Assembly.GetName().Version?.ToString(3)} started from {AppContext.BaseDirectory}");
            Services.StartTimes.WriteHeld(atSignIn);
        }

        App.InitialSearchQuery ??= PortaSearchProtocol.QueryFromActivation(AppInstance.GetCurrent().GetActivatedEventArgs());
        instance.Activated += (_, activation) => App.ShowMenuFromAnotherLaunch(activation);

        // From here on `Porta.exe --quit` is answered. The UI queue is created a moment later; a quit that arrives first waits for it.
        DispatcherQueue? ui = null;
        Cli.ListenForQuit(() =>
        {
            while (Volatile.Read(ref ui) is null) Thread.Sleep(50);
            ui!.TryEnqueue(App.Quit);
        });

        Services.CrashWatch.Start(args);

        XamlCheckProcessRequirements();
        Application.Start(p =>
        {
            Volatile.Write(ref ui, DispatcherQueue.GetForCurrentThread());
            var context = new DispatcherQueueSynchronizationContext(ui!);
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }
}
