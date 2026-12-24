using static SfsReader.Tests.GameDataTests;

namespace SfsReader.Tests;

/// <summary>A ship's statistics from made-up plugins: a full, a light and a medium one with ship parts and weapons. The
/// actor values and keywords are the game's own numbers; every part, weapon and value is invented.</summary>
public sealed class ShipStatTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("sfsreader-shipstats-").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    const uint Hull = 0x2D4, Mass = 0xACDB, EngineForce = 0xACDC, TopSpeed = 0x278988, Reverse = 0x278986, WeaponPower = 0x21961F;
    internal const uint ClassA = 0x26FE57, ClassB = 0x26FE56;

    static byte[] Component(string name, byte[] body) => [.. Sub("BFCB", Z(name)), .. body, .. Sub("BFCE", [])];

    /// <summary>A ship part's record body: name, keywords, property sheet and, for a weapon part, its two links.
    /// Form IDs of the first master are written as they are (index 0).</summary>
    internal static byte[] Part(string name, uint[] keywords, (uint Value, float Number)[] sheet, uint? weapon = null, uint curve = 0)
    {
        var props = new Writer();
        foreach (var (value, number) in sheet) props.U32(value).F32(number).U32(curve);
        var kwda = new Writer();
        foreach (var k in keywords) kwda.U32(k);
        var w = new Writer().Bytes(Sub("EDID", Z("MadeUp" + name.Replace(" ", ""))))
            .Bytes(Component("BGSCrowdComponent_Component", Sub("PRPS", new byte[24])))              // the same subrecord elsewhere
            .Bytes(Component("BGSPropertySheet_Component", Sub("PRPS", props.ToArray())))
            .Bytes(Component("BGSKeywordForm_Component", [.. Sub("KSIZ", U32((uint)keywords.Length)), .. Sub("KWDA", kwda.ToArray())]))
            .Bytes(Component("TESFullName_Component", Sub("FULL", Z(name))));
        if (weapon is uint id)
            w.Bytes(Component("BGSFormLinkData_Component", [.. Sub("ITMC", U32(2)), .. Sub("FLKW", U32(0x179DD)), .. Sub("FLFM", U32(id)),
                                                            .. Sub("FLKW", U32(0x179DE)), .. Sub("FLFM", U32(WeaponPower))]));
        return w.ToArray();
    }

    /// <summary>A weapon's record body.</summary>
    internal static byte[] Weapon(string name, float damage, uint shield, byte firing = 2, params uint[] keywords) =>
    [
        .. Sub("EDID", Z(name)), .. Sub("FULL", Z(name)), .. Sub("KSIZ", U32((uint)keywords.Length)), .. Sub("KWDA", keywords.SelectMany(U32).ToArray()), .. Sub("WAM2", new Writer().U32(0).U32(24).Bytes(new byte[15]).ToArray()), .. Damage(damage),
        .. Sub("DAMA", new Writer().U32(0x1EDE8).U32(shield).U32(0).U32(0x23190).U32(7).U32(0).ToArray()),
        .. Sub("WFIR", new Writer().U8(firing).U8(3).U8(1).Bytes(new byte[18]).F32(4).Bytes(new byte[16]).F32(0.5f).ToArray()),
        .. Sub("QNAM", new Writer().U32(0).F32(6).F32(1).Bytes(new byte[24]).ToArray()),
    ];

    static byte[] Damage(float damage) => Sub("WDMG", new Writer().F32(damage).F32(750).F32(3000).F32(0.5f).F32(2).Bytes(new byte[42]).ToArray());

    /// <summary>Starfield.esm (made up), a light and a medium plugin with one part each, and two that only override.</summary>
    internal static void Plugins(string dir)
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [],
            Group("MISC", Record("MISC", 0x700, Sub("EDID", Z("NotAPart")))),
            Group("GBFM",
                Record("GBFM", 0x710, Part("Made-Up Cockpit", [ClassA], [(Hull, 100), (Mass, 20.5f)])),
                Record("GBFM", 0x711, Part("Slow Engine", [ClassB], [(Mass, 50), (EngineForce, 1000), (TopSpeed, 130), (Reverse, 32)]), compress: true),
                Record("GBFM", 0x712, Part("Fast Engine", [ClassA], [(Mass, 40), (EngineForce, 900), (TopSpeed, 150), (Reverse, 35)])),
                Record("GBFM", 0x713, Part("Turret Fore", [ClassA], [(Mass, 5), (WeaponPower, 3)], 0x720)),
                Record("GBFM", 0x714, Part("Turret Aft", [ClassA], [(Mass, 5), (WeaponPower, 3)], 0x720)),
                Record("GBFM", 0x715, Part("Lost Gun", [ClassA], [(Mass, 5)], 0x7FF))),
            Group("WEAP", Record("WEAP", 0x720, Weapon("Made-Up Turret Gun", 22, 11))));
        WritePlugin(dir, "MadeUpLight0.esm", 0x101, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x01000801, Part("Light Hab", [], [(Hull, 10)]))));
        // Its part links to its own weapon, in the full style; its master list spells the game's plugin in lower case.
        WritePlugin(dir, "MadeUpMedium0.esm", 0x401, ["starfield.esm"], Group("GBFM", Record("GBFM", 0x01000802, Part("Medium Gun", [], [(Hull, 1)], 0x01000803))),
            Group("WEAP", Record("WEAP", 0x01000803, Weapon("Medium Weapon", 5, 0, firing: 1))));
    }

    static FormRef Form(string plugin, uint local) => new() { RefId = 1, FormId = 0x01000000 | local, Plugin = plugin, LocalId = local };

    internal static CustomShip Ship(int?[] groups, params (string Plugin, uint Local)[] parts) => new(Form("", 1), Form("Starfield.esm", 0x900), groups,
        parts.Select((p, i) => new ShipPart(i, Form(p.Plugin, p.Local), [0, 0, 0], [0, 0, 0], 0, new float[9])).ToList(), "x");

    static (string, uint)[] Game(params uint[] parts) => parts.Select(p => ("Starfield.esm", p)).ToArray();

    static double Value(ShipStats s, string key) => s.All().Single(v => v.Kind.Key == key).Value;

    [Fact]
    public void Sums_the_parts_and_takes_the_slowest_engine()
    {
        Plugins(dir);
        var game = new GameData(dir);
        var s = new ShipStats(Ship([null, null, null], Game(0x710, 0x711, 0x711, 0x712, 0x713)), game);
        Assert.Equal(101, Value(s, "hull"));                         // the sum plus 1, as the game shows it
        Assert.Equal(165.5, Value(s, "mass"));                       // every copy of a part counts
        Assert.Equal(2900, Value(s, "engineThrust"));
        Assert.Equal(3, s.Engines);
        Assert.Equal(130, Value(s, "topSpeed"));                     // not added up
        var reverse = s.All().Single(v => v.Kind.Key == "reverseSpeed");
        Assert.Equal((32, 35), (reverse.Value, reverse.Highest));
        Assert.Equal(0, Value(s, "shieldHealth"));                   // no part sets it
        Assert.Equal("B", s.Class);
        Assert.Empty(s.NotFound);
        Assert.Empty(s.Changed);
        Assert.Empty(game.Warnings);
    }

    [Fact]
    public void A_weapon_group_is_every_part_with_the_same_weapon()
    {
        Plugins(dir);
        var s = new ShipStats(Ship([1, null, 0], Game(0x710, 0x713, 0x714, 0x713)), new GameData(dir));
        var g = s.Weapons[0];
        Assert.Equal((1, 1), (g.Number, g.Part));
        Assert.Equal([1, 2, 3], g.Parts);
        Assert.Equal((3, 9), (g.PowerEach, g.PowerTotal));
        var n = g.Numbers!;
        Assert.Equal((22f, 750f, 3000f, 0.5f, 2f), (n.Damage, n.MinRange, n.MaxRange, n.OutOfRangeMult, n.CritMult));
        Assert.Equal((24u, (byte)2, (byte)3, 4f, 0.5f, 6f, 1f), (n.Magazine, n.FiringType, n.BurstCount, n.ShotsPerSecond, n.BurstDelay, n.RechargeTime, n.RechargeDelay));
        Assert.Equal((11u, 7u), (n.DamageTypes[new("Starfield.esm", ShipStats.ShieldDamage)], n.DamageTypes[new("Starfield.esm", ShipStats.EmDamage)]));
        // A bound part that links to no weapon is a group of its own, without numbers.
        Assert.Equal(3, s.Weapons[1].Number);
        Assert.Null(s.Weapons[1].Weapon);
        Assert.Equal([0], s.Weapons[1].Parts);
        Assert.Empty(s.WeaponsNotFound);
    }

    [Fact]
    public void Two_parts_with_one_weapon_can_use_different_power()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [],
            Group("GBFM", Record("GBFM", 0x710, Part("Fore", [], [(WeaponPower, 2)], 0x720)), Record("GBFM", 0x711, Part("Aft", [], [(WeaponPower, 3)], 0x720)),
                          Record("GBFM", 0x712, Part("Silent", [], [], 0x720))),
            Group("WEAP", Record("WEAP", 0x720, Weapon("Made-Up Gun", 5, 3))));
        var g = new ShipStats(Ship([0, null, null], Game(0x710, 0x711)), new GameData(dir)).Weapons[0];
        Assert.Equal((null, 5), (g.PowerEach, g.PowerTotal));
        g = new ShipStats(Ship([0, null, null], Game(0x710, 0x712)), new GameData(dir)).Weapons[0];
        Assert.Equal((null, null), (g.PowerEach, g.PowerTotal));
    }

    /// <summary>The keyword every missile and torpedo launcher of the game has, and only those.</summary>
    internal const uint MissileKeyword = 0x155C6C;

    [Fact]
    public void A_missile_launcher_has_no_damage_but_keeps_its_other_numbers()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [],
            Group("GBFM", Record("GBFM", 0x710, Part("Launcher", [], [(WeaponPower, 2)], 0x720)), Record("GBFM", 0x711, Part("Gun", [], [], 0x721))),
            Group("WEAP", Record("WEAP", 0x720, Weapon("Made-Up Missile", 5, 3, keywords: [0x249FB6, MissileKeyword])),
                          Record("WEAP", 0x721, Weapon("Made-Up Gun", 5, 3, keywords: [0x249FB6]))));
        var s = new ShipStats(Ship([0, 1, null], Game(0x710, 0x711)), new GameData(dir));
        Assert.Equal([true, false], s.Weapons.Select(w => w.Missile));
        Assert.Null(s.Weapons[0].Numbers!.Damage);
        Assert.Empty(s.Weapons[0].Numbers!.DamageTypes);
        Assert.Equal((3000f, 24u, 4f), (s.Weapons[0].Numbers!.MaxRange, s.Weapons[0].Numbers!.Magazine, s.Weapons[0].Numbers!.ShotsPerSecond));
        Assert.Equal(5f, s.Weapons[1].Numbers!.Damage);
    }

    [Fact]
    public void An_overrider_that_also_holds_a_part_keeps_its_place_in_the_saves_order()
    {
        Plugins(dir);
        WritePlugin(dir, "First.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, Part("Cockpit", [], [(Hull, 200)]))));
        WritePlugin(dir, "Second.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, Part("Cockpit", [], [(Hull, 300)])),
            Record("GBFM", 0x01000801, Part("Own Part", [], []))));
        WritePlugin(dir, "Partial.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, Sub("EDID", Z("X")), flags: 0x4000)));
        List<(string, string)> order = [("Starfield.esm", "full"), ("First.esm", "full"), ("Second.esm", "full"), ("Partial.esm", "full")];
        foreach (var parts in new[] { Game(0x710), [.. Game(0x710), ("Second.esm", 0x801)] })
            Assert.Equal(301, Value(new ShipStats(Ship([null, null, null], parts), new GameData(dir) { LoadOrder = order }), "hull"));
    }

    [Fact]
    public void A_part_whose_own_record_is_gone_is_not_found_when_only_a_partial_override_is_left()
    {
        Plugins(dir);
        WritePlugin(dir, "Partial.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x7F0, Sub("EDID", Z("X")), flags: 0x4000)));
        var s = new ShipStats(Ship([null, null, null], Game(0x710, 0x7F0)), new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("Partial.esm", "full")] });
        Assert.Single(s.NotFound);
    }

    [Fact]
    public void The_copies_before_a_partial_winner_are_merged_in_load_order()
    {
        // A full plugin with a light one as its master loads after it, but the save lists every full plugin first.
        Plugins(dir);
        WritePlugin(dir, "Light.esm", 0x101, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, Part("Cockpit", [], [(Hull, 200)]))));
        WritePlugin(dir, "Full.esm", 0x1, ["Starfield.esm", "Light.esm"], Group("GBFM", Record("GBFM", 0x710, Part("Cockpit", [], [(Hull, 300)]))));
        WritePlugin(dir, "Partial.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, Sub("EDID", Z("X")), flags: 0x4000)));
        var s = new ShipStats(Ship([null, null, null], Game(0x710)), new GameData(dir)
            { LoadOrder = [("Starfield.esm", "full"), ("Full.esm", "full"), ("Partial.esm", "full"), ("Light.esm", "light")] });
        Assert.Equal("Partial.esm", Assert.Single(s.Changed).Record.ChangedBy);
        Assert.Equal(301, Value(s, "hull"));
    }

    [Fact]
    public void Plugin_names_are_shown_as_the_save_spells_them()
    {
        Plugins(dir);
        // The DLC's master list spells the game's plugin in lower case, and its part links to the game's weapon.
        WritePlugin(dir, "MadeUpDlc.esm", 0x1, ["starfield.esm"], Group("GBFM", Record("GBFM", 0x01000801, Part("DLC Gun", [], [], 0x720)), Record("GBFM", 0x710, Part("C", [], []))));
        var s = new ShipStats(Ship([1, 2, null], ("Starfield.esm", 0x710), ("Starfield.esm", 0x713), ("MadeUpDlc.esm", 0x801)),
            new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("MadeUpDlc.esm", "full")] });
        Assert.Equal(["Starfield.esm", "Starfield.esm"], s.Weapons.Select(w => w.Weapon!.Value.Plugin));
        Assert.Equal("MadeUpDlc.esm", Assert.Single(s.Changed).Record.ChangedBy);
    }

    [Fact]
    public void Parts_of_light_and_medium_plugins_resolve_their_forms_and_links()
    {
        Plugins(dir);
        var game = new GameData(dir);
        var s = new ShipStats(Ship([2, null, null], ("Starfield.esm", 0x710), ("MadeUpLight0.esm", 0x801), ("MadeUpMedium0.esm", 0x802)), game);
        Assert.Equal(112, Value(s, "hull"));
        Assert.Equal(new FormKey("MadeUpMedium0.esm", 0x803), s.Weapons[0].Weapon);
        Assert.Equal((5f, (byte)1), (s.Weapons[0].Numbers!.Damage, s.Weapons[0].Numbers!.FiringType));
        Assert.Empty(game.Warnings);
    }

    [Fact]
    public void Missing_parts_and_weapons_are_named_not_counted_as_zero()
    {
        Plugins(dir);
        var s = new ShipStats(Ship([2, 0, null], ("Gone.esm", 0x801), ("Starfield.esm", 0x7AA), ("Starfield.esm", 0x715)), new GameData(dir));
        Assert.Equal([0, 1], s.NotFound.Select(p => p.Id));
        Assert.Equal([new FormKey("Starfield.esm", 0x7FF)], s.WeaponsNotFound);
        Assert.Null(s.Weapons[0].Numbers);
        Assert.Null(s.Weapons[1].Weapon);
        Assert.Null(s.Class is "A" ? null : s.Class);
    }

    [Fact]
    public void The_winning_override_counts_and_a_partial_one_changes_only_what_it_holds()
    {
        Plugins(dir);
        WritePlugin(dir, "Rebalance.esm", 0x1, ["Starfield.esm"], Group("GBFM", Record("GBFM", 0x710, Part("Made-Up Cockpit", [ClassB], [(Hull, 500)]))),
            Group("WEAP", Record("WEAP", 0x720, Weapon("Made-Up Turret Gun", 33, 12))));
        WritePlugin(dir, "Partial.esm", 0x1, ["Starfield.esm", "Rebalance.esm"], Group("WEAP", Record("WEAP", 0x720, Damage(44), flags: 0x4000)));
        var ship = Ship([1, null, null], Game(0x710, 0x713));
        List<(string, string)> order = [("Starfield.esm", "full"), ("Rebalance.esm", "full"), ("Partial.esm", "full")];

        var s = new ShipStats(ship, new GameData(dir) { LoadOrder = order });
        Assert.Equal(501, Value(s, "hull"));
        Assert.Equal(5, Value(s, "mass"));                           // a whole override that leaves the mass out has none
        Assert.Equal("B", s.Class);
        var n = s.Weapons[0].Numbers!;
        Assert.Equal((44f, 12u, 4f), (n.Damage, n.DamageTypes[new("Starfield.esm", ShipStats.ShieldDamage)], n.ShotsPerSecond));
        Assert.Equal([("Rebalance.esm", 0x710u), ("Partial.esm", 0x720u)], s.Changed.Select(c => (c.Record.ChangedBy, c.Key.LocalId)));

        // Without the save's plugin list, or with a list that lacks them, the plugin's own records count.
        Assert.Equal(101, Value(new ShipStats(ship, new GameData(dir)), "hull"));
        Assert.Equal(22f, new ShipStats(ship, new GameData(dir) { LoadOrder = order[..1] }).Weapons[0].Numbers!.Damage);
    }

    [Fact]
    public void A_weapons_number_that_cannot_be_used_is_named_and_hides_only_itself()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Record("GBFM", 0x710, Part("Fore", [], [(Mass, 5)], 0x720))), Group("WEAP", Record("WEAP", 0x720, Weapon("Odd Gun", float.NaN, 11))));
        var s = new ShipStats(Ship([0, null, null], Game(0x710)), new GameData(dir));
        Assert.Equal(["Starfield.esm:720"], s.Unusable);
        Assert.Equal((null, 750f), (s.Weapons[0].Numbers!.Damage, s.Weapons[0].Numbers!.MinRange));
        Assert.Empty(s.Missing);
    }

    [Fact]
    public void A_curve_table_is_counted_and_a_cut_off_plugin_is_a_warning()
    {
        WritePlugin(dir, "Starfield.esm", 0x1, [], Group("GBFM", Record("GBFM", 0x710, Part("Curved", [], [(Hull, 1), (Mass, 2)], curve: 0x99))));
        Assert.Equal(["Starfield.esm:710"], new ShipStats(Ship([null, null, null], Game(0x710)), new GameData(dir)).Unusable);

        string path = Path.Combine(dir, "Starfield.esm");
        File.WriteAllBytes(path, File.ReadAllBytes(path)[..^20]);
        var game = new GameData(dir);
        Assert.Single(new ShipStats(Ship([null, null, null], Game(0x710)), game).NotFound);
        Assert.Contains(game.Warnings, w => w.Contains("can't read all of its records for the ship's statistics"));
    }
}
