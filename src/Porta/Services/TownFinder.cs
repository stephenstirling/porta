using System.IO.Compression;
using System.Globalization;

namespace Porta.Services;

/// <summary>A town from the built-in list.</summary>
public sealed record Town(double Latitude, double Longitude, string Country, string Name);

/// <summary>
/// Names the place for coordinates from Windows' location service: the nearest town in Assets\towns.tsv.gz (towns over
/// 5,000 people, from GeoNames, CC BY 4.0). Worked out on the PC, so the coordinates go nowhere else for this.
/// </summary>
public static class TownFinder
{
    private static readonly Lazy<IReadOnlyList<Town>> Towns = new(Load);

    /// <summary>The nearest town, or null if the list is empty or unreadable.</summary>
    public static Town? Nearest(double latitude, double longitude) => Nearest(Towns.Value, latitude, longitude);

    public static Town? Nearest(IReadOnlyList<Town> towns, double latitude, double longitude)
    {
        Town? best = null;
        double bestDistance = double.MaxValue;
        foreach (var town in towns)
        {
            var d = DistanceKm(latitude, longitude, town.Latitude, town.Longitude);
            if (d < bestDistance) (best, bestDistance) = (town, d);
        }
        return best;
    }

    /// <summary>Great-circle distance in kilometres.</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371;
        double rad(double degrees) => degrees * Math.PI / 180;
        var dLat = rad(lat2 - lat1);
        var dLon = rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(rad(lat1)) * Math.Cos(rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Reads lines of "latitude, longitude, country, name" (tab-separated); '#' lines and bad lines are skipped.</summary>
    public static List<Town> Parse(TextReader reader)
    {
        var towns = new List<Town>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            if (f.Length != 4 || f[3].Length == 0) continue;
            if (!double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) continue;
            towns.Add(new Town(lat, lon, f[2], f[3]));
        }
        return towns;
    }

    private static IReadOnlyList<Town> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "towns.tsv.gz");
        try
        {
            using var file = File.OpenRead(path);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            return Parse(reader);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Write("weather: couldn't read the town list: " + ex.Message);
            return [];
        }
    }
}
