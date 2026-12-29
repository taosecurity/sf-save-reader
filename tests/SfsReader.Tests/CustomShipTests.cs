namespace SfsReader.Tests;

/// <summary>The ships' part lists, their interior cells and the objects inside (FORMAT.md, "Ships changed in the ship
/// builder" and the sections after it). Every ship, part, number and name is invented.</summary>
public class CustomShipTests
{
    internal const uint Cell = 0xA00, OtherCell = 0xA01;

    /// <summary>One part of 72 bytes, with colors 0.1, 0.2 and so on where the mask says that the part has them.</summary>
    internal static byte[] Part(uint kind, uint form, float x, uint mask = 0, float ry = 0)
    {
        var w = new Writer().Id(kind, form).F32(x).F32(2.5f).F32(-1).F32(0).F32(ry).F32(0).U32(mask).U32(3);
        for (int i = 0; i < 9; i++) w.F32((mask >> i / 3 & 1) != 0 ? (i + 1) / 10f : 0);
        return w.ToArray();
    }

    internal static byte[] Ship(uint kind, uint id, string name, uint[] groups, params byte[][] parts)
    {
        var w = new Writer().Id(kind, id).U16(0).Id(1, 0x900).Id(2, 0xB00).U32(3).U32(groups[0]).U32(groups[1]).U32(groups[2]).U32((uint)parts.Length);
        foreach (var p in parts) w.Bytes(p);
        return w.Str32(name).U32(uint.MaxValue).ToArray();
    }

    /// <summary>Type 4: a template list with one plain row and one with two pairs, then the ships.</summary>
    internal static byte[] Lists(params byte[][] ships)
    {
        var w = new Writer().U32(2).Id(1, 0x901).U16(0).Id(1, 0x900).U64(0)
            .Id(2, 0x812).U16(0).Id(2, 0xB00).U64(2).Id(1, 1).Id(1, 2).Id(1, 3).Id(0, 0);
        w.U32((uint)ships.Length);
        foreach (var s in ships) w.Bytes(s);
        return w.ToArray();
    }

    /// <summary>Type 6: the 20 lists before the ship cells with <paramref name="rows"/> rows each, then the cells.</summary>
    internal static byte[] Cells(int rows, params (uint Kind, uint Ship, uint CellKind, uint Cell, bool More)[] cells)
    {
        var w = new Writer();
        Action<Writer>[] bodies =
        [
            b => b.Str32("one"), b => b.Id(1, 5).Bytes(new byte[12]), b => b.Str32("three").Bytes(new byte[25]), b => b.U8(1), b => b.U32(1),
            b => b.Str32("").U8(1), b => b.U32(1), b => b.Id(1, 5), b => b.Id(0, 0), b => b.Id(1, 5).Id(2, 6),
            b => b.Bytes(new byte[16]).Id(1, 5), b => { }, b => b.Bytes(new byte[25]), b => b.Id(1, 5), b => b.Bytes(new byte[60]), b => b.Bytes(new byte[12]),
            b => b.Str32("a").Str32("b").Str32("").Str32("d").Str32("e").U32(1),
            b => b.U32(8).U16(1).U32(2).U32(2).Id(1, 5).Id(1, 6).U64(1).Id(1, 7).U16(3).U64(2).Id(1, 8).Id(1, 9).U64(2).Bytes(new byte[24]),
            b => { }, b => b.Id(1, 5).Id(1, 6).Str32("twenty").Bytes(new byte[6]),
        ];
        for (int list = 1; list <= 20; list++)
        {
            w.U32((uint)rows);
            for (int i = 0; i < rows; i++)
            {
                w.Id(1, 0x10);
                if (list is 11 or 19) w.Id(1, 0x11);
                bodies[list - 1](w.U16(1));
            }
        }
        w.U32((uint)cells.Length);
        foreach (var c in cells)
        {
            w.Id(c.Kind, c.Ship).U16(1).Id(c.CellKind, c.Cell).Id(0, 0).Id(c.CellKind, c.Cell).Id(1, 0xC00).Id(0, 0).Id(0, 0).U8(c.More ? (byte)1 : (byte)0);
            if (c.More) w.Id(1, 5).Id(1, 6);
        }
        return w.U32(0x77).ToArray();     // the lists after it aren't read for the cells
    }

    /// <summary>Type 6 from list 22 on: six lists with <paramref name="rows"/> rows each, then the ships of another owner and the player's.</summary>
    internal static byte[] Fleet(int rows, (uint Kind, uint Id) home, params (uint Kind, uint Id)[] ships)
    {
        var w = new Writer();
        for (int list = 22; list <= 27; list++)
        {
            if (list != 27) w.U32((uint)rows);
            for (int i = 0; i < rows; i++)
            {
                w.Id(1, 0x10);
                if (list == 27) w.Id(0, 0).U32(uint.MaxValue).U32(2).Id(1, 5).U8(1).Bytes(new byte[16]);
                else w.U16(1);
                if (list == 25) w.Id(1, 5).Id(0, 0).Id(1, 6).U64(2).Id(1, 7).Id(1, 8).Id(1, 9).Id(0, 0);
                if (list == 26) w.Id(1, 5);
            }
        }
        w.U32(0);                                                  // the end of list 27
        w.U32(2).Id(2, 0xD00).U16(0).Id(2, 0xD01).U32(1).Id(2, 0xD01).Id(1, 5).U32(2).Id(1, 6).Id(1, 7);
        w.Id(1, 0x14).U16(0).Id(home.Kind, home.Id).U32((uint)ships.Length);
        foreach (var s in ships) w.Id(s.Kind, s.Id);
        return w.Id(0, 0).U32(0).U32(0x77).ToArray();              // the lists after it aren't read
    }

    static CustomShips Read(byte[]? lists, byte[]? cells = null)
    {
        var d = new FakeSave { ShipLists = lists, ShipCells = cells, FormIds = [0x01000900, 0xFE001802, 0xFD000803] }.Build();
        var g = SaveGame.Parse(d);
        return CustomShips.Read(d, g, SaveBody.Parse(d, g));
    }

    static readonly uint[] NoGroups = [uint.MaxValue, uint.MaxValue, uint.MaxValue];

    [Fact]
    public void Reads_names_templates_weapon_groups_and_parts()
    {
        var all = Read(Lists(
            Ship(2, 0x812, "Made-Up Runner", [2, uint.MaxValue, 0], Part(1, 0x700, 1.5f), Part(0, 1, -2, 5, 1.25f), Part(0, 2, 3, 7), Part(0, 3, 4, 2)),
            Ship(1, 0x901, "Zweites Schiff ü", NoGroups, Part(1, 0x700, 0))));
        Assert.Equal(["Made-Up Runner", "Zweites Schiff ü"], all.Ships.Select(s => s.Name));
        var ship = all.Find(0xFF000812)!;
        Assert.Equal("Starfield.esm:900", $"{ship.Template.Plugin}:{ship.Template.LocalId:X}");
        Assert.Equal([2, null, 0], ship.WeaponGroups);
        Assert.Equal([0, 1, 2, 3], ship.Parts.Select(p => p.Id));
        Assert.Equal(["Starfield.esm:700", "Made-Up-Full.esm:900", "MadeUpLight1.esm:802", "MadeUpMedium0.esm:803"], ship.Parts.Select(p => $"{p.Form.Plugin}:{p.Form.LocalId:X}"));
        Assert.Equal([-2f, 2.5f, -1f], ship.Parts[1].Position);
        Assert.Equal([0f, 1.25f, 0f], ship.Parts[1].Rotation);
        Assert.Null(ship.Parts[0].Paint);
        Assert.Equal(new float[]?[] { [0.1f, 0.2f, 0.3f], null, [0.7f, 0.8f, 0.9f] }, ship.Parts[1].Paint!);
        Assert.Equal(new float[]?[] { null, [0.4f, 0.5f, 0.6f], null }, ship.Parts[3].Paint!);
        Assert.Null(all.Find(0xFF000999));
        Assert.Empty(all.Cells);
        Assert.Null(all.CellsProblem);
    }

    [Fact]
    public void A_save_without_the_entries_has_no_such_ships()
    {
        var all = Read(null);
        Assert.Empty(all.Ships);
        Assert.Null(all.CellsProblem);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void The_interior_cell_is_found_behind_the_twenty_other_lists(int rows)
    {
        var all = Read(Lists(), Cells(rows, (1, 0x901, 1, 0xA05, true), (2, 0x812, 2, Cell, false)));
        Assert.Null(all.CellsProblem);
        Assert.Equal(0xA05u, all.Cells[0x901].FormId);
        Assert.Equal(0xFF000A00u, all.Cells[0xFF000812].FormId);
    }

    /// <summary>The bytes of <see cref="Lists"/> with one ship of one part, with a number put in at a place counted from
    /// the start (or, below 0, from the end).</summary>
    static byte[] Damaged(int at, byte[] number)
    {
        var d = Lists(Ship(2, 0x812, "Name", NoGroups, Part(1, 0x700, 0)));
        number.CopyTo(d, at < 0 ? d.Length + at : at);
        return d;
    }

    // One part before the end: 72 bytes of part, then 4 of name length, 4 of name and 4 of the last number.
    [Theory]
    [InlineData(0, 0xFFFFFFFFu, "ship templates")]
    [InlineData(14, 0x7FFFFFFFu, "template pairs")]
    [InlineData(-122, 0xFFFFFFFFu, "ships with a part list")]
    [InlineData(-104, 2u, "2 weapon groups")]
    [InlineData(-100, 1u, "names part 1, but the ship has 1 parts")]
    [InlineData(-88, 0xFFFFFFFFu, "ship parts")]
    [InlineData(-84, 0x01000000u, "isn't a form reference")]
    [InlineData(-84, 0x00000009u, "form-ID array entry 9, but the array has 3")]
    [InlineData(-80, 0x7FC00000u, "isn't a number")]
    [InlineData(-56, 8u, "color mask 0x8")]
    [InlineData(-52, 4u, "4 colors")]
    [InlineData(-12, 0xFFFFFFFFu, "bytes in a ship's name")]
    [InlineData(-12, 3u, "end at 0x")]
    public void A_wrong_number_is_refused_with_its_reason(int at, uint number, string reason)
    {
        var e = Assert.Throws<InvalidDataException>(() => Read(Damaged(at, BitConverter.GetBytes(number))));
        Assert.Contains(reason, e.Message);
    }

    [Fact]
    public void Every_cut_and_every_extra_byte_is_refused()
    {
        var whole = Lists(Ship(2, 0x812, "Name", NoGroups, Part(1, 0x700, 0)));
        for (int n = 0; n < whole.Length; n++) Assert.Throws<InvalidDataException>(() => Read(whole[..n]));
        Assert.Contains("end at 0x", Assert.Throws<InvalidDataException>(() => Read([.. whole, 0])).Message);
    }

    [Fact]
    public void Cells_that_do_not_read_leave_the_ships()
    {
        var lists = Lists(Ship(2, 0x812, "Name", NoGroups, Part(1, 0x700, 0)));
        var whole = Cells(1, (2, 0x812, 2, Cell, true))[..^4];
        for (int n = 0; n < whole.Length; n++)
        {
            var all = Read(lists, whole[..n]);
            Assert.NotNull(all.CellsProblem);
            Assert.Empty(all.Cells);
            Assert.Single(all.Ships);
        }
        whole[^9] = 2;                                             // the flag that says two more IDs follow
        Assert.Contains("ship cell flag 2", Read(lists, whole).CellsProblem);
    }

    // ---- the objects inside ----

    /// <summary>A created object: its record's references (cell, base or none, itself, then more) and its data.</summary>
    internal static byte[] Object(uint id, uint cell, (uint Kind, uint Form)? named, uint changeFlags, byte[] data, bool decoration = false)
    {
        int refs = 2 + (named == null ? 0 : 1) + (decoration ? 2 : 0);
        var w = new Writer().U8(0x2A).Ref(2, id).U32(changeFlags).Vsval((uint)refs).Vsval((uint)data.Length).Ref(2, cell);
        if (named is var (kind, form)) w.Ref(kind, form);
        w.Ref(2, id);
        if (decoration) w.Ref(1, 0x54BA6).Ref(2, 0xE00);
        return w.Bytes(data).ToArray();
    }

    static byte[] Place(float x, uint? formFlags = null, float? scale = null)
    {
        var w = new Writer().U8(0x0C).F32(x).F32(1).F32(2).F32(0.5f);
        if (formFlags is uint f) w.U32(f).U16(0);
        if (scale is float s) w.F32(s);
        return w.ToArray();
    }

    /// <summary>Six objects in <see cref="Cell"/> (one decoration, one scaled, one without a name, one deleted, one disabled, one
    /// made from something created during play) and one in another cell.</summary>
    internal static List<byte[]> Objects() =>
    [
        Object(0xD01, Cell, (1, 0x701), 0x3, Place(1, 0x408), decoration: true),
        Object(0xD02, Cell, (0, 1), 0x10, Place(2, scale: 1.5f)),
        Object(0xD03, Cell, null, 0x8002, Place(3)),
        Object(0xD04, Cell, (1, 0x702), 0x1, Place(4, 0x20)),
        Object(0xD05, Cell, (1, 0x702), 0x1, Place(5, 0x800)),
        Object(0xD06, Cell, (2, 0xF00), 0x2, Place(6)),
        Object(0xD07, OtherCell, (1, 0x703), 0x2, Place(7)),
    ];

    [Fact]
    public void Lists_the_objects_in_the_cell_with_their_base_place_and_scale()
    {
        var records = Objects();
        records.Add(Object(0xD08, Cell, (1, 0x704), 0x2, [0x0C, 0, 0]));          // cut off
        records.Add(Object(0xD09, Cell, (1, 0x704), 0x2, Place(float.NaN)));
        var d = new FakeSave { FormIds = [0x01000900], Records = records, Groups = [(0, (uint)records.Count)] }.Build();
        var problems = new List<string>();
        var found = ShipObject.In(d, SaveBody.Parse(d, SaveGame.Parse(d)), new HashSet<uint> { 0xFF000A00 }, problems);
        var inside = found[0xFF000A00].ToList();
        Assert.Single(found);
        Assert.Equal([1f, 2f, 3f, 4f, 5f, 6f], inside.Select(o => o.Position.X));
        Assert.Equal([true, false, false, false, false, false], inside.Select(o => o.Decoration));
        Assert.Equal([false, false, false, true, true, false], inside.Select(o => o.Removed));
        Assert.Equal([1f, 1.5f, 1f, 1f, 1f, 1f], inside.Select(o => o.Scale));
        Assert.Equal(["Starfield.esm:701", "Made-Up-Full.esm:900", "", "Starfield.esm:702", "Starfield.esm:702", ":F00"], inside.Select(o => o.Base is { } b ? $"{b.Plugin}:{b.LocalId:X}" : ""));
        Assert.Equal(0.5f, inside[0].Position.AngleZ);
        Assert.Equal(2, problems.Count);
        Assert.Contains("isn't a number", problems[1]);
        Assert.Equal([1f, 2f], ShipFile.Decorations(inside).Select(o => o.Position.X));   // still there, and made from a plugin's form
    }
}
