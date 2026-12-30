using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>The items command and its reader on made-up saves (FORMAT.md, "The player's inventory"). Every item, count and
/// byte is invented; only the form numbers of the player and of credits are the game's.</summary>
public class InventoryTests(Xunit.Abstractions.ITestOutputHelper output)
{
    const uint HoldsItems = 0x20, Credits = 0xF, Knife = 0x900, Medicine = 0x901, Hat = 0x902, OfAMod = 0x01000777;

    /// <summary>A record under construction: its data, its references (0 = none) and how many strings it names.</summary>
    sealed class Rec
    {
        public readonly Writer Data = new();
        public readonly List<uint> Refs = [];
        public int Strings;

        /// <summary>The actor's fixed part, then the record's own form.</summary>
        public Rec Head(uint actorFlags = 0)
        {
            Data.U32(actorFlags).U32(0x11111111);
            if ((actorFlags & 1) != 0) Data.U32(0x22222222);
            if ((actorFlags & 2) != 0) Data.U8(0xFF);
            Data.U32(0x33333333).U8(0x44);
            Refs.Add(0x14);
            return this;
        }

        /// <summary>One row: an item, its stacks without extra data, its flags and favorite slot.</summary>
        public Rec Row(uint item, uint flags, byte favorite, params uint[] stacks)
        {
            Refs.Add(item);
            Data.Vsval((uint)stacks.Length);
            foreach (uint n in stacks) Data.Vsval(0).U32(n);
            Data.U32(flags).U8(favorite);
            return this;
        }

        public Rec Rows(uint n) { Data.Vsval(n); return this; }

        public byte[] Bytes(uint changeFlags, uint form = 0x14)
        {
            var w = new Writer().U8(0x3A).Ref(1, form).U32(changeFlags).Vsval((uint)Refs.Count).Vsval((uint)Strings).Vsval((uint)Data.Length);
            // A form of another plugin goes through the save's form-ID array, where the tests put it first.
            foreach (uint r in Refs) w.Ref(r is 0 or OfAMod ? 0u : 1u, r == OfAMod ? 1 : r);
            for (int i = 0; i < Strings; i++) w.U16(0);
            return w.Bytes(Data.ToArray()).ToArray();
        }
    }

    static FakeSave Save(params byte[][] actors) => new() { Groups = [(1, (uint)actors.Length)], Records = [.. actors] };

    static IReadOnlyList<InventoryRow> Read(byte[] actor)
    {
        var save = Save(actor);
        var (_, body) = save.Parse();
        return Inventory.OfPlayer(save.Build(), body);
    }

    static string Refused(byte[] actor) => Assert.Throws<InvalidDataException>(() => Read(actor)).Message;

    (int Code, string Out, string Err) Run(FakeSave save, params string[] options)
    {
        string path = ToolRunner.WriteSfs(save.Build());
        try { return ToolRunner.Run(output, ["items", path, .. options]); }
        finally { File.Delete(path); }
    }

    /// <summary>Credits in two stacks, a knife in two rows, a favorite and a hat; another actor stands in front.</summary>
    internal static FakeSave Pockets() => Save(
        new Rec().Head().Rows(1).Row(Hat, 0, 0xFE, 99).Bytes(HoldsItems, form: 0x850),
        new Rec().Head().Rows(5).Row(Hat, 1, 0xFE, 1).Row(Credits, 0, 0xFE, 1500, 20).Row(Knife, 0, 0xFE, 1, 1).Row(Knife, 1, 3, 1)
            .Row(Medicine, 0x20, 11, 12).Bytes(HoldsItems));

    [Fact]
    public void Lists_credits_and_one_line_for_each_item()
    {
        var (code, text, err) = Run(Pockets());
        Assert.Equal((0, ""), (code, err));
        Assert.Equal(
        [
            "Credits         1,520",
            "Items           3 different",
            "          3  00000900 Starfield.esm:900  (equipped, favorite slot 3)",
            "         12  00000901 Starfield.esm:901  (favorite slot 11)",
            "          1  00000902 Starfield.esm:902  (equipped)",
        ], text.Split('\n').Select(l => l.TrimEnd('\r')).Take(5));
        Assert.Contains("Note: the list is the player's whole inventory", text);
    }

    [Fact]
    public void Filter_keeps_the_credits_and_the_matching_items()
    {
        var (code, text, _) = Run(Pockets(), "--filter", ":901");
        Assert.Equal(0, code);
        Assert.Contains("Credits         1,520", text);
        Assert.Contains("Items           1 shown of 3 different", text);
        Assert.Contains("00000901", text);
        Assert.DoesNotContain("00000900", text);
    }

    [Fact]
    public void Json_holds_the_same_items()
    {
        var (code, text, _) = Run(Pockets(), "--json", "--redact");
        Assert.Equal(0, code);
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal(1520, root.GetProperty("credits").GetInt64());
        Assert.Equal("(redacted)", root.GetProperty("file").GetString());
        var items = root.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["900", "901", "902"], items.Select(i => i.GetProperty("localId").GetString()));
        Assert.Equal([3L, 12, 1], items.Select(i => i.GetProperty("count").GetInt64()));
        Assert.Equal([true, false, true], items.Select(i => i.GetProperty("equipped").GetBoolean()));
        Assert.Equal([3], items[0].GetProperty("favoriteSlots").EnumerateArray().Select(f => f.GetInt32()));
        Assert.Empty(items[2].GetProperty("favoriteSlots").EnumerateArray());
    }

    [Fact]
    public void Rows_keep_their_stacks_flags_and_slots()
    {
        var rows = Read(new Rec().Head().Rows(2).Row(Knife, 0x41, 0, 2, 5).Row(0, 0x40, 0xFE).Bytes(HoldsItems));
        Assert.Equal([2, 5], rows[0].Stacks);
        Assert.Equal((7L, 0x41u, true, 0), (rows[0].Count, rows[0].Flags, rows[0].Equipped, rows[0].Favorite));
        Assert.True(rows[1].Item.IsNull);
        Assert.Equal((0L, false, null), (rows[1].Count, rows[1].Equipped, rows[1].Favorite));
    }

    static Writer Position(byte flags) => new Writer().U8(flags).F32(1).F32(2).F32(3);

    /// <summary>What can stand in front of the actor's part, by change flags (FORMAT.md, "Reference positions").</summary>
    [Fact]
    public void Every_start_of_the_record_is_read()
    {
        void Check(uint changeFlags, Rec r)
        {
            var rows = Read(r.Rows(1).Row(Knife, 1, 5, 42).Bytes(changeFlags | HoldsItems));
            Assert.Equal((Knife, 42L, 5), (rows.Single().Item.FormId, rows[0].Count, rows[0].Favorite));
        }
        Rec With(byte[] data, params uint[] refs) { var r = new Rec(); r.Data.Bytes(data); r.Refs.AddRange(refs); return r; }

        Check(0x0, new Rec().Head());
        Check(0x0, new Rec().Head(1));
        Check(0x0, new Rec().Head(2));
        Check(0x0, new Rec().Head(3));
        Check(0x8000, With([], 0x800).Head());
        Check(0x2, With(Position(0x08).ToArray(), 0x800).Head());
        Check(0x2, With(Position(0x05).F32(0.1f).F32(0.2f).U8(7).ToArray(), 0x800).Head());        // two angles and the last byte
        Check(0x8, With(Position(0x10).U16(1).U16(2).ToArray(), 0x800, 0x801).Head());
        // The physics state: a version, no references and no strings, a size and its bytes. Version 3 has no counts.
        Check(0x4, With(Position(0x08).U8(153).U16(0).U16(0).Vsval(3).Bytes([9, 9, 9]).ToArray(), 0x800).Head());
        Check(0x4, With(Position(0x08).U8(3).Vsval(2).Bytes([9, 9]).ToArray(), 0x800).Head());
        var both = new Rec().Head();
        both.Data.U32(0x400).U16(1).F32(1.5f);                                                       // form data, then the scale
        Check(0x11, both);
    }

    static byte[] B(int n) => Enumerable.Repeat((byte)0xAB, n).ToArray();

    /// <summary>One made-up extra data of each kind the reader knows: what it holds, its references and its strings.</summary>
    public static TheoryData<byte, byte[], int, int> Kinds()
    {
        var t = new TheoryData<byte, byte[], int, int>();
        void Fixed(int forms, int bytes, params byte[] kinds) { foreach (byte k in kinds) t.Add(k, B(bytes), forms, 0); }
        void List(byte kind, int forms, int bytes) => t.Add(kind, new Writer().Vsval(3).Bytes(B(3 * bytes)).ToArray(), 3 * forms, 0);
        void Counted(byte kind, int forms, int bytes) => t.Add(kind, new Writer().U32(3).Bytes(B(3 * bytes)).ToArray(), 3 * forms, 0);
        void One(byte kind, Writer w, int forms = 0, int strings = 0) => t.Add(kind, w.ToArray(), forms, strings);

        Fixed(0, 0, 0x1B, 0x3A, 0xFD);
        Fixed(1, 0, 0x20, 0x42, 0x45, 0x5F, 0x62, 0x6A, 0x7E, 0x86, 0x88, 0x8F, 0x99, 0xA0, 0xC0, 0xC1, 0xD1, 0xD2);
        Fixed(2, 0, 0x1A);
        Fixed(0, 1, 0x1D, 0x46, 0x4A, 0x50, 0x98);
        Fixed(0, 2, 0x15);
        Fixed(0, 4, 0x21, 0x23, 0x25, 0x26, 0x2A, 0x2C, 0x2D, 0x4F, 0x54, 0x57, 0x64, 0x9C, 0xB4, 0xB9, 0xC5, 0xCF, 0xD9, 0xDD);
        Fixed(0, 8, 0x24, 0x72, 0xAB);
        Fixed(0, 24, 0xAF);
        Fixed(1, 1, 0x36, 0xB7);
        Fixed(1, 2, 0x97, 0x9B);
        Fixed(1, 4, 0x3B, 0x53, 0x92, 0xD8);
        Fixed(1, 6, 0x28);
        Fixed(1, 9, 0x7B, 0xBD);
        Fixed(1, 25, 0x29);
        Fixed(1, 64, 0xA8);
        Fixed(2, 1, 0x1F);
        Fixed(2, 7, 0x17);
        Fixed(2, 16, 0x16);
        Fixed(2, 32, 0x7C);
        Fixed(5, 5, 0xDA);
        foreach (byte k in new byte[] { 0xB3, 0xC4, 0xE2 }) List(k, 1, 0);
        foreach (byte k in new byte[] { 0x19, 0x84 }) List(k, 1, 1);
        foreach (byte k in new byte[] { 0x80, 0xCB }) List(k, 1, 4);
        List(0x69, 1, 8);
        List(0x71, 1, 9);
        List(0x4C, 2, 1);
        List(0xE7, 2, 4);
        List(0xC2, 0, 4);
        List(0x32, 0, 8);
        Counted(0xE6, 0, 5);
        Counted(0xAA, 1, 4);
        Counted(0xEE, 1, 4);
        One(0xBE, new Writer().Vsval(3), strings: 3);
        One(0xCA, new Writer().Vsval(3), strings: 3);
        One(0x22, new Writer().U8(5 << 3 | 4));                                                      // -5
        One(0x22, new Writer().U16(500 << 3 | 1));
        One(0x0C, new Writer().Vsval(3).Vsval(2).Bytes(B(2)), 3);
        One(0x2F, new Writer().U8(0).U8(0));
        One(0x2F, new Writer().U8(0x3F).Bytes(B(16)).U8(3), 4);
        One(0x33, new Writer().U8(0));
        One(0x33, new Writer().U8(1).U16(7));
        // Three entries: one byte, two bytes, and a third bit that adds none.
        One(0x33, new Writer().U8(3).U16(7).Vsval(3).U16(0b1_00_0_11_0_01).Bytes(B(3)), 3);
        One(0x41, new Writer().Vsval(2).U8(1).F32(1).U8(0));
        One(0x56, new Writer().Vsval(2).Bytes(B(2)).Bytes(B(2)), 4);
        One(0x6B, new Writer().Bytes(B(9)).Vsval(2).Bytes(B(2 * 44)).Bytes(B(39)), 2 + 2 * 4 + 7, 4);
        One(0x7F, new Writer().Bytes(B(16)).Vsval(2).Bytes(B(50)), 2 + 8);
        One(0x95, new Writer().Vsval(2).U16(1).Bytes(B(40)).U16(0xFFFF).U32(0), 2);
        One(0x96, new Writer().U8(0x07), 3);
        One(0x96, new Writer().U8(0x11).U16(1), 1, 1);                                               // no name of its own: a string
        One(0x96, new Writer().U8(0x88).Vsval(300));
        One(0x96, new Writer().U8(0x08).U32(0x50000000));
        One(0x96, new Writer().U8(0x62).Vsval(2).Bytes(B(8)).Vsval(1), 2, 3);
        One(0xBF, new Writer().Vsval(9).U16(0b1_0000_0001).Bytes(B(8)).Vsval(3).U16(0b1_000_0101).Bytes(B(12)), 12);
        One(0xDE, new Writer().Vsval(2).Vsval(1).Bytes(B(8)).Vsval(0), 2);
        One(0xE3, new Writer().U32(2).Bytes(B(6)).Vsval(2).Bytes(B(6)).Vsval(0), 4);
        One(0xE5, new Writer().U32(1).Bytes(B(6)).Vsval(1), 2);
        One(0xEA, new Writer().U8(0), 1);
        One(0xEA, new Writer().U8(1));
        One(0xEB, new Writer().U8(1).Vsval(2).Bytes(B(10)));
        return t;
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_known_kind_of_extra_data_is_read_to_its_end(byte kind, byte[] holds, int forms, int strings)
    {
        // Twice in front of the inventory and once in a stack, so a kind read too short or too long shifts what follows.
        var r = new Rec { Strings = 3 * strings }.Head();
        r.Data.Vsval(2);
        for (int i = 0; i < 2; i++) { r.Data.U8(kind).Bytes(holds); r.Refs.AddRange(Enumerable.Repeat(0x777u, forms)); }
        r.Rows(2);
        r.Refs.Add(Knife);
        r.Data.Vsval(1).Vsval(1).U8(kind).Bytes(holds).U32(6).U32(1).U8(4);
        r.Refs.AddRange(Enumerable.Repeat(0x777u, forms));
        r.Row(Hat, 0x40, 0xFE, 8);
        var rows = Read(r.Bytes(HoldsItems | 0x80000000));
        Assert.Equal([(Knife, 6L, 1u, 4), (Hat, 8L, 0x40u, (int?)null)], rows.Select(x => (x.Item.FormId, x.Count, x.Flags, x.Favorite)));
    }

    [Fact]
    public void Snapped_entries_without_a_form_hold_nothing_more()
    {
        var r = new Rec().Head();
        r.Data.Vsval(1).U8(0x95).Vsval(1).U32(0);
        r.Refs.Add(0);
        Assert.Equal(7, Read(r.Rows(1).Row(Knife, 0, 0xFE, 7).Bytes(HoldsItems | 0x80000000)).Single().Count);
    }

    [Fact]
    public void An_unknown_kind_is_named_and_nothing_is_listed()
    {
        var r = new Rec().Head();
        r.Data.Vsval(1).U8(0x66).Bytes(B(20));
        var (code, text, err) = Run(Save(r.Rows(1).Row(Knife, 0, 0xFE, 7).Bytes(HoldsItems | 0x80000000)));
        Assert.Equal((3, ""), (code, text));
        Assert.Contains("the player's inventory can't be read: it holds extra data of kind 0x66, which this version doesn't know", err);
        Assert.Contains("fix: look for a newer sf-save-reader release", err);
    }

    /// <summary>A mod adds an item that the reader can't name when the mod isn't in the Data folder. A filter by name can't find it,
    /// so the warning has to come all the same.</summary>
    [Fact]
    public void Data_names_the_items_and_a_filter_does_not_hide_a_missing_plugin()
    {
        string dir = Directory.CreateTempSubdirectory("sfs-items-").FullName;
        try
        {
            GameDataTests.WritePlugin(dir, "Starfield.esm", 0x1, [], GameDataTests.Group("MISC",
                GameDataTests.Record("MISC", Knife, [.. GameDataTests.Sub("EDID", GameDataTests.Z("MadeUpKnife")), .. GameDataTests.Sub("FULL", GameDataTests.Z("Zebra Knife"))]),
                GameDataTests.Record("MISC", Hat, [.. GameDataTests.Sub("EDID", GameDataTests.Z("MadeUpHat")), .. GameDataTests.Sub("FULL", GameDataTests.Z("Apple Hat"))])));
            var save = Save(new Rec().Head().Rows(3).Row(Knife, 0, 0xFE, 2).Row(Hat, 0, 0xFE, 1).Row(OfAMod, 0, 0xFE, 4).Bytes(HoldsItems));
            save.FormIds = [OfAMod];
            var (code, text, err) = Run(save, "--data", dir);
            Assert.Equal(1, code);
            Assert.Contains("1 record(s) belong to 1 plugin(s) that aren't in", err);
            string[] lines = [.. text.Split('\n').Select(l => l.TrimEnd('\r'))];
            Assert.Equal(
            [
                "          4  01000777 Made-Up-Full.esm:777",
                "          1  00000902 Starfield.esm:902  Apple Hat  [MadeUpHat]",
                "          2  00000900 Starfield.esm:900  Zebra Knife  [MadeUpKnife]",
            ], lines[2..5]);

            (code, text, err) = Run(save, "--data", dir, "--filter", "zebra");
            Assert.Equal(1, code);
            Assert.Contains("1 shown of 3 different", text);
            Assert.Contains("Zebra Knife", text);
            Assert.DoesNotContain("Apple Hat", text);
            Assert.Contains("Made-Up-Full.esm (1)", err);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_reader_that_is_lost_says_so()
    {
        Assert.Contains("fix: look for a newer sf-save-reader release", Run(Save(new Rec().Head().Rows(1).Row(Knife, 0, 12, 1).Bytes(HoldsItems))).Err);
        Assert.Contains("favorite slot 12", Refused(new Rec().Head().Rows(1).Row(Knife, 0, 12, 1).Bytes(HoldsItems)));
        var other = new Rec().Head();
        other.Refs[0] = 0x15;
        Assert.Contains("where the record names itself", Refused(other.Rows(1).Row(Knife, 0, 0xFE, 1).Bytes(HoldsItems)));
        Assert.Contains("runs past", Refused(new Rec().Head().Rows(9).Row(Knife, 0, 0xFE, 1).Bytes(HoldsItems)));
        var few = new Rec().Head().Rows(1).Row(Knife, 0, 0xFE, 1);
        few.Refs.RemoveAt(1);
        Assert.Contains("needs reference 2", Refused(few.Bytes(HoldsItems)));
    }

    [Fact]
    public void A_save_without_the_player_or_an_inventory_is_refused()
    {
        var none = new Rec().Head().Rows(0).Bytes(HoldsItems, form: 0x850);
        Assert.Contains("no record of the player", Refused(none));
        Assert.Contains("fix: items needs a save that holds the player's record", Run(Save(none)).Err);
        Assert.Contains("holds no inventory", Refused(new Rec().Head().Rows(0).Bytes(0x0)));
    }
}
