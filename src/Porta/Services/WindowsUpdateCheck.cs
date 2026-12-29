using System.Runtime.InteropServices;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// The status on the Windows Update row, read in the background: every 30 minutes, and sooner when Windows has searched or
/// installed since, or after a click on the row. It only reads: it never starts a search, a download, an install or a restart. Windows Update's objects are used only on the shared shell thread.
/// </summary>
public static class WindowsUpdateCheck
{
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(30);

    private static Task? _running;
    private static DateTime _readAt;
    private static string? _activity;
    private static bool _readAgain;

    /// <summary>The last answer; Checking until the first one arrives.</summary>
    public static WindowsUpdateState Current { get; private set; } = WindowsUpdateState.Checking;

    /// <summary>True when there's no answer yet, or the last one is 30 minutes old.</summary>
    public static bool IsStale(WindowsUpdateState current, DateTime readAt, DateTime now) =>
        current == WindowsUpdateState.Checking || now - readAt >= RefreshAfter;

    /// <summary>The row was clicked, so Windows' own page is open and may search or install: the next opening reads again.</summary>
    public static void ReadAgainNextTime() => _readAgain = true;

    /// <summary>Windows searched or installed since the last answer. Null: it couldn't say, which isn't a change.</summary>
    public static bool HasMoved(string? before, string? now) => now is not null && now != before;

    /// <summary>Reads again if the answer is stale or Windows Update has been busy since (UI thread; the reading is in the background). Never throws.</summary>
    public static Task RefreshIfStaleAsync()
    {
        if (_running is { IsCompleted: false }) return _running;
        return _running = RefreshAsync();
    }

    private static async Task RefreshAsync()
    {
        // Read before counting: if Windows finishes an install during the count, the next opening sees that it moved on.
        var activity = UpdateStatus.Simulated ? null : await Sta.Shell(LastActivity);
        if (!_readAgain && !IsStale(Current, _readAt, DateTime.UtcNow) && !HasMoved(_activity, activity)) return;
        _readAgain = false;
        Current = await ReadAsync(UpdateStatus.CheckAsync, () => UpdateStatus.Simulated ? Task.FromResult<int?>(0) : Sta.Shell(CountAvailable));
        (_readAt, _activity) = (DateTime.UtcNow, activity);
    }

    /// <summary>
    /// When Windows last searched and last installed, as it remembers them: a few milliseconds, no search. Runs on the shared
    /// shell thread. Null if Windows Update can't say.
    /// </summary>
    private static string? LastActivity()
    {
        dynamic? updates = null, results = null;
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.AutoUpdate");
            if (type is null) return null;
            updates = Activator.CreateInstance(type)!;
            results = updates.Results;
            object? searched = results.LastSearchSuccessDate, installed = results.LastInstallationSuccessDate;
            return FormattableString.Invariant($"{searched:O}|{installed:O}");
        }
        catch (Exception ex)
        {
            Log.Write("Windows Update status: couldn't read the last search and install times: " + ex.Message);
            return null;
        }
        finally
        {
            foreach (object? o in new object?[] { results, updates })
                if (o is not null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o);
        }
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
    /// Not installed, not hidden, and not optional: BrowseOnly marks the ones Windows lists under "Optional updates" and
    /// leaves out of its own "You're up to date".
    /// </summary>
    public const string WaitingUpdates = "IsInstalled=0 and IsHidden=0 and Type='Software' and BrowseOnly=0";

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
            result = searcher.Search(WaitingUpdates);
            int count = (int)result.Updates.Count;
            for (int i = 0; i < count; i++) Log.Write("Windows Update status: waiting: " + (string)result.Updates.Item(i).Title);
            return count;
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
