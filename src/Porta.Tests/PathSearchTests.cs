using System.Diagnostics.Tracing;
using System.Text.RegularExpressions;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>A typed path never reaches an online search. A failure here means that Porta could send one.</summary>
public sealed class PathNeverOnlineTests
{
    public static readonly string[] Paths =
    [
        @"C:\Users\Sample\Documents\Budget 2026.xlsx", @"c:\", "C:", "C:/Users/Sample/notes.txt", @"D:\Projects\Café",
        @"\\server\share", @"\\server\share\Plans\report.docx", "//server/share", @"\\?\C:\Users\Sample", @"\\192.0.2.1\files",
        @"%APPDATA%\Porta", "%APPDATA%", @"%USERPROFILE%\Desktop\a b.txt", "%ProgramFiles(x86)%\\Sample",
        @"~\Documents", "~/Documents", "~", "shell:startup", "shell:AppsFolder", "SHELL:Downloads", "shell:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
        "file:///C:/Users/Sample/a.txt", "file://server/share/a.txt",
    ];

    /// <summary>Each path as it comes: plain, quoted, with spaces, with the marks Windows copies along, with curly quotes.</summary>
    private static IEnumerable<string> Forms(string path) => [path, $"\"{path}\"", $"\"{path}", $"  {path}  ", "\u202A" + path, $"“{path}”"];

    [Fact]
    public void Every_kind_of_path_is_seen_as_one()
    {
        foreach (var path in Paths)
            foreach (var form in Forms(path)) Assert.True(SearchText.KindOf(form) == SearchKind.Path, form);
    }

    [Fact]
    public void A_path_stays_on_the_PC_at_every_letter_that_is_typed()
    {
        foreach (var form in Paths.SelectMany(Forms))
        {
            // From where it can be told from a word: "C", "%", "she" and "file" aren't paths yet.
            int start = Enumerable.Range(1, form.Length).First(n => !SearchText.MayGoOnline(form[..n]));
            var before = SearchText.Clean(form[..(start - 1)]).Trim('"');
            Assert.True(before is "" or "C" or "c" or "D" or "/" or "%" || "shell".StartsWith(before, StringComparison.OrdinalIgnoreCase) || "file".StartsWith(before), $"{form}: “{before}” could be sent");
            for (int n = start; n <= form.Length; n++) Assert.False(SearchText.MayGoOnline(form[..n]), form[..n]);
        }
    }

    [Theory]
    [InlineData(@"error opening C:\Users\Sample\a.txt")]
    [InlineData("can't find C:/Users/Sample/a.txt")]
    [InlineData(@"""C:\a b\c.exe"" --flag")]
    [InlineData(@"open \\server\share")]
    [InlineData(@"Users\Sample\Documents")]
    [InlineData(@"where is %APPDATA%")]
    [InlineData(@"C:Users")]
    [InlineData("see file:///C:/a.txt")]
    public void Words_with_a_path_among_them_stay_on_the_PC_too(string text) => Assert.Equal(SearchKind.LocalOnly, SearchText.KindOf(text));

    [Theory]
    [InlineData("https://example.com/a/b")]
    [InlineData("15% of 240")]
    [InlineData("72 f in c")]
    [InlineData("c: drive full")]
    [InlineData("and/or")]
    [InlineData("shell script")]
    [InlineData("5 usd in eur")]
    [InlineData("? weather")]
    [InlineData("rock 'n' roll")]
    public void Ordinary_searches_still_go_everywhere(string text) => Assert.Equal(SearchKind.Normal, SearchText.KindOf(text));

    [Fact]
    public void Only_a_question_mark_in_front_offers_the_web_and_sends_nothing_by_itself()
    {
        foreach (var path in Paths)
        {
            Assert.Equal(SearchKind.WebOnly, SearchText.KindOf("?" + path));
            Assert.Equal(SearchKind.WebOnly, SearchText.KindOf("? \"" + path + "\""));
            Assert.False(SearchText.MayGoOnline("?" + path)); // while typing
            Assert.Contains(Uri.EscapeDataString(path), WebSearch.UrlFor("Google", SearchText.WebTerm("? " + path), asked: true));
        }
    }

    [Fact]
    public void No_search_address_can_be_made_from_a_path()
    {
        var forum = ForumSite.From("forum.example.com", "Example forum")!;
        Func<string, string>[] addresses =
        [
            p => WebSearch.UrlFor("Google", p), p => WebSearch.UrlFor("Bing", p), p => WebSearch.UrlFor("DuckDuckGo", p),
            SiteSearch.LinkedIn, SiteSearch.LinkedInPeople, SiteSearch.LinkedInCompanies, SiteSearch.LinkedInJobs, SiteSearch.LinkedInPosts,
            SiteSearch.Amazon, SiteSearch.Ebay, forum.SearchUrl, forum.GoogleUrl,
            Services.Games.EpicLibrary.StoreSearchUrl, Services.Games.GogLibrary.StoreSearchUrl, Services.Games.XboxLibrary.StoreSearchUrl,
        ];
        foreach (var address in addresses)
        {
            address("sample"); // an ordinary word works
            foreach (var path in Paths) Assert.Throws<InvalidOperationException>(() => address(path));
        }
    }

    [Fact]
    public async Task The_online_searches_send_nothing_for_a_path()
    {
        using var requests = new Requests();
        var forum = ForumSite.From("forum.example.com", "Example forum")!;
        var none = new HashSet<string>();
        foreach (var path in Paths)
        {
            Assert.Empty(await WikipediaSearch.SearchAsync(path, default));
            Assert.Empty(await MediaSearch.SearchAsync(path, MediaSearchProvider.Imdb, default));
            Assert.Empty(await MediaSearch.SearchAsync(path, MediaSearchProvider.YouTube, default));
            Assert.Empty(await EbaySearch.SearchAsync(path, default));
            Assert.Empty(await ForumSearch.SearchAsync(forum, path, default));
            Assert.Empty(await Services.Games.SteamLibrary.SearchStoreAsync(path, none, default));
            Assert.Empty(await Services.Games.GogLibrary.SearchStoreAsync(path, none, default));
        }
        // .NET hides the search text in these events, so any request to one of these places counts.
        string[] places = ["wikipedia", "bing", "imdb", "ebay", "forum.example.com", "steampowered", "gog.com"];
        Assert.DoesNotContain(requests.Seen, r => places.Any(p => r.Contains(p, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Every web request that .NET makes in this process while it is alive.</summary>
    private sealed class Requests : EventListener
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Seen = new();
        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Informational);
        }
        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.EventName == "RequestStart") Seen?.Enqueue(string.Join(" ", e.Payload ?? new([])));
        }
    }

    [Fact]
    public void A_new_online_search_has_to_go_through_the_guard()
    {
        // These put only names that Porta knows, or the town in the settings, in an address.
        string[] known = ["SearchText.cs", "Program.cs", "BattleNetCatalog.cs", "EpicArtworkService.cs", "OpenMeteo.cs", "ForumSite.cs", "MediaSearch.cs", "WikipediaSearch.cs"];
        foreach (var file in Directory.EnumerateFiles(Source(), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\")))
        {
            var code = File.ReadAllText(file);
            if (!known.Contains(Path.GetFileName(file))) Assert.False(code.Contains("EscapeDataString"), Path.GetFileName(file) + " makes a web address without SearchText.ForWeb");
            Assert.False(Regex.IsMatch(code, @"EscapeDataString\((query|term|typed|text)\b") && Path.GetFileName(file) is not ("SearchText.cs" or "Program.cs" or "EpicArtworkService.cs"), Path.GetFileName(file));
        }
    }

    [Fact]
    public void The_search_box_stops_before_every_online_search()
    {
        var code = File.ReadAllText(Path.Combine(Source(), "MenuWindow.xaml.cs")).Replace("\r\n", "\n");
        int start = code.IndexOf("private void SearchBox_TextChanged(", StringComparison.Ordinal);
        code = code[start..code.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        int path = code.IndexOf("if (kind is SearchKind.Path or SearchKind.WebOnly)", StringComparison.Ordinal), local = code.IndexOf("if (!online) return;", StringComparison.Ordinal);
        Assert.True(path > 0 && local > path);
        foreach (var online in new[] { "AddStoreResultsAsync", "AddWikipediaResultsAsync", "AddForumResultsAsync", "AddMediaResultsAsync", "AddEbayListingsAsync", "LoadBattleNetPicturesAsync" })
            Assert.True(code.IndexOf(online, StringComparison.Ordinal) > local, online);
        foreach (var row in new[] { "AddQuickAnswer(", "AddWebRow(", "AddSiteSearchRows(", "EpicCoverCache.Request(" })
            Assert.True(code.IndexOf(row, StringComparison.Ordinal) > path, row);
    }

    private static string Source([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta"));

    [Fact]
    public void Search_with_Porta_in_File_Explorer_hands_over_a_path_that_stays_here()
    {
        string[] chosen = [@"C:\Users\Sample\100% & more #1.txt", @"C:\", @"\\server\share\a+b.txt", @"C:\" + new string('a', 200) + @"\" + new string('b', 200)];
        foreach (var path in chosen)
        {
            var query = ExplorerContextMenuRegistration.QueryFromPath(path)!;
            var arrived = PortaSearchProtocol.QueryFromUri(new Uri("stirling-porta://search?q=" + Uri.EscapeDataString(query)));
            Assert.Equal(path, arrived);
            Assert.Equal(SearchKind.Path, SearchText.KindOf(arrived));
        }
    }
}

public sealed class TypedPathTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("porta-path-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Make(string name, bool folder = false)
    {
        var path = Path.Combine(_folder, name);
        if (folder) Directory.CreateDirectory(path); else File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void A_file_is_found_with_and_without_quotes()
    {
        var file = Make("a b.txt");
        foreach (var text in new[] { file, $"\"{file}\"", $"\"{file}", file.Replace('\\', '/'), "file:///" + file.Replace('\\', '/').Replace(" ", "%20") })
        {
            var answer = new TypedPath(text).Look();
            Assert.Equal((PathState.Found, file, false), (answer.State, answer.FullPath, answer.IsFolder));
        }
    }

    [Fact]
    public void Short_forms_stand_for_the_right_folder()
    {
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), new TypedPath("~").Full);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + @"\Sample", new TypedPath(@"%APPDATA%\Sample").Full);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.Startup), new TypedPath("shell:startup").Look().FullPath, ignoreCase: true);
        Assert.Equal(PathState.WindowsFolder, new TypedPath("shell:AppsFolder").Look().State);
        Assert.Equal(PathState.Missing, new TypedPath("shell:no such name").Look().State);
        Assert.Contains("%APPDATA%", new TypedPath("%appd").Look().Tabs, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("shell:Startup", new TypedPath("shell:star").Look().Tabs, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(@"C:\a\.\b\..\c", @"C:\a\c")]
    [InlineData(@"C:\..\..", @"C:\")]
    [InlineData("C:", @"C:\")]
    [InlineData(@"\\server\share\..\a", @"\\server\share\a")]
    [InlineData(@"\\?\C:\a", @"C:\a")]
    [InlineData(@"\\?\UNC\server\share", @"\\server\share")]
    [InlineData(@"\\.\PhysicalDrive0", null)]
    [InlineData(@"C:\*.txt", null)]
    [InlineData("\\\\server\\a\" /b", null)]
    public void Paths_are_tidied_without_asking_a_drive(string typed, string? full) => Assert.Equal(full, TypedPath.Normalize(typed));

    [Fact]
    public void A_folder_lists_what_is_inside_folders_first_without_hidden_ones()
    {
        Make("file10.txt"); Make("file2.txt"); Make("zebra", folder: true);
        File.SetAttributes(Make("secret.txt"), FileAttributes.Hidden);
        var answer = new TypedPath(_folder).Look();
        Assert.True(answer.IsFolder);
        Assert.Equal(["zebra", "file2.txt", "file10.txt"], answer.Rows.Select(r => r.Name));
    }

    [Fact]
    public void Tab_goes_through_the_names_that_start_as_typed()
    {
        Make("Photos", folder: true); Make("Photos old", folder: true); Make("plan.txt");
        var answer = new TypedPath(_folder + @"\ph").Look();
        Assert.Equal((PathState.Missing, _folder), (answer.State, answer.Nearest));
        Assert.Equal([_folder + @"\Photos", _folder + @"\Photos old"], answer.Tabs);
        Assert.Equal([$"\"{_folder}\\plan.txt"], new TypedPath($"\"{_folder}\\pl").Look().Tabs); // the quote stays
        Assert.Equal(3, new TypedPath(_folder + "\\").Look().Tabs.Count);
    }

    [Fact]
    public void A_missing_path_names_the_nearest_folder_that_exists()
    {
        var file = Make("a.txt");
        Assert.Equal(_folder, new TypedPath(_folder + @"\no\such\thing").Look().Nearest);
        Assert.Equal(_folder, new TypedPath(file + @"\more").Look().Nearest);
    }

    [Theory]
    [InlineData(@"C:\a\setup.exe", "Run")]
    [InlineData(@"C:\a\go.BAT", "Run")]
    [InlineData(@"C:\a\notes.txt", "Open")]
    public void Programs_and_scripts_say_Run(string path, string action) =>
        Assert.Equal(action, new PathEntry { Name = "x", FullPath = path, IsFolder = false }.ActionText);

    [Fact]
    public void A_folder_never_says_Run() => Assert.Equal("Open", new PathEntry { Name = "x", FullPath = @"C:\a.com", IsFolder = true }.ActionText);

    // ---------- Network and slow drives ----------

    /// <summary>A PC with C:, a mapped drive N:, and a link C:\link to another computer. Fails when a network place is asked.</summary>
    private sealed class Disk : PathDisk
    {
        public int Asked;
        public bool MayContact;
        public override bool IsNetworkDrive(string root) => root.StartsWith("N", StringComparison.OrdinalIgnoreCase);
        private void Check(string path)
        {
            Asked++;
            if (!MayContact) Assert.False(path.StartsWith(@"\\") || path.StartsWith("N:", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"C:\link\"), "asked " + path);
        }
        public override FileAttributes? Attributes(string path)
        {
            Check(path);
            return path switch
            {
                @"C:\" or @"\\server\share" => FileAttributes.Directory,
                @"C:\link" => FileAttributes.Directory | FileAttributes.ReparsePoint,
                _ => null,
            };
        }
        public override string? LinkTarget(string path, bool folder) => @"\\server\share";
        public override IEnumerable<(string, FileAttributes)> List(string folder) { Check(folder); return []; }
    }

    [Theory]
    [InlineData(@"\\server")]
    [InlineData(@"\\server\share\a~1\b")]
    [InlineData("//server/share")]
    [InlineData("file://server/share")]
    [InlineData(@"N:\Plans\a.txt")]
    [InlineData(@"n:")]
    [InlineData(@"C:\link")]
    [InlineData(@"C:\link\sub\a.txt")]
    public void A_network_place_is_not_contacted_before_Enter(string text)
    {
        var answer = new TypedPath(text, new Disk()).Look();
        Assert.Equal(PathState.Network, answer.State);
        Assert.Empty(answer.Rows);
        Assert.Empty(answer.Tabs);
    }

    [Fact]
    public void After_Enter_the_nearest_network_folder_is_found()
    {
        var disk = new Disk { MayContact = true };
        Assert.Equal((PathState.Found, true), (new TypedPath(@"\\server\share", disk).LookOnNetwork().State, new TypedPath(@"\\server\share", disk).LookOnNetwork().IsFolder));
        Assert.Equal(@"\\server\share", new TypedPath(@"\\server\share\no\file.txt", disk).LookOnNetwork().Nearest);
    }

    [Fact]
    public async Task A_drive_that_hangs_holds_up_neither_the_caller_nor_other_drives()
    {
        using var hang = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        PathAnswer Answer(string name) => new(PathState.Found, name);
        var slow = PathLookup.Ask("test slow", _ => { started.Set(); hang.Wait(); return Answer("first"); }); // returns at once
        Assert.True(started.Wait(5000));
        var skipped = PathLookup.Ask("test slow", _ => Answer("second"));
        var last = PathLookup.Ask("test slow", _ => Answer("third"));
        Assert.Null(await skipped);
        Assert.Equal("other", (await PathLookup.Ask("test other", _ => Answer("other")))!.FullPath);
        Assert.False(slow.IsCompleted);
        hang.Set();
        Assert.Null(await slow); // something newer was asked
        Assert.Equal("third", (await last)!.FullPath);
    }

    [Fact]
    public async Task A_failed_lookup_gives_no_answer_and_the_next_one_works()
    {
        Assert.Null(await PathLookup.Ask("test fail", _ => throw new InvalidOperationException()));
        Assert.NotNull(await PathLookup.Ask("test fail", _ => new(PathState.Missing, "")));
    }

    [Fact]
    public void Typed_paths_are_not_written_to_the_log()
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta"));
        foreach (var file in new[] { "MenuWindow.TypedPath.cs", @"Services\TypedPath.cs", @"Services\SearchText.cs" })
            foreach (var line in File.ReadLines(Path.Combine(source, file)).Where(l => l.Contains("Log.Write(")))
                Assert.Contains("\"couldn't open a typed path: error 0x{ex.HResult:X8}\"", line);
    }

    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => here;
}
