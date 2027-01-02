using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _folder;

    public SettingsStore() : this(PortaFolder.Path) { }

    /// <summary>For tests: settings in another folder.</summary>
    public SettingsStore(string folder) => _folder = folder;

    private string FilePath => Path.Combine(_folder, "settings.json");

    /// <summary>The last settings that were good, for when settings.json is damaged.</summary>
    private string LastGoodPath => Path.Combine(_folder, "settings.last-good.json");

    public PortaSettings Current { get; private set; } = new();

    /// <summary>Settings came from a file saved earlier, so this isn't a brand-new copy of Porta.</summary>
    public bool LoadedExistingFile { get; private set; }

    /// <summary>"Start without my settings this time": Porta runs on its standard settings and saves none, so the user's own stay as they are.</summary>
    public bool Temporary { get; private set; }

    /// <summary>settings.json was damaged, and the copy from this time took its place. Null when there was no good copy.</summary>
    public DateTime? RecoveredFrom { get; private set; }
    public bool WasDamaged { get; private set; }

    /// <summary>
    /// Reads the saved settings. Damaged ones are replaced by the last good copy. Throws <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/> when a file is there but can't be read: running with the standard settings
    /// would save those over the user's own, so that is for the user to say (<see cref="SettingsProblem"/>).
    /// </summary>
    /// <param name="patience">How long another program may hold the file.</param>
    public void Load(TimeSpan patience)
    {
        if (ReadPatiently(FilePath, patience) is not { } text) Migrate(Current); // none yet: a new copy of Porta
        else if (Parse(text) is { } saved)
        {
            Current = saved;
            LoadedExistingFile = true;
            KeepLastGood(text);
        }
        else UseLastGood(patience);

        if (Current.Profiles.Count == 0) Current.Profiles.Add(new Profile { Name = "Personal" });
        if (ApplyForumImport(Current, _folder)) Save();
    }

    public void Load() => Load(TimeSpan.FromSeconds(5));

    /// <summary>After <see cref="Load()"/> couldn't read the file.</summary>
    public void StartWithoutSettings()
    {
        Temporary = true;
        LoadedExistingFile = false;
        Current = new();
    }

    private void UseLastGood(TimeSpan patience)
    {
        var good = ReadPatiently(LastGoodPath, patience) is { } copy ? Parse(copy) : null;
        WasDamaged = true;
        try { File.Copy(FilePath, FilePath + ".damaged", overwrite: true); } // for inspection
        catch (Exception ex) when (good is not null && ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("couldn't keep the damaged settings.json: " + ex.Message);
        }
        if (good is null)
        {
            Log.Write("settings.json is damaged and there is no good copy: starting with the standard settings");
            Current = new();
            Migrate(Current);
            return;
        }
        RecoveredFrom = File.GetLastWriteTime(LastGoodPath);
        Log.Write($"settings.json is damaged: using the last good copy, from {RecoveredFrom:yyyy-MM-dd HH:mm}");
        Current = good;
        LoadedExistingFile = true;
        try { Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("couldn't put the good copy back as settings.json: " + ex.Message); // the next change, or start, does
        }
    }

    /// <summary>Settings ready for use, or null when the text is damaged, such as cut short or all zeros after a power cut.</summary>
    private static PortaSettings? Parse(string text)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<PortaSettings>(text, Json);
            if (settings?.Profiles is null || settings.HiddenApps is null) return null;
            Migrate(settings);
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or NullReferenceException) { return null; }
    }

    private static readonly object LastGoodGate = new();

    /// <summary>The copy being written; for tests.</summary>
    public Task LastGoodKept { get; private set; } = Task.CompletedTask;

    /// <summary>In the background, and all the way to the disk, so a power cut can't damage both files. A copy missed because Porta closed is made at the next start.</summary>
    private void KeepLastGood(string text) => LastGoodKept = LastGoodKept.ContinueWith(_ =>
    {
        try
        {
            lock (LastGoodGate)
            {
                if (File.Exists(LastGoodPath) && File.ReadAllText(LastGoodPath) == text) return;
                using (var file = new FileStream(LastGoodPath + ".tmp", FileMode.Create))
                {
                    file.Write(System.Text.Encoding.UTF8.GetBytes(text));
                    file.Flush(flushToDisk: true);
                }
                File.Move(LastGoodPath + ".tmp", LastGoodPath, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("couldn't keep a copy of the settings: " + ex.Message);
        }
    }, TaskScheduler.Default);

    /// <summary>The settings as saved, without changing anything on disk: the defaults when there are none yet, null when they can't be read.</summary>
    public static PortaSettings? Peek()
    {
        try
        {
            var path = new SettingsStore().FilePath;
            return File.Exists(path) ? JsonSerializer.Deserialize<PortaSettings>(File.ReadAllText(path), Json) : new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The forum search settings handed to Porta once, in forum-import.json beside settings.json.</summary>
    public sealed record ForumImport(bool SearchForum, string ForumAddress, string ForumName);

    /// <summary>
    /// Takes forum search's address, name and switch from a one-time forum-import.json in Porta's settings folder, then
    /// deletes the file. It only fills in a forum when none is set, so it never replaces one chosen in Porta. The file
    /// lets forum search carry on for someone who used it before it had settings, without any forum named in Porta.
    /// </summary>
    public static bool ApplyForumImport(PortaSettings settings, string folder)
    {
        var path = Path.Combine(folder, "forum-import.json");
        if (!File.Exists(path)) return false;
        var applied = false;
        try
        {
            var import = JsonSerializer.Deserialize<ForumImport>(File.ReadAllText(path), Json);
            if (import is not null && settings.ForumAddress.Trim().Length == 0 && ForumSite.From(import.ForumAddress, import.ForumName) is not null)
            {
                settings.ForumAddress = import.ForumAddress.Trim();
                settings.ForumName = (import.ForumName ?? "").Trim();
                settings.SearchForum = import.SearchForum;
                applied = true;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return applied;
    }

    /// <summary>
    /// Brings settings written by an older Porta up to date. Version 1 -> 2 (the new menu look): Recent was always
    /// shown with no way to change it, so it is switched off to match the new default, and the old default glass
    /// strength (30) moves to the new default; a strength the user picked themselves is kept.
    /// Version 2 -> 3: glass opacity now really sets how much the tint covers the wallpaper (before, strength did),
    /// so the saved opacity is replaced by the one that keeps the glass looking as it did.
    /// Version 3 -> 4: the opacity range became more see-through (top about 62% instead of 90%); the saved opacity moves
    /// to the same place on the new range, and the old default (25) moves to that version's default (20).
    /// Version 4 -> 5: Glass strength was removed; the opacity that gives the same coverage on its own replaces it.
    /// </summary>
    public static void Migrate(PortaSettings settings)
    {
        int strength = settings.GlassStrength ?? 42; // 42: the default strength before version 5
        if (settings.Version < 2)
        {
            settings.ShowRecent = false;
            if (strength == 30) strength = 42;
        }
        if (settings.Version < 3) settings.GlassOpacity = GlassLook.OpacityMatchingOldLook(strength);
        if (settings.Version < 4)
            settings.GlassOpacity = settings.GlassOpacity == 25 ? 20 : GlassLook.OpacityOnNewRange(settings.GlassOpacity);
        if (settings.Version < 5) settings.GlassOpacity = GlassLook.FoldStrength(settings.GlassOpacity, strength);
        if (settings.Version < 6) settings.ShowWeather = true; // weather came on by default in version 6
        settings.GlassStrength = null;
        settings.Version = Math.Max(settings.Version, 6);
        // Folders and groups: older files have only apps, which load ungrouped and unchanged.
        foreach (var profile in settings.Profiles ?? []) PinLayout.Normalize(profile.Pins ??= []);
    }

    /// <summary>Another program, such as a virus scanner or a backup, can hold the file for a moment. Null when there is no file.</summary>
    private static string? ReadPatiently(string path, TimeSpan patience)
    {
        var start = Environment.TickCount64;
        while (true)
        {
            try { return File.ReadAllText(path); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (Environment.TickCount64 - start >= patience.TotalMilliseconds)
                {
                    Log.Write($"{Path.GetFileName(path)} can't be read: {ex.Message}");
                    throw;
                }
                Thread.Sleep(100);
            }
        }
    }

    public void Save()
    {
        if (Temporary) return;
        Directory.CreateDirectory(_folder);
        var temp = FilePath + ".tmp";
        var text = JsonSerializer.Serialize(Current, Json);
        File.WriteAllText(temp, text);
        File.Move(temp, FilePath, overwrite: true); // atomic replace, so a crash never leaves half a file
        KeepLastGood(text);
    }

    // ---------- Hidden apps ----------

    public bool IsHidden(string appId) =>
        Current.HiddenApps.Contains(appId, StringComparer.OrdinalIgnoreCase);

    public void SetHidden(string appId, bool hidden)
    {
        Current.HiddenApps.RemoveAll(id => string.Equals(id, appId, StringComparison.OrdinalIgnoreCase));
        if (hidden) Current.HiddenApps.Add(appId);
        Save();
    }

    // ---------- Backup and restore ----------

    /// <summary>Writes every Porta setting (pins, folders, profiles, hidden apps, preferences) to a file.</summary>
    public void ExportTo(string path)
    {
        if (Temporary) throw new IOException(NotNow);
        File.WriteAllText(path, JsonSerializer.Serialize(new Backup("Porta", 1, DateTimeOffset.Now, Current), Json));
    }

    public const string NotNow = "Porta is running without your settings. Exit Porta and open it again first.";

    /// <summary>
    /// Replaces the current settings with a backup. The current settings are kept first as
    /// settings.before-restore.json, so a wrong restore can be undone by hand.
    /// Throws <see cref="InvalidDataException"/> if the file isn't a Porta backup.
    /// </summary>
    public void ImportFrom(string path)
    {
        if (Temporary) throw new InvalidDataException(NotNow);
        Backup? backup;
        try
        {
            backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(path), Json);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("That file isn't a Porta settings backup.");
        }
        if (backup is null || backup.App != "Porta" || backup.Settings is null)
            throw new InvalidDataException("That file isn't a Porta settings backup.");
        if (backup.Settings.Version > new PortaSettings().Version)
            throw new InvalidDataException("That backup is from a newer Porta. Update Porta, then restore it.");
        Migrate(backup.Settings);

        Directory.CreateDirectory(_folder);
        if (File.Exists(FilePath)) File.Copy(FilePath, Path.Combine(_folder, "settings.before-restore.json"), overwrite: true);

        Current = backup.Settings;
        if (Current.Profiles.Count == 0) Current.Profiles.Add(new Profile { Name = "Personal" });
        Current.FirstRunDone = true; // don't re-add starter pins on top of a restore
        Save();
        Restored?.Invoke();
    }

    /// <summary>Raised after a restore so the menu can rebuild.</summary>
    public event Action? Restored;

    private sealed record Backup(string App, int BackupVersion, DateTimeOffset Created, PortaSettings Settings);

    public Profile ActiveProfile =>
        Current.Profiles.FirstOrDefault(p => p.Name == Current.ActiveProfile) ?? Current.Profiles[0];

    /// <summary>Pinned on its own or inside a folder.</summary>
    public bool IsPinned(string appId) => PinLayout.FindApp(ActiveProfile.Pins, appId) is not null;

    public void Pin(string appId)
    {
        if (IsPinned(appId)) return;
        ActiveProfile.Pins.Add(new PinItem { Kind = "App", AppId = appId });
        Save();
    }

    /// <summary>Unpins an app wherever it is; a folder left with one app becomes that app.</summary>
    public void Unpin(string appId)
    {
        PinLayout.RemoveApp(ActiveProfile.Pins, appId);
        Save();
    }

    /// <summary>
    /// On first run, pin a sensible starter set from whatever is installed. True only then, and only with no saved
    /// pins yet: the one time Porta offers to copy Windows' own pins instead.
    /// </summary>
    public bool EnsureStarterPins(AppCatalog catalog)
    {
        if (Current.FirstRunDone) return false;
        bool noPinsYet = ActiveProfile.Pins.Count == 0;

        string[] wanted =
        [
            "File Explorer", "Microsoft Edge", "Google Chrome", "Firefox", "Outlook", "Mail", "Calendar",
            "Photos", "Settings", "Notepad", "Terminal", "Calculator", "Paint", "Snipping Tool", "Media Player", "Camera",
        ];

        foreach (var name in wanted)
        {
            var app = catalog.Apps.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (app is not null && !IsPinned(app.Id))
                ActiveProfile.Pins.Add(new PinItem { Kind = "App", AppId = app.Id });
            if (ActiveProfile.Pins.Count >= 15) break;
        }

        Current.FirstRunDone = true;
        Save();
        return noPinsYet && !Temporary;
    }

    /// <summary>Windows' pins, in Windows' order, in place of the starter set.</summary>
    public void ReplacePinsWith(IEnumerable<AppEntry> apps)
    {
        ActiveProfile.Pins.Clear();
        foreach (var app in apps)
            if (!IsPinned(app.Id)) ActiveProfile.Pins.Add(new PinItem { Kind = "App", AppId = app.Id });
        Save();
    }
}
