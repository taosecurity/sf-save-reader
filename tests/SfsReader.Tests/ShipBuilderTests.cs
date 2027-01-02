using System.Text.Json;
using static SfsReader.Tests.CustomShipTests;
using static SfsReader.Tests.GameDataTests;

namespace SfsReader.Tests;

/// <summary>What the ship builder works out from a ship's parts: jump range, mobility, landing check, crew, class, the rule
/// lists and the equipment modules. The actor values, keywords, settings and their numbers are the game's own; every
/// part, module, effect and ship is invented.</summary>
public sealed class ShipBuilderTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("sfsreader-shipbuilder-").FullName;
    readonly List<string> saves = [];

    public void Dispose()
    {
        Directory.Delete(dir, true);
        foreach (var s in saves) File.Delete(s);
    }

    const uint Hull = 0x2D4, Mass = 0xACDB, Thrust = 0xACDC, EnginePower = 0xACDD, Turning = 0xACDE, TopSpeed = 0x278988, Reverse = 0x278986,
        Reactor = 0x1018, Cargo = 0x2DC, Shielded = 0x2B344, Stations = 0x2CC9EA, CrewRating = 0x19080, Grav = 0x2BFAFD, Lander = 0x30B58A,
        Shield = 0x24A05F, ModuleShield = 0x5BFA8, OwnPitch = 0x34AFE7;
    const uint ClassA = 0x26FE57, ClassB = 0x26FE56, ClassC = 0x26FE55;

    // ---- the formulas alone ----

    static readonly ShipBuilder Rules = new(new Dictionary<string, GameSetting>());

    [Fact]
    public void Jump_range_is_cut_to_whole_light_years_and_capped_at_30()
    {
        Assert.Equal(new(1, 17, 17, false), Rules.Jump(1, 20, 1000, 1000));       // 17.61
        Assert.Equal(new(1, 30, 30, false), Rules.Jump(1, 45, 1000, 1000));       // 39 without the cap
    }

    [Fact]
    public void Jump_range_counts_a_modules_mass_only_outside_the_ship_builder() =>
        Assert.Equal(new(1, 18, 17, false), Rules.Jump(1, 20, 1000, 900));

    [Fact]
    public void A_ship_can_be_too_heavy_to_jump_have_no_grav_drive_or_two()
    {
        Assert.Equal(new(1, null, 14, true), Rules.Jump(1, 17, 1000, 1000));      // 4.59 parsecs, and 4.6 are needed
        Assert.Equal(new(1, 15, 15, false), Rules.Jump(1, 17.04f, 1000, 1000));
        Assert.Equal(new(0, 0, 0, false), Rules.Jump(0, 0, 1000, 1000));
        Assert.Equal(new(2, null, 0, false), Rules.Jump(2, 40, 1000, 1000));
    }

    [Fact]
    public void Mobility_goes_from_0_to_100_and_each_reactor_class_has_its_own_limit()
    {
        Assert.Equal(new(48, 45, false), Rules.TurnRate(8000, 1000, "C"));
        Assert.Equal(new(48, 60, true), Rules.TurnRate(8000, 1000, "B"));
        Assert.Equal(new(48, 70, true), Rules.TurnRate(8000, 1000, "A"));
        Assert.Equal(new(48, 35, false), Rules.TurnRate(8000, 1000, "M"));
        Assert.Equal(new(48, null, false), Rules.TurnRate(8000, 1000, null));
        Assert.Equal(new(100, 70, false), Rules.TurnRate(90000, 1000, "A"));
        Assert.Equal(new(0, 70, true), Rules.TurnRate(0, 1000, "A"));             // no engine
    }

    [Fact]
    public void A_landing_gear_rating_of_4_carries_a_mass_of_800()
    {
        Assert.True(Rules.Lands(4, 800).Enough);
        Assert.False(Rules.Lands(4, 801).Enough);
        Assert.Equal(4.005, Rules.Lands(4, 801).Needed, 4);
    }

    // ---- from plugins ----

    /// <summary>A part's record. <paramref name="enchantment"/> links it to one, the way an equipment module does; the plugin
    /// that holds such a part has SFBGS00D.esm as its second master.</summary>
    static byte[] Part(uint id, string name, uint[] keywords, (uint, float)[] sheet, uint? enchantment = null)
    {
        byte[] body = ShipStatTests.Part(name, keywords, sheet);
        if (enchantment is uint e)
            body = [.. body, .. Sub("BFCB", Z("BGSFormLinkData_Component")), .. Sub("ITMC", U32(1)), .. Sub("FLKW", U32(0x01043B10)), .. Sub("FLFM", U32(e)), .. Sub("BFCE", [])];
        return Record("GBFM", id, body);
    }

    static byte[] Enchantment(uint id, params (uint Effect, float Size, uint Mode, bool Condition)[] effects) => Enchantment(id, 0, 0, effects);

    /// <param name="cast">0 = constant, 1 = set off by something, 2 = as long as it is used.</param>
    static byte[] Enchantment(uint id, byte cast, uint seconds, params (uint Effect, float Size, uint Mode, bool Condition)[] effects) => Record("ENCH", id,
        [.. Sub("EDID", Z("MadeUpEnchantment")), .. Sub("ENIT", [.. new byte[8], cast, .. new byte[18]]), .. effects.SelectMany(x => (byte[])[.. Sub("EFID", U32(x.Effect)),
            .. Sub("EFIT", new Writer().F32(x.Size).U32(0).U32(seconds).ToArray()), .. Sub("EFIF", U32(x.Mode)), .. x.Condition ? Sub("CTDA", new byte[32]) : []])]);

    static byte[] Effect(uint id, uint value, bool lowers = false, uint kind = 0, uint group = 0, bool noSize = false)
    {
        byte[] data = new byte[136];
        BitConverter.GetBytes(group).CopyTo(data, 0);
        BitConverter.GetBytes(value).CopyTo(data, 56);
        BitConverter.GetBytes(kind).CopyTo(data, 80);
        BitConverter.GetBytes((lowers ? 4u : 0) | (noSize ? 0x400u : 0)).CopyTo(data, 106);
        return Record("MGEF", id, [.. Sub("EDID", Z("MadeUpEffect")), .. Sub("DATA", data)]);
    }

    static byte[] Setting(uint id, string name, float value) => Record("GMST", id, [.. Sub("EDID", Z(name)), .. Sub("DATA", BitConverter.GetBytes(value))]);

    static byte[] FormList(uint id, params uint[] forms) => Record("FLST", id, [.. Sub("EDID", Z("MadeUpList")), .. forms.SelectMany(f => Sub("LNAM", U32(f)))]);

    const uint DriveMenu = 0x29C474, ReactorMenu = 0x29C475, HabMenu = 0x29C471, OtherFilter = 0x29C4FF;

    /// <summary>What puts a part, or a list of variants, into the ship builder's menu. The first filter is its category.</summary>
    static byte[] MenuEntry(uint id, uint makes, params uint[] filters) =>
        Record("COBJ", id, [.. Sub("EDID", Z("MadeUpEntry")), .. Sub("CNAM", U32(makes)), .. Sub("FNAM", filters.SelectMany(U32).ToArray())]);

    const string Modules = "MadeUpModules.esm";

    /// <summary>A plugin with one module part per enchantment (parts 0x02000901, 0x02000902 and so on, forms of its own).</summary>
    void ModulePlugin(byte[][] effects, params (uint, float, uint, bool)[][] enchantments) => WritePlugin(dir, Modules, 0x1, ["Starfield.esm", "SFBGS00D.esm"],
        Group("GBFM", enchantments.Select((_, i) => Part(0x02000901 + (uint)i, $"Module {i + 1}", [], [], 0x02000911 + (uint)i)).ToArray()),
        Group("ENCH", enchantments.Select((e, i) => Enchantment(0x02000911 + (uint)i, e)).ToArray()), Group("MGEF", effects));

    ShipStats Stats(uint[] parts, params uint[] modules) => Stats(null, parts, modules);

    ShipStats Stats(List<(string, string)>? order, uint[] parts, params uint[] modules) => new(ShipStatTests.Ship([null, null, null],
        [.. parts.Select(p => ("Starfield.esm", p)), .. modules.Select(m => (Modules, m))]), new GameData(dir) { LoadOrder = order });

    static double Value(ShipStats s, string key) => s.All().Single(v => v.Kind.Key == key).Value;

    void Game(params byte[][] parts) => WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", parts));

    [Fact]
    public void Crew_is_the_lower_of_two_numbers_each_cut_and_cargo_and_hull_are_as_the_ship_builder_shows_them()
    {
        Game(Part(0x710, "Hab", [], [(Hull, 10.75f), (Stations, 2), (CrewRating, 1.5f), (Cargo, 100), (Shielded, 20)]),
             Part(0x711, "Station", [], [(Stations, 3), (0x40CE0, 9)]));
        var s = Stats([0x710, 0x710]);
        Assert.Equal((3, 4, 3), (Value(s, "crew"), Value(s, "crewStations"), Value(s, "crewRating")));
        Assert.Equal(22, Value(s, "hull"));                          // 21.5 cut, plus 1
        Assert.Equal((240, 200, 40), (Value(s, "totalCargo"), Value(s, "cargo"), Value(s, "shieldedCargo")));
        Assert.Equal(3, Value(Stats([0x710, 0x710, 0x711]), "crew"));    // the rating stays, and the part's crew value doesn't count
        Assert.Equal(1, Value(Stats([0x710]), "crew"));              // 1.5 is cut
        Assert.Equal(0, Value(Stats([]), "hull"));
    }

    [Fact]
    public void Totals_with_decimals_are_added_up_in_floats_as_the_game_does_before_they_are_cut()
    {
        Game(Part(0x710, "Hab", [], [(Hull, 5.7f), (Stations, 9), (CrewRating, 5.7f), (Cargo, 5.7f), (Shielded, 0.7f)]));
        var s = Stats([.. Enumerable.Repeat(0x710u, 10)]);
        Assert.Equal((58, 57), (Value(s, "hull"), Value(s, "crew")));             // a more exact sum is 56.9999981
        Assert.Equal(57 + 6, Value(s, "totalCargo"));                            // ten times 0.7 is 6.999999 in the game
        Assert.Equal(7, Value(s, "shieldedCargo"), 4);
    }

    [Fact]
    public void The_class_is_the_reactors_and_without_one_the_highest_of_the_parts()
    {
        Game(Part(0x710, "Reactor", [ClassA], [(Reactor, 20)]), Part(0x711, "Engine", [ClassC], [(Thrust, 10)]));
        Assert.Equal("A", Stats([0x711, 0x710]).Class);
        Assert.Equal(70, Stats([0x711, 0x710]).Mobility!.LowBelow);
        Assert.Equal("C", Stats([0x711]).Class);
        Assert.Null(Stats([0x711]).Mobility!.LowBelow);
        // A reactor without a class doesn't take that of another part.
        Game(Part(0x710, "Odd Reactor", [], [(Reactor, 20)]), Part(0x711, "Engine", [ClassC], [(Thrust, 10)]));
        var odd = Stats([0x711, 0x710]);
        Assert.Equal((null, true, null), (odd.Class, odd.HasReactor, odd.Mobility!.LowBelow));
    }

    [Fact]
    public void The_lowest_number_counts_of_every_part_that_has_one_and_the_games_lists_say_for_which_values()
    {
        byte[][] parts = [Part(0x710, "Engine", [], [(Thrust, 10), (TopSpeed, 150), (Reverse, 40)]), Part(0x711, "Slow Wing", [], [(TopSpeed, 100)]), Part(0x712, "Hab", [], [])];
        Game(parts);
        Assert.Equal((100, 40), (Value(Stats([0x710, 0x711, 0x712]), "topSpeed"), Value(Stats([0x710, 0x711]), "reverseSpeed")));

        // Now the lists say something else: speeds are added up, and of the hull's neighbor value, the shield, the lowest counts.
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", [.. parts, Part(0x713, "Shield", [], [(Shield, 50)]), Part(0x714, "Big Shield", [], [(Shield, 80)])]),
            Group("FLST", FormList(0xB7EE, TopSpeed), FormList(0x2900AB, Shield)));
        var s = Stats([0x710, 0x711, 0x713, 0x714]);
        Assert.Equal((250, 50), (Value(s, "topSpeed"), Value(s, "shieldHealth")));
    }

    [Fact]
    public void A_ship_gets_its_jump_range_mobility_and_landing_check_from_its_parts()
    {
        Game(Part(0x710, "Engine", [], [(Thrust, 10), (Turning, 1000), (EnginePower, 4.9f), (Mass, 500)]), Part(0x711, "Grav Drive", [], [(Grav, 20), (Mass, 300)]),
             Part(0x712, "Gear", [], [(Lander, 2.5f), (Mass, 200)]), Part(0x713, "Reactor", [ClassC], [(Reactor, 10)]));
        var s = Stats([0x710, 0x711, 0x712, 0x713]);
        Assert.Equal(new(1, 17, 17, false), s.Jump);
        Assert.Equal(new(11, 45, true), s.Mobility);                 // 1000 times 4.9, not 4, turns at 0.309
        Assert.Equal((2.5, false), (s.Landing!.Rating, s.Landing.Enough));
        Assert.Empty(s.Missing);
    }

    [Fact]
    public void A_mods_hab_that_adds_grav_jump_thrust_is_not_a_second_grav_drive()
    {
        // As TN's Hab Tweaks does it: the drive is in the menu's category for drives, and the hab only adds to the thrust.
        WritePlugin(dir, "Starfield.esm", 0x1, [],
            Group("GBFM", Part(0x710, "Drive Fore", [], [(Grav, 20), (Mass, 500)]), Part(0x711, "Drive Aft", [], [(Grav, 20), (Mass, 500)]), Part(0x712, "Engineering Hab", [], [(Mass, 500)]),
                Part(0x713, "Old Ship's Drive", [], [(Grav, 20), (Mass, 500)])),
            Group("FLST", FormList(0x720, 0x710, 0x711)), Group("COBJ", MenuEntry(0x730, 0x720, DriveMenu, OtherFilter), MenuEntry(0x731, 0x712, HabMenu, DriveMenu)));
        WritePlugin(dir, "MadeUpHabs.esm", 0x1, ["Starfield.esm"], Group("GBFM", Part(0x712, "Engineering Hab", [], [(Grav, 2), (Mass, 500)])));
        List<(string, string)> order = [("Starfield.esm", "full"), ("MadeUpHabs.esm", "full")];
        Assert.Equal(new(1, 19, 19, false), Stats(order, [0x712, 0x710]).Jump);       // the hab's thrust counts: without it, 17
        Assert.Equal(new(2, null, 0, false), Stats(order, [0x712, 0x710, 0x711]).Jump);
        Assert.Equal(new(1, 19, 19, false), Stats(order, [0x712, 0x713]).Jump);       // a drive that the menu doesn't offer
        Assert.Equal(new(0, 0, 0, false), Stats([0x712]).Jump);
        Assert.Equal([1], Stats(order, [0x712, 0x710]).PartsIn(ShipStats.GravDriveCategory).Select(p => p.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mods_parts_in_a_list_of_the_game_have_the_lists_category(bool thirdPlugin)
    {
        // As a real patch adds reactors to the game's list of variants. No part of the ship is from Starfield.esm, and what makes the
        // list is in Starfield.esm or in a third plugin, which doesn't know the mod.
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x710, "Drive", [], [(Grav, 20)])), Group("FLST", FormList(0x720, 0x710)),
            Group("COBJ", MenuEntry(0x730, thirdPlugin ? 0x7FFu : 0x720, DriveMenu)));
        WritePlugin(dir, "MadeUpMenu.esm", 0x1, ["Starfield.esm"], Group("COBJ", MenuEntry(0x01000930, thirdPlugin ? 0x720u : 0x7FF, DriveMenu)));
        WritePlugin(dir, "MadeUpDrives.esm", 0x1, ["Starfield.esm"],
            Group("GBFM", Part(0x01000901, "Mod Drive", [], [(Grav, 20), (Mass, 1000)])), Group("FLST", FormList(0x720, 0x710, 0x01000901)));
        var game = new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("MadeUpDrives.esm", "full"), ("MadeUpMenu.esm", "full")] };
        Assert.Equal(2, new ShipStats(ShipStatTests.Ship([null, null, null], ("MadeUpDrives.esm", 0x901), ("MadeUpDrives.esm", 0x901)), game).Jump!.GravDrives);
    }

    [Fact]
    public void A_later_plugin_can_move_a_part_to_another_category()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x710, "Drive", [], [(Grav, 20), (Mass, 1000)])), Group("COBJ", MenuEntry(0x730, 0x710, DriveMenu)));
        WritePlugin(dir, "MadeUpMenu.esm", 0x1, ["Starfield.esm"], Group("COBJ", MenuEntry(0x730, 0x710, HabMenu)));
        Assert.Equal(2, Stats([0x710, 0x710]).Jump!.GravDrives);
        Assert.Empty(Stats([("Starfield.esm", "full"), ("MadeUpMenu.esm", "full")], [0x710, 0x710]).PartsIn(ShipStats.GravDriveCategory));
    }

    [Fact]
    public void The_class_is_not_that_of_a_mods_hab_that_adds_reactor_power()
    {
        byte[][] parts = [Part(0x710, "Computer Core", [], [(Reactor, 2)]), Part(0x711, "Reactor", [ClassC], [(Reactor, 30)]), Part(0x712, "Big Core", [ClassA], [(Reactor, 40)])];
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", parts), Group("COBJ", MenuEntry(0x730, 0x710, HabMenu), MenuEntry(0x731, 0x711, ReactorMenu)));
        Assert.Equal("C", Stats([0x710, 0x712, 0x711]).Class);
        Game(parts);                                                                  // a reactor that the menu doesn't offer
        Assert.Equal("C", Stats([0x710, 0x711]).Class);
    }

    [Fact]
    public void An_engine_with_turning_rates_of_its_own_has_no_mobility_but_is_counted()
    {
        Game(Part(0x710, "Odd Engine", [], [(OwnPitch, 0.01f), (EnginePower, 3), (Mass, 500)]), Part(0x711, "Grav Drive", [], [(Grav, 20), (Mass, 500)]));
        var s = Stats([0x710, 0x711]);
        Assert.Null(s.Mobility);
        Assert.Contains("turning rates of its own", s.Missing["mobility"]);
        Assert.Single(s.Missing);
        Assert.Equal((17, 1), (s.Jump!.LightYears, s.Engines));
    }

    [Fact]
    public void Without_every_part_the_ship_builders_numbers_are_not_worked_out()
    {
        Game(Part(0x710, "Grav Drive", [], [(Grav, 20), (Mass, 500)]));
        var s = Stats([0x710, 0x7AA]);
        Assert.Equal((null, null, null), (s.Jump, s.Mobility, s.Landing));
        Assert.Equal(["jumpRange", "mobility", "landing"], s.Missing.Keys);
        Assert.All(s.Missing.Values, why => Assert.Equal("a part wasn't found", why));
    }

    [Fact]
    public void Modules_add_first_and_then_take_their_percentages_of_the_whole()
    {
        Game(Part(0x710, "Engine", [], [(Mass, 1000), (Hull, 100), (Reactor, 20), (Shield, 100), (TopSpeed, 100), (Thrust, 10), (Turning, 2000), (EnginePower, 4)]),
             Part(0x711, "Grav Drive", [], [(Grav, 20), (Lander, 5)]));
        ModulePlugin([Effect(0x02000921, Mass, lowers: true), Effect(0x02000922, Mass), Effect(0x02000923, Reactor), Effect(0x02000924, Hull, kind: 34), Effect(0x02000925, ModuleShield), Effect(0x02000926, TopSpeed)],
            [(0x02000921, 0.2f, 1, false)], [(0x02000922, 200, 0, false), (0x02000921, 0.1f, 1, false)],
            [(0x02000923, 1, 0, false), (0x02000924, 0.5f, 1, false), (0x02000925, 0.1f, 1, false), (0x02000926, 5, 0, false)]);
        var s = Stats([0x710, 0x711], 0x901, 0x902, 0x903);
        Assert.Equal((1000 + 200) * (1 - 0.2 - 0.1), Value(s, "mass"), 3);
        Assert.Equal((21, 151), (Value(s, "reactorPower"), Value(s, "hull")));    // half of 101 is cut to 50
        Assert.Equal(110, Value(s, "shieldHealth"), 3);
        Assert.Equal(105, Value(s, "topSpeed"));
        // The landing check and the ship builder's jump range leave the mass change out; mobility and the ship itself have it.
        Assert.Equal((5, 5, true), (s.Landing!.Needed, s.Landing.Rating, s.Landing.Enough));
        Assert.Equal((18, 17), (s.Jump!.LightYears, s.Jump.InShipBuilder));
        Assert.Equal(Rules.TurnRate(8000, 840, null), s.Mobility);
        Assert.NotEqual(Rules.TurnRate(8000, 1000, null), s.Mobility);
        Assert.Equal([1, 2, 4], s.Modules.Select(m => m.Effects.Count));
        Assert.All(s.Modules, m => Assert.False(m.DoesMore));
    }

    [Fact]
    public void Mobility_takes_the_engines_own_power_whatever_a_module_does_to_it()
    {
        Game(Part(0x710, "Engine", [], [(Mass, 1000), (Thrust, 10), (Turning, 2000), (EnginePower, 4)]));
        ModulePlugin([Effect(0x02000921, EnginePower)], [(0x02000921, 1, 0, false)], [(0x02000921, 1, 0, true)]);
        var s = Stats([0x710], 0x901);
        Assert.Equal((5, 48), (Value(s, "engineMaxPower"), s.Mobility!.Value));
        // One that isn't understood can't change it either, so the mobility is still shown.
        s = Stats([0x710], 0x902);
        Assert.Equal((4, 48), (Value(s, "engineMaxPower"), s.Mobility!.Value));
        Assert.Single(s.NotUnderstood);
    }

    [Fact]
    public void Of_modules_with_one_group_only_the_strongest_counts()
    {
        Game(Part(0x710, "Hab", [], [(Mass, 1000)]));
        ModulePlugin([Effect(0x02000921, Mass, lowers: true, group: 0x99), Effect(0x02000922, Mass, lowers: true, group: 0x99), Effect(0x02000923, Mass, group: 0x99)],
            [(0x02000921, 0.2f, 1, false)], [(0x02000922, 0.3f, 1, false)], [(0x02000923, 500, 0, false)]);
        foreach (uint[] order in new uint[][] { [0x901, 0x902], [0x902, 0x901] })
        {
            var s = Stats([0x710], order);
            Assert.Equal(700, Value(s, "mass"), 3);
            Assert.Equal(EffectUse.Replaced, s.Modules.Single(m => m.Part.Form.LocalId == 0x901).Effects[0].Use);
        }
        // One in percent takes the place of one that adds, whatever their sizes; the other way round the bigger number counts.
        Assert.Equal(800, Value(Stats([0x710], 0x903, 0x901), "mass"), 3);
        Assert.Equal(1500, Value(Stats([0x710], 0x901, 0x903), "mass"), 3);
    }

    [Fact]
    public void An_effect_that_is_not_understood_is_named_and_stops_the_numbers_it_could_change()
    {
        Game(Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20), (Cargo, 100)]));
        ModulePlugin([Effect(0x02000921, Mass), Effect(0x02000922, Cargo), Effect(0x02000923, Mass, kind: 1), Effect(0x02000924, 0, kind: 1), Effect(0x02000925, Mass, noSize: true), Effect(0x02000926, Grav)],
            [(0x02000921, 0.2f, 1, true)], [(0x02000922, 50, 0, false)], [(0x02000923, 5, 0, false)], [(0x02000921, 5, 2, false)], [(0x02000929, 5, 0, false)],
            [(0x02000924, 5, 0, false), (0x02000925, 5, 0, false)], [(0x02000926, 5, 0, false)]);
        foreach (uint module in new uint[] { 0x901, 0x903, 0x904, 0x905 })        // a condition, another kind, an unknown way to count, no record
        {
            var s = Stats([0x710], module);
            Assert.Single(s.NotUnderstood);
            Assert.Equal(1000, Value(s, "mass"));
            Assert.Equal((null, null), (s.Jump, s.Mobility));
            Assert.Equal(["jumpRange", "mobility"], s.Missing.Keys);
            Assert.All(s.Missing.Values, why => Assert.Equal("an equipment module has an effect that isn't counted", why));
            Assert.Equal(5, s.Landing!.Needed);                                   // it takes the parts' own mass, whatever a module does
        }
        // The grav jump thrust has a part in the jump range alone.
        var thrust = Stats([0x710], 0x907);
        Assert.Equal((null, "jumpRange"), (thrust.Jump, Assert.Single(thrust.Missing).Key));
        // The ship builder doesn't count a cargo effect, and cargo has no part in the formulas.
        var cargo = Stats([0x710], 0x902);
        Assert.Equal((100, 17), (Value(cargo, "cargo"), cargo.Jump!.LightYears));
        Assert.Equal("cargo", Assert.Single(cargo.NotUnderstood).Effect.Statistic!.Key);
        // A script, and an effect whose size doesn't count, change none of the numbers.
        var other = Stats([0x710], 0x906);
        Assert.Empty(other.NotUnderstood);
        Assert.True(Assert.Single(other.Modules).DoesMore);
        Assert.Equal((1000, 17), (Value(other, "mass"), other.Jump!.LightYears));
    }

    [Fact]
    public void Settings_come_from_the_plugins_and_the_last_one_loaded_wins()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20), (Lander, 5)])),
            Group("GMST", Setting(0x801, "fSpaceshipJumpDistanceMultiplier", 2.7f), Setting(0x802, "fSpaceshipGravJumpMaxDistance", 9.199f)));
        // One overrides the game's record, and one has a record of its own with the setting's name.
        WritePlugin(dir, "First.esm", 0x1, ["Starfield.esm"], Group("GMST", Setting(0x801, "fSpaceshipJumpDistanceMultiplier", 5)));
        WritePlugin(dir, "Second.esm", 0x1, ["Starfield.esm"], Group("GMST", Setting(0x01000801, "fSpaceshipJumpDistanceMultiplier", 4), Setting(0x01000802, "fSpaceshipBuilderLanderRatingMassMult", 0.01f)));
        List<(string, string)> order = [("Starfield.esm", "full"), ("First.esm", "full"), ("Second.esm", "full")];

        Assert.Empty(Stats(order[..1], [0x710]).ChangedSettings);
        Assert.Equal(30, Stats(order[..2], [0x710]).Jump!.LightYears);
        var s = Stats(order, [0x710]);
        Assert.Equal((26, 10), (s.Jump!.LightYears, s.Landing!.Needed));
        Assert.Equal([("fSpaceshipJumpDistanceMultiplier", 4f, "Second.esm"), ("fSpaceshipBuilderLanderRatingMassMult", 0.01f, "Second.esm")],
            s.ChangedSettings.Select(c => (c.Name, c.Setting.Value, c.Setting.Plugin)));

        // The game's own plugin isn't named, also when an update gives a setting another value than this reader knows.
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)])), Group("GMST", Setting(0x801, "fSpaceshipJumpDistanceMultiplier", 5)));
        Assert.Empty(Stats(order[..1], [0x710]).ChangedSettings);
    }

    [Fact]
    public void A_plugin_that_repeats_the_games_setting_is_named_because_another_may_win_instead()
    {
        const string name = "fSpaceshipJumpDistanceMultiplier";
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)])), Group("GMST", Setting(0x801, name, 2.7f)));
        WritePlugin(dir, "Full.esm", 0x1, ["Starfield.esm"], Group("GMST", Setting(0x801, name, 5)));
        WritePlugin(dir, "Light.esm", 0x101, ["Starfield.esm"], Group("GMST", Setting(0x801, name, 2.7f)));
        var s = Stats([("Starfield.esm", "full"), ("Full.esm", "full"), ("Light.esm", "light")], [0x710]);
        Assert.Equal(17, s.Jump!.LightYears);                                     // 30 if Full.esm loads last
        var (_, setting) = Assert.Single(s.ChangedSettings);
        Assert.Equal((2.7f, "Light.esm", "Full.esm"), (setting.Value, setting.Plugin, Assert.Single(setting.MayAlsoWin)));
    }

    [Fact]
    public void The_games_lists_count_for_hull_crew_and_cargo_too_but_not_for_the_formulas()
    {
        Game(Part(0x710, "Hab", [], [(Hull, 10), (Stations, 2), (CrewRating, 5), (Cargo, 100), (Shielded, 20), (Mass, 400), (Grav, 20), (Lander, 3)]),
             Part(0x711, "Big Hab", [], [(Hull, 30), (Stations, 4), (CrewRating, 5), (Cargo, 300), (Shielded, 60), (Mass, 600)]));
        var s = Stats([0x710, 0x711]);
        Assert.Equal((41, 6, 480), (Value(s, "hull"), Value(s, "crew"), Value(s, "totalCargo")));
        WritePlugin(dir, "MadeUpRules.esm", 0x1, ["Starfield.esm"], Group("FLST", FormList(0x2900AB, Hull, Stations, Cargo, Shielded, Mass, Grav, Lander)));
        s = Stats([("Starfield.esm", "full"), ("MadeUpRules.esm", "full")], [0x710, 0x711]);
        Assert.Equal((11, 2, 120, 20, 400), (Value(s, "hull"), Value(s, "crew"), Value(s, "totalCargo"), s.Whole(ShipStats.ShieldedCargo), Value(s, "mass")));
        Assert.Equal((17, 5, 3), (s.Jump!.LightYears, s.Landing!.Needed, s.Landing.Rating));      // for a mass of 1000
    }

    [Fact]
    public void An_effect_that_lasts_for_a_time_or_has_to_be_set_off_is_not_counted()
    {
        Game(Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)]));
        foreach (var (cast, seconds, mass) in new[] { ((byte)0, 0u, 700), ((byte)0, 10u, 1000), ((byte)1, 0u, 1000) })
        {
            WritePlugin(dir, Modules, 0x1, ["Starfield.esm", "SFBGS00D.esm"], Group("GBFM", Part(0x02000901, "Module", [], [], 0x02000911)),
                Group("ENCH", Enchantment(0x02000911, cast, seconds, (0x02000921, 0.3f, 1, false))), Group("MGEF", Effect(0x02000921, Mass, lowers: true)));
            var s = Stats([0x710], 0x901);
            Assert.Equal(mass, Value(s, "mass"), 3);
            Assert.Equal(mass == 1000, s.NotUnderstood.Any());
            Assert.Equal(mass == 1000, s.Missing.ContainsKey("jumpRange"));
        }
    }

    [Fact]
    public void An_effect_on_the_crew_stations_is_not_called_one_on_the_crew()
    {
        Game(Part(0x710, "Hab", [], [(Stations, 2), (CrewRating, 1)]));
        ModulePlugin([Effect(0x02000921, Stations), Effect(0x02000922, Cargo)], [(0x02000921, 1, 0, false), (0x02000922, 5, 0, false)]);
        Assert.Equal(["crewStations", "cargo"], Stats([0x710], 0x901).NotUnderstood.Select(x => x.Effect.Statistic!.Key));
    }

    [Fact]
    public void A_number_that_is_not_finite_is_left_out_and_hides_the_results_that_need_it()
    {
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity })
        {
            Game(Part(0x710, "Hab", [], [(Shield, bad), (Hull, 100), (Mass, 400)]), Part(0x711, "Drive", [], [(Mass, 600), (Grav, 20)]));
            var s = Stats([0x710, 0x711]);
            Assert.Equal((1000, 101, 0), (Value(s, "mass"), Value(s, "hull"), Value(s, "shieldHealth")));
            Assert.Equal(["Starfield.esm:710"], s.Unusable);
            Assert.Equal(["jumpRange", "mobility", "landing"], s.Missing.Keys);
            Assert.All(s.Missing.Values, why => Assert.Equal("a part or a setting has a number that can't be used", why));

            // The same for a setting, and for the size of a module's effect.
            WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x711, "Drive", [], [(Mass, 600), (Grav, 20)])), Group("GMST", Setting(0x801, "fSpaceshipGravJumpMaxDistance", bad)));
            s = Stats([0x711]);
            Assert.Equal(["fSpaceshipGravJumpMaxDistance"], s.Unusable);
            Assert.Equal(3, s.Missing.Count);
            Game(Part(0x711, "Drive", [], [(Mass, 600), (Grav, 20)]));
            ModulePlugin([Effect(0x02000921, Mass)], [(0x02000921, bad, 0, false)]);
            s = Stats([0x711], 0x901);
            Assert.Equal((600, "mass"), (Value(s, "mass"), Assert.Single(s.NotUnderstood).Effect.Statistic!.Key));
            Assert.Equal(["jumpRange", "mobility"], s.Missing.Keys);
        }
    }

    [Fact]
    public void Hull_cargo_and_crew_of_billions_are_shown_as_they_are()
    {
        Game(Part(0x710, "Hab", [], [(Hull, 3e9f), (Cargo, 3e9f), (Shielded, 3e9f), (Stations, 4e9f), (CrewRating, 5e9f)]));
        ModulePlugin([Effect(0x02000921, Hull)], [(0x02000921, 0.5f, 1, false)]);
        var s = Stats([0x710]);
        Assert.Equal((3000000001, 6e9, 4e9), (Value(s, "hull"), Value(s, "totalCargo"), Value(s, "crew")));
        Assert.Equal(4500000001, Value(Stats([0x710], 0x901), "hull"));
    }

    [Fact]
    public void A_setting_is_found_by_its_name_whatever_the_masters_of_its_plugin()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)])));
        // Its master is gone, and its record counts one more master than its header lists.
        WritePlugin(dir, "Patch.esm", 0x1, ["Gone.esm"], Group("GMST", Setting(0x05000801, "fSpaceshipJumpDistanceMultiplier", 4)));
        var game = new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("Patch.esm", "full")] };
        var s = new ShipStats(ShipStatTests.Ship([null, null, null], ("Starfield.esm", 0x710)), game);
        Assert.Equal((26, "Patch.esm"), (s.Jump!.LightYears, Assert.Single(s.ChangedSettings).Setting.Plugin));
        Assert.Empty(game.Warnings);
    }

    [Fact]
    public void A_percentage_of_a_big_mass_has_no_stray_decimals()
    {
        Game(Part(0x710, "Hab", [], [(Mass, 5000)]), Part(0x711, "Big Hab", [], [(Mass, 20000)]), Part(0x712, "Odd Hab", [], [(Mass, 2693.6f)]));
        ModulePlugin([Effect(0x02000921, Mass, lowers: true)], [(0x02000921, 0.3f, 1, false)], [(0x02000921, 0.2f, 1, false)]);
        Assert.Equal((3500, 16000, 2693.6), (Value(Stats([0x710], 0x901), "mass"), Value(Stats([0x711], 0x902), "mass"), Value(Stats([0x712]), "mass")));
    }

    [Fact]
    public void A_magic_effect_with_a_condition_or_another_target_is_not_counted()
    {
        Game(Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)]));
        byte[] plain = Effect(0x02000921, Mass, lowers: true)[24..];
        byte[] Changed(int at, byte value) { var d = plain.ToArray(); d[d.Length - 136 + at] = value; return d; }
        foreach (var (body, counts) in new[] { (plain, true), ([.. plain, .. Sub("CTDA", new byte[32])], false), (Changed(100, 1), false), (Changed(101, 1), false), (Changed(64, 9), false), (Changed(108, 0x08), false) })
        {
            ModulePlugin([Record("MGEF", 0x02000921, body)], [(0x02000921, 0.2f, 1, false)]);
            var s = Stats([0x710], 0x901);
            Assert.Equal((counts ? 800 : 1000, !counts), (Value(s, "mass"), s.NotUnderstood.Any()));
        }
    }

    [Fact]
    public void A_partial_override_keeps_what_it_leaves_out_of_an_enchantment()
    {
        Game(Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)]));
        void Two(byte cast, byte[] partial)
        {
            WritePlugin(dir, Modules, 0x1, ["Starfield.esm", "SFBGS00D.esm"], Group("GBFM", Part(0x02000901, "Module", [], [], 0x02000911)),
                Group("ENCH", Enchantment(0x02000911, cast, 0, (0x02000921, 0.3f, 1, false))), Group("MGEF", Effect(0x02000921, Mass, lowers: true)));
            WritePlugin(dir, "Partial.esm", 0x1, ["Starfield.esm", "SFBGS00D.esm", Modules], Group("ENCH", Record("ENCH", 0x02000911, partial, flags: 0x4000)));
        }
        double MassNow() => Value(Stats([("Starfield.esm", "full"), (Modules, "full"), ("Partial.esm", "full")], [0x710], 0x901), "mass");
        byte[] size = [.. Sub("EFID", U32(0x02000921)), .. Sub("EFIT", new Writer().F32(0.5f).U32(0).U32(0).ToArray()), .. Sub("EFIF", U32(1))];
        Two(0, size);
        Assert.Equal(500, MassNow());
        Two(1, size);                                                              // something still has to set it off
        Assert.Equal(1000, MassNow());
        Two(0, Sub("ENIT", [.. new byte[8], 1, .. new byte[18]]));                 // now something has to
        Assert.Equal(1000, MassNow());
        Two(0, Sub("ENIT", [.. new byte[13], 1, .. new byte[13]]));                // now it works on something else
        Assert.Equal(1000, MassNow());

        // A part's number that can't be used stays so under a partial override without numbers, and not under one that has them.
        Game(Part(0x710, "Hab", [], [(Mass, float.NaN)]));
        foreach (bool numbers in new[] { false, true })
        {
            byte[] sheet = numbers ? ShipStatTests.Part("Hab", [], [(Mass, 5)]) : Sub("EDID", Z("Hab"));
            WritePlugin(dir, "Partial.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, sheet, flags: 0x4000)));
            Assert.Equal(numbers ? 0 : 1, Stats([("Starfield.esm", "full"), ("Partial.esm", "full")], [0x710]).Unusable.Count);
        }
    }

    [Fact]
    public void Overrides_of_module_effects_and_of_the_lists_are_named_as_those_of_parts_are()
    {
        Game(Part(0x710, "Drive", [], [(Mass, 1000), (Grav, 20)]));
        ModulePlugin([Effect(0x02000921, Mass, lowers: true)], [(0x02000921, 0.2f, 1, false)]);
        WritePlugin(dir, "Other.esm", 0x1, ["Starfield.esm", "SFBGS00D.esm", Modules], Group("ENCH", Enchantment(0x02000911, (0x02000921, 0.5f, 1, false))),
            Group("MGEF", Effect(0x02000921, Mass, lowers: true)), Group("FLST", FormList(0x2900AB, TopSpeed)));
        var s = Stats([("Starfield.esm", "full"), (Modules, "full"), ("Other.esm", "full")], [0x710], 0x901);
        Assert.Equal(500, Value(s, "mass"));
        Assert.Equal([0x911u, 0x921u, 0x2900ABu], s.Changed.Select(c => c.Key.LocalId));
        Assert.All(s.Changed, c => Assert.Equal("Other.esm", c.Record.ChangedBy));
    }

    // ---- the command, on the ship the README shows ----

    /// <summary>The made-up save of the README's ship examples.</summary>
    internal static FakeSave ReadmeSave()
    {
        var objects = Objects();
        uint[] none = [uint.MaxValue, uint.MaxValue, uint.MaxValue];
        return new()
        {
            Full = ["Starfield.esm", "Made-Up-Full.esm", "SFBGS00D.esm"],
            FormIds = [0x01000900, 0xFE000801, 0xFD000802, 0x01000901, 0x01000902],
            Groups = [(8, 1), (0, (uint)objects.Count + 1)],
            Records =
            [
                ShipTests.QuestRecord(0x174A2, (16, 2, 0x812), (18, 2, 0x812), (18, 1, 0x901), (18, 2, 0x813)),
                ShipTests.CreatedShip(0x813, 0x800, 0x80008000), .. objects,
            ],
            ScriptData = ShipTests.ScriptData(["ArmillaryScript"], (0, 0)),
            ShipLists = Lists(
                Ship(2, 0x812, "Paper Kite", [1, uint.MaxValue, uint.MaxValue], CustomShipTests.Part(1, 0x710, 0, 5), CustomShipTests.Part(1, 0x713, 1), CustomShipTests.Part(1, 0x714, 2),
                    CustomShipTests.Part(1, 0x711, -0.001f), CustomShipTests.Part(1, 0x712, 4), CustomShipTests.Part(1, 0x716, 5), CustomShipTests.Part(1, 0x717, 6),
                    CustomShipTests.Part(0, 4, 7), CustomShipTests.Part(0, 5, 8)),
                Ship(2, 0x813, "Tin Heron", none, CustomShipTests.Part(0, 2, 0), CustomShipTests.Part(0, 3, 1)),
                Ship(2, 0x820, "Sold One", none, CustomShipTests.Part(1, 0x710, 0))),
            ShipCells = Cells(1, (2, 0x812, 2, Cell, true), (2, 0x813, 2, OtherCell, false)),
            Fleet = Fleet(1, (2, 0x812), (2, 0x812), (1, 0x901), (2, 0x813)),
        };
    }

    /// <summary>The Data folder that goes with it: parts with every number the ship builder needs, and two modules.</summary>
    internal static void ReadmePlugins(string dir)
    {
        ShipStatTests.Plugins(dir);
        const uint gun = 0x720, power = 0x21961F;
        WritePlugin(dir, "Starfield.esm", 0x1, [],
            Group("GBFM",
                Record("GBFM", 0x710, ShipStatTests.Part("Made-Up Cockpit", [ClassA], [(Hull, 100), (Mass, 20.5f), (Stations, 2), (CrewRating, 3.5f), (Cargo, 200), (Shielded, 40)])),
                Record("GBFM", 0x711, ShipStatTests.Part("Slow Engine", [ClassB], [(Mass, 50), (Thrust, 1000), (Turning, 300), (EnginePower, 3), (TopSpeed, 130), (Reverse, 32)])),
                Record("GBFM", 0x712, ShipStatTests.Part("Fast Engine", [ClassA], [(Mass, 40), (Thrust, 900), (Turning, 300), (EnginePower, 3), (TopSpeed, 150), (Reverse, 35)])),
                Record("GBFM", 0x713, ShipStatTests.Part("Turret Fore", [ClassA], [(Mass, 5), (power, 3)], gun)),
                Record("GBFM", 0x714, ShipStatTests.Part("Turret Aft", [ClassA], [(Mass, 5), (power, 3)], gun)),
                Record("GBFM", 0x716, ShipStatTests.Part("Made-Up Reactor", [ClassB], [(Mass, 34.5f), (Reactor, 20)])),
                Record("GBFM", 0x717, ShipStatTests.Part("Grav Drive with Gear", [ClassA], [(Mass, 45), (Grav, 15), (Lander, 2)]))),
            Group("WEAP", Record("WEAP", gun, ShipStatTests.Weapon("Made-Up Turret Gun", 22, 11))));
        WritePlugin(dir, "SFBGS00D.esm", 0x1, ["Starfield.esm"]);
        WritePlugin(dir, "Made-Up-Full.esm", 0x1, ["Starfield.esm", "SFBGS00D.esm"],
            Group("GBFM", Part(0x02000901, "Hollow Rivets", [], [], 0x02000911), Part(0x02000902, "Lucky Horseshoe", [], [(0x0108AA92, 1)])),
            Group("ENCH", Enchantment(0x02000911, (0x02000921, 0.1f, 1, false))), Group("MGEF", Effect(0x02000921, Mass, lowers: true)));
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"]);
    }

    (int Code, string Out, string Err) Run(params string[] options)
    {
        saves.Add(ToolRunner.WriteSfs(ReadmeSave().Build()));
        var r = ToolRunner.Run(output, ["ship", saves[^1], "--ship", "Paper Kite", "--data", dir, .. options]);
        return (r.Code, r.Out.Replace("\r", ""), r.Err.Replace("\r", ""));
    }

    [Fact]
    public void Ship_prints_the_ship_builders_numbers_and_the_modules()
    {
        ReadmePlugins(dir);
        var (code, text, err) = Run();
        Assert.Equal((0, ""), (code, err));
        Assert.Contains("    class                      B\n    hull                       101\n    mass                       180\n", text);
        Assert.Contains("    cargo                      240, 40 of it shielded\n", text);
        Assert.Contains("    crew                       2, the lower of crew stations 2 and crew rating 3\n", text);
        Assert.Contains("    jump range                 23 light years (22 in the ship builder, which leaves out what modules do to the mass)\n", text);
        Assert.Contains("    mobility                   71 of 100 (below 60 is low for class B)\n", text);
        Assert.Contains("    landing gear               enough: rating 2, 1 needed\n", text);
        Assert.Contains("    reverse speed              32\n", text);
        Assert.Contains("  Equipment modules\n    Hollow Rivets              mass -10%\n    not in these numbers, because they work in another way: Lucky Horseshoe\n", text);
        Assert.Contains("Note: parts of the ship have different speed or boost ratings. Of each rating, the game takes the lowest.\n", text);
    }

    [Fact]
    public void Ship_says_when_a_ship_is_too_heavy_turns_slowly_or_has_two_grav_drives()
    {
        ReadmePlugins(dir);
        void Override(params (uint, float)[] cockpit) => WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GBFM", Part(0x710, "Made-Up Cockpit", [], cockpit)));
        Override((Mass, 800));
        string text = Run().Out;
        Assert.Contains("    jump range                 13 light years in the ship builder: too heavy to grav jump without skills (it leaves out what modules do to the mass)\n", text);
        Assert.Contains("    mobility                   0 of 100, low (below 60 is low for class B)\n", text);
        Assert.Contains("    landing gear               not enough: rating 2, 4.8975 needed\n", text);
        // The mass is 0.005 over what the gear can carry, too little for the decimals shown.
        Override((Mass, 220.505f));
        Assert.Contains("    landing gear               not enough: rating 2, just over 2 needed\n", Run().Out);
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GBFM", Part(0x710, "Made-Up Cockpit", [], [(Grav, 15)])),
            Group("COBJ", MenuEntry(0x01000830, 0x710, DriveMenu), MenuEntry(0x01000831, 0x717, DriveMenu)));
        Assert.Contains("    jump range                 0 light years in the ship builder, because the ship has 2 grav drives\n", Run().Out);
    }

    [Fact]
    public void Ship_cuts_the_shielded_cargo_like_the_total_and_says_when_a_module_has_no_effect()
    {
        ReadmePlugins(dir);
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GBFM", Part(0x710, "Made-Up Cockpit", [], [(Cargo, 100), (Shielded, 40.5f)])));
        WritePlugin(dir, "Made-Up-Full.esm", 0x1, ["Starfield.esm", "SFBGS00D.esm"],
            Group("GBFM", Part(0x02000901, "Hollow Rivets", [], [], 0x02000911), Part(0x02000902, "Lucky Horseshoe", [], [(0x0108AA92, 1)])), Group("ENCH", Enchantment(0x02000911)));
        string text = Run().Out;
        Assert.Contains("    cargo                      140, 40 of it shielded\n", text);
        Assert.Contains("    not in these numbers, because their records name no effect: Hollow Rivets\n", text);
        Assert.Contains("    not in these numbers, because they work in another way: Lucky Horseshoe\n", text);
    }

    [Fact]
    public void Ship_shows_no_statistics_when_the_numbers_are_too_big_to_add_up_and_still_writes_json()
    {
        ReadmePlugins(dir);
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GBFM", Part(0x710, "Made-Up Cockpit", [], [(Mass, 3e38f)]), Part(0x711, "Slow Engine", [], [(Mass, 3e38f)])));
        var (code, text, err) = Run("--json");
        Assert.Equal((1, JsonValueKind.Null), (code, JsonDocument.Parse(text).RootElement.GetProperty("ship").GetProperty("statistics").ValueKind));
        Assert.Contains("warning: the statistics aren't shown: a mod has numbers that are too big to add up\n", err);
        Assert.Contains("the statistics aren't shown: a mod has numbers that are too big to add up", JsonDocument.Parse(text).RootElement.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        Assert.Contains("Statistics      not shown (see the warning)\n", Run().Out);
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GMST", Setting(0x01000931, "fSpaceshipBuilderLanderRatingMassMult", 3e38f)));
        Assert.Equal(1, Run("--json").Code);
    }

    [Fact]
    public void Ship_names_a_part_with_a_number_that_cannot_be_used_and_a_module_whose_place_another_takes()
    {
        ReadmePlugins(dir);
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GBFM", Part(0x710, "Made-Up Cockpit", [], [(Mass, float.NaN)])));
        WritePlugin(dir, "Made-Up-Full.esm", 0x1, ["Starfield.esm", "SFBGS00D.esm"],
            Group("GBFM", Part(0x02000901, "Hollow Rivets", [], [], 0x02000911), Part(0x02000902, "Lucky Horseshoe", [], [], 0x02000911)),
            Group("ENCH", Enchantment(0x02000911, (0x02000921, 0.1f, 1, false))), Group("MGEF", Effect(0x02000921, Mass, lowers: true, group: 0x99)));
        var (code, text, err) = Run();
        Assert.Equal(1, code);
        Assert.Contains("warning: a number in Starfield.esm:710 can't be used, because it names a curve table or isn't finite, so the statistics can be off\n", err);
        Assert.Contains("    landing gear               not shown: a part or a setting has a number that can't be used; the parts that were read give a rating of 2\n", text);
        Assert.Contains("    Hollow Rivets              mass -10% (not counted: the game takes only one module of this kind)\n    Lucky Horseshoe            mass -10%\n", text);
    }

    [Fact]
    public void Ship_json_has_the_ship_builders_numbers()
    {
        ReadmePlugins(dir);
        var s = JsonDocument.Parse(Run("--json").Out).RootElement.GetProperty("ship").GetProperty("statistics");
        var jump = s.GetProperty("jumpRange");
        Assert.Equal((23, 22, false, 1), (jump.GetProperty("lightYears").GetInt32(), jump.GetProperty("inShipBuilder").GetInt32(), jump.GetProperty("tooHeavy").GetBoolean(), jump.GetProperty("gravDrives").GetInt32()));
        var mobility = s.GetProperty("mobility");
        Assert.Equal((71, 60, false), (mobility.GetProperty("value").GetInt32(), mobility.GetProperty("lowBelow").GetInt32(), mobility.GetProperty("low").GetBoolean()));
        var landing = s.GetProperty("landing");
        Assert.Equal((2, 1, true), (landing.GetProperty("rating").GetDouble(), landing.GetProperty("needed").GetDouble(), landing.GetProperty("enough").GetBoolean()));
        Assert.Empty(s.GetProperty("missing").EnumerateObject());
        var modules = s.GetProperty("equipmentModules").EnumerateArray().ToList();
        Assert.Equal([7, 8], modules.Select(m => m.GetProperty("part").GetInt32()));
        Assert.Equal([false, true], modules.Select(m => m.GetProperty("doesMore").GetBoolean()));
        var effect = Assert.Single(modules[0].GetProperty("effects").EnumerateArray());
        Assert.Equal(("mass", -0.1, true, true), (effect.GetProperty("statistic").GetString(), effect.GetProperty("change").GetDouble(), effect.GetProperty("percent").GetBoolean(), effect.GetProperty("counted").GetBoolean()));
        var values = s.GetProperty("values");
        Assert.Equal((101, 2, 200, 240, 130), (values.GetProperty("hull").GetInt32(), values.GetProperty("crew").GetInt32(), values.GetProperty("cargo").GetInt32(), values.GetProperty("totalCargo").GetInt32(), values.GetProperty("topSpeed").GetInt32()));
        Assert.Equal((32, 35), (values.GetProperty("reverseSpeed").GetProperty("lowest").GetInt32(), values.GetProperty("reverseSpeed").GetProperty("highest").GetInt32()));
    }

    [Fact]
    public void Ship_json_says_why_a_number_is_missing_and_the_text_keeps_the_landing_gears_rating()
    {
        ReadmePlugins(dir);
        Dictionary<string, string?> Missing() => JsonDocument.Parse(Run("--json").Out).RootElement.GetProperty("ship").GetProperty("statistics").GetProperty("missing")
            .EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GBFM", Part(0x710, "Made-Up Cockpit", [], [(OwnPitch, 1)])));
        Assert.Equal(["mobility"], Missing().Keys);
        Assert.Contains("turning rates of its own", Missing()["mobility"]);

        File.Delete(Path.Combine(dir, "Made-Up-Full.esm"));                       // the modules are gone
        Assert.Equal(["jumpRange", "mobility", "landing"], Missing().Keys);
        Assert.All(Missing().Values, why => Assert.Equal("a part wasn't found", why));
        var (code, text, err) = Run();
        Assert.Equal(1, code);
        Assert.Contains("    mobility                   not shown: a part wasn't found\n", text);
        Assert.Contains("    landing gear               not shown: a part wasn't found; the parts that were read give a rating of 2\n", text);
        Assert.Contains("Every sum can be too low, the class can be wrong, ", err);
    }

    [Fact]
    public void Ship_warns_about_an_effect_it_leaves_out_and_names_a_plugin_that_changes_a_rule()
    {
        ReadmePlugins(dir);
        WritePlugin(dir, "Made-Up-Full.esm", 0x1, ["Starfield.esm", "SFBGS00D.esm"],
            Group("GBFM", Part(0x02000901, "Hollow Rivets", [], [], 0x02000911), Part(0x02000902, "Lucky Horseshoe", [], [(0x0108AA92, 1)])),
            Group("ENCH", Enchantment(0x02000911, (0x02000921, 0.1f, 1, true))), Group("MGEF", Effect(0x02000921, Mass, lowers: true)),
            Group("GMST", Setting(0x02000931, "fSpaceshipBuilderLanderRatingMassMult", 0.00125f)));
        // A light plugin sets it too, and the save doesn't say which of the two loads last.
        WritePlugin(dir, "MadeUpLight1.esm", 0x101, ["Starfield.esm"], Group("GMST", Setting(0x01000931, "fSpaceshipBuilderLanderRatingMassMult", 0.00502f)));
        var (code, text, err) = Run();
        Assert.Equal(1, code);
        Assert.Contains("warning: the equipment module in part 7 has an effect on the mass that this reader can't work out, so the statistics leave it out", err);
        Assert.Contains("    mass                       200\n", text);
        Assert.Contains("    jump range                 not shown: an equipment module has an effect that isn't counted\n", text);
        Assert.Contains("    Hollow Rivets              mass -10% (not counted)\n", text);
        Assert.Contains("Note: 1 record(s) behind the statistics (parts, weapons, module effects or rules of the ship builder) are used as MadeUpLight1.esm has them, a guess: Made-Up-Full.esm may win instead. " +
            "That may change the numbers, or only something else. It sets fSpaceshipBuilderLanderRatingMassMult to 0.00502.\n", text);
    }
}
