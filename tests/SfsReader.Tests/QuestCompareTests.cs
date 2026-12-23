namespace SfsReader.Tests;

/// <summary>compare --quests: the quests that differ between two made-up saves.</summary>
public class QuestCompareTests(Xunit.Abstractions.ITestOutputHelper output)
{
    const uint Flags = 0x2, Stages = 0x80000000, Objectives = 0x20000000;

    /// <summary>A quest record: its refid, the change flags and the data of the blocks.</summary>
    static byte[] Quest(uint kind, uint payload, uint changeFlags, Writer data)
    {
        var d = data.ToArray();
        return new Writer().U8(0x02 | 0x08 | 0x20).Ref(kind, payload).U32(changeFlags).Vsval(1).Vsval((uint)d.Length)
            .Ref(kind, payload).Bytes(d).ToArray();
    }

    internal static byte[] Running(uint id, ushort stage) => Quest(1, id, Flags | Stages, new Writer().U32(1).Vsval(1).U16(stage).U8(1));

    internal static FakeSave Save(params byte[][] quests) => new() { Groups = [(8, (uint)quests.Length)], Records = [.. quests] };

    (int Code, string Out, string Err) Compare(FakeSave a, FakeSave b, params string[] options)
    {
        string pa = ToolRunner.WriteSfs(a.Build()), pb = ToolRunner.WriteSfs(b.Build());
        try { return ToolRunner.Run(output, ["compare", pa, pb, .. options]); }
        finally { File.Delete(pa); File.Delete(pb); }
    }

    /// <summary>compare with the saves in two groups.</summary>
    (int Code, string Out, string Err) CompareGroups(FakeSave[] good, FakeSave[] bad, params string[] options)
    {
        string[] g = [.. good.Select(s => ToolRunner.WriteSfs(s.Build()))], b = [.. bad.Select(s => ToolRunner.WriteSfs(s.Build()))];
        try { return ToolRunner.Run(output, ["compare", "--good", .. g, "--bad", .. b, .. options]); }
        finally { foreach (string f in g.Concat(b)) File.Delete(f); }
    }

    static string Lines(params string[] lines) => string.Join("\n", lines);
    static string Unix(string text) => text.Replace("\r\n", "\n");

    [Fact]
    public void Each_kind_of_difference_is_listed_and_the_same_quests_are_not()
    {
        var a = Save(
            Running(0x101, 10),                                                                    // the same in both
            Running(0x102, 20),                                                                    // finished in B
            Quest(1, 0x103, Flags | Stages | Objectives, new Writer().U32(1)
                .Vsval(2).U16(10).U8(1).U16(20).U8(0).Vsval(2).U32(5).U32(1).U32(0).U32(6).U32(0).U32(0)),
            Quest(1, 0x105, Flags, new Writer().U32(0)));                                          // stopped, nothing done: like no record
        var b = Save(
            Running(0x101, 10),
            Quest(1, 0x102, Flags | Stages, new Writer().U32(2).Vsval(2).U16(20).U8(1).U16(200).U8(1)),
            Quest(1, 0x103, Flags | Stages | Objectives, new Writer().U32(1)
                .Vsval(2).U16(10).U8(1).U16(20).U8(1).Vsval(1).U32(5).U32(3).U32(0)),
            Running(0x104, 30),
            Quest(1, 0x106, Flags | Stages, new Writer().U32(2).Vsval(1).U16(50).U8(1)));          // started and finished in between
        var (code, text, err) = Compare(a, b, "--quests");
        Assert.Equal(0, code);
        Assert.Contains(Lines(
            "Quests running in A only: 1",
            "  00000102 Starfield.esm:102",
            "    A: running, stage 20",
            "    B: stopped, completed, stage 200",
            "    stages done in B only: 200",
            "",
            "Quests running in B only: 1",
            "  00000104 Starfield.esm:104",
            "    A: no record",
            "    B: running, stage 30",
            "    stages done in B only: 30",
            "",
            "Quests running in both that differ: 1",
            "  00000103 Starfield.esm:103",
            "    A: running, stage 10",
            "    B: running, stage 20",
            "    stages done in B only: 20",
            "    objectives: A 5=1; B 5=3",
            "",
            "Quests running in neither that differ: 1",
            "  00000106 Starfield.esm:106",
            "    A: no record",
            "    B: stopped, completed, stage 50",
            "    stages done in B only: 50",
            "",
            "Note: objectives are shown as index=state"), Unix(text));
        Assert.DoesNotContain("Starfield.esm:101", text);
        Assert.DoesNotContain("Starfield.esm:105", text);
        Assert.Contains("4 quest records in A, 5 in B: 4 quests differ, 0 records not decoded", err);
    }

    [Fact]
    public void A_lower_stage_done_in_one_save_only_is_a_difference()
    {
        var a = Save(Quest(1, 0x101, Flags | Stages, new Writer().U32(1).Vsval(2).U16(10).U8(1).U16(30).U8(1)));
        var (code, text, _) = Compare(a, Save(Running(0x101, 30)), "--quests");
        Assert.Equal(0, code);
        Assert.Contains("Quests running in both that differ: 1", text);
        Assert.Contains("stages done in A only: 10", text);
    }

    [Fact]
    public void Quests_are_matched_by_plugin_and_object_ID_when_the_plugin_lists_differ()
    {
        // The same mod quest has the FormID 01000801 in A and 02000801 in B, where another plugin loads before it.
        FakeSave With(uint formId, params string[] full)
        {
            var s = Save(Quest(0, 1, Flags | Stages, new Writer().U32(1).Vsval(1).U16(10).U8(1)));
            s.Full = [.. full];
            s.FormIds = [formId];
            return s;
        }
        var a = With(0x01000801, "Starfield.esm", "Made-Up-Full.esm");
        var (code, text, err) = Compare(a, With(0x02000801, "Starfield.esm", "Made-Up-Other.esm", "Made-Up-Full.esm"), "--quests");
        Assert.Equal(0, code);
        Assert.Contains("0 quests differ", err);

        // The same FormID, but another mod's quest: two differences, and each save lacks the other's plugin.
        (code, text, _) = Compare(a, With(0x01000801, "Starfield.esm", "Made-Up-Other.esm"), "--quests");
        Assert.Equal(0, code);
        Assert.Contains("Quests running in A only: 1", text);
        Assert.Contains("Quests running in B only: 1", text);
        Assert.Contains("no record (its plugin isn't in this save's list)", text);
    }

    [Fact]
    public void A_quest_that_does_not_decode_is_said_and_not_compared()
    {
        var bad = Save(Quest(1, 0x101, Flags, new Writer().U32(1).U8(0)));   // a byte left over
        var (code, text, err) = Compare(Save(Running(0x101, 10)), bad, "--quests");
        Assert.Equal(1, code);
        Assert.DoesNotContain("Starfield.esm:101", text);
        Assert.Contains("not decoded, so not compared: B: quest 00000101 Starfield.esm:101", err);
        Assert.Contains("0 quests differ, 1 records not decoded", err);
    }

    [Fact]
    public void Without_quests_compare_shows_the_header_plugins_and_sections_and_redact_hides_the_names()
    {
        var (_, text, _) = Compare(Save(Running(0x101, 10)), Save(Running(0x101, 20)));
        Assert.Contains("Header fields that differ:", text);
        Assert.DoesNotContain("Quests running", text);

        (_, text, _) = Compare(Save(Running(0x101, 10)), Save(Running(0x101, 20)), "--quests", "--redact");
        Assert.DoesNotContain("Header fields that differ:", text);
        Assert.StartsWith(Lines("A  (redacted)", "B  (redacted)", ""), Unix(text));
    }

    static byte[] Finished(uint id, ushort stage) => Quest(1, id, Flags | Stages, new Writer().U32(2).Vsval(1).U16(stage).U8(1));
    static byte[] WithObjective(uint id, uint state) =>
        Quest(1, id, Flags | Objectives, new Writer().U32(1).Vsval(1).U32(5).U32(state).U32(0));

    [Fact]
    public void Good_and_bad_list_what_every_save_of_one_group_has_and_none_of_the_other()
    {
        FakeSave[] good =
        [
            Save(Running(0x101, 10), Running(0x103, 10), Running(0x104, 10), Finished(0x105, 200), WithObjective(0x106, 1)),
            Save(Running(0x101, 10), Running(0x104, 10), Finished(0x105, 200), WithObjective(0x106, 1)),
        ];
        FakeSave[] bad =
        [
            Save(Running(0x101, 10), Running(0x102, 20), Running(0x103, 10), Finished(0x105, 100), WithObjective(0x106, 3), Running(0x107, 5)),
            Save(Running(0x101, 10), Running(0x102, 30), Running(0x103, 10), Finished(0x105, 100), WithObjective(0x106, 3)),
        ];
        var (code, text, err) = CompareGroups(good, bad, "--quests", "--redact");
        Assert.Equal(0, code);
        // Not listed: 101 (the same in all), 103 (in one good save too) and 107 (in one bad save only).
        // 102 runs in both bad saves, but at different stages, so no stage is listed.
        Assert.StartsWith(Lines(
            "Good 1  (redacted)",
            "Good 2  (redacted)",
            "Bad 1  (redacted)",
            "Bad 2  (redacted)",
            "",
            "Quests running in every bad save and no good one: 1",
            "  00000102 Starfield.esm:102",
            "    every bad save, no good one: running",
            "",
            "Quests running in every good save and no bad one: 1",
            "  00000104 Starfield.esm:104",
            "    every good save, no bad one: running; stages done 10",
            "",
            "Other quests with state that every save of one group has and none of the other: 2",
            "  00000105 Starfield.esm:105",
            "    every bad save, no good one: stages done 100",
            "    every good save, no bad one: stages done 200",
            "  00000106 Starfield.esm:106",
            "    every bad save, no good one: objectives 5=3",
            "    every good save, no bad one: objectives 5=1",
            "",
            "Note: objectives are shown as index=state"), Unix(text));
        Assert.Contains("2 good and 2 bad saves: 4 quests tell them apart, 0 records not decoded", err);
    }

    static byte[] WithFlags(uint id, uint questFlags) => Quest(1, id, Flags, new Writer().U32(questFlags));

    [Fact]
    public void Good_and_bad_tell_a_quest_that_is_starting_or_stopping_from_one_that_is_running_or_stopped()
    {
        const uint starting = 0x81, running = 0x1, stopping = 0x80;
        FakeSave[] good =
        [
            Save(WithFlags(0x101, running), WithFlags(0x104, starting)),
            Save(WithFlags(0x101, running)),
        ];
        FakeSave[] bad =
        [
            Save(WithFlags(0x101, starting), WithFlags(0x102, starting), WithFlags(0x103, stopping), WithFlags(0x104, starting), WithFlags(0x105, starting)),
            Save(WithFlags(0x101, starting), WithFlags(0x102, starting), WithFlags(0x103, stopping), WithFlags(0x104, starting), WithFlags(0x105, running)),
        ];
        var (code, text, _) = CompareGroups(good, bad, "--quests");
        Assert.Equal(0, code);
        // Not listed: 104 (starting in one good save too).
        Assert.Contains(Lines(
            "Quests running in every bad save and no good one: 2",
            "  00000102 Starfield.esm:102",
            "    every bad save, no good one: starting",
            "  00000105 Starfield.esm:105",
            "    every bad save, no good one: running or starting",
            "",
            "Quests running in every good save and no bad one: 0",
            "",
            "Other quests with state that every save of one group has and none of the other: 2",
            "  00000101 Starfield.esm:101",
            "    every bad save, no good one: starting",
            "    every good save, no bad one: running",
            "  00000103 Starfield.esm:103",
            "    every bad save, no good one: stopping",
            ""), Unix(text));
    }

    [Fact]
    public void Good_and_bad_leave_out_a_quest_that_does_not_decode_in_one_save()
    {
        var damaged = Save(Quest(1, 0x101, Flags, new Writer().U32(1).U8(0)));   // a byte left over
        var (code, text, err) = CompareGroups([Save()], [Save(Running(0x101, 10)), damaged], "--quests");
        Assert.Equal(1, code);
        Assert.DoesNotContain("Starfield.esm:101", text);
        Assert.Contains("not decoded, so not compared: Bad 2: quest 00000101 Starfield.esm:101", err);
    }

    [Fact]
    public void Good_and_bad_usage_errors_say_what_is_missing()
    {
        const string order = "fix: every save goes after --good or --bad;";
        const string once = "fix: give each save once, after --good or after --bad;";
        const string empty = "fix: give each save's file name; a variable or pattern in the command may have come out empty;";
        void Refused(string fix, string expected, params string[] args)
        {
            var (code, text, err) = ToolRunner.Run(output, ["compare", .. args]);
            Assert.Equal(2, code);
            Assert.Equal("", text);
            Assert.Contains(expected, err);
            Assert.Contains(fix, err);
        }
        Refused(order, "--good and --bad each need one or more saves", "--good", "a.sfs", "--quests");
        Refused(order, "--good and --bad each need one or more saves", "--good", "--bad", "a.sfs", "--quests");
        Refused("fix: add --quests, or --plugin with a plugin's file name;", "--good and --bad go with --quests or --plugin", "--good", "a.sfs", "--bad", "b.sfs");
        Refused("fix: every save goes after --good or --bad, and a path with spaces goes in quotes;", "unexpected argument 'c.sfs'", "c.sfs", "--good", "a.sfs", "--bad", "b.sfs", "--quests");
        Refused(once, "b.sfs is in both --good and --bad", "--good", "a.sfs", "b.sfs", "--bad", "b.sfs", "--quests");
        Refused(empty, "a save after --good or --bad has an empty name", "--good", "", "--bad", "b.sfs", "--quests");
        Refused(empty, "a save after --good or --bad has an empty name", "--good", "a.sfs", "--bad", "b.sfs", "", "--quests");

        var (code, _, err) = ToolRunner.Run(output, "quests", "a.sfs", "--good", "b.sfs");
        Assert.Equal(2, code);
        Assert.Contains("unknown option --good for 'quests'", err);
    }

    [Theory]
    [InlineData("--quests")]
    [InlineData("--plugin", "Made-Up-Full.esm")]
    public void One_save_given_twice_in_a_group_is_a_usage_error(params string[] what)
    {
        foreach (var (group, saves) in new[]
                 {
                     ("--bad", new[] { "--good", "a.sfs", "--bad", "twice.sfs", "c.sfs", "twice.sfs" }),
                     ("--good", ["--good", "twice.sfs", Path.GetFullPath("twice.sfs"), "--bad", "a.sfs"]),
                 })
        {
            var (code, text, err) = ToolRunner.Run(output, ["compare", .. saves, .. what]);
            Assert.Equal(2, code);
            Assert.Equal("", text);
            Assert.Contains($"twice.sfs is given more than once after {group}", err);
            string redacted = ToolRunner.Run(output, ["compare", .. saves, .. what, "--redact"]).Err;
            Assert.DoesNotContain("twice.sfs", redacted);
            Assert.Contains($"(save) is given more than once after {group} ({(group == "--bad" ? "Bad 1 and Bad 3" : "Good 1 and Good 2")})", redacted);
        }
    }

    [Fact]
    public void Saves_whose_names_differ_only_in_letter_case_are_one_file_on_Windows_and_two_elsewhere()
    {
        string dir = Directory.CreateTempSubdirectory("sfsreader-test-").FullName;
        string good = Path.Combine(dir, "made-up.sfs"), bad = Path.Combine(dir, "Made-Up.sfs");
        try
        {
            foreach (var (save, path) in new[] { (Save(), good), (Save(Running(0x101, 10)), bad) })
                File.Move(ToolRunner.WriteSfs(save.Build()), path, overwrite: true);
            var (code, _, err) = ToolRunner.Run(output, "compare", "--good", good, "--bad", bad, "--quests");
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal(2, code);
                Assert.Contains("is in both --good and --bad", err);
            }
            else
            {
                Assert.Equal(0, code);
                Assert.Contains("1 good and 1 bad saves: 1 quests tell them apart", err);
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // With --redact the name is hidden, so the error says which save it is about by the output's own label.
    [Theory]
    [InlineData]
    [InlineData("--quests")]
    [InlineData("--plugin", "Made-Up-Full.esm")]
    public void With_redact_an_error_says_which_save_it_is_about(params string[] what)
    {
        string x = ToolRunner.WriteSfs(Save().Build()), y = ToolRunner.WriteSfs(Save().Build()), z = ToolRunner.WriteSfs(Save().Build());
        string cut = Path.Combine(Path.GetTempPath(), $"sfsreader-test-cut-{Guid.NewGuid():N}.sfs");
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        File.WriteAllBytes(cut, File.ReadAllBytes(x)[..0x80]);
        try
        {
            void Named(string label, params string[] saves)
            {
                var (code, _, err) = ToolRunner.Run(output, ["compare", .. saves, .. what, "--redact", "--log", log]);
                Assert.Equal(3, code);
                Assert.Contains($"error: {label} (save): ", err);
                Assert.Contains($"error: {label} (save): InvalidDataException: ", File.ReadAllText(log));
                foreach (string s in new[] { x, y, z, cut }) Assert.DoesNotContain(Path.GetFileNameWithoutExtension(s), err + File.ReadAllText(log));
                (code, _, err) = ToolRunner.Run(output, ["compare", .. saves, .. what]);
                Assert.Equal(3, code);
                Assert.Contains($"error: {cut}: ", err);   // without --redact the path says it
            }
            Named("A", cut, x);
            Named("B", x, cut);
            if (what.Length == 0) return;   // two groups need --quests or --plugin
            Named("Good 2", "--good", x, cut, "--bad", y, z);
            Named("Bad 1", "--good", x, "--bad", cut, y);
        }
        finally { foreach (string s in new[] { x, y, z, cut, log }) File.Delete(s); }
    }

    [Fact]
    public void With_redact_a_save_in_both_groups_is_named_by_its_labels()
    {
        var (code, _, err) = ToolRunner.Run(output, "compare", "--good", "a.sfs", "b.sfs", "--bad", "c.sfs", "d.sfs", "b.sfs", "--quests", "--redact");
        Assert.Equal(2, code);
        Assert.Contains("error: (save) is in both --good and --bad (Good 2 and Bad 3)", err);
        Assert.DoesNotContain("b.sfs", err);
    }

    [Fact]
    public void Lang_without_quests_is_a_usage_error()
    {
        var (code, _, err) = Compare(Save(), Save(), "--lang", "de");
        Assert.Equal(2, code);
        Assert.Contains("--lang goes with --quests", err);
    }
}
