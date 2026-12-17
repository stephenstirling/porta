using System.Text.Json;
using Porta.Models;
using Porta.Services;
using Xunit;

namespace Porta.Tests;

/// <summary>Folders and named groups in Pinned: making, renaming, ungrouping, moving, saving and loading.</summary>
public sealed class PinLayoutTests
{
    private static PinItem A(string id) => new() { Kind = PinLayout.App, AppId = id };

    private static List<PinItem> Pins(params string[] ids) => ids.Select(A).ToList();

    /// <summary>The pins as text: apps by id, folders as Name[a,b], groups as #Name.</summary>
    private static string Show(List<PinItem> pins) => string.Join(" ", pins.Select(p => p.Kind switch
    {
        PinLayout.Folder => $"{p.Name}[{string.Join(",", p.Children!.Select(c => c.AppId))}]",
        PinLayout.Group => "#" + p.Name,
        _ => p.AppId,
    }));

    private static PinItem Id(List<PinItem> pins, string id) => PinLayout.FindApp(pins, id)!;

    [Fact]
    public void Dropping_one_app_on_another_makes_a_folder_where_the_target_was()
    {
        var pins = Pins("garden", "kettle", "lantern", "meadow");
        var folder = PinLayout.MakeFolder(pins, Id(pins, "meadow"), Id(pins, "kettle"))!;

        Assert.Equal("garden Folder[kettle,meadow] lantern", Show(pins));
        Assert.Equal(PinLayout.DefaultFolderName, folder.Name);
        Assert.Same(folder, PinLayout.FolderOf(pins, Id(pins, "meadow")));
        Assert.Null(PinLayout.MakeFolder(pins, Id(pins, "garden"), Id(pins, "garden")));  // onto itself
        Assert.Null(PinLayout.MakeFolder(pins, Id(pins, "garden"), folder));               // a folder isn't a target
    }

    [Fact]
    public void Apps_go_into_out_of_and_between_folders_and_a_folder_with_one_app_left_becomes_that_app()
    {
        var pins = Pins("garden", "kettle", "lantern", "meadow", "orchard");
        var first = PinLayout.MakeFolder(pins, Id(pins, "kettle"), Id(pins, "garden"))!;
        PinLayout.AddToFolder(pins, Id(pins, "lantern"), first);
        Assert.Equal("Folder[garden,kettle,lantern] meadow orchard", Show(pins));

        PinLayout.RemoveFromFolder(pins, Id(pins, "kettle"));  // goes just after the folder
        Assert.Equal("Folder[garden,lantern] kettle meadow orchard", Show(pins));

        var second = PinLayout.MakeFolder(pins, Id(pins, "orchard"), Id(pins, "meadow"))!;
        PinLayout.AddToFolder(pins, Id(pins, "garden"), second);  // between folders: the first is left with one app
        Assert.Equal("lantern kettle Folder[meadow,orchard,garden]", Show(pins));

        PinLayout.RemoveFromFolder(pins, Id(pins, "meadow"));
        PinLayout.RemoveFromFolder(pins, Id(pins, "orchard"));
        Assert.Equal("lantern kettle garden orchard meadow", Show(pins));
    }

    [Fact]
    public void New_folder_from_the_menu_holds_just_that_app_in_its_place()
    {
        var pins = Pins("garden", "kettle", "lantern");
        PinLayout.NewFolder(pins, Id(pins, "kettle"));
        Assert.Equal("garden Folder[kettle] lantern", Show(pins));

        // From inside a two-app folder: that folder turns back into its other app, the new one goes just after it.
        var both = Pins("garden", "kettle", "lantern");
        PinLayout.MakeFolder(both, Id(both, "lantern"), Id(both, "kettle"));
        PinLayout.NewFolder(both, Id(both, "lantern"));
        Assert.Equal("garden kettle Folder[lantern]", Show(both));
    }

    [Fact]
    public void Renaming_and_ungrouping_a_folder()
    {
        var pins = Pins("garden", "kettle", "lantern", "meadow");
        var folder = PinLayout.MakeFolder(pins, Id(pins, "lantern"), Id(pins, "kettle"))!;

        Assert.True(PinLayout.Rename(folder, "  Kitchen  "));
        Assert.Equal("Kitchen", folder.Name);
        Assert.False(PinLayout.Rename(folder, "   "));  // a blank name keeps the old one
        Assert.False(PinLayout.Rename(Id(pins, "garden"), "Tools"));  // apps keep their own names
        Assert.Equal("Kitchen", folder.Name);

        PinLayout.Ungroup(pins, folder);
        Assert.Equal("garden kettle lantern meadow", Show(pins));
    }

    [Fact]
    public void Pins_and_folders_move_before_after_and_out_of_folders()
    {
        var pins = Pins("garden", "kettle", "lantern", "meadow");
        PinLayout.Move(pins, Id(pins, "meadow"), Id(pins, "garden"), after: false);
        Assert.Equal("meadow garden kettle lantern", Show(pins));
        PinLayout.Move(pins, Id(pins, "meadow"), Id(pins, "lantern"), after: true);
        Assert.Equal("garden kettle lantern meadow", Show(pins));

        // Dragging an app out of a two-app folder and dropping it beside that folder: the folder became its other app.
        var folder = PinLayout.MakeFolder(pins, Id(pins, "lantern"), Id(pins, "kettle"))!;
        PinLayout.Move(pins, Id(pins, "lantern"), folder, after: false);
        Assert.Equal("garden lantern kettle meadow", Show(pins));
    }

    [Fact]
    public void Named_groups_hold_the_pins_up_to_the_next_heading()
    {
        var pins = Pins("garden", "kettle", "lantern", "meadow");
        var work = PinLayout.AddGroup(pins, "Work");
        var play = PinLayout.AddGroup(pins);
        Assert.Equal(PinLayout.DefaultGroupName, play.Name);

        PinLayout.MoveToSectionEnd(pins, Id(pins, "kettle"), work);
        PinLayout.MoveToSectionEnd(pins, Id(pins, "garden"), play);
        PinLayout.MoveToSectionEnd(pins, Id(pins, "lantern"), work);
        Assert.Equal("meadow #Work kettle lantern #Group garden", Show(pins));

        var sections = PinLayout.Sections(pins);
        Assert.Equal(3, sections.Count);
        Assert.Null(sections[0].Header);
        Assert.Equal(["meadow"], sections[0].Items.Select(p => p.AppId));
        Assert.Equal(["kettle", "lantern"], sections[1].Items.Select(p => p.AppId));

        // Back to the ungrouped pins at the top, and between groups beside another pin.
        PinLayout.MoveToSectionEnd(pins, Id(pins, "lantern"), null);
        PinLayout.Move(pins, Id(pins, "meadow"), Id(pins, "garden"), after: true);
        Assert.Equal("lantern #Work kettle #Group garden meadow", Show(pins));

        Assert.True(PinLayout.Rename(play, "Games"));
        Assert.Equal("lantern #Work kettle #Games garden meadow", Show(pins));
    }

    [Fact]
    public void Removing_a_group_keeps_its_apps_in_the_group_above()
    {
        var pins = Pins("garden", "kettle", "lantern", "meadow");
        var work = PinLayout.AddGroup(pins, "Work");
        var games = PinLayout.AddGroup(pins, "Games");
        PinLayout.MoveToSectionEnd(pins, Id(pins, "kettle"), work);
        PinLayout.MoveToSectionEnd(pins, Id(pins, "lantern"), games);

        PinLayout.RemoveGroup(pins, games);
        Assert.Equal("garden meadow #Work kettle lantern", Show(pins));
        PinLayout.RemoveGroup(pins, work);
        Assert.Equal("garden meadow kettle lantern", Show(pins));
    }

    [Fact]
    public void Unpinning_finds_apps_inside_folders_too()
    {
        var pins = Pins("garden", "kettle", "lantern");
        PinLayout.MakeFolder(pins, Id(pins, "lantern"), Id(pins, "kettle"));
        Assert.NotNull(PinLayout.FindApp(pins, "LANTERN"));

        PinLayout.RemoveApp(pins, "lantern");
        Assert.Equal("garden kettle", Show(pins));
        Assert.Null(PinLayout.FindApp(pins, "lantern"));
    }

    [Fact]
    public void Folders_and_groups_are_saved_and_load_back_the_same()
    {
        var settings = new PortaSettings();
        var pins = settings.Profiles[0].Pins;
        pins.AddRange(Pins("garden", "kettle", "lantern", "meadow"));
        var folder = PinLayout.MakeFolder(pins, Id(pins, "lantern"), Id(pins, "kettle"))!;
        PinLayout.Rename(folder, "Kitchen");
        PinLayout.MoveToSectionEnd(pins, Id(pins, "meadow"), PinLayout.AddGroup(pins, "Work"));

        var loaded = JsonSerializer.Deserialize<PortaSettings>(JsonSerializer.Serialize(settings))!;
        SettingsStore.Migrate(loaded);

        Assert.Equal("garden Kitchen[kettle,lantern] #Work meadow", Show(loaded.Profiles[0].Pins));
    }

    [Fact]
    public void An_older_settings_file_loads_with_every_pin_ungrouped_and_no_errors()
    {
        const string old = """
            { "Version": 5, "ActiveProfile": "Personal",
              "Profiles": [ { "Name": "Personal", "Pins": [
                { "Kind": "App", "AppId": "garden" }, { "Kind": "App", "AppId": "kettle" }, { "Kind": "App", "AppId": "lantern" } ] } ] }
            """;
        var loaded = JsonSerializer.Deserialize<PortaSettings>(old)!;
        SettingsStore.Migrate(loaded);

        var pins = loaded.Profiles[0].Pins;
        Assert.Equal("garden kettle lantern", Show(pins));
        var only = Assert.Single(PinLayout.Sections(pins));
        Assert.Null(only.Header);
    }

    [Fact]
    public void Odd_or_damaged_pins_are_tidied_when_loaded()
    {
        var pins = new List<PinItem>
        {
            A("garden"),
            new() { Kind = PinLayout.App },                                              // no id
            new() { Kind = PinLayout.Folder, Name = " ", Children = [A("kettle"), new() { Kind = PinLayout.Folder, Children = [A("lantern")] }] },
            new() { Kind = PinLayout.Folder, Name = "Empty", Children = [] },
            new() { Kind = PinLayout.Folder, Name = "Missing" },                         // no apps listed at all
            new() { Kind = PinLayout.Group, Name = "" },
            A("Garden"),                                                                 // pinned twice
            A("meadow"),
        };

        PinLayout.Normalize(pins);

        Assert.Equal("garden Folder[kettle,lantern] #Group meadow", Show(pins));
    }
}
