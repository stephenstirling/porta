namespace Porta.Models;

public enum SystemKind { Tool, Settings, Power, Hdr }

public enum PowerAction { Lock, SignOut, Sleep, Restart, ShutDown, UpdateAndRestart, UpdateAndShutDown }

/// <summary>
/// A built-in Windows tool, Settings page or power action. Not installed apps, so they don't appear
/// in the Apps folder; Porta lists them itself (see <see cref="Services.SystemCatalog"/>).
/// </summary>
public sealed class SystemEntry
{
    public required string Name { get; init; }
    public required SystemKind Kind { get; init; }

    /// <summary>Other words people type for it: "drivers" for Device Manager, "wifi" for Wi-Fi.</summary>
    public string[] Aliases { get; init; } = [];

    /// <summary>What to open: an exe, .msc, .cpl, or an ms-settings: / windowsdefender: link. Null for power actions.</summary>
    public string? Target { get; init; }
    public string? Arguments { get; init; }
    public PowerAction? Power { get; init; }

    /// <summary>Where a Settings page sits, as Settings shows it: "System > Display > HDR".</summary>
    public string? Path { get; init; }

    /// <summary>
    /// The tool declares it wants admin rights, so Windows shows its normal admin prompt when it opens.
    /// Porta doesn't elevate anything itself.
    /// </summary>
    public bool AsksForAdmin { get; init; }

    /// <summary>For "Turn HDR on/off": the screen it switches.</summary>
    public Interop.HdrDisplay? Hdr { get; init; }

    /// <summary>Ask "Are you sure?" first (Restart, Shut down).</summary>
    public bool Confirm { get; init; }

    /// <summary>"Update and restart" or "Update and shut down": only offered while Windows has updates waiting.</summary>
    public bool IsUpdateAction => Power is PowerAction.UpdateAndRestart or PowerAction.UpdateAndShutDown;

    /// <summary>Segoe Fluent Icons glyph.</summary>
    public string Glyph { get; init; } = "";

    public string Subtitle => Kind switch
    {
        SystemKind.Tool => AsksForAdmin ? "System tool · Admin" : "System tool",
        SystemKind.Settings => Path is null ? "Settings" : $"Settings · {Path}",
        SystemKind.Hdr => Hdr is { IsOn: true } ? "Display · HDR is on" : "Display · HDR is off",
        _ => "Power",
    };
}
