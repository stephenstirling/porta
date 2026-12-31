using Xunit;
using Porta.Models;
using Porta.Services;

namespace Porta.Tests;

public class RecentHiddenTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _folder = Directory.CreateTempSubdirectory("porta-hidden").FullName;
    private string FilePath => Path.Combine(_folder, "recent-hidden.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void A_removed_item_stays_hidden_after_a_restart_until_it_is_opened_again()
    {
        new RecentHidden(FilePath).Remove(@"C:\Sample\Notes.txt", Noon);
        var later = new RecentHidden(FilePath);
        Assert.True(later.Hides(@"c:\sample\notes.TXT", Noon.AddHours(-1)));
        Assert.False(later.Hides(@"C:\Sample\Notes.txt", Noon.AddSeconds(1)));
        Assert.False(later.Hides(@"C:\Sample\Other.txt", Noon.AddHours(-1)));
    }

    [Fact]
    public void Clearing_hides_everything_so_far_and_keeps_no_names()
    {
        var hidden = new RecentHidden(FilePath);
        hidden.Remove(@"C:\Sample\Notes.txt", Noon);
        hidden.Clear(Noon.AddMinutes(1));
        Assert.True(hidden.Hides(@"C:\Sample\Other.txt", Noon));
        Assert.False(hidden.Hides(@"C:\Sample\Other.txt", Noon.AddMinutes(2)));
        Assert.DoesNotContain("Notes", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Hide_this_folder_means_the_folder_a_file_is_in_or_the_folder_itself_and_never_a_drive()
    {
        static RecentItem Item(string path, bool folder) => new() { Name = "Sample", LinkPath = "", TargetPath = path, When = "", IsFolder = folder };
        Assert.Equal(@"C:\Sample\Photos", Item(@"C:\Sample\Photos\a.jpg", false).FolderToHide);
        Assert.Equal(@"C:\Sample\Photos", Item(@"C:\Sample\Photos", true).FolderToHide);
        Assert.Null(Item(@"D:\a.jpg", false).FolderToHide);
        Assert.Null(Item(@"D:\", true).FolderToHide);
        Assert.True(RecentItems.IsExcluded(@"c:\sample\photos\2026\b.jpg", [@"C:\Sample\Photos"]));
        Assert.False(RecentItems.IsExcluded(@"C:\Sample\Photos 2\b.jpg", [@"C:\Sample\Photos"]));
    }

    [Fact]
    public void The_tooltip_gives_the_folder_and_the_whole_date()
    {
        var item = new RecentItem { Name = "a.jpg", LinkPath = "", TargetPath = @"C:\Sample\Photos\a.jpg", When = "", OpenedAt = new(2026, 1, 5, 12, 20, 0) };
        Assert.Equal(@"C:\Sample\Photos", item.Folder);
        Assert.StartsWith("Opened January 5, 2026 at 12:20", item.Opened);
    }

    [Fact]
    public void A_damaged_file_hides_nothing()
    {
        File.WriteAllText(FilePath, "{ not json");
        Assert.False(new RecentHidden(FilePath).Hides(@"C:\Sample\Notes.txt", Noon));
    }
}
