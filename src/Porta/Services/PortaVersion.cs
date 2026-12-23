using System.Globalization;
using System.Reflection;

namespace Porta.Services;

/// <summary>
/// Which Porta this is, for the line at the bottom of the settings panel and the tray icon's tooltip: "Porta 0.5.5",
/// and for a build that isn't the installed copy also "test build", its commit and when it was built (both written
/// into the build by Porta.csproj).
/// </summary>
public static class PortaVersion
{
    public const string ReleasePageBase = "https://github.com/stephenstirling/porta/releases/tag/v";

    public static string Number => typeof(PortaVersion).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static bool IsTestBuild => !StartupRegistration.IsInstalledCopy;

    /// <summary>The line for this Porta.</summary>
    public static string Line => Text(Number, IsTestBuild, Metadata("Commit"), BuiltUtc(Metadata("BuildTime")));

    /// <summary>This version's release page; none for a test build, which has no release.</summary>
    public static string? WhatsNewUrl => WhatsNewFor(Number, IsTestBuild);

    public static string Text(string number, bool testBuild, string? commit, DateTimeOffset? builtUtc)
    {
        if (!testBuild) return $"Porta {number}";
        var built = builtUtc is { } at ? at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "unknown time";
        return $"Porta {number} \u00b7 test build \u00b7 {(string.IsNullOrWhiteSpace(commit) ? "unknown commit" : commit)} \u00b7 built {built}";
    }

    public static string? WhatsNewFor(string number, bool testBuild) => testBuild ? null : ReleasePageBase + number;

    public static DateTimeOffset? BuiltUtc(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;

    private static string? Metadata(string key) =>
        typeof(PortaVersion).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
}
