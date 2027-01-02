using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Win32;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// The search link and "Search with Porta" follow the installed version. Writes only below a throw-away key, never where
/// Windows looks.
/// </summary>
public sealed class WindowsLinksTests : IDisposable
{
    private const string Old = @"C:\Apps\porta\0.6.2\Porta.exe", New = @"C:\Apps\porta\0.6.3\Porta.exe";
    private static readonly string[] Commands =
        [@"stirling-porta\shell\open\command", @"*\shell\Porta.Search\command", @"Directory\shell\Porta.Search\command"];

    private readonly string _path = @"Software\Porta test (safe to delete) " + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _classes;

    public WindowsLinksTests() => _classes = Registry.CurrentUser.CreateSubKey(_path);

    public void Dispose()
    {
        _classes.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
    }

    private string?[] Registered() => Commands.Select(c =>
    {
        using var key = _classes.OpenSubKey(c);
        return key?.GetValue("") as string;
    }).ToArray();

    private static string?[] For(string exe) => [$"\"{exe}\" \"%1\"", $"\"{exe}\" --search-path \"%1\"", $"\"{exe}\" --search-path \"%1\""];

    [Fact]
    public void An_update_and_going_back_move_all_of_them()
    {
        WindowsLinks.Write(_classes, Old, explorerEntries: true);
        Assert.Equal(For(Old), Registered());
        WindowsLinks.Write(_classes, New, explorerEntries: true);
        Assert.Equal(For(New), Registered());
        WindowsLinks.Write(_classes, Old, explorerEntries: true);
        Assert.Equal(For(Old), Registered());
        using var icon = _classes.OpenSubKey(@"*\shell\Porta.Search");
        Assert.Equal(Old, icon!.GetValue("Icon"));
    }

    [Fact]
    public void The_Explorer_entries_follow_their_setting_and_stay_when_it_cannot_be_read()
    {
        WindowsLinks.Write(_classes, Old, explorerEntries: true);
        WindowsLinks.Write(_classes, New, explorerEntries: null);
        Assert.Equal([For(New)[0], For(Old)[1], For(Old)[2]], Registered());
        WindowsLinks.Write(_classes, New, explorerEntries: false);
        Assert.Equal([For(New)[0], null, null], Registered());
    }

    [Fact]
    public void Uninstalling_removes_both_and_nothing_else()
    {
        _classes.CreateSubKey(@"*\shell\Another.App\command").Dispose();
        WindowsLinks.Write(_classes, New, explorerEntries: true);
        WindowsLinks.Remove(_classes);
        Assert.Equal([null, null, null], Registered());
        using (var other = _classes.OpenSubKey(@"*\shell\Another.App\command")) Assert.NotNull(other);
        WindowsLinks.Remove(_classes); // nothing there: no error
    }

    [Fact]
    public void Only_the_installed_copy_changes_them()
    {
        // The tests run from a build folder, so this copy may not. What Windows has stays exactly as it is.
        static string?[] Now() => Commands.Select(c =>
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + c);
            return key?.GetValue("") as string;
        }).ToArray();
        var before = Now();
        Assert.False(WindowsLinks.Apply(true));
        Assert.False(WindowsLinks.Apply(false));
        Assert.False(WindowsLinks.Remove());
        Assert.Equal(before, Now());

        // An older version that Integra keeps isn't the installed one, wherever it is started from.
        Assert.False(StartupRegistration.OwnsEntry(Old, New, @"C:\Temp"));
        Assert.True(StartupRegistration.OwnsEntry(New, New, @"C:\Temp"));

        // Nothing goes around that check.
        foreach (var file in Directory.GetFiles(Source(""), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !f.EndsWith("WindowsLinks.cs")))
        {
            var code = File.ReadAllText(file);
            Assert.DoesNotContain("PortaSearchProtocol.Register(", code);
            Assert.DoesNotContain("ExplorerContextMenuRegistration.Register(", code);
        }
    }

    [Fact]
    public void Integra_is_told_to_run_it_and_it_answers_before_Porta_would_start()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Source(""), "..", "..", "integra-app.json")));
        Assert.Equal("Porta.exe " + WindowsLinks.RegisterSwitch, manifest.RootElement.GetProperty("registerCommand").GetString());
        var program = File.ReadAllText(Source("Program.cs"));
        int register = program.IndexOf("WindowsLinks.RegisterSwitch", StringComparison.Ordinal);
        Assert.InRange(register, 0, program.IndexOf("WinRT.ComWrappersSupport", StringComparison.Ordinal));
        Assert.InRange(register, 0, program.IndexOf("SettingsProblem.Load(App.Settings)", StringComparison.Ordinal)); // which may write
        Assert.Contains("bool links = WindowsLinks.Remove();", File.ReadAllText(Source(@"Services\SignInTask.cs")));
    }

    private static string Source(string file, [CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", file));
}
