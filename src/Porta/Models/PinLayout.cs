namespace Porta.Models;

/// <summary>
/// How a profile's pins are arranged, kept apart from the screen so it can be tested. Pins are one flat list, as
/// settings.json has always stored them: apps, folders (a name and the apps in them) and group headings. A heading
/// starts a named group that runs to the next heading; pins before the first heading are ungrouped. So a settings file
/// from before groups and folders existed loads with every pin ungrouped, and removing a heading leaves its apps in
/// the group above.
/// </summary>
public static class PinLayout
{
    public const string App = "App", Folder = "Folder", Group = "Group";
    public const string DefaultFolderName = "Folder", DefaultGroupName = "Group";

    /// <summary>A group: its heading (null for the ungrouped pins at the top) and its apps and folders in order.</summary>
    public sealed record Section(PinItem? Header, List<PinItem> Items);

    public static List<Section> Sections(List<PinItem> pins)
    {
        var sections = new List<Section> { new(null, []) };
        foreach (var pin in pins)
        {
            if (pin.Kind == Group) sections.Add(new Section(pin, []));
            else sections[^1].Items.Add(pin);
        }
        return sections;
    }

    /// <summary>The folder an app is in, or null when it's pinned on its own.</summary>
    public static PinItem? FolderOf(List<PinItem> pins, PinItem app) =>
        pins.FirstOrDefault(p => p.Kind == Folder && p.Children?.Contains(app) == true);

    public static IEnumerable<PinItem> Folders(List<PinItem> pins) => pins.Where(p => p.Kind == Folder);

    /// <summary>The pinned app with this id, on its own or in a folder.</summary>
    public static PinItem? FindApp(List<PinItem> pins, string appId) =>
        pins.SelectMany(p => p.Kind == Folder ? p.Children ?? [] : [p])
            .FirstOrDefault(p => p.Kind == App && string.Equals(p.AppId, appId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Drops one app onto another: both go into a new folder, called "Folder", where the app that was dropped on was.
    /// Null when that's not possible (the same app, or either one isn't an app on its own in the grid).
    /// </summary>
    public static PinItem? MakeFolder(List<PinItem> pins, PinItem dragged, PinItem target)
    {
        if (dragged == target || dragged.Kind != App || target.Kind != App || !pins.Contains(target)) return null;
        Detach(pins, dragged);
        var folder = new PinItem { Kind = Folder, Name = DefaultFolderName, Children = [target, dragged] };
        pins[pins.IndexOf(target)] = folder;
        return folder;
    }

    /// <summary>"New folder" on one app: a folder holding just that app, in its place, ready to be named and filled.</summary>
    public static PinItem? NewFolder(List<PinItem> pins, PinItem app)
    {
        if (app.Kind != App) return null;
        var source = FolderOf(pins, app);
        var index = pins.IndexOf(source ?? app);
        if (index < 0) return null;
        var replacement = Detach(pins, app);
        var folder = new PinItem { Kind = Folder, Name = DefaultFolderName, Children = [app] };
        if (source is null) pins.Insert(index, folder); // in the app's own place
        else
        {
            // just after the folder it came from (which may have turned back into its last app)
            var at = pins.IndexOf(source);
            if (at < 0 && replacement is not null) at = pins.IndexOf(replacement);
            pins.Insert(at < 0 ? Math.Min(index, pins.Count) : at + 1, folder);
        }
        return folder;
    }

    /// <summary>Puts an app into a folder, at the end, from wherever it was.</summary>
    public static void AddToFolder(List<PinItem> pins, PinItem app, PinItem folder)
    {
        if (app.Kind != App || folder.Kind != Folder || folder.Children?.Contains(app) == true) return;
        Detach(pins, app);
        if (pins.Contains(folder)) (folder.Children ??= []).Add(app);
        else pins.Add(app); // never lose an app, even if the folder has gone
    }

    /// <summary>Takes an app out of its folder and puts it just after the folder. A folder left with one app becomes that app.</summary>
    public static void RemoveFromFolder(List<PinItem> pins, PinItem app)
    {
        var folder = FolderOf(pins, app);
        if (folder is null) return;
        var index = pins.IndexOf(folder);
        Detach(pins, app);
        pins.Insert(Math.Min(index + 1, pins.Count), app);
    }

    /// <summary>Ungroup: the folder's apps take its place, in order.</summary>
    public static void Ungroup(List<PinItem> pins, PinItem folder)
    {
        var index = pins.IndexOf(folder);
        if (folder.Kind != Folder || index < 0) return;
        pins.RemoveAt(index);
        pins.InsertRange(index, folder.Children ?? []);
    }

    /// <summary>Moves an app or folder (from the grid or out of a folder) to just before or after another pin.</summary>
    public static void Move(List<PinItem> pins, PinItem item, PinItem anchor, bool after)
    {
        if (item == anchor || item.Kind == Group) return;
        var replacement = Detach(pins, item);
        if (!pins.Contains(anchor)) anchor = replacement ?? anchor; // the anchor was the folder that just became an app
        var index = pins.IndexOf(anchor);
        if (index < 0) { pins.Add(item); return; }
        pins.Insert(after ? index + 1 : index, item);
    }

    /// <summary>Moves an app or folder to the end of a group (null: the ungrouped pins at the top).</summary>
    public static void MoveToSectionEnd(List<PinItem> pins, PinItem item, PinItem? group)
    {
        if (item.Kind == Group) return;
        Detach(pins, item);
        var start = group is null ? 0 : pins.IndexOf(group) + 1;
        if (group is not null && start == 0) { pins.Add(item); return; }
        var next = pins.FindIndex(start, p => p.Kind == Group);
        pins.Insert(next < 0 ? pins.Count : next, item);
    }

    /// <summary>Saves the order of a folder's apps after they're dragged around inside it. Apps not shown keep their place at the end.</summary>
    public static void SetFolderOrder(PinItem folder, IEnumerable<PinItem> shown)
    {
        var ordered = shown.Where(p => folder.Children?.Contains(p) == true).ToList();
        ordered.AddRange((folder.Children ?? []).Where(p => !ordered.Contains(p)));
        folder.Children = ordered;
    }

    /// <summary>A new empty group at the end of the pinned area.</summary>
    public static PinItem AddGroup(List<PinItem> pins, string? name = null)
    {
        var group = new PinItem { Kind = Group, Name = string.IsNullOrWhiteSpace(name) ? DefaultGroupName : name.Trim() };
        pins.Add(group);
        return group;
    }

    /// <summary>Removes a group's heading; its apps and folders stay, now part of the group above.</summary>
    public static void RemoveGroup(List<PinItem> pins, PinItem group)
    {
        if (group.Kind == Group) pins.Remove(group);
    }

    /// <summary>Renames a folder or group. A blank name keeps the old one. True when the name changed.</summary>
    public static bool Rename(PinItem folderOrGroup, string? name)
    {
        if (folderOrGroup.Kind == App || string.IsNullOrWhiteSpace(name)) return false;
        name = name.Trim();
        if (name == folderOrGroup.Name) return false;
        folderOrGroup.Name = name;
        return true;
    }

    /// <summary>Unpins an app wherever it is. A folder left with one app becomes that app.</summary>
    public static void RemoveApp(List<PinItem> pins, string appId)
    {
        while (FindApp(pins, appId) is { } app) Detach(pins, app);
    }

    /// <summary>
    /// Tidies pins read from a file: drops apps without an id, repeats of an app pinned twice, empty folders and
    /// anything inside a folder that isn't an app (folders and groups don't nest), and names blank folders and
    /// groups. An older file with only apps comes through unchanged.
    /// </summary>
    public static void Normalize(List<PinItem> pins)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool Keep(PinItem? p) => p is { Kind: App, AppId: not null } && seen.Add(p.AppId);

        var tidy = new List<PinItem>();
        foreach (var pin in pins)
        {
            if (pin is null) continue;
            switch (pin.Kind)
            {
                case Folder:
                    pin.Children = Flatten(pin.Children).Where(Keep).ToList();
                    if (pin.Children.Count == 0) continue;
                    if (string.IsNullOrWhiteSpace(pin.Name)) pin.Name = DefaultFolderName;
                    tidy.Add(pin);
                    break;
                case Group:
                    if (string.IsNullOrWhiteSpace(pin.Name)) pin.Name = DefaultGroupName;
                    pin.Children = null;
                    tidy.Add(pin);
                    break;
                default:
                    if (Keep(pin)) tidy.Add(pin);
                    break;
            }
        }
        pins.Clear();
        pins.AddRange(tidy);

        static IEnumerable<PinItem> Flatten(List<PinItem>? items) =>
            (items ?? []).Where(p => p is not null).SelectMany(p => p.Kind == Folder ? Flatten(p.Children) : [p]);
    }

    /// <summary>
    /// Takes a pin out of wherever it is. An app taken from a folder that then holds one app turns that folder back
    /// into the app (returned, so a drop beside the folder can find its new place); an emptied folder goes.
    /// </summary>
    private static PinItem? Detach(List<PinItem> pins, PinItem item)
    {
        if (pins.Remove(item)) return null;
        var folder = FolderOf(pins, item);
        if (folder is null) return null;
        folder.Children!.Remove(item);
        var index = pins.IndexOf(folder);
        switch (folder.Children.Count)
        {
            case 0:
                pins.RemoveAt(index);
                return null;
            case 1:
                pins[index] = folder.Children[0];
                return folder.Children[0];
            default:
                return null;
        }
    }
}
