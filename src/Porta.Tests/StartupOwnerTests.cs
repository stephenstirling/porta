using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// Only the installed Porta writes or removes the sign-in entry, so a build or a test copy never changes what starts at
/// sign-in; and Windows' own startup switch for Porta is only ever read, never switched back on.
/// </summary>
public class StartupOwnerTests
{
    private const string Temp = @"C:\Users\someone\AppData\Local\Temp\";
    private const string Installed = @"C:\Users\someone\AppData\Local\Integra\Apps\porta\0.5.4\Porta-0.5.4-win-x64\Porta.exe";

    [Fact]
    public void With_Integra_only_the_copy_its_list_names_owns_the_entry()
    {
        Assert.True(StartupRegistration.OwnsEntry(Installed, Installed, Temp));
        Assert.True(StartupRegistration.OwnsEntry(Installed.ToUpperInvariant(), Installed, Temp));
        // the older version Integra keeps for going back, a build, and a copy unzipped elsewhere
        Assert.False(StartupRegistration.OwnsEntry(@"C:\Users\someone\AppData\Local\Integra\Apps\porta\0.5.3\Porta-0.5.3-win-x64\Porta.exe", Installed, Temp));
        Assert.False(StartupRegistration.OwnsEntry(@"C:\src\porta\src\Porta\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Porta.exe", Installed, Temp));
        Assert.False(StartupRegistration.OwnsEntry(@"C:\Tools\Porta\Porta.exe", Installed, Temp));
    }

    [Fact]
    public void Without_Integra_a_copy_unzipped_by_hand_owns_it_but_builds_and_temp_copies_never_do()
    {
        Assert.True(StartupRegistration.OwnsEntry(@"C:\Tools\Porta\Porta.exe", null, Temp));
        Assert.False(StartupRegistration.OwnsEntry(@"C:\src\porta\src\Porta\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Porta.exe", null, Temp));
        Assert.False(StartupRegistration.OwnsEntry(@"C:\src\porta\src\Porta\bin\Release\net10.0-windows10.0.19041.0\win-x64\Porta.exe", null, Temp));
        Assert.False(StartupRegistration.OwnsEntry(Temp + @"claude\scratchpad\app\Porta.exe", null, Temp));
    }

    [Fact]
    public void Windows_startup_switch_is_only_read()
    {
        var porta = Path.Combine(SourceDir(), "..", "Porta");
        var registration = File.ReadAllText(Path.Combine(porta, "Services", "StartupRegistration.cs"));
        Assert.Contains("Registry.CurrentUser.OpenSubKey(ApprovedKey)", registration); // read-only
        Assert.DoesNotContain("OpenSubKey(ApprovedKey,", registration);
        Assert.DoesNotContain("CreateSubKey(ApprovedKey", registration);
        // Nothing else in Porta goes near it.
        foreach (var file in Directory.EnumerateFiles(porta, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                                 && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                                 && !f.EndsWith("StartupRegistration.cs", StringComparison.Ordinal)))
            Assert.DoesNotContain("StartupApproved", File.ReadAllText(file));
    }

    [Fact]
    public void Menu_has_the_quiet_line_with_a_way_to_Windows_and_a_way_to_dismiss_it()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceDir(), "..", "Porta", "MenuWindow.xaml"));
        Assert.Contains("Text=\"Porta is turned off in Windows startup\"", xaml);
        Assert.Contains("Click=\"StartupOffLineDismiss_Click\"", xaml);
        var line = xaml[xaml.IndexOf("x:Name=\"StartupOffLine\"", StringComparison.Ordinal)..];
        Assert.Contains("Click=\"OpenStartupSettings_Click\"", line[..line.IndexOf("</Grid>", StringComparison.Ordinal)]);
        Assert.Equal("ms-settings:startupapps", StartupRegistration.WindowsStartupSettings);
    }

    private static string SourceDir([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
