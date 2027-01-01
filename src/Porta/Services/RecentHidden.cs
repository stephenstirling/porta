using System.Text.Json;

namespace Porta.Services;

/// <summary>
/// What was removed or cleared from Recent in Porta. It only hides: files and Windows' own recent list are never touched.
/// An item returns once it is opened again, which gives its Windows shortcut a newer time. Kept in recent-hidden.json on
/// this PC, apart from the settings and so not in their backups. File names are never logged.
/// </summary>
public sealed class RecentHidden(string filePath)
{
    public sealed class Record
    {
        public DateTime ClearedUtc { get; set; }
        public Dictionary<string, DateTime> Items { get; set; } = [];
    }

    public static RecentHidden Current { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta", "recent-hidden.json"));

    private readonly object _gate = new();
    private Record? _record;

    /// <summary>True until the item is opened again after it was removed or the list was cleared.</summary>
    public bool Hides(string path, DateTime openedUtc)
    {
        lock (_gate)
        {
            path = path.TrimEnd('\\');
            var record = Read();
            return openedUtc <= record.ClearedUtc || (record.Items.TryGetValue(path, out var at) && openedUtc <= at);
        }
    }

    /// <summary>Everything opened up to then is hidden.</summary>
    public DateTime ClearedUtc { get { lock (_gate) return Read().ClearedUtc; } }

    public void Remove(string path, DateTime nowUtc) => Change(r => r.Items[path.TrimEnd('\\')] = nowUtc);

    /// <summary>Several at once, saved once.</summary>
    public void Remove(IEnumerable<string> paths, DateTime nowUtc) => Change(r => { foreach (var path in paths) r.Items[path.TrimEnd('\\')] = nowUtc; });

    /// <summary>Hides everything opened until now. Only the time is kept, so the list of single items is emptied.</summary>
    public void Clear(DateTime nowUtc) => Change(r => { r.ClearedUtc = nowUtc; r.Items.Clear(); });

    private void Change(Action<Record> change)
    {
        lock (_gate)
        {
            var record = Read();
            change(record);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
                File.WriteAllText(filePath + ".tmp", JsonSerializer.Serialize(record));
                File.Move(filePath + ".tmp", filePath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Write($"couldn't save what is hidden from Recent: error 0x{ex.HResult:X8}");
            }
        }
    }

    private Record Read()
    {
        if (_record is not null) return _record;
        try
        {
            if (File.Exists(filePath)) _record = JsonSerializer.Deserialize<Record>(File.ReadAllText(filePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"couldn't read what is hidden from Recent: error 0x{ex.HResult:X8}");
        }
        _record ??= new();
        _record.Items = new(_record.Items ?? [], StringComparer.OrdinalIgnoreCase);
        return _record;
    }
}
