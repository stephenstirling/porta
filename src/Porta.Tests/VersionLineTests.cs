using System.Reflection;
using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// The version at the bottom of the settings panel and in the tray tooltip: "Porta 0.5.5" with a link to that
/// release's page, and for a build that isn't the installed copy also "test build", its commit and build time.
/// </summary>
public class VersionLineTests
{
    [Fact]
    public void The_installed_copy_shows_its_version_and_links_to_its_release_page()
    {
        Assert.Equal("Porta 0.5.5", PortaVersion.Text("0.5.5", testBuild: false, "abc1234", DateTimeOffset.UtcNow));
        Assert.Equal("https://github.com/stephenstirling/porta/releases/tag/v0.5.5", PortaVersion.WhatsNewFor("0.5.5", testBuild: false));
    }

    [Fact]
    public void A_test_build_also_shows_test_build_its_commit_and_build_time_and_has_no_release_page()
    {
        var built = new DateTimeOffset(2026, 12, 23, 15, 4, 0, TimeSpan.Zero);
        var line = PortaVersion.Text("0.1.0", testBuild: true, "abc1234", built);

        Assert.Equal($"Porta 0.1.0 \u00b7 test build \u00b7 abc1234 \u00b7 built {built.ToLocalTime():yyyy-MM-dd HH:mm}", line);
        Assert.Null(PortaVersion.WhatsNewFor("0.1.0", testBuild: true));
        Assert.Equal("Porta 0.1.0 \u00b7 test build \u00b7 unknown commit \u00b7 built unknown time", PortaVersion.Text("0.1.0", true, null, null));
    }

    [Fact]
    public void The_build_carries_its_commit_and_build_time_and_this_test_run_is_a_test_build()
    {
        var metadata = typeof(PortaVersion).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key, a => a.Value);
        Assert.NotNull(PortaVersion.BuiltUtc(metadata["BuildTime"]));
        Assert.Matches("^[0-9a-f]{7,}$", metadata["Commit"]);
        Assert.True(PortaVersion.IsTestBuild); // the test host runs from bin\Debug
        Assert.Contains("test build", PortaVersion.Line);
    }

    [Fact]
    public void The_line_ends_the_settings_panel_and_the_tray_tooltip_says_the_same()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml"));
        int version = xaml.IndexOf("x:Name=\"VersionText\"", StringComparison.Ordinal);
        int panelEnd = xaml.IndexOf("</Flyout>", xaml.IndexOf("x:Name=\"PaletteFlyout\"", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(version > xaml.IndexOf("x:Name=\"OpenIntegraStatus\"", StringComparison.Ordinal) && version < panelEnd);
        Assert.Contains("Click=\"CopyVersion_Click\"", xaml);
        Assert.Contains("Content=\"What's new\"", xaml);
        Assert.Contains("ToolTipText = PortaVersion.Line,", File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "App.xaml.cs")));
    }

    private static string SourceDir([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
