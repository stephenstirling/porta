using Porta.Services;
using Xunit;

namespace Porta.Tests;

public sealed class ExplorerContextMenuTests
{
    [Theory]
    [InlineData(@"C:\Users\Stephen\Documents\Budget 2026.xlsx", "Budget 2026.xlsx")]
    [InlineData(@"D:\Projects\Café\", "Café")]
    [InlineData(@"C:\Users\Stephen\file & notes (final).txt", "file & notes (final).txt")]
    public void QueryFromPath_uses_the_selected_item_name(string path, string expected)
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
