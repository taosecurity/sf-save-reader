using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>The outposts command on made-up saves (FORMAT.md, "Outposts"). Every beacon, cell, location and object is
/// invented; only the game's own beacon and keyword form numbers are real.</summary>
public class OutpostTests(Xunit.Abstractions.ITestOutputHelper output)
{
    const uint Beacon = 0x2C60E9, BelongsTo = 0x54BA6, MarkerLink = 0x38C0B, LocTypeOutpost = 0x234F1;

    /// <summary>A created reference: its cell, its base object, itself, then these (refid kind, payload) references.</summary>
    static byte[] Created(uint id, uint cell, (uint Kind, uint Payload) @base, uint changeFlags, params (uint Kind, uint Payload)[] more)
    {
        var w = new Writer().U8(0x0A).Ref(2, id).U32(changeFlags).Vsval((uint)more.Length + 3).Ref(2, cell).Ref(@base.Kind, @base.Payload).Ref(2, id);
        foreach (var (kind, payload) in more) w.Ref(kind, payload);
        return w.ToArray();
    }

    internal static byte[] Location(uint id, params (uint Kind, uint Payload)[] names)
    {
        var w = new Writer().U8(0x0A).Ref(2, id).U32(0x1).Vsval((uint)names.Length + 1).Ref(2, id);
        foreach (var (kind, payload) in names) w.Ref(kind, payload);
        return w.ToArray();
    }

    /// <summary>Two outposts: FF000820 with four linked objects in two cells, a marker and a location, and FF000840, a
    /// faction beacon with nothing linked and no marker. A third outpost location belongs to no beacon.</summary>
    internal static FakeSave Save() => new()
    {
        Full = ["Starfield.esm", "SFBGS050.esm"],
        FormIds = [0x01038AC9, 0x01000777],                                                    // a faction beacon, a made-up keyword
        Groups = [(0, 12), (1, 1), (36, 3)],
        Records =
        [
            Created(0x820, 0x700, (1, Beacon), 0x1, (1, BelongsTo), (2, 0x820), (1, MarkerLink), (2, 0x821)),   // links to itself, too
            Created(0x821, 0x700, (1, 0x34), 0x1, (2, 0x830), (1, BelongsTo), (2, 0x820)),                      // the marker
            Created(0x822, 0x700, (1, 0x900), 0x1, (1, BelongsTo), (2, 0x820)),
            Created(0x823, 0x701, (1, 0x900), 0x1, (1, 0x399), (1, BelongsTo), (2, 0x820)),
            Created(0x826, 0x700, (1, 0x901), 0x1, (2, 0x820)),                                 // names the beacon, but not as its owner
            Created(0x827, 0x700, (2, 0x700), 0x8001),                                          // names no base object: still an object in the cell
            Created(0x828, 0x702, (1, 0x901), 0x1, (1, BelongsTo), (2, 0x899)),                 // belongs to something else
            Created(0x829, 0x702, (1, 0x901), 0x1),
            // No change flags, and only two references: the cell and itself.
            new Writer().U8(0x08).Ref(2, 0x82A).Vsval(2).Ref(2, 0x702).Ref(2, 0x82A).ToArray(),
            Created(0x840, 0x702, (0, 1), 0x1),
            Created(0x841, 0x703, (1, Beacon), 0x8001),                                         // 0x8000 set: the second reference isn't the base
            new Writer().U8(0x0A).Ref(1, 0x950).U32(0x1).Vsval(3).Ref(2, 0x703).Ref(1, Beacon).Ref(1, 0x950).ToArray(), // a plugin's reference
            Created(0x824, 0x700, (1, 0x902), 0x1, (1, BelongsTo), (2, 0x820)),                 // an actor
            Location(0x830, (1, LocTypeOutpost)),
            Location(0x831, (0, 2), (1, LocTypeOutpost)),
            Location(0x832, (1, 0x903)),                                                        // not an outpost
        ],
    };

    (int Code, string Out, string Err) Run(FakeSave save, params string[] options)
    {
        string path = ToolRunner.WriteSfs(save.Build());
        try { return ToolRunner.Run(output, ["outposts", path, .. options]); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Lists_each_outpost_with_its_location_and_linked_objects()
    {
        var (code, text, err) = Run(Save());
        Assert.Equal(0, code);
        Assert.Equal("", err);
        Assert.Equal(
        [
            "Outposts        2",
            "  beacon FF000820 in cell FF000700, location FF000830",
            "            4  linked objects in 2 cell(s): 3 in FF000700, 1 in FF000701",
            "              2  Starfield.esm:900",
            "              1  Starfield.esm:34",
            "              1  Starfield.esm:902",
            "            2  other created objects in the beacon's cell",
            "  beacon FF000840 in cell FF000702, location not found",
            "            0  linked objects",
            "            3  other created objects in the beacon's cell",
            "Outpost locations that no beacon leads to (a quest's, for example)",
            "  FF000831  names SFBGS050.esm:777",
        ], text.Replace("\r", "").Split('\n')[..12]);
        Assert.Contains("Note: the object counts are a floor.", text);
        Assert.Contains("which planet an outpost is on", text);
    }

    [Fact]
    public void Json_holds_the_same_outposts()
    {
        var (code, text, _) = Run(Save(), "--json", "--redact");
        Assert.Equal(0, code);
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal("(redacted)", root.GetProperty("file").GetString());
        var outposts = root.GetProperty("outposts").EnumerateArray().ToList();
        Assert.Equal(["FF000820", "FF000840"], outposts.Select(o => o.GetProperty("beacon").GetString()));
        Assert.Equal(["2C60E9", "38AC9"], outposts.Select(o => o.GetProperty("beaconObject").GetProperty("localId").GetString()));
        Assert.Equal(["FF000830", null], outposts.Select(o => o.GetProperty("location").GetString()));
        Assert.Equal([4, 0], outposts.Select(o => o.GetProperty("linkedObjects").GetInt32()));
        Assert.Equal([2, 3], outposts.Select(o => o.GetProperty("otherObjectsInBeaconCell").GetInt32()));
        Assert.Equal([3, 1], outposts[0].GetProperty("cells").EnumerateArray().Select(c => c.GetProperty("objects").GetInt32()));
        Assert.Equal([2, 1, 1], outposts[0].GetProperty("kinds").EnumerateArray().Select(k => k.GetProperty("objects").GetInt32()));
        var other = Assert.Single(root.GetProperty("otherOutpostLocations").EnumerateArray());
        Assert.Equal("FF000831", other.GetProperty("location").GetString());
        Assert.Equal("777", Assert.Single(other.GetProperty("names").EnumerateArray()).GetProperty("localId").GetString());
        Assert.Equal(2, root.GetProperty("notes").GetArrayLength());
    }

    [Fact]
    public void Text_shows_the_five_most_common_kinds_and_sums_the_rest()
    {
        var save = Save();
        for (uint i = 0; i < 4; i++) save.Records.Insert(5, Created(0x860 + i, 0x700, (1, 0x910 + i), 0x1, (1, BelongsTo), (2, 0x820)));
        save.Groups[0] = (0, 16);
        var (_, text, _) = Run(save);
        Assert.Contains("            8  linked objects in 2 cell(s)", text);
        Assert.Contains("              2  of 2 other kinds", text);
        Assert.DoesNotContain("Starfield.esm:913", text);
        Assert.Contains("\"localId\": \"913\"", Run(save, "--json").Out);
    }

    [Fact]
    public void Created_hazards_count_like_other_objects()
    {
        var save = Save();
        save.Groups.Add((38, 3));
        save.Records.Add(Created(0x870, 0x700, (1, 0x920), 0x1));                               // in the beacon's cell
        save.Records.Add(Created(0x871, 0x700, (1, 0x920), 0x1, (1, BelongsTo), (2, 0x820)));   // in the cell, and linked
        save.Records.Add(Created(0x872, 0x701, (1, 0x920), 0x1));                               // in another cell
        var (code, text, _) = Run(save);
        Assert.Equal(0, code);
        Assert.Contains("            5  linked objects in 2 cell(s): 4 in FF000700, 1 in FF000701", text);
        Assert.Contains("              1  Starfield.esm:920", text);
        Assert.Contains("            3  other created objects in the beacon's cell\n  beacon FF000840", text.Replace("\r", ""));
    }

    [Fact]
    public void A_save_without_outposts_says_so()
    {
        var (code, text, err) = Run(new FakeSave());
        Assert.Equal(0, code);
        Assert.Equal("", err);
        Assert.StartsWith("Outposts        0", text);
        Assert.DoesNotContain("no beacon leads to", text);
    }
}
