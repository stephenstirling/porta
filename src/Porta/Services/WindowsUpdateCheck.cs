using System.Runtime.InteropServices;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// The status on the Windows Update row, read in the background at most every 30 minutes. It only reads: it never
/// starts a download, an install or a restart. Windows Update's objects are used only on the shared shell thread.
/// </summary>
public static class WindowsUpdateCheck
{
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(30);

    private static Task? _running;
    private static DateTime _readAt;

    /// <summary>The last answer; Checking until the first one arrives.</summary>
    public static WindowsUpdateState Current { get; private set; } = WindowsUpdateState.Checking;

    /// <summary>True when there's no answer yet, or the last one is 30 minutes old.</summary>
    public static bool IsStale(WindowsUpdateState current, DateTime readAt, DateTime now) =>
        current == WindowsUpdateState.Checking || now - readAt >= RefreshAfter;

    /// <summary>Reads again if the answer is stale (UI thread); otherwise returns at once. Never throws.</summary>
    public static Task RefreshIfStaleAsync()
    {
        if (_running is { IsCompleted: false }) return _running;
        if (!IsStale(Current, _readAt, DateTime.UtcNow)) return Task.CompletedTask;
        return _running = RefreshAsync();
    }

    private static async Task RefreshAsync()
    {
        Current = await ReadAsync(UpdateStatus.CheckAsync, () => UpdateStatus.Simulated ? Task.FromResult<int?>(0) : Sta.Shell(CountAvailable));
        _readAt = DateTime.UtcNow;
    }

    /// <summary>Puts the two answers together; any failure gives Unknown (no status line) and is logged.</summary>
    public static async Task<WindowsUpdateState> ReadAsync(Func<Task<bool>> restartPending, Func<Task<int?>> available)
    {
        try
        {
            bool restart = await restartPending();
            return WindowsUpdateRowText.From(restart, await available());
        }
        catch (Exception ex)
        {
            Log.Write("Windows Update status: couldn't read it: " + ex.Message);
            return WindowsUpdateState.Unknown;
        }
    }

    /// <summary>
    /// Updates Windows has already found but not installed, from its own list on this PC (Online = false: no new
    /// search, nothing downloaded). Runs on the shared shell thread. Null if Windows Update can't say.
    /// </summary>
    private static int? CountAvailable()
    {
        dynamic? session = null, searcher = null, result = null;
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (type is null) { Log.Write("Windows Update status: no update session on this PC"); return null; }
            session = Activator.CreateInstance(type)!;
            searcher = session.CreateUpdateSearcher();
            searcher.Online = false;
            result = searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Software'");
            return (int)result.Updates.Count;
        }
        catch (Exception ex)
        {
            Log.Write("Windows Update status: couldn't ask Windows Update: " + ex.Message);
            return null;
        }
        finally
        {
            foreach (object? o in new object?[] { result, searcher, session })
                if (o is not null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o);
        }
    }
}
