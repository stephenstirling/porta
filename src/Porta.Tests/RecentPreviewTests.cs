using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Real previews in Recent: only with the setting on, only on the shared shell thread, cached.</summary>
public sealed class RecentPreviewTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative));

    [Theory]
    [InlineData(@"C:\Users\someone\Pictures\garden.jpg", true, true)]
    [InlineData(@"C:\Users\someone\Pictures\garden.jpg", false, false)] // setting off: nothing is looked for
    [InlineData(@"\\nas\photos\garden.jpg", true, false)]               // network: a sleeping drive isn't woken
    [InlineData(@"garden.jpg", true, false)]                            // not a full path
    [InlineData("", true, false)]
    [InlineData(null, true, false)]
    public void Previews_are_only_looked_for_with_the_setting_on_and_local_files(string? path, bool settingOn, bool expected)
    {
        Assert.Equal(expected, IconLoader.MayPreview(path, settingOn));
    }

    [Fact]
    public void The_setting_is_on_by_default_and_old_settings_files_load_with_it_on()
    {
        Assert.True(new PortaSettings().ShowRecentPreviews);
        var old = JsonSerializer.Deserialize<PortaSettings>("""{ "ShowRecent": true, "GlassTint": "Slate" }""")!;
        Assert.True(old.ShowRecentPreviews);
        var off = JsonSerializer.Deserialize<PortaSettings>("""{ "ShowRecentPreviews": false }""")!;
        Assert.False(off.ShowRecentPreviews);
    }

    [Fact]
    public void Nothing_is_read_before_the_setting_is_checked()
    {
        var loader = Source(@"Services\IconLoader.cs");
        var request = loader[loader.IndexOf("public void RequestPreview", StringComparison.Ordinal)..];
        request = request[..request.IndexOf("private static (ShellIcons.Pixels? Pixels, bool Changed) LoadPreview", StringComparison.Ordinal)];
        var gate = request.IndexOf("MayPreview(path, App.Settings.Current.ShowRecentPreviews)", StringComparison.Ordinal);
        Assert.True(gate > 0);
        Assert.True(gate < request.IndexOf("Sta.Shell(", StringComparison.Ordinal));
        Assert.DoesNotContain("File.", request[..gate]);
    }

    [Fact]
    public void Windows_thumbnails_are_only_made_on_the_shared_shell_thread()
    {
        // The only caller of GetThumbnailPixels is LoadPreview, which only ever runs through Sta.Shell.
        var callers = Directory.EnumerateFiles(Path.GetDirectoryName(Source_path())!, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\"))
            .Where(f => File.ReadAllText(f).Contains("GetThumbnailPixels(", StringComparison.Ordinal))
            .Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["IconLoader.cs", "ShellIcons.cs"], callers);

        var loader = Source(@"Services\IconLoader.cs");
        Assert.Single(Regex.Matches(loader, @"LoadPreview\("), m => loader[..m.Index].EndsWith("Sta.Shell(() => ", StringComparison.Ordinal));
        Assert.Contains("SIIGBF_THUMBNAILONLY | SIIGBF_CROPTOSQUARE", Source(@"Services\ShellIcons.cs"));
    }

    [Fact]
    public void Reset_appearance_turns_previews_back_on_and_both_lists_draw_them()
    {
        var code = Source("MenuWindow.xaml.cs");
        var reset = code[code.IndexOf("private void ResetGlassAppearance_Click", StringComparison.Ordinal)..];
        Assert.Contains("ShowRecentPreviewsToggle.IsOn = true;", reset[..reset.IndexOf('}')]);
        Assert.Contains("App.Icons.RequestPreview(item, item.TargetPath, MenuLayout.RowIconSize);", code);
        Assert.Contains("App.Icons.RequestPreview(entry, entry.IsFolder ? null : entry.FullPath, MenuLayout.PathRowIconSize);",
            Source(@"Services\RecentItems.cs"));

        var xaml = Source("MenuWindow.xaml");
        Assert.Contains("Header=\"Show previews in Recent\"", xaml);
        Assert.Equal(2, Regex.Matches(xaml, @"<ImageBrush ImageSource=""\{x:Bind Preview, Mode=OneWay\}"" Stretch=""UniformToFill"" />").Count);
    }

    private static string Source_path([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", "Porta.csproj");
}
