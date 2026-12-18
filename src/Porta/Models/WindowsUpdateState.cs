namespace Porta.Models;

/// <summary>What the Windows Update row says under its name. Unknown (a check failed) shows no status line.</summary>
public enum WindowsUpdateState { Checking, UpToDate, UpdatesAvailable, RestartRequired, Unknown }

public static class WindowsUpdateRowText
{
    /// <summary>
    /// The state from the two answers: a restart waiting (the check behind the power button's orange dot), and how many
    /// updates Windows has found but not installed (null: Windows couldn't say, so no status at all).
    /// </summary>
    public static WindowsUpdateState From(bool restartPending, int? available) => available switch
    {
        null => WindowsUpdateState.Unknown,
        _ when restartPending => WindowsUpdateState.RestartRequired,
        > 0 => WindowsUpdateState.UpdatesAvailable,
        _ => WindowsUpdateState.UpToDate,
    };

    /// <summary>The second line, or null for none.</summary>
    public static string? Status(WindowsUpdateState state) => state switch
    {
        WindowsUpdateState.Checking => "Checking…",
        WindowsUpdateState.UpToDate => "Up to date",
        WindowsUpdateState.UpdatesAvailable => "Updates available",
        WindowsUpdateState.RestartRequired => "Restart required",
        _ => null,
    };

    /// <summary>The badge on the icon: orange for new updates, red for a restart, a green check when up to date.</summary>
    public static UpdateBadge Badge(WindowsUpdateState state) => state switch
    {
        WindowsUpdateState.UpdatesAvailable => UpdateBadge.Orange,
        WindowsUpdateState.RestartRequired => UpdateBadge.Red,
        WindowsUpdateState.UpToDate => UpdateBadge.Green,
        _ => UpdateBadge.None,
    };

    /// <summary>The power button's dot: only when attention is needed (red or orange), never green.</summary>
    public static UpdateBadge PowerDot(WindowsUpdateState state) => Badge(state) is UpdateBadge.Green ? UpdateBadge.None : Badge(state);

    /// <summary>
    /// Kept in step with the power button's dot, which is checked more often: once that check says a restart is waiting,
    /// the row says so too (unless reading Windows Update failed, which shows no status at all).
    /// </summary>
    public static WindowsUpdateState InStep(WindowsUpdateState state, bool restartPending) =>
        restartPending && state != WindowsUpdateState.Unknown ? WindowsUpdateState.RestartRequired : state;
}
