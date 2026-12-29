using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>The ships command on made-up saves: the game's and the ship quest's list (FORMAT.md, "The player's ships") and the count of
/// scripted ship parts (FORMAT.md, "The script (Papyrus) data"). Every ship, template and script count is invented.</summary>
public class ShipTests(Xunit.Abstractions.ITestOutputHelper output)
{
    const uint ShipQuest = 0x174A2;

    /// <summary>A quest record holding these aliases: (alias ID, refid kind, payload).</summary>
    internal static byte[] QuestRecord(uint quest, params (uint Id, uint Kind, uint Payload)[] aliases)
    {
        var data = new Writer().U8(0).U16(0).U32((uint)aliases.Length);
        foreach (var a in aliases) data.U32(a.Id).U8(0);
        data.U32(0).U8(0);
        var w = new Writer().U8(0x02 | 0x08 | 0x20).Ref(1, quest).U32(0x10000000).Vsval((uint)aliases.Length + 1)
            .Vsval((uint)data.Length).Ref(1, quest);
        foreach (var a in aliases) w.Ref(a.Kind, a.Payload);
        return w.Bytes(data.ToArray()).ToArray();
    }

    /// <summary>A created ship's record; its base is named only when change flag 0x8000 is clear.</summary>
    internal static byte[] CreatedShip(uint id, uint template, uint changeFlags = 0x80000001) =>
        new Writer().U8(0x0A).Ref(2, id).U32(changeFlags).Vsval(3).Ref(1, 0x800).Ref(1, template).Ref(2, id).ToArray();

    /// <summary>Made-up script data: the strings, one script type and one struct type, then the script objects (type, handle kind).</summary>
    internal static byte[] ScriptData(string[] strings, params (uint Type, ushort HandleKind)[] objects)
    {
        var w = new Writer().U16(10).U32((uint)strings.Length);
        foreach (var s in strings) w.Str(s);
        w.U32(1).U32(1);                                       // one script type, one struct type
        w.U32(0).U32(1).U32(1).U32(0).U32(1).U32(1).U32(0);    // name, parent, one variable, one guard
        w.U32(1).U32(1).U32(0).U32(1);                         // name, one member
        w.U32((uint)objects.Length);
        foreach (var (type, kind) in objects)
        {
            w.U64(0x100).U32(type).U16(kind).U16(0).Ref(2, 0x812).U8(0);
            if (kind == 3) w.U8(0xEE);
        }
        return w.Bytes(new byte[30]).ToArray();                // what follows isn't read
    }

    static readonly string[] Scripts = ["ArmillaryScript", "TrapPressurizedTankScript", "MadeUpScript"];

    /// <summary>Three owned ships (a plugin's, a created one that is the home ship, a created one that names no
    /// template), and a previous home ship that isn't owned.</summary>
    internal static FakeSave Save() => new()
    {
        Groups = [(8, 2), (0, 3)],
        Records =
        [
            QuestRecord(0x123, (18, 1, 0x999)),                 // another quest with an alias 18
            QuestRecord(ShipQuest, (0, 2, 0x812), (16, 2, 0x812), (17, 1, 0x777), (18, 1, 0x901), (18, 2, 0x812), (18, 2, 0x813),
                        (18, 0, 0), (19, 2, 0x814)),
            CreatedShip(0x812, 0x900), CreatedShip(0x813, 0x800, 0x80008000), CreatedShip(0x814, 0x902),
        ],
        ScriptData = ScriptData(Scripts, (0, 0), (1, 0), (1, 3), (1, 0), (2, 0), (0, 0)),
        Fleet = CustomShipTests.Fleet(1, (2, 0x812), (1, 0x901), (2, 0x812), (2, 0x813)),
    };

    (int Code, string Out, string Err) Run(FakeSave save, params string[] options)
    {
        string path = ToolRunner.WriteSfs(save.Build());
        try { return ToolRunner.Run(output, ["ships", path, .. options]); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Lists_the_owned_ships_with_their_roles_and_templates()
    {
        var (code, text, err) = Run(Save());
        Assert.Equal(0, code);
        Assert.Equal("", err);
        var lines = text.Replace("\r", "").Split('\n');
        Assert.Equal("Owned ships     3", lines[0]);
        const string none = "    no part list of its own in the save";
        Assert.Equal(
        [
            "  00000901 Starfield.esm:901", "    made from a template its plugin names (--data shows it)", none,
            "  FF000812 (created)  (home ship)", "    made from Starfield.esm:900", none,
            "  FF000813 (created)", "    made from a template the save doesn't name", none,
            "  FF000814 (created)  (previous home ship, not owned)", "    made from Starfield.esm:902", none,
        ], lines[1..13]);
        Assert.Contains("          2  ArmillaryScript", text);
        Assert.Contains("          3  TrapPressurizedTankScript", text);
        Assert.Contains("a ship gets a part list of its own in the save when it is changed in the ship builder", text);
        Assert.Contains("which ship a scripted part belongs to", text);
        Assert.DoesNotContain("two lists", text);
        Assert.DoesNotContain("999", text);
        Assert.DoesNotContain("777", text);
    }

    [Fact]
    public void Json_holds_the_same_ships_and_counts()
    {
        var (code, text, _) = Run(Save(), "--json", "--redact");
        Assert.Equal(0, code);
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal("(redacted)", root.GetProperty("file").GetString());
        var ships = root.GetProperty("ships").EnumerateArray().ToList();
        Assert.Equal(["00000901", "FF000812", "FF000813", "FF000814"], ships.Select(s => s.GetProperty("formId").GetString()));
        Assert.Equal([true, true, true, false], ships.Select(s => s.GetProperty("owned").GetBoolean()));
        Assert.Equal([true, true, true, false], ships.Select(s => s.GetProperty("inQuestList").GetBoolean()));
        Assert.Equal([false, true, false, false], ships.Select(s => s.GetProperty("homeShip").GetBoolean()));
        Assert.Equal([false, false, false, true], ships.Select(s => s.GetProperty("previousHomeShip").GetBoolean()));
        Assert.Equal("900", ships[1].GetProperty("template").GetProperty("localId").GetString());
        Assert.Equal(JsonValueKind.Null, ships[2].GetProperty("template").ValueKind);
        Assert.Equal([2, 3], root.GetProperty("scriptedParts").EnumerateArray().Select(p => p.GetProperty("objects").GetInt32()));
        Assert.Equal(2, root.GetProperty("notes").GetArrayLength());
    }

    /// <summary>The game's list has 813 but not 901, the quest's the other way round, and the home ship is the game's.</summary>
    [Fact]
    public void A_ship_in_only_one_of_the_two_lists_is_marked()
    {
        var save = Save();
        save.Records[1] = QuestRecord(ShipQuest, (16, 2, 0x812), (18, 1, 0x901), (18, 2, 0x812), (19, 1, 0x901));
        save.Fleet = CustomShipTests.Fleet(2, (2, 0x813), (2, 0x813), (2, 0x812));
        var (code, text, err) = Run(save);
        Assert.Equal((0, ""), (code, err));
        var lines = text.Replace("\r", "").Split('\n');
        Assert.Equal("Owned ships     2", lines[0]);
        Assert.Equal(
        [
            "  FF000813 (created)  (home ship, not in the ship quest's list)", "  FF000812 (created)",
            "  00000901 Starfield.esm:901  (previous home ship, not owned: only in the ship quest's list)",
        ], new[] { lines[1], lines[4], lines[7] });
        Assert.Contains("Note: the save has two lists of the player's ships, and here they differ.", text);

        var root = JsonDocument.Parse(Run(save, "--json").Out).RootElement;
        var ships = root.GetProperty("ships").EnumerateArray().ToList();
        Assert.Equal([true, true, false], ships.Select(s => s.GetProperty("owned").GetBoolean()));
        Assert.Equal([false, true, true], ships.Select(s => s.GetProperty("inQuestList").GetBoolean()));
        Assert.Equal(3, root.GetProperty("notes").GetArrayLength());
    }

    [Fact]
    public void Without_the_ship_quest_the_owned_ships_are_still_listed()
    {
        var save = Save();
        save.Records.RemoveAt(1);
        save.Groups = [(8, 1), (0, 3)];
        var (code, text, err) = Run(save);
        Assert.Equal(1, code);
        Assert.Contains("Owned ships     3", text);
        Assert.Contains("  FF000812 (created)  (home ship)", text);
        Assert.DoesNotContain("quest's list", text);
        Assert.Contains("warning: the ship quest's list can't be read, so a ship that only the quest has isn't shown: the save has no record of the quest", err);
        Assert.Contains("\"inQuestList\": null", Run(save, "--json").Out);
    }

    [Fact]
    public void Without_the_games_list_the_parts_are_still_counted()
    {
        var save = Save();
        save.Fleet = null;
        var (code, text, err) = Run(save);
        Assert.Equal(1, code);
        Assert.Contains("Owned ships     not read (see the warning)", text);
        Assert.Contains("warning: the owned ships can't be read: the save has no list of the player's ships", err);
        Assert.Contains("          2  ArmillaryScript", text);
        Assert.Contains("\"ships\": null", Run(save, "--json").Out);
    }

    [Fact]
    public void A_ship_list_that_is_cut_off_is_an_error_not_a_shorter_list()
    {
        byte[] whole = CustomShipTests.Fleet(1, (2, 0x812), (1, 0x901), (2, 0x812));
        for (int n = 0; n < whole.Length - 12; n++)                // 12: what follows the player's ships
        {
            var d = new FakeSave { Fleet = whole[..n] }.Build();
            var g = SaveGame.Parse(d);
            Assert.Throws<InvalidDataException>(() => OwnedShips.Read(d, g, SaveBody.Parse(d, g), []));
        }
    }

    [Fact]
    public void Unreadable_script_data_still_lists_the_ships()
    {
        var save = Save();
        save.ScriptData = [9, 0, 0, 0, 0, 0];
        var (code, text, err) = Run(save);
        Assert.Equal(1, code);
        Assert.Contains("Owned ships     3", text);
        Assert.Contains("warning: the scripted ship parts can't be counted: the script data is version 9; this reader knows version 10", err);
        Assert.Contains("\"scriptedParts\": null", Run(save, "--json").Out);
    }

    static IReadOnlyDictionary<string, int> Count(byte[] scriptData)
    {
        var d = new FakeSave { ScriptData = scriptData }.Build();
        return PapyrusData.CountObjects(d, SaveTables.Read(d, SaveGame.Parse(d))!);
    }

    [Fact]
    public void Script_objects_are_counted_by_type_whatever_the_letter_case()
    {
        var counts = Count(ScriptData(["MadeUp", "madeup", "Other", "Unused"], (0, 0), (1, 3), (2, 3), (2, 0)));
        Assert.Equal(2, counts["MadeUp"]);
        Assert.Equal(2, counts["Other"]);
        Assert.False(counts.ContainsKey("Unused"));
    }

    [Fact]
    public void Script_data_that_does_not_read_is_an_error_not_a_count()
    {
        Assert.Contains("names string 3", Assert.Throws<InvalidDataException>(() => Count(ScriptData(Scripts, (0, 0), (3, 0)))).Message);
        var whole = ScriptData(Scripts, (0, 0), (0, 0));
        Assert.Throws<InvalidDataException>(() => Count(whole[..^35]));   // cut inside the last object
    }
}
