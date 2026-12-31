using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Xunit;

namespace Porta.Tests;

/// <summary>
/// Opens the real settings window and measures it (<see cref="LayoutCheck"/>): every section and a search, from the smallest
/// size to maximized, with normal and larger text. Nothing may pass the window's edge or be cut off. It runs in a Porta.exe
/// of its own that never gets as far as Porta's own code (no key hook, tray icon or settings file), on a desktop of its own,
/// so nothing shows on the screen. It runs after the other tests: each of its waits holds one of .NET's worker threads.
/// </summary>
[Collection(OnItsOwn.Name)]
public class SettingsLayoutTests
{
    [Fact]
    public async Task Everything_stays_inside_the_settings_window_at_every_size()
    {
        // Windows' text size (2.25 is the most it offers) and the screen's scale.
        (double Text, double Scale)[] looks = [(1, 1), (1, 1.25), (1, 1.5), (1.5, 1), (2.25, 1.5)];
        var reports = await Task.WhenAll(looks.Select(look => Task.Run(() => Measure(look.Text, look.Scale))));
        var problems = string.Join("\n", reports.SelectMany(r => r));
        Assert.True(problems.Length == 0, problems);
    }

    /// <summary>The real menu window, with the frame Windows puts around it: <see cref="MenuGridCheck"/>.</summary>
    [Fact]
    public async Task Recent_pictures_are_four_across_and_show_whole_rows_only()
    {
        var reports = await Task.WhenAll(new[] { 1, 1.25, 1.5 }.Select(scale => Task.Run(() => Measure(1, scale, MenuGridCheck.Done))));
        var problems = string.Join("\n", reports.SelectMany(r => r));
        Assert.True(problems.Length == 0, problems);
    }

    private static List<string> Measure(double textSize, double scale, string? menu = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"porta-layout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var end = Run(folder, textSize, scale, menu is not null);
            var file = Path.Combine(folder, "report.txt");
            var lines = File.Exists(file) ? File.ReadAllLines(file).ToList() : [];
            if (!lines.Remove(menu ?? $"measured {LayoutCheck.Pages} pages")) lines.Add("it didn't get to the end: " + end);
            return lines.ConvertAll(l => $"screen {scale * 100}%, text {textSize * 100}%: {l}");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Returns how it ended, for when it stopped early.</summary>
    private static string Run(string report, double textSize, double scale, bool menu)
    {
        var name = "PortaLayout" + Guid.NewGuid().ToString("N");
        var desktop = CreateDesktop(name, 0, 0, 0, 0x10000000 /* GENERIC_ALL */, 0);
        Assert.True(desktop != 0, "no desktop: error " + Marshal.GetLastWin32Error());
        try
        {
            var variables = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
                .ToDictionary(e => (string)e.Key, e => (string?)e.Value, StringComparer.OrdinalIgnoreCase);
            variables["DOTNET_STARTUP_HOOKS"] = typeof(SettingsLayoutTests).Assembly.Location; // runs StartupHook, below, before Porta's Main
            variables[LayoutCheck.ReportFolder] = report;
            if (menu) variables[MenuGridCheck.Mode] = "1";
            variables[LayoutCheck.TextSize] = textSize.ToString(CultureInfo.InvariantCulture);
            variables[LayoutCheck.ScreenScale] = scale.ToString(CultureInfo.InvariantCulture);
            var block = string.Concat(variables.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase).Select(v => $"{v.Key}={v.Value}\0")) + "\0";
            var start = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = @"WinSta0\" + name };
            Assert.True(CreateProcess(Path.Combine(AppContext.BaseDirectory, "Porta.exe"), 0, 0, 0, false, 0x400 /* the variables are Unicode */,
                block, AppContext.BaseDirectory, ref start, out var started), "couldn't start: error " + Marshal.GetLastWin32Error());
            string end;
            using (var process = Process.GetProcessById(started.Id))
            {
                _ = process.SafeHandle; // held, so the exit code can be read once it has ended
                bool ended = process.WaitForExit(90_000);
                if (!ended) process.Kill(); // the one started here
                end = ended ? $"exit code 0x{process.ExitCode:X8} after {(process.ExitTime - process.StartTime).TotalSeconds:0.0} s" : "still running after 90 s";
            }
            CloseHandle(started.Thread);
            CloseHandle(started.Process);
            return end;
        }
        finally { CloseDesktop(desktop); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved, Desktop, Title;
        public int X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
        public short Show, Reserved2Size;
        public nint Reserved2, Input, Output, Error;
    }

    private struct ProcessInfo { public nint Process, Thread; public int Id, ThreadId; }

    [DllImport("user32.dll", EntryPoint = "CreateDesktopW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktop(string name, nint device, nint mode, int flags, uint access, nint security);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string exe, nint line, nint process, nint thread, bool inherit, int flags,
        string environment, string folder, ref StartupInfo start, out ProcessInfo started);
}
