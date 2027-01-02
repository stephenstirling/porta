using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;
using static Porta.Services.SettingsProblem;

namespace Porta.Tests;

/// <summary>Settings that are damaged or can't be read must never cost the user their pins.</summary>
public sealed class SettingsProblemTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("porta-settings-").FullName;
    private string Main => Path.Combine(_folder, "settings.json");
    private string LastGood => Path.Combine(_folder, "settings.last-good.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Settings with a pin and an opacity of the user's own, on disk together with their copy.</summary>
    private async Task<string> SavedAsync()
    {
        var store = new SettingsStore(_folder);
        store.Load();
        store.Current.FirstRunDone = true;
        store.Current.GlassOpacity = 37;
        store.Pin("sample.app");
        await store.LastGoodKept;
        return File.ReadAllText(Main);
    }

    private static bool Own(SettingsStore store) => store.IsPinned("sample.app") && store.Current.GlassOpacity == 37;

    private bool Load(SettingsStore store, params Choice[] answers)
    {
        var left = new Queue<Choice>(answers);
        bool loaded = SettingsProblem.Load(store, (_, _) => left.Dequeue(), TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50));
        Assert.Empty(left);
        return loaded;
    }

    [Fact]
    public async Task Every_save_and_every_good_start_keep_a_copy()
    {
        var saved = await SavedAsync();
        Assert.Equal(saved, File.ReadAllText(LastGood));

        File.Delete(LastGood); // such as settings from a Porta that kept none
        var store = new SettingsStore(_folder);
        store.Load();
        await store.LastGoodKept;
        Assert.Equal(saved, File.ReadAllText(LastGood));
        Assert.False(store.WasDamaged);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0\0\0\0\0")] // what a power cut can leave
    [InlineData("{ \"Version\": 6, \"Profi")]
    [InlineData("null")]
    [InlineData("{ \"Profiles\": null }")]
    [InlineData("{ \"Profiles\": [null] }")]
    public async Task A_damaged_file_is_replaced_by_the_last_good_copy(string damaged)
    {
        await SavedAsync();
        File.WriteAllText(Main, damaged);

        var store = new SettingsStore(_folder);
        Assert.True(Load(store));
        await store.LastGoodKept;
        Assert.True(Own(store));
        Assert.True(store.LoadedExistingFile); // not taken for a new Porta
        Assert.NotNull(store.RecoveredFrom);
        Assert.Equal(damaged, File.ReadAllText(Main + ".damaged"));

        var next = new SettingsStore(_folder); // repaired on disk too
        next.Load();
        Assert.True(Own(next) && !next.WasDamaged);
    }

    [Fact]
    public async Task Damaged_with_no_good_copy_starts_fresh_and_keeps_the_damaged_file()
    {
        await SavedAsync();
        File.WriteAllText(Main, "{");
        File.WriteAllText(LastGood, "{");
        var store = new SettingsStore(_folder);
        Assert.True(Load(store));
        Assert.True(store.WasDamaged);
        Assert.Null(store.RecoveredFrom);
        Assert.False(store.LoadedExistingFile);
        Assert.Equal("{", File.ReadAllText(Main + ".damaged"));
    }

    [Fact]
    public async Task Damaged_while_the_copy_is_in_use_asks_instead_of_starting_fresh()
    {
        await SavedAsync();
        File.WriteAllText(Main, "{");
        using (Hold(LastGood)) Assert.False(Load(new SettingsStore(_folder), Choice.Close));
        var store = new SettingsStore(_folder);
        Assert.True(Load(store));
        Assert.True(Own(store));
    }

    [Fact]
    public async Task Try_again_reads_the_users_settings_once_the_file_is_free()
    {
        await SavedAsync();
        var store = new SettingsStore(_folder);
        var held = Hold(Main);
        var asked = new List<bool>();
        Assert.True(SettingsProblem.Load(store, (_, again) =>
        {
            asked.Add(again);
            if (again) held.Dispose();
            return Choice.TryAgain;
        }, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50)));
        Assert.Equal([false, true], asked);
        Assert.True(Own(store) && !store.Temporary);
    }

    [Fact]
    public async Task Closing_the_message_changes_nothing()
    {
        var saved = await SavedAsync();
        using (Hold(Main)) Assert.False(Load(new SettingsStore(_folder), Choice.TryAgain, Choice.Close));
        Assert.Equal(saved, File.ReadAllText(Main));
    }

    [Fact]
    public async Task Started_without_settings_nothing_reaches_the_users_settings()
    {
        var saved = await SavedAsync();
        var files = Directory.GetFiles(_folder).Order().ToList();
        var store = new SettingsStore(_folder);
        using (Hold(Main)) Assert.True(Load(store, Choice.WithoutSettings));
        Assert.True(store.Temporary);
        Assert.False(Own(store));

        // The file is free again: everything that saves.
        store.Pin("other.app");
        store.Unpin("other.app");
        store.SetHidden("other.app", true);
        store.ReplacePinsWith([]);
        store.Current.GlassOpacity = 5;
        store.Save();
        Assert.False(store.EnsureStarterPins(new AppCatalog())); // true would offer to copy Windows' pins
        var backup = Path.Combine(_folder, "other.portabackup");
        Assert.Throws<IOException>(() => store.ExportTo(backup));
        Assert.Throws<InvalidDataException>(() => store.ImportFrom(backup));
        await store.LastGoodKept;

        Assert.Equal(saved, File.ReadAllText(Main));
        Assert.Equal(saved, File.ReadAllText(LastGood));
        Assert.Equal(files, Directory.GetFiles(_folder).Order());

        var next = new SettingsStore(_folder);
        next.Load();
        Assert.True(Own(next) && !next.Temporary);
    }

    [Fact]
    public void Without_settings_Porta_also_leaves_what_it_set_in_Windows_and_the_saved_pins_alone()
    {
        var app = Source("App.xaml.cs");
        foreach (var method in new[] { "void ApplyStartAtSignIn()", "SyncSignInTaskAsync(bool askedByUser)", "void ApplyExplorerContextMenuSetting()", "Task BackUpSettingsAsync()", "Task RestoreSettingsAsync()" })
        {
            int at = app.IndexOf(method, StringComparison.Ordinal);
            Assert.True(at > 0, method);
            Assert.Matches(@"Settings\.Temporary|NotWithoutSettings\(\)", app.Substring(at, method.Length + 110));
        }
        Assert.Contains("|| App.Settings.Temporary) return;", Source("MenuWindow.SavedPins.cs"));
        Assert.Contains("if (App.Settings.Temporary) return;", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void The_message_says_why_in_plain_words()
    {
        Assert.Contains("Another program is using", Why(new IOException("", unchecked((int)0x80070020))));
        Assert.Contains("doesn't let Porta", Why(new UnauthorizedAccessException()));
        Assert.Contains("problem with the disk", Why(new IOException("", unchecked((int)0x80070017))));
        Assert.Contains("Microsoft.Windows.Common-Controls", Source("app.manifest")); // or Windows can't show it
    }

    [Fact]
    public void The_menu_says_what_happened()
    {
        Assert.Null(MenuWindow.SettingsNotice(false, false, null));
        Assert.Contains("aren't saved", MenuWindow.SettingsNotice(true, false, null)!.Value.Message);
        Assert.Contains("copy from", MenuWindow.SettingsNotice(false, true, new DateTime(2027, 1, 1))!.Value.Message);
        Assert.Contains("standard settings", MenuWindow.SettingsNotice(false, true, null)!.Value.Message);
    }

    [Fact]
    public void Tests_stay_out_of_the_real_Porta_folder()
    {
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta");
        Assert.NotEqual(real, PortaFolder.Path);
        Assert.StartsWith(PortaFolder.Path, Log.FilePath);
        foreach (var file in Directory.GetFiles(SourceFolder(), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !f.EndsWith("PortaFolder.cs")))
            Assert.DoesNotMatch(@"LocalApplicationData\),\s*""Porta""", File.ReadAllText(file));
    }

    private static FileStream Hold(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.None);

    private static string SourceFolder([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta"));
    private static string Source(string file) => File.ReadAllText(Path.Combine(SourceFolder(), file));
}
