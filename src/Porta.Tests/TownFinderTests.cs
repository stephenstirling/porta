using System.IO.Compression;
using System.Runtime.CompilerServices;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Naming the place for the weather row from the built-in town list, on the PC.</summary>
public sealed class TownFinderTests
{
    private static readonly List<Town> Made = TownFinder.Parse(new StringReader(
        "# comment\n" +
        "10.000\t10.000\tAA\tNorthtown\n" +
        "10.500\t10.000\tAA\tSouthville\n" +
        "bad line\n" +
        "-33.900\t151.200\tBB\tHarbourside\n"));

    [Fact]
    public void Picks_the_nearest_town()
    {
        Assert.Equal(3, Made.Count);
        Assert.Equal("Northtown", TownFinder.Nearest(Made, 10.1, 10.0)!.Name);
        Assert.Equal("Southville", TownFinder.Nearest(Made, 10.4, 10.1)!.Name);
        Assert.Equal("Harbourside", TownFinder.Nearest(Made, -34, 151)!.Name);
        Assert.Null(TownFinder.Nearest([], 0, 0));
    }

    [Fact]
    public void Distances_are_in_kilometres()
    {
        Assert.Equal(111.2, TownFinder.DistanceKm(0, 0, 1, 0), 1); // one degree of latitude
        Assert.Equal(0, TownFinder.DistanceKm(5, 5, 5, 5), 6);
    }

    [Fact]
    public void The_shipped_list_is_readable_and_credited()
    {
        var path = Path.Combine(Root(), "src", "Porta", "Assets", "towns.tsv.gz");
        using var reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        var first = reader.ReadLine()!;
        Assert.Contains("GeoNames", first);
        Assert.Contains("CC BY 4.0", first);
        Assert.True(TownFinder.Parse(reader).Count > 50_000);
        Assert.Contains("<Content Include=\"Assets\\**\" CopyToOutputDirectory=\"PreserveNewest\" />",
            File.ReadAllText(Path.Combine(Root(), "src", "Porta", "Porta.csproj")));
    }

    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
