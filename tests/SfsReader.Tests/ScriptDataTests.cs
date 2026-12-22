using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>The script data parts, the script types by bytes and the procedural key kinds of `size` (FORMAT.md, "The
/// script (Papyrus) data" and "The procedural instance table"). Every script, object and value is made up.</summary>
public class ScriptDataTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static readonly string[] Names = ["MadeUpShip", "MadeUpTank", "madeupship", "state", "Row", "text"];

    /// <summary>Script data with every part and every kind of variable. Ship object 1 holds array 21 (structs), whose
    /// element is struct 11, which holds array 22; tank object 2 holds array 22 too, but later in the file. Struct 12
    /// belongs to nothing. <paramref name="restBytes"/> bytes follow that aren't decoded.</summary>
    static Writer Data(byte lastVariable = 3, ulong dataObject = 2)
    {
        var w = new Writer().U16(10).U32((uint)Names.Length);
        foreach (var s in Names) w.Str(s);
        w.U32(0).U32(0);                                                           // no script types, no struct types
        w.U32(3);                                                                  // three attached objects
        w.U64(1).U32(0).U16(0).U16(0).Ref(2, 0x812).U8(0);                         // 20 bytes
        w.U64(2).U32(1).U16(3).U16(0).Ref(2, 0x813).U8(0).U8(0xEE);                // handle kind 3: 21 bytes
        w.U64(3).U32(2).U16(0).U16(0).Ref(2, 0x814).U8(0);                         // the first script in another letter case
        w.U32(1).U64(4).U32(1);                                                    // one detached object
        w.U32(2).U64(11).U32(4).U64(12).U32(4);                                    // two structs
        w.U32(2).U64(21).U8(7).U32(4).U32(1).U64(22).U8(3).U32(2);                 // an array of 1 struct, an array of 2 ints
        w.U32(9).U32(1).U32(5).U8(0);                                              // next stack ID, one stack
        w.U32(2);                                                                  // two objects have variables
        w.U64(1).U8(0x40 | 0x04 | 0x80).U32(3).U32(0).U32(0).U32(6)                // state, both optional fields, 6 variables
            .U8(0).U8(1).U32(0).U64(2).U8(2).U32(5).U8(5).U8(1).U8(6).U8(4).F32(1)
            .U8(17).U32(4).U64(21)
            .U32(1).U32(7).U32(1).U32(8).U32(2).U32(8).U32(9);                     // one guard with two lists
        w.U64(dataObject).U8(0x20).U32(2).U8(13).U64(22).U8(lastVariable).U32(5);  // no state
        w.U64(11).U8(0).U32(1).U8(13).U64(22);                                     // struct 11 holds array 22
        w.U64(12).U8(0).U32(1).U8(7).U32(4).U64(0);                                // struct 12: an empty struct variable
        w.U64(21).U8(7).U32(4).U64(11);                                            // array 21 holds struct 11
        w.U64(22).U8(3).U32(1).U8(3).U32(2);
        return w.Bytes(new byte[7]);
    }

    static PapyrusReport Read(Writer data)
    {
        var d = new FakeSave { ScriptData = data.ToArray() }.Build();
        return PapyrusData.Read(d, SaveTables.Read(d, SaveGame.Parse(d))!);
    }

    [Fact]
    public void Every_part_is_counted_and_the_parts_add_up_to_the_entry()
    {
        var data = Data();
        var r = Read(data);
        Assert.Null(r.Stopped);
        Assert.Equal(data.Length + 8, r.Bytes);                                    // the entry's type and length come first
        Assert.Equal(r.Bytes, r.Parts.Sum(p => p.Bytes));
        (string, long?, long)[] expected =
        [
            ("header", 1, 10), ("strings", 6, 4 + 6 * 2 + 10 + 10 + 10 + 5 + 3 + 4), ("types", 0, 8), ("object table", 3, 4 + 20 + 21 + 20),
            ("detached objects", 1, 16), ("struct table", 2, 28), ("array table", 2, 4 + 17 + 13), ("stack table", 1, 13),
            ("object data", 2, 4 + 93 + 27), ("struct data", 2, 22 + 26), ("array data", 2, 21 + 18), ("the rest", null, 7),
        ];
        Assert.Equal(expected, r.Parts.Select(p => (p.Name, p.Count, p.Bytes)));
    }

    [Fact]
    public void Structs_and_arrays_count_for_the_script_object_that_leads_to_them()
    {
        var r = Read(Data());
        // Both spellings of the ship script are one row. The tank object names array 22 in its own variables, so the
        // array counts for it, not for the ship object that reaches it through array 21 and struct 11.
        Assert.Equal(
        [
            new PapyrusScript("MadeUpShip", 2, 20 + 20 + 93 + (17 + 21) + (12 + 22)),
            new PapyrusScript("MadeUpTank", 2, 21 + 12 + 27 + (13 + 18)),
        ], r.Scripts);
        Assert.Equal(12 + 26, r.UnheldBytes);
        // The scripts, the unheld data and the parts that belong to no script make the whole entry again.
        long counts = 4 * 5;                                                       // the count before each of five tables
        long other = r.Parts.Where(p => p.Name is "header" or "strings" or "types" or "stack table" or "the rest").Sum(p => p.Bytes);
        Assert.Equal(r.Bytes, r.Scripts!.Sum(s => s.Bytes) + r.UnheldBytes + counts + other);
    }

    [Fact]
    public void A_part_that_does_not_read_is_in_the_rest_with_a_warning()
    {
        var r = Read(Data(lastVariable: 99));
        Assert.StartsWith("object data: unknown variable type 99 at 0x", r.Stopped);
        Assert.Equal(["stack table", "the rest"], r.Parts.TakeLast(2).Select(p => p.Name));
        Assert.Equal(4 + 93 + 27 + (22 + 26) + (21 + 18) + 7, r.Parts[^1].Bytes);
        Assert.Equal(r.Bytes, r.Parts.Sum(p => p.Bytes));
        Assert.Null(r.Scripts);
        Assert.Contains("belong to script object 63, which isn't in the object table", Read(Data(dataObject: 0x63)).Stopped);

        string path = ToolRunner.WriteSfs(new FakeSave { ScriptData = Data(lastVariable: 99).ToArray() }.Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path);
            Assert.Equal(1, code);
            Assert.Contains("warning: the script data can't be read to its end (object data: unknown variable type 99", err);
            Assert.Contains("the rest: everything from the part that can't be read", text);
            Assert.DoesNotContain("Script types (", text);
            (_, text, _) = ToolRunner.Run(output, "size", path, "--json");
            Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(text).RootElement.GetProperty("size").GetProperty("scriptData")
                .GetProperty("byScript").ValueKind);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Size_shows_the_script_types_and_the_key_kinds()
    {
        var save = new FakeSave
        {
            ScriptData = Data().ToArray(),
            ProceduralRuns = [(0xFF000800, 6)],
            KeyWords = [0, 0, 0, 0xA1234567, 0x6B676370, 0x0009A803],              // 0x6B676370 is "pcgk"
        };
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "size", path, "--top", "1");
            Assert.Equal(0, code);
            Assert.Equal("", err);
            Assert.Contains("  object table: one row for each script object", text);
            Assert.Contains("         2  MadeUpShip", text);
            Assert.Contains("(1 more script types)", text);
            Assert.Contains("(structs and arrays that belong to no script object)", text);
            Assert.Contains("             3  50.0%  parent: ", text);

            (_, text, _) = ToolRunner.Run(output, "size", path, "--json", "--top", "1");
            var size = JsonDocument.Parse(text).RootElement.GetProperty("size");
            var script = size.GetProperty("scriptData");
            Assert.Equal(12, script.GetProperty("parts").GetArrayLength());
            Assert.Equal("MadeUpShip", script.GetProperty("byScript")[0].GetProperty("script").GetString());
            Assert.Equal(1, script.GetProperty("byScriptRest").GetProperty("rows").GetInt32());
            Assert.Equal(38, script.GetProperty("unheldBytes").GetInt64());
            Assert.Equal([("parent", 3L), ("generated", 1L), ("other", 1L), ("pcgk", 1L)],
                size.GetProperty("proceduralInstances").GetProperty("keyKinds").EnumerateArray()
                    .Select(k => (k.GetProperty("kind").GetString()!, k.GetProperty("references").GetInt64())));
        }
        finally { File.Delete(path); }
    }
}
