using Xunit;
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
    public void A_damaged_file_hides_nothing()
    {
        File.WriteAllText(FilePath, "{ not json");
        Assert.False(new RecentHidden(FilePath).Hides(@"C:\Sample\Notes.txt", Noon));
    }
}
