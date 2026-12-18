namespace Porta.Models;

/// <summary>What the Windows Update row says under its name. Unknown (a check failed) shows no status line.</summary>
public enum WindowsUpdateState { Checking, UpToDate, UpdatesAvailable, RestartRequired, Unknown }

/// <summary>The small dot before the status: Porta's accent for new updates, the power button's orange for a restart.</summary>
public enum UpdateDotColour { None, Accent, Orange }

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

    public static UpdateDotColour Dot(WindowsUpdateState state) => state switch
    {
        WindowsUpdateState.UpdatesAvailable => UpdateDotColour.Accent,
        WindowsUpdateState.RestartRequired => UpdateDotColour.Orange,
        _ => UpdateDotColour.None,
    };
}
