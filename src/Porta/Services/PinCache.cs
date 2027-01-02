using System.IO.Compression;
using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// The names and icons of the pinned and recent apps, in pins-cache.json next to settings.json, so they show as soon as
/// Porta starts. Windows can take a minute to list the installed apps. Only a copy: which apps are pinned, and in what
/// order, stays in settings.json. On this PC only.
/// </summary>
public sealed class PinCache(string file)
{
    /// <param name="Icon">The pixels as the screen takes them, compressed. Null when Windows had no icon.</param>
    private sealed record Saved(string Id, string Name, int Width, int Height, byte[]? Icon);

    public static PinCache Current { get; set; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta", "pins-cache.json"));

    /// <summary>The apps as last saved, with their icons. Empty when there is no cache or it can't be read. UI thread.</summary>
    public List<AppEntry> Read()
    {
        var apps = new List<AppEntry>();
        foreach (var (id, name, pixels) in ReadPixels())
        {
            var app = new AppEntry { Id = id, Name = name };
            if (pixels is not null) app.Icon = ShellIcons.ToBitmap(pixels);
            apps.Add(app);
        }
        return apps;
    }

    public List<(string Id, string Name, ShellIcons.Pixels? Icon)> ReadPixels()
    {
        try
        {
            if (!File.Exists(file)) return [];
            return (JsonSerializer.Deserialize<List<Saved>>(File.ReadAllBytes(file)) ?? [])
                .Where(s => !string.IsNullOrWhiteSpace(s?.Id) && !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => (s.Id, s.Name, Unpack(s))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write("pins-cache.json can't be read, it will be made again: " + ex.Message);
            return [];
        }
    }

    /// <summary>Replaces the file in one go, so a start meanwhile never finds half of it. Any thread but the UI's.</summary>
    public void Write(IEnumerable<(string Id, string Name, ShellIcons.Pixels? Icon)> apps)
    {
        try
        {
            var saved = apps.Select(a => new Saved(a.Id, a.Name, a.Icon?.Width ?? 0, a.Icon?.Height ?? 0, a.Icon is null ? null : Pack(a.Icon.Bgra))).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file + ".new", JsonSerializer.SerializeToUtf8Bytes(saved));
            File.Move(file + ".new", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("couldn't save pins-cache.json: " + ex.Message);
        }
    }

    private static byte[] Pack(byte[] pixels)
    {
        var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest)) deflate.Write(pixels);
        return packed.ToArray();
    }

    /// <summary>Null, so the app's letter shows, when the icon isn't exactly as large as it says.</summary>
    private static ShellIcons.Pixels? Unpack(Saved saved)
    {
        if (saved.Icon is null || saved.Width is < 1 or > 512 || saved.Height is < 1 or > 512) return null;
        try
        {
            var pixels = new byte[saved.Width * saved.Height * 4];
            using var deflate = new DeflateStream(new MemoryStream(saved.Icon), CompressionMode.Decompress);
            deflate.ReadExactly(pixels);
            return new(pixels, saved.Width, saved.Height);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return null; }
    }
}
