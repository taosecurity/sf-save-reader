using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>`size`: what takes the space in a save. The saves are made up: two placed references and an actor from
/// plugins, and two objects created during play (refid kind 2) that point to a light plugin's form.</summary>
public class SizeTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A change record (flags byte 0x2A: change flags, a reference count and a data size).</summary>
    /// <summary>Refids are written as kind (top 2 bits) and payload.</summary>
    static byte[] Rec(uint self, uint[] refs, int dataBytes)
    {
        var w = new Writer().U8(0x2A).Ref(self >> 22, self & 0x3FFFFF).U32(0x02000000).Vsval((uint)refs.Length).Vsval((uint)dataBytes);
        foreach (var r in refs) w.Ref(r >> 22, r & 0x3FFFFF);
        return w.Bytes(new byte[dataBytes]).ToArray();
    }

    static uint Sf(uint local) => 1u << 22 | local;     // kind 1: a form of the first plugin (Starfield.esm)
    static uint Created(uint n) => 2u << 22 | n;        // kind 2: created during play
    const uint FullForm = 1;                            // kind 0: form-ID array entry 1 = 01000813 (Made-Up-Full.esm)
    const uint LightForm = 2;                           // kind 0: form-ID array entry 2 = FE001001 (light plugin 1, MadeUpLight1.esm)

    internal static FakeSave Save() => new()
    {
        Groups = [(0, 4), (1, 1)],
        FormIds = [0x01000813, 0xFE001001],
        Records =
        [
            Rec(Sf(0x812), [Sf(0x800)], 10),                      // REFR from Starfield.esm
            Rec(FullForm, [Sf(0x800)], 20),                       // REFR from Made-Up-Full.esm
            Rec(Created(5), [Sf(0x800), LightForm], 30),          // created REFR pointing to Starfield.esm and the light plugin
            Rec(Created(6), [LightForm, LightForm], 40),          // created REFR pointing to the light plugin only
            Rec(Sf(0x814), [Sf(0x800)], 50),                      // ACHR from Starfield.esm
        ],
    };

    [Fact]
    public void The_report_adds_up_and_splits_changed_from_created()
    {
        var d = Save().Build();
        var g = SaveGame.Parse(d);
        var body = SaveBody.Parse(d, g);
        Assert.Empty(body.Warnings);
        var c = new SfsContainerStub(d);
        var r = SizeReport.Build(c.Container, g, body, 10);
        Assert.True(r.SectionsAddUp);
        Assert.True(r.RecordsAddUp);
        Assert.Empty(r.Warnings);
        var rec = r.ChangeRecords!;
        Assert.Equal(5, rec.Count);
        Assert.Equal(g.Sections.Single(s => s.Name == "change forms").Size, rec.Bytes);
        Assert.Equal(3, rec.Changed.Count);
        Assert.Equal(2, rec.Created.Count);
        Assert.Equal(rec.Bytes, rec.Changed.Bytes + rec.Created.Bytes);

        var refr = rec.ByType.Single(t => t.Record == "REFR");
        Assert.Equal((4L, 2L, 2L), (refr.Count, refr.ChangedCount, refr.CreatedCount));
        Assert.Equal("ACHR", rec.ByType.Single(t => t.Type == 1).Record);

        var plugins = rec.ByPlugin.ToDictionary(p => p.Plugin, p => p.Count);
        Assert.Equal(2, plugins["Starfield.esm"]);
        Assert.Equal(1, plugins["Made-Up-Full.esm"]);

        // Each created record counts once per plugin it points to, so the light plugin has both and Starfield.esm one.
        var points = rec.CreatedPointsTo.ToDictionary(p => p.Plugin, p => p.Count);
        Assert.Equal(2, points["MadeUpLight1.esm"]);
        Assert.Equal(1, points["Starfield.esm"]);
    }

    [Fact]
    public void The_size_command_prints_text_and_json_and_sums_the_rest()
    {
        string path = ToolRunner.WriteSfs(Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path);
            Assert.Equal(0, code);
            Assert.Equal("", err);
            Assert.Contains("Change records  5 records", text);
            Assert.Contains("created               2 records", text);
            Assert.Contains("change forms", text);
            Assert.Contains("with the script (Papyrus) data", text);

            (code, text, _) = ToolRunner.Run(output, "size", path, "--json", "--top", "1");
            Assert.Equal(0, code);
            var root = JsonDocument.Parse(text).RootElement;
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            var size = root.GetProperty("size");
            Assert.True(size.GetProperty("sectionsAddUp").GetBoolean());
            Assert.True(size.GetProperty("recordsAddUp").GetBoolean());
            Assert.Equal(11, size.GetProperty("sections").GetArrayLength());
            long sum = size.GetProperty("sections").EnumerateArray().Sum(s => s.GetProperty("size").GetInt64());
            Assert.Equal(size.GetProperty("unpackedSize").GetInt64(), sum);
            var rec = size.GetProperty("changeRecords");
            Assert.Equal(5, rec.GetProperty("count").GetInt64());
            // --top 1 keeps one type (REFR, the biggest) and sums the other (ACHR) in the rest.
            Assert.Equal(1, rec.GetProperty("byType").GetArrayLength());
            Assert.Equal("REFR", rec.GetProperty("byType")[0].GetProperty("record").GetString());
            var rest = rec.GetProperty("byTypeRest");
            Assert.Equal(1, rest.GetProperty("rows").GetInt32());
            Assert.Equal(1, rest.GetProperty("count").GetInt64());
            foreach (var key in new[] { "changed", "created", "byPlugin", "byPluginRest", "createdPointsTo", "createdPointsToRest" })
                Assert.True(rec.TryGetProperty(key, out _), $"no {key}");

            // --top 0 keeps every row.
            (_, text, _) = ToolRunner.Run(output, "size", path, "--json", "--top", "0");
            rec = JsonDocument.Parse(text).RootElement.GetProperty("size").GetProperty("changeRecords");
            Assert.Equal(2, rec.GetProperty("byType").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, rec.GetProperty("byTypeRest").ValueKind);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("--top", "abc")]
    [InlineData("--top", "-1")]
    public void A_bad_top_is_a_usage_error(string option, string value)
    {
        string path = ToolRunner.WriteSfs(Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path, option, value);
            Assert.Equal(2, code);
            Assert.Equal("", text);
            Assert.Contains("--top needs a whole number", err);

            (code, _, err) = ToolRunner.Run(output, "size", path, "--top");
            Assert.Equal(2, code);
            Assert.Contains("--top needs a value", err);

            (code, _, err) = ToolRunner.Run(output, "size", path, "--no-records");
            Assert.Equal(2, code);
            Assert.Contains("unknown option --no-records for 'size'", err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void An_older_save_gets_the_sections_only()
    {
        var save = Save();
        save.SaveVersion = 140;
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path);
            Assert.Equal(0, code);
            Assert.Contains("Change records  not read: this reader reads them for save version 153 only (this save is version 140)", text);
            Assert.Contains("change forms", text);

            (code, text, _) = ToolRunner.Run(output, "size", path, "--json");
            Assert.Equal(0, code);
            var size = JsonDocument.Parse(text).RootElement.GetProperty("size");
            Assert.Equal(JsonValueKind.Null, size.GetProperty("changeRecords").ValueKind);
            Assert.True(size.GetProperty("sectionsAddUp").GetBoolean());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_damaged_body_gives_the_sections_with_a_warning()
    {
        var save = new FakeSave { Groups = [(1, 1)], Records = [[0xC0, 0x00, 0x00, 0x00, 0x00, 0x00]] };
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path, "--redact");
            Assert.Equal(1, code);
            Assert.Contains("Change records  not read (see the warning)", text);
            Assert.Contains("warning: the change records can't be read (change record #0", err);
            Assert.DoesNotContain(Path.GetFileName(path), text + err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_walk_that_ends_early_is_a_warning_and_exit_1()
    {
        // Slot [5] one byte past the true end: the walk's own check names it, and size passes it on.
        var save = Save();
        save.Slot5Shift = 1;
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "size", path);
            Assert.Equal(1, code);
            Assert.Contains("warning: change records end at", err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_global_data_and_the_tail_are_split_into_parts_that_add_up()
    {
        var d = Save().Build();
        var g = SaveGame.Parse(d);
        var r = SizeReport.Build(new SfsContainerStub(d).Container, g, SaveBody.Parse(d, g), 0);
        Assert.Empty(r.Warnings);
        Assert.True(r.SectionsAddUp);
        Assert.Equal(d.LongLength, r.Sections.Sum(s => s.Size));
        Assert.DoesNotContain(r.Sections, s => s.Name == "table 3");
        Assert.Equal(["form ID array", "slot [1] section", "type directory", "string table", "procedural instance table"],
                     r.Sections.Select(s => s.Name).TakeLast(5));
        Assert.Equal(8, r.Sections.Single(s => s.Name == "slot [1] section").Size);
        Assert.Equal(SizeReport.ProceduralMeaning, r.Sections.Single(s => s.Name == "procedural instance table").Meaning);

        // Each table's entries by type add up to its section, with the sizes each special rule gives.
        var tables = r.GlobalData!;
        Assert.Equal(3, tables.Count);
        for (int i = 0; i < 3; i++)
        {
            var expected = FakeSave.EntriesOf(i + 1).ToDictionary(x => x.Type, x => (long)x.Bytes);
            Assert.Equal(expected.Count, tables[i].Entries);
            Assert.Equal(r.Sections.Single(s => s.Name == $"global data {i + 1}").Size, tables[i].Bytes);
            Assert.Equal(tables[i].Bytes, tables[i].ByType.Sum(x => x.Bytes));
            Assert.Equal(expected, tables[i].ByType.ToDictionary(x => x.Type, x => x.Bytes));
        }
        Assert.Equal("script (Papyrus) data", tables[2].ByType.Single(x => x.Type == 1001).Name);
        Assert.Equal("type 1009", tables[2].ByType.Single(x => x.Type == 1009).Name);

        Assert.Equal(new SizeStringTable(r.Sections.Single(s => s.Name == "string table").Offset, 2 + 4 + 5, 2), r.StringTable);
        var p = r.ProceduralInstances!;
        Assert.Equal((3L, 2L, 3L, "FF000A00"), (p.References, p.Runs, p.FormIdsInRuns, p.HighestFormId));
        Assert.Equal(Math.Round(100.0 * 0x201 / 0x3FF800, 2), p.RangeShare);
        Assert.Equal(12 + 3 * (4 + 4 + 12) + 4 + 4 + 16, p.Bytes);
    }

    [Fact]
    public void Each_global_data_rule_is_walked()
    {
        // Type 0 and 2: a file position. Type 3: a string-index list (VSVAL 2, two u16), then length and data. Type 1009:
        // the type word alone. Type 7: length and data.
        var bytes = new Writer().U32(0).U32(0x1234).U32(3).Vsval(2).U16(5).U16(6).U32(1).U8(0xAA).U32(1009)
            .U32(7).U32(3).Bytes([1, 2, 3]).U32(2).U32(0x5678).ToArray();
        var e = SaveTables.Walk(bytes, 0, bytes.Length, 5, "test");
        Assert.Equal([0u, 3u, 1009u, 7u, 2u], e.Select(x => x.Type));
        Assert.Equal([8L, 4 + 1 + 4 + 4 + 1, 4, 4 + 4 + 3, 8], e.Select(x => x.Size));
        Assert.Equal((uint?)0x1234, e[0].PointsTo);
        Assert.Equal((uint?)0x5678, e[4].PointsTo);
        Assert.Equal(2u, e[1].StringRefs);

        // One entry short of the section's end, or one entry too many, is an error that names the table.
        var ex = Assert.Throws<InvalidDataException>(() => SaveTables.Walk(bytes, 0, bytes.Length, 4, "test"));
        Assert.Contains("test: 4 entries end at", ex.Message);
        ex = Assert.Throws<InvalidDataException>(() => SaveTables.Walk(bytes, 0, bytes.Length, 6, "test"));
        Assert.Contains("test entry #5", ex.Message);
    }

    [Fact]
    public void A_procedural_table_with_no_references_has_no_blocks()
    {
        var bytes = new Writer().U32(0xFF000800).U32(0xFF000800).U32(0).ToArray();
        var p = SaveTables.ReadProcedural(bytes, 0);
        Assert.Equal((12L, 0u, 0u, (uint?)null), (p.Size, p.References, p.Runs, p.HighestFormId));
        Assert.Null(SaveTables.RangeShare(p.HighestFormId));
        Assert.Equal(100.0, SaveTables.RangeShare(SaveTables.CreatedLast));
        Assert.Null(SaveTables.RangeShare(0x00012345));
    }

    [Fact]
    public void The_size_json_has_the_global_data_and_the_tail()
    {
        string path = ToolRunner.WriteSfs(Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path, "--json", "--top", "2");
            Assert.Equal(0, code);
            Assert.Equal("", err);
            var size = JsonDocument.Parse(text).RootElement.GetProperty("size");
            var gd = size.GetProperty("globalData");
            Assert.Equal(3, gd.GetArrayLength());
            Assert.Equal("global data 1", gd[0].GetProperty("section").GetString());
            Assert.Equal(4, gd[0].GetProperty("entries").GetInt32());
            Assert.Equal(2, gd[0].GetProperty("byType").GetArrayLength());       // --top 2
            Assert.Equal(2, gd[0].GetProperty("byTypeRest").GetProperty("rows").GetInt32());
            var first = gd[2].GetProperty("byType")[0];
            Assert.Equal(1001u, first.GetProperty("type").GetUInt32());
            Assert.Equal(58, first.GetProperty("bytes").GetInt64());
            Assert.Equal(2, size.GetProperty("stringTable").GetProperty("strings").GetInt32());
            var p = size.GetProperty("proceduralInstances");
            Assert.Equal(3, p.GetProperty("references").GetInt64());
            Assert.Equal("FF000A00", p.GetProperty("highestFormId").GetString());
            Assert.Equal("FF000800", p.GetProperty("headerFirst").GetString());
            Assert.True(p.GetProperty("rangeShare").GetDouble() > 0);
            var names = size.GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("name").GetString()).ToList();
            Assert.Contains("procedural instance table", names);
            Assert.DoesNotContain("table 3", names);

            (_, text, _) = ToolRunner.Run(output, "size", path);
            Assert.Contains("global data 3: 3 entries", text);
            Assert.Contains("String table    2 strings, 11 bytes", text);
            Assert.Contains("Procedural instance table  3 references", text);
            Assert.Contains("Highest FormID in it: FF000A00, 0.0% of the way through", text);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_tail_that_does_not_read_falls_back_to_table_3_with_a_warning()
    {
        // No global data entries, so no string table position: the report keeps "table 3" whole.
        var save = Save();
        save.Tables = false;
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path);
            Assert.Equal(1, code);
            Assert.Contains("table 3", text);
            Assert.DoesNotContain("Procedural instance table", text);
            Assert.Contains("Change records  5 records", text);
            Assert.Contains("warning: the global data and the end of the save can't be walked (global data has no type 0 entry", err);

            (code, text, _) = ToolRunner.Run(output, "size", path, "--json");
            Assert.Equal(1, code);
            var size = JsonDocument.Parse(text).RootElement.GetProperty("size");
            Assert.Equal(JsonValueKind.Null, size.GetProperty("globalData").ValueKind);
            Assert.Equal(JsonValueKind.Null, size.GetProperty("proceduralInstances").ValueKind);
            Assert.Equal(8, size.GetProperty("sections").GetArrayLength());
            Assert.True(size.GetProperty("sectionsAddUp").GetBoolean());
        }
        finally { File.Delete(path); }

        // A procedural table whose runs cover fewer FormIDs than it has references is a warning too.
        var d = Save().Build();
        var g = SaveGame.Parse(d);
        long at = SaveTables.Read(d, g)!.ProceduralTable.Offset;
        BitConverter.GetBytes(4u).CopyTo(d, at + 8);       // the reference count
        var r = SizeReport.Build(new SfsContainerStub(d).Container, g, null, 10);
        Assert.Contains(r.Warnings, w => w.Contains("procedural instance"));
        Assert.Null(r.ProceduralInstances);
        Assert.Contains(r.Sections, s => s.Name == "table 3");
    }

    /// <summary>A container around made-up data without writing a file: the real loader on a temporary .sfs.</summary>
    sealed class SfsContainerStub
    {
        public SfsContainer Container { get; }
        public SfsContainerStub(byte[] inner)
        {
            string path = ToolRunner.WriteSfs(inner);
            try { Container = SfsContainer.Load(path); }
            finally { File.Delete(path); }
        }
    }
}
