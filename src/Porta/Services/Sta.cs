using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace Porta.Services;

/// <summary>Runs work on a background STA thread, which Windows shell COM objects need.</summary>
public static class Sta
{
    public static Task<T> Run<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        })
        { IsBackground = true, Name = "Porta shell worker" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    private static readonly BlockingCollection<Action> ShellQueue = StartShellThread();

    /// <summary>
    /// Runs work that uses Shell.Application through <c>dynamic</c>, always on the same STA thread, one job at a time.
    /// The C# binder caches the shell's type information for the whole process; made on a thread that then ends, the
    /// cached copy dies with it and the next user fails ("COM object that has been separated from its underlying RCW").
    /// Quick access (recent items) followed by the app list did exactly that and closed Porta at startup.
    /// </summary>
    public static Task<T> Shell<T>(Func<T> work, [CallerMemberName] string what = "")
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        ShellQueue.Add(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
            // Everything behind it waited as long.
            if (watch.ElapsedMilliseconds >= 2000) Log.Write($"Windows was slow to answer: {what} took {watch.ElapsedMilliseconds} ms");
        });
        return tcs.Task;
    }

    private static BlockingCollection<Action> StartShellThread()
    {
        var queue = new BlockingCollection<Action>();
        var thread = new Thread(() =>
        {
            foreach (var job in queue.GetConsumingEnumerable()) job();
        })
        { IsBackground = true, Name = "Porta shell (dynamic)" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return queue;
    }
}
