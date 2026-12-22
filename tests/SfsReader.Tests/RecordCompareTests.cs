namespace SfsReader.Tests;

/// <summary>compare --plugin: one plugin's change records in two or more made-up saves.</summary>
public class RecordCompareTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A record of the made-up mod's form: entry <paramref name="entry"/> of the save's form-ID array.</summary>
    static byte[] Rec(uint entry, uint changeFlags, byte[] data, (uint Kind, uint Payload)[]? refs = null, ushort[]? strings = null)
    {
        var w = new Writer().U8(0x02 | 0x08 | 0x10 | 0x20).Ref(0, entry).U32(changeFlags)
            .Vsval((uint)(refs?.Length ?? 0)).Vsval((uint)(strings?.Length ?? 0)).Vsval((uint)data.Length);
        foreach (var (kind, payload) in refs ?? []) w.Ref(kind, payload);
        foreach (ushort s in strings ?? []) w.U16(s);
        return w.Bytes(data).ToArray();
    }

    static FakeSave Save(uint[] formIds, params byte[][] records) =>
        new() { FormIds = [.. formIds], Groups = [(0, (uint)records.Length)], Records = [.. records] };

    (int Code, string Out, string Err) Compare(FakeSave[] good, FakeSave[] bad, bool grouped, params string[] options)
    {
        string[] g = [.. good.Select(s => ToolRunner.WriteSfs(s.Build()))], b = [.. bad.Select(s => ToolRunner.WriteSfs(s.Build()))];
        try { return ToolRunner.Run(output, grouped ? ["compare", "--good", .. g, "--bad", .. b, .. options] : ["compare", .. g, .. b, .. options]); }
        finally { foreach (string f in g.Concat(b)) File.Delete(f); }
    }

    static string Lines(params string[] lines) => string.Join("\n", lines);
    static string Unix(string text) => text.Replace("\r\n", "\n");

    static readonly uint[] Ids = [0x01000801, 0x01000802, 0x01000803, 0x01000804, 0x01000805, 0x01000806];

    [Fact]
    public void Records_in_one_save_only_and_changed_records_are_listed_and_the_same_ones_are_not()
    {
        var a = Save(Ids, Rec(1, 2, [1]), Rec(2, 2, [1]), Rec(4, 2, [1, 2]), Rec(5, 2, [1], [(1, 0x10)]), Rec(6, 2, [1], null, [0]));
        var b = Save(Ids, Rec(1, 2, [1]), Rec(3, 2, [1]), Rec(4, 6, [1, 3]), Rec(5, 2, [1], [(1, 0x11)]), Rec(6, 2, [1], null, [1]));
        var (code, text, err) = Compare([a], [b], false, "--plugin", "made-up-full.ESM", "--redact");
        Assert.Equal(0, code);
        Assert.Equal(Lines(
            "A  (redacted)  (5 records of made-up-full.ESM)",
            "B  (redacted)  (5 records of made-up-full.ESM)",
            "",
            "Records in A only: 1",
            "  01000802 Made-Up-Full.esm:802",
            "    A: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "",
            "Records in B only: 1",
            "  01000803 Made-Up-Full.esm:803",
            "    B: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "",
            "Records in both that differ: 3",
            "  01000804 Made-Up-Full.esm:804",
            "    A: type 0, change 0x00000002, 0 refs, 0 strings, 2 bytes",
            "    B: type 0, change 0x00000006, 0 refs, 0 strings, 2 bytes",
            "    differs in: change flags, data",
            "  01000805 Made-Up-Full.esm:805",
            "    A: type 0, change 0x00000002, 1 refs, 0 strings, 1 bytes",
            "    B: type 0, change 0x00000002, 1 refs, 0 strings, 1 bytes",
            "    differs in: references",
            "  01000806 Made-Up-Full.esm:806",
            "    A: type 0, change 0x00000002, 0 refs, 1 strings, 1 bytes",
            "    B: type 0, change 0x00000002, 0 refs, 1 strings, 1 bytes",
            "    differs in: strings", "", ""), Unix(text));
        Assert.Contains("2 saves: 5 records of made-up-full.ESM differ", err);
    }

    [Fact]
    public void Records_and_their_references_are_matched_by_plugin_and_object_ID_when_the_plugin_lists_differ()
    {
        // The mod is plugin 1 in A and plugin 2 in B, so its form and the form it names have other FormIDs there.
        var a = Save([0x01000801, 0x01000900], Rec(1, 2, [1], [(0, 2)]));
        var b = Save([0x02000801, 0x02000900], Rec(1, 2, [1], [(0, 2)]));
        b.Full = ["Starfield.esm", "Made-Up-Other.esm", "Made-Up-Full.esm"];
        var (code, _, err) = Compare([a], [b], false, "--plugin", "Made-Up-Full.esm");
        Assert.Equal(0, code);
        Assert.Contains("2 saves: 0 records of Made-Up-Full.esm differ", err);

        // A plugin that only one save lists is a difference, not a mistake.
        (code, string text, _) = Compare([a], [b], false, "--plugin", "Made-Up-Other.esm");
        Assert.Equal(0, code);
        Assert.Contains("(Made-Up-Other.esm isn't in its plugin list)", text);

        (code, _, err) = Compare([a], [b], false, "--plugin", "Mistyped.esm");
        Assert.Equal(1, code);
        Assert.Contains("warning: Mistyped.esm isn't in any of these saves' plugin lists", err);
    }

    [Fact]
    public void Good_and_bad_list_the_records_that_differ_between_every_good_save_and_every_bad_one()
    {
        // 801: in both bad saves only. 802: in one bad save only (left out). 803: the bad saves differ from the good
        // ones, each in its own way. 804: one bad save is like a good one (left out). 805: in both good saves only.
        FakeSave[] good =
        [
            Save(Ids, Rec(3, 2, [1]), Rec(4, 2, [1]), Rec(5, 2, [1])),
            Save(Ids, Rec(3, 2, [1]), Rec(4, 2, [2]), Rec(5, 2, [1])),
        ];
        FakeSave[] bad =
        [
            Save(Ids, Rec(1, 2, [1]), Rec(2, 2, [1]), Rec(3, 2, [8]), Rec(4, 2, [2])),
            Save(Ids, Rec(1, 2, [1, 1]), Rec(3, 2, [9]), Rec(4, 2, [3])),
        ];
        var (code, text, err) = Compare(good, bad, true, "--plugin", "Made-Up-Full.esm", "--redact");
        Assert.Equal(0, code);
        Assert.EndsWith(Lines(
            "Records in every bad save and no good one: 1",
            "  01000801 Made-Up-Full.esm:801",
            "    Bad 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Bad 2: type 0, change 0x00000002, 0 refs, 0 strings, 2 bytes",
            "",
            "Records in every good save and no bad one: 1",
            "  01000805 Made-Up-Full.esm:805",
            "    Good 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Good 2: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "",
            "Other records that differ between every good save and every bad one: 1",
            "  01000803 Made-Up-Full.esm:803",
            "    Bad 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Bad 2: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Good 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Good 2: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    differs in: data", "", ""), Unix(text));
        Assert.Contains("4 saves: 3 records of Made-Up-Full.esm differ", err);
    }

    [Fact]
    public void Parts_that_only_some_good_and_bad_saves_differ_in_are_named_apart()
    {
        // 801: the data differs in every pair, the change flags only from Bad 2's. 802: no part differs in every pair.
        FakeSave good = Save(Ids, Rec(1, 2, [1]), Rec(2, 2, [1]));
        FakeSave[] bad = [Save(Ids, Rec(1, 2, [8]), Rec(2, 6, [1])), Save(Ids, Rec(1, 6, [9]), Rec(2, 2, [2]))];
        var (code, text, _) = Compare([good], bad, true, "--plugin", "Made-Up-Full.esm", "--redact");
        Assert.Equal(0, code);
        Assert.EndsWith(Lines(
            "Other records that differ between every good save and every bad one: 2",
            "  01000801 Made-Up-Full.esm:801",
            "    Bad 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Bad 2: type 0, change 0x00000006, 0 refs, 0 strings, 1 bytes",
            "    Good 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    differs in: data",
            "    differs between some of the saves only: change flags",
            "  01000802 Made-Up-Full.esm:802",
            "    Bad 1: type 0, change 0x00000006, 0 refs, 0 strings, 1 bytes",
            "    Bad 2: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    Good 1: type 0, change 0x00000002, 0 refs, 0 strings, 1 bytes",
            "    differs between some of the saves only: change flags, data", "", ""), Unix(text));
    }

    [Fact]
    public void Quests_and_plugin_together_are_a_usage_error()
    {
        var (code, _, err) = ToolRunner.Run(output, "compare", "a.sfs", "b.sfs", "--quests", "--plugin", "Made-Up-Full.esm");
        Assert.Equal(2, code);
        Assert.Contains("compare takes --quests or --plugin, not both", err);
    }
}
