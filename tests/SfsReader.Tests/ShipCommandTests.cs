using System.Text.Json;
using static SfsReader.Tests.CustomShipTests;

namespace SfsReader.Tests;

/// <summary>The ship and ship-files commands, and what ships says about part lists, on made-up saves and plugins.</summary>
public sealed class ShipCommandTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("sfsreader-shipcommands-").FullName;
    readonly List<string> saves = [];

    public void Dispose()
    {
        Directory.Delete(dir, true);
        foreach (var s in saves) File.Delete(s);
    }

    static readonly uint[] NoGroups = [uint.MaxValue, uint.MaxValue, uint.MaxValue];

    /// <summary>Two owned ships with one name, one with a name no file can have, one owned ship with no part list
    /// (a plugin's, 901) and one with a part list that isn't owned. The first ship holds the objects of <see cref="Objects"/>.</summary>
    static FakeSave Save()
    {
        var objects = Objects();
        return new()
        {
            FormIds = [0x01000900, 0xFE000801, 0xFD000802],
            Groups = [(8, 1), (0, (uint)objects.Count + 1)],
            Records =
            [
                ShipTests.QuestRecord(0x174A2, (16, 2, 0x812), (18, 2, 0x812), (18, 1, 0x901), (18, 2, 0x813), (18, 2, 0x814)),
                ShipTests.CreatedShip(0x813, 0x800, 0x80008000), .. objects,
            ],
            ScriptData = ShipTests.ScriptData(["ArmillaryScript"], (0, 0)),
            ShipLists = Lists(
                Ship(2, 0x812, "Twin", [1, uint.MaxValue, uint.MaxValue], Part(1, 0x710, 0, 5), Part(1, 0x713, 1), Part(1, 0x714, 2), Part(1, 0x711, -0.001f), Part(1, 0x712, 4)),
                Ship(2, 0x813, "twin", NoGroups, Part(1, 0x710, 0)),
                Ship(2, 0x814, "..\\CON:\u202E", NoGroups, Part(0, 2, 0), Part(0, 3, 1)),
                Ship(2, 0x820, "Sold One", NoGroups, Part(1, 0x710, 0))),
            ShipCells = Cells(1, (2, 0x812, 2, Cell, true), (2, 0x813, 2, OtherCell, false)),
            Fleet = Fleet(1, (2, 0x812), (2, 0x812), (1, 0x901), (2, 0x813), (2, 0x814)),
        };
    }

    string Path_(FakeSave save)
    {
        saves.Add(ToolRunner.WriteSfs(save.Build()));
        return saves[^1];
    }

    (int Code, string Out, string Err) Run(string command, FakeSave save, params string[] options)
    {
        var r = ToolRunner.Run(output, [command, Path_(save), .. options]);
        return (r.Code, r.Out.Replace("\r", ""), r.Err.Replace("\r", ""));
    }

    // ---- ships ----

    [Fact]
    public void Ships_shows_each_name_and_part_count_also_of_the_ones_not_owned()
    {
        var (code, text, err) = Run("ships", Save());
        Assert.Equal((0, ""), (code, err));
        Assert.Contains("  FF000812 (created)  \"Twin\"  (home ship)\n    made from Starfield.esm:900\n    5 parts, in a part list of its own in the save\n", text);
        Assert.Contains("  00000901 Starfield.esm:901\n    made from a template its plugin names (--data shows it)\n    no part list of its own in the save\n", text);
        // This ship's own record doesn't name its template; the part list does.
        Assert.Contains("  FF000813 (created)  \"twin\"\n    made from Starfield.esm:900\n", text);
        Assert.Contains("\nOther ships with a part list of their own  1, which the player doesn't own\n  FF000820 (created)  \"Sold One\"  1 part\nScripted", text);

        var root = JsonDocument.Parse(Run("ships", Save(), "--json").Out).RootElement;
        var ships = root.GetProperty("ships").EnumerateArray().ToList();
        Assert.Equal(["Twin", null, "twin", "..\\CON:\u202E"], ships.Select(s => s.GetProperty("name").GetString()));
        Assert.Equal([true, false, true, true], ships.Select(s => s.GetProperty("hasPartList").GetBoolean()));
        Assert.Equal(5, ships[0].GetProperty("partCount").GetInt32());
        Assert.Equal(1, root.GetProperty("otherShipsWithPartList").GetInt32());
        var other = Assert.Single(root.GetProperty("otherShips").EnumerateArray());
        Assert.Equal(("FF000820 (created)", "FF000820", "Sold One", 1), (other.GetProperty("form").GetString(), other.GetProperty("formId").GetString(),
            other.GetProperty("name").GetString(), other.GetProperty("partCount").GetInt32()));

        var hidden = Run("ships", Save(), "--redact").Out;
        Assert.DoesNotContain("win\"", hidden);
        Assert.Contains("\"(redacted)\"", hidden);
        Assert.Contains("  FF000820 (created)  \"(redacted)\"  1 part\n", hidden);
        Assert.DoesNotContain("Sold One", hidden + Run("ships", Save(), "--json", "--redact").Out);
    }

    [Fact]
    public void Ships_still_lists_the_ships_when_the_part_lists_do_not_read()
    {
        var save = Save();
        save.ShipLists = save.ShipLists![..^1];
        var (code, text, err) = Run("ships", save);
        Assert.Equal(1, code);
        Assert.Contains("warning: the ships' names and part lists can't be read: ", err);
        Assert.Contains("Owned ships     4", text);
        Assert.DoesNotContain("part list of its own in the save\n", text.Split("Scripted")[0]);
        Assert.Contains("\"hasPartList\": null", Run("ships", save, "--json").Out);
    }

    // ---- ship ----

    [Fact]
    public void Ship_shows_parts_weapon_groups_objects_and_statistics()
    {
        Plugins();
        var (code, text, err) = Run("ship", Save(), "--ship", "FF000812", "--data", dir);
        Assert.Equal("", err);
        Assert.Equal(0, code);
        Assert.Contains("Ship            \"Twin\"  FF000812 (created), owned by the player, the home ship\n", text);
        Assert.Contains("Parts           5 ", text);
        Assert.Contains("    0  x    0.00  y    2.50  z   -1.00  angles x 0.0 y 0.0 z 0.0  paint #1A334C - #B2CCE6  Starfield.esm:710  Made-Up Cockpit  [MadeUpMade-UpCockpit]\n", text);
        Assert.Contains("    3  x    0.00  y ", text);                                                // not -0.00
        Assert.Contains("  1  part 1, Starfield.esm:713  Turret Fore", text);
        Assert.Contains("     2 on the ship (parts 1, 2), power 3 each, 6 in all\n", text);
        Assert.Contains("     each: hull damage 22, shield damage 11, EM damage 7, automatic, shots per second 4, range 750 to 3,000, critical hit x 2, magazine 24\n", text);
        Assert.Contains("  2  empty\n", text);
        Assert.Contains("Objects inside  3 that the save names, 1 of them placed in decorating mode\n", text);
        Assert.Contains("  placed  x    1.00  y    1.00  z    2.00  angles x 0.0 y 0.0 z 28.6  Starfield.esm:701\n", text);
        Assert.Contains("  scale 1.50  Made-Up-Full.esm:900\n", text);
        Assert.Contains("  FF000F00 (created)\n", text);
        Assert.Contains("  1 more has a position, but its record doesn't say what it is\n", text);
        Assert.Contains("  2 more are marked as deleted or disabled, so they aren't in the ship any more\n", text);
        Assert.Contains("Statistics (before skills, crew and power settings)\n", text);
        Assert.Contains("    mass                       120.5\n", text);
        Assert.Contains("    top speed                  130\n", text);
        Assert.Contains("    reverse speed              32\n", text);
        Assert.Contains("the game takes the lowest", text);
        Assert.Contains("    jump range                 none: the ship has no grav drive\n", text);
        Assert.Contains("weren't compared with the numbers the game shows", text);
        Assert.DoesNotContain("price", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The made-up game folder, with every plugin the save lists: one holds the scaled object.</summary>
    void Plugins()
    {
        ShipStatTests.Plugins(dir);
        GameDataTests.WritePlugin(dir, "Made-Up-Full.esm", 0x1, ["Starfield.esm"]);
        GameDataTests.WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"]);
    }

    [Fact]
    public void A_note_names_a_plugin_of_the_save_that_is_not_in_the_folder()
    {
        Plugins();
        File.Delete(Path.Combine(dir, "MadeUpLight1.esm"));                      // no part or object of the ship comes from it
        string expected = $"Note: 1 plugin(s) of the save aren't in {dir}, so the statistics leave out any change they make to ship parts, weapons and the ship builder's rules (the mods were removed";
        var (code, text, err) = Run("ship", Save(), "--ship", "FF000812", "--data", dir);
        Assert.Equal((0, ""), (code, err));
        Assert.Contains(expected, text);
        Assert.EndsWith("): MadeUpLight1.esm\n", text);
        var json = JsonDocument.Parse(Run("ship", Save(), "--ship", "FF000812", "--data", dir, "--json").Out).RootElement;
        Assert.EndsWith("): MadeUpLight1.esm", json.GetProperty("notes").EnumerateArray().Last().GetString());
        Assert.Contains("    hull                       101\n", text);
        Assert.Contains("Note: 1 plugin(s) of the save aren't in the Data folder, so", Run("ship", Save(), "--ship", "FF000812", "--data", dir, "--redact").Out);
        // A plugin that only supplies an object inside can change parts too. Without statistics nothing is left out of them.
        File.Delete(Path.Combine(dir, "Made-Up-Full.esm"));
        (_, text, err) = Run("ship", Save(), "--ship", "FF000812", "--data", dir);
        Assert.Contains("1 record(s) belong to 1 plugin(s)", err);
        Assert.Contains("Note: 2 plugin(s) of the save aren't in", text);
        Assert.EndsWith("): Made-Up-Full.esm, MadeUpLight1.esm\n", text);
        Assert.Equal((0, ""), (Run("ship", Save(), "--ship", "00000901", "--data", dir) is var none ? none.Code : -1, none.Err));
    }

    [Fact]
    public void A_note_says_whose_override_of_a_record_is_used_and_not_that_its_numbers_changed()
    {
        Plugins();
        // Only the name differs, in a partial record.
        GameDataTests.WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"],
            GameDataTests.Group("GBFM", GameDataTests.Record("GBFM", 0x710, GameDataTests.Sub("EDID", GameDataTests.Z("Renamed")), flags: 0x4000)));
        string text = Run("ship", Save(), "--ship", "FF000812", "--data", dir).Out;
        Assert.Contains("Note: 1 record(s) behind the statistics (parts, weapons, module effects or rules of the ship builder) are used as MadeUpLight1.esm has them. That may change the numbers, or only something else.\n", text);
        Assert.Contains("    hull                       101\n", text);
    }

    [Fact]
    public void Ship_json_holds_the_same_ship()
    {
        Plugins();
        var root = JsonDocument.Parse(Run("ship", Save(), "--ship", "ff000812", "--json", "--data", dir).Out).RootElement;
        var ship = root.GetProperty("ship");
        Assert.Equal("Twin", ship.GetProperty("name").GetString());
        Assert.True(ship.GetProperty("owned").GetBoolean());
        Assert.Equal(5, ship.GetProperty("parts").GetArrayLength());
        Assert.Equal(3, ship.GetProperty("objects").GetArrayLength());
        Assert.Equal(1, ship.GetProperty("unnamedObjects").GetInt32());
        Assert.Equal(2, ship.GetProperty("removedObjects").GetInt32());
        Assert.Equal(2, root.GetProperty("notes").GetArrayLength());        // what the values are, and the mixed engines
    }

    [Fact]
    public void A_missing_plugin_is_named_with_what_is_incomplete()
    {
        Plugins();
        File.Delete(Path.Combine(dir, "MadeUpLight0.esm"));
        var (code, text, err) = Run("ship", Save(), "--ship", "FF000814", "--data", dir);
        Assert.Equal(1, code);
        Assert.Contains("Statistics", text);
        Assert.Contains("the statistics are incomplete: 1 part(s) weren't found (1 from MadeUpLight0.esm)", err);
        Assert.DoesNotContain("of the save aren't in", text);                   // it is named already
        var notes = JsonDocument.Parse(Run("ship", Save(), "--ship", "FF000814", "--data", dir, "--json").Out).RootElement.GetProperty("notes");
        Assert.StartsWith("the statistics are incomplete", notes[0].GetString());
    }

    [Fact]
    public void An_unknown_ship_and_a_name_two_ships_share_are_refused_with_the_IDs()
    {
        foreach (string command in new[] { "ship", "ship-files" })
        {
            string folder = Path.Combine(dir, "out");
            string[] first = command == "ship" ? [] : [folder];
            var (code, text, err) = Run(command, Save(), [.. first, "--ship", "TWIN"]);
            Assert.Equal((2, ""), (code, text));
            Assert.Contains("FF000812", err);
            Assert.Contains("FF000813", err);
            (code, text, err) = Run(command, Save(), [.. first, "--ship", "Nobody's Ship"]);
            Assert.Equal((2, ""), (code, text));
            Assert.Contains("Nobody's Ship", err);
            Assert.Contains("fix: ", err);
            Assert.Contains("A ship that was never changed in the ship builder has no name there, so give its form ID", err);
            Assert.False(Directory.Exists(folder));
        }
        var missing = Run("ship", Save());
        Assert.Equal(2, missing.Code);
        Assert.Contains("'ship' needs --ship", missing.Err);
        var bare = Run("ship", Save(), "Twin");
        Assert.Equal(2, bare.Code);
        Assert.Contains("fix: write --ship before the ship's name or form ID", bare.Err);
        foreach (string[] args in new string[][] { ["ship", "--ship", "Paper", "Kite"], ["ship-files", dir, "--ship", "Paper", "Kite"], ["ship-files", dir, "Paper Kite"] })
            Assert.Contains("put a path or name with spaces in quotes", Run(args[0], Save(), args[1..]).Err);
        Assert.Contains("fix: the save file and the folder come right after the command", Run("ship-files", Save(), "--data").Err);
    }

    [Fact]
    public void A_home_ship_that_is_not_owned_is_still_called_the_home_ship()
    {
        var save = Save();
        save.Fleet = Fleet(1, (2, 0x813), (2, 0x812));
        Assert.Contains("(created), not owned by the player, the home ship\n", Run("ship", save, "--ship", "FF000813").Out);
    }

    [Fact]
    public void A_ship_without_a_part_list_says_so()
    {
        var (code, text, err) = Run("ship", Save(), "--ship", "00000901");
        Assert.Equal((0, ""), (code, err));
        Assert.Contains("Parts           not in the save: a ship gets a part list of its own in the save when it is changed in the ship builder.", text);
    }

    [Fact]
    public void Damaged_part_lists_end_with_a_message_and_damaged_cells_only_cost_the_objects()
    {
        var save = Save();
        save.ShipLists = save.ShipLists![..^1];
        var (code, _, err) = Run("ship", save, "--ship", "FF000812");
        Assert.Equal(3, code);
        Assert.StartsWith("error: ", err);

        save = Save();
        save.ShipCells = save.ShipCells![..40];
        (code, string text, err) = Run("ship", save, "--ship", "FF000812");
        Assert.Equal(1, code);
        Assert.Contains("Parts           5 ", text);
        Assert.Contains("the ships' interior cells can't be read, so no decorations are shown", err);
        Assert.Contains("Objects inside  not known: the ships' interior cells can't be read (see the warning)\n", text);
        var notes = JsonDocument.Parse(Run("ship", save, "--ship", "FF000812", "--json").Out).RootElement.GetProperty("notes");
        Assert.StartsWith("the ships' interior cells can't be read, so no decorations are shown", Assert.Single(notes.EnumerateArray()).GetString());
        Assert.Contains("the save names no interior cell for the ship\n", Run("ship", Save(), "--ship", "FF000814").Out);
    }

    [Fact]
    public void A_save_version_this_reader_does_not_know_is_refused()
    {
        string folder = Path.Combine(dir, "never made");
        foreach (byte version in new byte[] { 140, 154 })
            foreach (string[] args in new string[][] { ["ship", "--ship", "Twin"], ["ship-files", folder] })
            {
                var save = Save();
                save.SaveVersion = version;
                var (code, text, err) = Run(args[0], save, args[1..]);
                Assert.Equal((3, ""), (code, text));
                Assert.Contains($"{version}", err);
                Assert.Contains("fix: ", err);
            }
        Assert.False(Directory.Exists(folder));
    }

    // ---- ship-files ----

    [Fact]
    public void Ship_files_writes_every_owned_ship_and_counts_the_rest()
    {
        string folder = Path.Combine(dir, "My Ships");
        var (code, text, err) = Run("ship-files", Save(), folder);
        Assert.Equal((1, "warning: 1 object(s) inside are made from something in no plugin the save lists, so they aren't in the files\n"), (code, err));
        Assert.Equal(["Twin.ship.json", "_CON__.ship.json", "twin (2).ship.json"], Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        Assert.Contains("  Twin.ship.json  5 parts, 2 objects inside (1 placed in decorating mode)\n", text);
        Assert.Contains("Note: 1 more object(s) inside aren't in the files, because the save doesn't say what they are.\n", text);
        string last = text.TrimEnd('\n').Split('\n')[^1];
        Assert.Equal($"wrote 3 ship file(s) to {folder}; skipped 2: 1 with no part list of its own in the save, 1 that the player doesn't own", last);

        byte[] bytes = File.ReadAllBytes(Path.Combine(folder, "Twin.ship.json"));
        Assert.Equal((byte)'{', bytes[0]);                                       // no byte order mark
        Assert.DoesNotContain((byte)'\r', bytes);
        string json = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("FF000812", json);                                 // no number that only this save knows
        Assert.DoesNotContain(".sfs", json);
        var root = JsonDocument.Parse(json).RootElement;
        Assert.Equal(["shipFile", "name", "designer", "madeBy", "gameVersion", "template", "weaponGroups", "parts", "decorations", "plugins"], root.EnumerateObject().Select(p => p.Name));
        Assert.Equal((1, "Twin", "000900:Starfield.esm"), (root.GetProperty("shipFile").GetInt32(), root.GetProperty("name").GetString(), root.GetProperty("template").GetString()));
        Assert.Equal("[1,null,null]", JsonSerializer.Serialize(root.GetProperty("weaponGroups")));
        var part = root.GetProperty("parts")[0];
        Assert.Equal((0, "000710:Starfield.esm"), (part.GetProperty("id").GetInt32(), part.GetProperty("part").GetString()));
        Assert.Equal(JsonValueKind.Null, part.GetProperty("name").ValueKind);    // names need --data
        Assert.Equal("[[0.1,0.2,0.3],null,[0.7,0.8,0.9]]", JsonSerializer.Serialize(part.GetProperty("paint")));
        Assert.Equal(JsonValueKind.Null, root.GetProperty("parts")[1].GetProperty("paint").ValueKind);
        var items = root.GetProperty("decorations").EnumerateArray().ToList();
        Assert.Equal(["000701:Starfield.esm", "000900:Made-Up-Full.esm"], items.Select(i => i.GetProperty("item").GetString()));
        Assert.Equal([true, false], items.Select(i => i.GetProperty("placed").GetBoolean()));
        Assert.Equal([1f, 1.5f], items.Select(i => i.GetProperty("scale").GetSingle()));
        Assert.Equal(["Starfield.esm", "Made-Up-Full.esm"], root.GetProperty("plugins").EnumerateArray().Select(p => p.GetString()));
    }

    [Fact]
    public void Ship_files_with_data_holds_the_parts_names()
    {
        Plugins();
        string folder = Path.Combine(dir, "named");
        Run("ship-files", Save(), folder, "--ship", "FF000812", "--data", dir);
        var parts = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "Twin.ship.json"))).RootElement.GetProperty("parts");
        Assert.Equal("Made-Up Cockpit", parts[0].GetProperty("name").GetString());
    }

    [Fact]
    public void Ship_files_never_overwrites_and_then_writes_nothing()
    {
        string folder = Path.Combine(dir, "taken");
        Directory.CreateDirectory(folder);
        string old = Path.Combine(folder, "twin (2).ship.json");
        File.WriteAllText(old, "mine");
        var (code, text, err) = Run("ship-files", Save(), folder);
        Assert.Equal((2, ""), (code, text));
        Assert.Contains("no file is ever overwritten", err);
        Assert.Contains("fix: ", err);
        Assert.Equal([old], Directory.GetFiles(folder));
        Assert.Equal("mine", File.ReadAllText(old));
    }

    [Fact]
    public void A_path_that_swallowed_the_options_behind_it_is_refused_without_showing_them()
    {
        if (!OperatingSystem.IsWindows()) return;     // a quote can be part of a name there
        string log = Path.Combine(dir, "run.log"), folder = Path.Combine(dir, "Ships");
        // What "D:\My Ships\" --ship Kite becomes: the quote and the options are part of the name.
        foreach (string[] args in new[]
        {
            new[] { "ship", "--redact", "--log", log, "--data", dir + "\" --ship Kite" },
            ["ship", "--data", dir + "\" --ship Kite --redact"],
            ["ship", "--data", dir + "\" --ship Paper", "Kite"],
            ["ship", "--ship", "Paper Kite", "--data", dir + "\""],
            ["ship-files", folder + "\" --ship Kite"],
            ["ship-files", folder + "\" --ship Paper", "Kite"],
            ["ship-files", folder + "\" --ship Paper", "--Kite"],
            ["ship-files", folder, "--data", dir + "\" --ship Kite"],
            ["ships", "--log", log + "\" --redact"],
        })
        {
            var (code, text, err) = Run(args[0], Save(), args[1..]);
            Assert.Equal((2, ""), (code, text));
            Assert.Contains("fix: leave out the backslash before a closing quotation mark", err);
            Assert.DoesNotContain("Kite", err);
            Assert.DoesNotContain(dir, err);
            Assert.False(File.Exists(log) || Directory.Exists(folder));
        }
        // A ship's name and a filter may hold quotes.
        Assert.DoesNotContain("backslash", Run("ship", Save(), "--ship", "The \"Rusty\" Nail").Err);
        Assert.DoesNotContain("backslash", Run("quests", Save(), "--filter", "\"").Err);
    }

    [Fact]
    public void Ship_files_refuses_a_folder_that_is_a_file()
    {
        string file = Path.Combine(dir, "a file");
        File.WriteAllText(file, "mine");
        foreach (var (folder, exit) in new[] { (file, 2), (Path.Combine(file, "inside"), 3) })     // 3: found out while writing
        {
            var (code, text, err) = Run("ship-files", Save(), folder);
            Assert.Equal((exit, ""), (code, text));
            Assert.Contains("fix: ", err);
        }
        Assert.Contains("it is a file", Run("ship-files", Save(), file + Path.DirectorySeparatorChar).Err);
        Assert.Equal("mine", File.ReadAllText(file));
        foreach (string name in new[] { "Ships ", "Ships..", "Ships.zip", "Ships.zip" + Path.DirectorySeparatorChar, "Ships.zip//", "Ships.zip." })
        {
            Assert.Equal(2, Run("ship-files", Save(), Path.Combine(dir, name)).Code);
            Assert.Empty(Directory.GetDirectories(dir));
        }
        Assert.Equal(1, Run("ship-files", Save(), Path.Combine(dir, "Ships") + Path.DirectorySeparatorChar).Code);     // written; one ship is refused
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(dir, "Ships")));
    }

    [Fact]
    public void A_part_created_during_play_keeps_the_ship_out_and_a_created_template_is_null()
    {
        var save = Save();
        var odd = Ship(2, 0x813, "Odd", NoGroups, Part(1, 0x710, 0), Part(2, 0x999, 1));
        var fine = Ship(2, 0x812, "Fine", NoGroups, Part(1, 0x710, 0));
        new Writer().Id(2, 0x777).ToArray().CopyTo(fine, 6);                     // its template
        save.ShipLists = Lists(odd, fine);
        string folder = Path.Combine(dir, "odd");
        var (code, text, err) = Run("ship-files", save, folder);
        Assert.Equal(1, code);
        Assert.Contains("\"Odd\" (FF000813 (created)) isn't written: 1 of its parts are in no plugin the save lists", err);
        Assert.Contains("1 with a part list that can't be written (see the warning)", text);
        var root = JsonDocument.Parse(File.ReadAllText(Assert.Single(Directory.GetFiles(folder)))).RootElement;
        Assert.Equal(("Fine", JsonValueKind.Null), (root.GetProperty("name").GetString()!, root.GetProperty("template").ValueKind));
    }

    [Fact]
    public void Redact_hides_ship_names_and_the_folder_on_the_screen()
    {
        string folder = Path.Combine(dir, "Private Folder");
        var (code, text, err) = Run("ship-files", Save(), folder, "--redact");
        Assert.Equal(1, code);
        Assert.Contains("wrote 3 ship file(s) to (folder)", text);
        foreach (string word in new[] { "Twin", "twin", "Private Folder" }) Assert.DoesNotContain(word, text + err);
        Assert.DoesNotContain("Twin", Run("ship", Save(), "--ship", "Fine", "--redact").Err);
        Assert.DoesNotContain("Twin", Run("ship", Save(), "--ship", "FF000812", "--redact").Out);
    }

    [Fact]
    public void Redact_hides_the_location_which_is_the_ships_name_in_a_save_made_aboard()
    {
        foreach (string[] json in new[] { Array.Empty<string>(), ["--json", "--no-records"] })
        {
            Assert.Contains("Nowhere", Run("dump", Save(), json).Out);
            var (code, text, _) = Run("dump", Save(), [.. json, "--redact"]);
            Assert.Equal(0, code);
            Assert.DoesNotContain("Nowhere", text);
            Assert.Contains("Made-Up-Full.esm", text);
        }
        var aboard = Save();
        aboard.Location = "Paper Kite";
        string second = Path_(aboard);
        Assert.Contains("A=Nowhere  B=Paper Kite", Run("compare", Save(), second).Out);
        string compared = Run("compare", Save(), second, "--redact").Out;
        Assert.Contains("Location             (differs; redacted)", compared);
        Assert.DoesNotContain("Paper Kite", compared);
    }

    [Fact]
    public void Redact_hides_a_folder_that_cannot_be_made_also_with_a_separator_at_its_end()
    {
        string file = Path.Combine(dir, "a file");
        File.WriteAllText(file, "");
        string folder = Path.Combine(file, "Bob") + Path.DirectorySeparatorChar, log = Path.Combine(dir, "run.log");
        var (code, _, err) = Run("ship-files", Save(), folder, "--redact", "--log", log);
        Assert.Equal(3, code);
        Assert.StartsWith("error: ship-files (folder): ", err);
        Assert.DoesNotContain("Bob", err + File.ReadAllText(log));
    }

    [Fact]
    public void Redact_hides_the_ship_file_when_it_cannot_be_written()
    {
        string folder = Path.Combine(dir, "locked"), log = Path.Combine(dir, "run.log");
        Directory.CreateDirectory(folder);
        using (new NoNewFiles(folder))
        {
            var (code, text, err) = Run("ship-files", Save(), folder, "--redact", "--log", log);
            Assert.Equal((3, ""), (code, text));
            Assert.Contains("(file)", err);
            Assert.StartsWith("error: ship-files (folder): ", err);              // not (save): the save isn't at fault
            Assert.Contains("command: ship-files (save) (folder)", File.ReadAllText(log));
            Assert.DoesNotContain("twin", err + File.ReadAllText(log), StringComparison.OrdinalIgnoreCase);
            // Without --redact the message names the file.
            Assert.Contains("Twin.ship.json", Run("ship-files", Save(), folder).Err);
        }
    }

    [Fact]
    public void Redact_hides_a_ship_name_written_with_an_equals_sign()
    {
        string save = Path_(Save()), log = Path.Combine(dir, "equals.log");
        foreach (string[] args in new string[][] { ["ship", save, "--ship=Paper Kite"], ["ship", "--ship=Paper Kite", save], ["--ship=Paper Kite", save], ["--ship=Paper Kite"], ["ship", save, "--shipPaper Kite"], ["ship", save, "--ship:Paper Kite"] })
        {
            var (code, text, err) = ToolRunner.Run(output, [.. args, "--redact", "--log", log]);
            Assert.Equal(2, code);
            Assert.Contains("--ship(ship)", err);
            Assert.DoesNotContain("Kite", text + err + File.ReadAllText(log));
            Assert.Contains("Paper Kite", ToolRunner.Run(output, args).Err);
        }
    }

    [Fact]
    public void A_ship_file_whose_write_fails_is_deleted()
    {
        if (!OperatingSystem.IsLinux())
        {
            output.WriteLine("NOT TESTED here: needs a shell that limits the size of a file");
            return;
        }
        string folder = Path.Combine(dir, "full");
        // No file may grow past 1 KB (2 KB where sh counts that way), which fails like a full disk.
        var psi = new System.Diagnostics.ProcessStartInfo("/bin/sh") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        psi.Environment["DOTNET_EnableWriteXorExecute"] = "0";                   // .NET's own memory file is bigger
        foreach (string a in new[] { "-c", "trap '' XFSZ; ulimit -f 2; exec \"$0\" \"$@\"", ToolRunner.DotnetHost(), Path.Combine(AppContext.BaseDirectory, "sf-save-reader.dll"),
                                     "ship-files", Path_(Save()), folder })
            psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var text = p.StandardOutput.ReadToEndAsync();
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        output.WriteLine($"exit {p.ExitCode}\n{text.Result}{err}");
        Assert.Equal((3, ""), (p.ExitCode, text.Result));
        Assert.Contains("fix: give ship-files a new folder that you can write to and that has room", err);
        Assert.Empty(Directory.GetFiles(folder));                                // before: a cut-off Twin.ship.json, which the next run stopped at
    }

    /// <summary>A folder in which no file can be made until this is disposed.</summary>
    sealed class NoNewFiles : IDisposable
    {
        readonly string folder;
        public NoNewFiles(string folder) { this.folder = folder; Set(true); }
        public void Dispose() => Set(false);

        void Set(bool on)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute | (on ? 0 : UnixFileMode.UserWrite));
                return;
            }
            // Everyone (S-1-1-0), so that the test needs no account's name.
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("icacls",
                [folder, on ? "/deny" : "/remove:d", on ? "*S-1-1-0:(WD)" : "*S-1-1-0"]) { RedirectStandardOutput = true })!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.Equal(0, p.ExitCode);
        }
    }

    [Fact]
    public void A_second_ship_option_is_refused()
    {
        string folder = Path.Combine(dir, "two");
        foreach (string[] args in new string[][] { ["ship"], ["ship-files", folder] })
        {
            var (code, text, err) = Run(args[0], Save(), [.. args[1..], "--ship", "FF000812", "--ship", "FF000813"]);
            Assert.Equal((2, ""), (code, text));
            Assert.Contains("--ship is given more than once", err);
            Assert.Contains("fix: ", err);
        }
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Two_ships_in_one_cell_still_warn_about_an_object_that_is_left_out()
    {
        var save = Save();
        save.ShipCells = Cells(1, (2, 0x812, 2, Cell, true), (2, 0x813, 2, Cell, false));
        Assert.Contains("warning: 1 object(s) inside are made from something in no plugin", Run("ship-files", save, Path.Combine(dir, "shared")).Err);
    }

    [Fact]
    public void One_part_and_one_object_are_not_plural()
    {
        var save = Save();
        save.ShipLists = Lists(Ship(2, 0x813, "Solo", [0, uint.MaxValue, uint.MaxValue], Part(1, 0x713, 0)));
        save.ShipCells = Cells(1, (2, 0x813, 2, Cell, true));
        save.Records.RemoveAt(6);                                                // one of the two removed objects
        save.Groups = [(8, 1), (0, (uint)save.Records.Count - 1)];
        Plugins();
        Assert.Contains("  Solo.ship.json  1 part, 2 objects inside", Run("ship-files", save, Path.Combine(dir, "solo")).Out);
        Assert.Contains("    1 part, in a part list of its own in the save\n", Run("ships", save).Out);
        Assert.DoesNotContain("names no interior cell", Run("ship-files", save, Path.Combine(dir, "solo 2")).Out);
        var cells = save.ShipCells;
        save.ShipCells = Cells(1, (2, 0x812, 2, Cell, true));
        string unknown = Run("ship-files", save, Path.Combine(dir, "solo 3")).Out;
        Assert.Contains("  Solo.ship.json  1 part, what is inside isn't known\n", unknown);
        Assert.Contains("Note: the save names no interior cell for 1 ship(s)", unknown);
        save.ShipCells = cells;
        string text = Run("ship", save, "--ship", "Solo", "--data", dir).Out;
        Assert.Contains("     1 on the ship (part 0), power 3 each, 3 in all\n", text);
        Assert.Contains("  1 more has a position, but its record doesn't say what it is\n", text);
        Assert.Contains("  1 more is marked as deleted or disabled, so it isn't in the ship any more\n", text);
        save.ShipLists = Lists(Ship(2, 0x813, "Solo", NoGroups, Part(1, 0x713, 0)), Ship(2, 0x812, "Solo", NoGroups, Part(1, 0x713, 0)));
        Assert.Contains("(created)  1 part, owned by the player\n", Run("ship", save, "--ship", "Solo").Err);
    }

    [Fact]
    public void Ship_and_ships_say_the_same_about_a_template_the_save_does_not_name()
    {
        const string plain = "a template its plugin names (--data shows it)", looked = "a template that wasn't found in the Data folder";
        Plugins();
        foreach (var (options, expected) in new[] { (new string[0], plain), (["--data", dir], looked) })
        {
            Assert.Contains($"  00000901 Starfield.esm:901\n    made from {expected}\n", Run("ships", Save(), options).Out);
            Assert.Contains($"Made from       {expected}\n", Run("ship", Save(), ["--ship", "00000901", .. options]).Out);
        }
    }

    [Fact]
    public void Ship_files_says_when_the_player_owns_no_ship()
    {
        var save = Save();
        save.Fleet = Fleet(1, (2, 0x812));
        var (code, text, _) = Run("ship-files", save, Path.Combine(dir, "none"));
        Assert.Equal(1, code);
        Assert.Contains("Note: the player owns no ship in this save.\n", text);
        Assert.DoesNotContain("the player owns no ship", Run("ship-files", Save(), Path.Combine(dir, "some")).Out);
    }

    [Fact]
    public void A_missile_group_shows_no_damage_and_says_why()
    {
        GameDataTests.WritePlugin(dir, "Starfield.esm", 0x1, [],
            GameDataTests.Group("GBFM", GameDataTests.Record("GBFM", 0x713, ShipStatTests.Part("Launcher", [], [], 0x720))),
            GameDataTests.Group("WEAP", GameDataTests.Record("WEAP", 0x720, ShipStatTests.Weapon("Made-Up Missile", 5, 3, keywords: ShipStatTests.MissileKeyword))));
        const string note = "no damage is shown for weapon group 1, which fires missiles or torpedoes: their damage is in the record of their explosion, which this reader doesn't read.";
        string text = Run("ship", Save(), "--ship", "FF000812", "--data", dir).Out;
        Assert.Contains("     each: automatic, shots per second 4, range 750 to 3,000,", text);
        Assert.Contains($"Note: {note}\n", text);
        var root = JsonDocument.Parse(Run("ship", Save(), "--ship", "FF000812", "--data", dir, "--json").Out).RootElement;
        var group = root.GetProperty("ship").GetProperty("weaponGroups")[0];
        foreach (string field in new[] { "damage", "shieldDamage", "emDamage" }) Assert.Equal(JsonValueKind.Null, group.GetProperty(field).ValueKind);
        Assert.Equal(24, group.GetProperty("magazine").GetInt32());
        Assert.Contains(note, root.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
    }

    [Fact]
    public void Help_names_the_save_version_and_the_objects_inside()
    {
        string help = ToolRunner.Run(output, "--help").Out;
        Assert.Contains("save version 153 (seen from Starfield 1.16.236 on) only", help);
        Assert.DoesNotContain("decorations", help);
    }

    [Fact]
    public void File_names_are_safe_and_never_the_same()
    {
        string cut = new('x', 200);
        Assert.Equal(["ship", "ship (2)", "_nul.txt", "_COM1", "a_b_c", "x_y", "Dots", "e\u0301t", new string('x', 80), "SHIP (3)", "Ship (2) (2)"],
            ShipFile.FileNames(["", " . ", "nul.txt", "COM1", "a/b\\c", "x\ny", "..Dots. .", "e\u0301t", cut, "SHIP", "Ship (2)"]).Select(n => n[..^ShipFile.Extension.Length]));
    }
}
