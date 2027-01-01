using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>"Recent apps": which apps are in the row, and reading Windows' own usage record.</summary>
public sealed class RecentAppsTests : IDisposable
{
    private static readonly DateTime Now = new(2030, 5, 4, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"porta-recent-apps-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_file);

    private static AppEntry App(string id) => new() { Name = id, Id = id };
    private static readonly AppEntry[] Apps = [App("Alpha"), App("Beta"), App("Gamma"), App("Delta"), App(@"C:\Sample\Porta.exe")];

    private string Pick(Dictionary<string, DateTime> porta, Dictionary<string, DateTime>? windows = null, string leaveOut = "", int most = 7, RecentHidden? hidden = null) =>
        string.Join(" ", RecentApps.Pick(Apps, id => porta.TryGetValue(id, out var at) ? at : null, windows ?? [],
            id => id == leaveOut, hidden ?? new RecentHidden(_file), most).Select(a => a.Id));

    [Fact]
    public void The_newest_come_first_from_either_record()
    {
        var porta = new Dictionary<string, DateTime> { ["Alpha"] = Now.AddHours(-3), ["Beta"] = Now.AddHours(-1), ["Gone"] = Now };
        Assert.Equal("Beta Alpha", Pick(porta)); // an app that isn't installed any more, and apps never opened, don't show
        var windows = new Dictionary<string, DateTime> { ["Alpha"] = Now, ["Gamma"] = Now.AddHours(-2), ["Beta"] = Now.AddDays(-9) };
        Assert.Equal("Alpha Beta Gamma", Pick(porta, windows));
        Assert.Equal("Alpha Beta", Pick(porta, windows, most: 2));
        Assert.Equal("Alpha Gamma", Pick(porta, windows, leaveOut: "Beta")); // pinned
    }

    [Fact]
    public void Porta_itself_is_never_in_the_row() => Assert.Equal("", Pick(new() { [@"C:\Sample\Porta.exe"] = Now }));

    [Fact]
    public void A_removed_app_returns_when_it_is_opened_again()
    {
        var hidden = new RecentHidden(_file);
        hidden.Remove("Beta", Now);
        Assert.Equal("", Pick(new() { ["Beta"] = Now.AddHours(-1) }, hidden: hidden));
        Assert.Equal("", Pick(new() { ["Beta"] = Now.AddHours(-1) }, hidden: new RecentHidden(_file))); // also after a restart
        Assert.Equal("Beta", Pick(new() { ["Beta"] = Now.AddHours(1) }, hidden: hidden));
        Assert.Equal("Beta", Pick([], new() { ["Beta"] = Now.AddHours(1) }, hidden: hidden)); // opened outside Porta
    }

    [Fact]
    public void Windows_record_is_understood()
    {
        Assert.Equal(@"{6D809377}\Sample App\Sample.exe", RecentApps.Decode(@"{6Q809377}\Fnzcyr Ncc\Fnzcyr.rkr"));
        var data = new byte[72];
        Assert.Null(RecentApps.LastRun(data)); // never started
        BitConverter.GetBytes(Now.ToFileTimeUtc()).CopyTo(data, 60);
        Assert.Equal(Now, RecentApps.LastRun(data));
        Assert.Null(RecentApps.LastRun(new byte[16]));
        data.AsSpan(60, 8).Fill(0x7F);
        Assert.Null(RecentApps.LastRun(data)); // nonsense
    }

    [Fact]
    public void Windows_switch_for_tracking_is_respected()
    {
        Assert.False(RecentApps.IsTracking(0));
        Assert.True(RecentApps.IsTracking(1));
        Assert.True(RecentApps.IsTracking(null)); // on unless switched off
    }

    [Fact]
    public void Windows_record_is_only_ever_read()
    {
        var code = File.ReadAllText(Path.Combine(SourceFolder(), "..", "Porta", "Services", "RecentApps.cs"));
        foreach (var change in new[] { "SetValue", "DeleteValue", "DeleteSubKey", "CreateSubKey", "writable", "LocalMachine" }) Assert.DoesNotContain(change, code);
        Assert.True(code.IndexOf("Start_TrackProgs", StringComparison.Ordinal) < code.IndexOf("OpenSubKey(AppsRecord)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(368, 88, 7)]
    [InlineData(600, 88, 7)]
    [InlineData(344, 88, 6)]
    [InlineData(368, 130, 5)]   // larger Windows text
    [InlineData(0, 0, 0)]
    public void Only_whole_icons_fit(double panel, double label, int icons) => Assert.Equal(icons, MenuLayout.RecentAppsThatFit(panel, label));

    private static string SourceFolder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;
}
