using System.Text.Json;
using static SfsReader.Tests.GameDataTests;

namespace SfsReader.Tests;

/// <summary>The parts of a ship from its record in a plugin, for a ship that the save has no part list for. Every plugin and
/// number is made up; the shapes are the ones of Starfield.esm.</summary>
public sealed class ShipRecordTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("sfsreader-shiprecords-").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    const string Game = "Starfield.esm";
    const uint None = ShipBase.NoWeapon;
    static readonly float[] Red = [1, 0, 0, 0, 0, 0, 0.25f, 0.5f, 0.75f], Blue = [0, 0, 1, 0, 0, 0, 0, 0, 0];

    static byte[] Component(string name, params byte[][] body) => [.. Sub("BFCB", Z(name)), .. body.SelectMany(b => b), .. Sub("BFCE", [])];
    static byte[] Floats(params float[] v) => [.. v.SelectMany(BitConverter.GetBytes)];

    static byte[] PartRow(uint form, float x, uint id) => [.. U32(form), .. U32(0x2C2C2C), .. Floats(x, 2, 3, 0, 0, 1.5f), .. U32(id)];
    static byte[] Paints(params (string Scheme, float[] Colors, uint Mask)[] paints) =>
        [.. Sub("BODC", U32((uint)paints.Length)), .. paints.SelectMany(p => (byte[])[.. Sub("BODS", Z(p.Scheme)), .. Sub("BODV", [.. Floats(p.Colors), .. U32(p.Mask)])])];

    /// <summary>The list of parts: the parts 0x710 and 0x711, with the numbers 4 and 9.</summary>
    static byte[] Parts(params byte[][] paints) =>
        Component("Blueprint_Component", [Sub("BUO4", [.. PartRow(0x710, 1, 4), .. PartRow(0x711, 7, 9)]), .. paints]);
    static byte[] Weapons(uint a, uint b, uint c) => Component("BGSSpaceshipWeaponBindings_Component", Sub("SHWB", [.. U32(a), .. U32(b), .. U32(c)]));
    static byte[] Name(string name) => Component("TESFullName_Component", Sub("FULL", Z(name)));
    static byte[] Sources(string scheme, params (string Component, uint Form)[] from) => Component("BGSExternalComponentDataSource_Component",
        [Sub("EXDC", U32(0x700)), .. from.Select(f => (byte[])[.. Sub("EXCN", Z(f.Component)), .. Sub("EXCI", U32(f.Form))]), Sub("EXBS", Z(scheme))]);
    static byte[] Ship(uint id, params byte[][] body) => Record("GBFM", id, [.. Sub("EDID", Z($"MadeUpShip{id:X}")), .. body.SelectMany(b => b)]);

    void WriteGame(params byte[][] ships) => WritePlugin(dir, Game, 0x1, [], Group("GBFM",
        [Record("GBFM", 0x710, ShipStatTests.Part("Cockpit", [], [(0xACDB, 20)])), Record("GBFM", 0x711, ShipStatTests.Part("Hab", [], [(0xACDB, 30)])), .. ships]));

    static FormRef Form(string plugin, uint local) => new() { RefId = 1, FormId = 0x01000000 | local, Plugin = plugin, LocalId = local };
    static readonly FormRef Bought = new() { FormId = 0xFF000123, Plugin = "", LocalId = 0x123 };
    static RecordShip Read(GameData game, uint id, string plugin = Game) => Assert.Single(game.ShipsFromRecords([(Bought, Form(plugin, id))]));
    RecordShip Read(uint id) => Read(new GameData(dir), id);

    [Fact]
    public void A_ship_gets_its_parts_paint_and_weapon_groups_from_its_record()
    {
        WriteGame(Ship(0x800, Parts(Paints(("DEFAULT", Red, 5), ("SPACER", Blue, 1)), Paints()), Weapons(9, None, 4), Sources(""), Name("Made-Up Hauler")));
        var game = new GameData(dir);
        var r = Read(game, 0x800);
        Assert.Null(r.Why);
        Assert.Equal((new FormKey(Game, 0x800), false, ""), (r.Record, r.PaintUnsure, r.ChangedBy));
        var s = r.Ship!;
        Assert.Equal(("Made-Up Hauler", Bought, 0x800u), (s.Name, s.Form, s.Template.LocalId));
        Assert.Equal([0x710u, 0x711u], s.Parts.Select(p => p.Form.LocalId));
        Assert.Equal([0, 1], s.Parts.Select(p => p.Id));
        Assert.Equal([1, 2, 3], s.Parts[0].Position);
        Assert.Equal([0, 0, 1.5f], s.Parts[0].Rotation);
        // The record names a part by its number (4 and 9), a ship from a save by its place in the list.
        Assert.Equal([1, null, 0], s.WeaponGroups);
        Assert.Equal(5u, s.Parts[0].ColorMask);
        Assert.Equal(Red, s.Parts[0].Colors);
        Assert.Null(s.Parts[1].Paint);
        Assert.Empty(game.Warnings);
        // What works on a ship from the save's own list works on this one.
        Assert.Null(ShipFile.Problem(s));
        Assert.Equal(50, new ShipStats(s, game).All().Single(v => v.Kind.Key == "mass").Value);
    }

    [Fact]
    public void A_ship_wears_the_paint_scheme_that_its_own_record_names()
    {
        var parts = Parts(Paints(("DEFAULT", Red, 5), ("SPACER", Blue, 1)), Paints(("DEFAULT", Red, 5)));
        WriteGame(Ship(0x800, parts, Sources("SPACER")), Ship(0x801, parts, Sources("UC NAVY")), Ship(0x802, Parts(Paints(("SPACER", Blue, 1)), Paints()), Sources("")),
            Ship(0x803, Parts(Paints(), Paints()), Sources("")));
        var s = Read(0x800);
        Assert.False(s.PaintUnsure);
        Assert.Equal((1u, 0u), (s.Ship!.Parts[0].ColorMask, s.Ship.Parts[1].ColorMask));
        // No part has the scheme, or the record names none and there is no DEFAULT: nothing is guessed.
        foreach (uint id in new uint[] { 0x801, 0x802 })
        {
            var r = Read(id);
            Assert.True(r.PaintUnsure);
            Assert.All(r.Ship!.Parts, p => Assert.Null(p.Paint));
        }
        Assert.False(Read(0x803).PaintUnsure);   // no paints at all
    }

    [Fact]
    public void Parts_and_name_come_from_the_record_that_the_ship_points_to()
    {
        const string Blueprint = "Blueprint_Component", FullName = "TESFullName_Component";
        byte[] old = Component(Blueprint, Sub("BUO4", PartRow(0x711, 50, 0)));
        WriteGame(Ship(0x800, old, Weapons(0, None, None), Sources("SPACER", (Blueprint, 0x801)), Name("Own Name")),
            Ship(0x801, old, Sources("", (Blueprint, 0x802), (FullName, 0x802)), Name("Old Name")),
            Ship(0x802, Parts(Paints(("SPACER", Blue, 1), ("DEFAULT", Red, 5)), Paints()), Weapons(4, None, None), Name("Base Name")),
            Ship(0x803, old, Sources("", (Blueprint, 0x800))));
        var r = Read(0x800);
        Assert.Equal(new FormKey(Game, 0x802), r.Record);
        Assert.Equal(("Own Name", 2, 0x800u), (r.Ship!.Name, r.Ship.Parts.Count, r.Ship.Template.LocalId));
        Assert.Equal([0, null, null], r.Ship.WeaponGroups);
        Assert.Equal([.. Blue], r.Ship.Parts[0].Colors);
        Assert.Equal("Base Name", Read(0x801).Ship!.Name);
        // The ship names no scheme, and a record on the way does.
        Assert.True(Read(0x803).PaintUnsure);
    }

    [Fact]
    public void A_placed_ship_leads_to_its_base()
    {
        WritePlugin(dir, Game, 0x1, [], Group("GBFM", Ship(0x800, Parts(), Name("Placed Ship"))), Group("CELL", Record("REFR", 0x900, [.. Sub("EDID", Z("TheShip")), .. Sub("NAME", U32(0x800))])));
        var r = Read(0x900);
        Assert.Equal(("Placed Ship", 2), (r.Ship!.Name, r.Ship.Parts.Count));
    }

    [Fact]
    public void Each_reason_for_no_parts_is_told_apart_and_the_other_ships_still_come()
    {
        static byte[] Broken(byte[] list) => Component("Blueprint_Component", Sub("BUO4", list));
        static byte[] To(uint form) => Sources("", ("Blueprint_Component", form));
        WritePlugin(dir, Game, 0x1, [], Group("GBFM",
                Ship(0x800, To(0xA00)), Ship(0x801, Component("Blueprint_Component")), Ship(0x802, To(0x803)), Ship(0x803, To(0x802)), Ship(0x804, To(0xFFF)),
                Ship(0x805, Broken([.. PartRow(0x710, 1, 0), 1, 2, 3])), Ship(0x806, Broken(PartRow(0x710, float.NaN, 0))),
                Ship(0x807, Component("Blueprint_Component", Sub("BUO4", PartRow(0x710, 1, 0)), Sub("BODV", new byte[40]))),
                Ship(0x808, Component("Blueprint_Component", Sub("BUO4", PartRow(0x710, 1, 0)), Sub("BODC", U32(1)), Sub("BODS", Z("DEFAULT")), Sub("BODV", new byte[12]))),
                Ship(0x809, Parts())),
            Group("LVLB", Record("LVLB", 0xA00, Sub("EDID", Z("MadeUpList")))), Group("MISC", Record("MISC", 0xB00, Sub("EDID", Z("NotAShip")))));
        var game = new GameData(dir);
        var ask = new (FormRef From, NoShipParts? Why)[]
        {
            (Form(Game, 0x800), NoShipParts.RandomList), (Form(Game, 0x801), NoShipParts.NoParts), (Form(Game, 0xB00), NoShipParts.NoParts), (Form(Game, 0x802), NoShipParts.Damaged),
            (Form(Game, 0x804), NoShipParts.NoRecord), (Form(Game, 0xFFF), NoShipParts.NoRecord), (Form("Gone.esm", 0x800), NoShipParts.NoPlugin), (Bought, NoShipParts.NotNamed), (default, NoShipParts.NotNamed),
            (Form(Game, 0x805), NoShipParts.Damaged), (Form(Game, 0x806), NoShipParts.Damaged), (Form(Game, 0x807), NoShipParts.Damaged), (Form(Game, 0x808), NoShipParts.Damaged), (Form(Game, 0x809), null),
        };
        var got = game.ShipsFromRecords([.. ask.Select(a => (Bought, a.From))]);
        Assert.Equal(ask.Select(a => a.Why), got.Select(r => r.Why));
        Assert.All(got, r => Assert.Equal(r.Why == null, r.Ship != null));
        Assert.Equal(new FormKey(Game, 0xA00), got[0].Record);
    }

    [Fact]
    public void The_winning_override_counts_and_a_partial_one_keeps_what_it_leaves_out()
    {
        WriteGame(Ship(0x800, Parts(Paints(("DEFAULT", Red, 5), ("SPACER", Blue, 1)), Paints()), Weapons(9, None, 4), Sources(""), Name("Made-Up Hauler")));
        WritePlugin(dir, "Fewer.esm", 0x1, [Game], Group("GBFM", Ship(0x800, Component("Blueprint_Component", Sub("BUO4", PartRow(0x711, 7, 9))), Weapons(9, None, 4), Name("Changed Hauler"))));
        WritePlugin(dir, "Repaint.esm", 0x1, [Game], Group("GBFM", Record("GBFM", 0x800, Sources("SPACER"), flags: 0x4000)));
        RecordShip With(params string[] order) => Read(new GameData(dir) { LoadOrder = [.. order.Select(p => (p, "full"))] }, 0x800);

        var fewer = With(Game, "Fewer.esm");
        Assert.Equal((1, "Fewer.esm", "Changed Hauler"), (fewer.Ship!.Parts.Count, fewer.ChangedBy, fewer.Ship.Name));
        Assert.Equal([0, null, null], fewer.Ship.WeaponGroups);   // the part that group 3 names is gone
        var repaint = With(Game, "Repaint.esm");
        Assert.Equal((2, "Repaint.esm", 1u, "Made-Up Hauler"), (repaint.Ship!.Parts.Count, repaint.ChangedBy, repaint.Ship.Parts[0].ColorMask, repaint.Ship.Name));
        Assert.Equal([1, null, 0], repaint.Ship.WeaponGroups);
        Assert.Equal(2, Read(0x800).Ship!.Parts.Count);           // without a load order there are no overrides
    }

    [Fact]
    public void Form_IDs_are_numbered_and_plugins_spelled_as_in_the_save()
    {
        WriteGame();
        WritePlugin(dir, "Ships.esm", 0x101, [Game], Group("GBFM", Ship(0x01000801, Parts())));
        var game = new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("Other.esm", "light"), ("ships.esm", "light")] };
        var s = Read(game, 0x801, "Ships.esm").Ship!;
        Assert.Equal((0xFE001801u, 0x710u), (s.Template.FormId, s.Parts[0].Form.FormId));
        Assert.Equal(("ships.esm", Game), (s.Template.Plugin, s.Parts[0].Form.Plugin));
        game = new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("Other.esm", "medium"), ("Ships.esm", "medium")] };
        Assert.Equal(0xFD010801u, Read(game, 0x801, "Ships.esm").Ship!.Template.FormId);
        game = new GameData(dir) { LoadOrder = [("Starfield.esm", "full"), ("Ships.esm", "full")] };
        Assert.Equal(0x01000801u, Read(game, 0x801, "Ships.esm").Ship!.Template.FormId);
    }

    [Theory, InlineData(null), InlineData("unknown")]
    public void A_ship_file_names_the_designer_that_it_is_given(string? designer)
    {
        WriteGame(Ship(0x800, Parts()));
        using var file = JsonDocument.Parse(ShipFile.Text(Read(0x800).Ship!, [], "1.0", "test", null, designer));
        Assert.Equal(designer, file.RootElement.GetProperty("designer").GetString());
        Assert.Equal("000800:Starfield.esm", file.RootElement.GetProperty("template").GetString());
    }
}
