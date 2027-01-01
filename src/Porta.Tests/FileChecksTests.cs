using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>A slow network drive never holds up the menu.</summary>
public sealed class FileChecksTests
{
    private static void Until(Func<bool> done) => Assert.True(SpinWait.SpinUntil(done, 10_000));

    [Fact]
    public void A_network_drive_that_does_not_answer_is_not_waited_for()
    {
        using var answer = new ManualResetEventSlim();
        int asked = 0;
        var checks = new FileChecks(_ => true, _ => { Interlocked.Increment(ref asked); answer.Wait(); return null; });
        // The drive only answers after these calls have returned, so waiting for it would hang here.
        Assert.False(checks.KindOf(@"N:\Sample\Lake.jpg")); // not known yet: it counts as a file
        Assert.False(checks.KindOf(@"N:\Sample\Lake.jpg"));
        Assert.False(checks.KindOf(@"N:\Sample\Other.jpg"));
        answer.Set();
        Until(() => checks.KindOf(@"N:\Sample\Lake.jpg") is null); // gone, once the drive has said so
        Until(() => checks.KindOf(@"N:\Sample\Other.jpg") is null);
    }

    [Fact]
    public void The_last_answer_is_used_and_asked_again_each_time()
    {
        bool? there = true;
        var checks = new FileChecks(_ => true, _ => there);
        Until(() => checks.KindOf(@"N:\Sample\Photos") == true); // a folder
        there = null;
        Until(() => checks.KindOf(@"N:\Sample\Photos") is null);
        there = false;
        Until(() => checks.KindOf(@"N:\Sample\Photos") == false);
    }

    [Fact]
    public void Files_on_this_PC_are_checked_at_once_and_servers_never_asked()
    {
        var checks = new FileChecks(_ => false, path => path.Contains("Gone") ? null : false);
        Assert.Null(checks.KindOf(@"C:\Sample\Gone.jpg"));
        Assert.False(checks.KindOf(@"C:\Sample\Lake.jpg"));
        Assert.False(new FileChecks(_ => true, _ => throw new InvalidOperationException("asked")).KindOf(@"\\server\share\Gone.jpg"));
    }

    [Fact]
    public void Recent_only_checks_files_this_way()
    {
        var here = Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta", "Services", "RecentFiles.cs");
        var code = File.ReadAllText(here);
        Assert.DoesNotContain("File.Exists(", code);
        Assert.Contains("FileChecks.Current.KindOf(target)", code);
    }

    private static string Here([CallerFilePath] string path = "") => path;
}
