using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>The saved names and icons that fill Pinned until Windows has listed the apps. The menu itself: <see cref="MenuGridCheck"/>.</summary>
public sealed class PinCacheTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("porta-pins-").FullName;
    private string FilePath => Path.Combine(_folder, "pins-cache.json");
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static AppEntry App(string id, string? name = null) => new() { Id = id, Name = name ?? id };

    [Fact]
    public void Names_and_icons_come_back_as_they_were_saved()
    {
        var pixels = Enumerable.Range(0, 60 * 60 * 4).Select(i => (byte)(i * 7)).ToArray();
        new PinCache(FilePath).Write([("sample.notes", "Notes", new ShellIcons.Pixels(pixels, 60, 60)), ("sample.mail", "Mail", null)]);
        var back = new PinCache(FilePath).ReadPixels();
        Assert.Equal(["Notes", "Mail"], back.Select(a => a.Name));
        Assert.Equal(pixels, back[0].Icon!.Bgra);
        Assert.Null(back[1].Icon);
        Assert.Single(Directory.GetFiles(_folder)); // nothing half written is left
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[null]")]
    [InlineData("""[{"Id":"","Name":"x"}]""")]
    public void A_damaged_cache_counts_as_none(string text)
    {
        File.WriteAllText(FilePath, text);
        Assert.Empty(new PinCache(FilePath).ReadPixels());
    }

    [Fact]
    public void A_damaged_icon_leaves_the_name()
    {
        File.WriteAllText(FilePath, """[{"Id":"a","Name":"Notes","Width":60,"Height":60,"Icon":"AAAA"},{"Id":"b","Name":"Mail","Width":900000,"Height":9,"Icon":"AAAA"}]""");
        var back = new PinCache(FilePath).ReadPixels();
        Assert.Equal(["Notes", "Mail"], back.Select(a => a.Name));
        Assert.All(back, a => Assert.Null(a.Icon));
    }

    [Fact]
    public void No_cache_yet_is_fine() => Assert.Empty(new PinCache(FilePath).ReadPixels());

    [Fact]
    public void Windows_gives_the_name_of_one_app_without_the_whole_list()
    {
        var name = Sta.Run(() => ShellIcons.NameOf(Environment.GetFolderPath(Environment.SpecialFolder.Windows))).Result;
        Assert.Equal("Windows", name);
        Assert.Null(Sta.Run(() => ShellIcons.NameOf(@"shell:AppsFolder\Sample.NoSuchApp")).Result);
    }

    [Fact]
    public void The_app_list_goes_ahead_of_folders_that_may_be_on_a_sleeping_drive()
    {
        var app = File.ReadAllText(Path.Combine(Here(), "..", "Porta", "App.xaml.cs"));
        Assert.True(app.IndexOf("Catalog.LoadAsync()", StringComparison.Ordinal) < app.IndexOf("RecentItems.Enable()", StringComparison.Ordinal));
        var code = File.ReadAllText(Path.Combine(Here(), "..", "Porta", "Services", "RecentItems.cs"));
        code = code[code.IndexOf("quickAccess.Items()", StringComparison.Ordinal)..];
        Assert.True(code.IndexOf("!DriveUsable(path, drives)", StringComparison.Ordinal) < code.IndexOf("item.ExtendedProperty(", StringComparison.Ordinal));
    }

    /// <summary>A method of a Windows object, handed over as a callback, is taken for that object and throws: it must be wrapped.</summary>
    [Fact]
    public void Callbacks_are_never_a_method_of_a_Windows_object()
    {
        foreach (var file in Directory.GetFiles(Path.Combine(Here(), "..", "Porta"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\")))
            Assert.DoesNotMatch(@"TryEnqueue\((soon|_?\w*[tT]imer)\.\w+\)", string.Join("\n", File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//"))));
    }

    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
