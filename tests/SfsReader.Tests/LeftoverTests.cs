using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>Fixes of the 0.2.1 release: option checks, angles, damaged saves, output names and escapes. Everything is
/// made up.</summary>
public class LeftoverTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // ---- options ----

    [Fact]
    public void No_records_without_json_and_a_bad_language_are_usage_errors()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "dump", path, "--no-records");
            Assert.Equal(2, code);
            Assert.Equal("", text);
            Assert.Contains("--no-records goes with --json", err);

            foreach (var command in new[] { "records", "quests", "positions" })
            {
                (code, _, err) = ToolRunner.Run(output, command, path, "--lang", "../x");
                Assert.Equal(2, code);   // before: exit 3 with the "is this a Starfield save?" fix, and only with --data
                Assert.Contains("isn't a language code", err);
            }
            Assert.Equal(0, ToolRunner.Run(output, "dump", path, "--json", "--no-records").Code);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Extract_onto_an_existing_file_is_a_usage_error()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string existing = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.bin");
        File.WriteAllText(existing, "keep me");
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "extract", path, existing);
            Assert.Equal(2, code);
            Assert.Contains("refusing to overwrite an existing file", err);
            Assert.Contains("fix: give extract a new output file name", err);
            Assert.Equal("keep me", File.ReadAllText(existing));
        }
        finally { File.Delete(path); File.Delete(existing); }
    }

    [Fact]
    public void Extract_to_a_name_that_differs_only_in_letter_case_works_where_case_counts()
    {
        string dir = Directory.CreateTempSubdirectory("sfsreader-test-").FullName;
        string save = Path.Combine(dir, "save.dat"), target = Path.Combine(dir, "Save.dat");
        try
        {
            File.Move(ToolRunner.WriteSfs(PositionTests.Save().Build()), save);
            if (File.Exists(target))
            {
                output.WriteLine("NOT TESTED here: this drive ignores letter case, so the two names are one file");
                return;
            }
            var (code, _, err) = ToolRunner.Run(output, "extract", save, target);
            Assert.Equal("", err);        // before: "error: save.dat: output path is the input save", exit 3
            Assert.Equal(0, code);
            Assert.True(File.Exists(target));
            output.WriteLine("Tested: extract wrote a file whose name differs from the save's only in letter case");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Extract_that_cannot_print_its_last_line_says_the_output_file_is_complete(bool redact)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/dev/full"))
        {
            output.WriteLine("NOT TESTED here: needs Linux's /dev/full");
            return;
        }
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string target = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.bin");
        try
        {
            var (code, err) = ToolRunner.RunToFullDisk(output, ["extract", path, target, .. redact ? new[] { "--redact" } : []]);
            Assert.Equal(3, code);
            // Before: "error: extract <out>: No space left on device", with a fix about the output folder.
            Assert.Contains("the output file is complete, but the result line couldn't be printed", err);
            Assert.DoesNotContain("has room for it", err);
            Assert.DoesNotContain("close the program", err);
            Assert.Equal(SfsContainer.Load(path).Inner, File.ReadAllBytes(target));
            if (redact) Assert.DoesNotContain(Path.GetFileNameWithoutExtension(target), err);
            output.WriteLine("Tested: extract to a screen that takes no more text");
        }
        finally { File.Delete(path); File.Delete(target); }
    }

    /// <summary>A full disk behind the screen output is no fault of the save, in any command.</summary>
    [Theory]
    [InlineData("dump")]
    [InlineData("dump", "--json")]
    [InlineData("walk")]
    [InlineData("size")]
    [InlineData("records")]
    [InlineData("quests")]
    [InlineData("positions")]
    [InlineData("ships")]
    [InlineData("outposts")]
    [InlineData("items")]
    [InlineData("compare")]
    [InlineData("compare", "--quests")]
    public void A_command_that_cannot_write_its_screen_output_says_so_and_does_not_blame_the_save(string command, string? option = null)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/dev/full"))
        {
            output.WriteLine("NOT TESTED here: needs Linux's /dev/full");
            return;
        }
        // quests prints only quest records and items needs the player, which the other made-up save doesn't hold.
        var save = command switch
        {
            "quests" => QuestCompareTests.Save(QuestCompareTests.Running(0x123, 10)),
            "items" => InventoryTests.Pockets(),
            _ => PositionTests.Save(),
        };
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, err) = ToolRunner.RunToFullDisk(output,
                [command, path, .. command == "compare" ? new[] { path } : [], .. option == null ? Array.Empty<string>() : [option]]);
            Assert.Equal(3, code);
            // Before: "error: <save>: No space left on device", with "fix: close the program that has the file open".
            Assert.Contains("error: the screen output couldn't be written: ", err);
            Assert.Contains("fix: send the output to a place with room, then run the command again", err);
            Assert.DoesNotContain("close the program", err);
            Assert.DoesNotContain(Path.GetFileName(path), err);
            output.WriteLine("Tested: a screen that takes no more text");
        }
        finally { File.Delete(path); }
    }

    /// <summary>With the error messages or the log on the full disk too, nothing is left to report to: README and
    /// AGENTS.md say that such a run ends with an unhandled error, not with exit code 3.</summary>
    [Fact]
    public void A_full_disk_behind_the_error_messages_or_the_log_ends_with_an_unhandled_error()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/dev/full"))
        {
            output.WriteLine("NOT TESTED here: needs Linux's /dev/full");
            return;
        }
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            Assert.Equal(134, ToolRunner.RunAllToFullDisk(output, "records", path));
            var (code, _, err) = ToolRunner.Run(output, "records", path, "--log", "/dev/full");
            Assert.Equal(134, code);
            Assert.Contains("Unhandled exception", err);
            output.WriteLine("Tested: a full disk behind the error messages and the log");
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Extract_that_cannot_write_names_the_output_file_not_the_save(bool redact)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string target = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}", "out.bin");   // no such folder
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        try
        {
            var (code, _, err) = ToolRunner.Run(output, ["extract", path, target, "--log", log, .. redact ? new[] { "--redact" } : []]);
            string logged = File.ReadAllText(log);
            string where = $"error: extract {(redact ? "(save)" : target)}: ";
            Assert.Equal(3, code);
            Assert.Contains(where, err);            // before: "error: <the save>: ..."
            Assert.Contains("fix: give extract an output file in a folder that exists", err);   // before: where Steam saves are
            Assert.Contains(where, logged);
            if (redact) Assert.DoesNotContain(Path.GetDirectoryName(target)!, err + logged);
        }
        finally { File.Delete(path); File.Delete(log); }
    }

    // A mistyped save name (no ".sfs", no such file) or a folder: nothing says that it is a save's name.
    [Theory]
    [InlineData("extract", false)]
    [InlineData("extract", true)]
    [InlineData("dump", false)]
    [InlineData("dump", true)]
    public void Redact_hides_a_mistyped_save_name(string command, bool folder)
    {
        string name = $"Save1_Secretname{Guid.NewGuid():N}";
        string path = Path.Combine(Path.GetTempPath(), name);
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        if (folder) Directory.CreateDirectory(path);
        try
        {
            string[] files = command == "extract" ? [path, path + ".bin"] : [path];
            var (code, _, err) = ToolRunner.Run(output, [command, .. files, "--log", log, "--redact"]);
            string logged = File.ReadAllText(log);
            Assert.Equal(3, code);
            Assert.Contains("error: (save): no such file" + (folder ? " (it is a folder" : ""), err);
            Assert.DoesNotContain(name, err + logged);   // before: extract showed the full path in both
        }
        finally { if (folder) Directory.Delete(path); File.Delete(log); }
    }

    [Fact]
    public void Help_words_count_only_in_option_position()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            // -h and /? as the value of an option are values (before: they showed the help).
            var (code, text, _) = ToolRunner.Run(output, "quests", path, "--filter", "-h");
            Assert.Equal(0, code);
            Assert.DoesNotContain("options for every command:", text);
            (code, text, _) = ToolRunner.Run(output, "records", path, "--plugin", "/?");
            Assert.Equal(1, code);   // a plugin name the save doesn't list: a warning, not the help
            Assert.DoesNotContain("options for every command:", text);
            (code, text, _) = ToolRunner.Run(output, "quests", path, "-h");
            Assert.Equal(0, code);
            Assert.Contains("options for every command:", text);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_log_that_cannot_be_written_is_shown_as_file_with_redact()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string log = Path.Combine(Path.GetTempPath(), $"NoSuchFolder-{Guid.NewGuid():N}", "x.log");
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "dump", path, "--log", log, "--redact");
            Assert.Equal(2, code);
            Assert.Contains("error: can't write the log file (file)", err);
            Assert.DoesNotContain("NoSuchFolder", err);
            (code, _, err) = ToolRunner.Run(output, "dump", path, "--log", log);
            Assert.Equal(2, code);
            Assert.Contains("NoSuchFolder", err);
        }
        finally { File.Delete(path); }
    }

    // ---- angles ----

    static byte[] PositionSave(params float[] angles)
    {
        byte[] data = new Writer().U8(0x07).F32(1).F32(2).F32(3).F32(angles[0]).F32(angles[1]).F32(angles[2]).Bytes([1, 2, 3, 4, 5, 6, 7, 8, 9]).ToArray();
        var rec = new Writer().U8(0x2A).Ref(1, 0x812).U32(0x02000000).Vsval(4).Vsval((uint)data.Length)
            .Ref(1, 0x800).Ref(1, 0x800).Ref(1, 0x812).Ref(1, 0x900).Bytes(data).ToArray();
        return new FakeSave { Groups = [(0, 1)], Records = [rec] }.Build();
    }

    [Fact]
    public void A_negative_zero_angle_is_printed_as_zero()
    {
        string path = ToolRunner.WriteSfs(PositionSave(-0.0f, -0.00001f, 0.5f));
        try
        {
            var (code, text, _) = ToolRunner.Run(output, "positions", path);
            Assert.Equal(0, code);
            Assert.Contains("angles x 0.0 y 0.0 z 28.6", text);
            (_, text, _) = ToolRunner.Run(output, "positions", path, "--json");
            var angles = JsonDocument.Parse(text).RootElement.GetProperty("positions")[0].GetProperty("angles");
            Assert.Equal("0", angles.GetProperty("x").GetRawText());
            Assert.Equal("0", angles.GetProperty("y").GetRawText());
        }
        finally { File.Delete(path); }
    }

    // ---- a damaged body ----

    [Fact]
    public void Dump_json_of_a_save_with_a_damaged_body_gives_the_header_and_exit_1()
    {
        var rec = new Writer().U8(0x20).Ref(1, 0x10).Vsval(50).ToArray();   // claims 50 data bytes and has none
        string path = ToolRunner.WriteSfs(new FakeSave { Groups = [(0, 1)], Records = [rec] }.Build());
        try
        {
            Assert.Equal(3, ToolRunner.Run(output, "walk", path).Code);
            var (code, text, _) = ToolRunner.Run(output, "dump", path, "--json");
            Assert.Equal(1, code);   // before: no JSON at all and exit 3
            var root = JsonDocument.Parse(text).RootElement;
            Assert.Equal(JsonValueKind.Null, root.GetProperty("body").ValueKind);
            Assert.Equal("Test Pilot", root.GetProperty("save").GetProperty("PlayerName").GetString());
            Assert.Contains("the change records can't be read", root.GetProperty("save").GetProperty("Warnings")[0].GetString());
        }
        finally { File.Delete(path); }
    }

    // ---- the container ----

    [Fact]
    public void A_last_chunk_stored_as_one_byte_is_read()
    {
        var file = new Writer();
        file.Ascii("BCPS").U32(1).U64(0x48).U64(0).U64(0x100).U64(5).U64(0).U32(4).U32(0).U32(16).U32(0).U32(0).Ascii("ZIP ");
        file.U32(4).U32(1);   // two chunks of a 4-byte chunk size: the first full, the last one byte
        file.Bytes(new byte[0x100 - file.Length]);
        file.Bytes("ABCD"u8.ToArray()).Bytes(new byte[12]);   // aligned to 16
        file.Bytes("E"u8.ToArray()).Bytes(new byte[15]);
        string path = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.sfs");
        File.WriteAllBytes(path, file.ToArray());
        try
        {
            var c = SfsContainer.Load(path);
            Assert.Equal("ABCDE", System.Text.Encoding.ASCII.GetString(c.Inner));
            Assert.Equal(2, c.StoredChunks);
        }
        finally { File.Delete(path); }
    }

    // ---- output names ----

    [Theory]
    [InlineData("notes.exe")]
    [InlineData("settings.INI")]
    [InlineData("Plugins.txt")]
    [InlineData("sub/PLUGINS.TXT")]
    public void More_game_files_are_refused_as_output_names(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), name);
        Assert.NotNull(OutPath.Problem(path, []));
    }

    [Fact]
    public void A_long_path_prefix_is_accepted_on_windows()
    {
        string plain = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        if (OperatingSystem.IsWindows())
        {
            Assert.Null(OutPath.Problem(@"\\?\" + plain, []));
            Assert.NotNull(OutPath.Problem(@"\\?\" + Path.ChangeExtension(plain, ".esm"), []));
            File.WriteAllText(plain, "x");
            try { Assert.NotNull(OutPath.Problem(@"\\?\" + plain, [plain])); }   // the same file as an input
            finally { File.Delete(plain); }
            // The checks still look at the real file through the prefix: a save copy without a .sfs name is refused.
            string save = ToolRunner.WriteSfs(PositionTests.Save().Build());
            string copy = Path.ChangeExtension(save, ".bak");
            File.Move(save, copy);
            try { Assert.Contains("Starfield save", OutPath.Problem(@"\\?\" + copy, [])!); }
            finally { File.Delete(copy); }
            // A volume-GUID form is left whole, never read as a relative path.
            Assert.DoesNotContain("not a valid", OutPath.Problem(@"\\?\Volume{00000000-0000-0000-0000-000000000000}\x\new.log", []) ?? "");
        }
    }

    [Fact]
    public void A_link_to_a_mod_file_is_refused_whatever_the_link_is_called()
    {
        string folder = Directory.CreateTempSubdirectory("sfsreader-link-").FullName;
        try
        {
            string target = Path.Combine(folder, "Real.esm"), link = Path.Combine(folder, "harmless.log");
            File.WriteAllText(target, "plugin");
            try { File.CreateSymbolicLink(link, target); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return; }   // no symlinks here
            Assert.Contains("link to a game or mod file", OutPath.Problem(link, [])!);
        }
        finally { Directory.Delete(folder, true); }
    }

    // ---- 0.3.0 leftovers (fixed in 0.4.0) ----

    [Fact]
    public void Dump_json_writes_a_header_float_that_is_not_a_number()
    {
        var save = PositionTests.Save();
        save.Experience = float.NaN;
        string path = ToolRunner.WriteSfs(save.Build());
        try
        {
            // Before: System.Text.Json refused NaN, so dump --json stopped with an error and wrote nothing.
            var (code, text, _) = ToolRunner.Run(output, "dump", path, "--json", "--no-records");
            Assert.Equal(0, code);
            using var doc = JsonDocument.Parse(text);
            Assert.Equal("NaN", doc.RootElement.GetProperty("save").GetProperty("Experience").GetString());
            Assert.Equal(100, doc.RootElement.GetProperty("save").GetProperty("ExperienceRequired").GetSingle());
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("extract")]
    [InlineData("Extract")] // commands are read in any case, so the log check must be too
    public void Extract_with_redact_hides_the_output_name(string command)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string target = Path.Combine(Path.GetTempPath(), $"sfsreader-test-Test-Pilot-{Guid.NewGuid():N}.bin");
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        try
        {
            // Before: "wrote N bytes to <the output path>", which often holds the save's name.
            // And the log's "command:" line named the output, since it didn't exist yet and isn't a .sfs.
            var (code, text, err) = ToolRunner.Run(output, command, path, target, "--redact", "--verbose", "--log", log);
            Assert.Equal(0, code);
            Assert.True(File.Exists(target));
            Assert.Contains("bytes to (file)", text);
            string logText = File.ReadAllText(log);
            Assert.Contains($"command: {command} (save) (save)", logText);
            Assert.DoesNotContain("Test-Pilot", text + err + logText);
        }
        finally { File.Delete(path); File.Delete(target); File.Delete(log); }
    }

    // ---- escapes ----

    [Fact]
    public void A_sign_that_the_consoles_code_page_writes_as_a_control_byte_is_escaped()
    {
        string Shown(System.Text.Encoding page)
        {
            var bytes = new MemoryStream();
            using (var w = new SafeText.Writer(new StreamWriter(bytes, page))) w.Write("Song \u266A \u25D9 \u00C9");
            return page.GetString(bytes.ToArray());
        }
        Assert.Equal("Song \\u266a \\u25d9 \u00C9", Shown(System.Text.CodePagesEncodingProvider.Instance.GetEncoding(437)!));
        Assert.Equal("Song \u266A \u25D9 \u00C9", Shown(new System.Text.UTF8Encoding(false)));
    }

    [Fact]
    public void Format_characters_outside_the_basic_plane_are_escaped_by_code_point()
    {
        Assert.Equal("a\\U000e0001b", SafeText.OneLine("a\U000E0001b"));       // a tag character: category Cf, a surrogate pair
        Assert.Equal("a\\U000e0041b", SafeText.OneLine("a\U000E0041b"));
        Assert.Equal("a\\u202eb\\u200bc", SafeText.OneLine("a\u202eb\u200bc"));
        Assert.Equal("grin \U0001F600 ok", SafeText.OneLine("grin \U0001F600 ok"));   // an emoji is left as it is
        Assert.Equal("lone \uD83D end", SafeText.OneLine("lone \uD83D end"));       // a lone surrogate has no category to escape
        Assert.Equal("x\\n\\ty", SafeText.OneLine("x\n\ty"));
    }

    [Fact]
    public void A_surrogate_pair_split_across_writes_is_escaped_as_one_code_point()
    {
        // Before: Write(char) looked at each half alone (category Surrogate, not Format), so a tag character written
        // char by char, or split between two writes, went out unescaped.
        static string Through(Action<SafeText.Writer> write)
        {
            var sw = new StringWriter();
            using (var w = new SafeText.Writer(sw)) write(w);
            return sw.ToString();
        }
        Assert.Equal("a\\U000e0001b", Through(w => { w.Write('a'); w.Write('\uDB40'); w.Write('\uDC01'); w.Write('b'); }));
        Assert.Equal("x\\U000e0041y", Through(w => { w.Write("x\uDB40"); w.Write("\uDC41y"); }));
        Assert.Equal("p\\U000e0001" + Environment.NewLine, Through(w => { w.Write("p\uDB40"); w.WriteLine("\uDC01"); }));
        Assert.Equal("grin \U0001F600", Through(w => { w.Write("grin "); w.Write('\uD83D'); w.Write('\uDE00'); }));
        Assert.Equal("lone \uD83Dz", Through(w => { w.Write("lone "); w.Write('\uD83D'); w.Write('z'); }));   // kept, as OneLine does
        Assert.Equal("end \uD83D", Through(w => { w.Write("end "); w.Write('\uD83D'); }));                       // written at the end
    }
}
