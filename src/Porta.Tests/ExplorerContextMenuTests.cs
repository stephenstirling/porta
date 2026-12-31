using Porta.Services;
using Xunit;

namespace Porta.Tests;

public sealed class ExplorerContextMenuTests
{
    [Theory]
    [InlineData(@"C:\Users\Sample\Documents\Budget 2026.xlsx", @"C:\Users\Sample\Documents\Budget 2026.xlsx")]
    [InlineData(@"D:\Projects\Café\", @"D:\Projects\Café")]
    [InlineData("\"C:\\\"", @"C:\")]
    public void QueryFromPath_gives_the_whole_path_which_stays_on_the_PC(string path, string expected)
    {
        Assert.Equal(expected, ExplorerContextMenuRegistration.QueryFromPath(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void QueryFromPath_rejects_empty_paths(string? path)
    {
        Assert.Null(ExplorerContextMenuRegistration.QueryFromPath(path));
    }
}
