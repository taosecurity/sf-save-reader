namespace SfsReader.Tests;

/// <summary>Command-line options: a mistyped option, an option before the save, a bad number or a plugin the save
/// doesn't list is said plainly, never ignored. The save is the made-up one of <see cref="PositionTests"/>.</summary>
public class OptionTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Theory]
    [InlineData("dump", "--no-record")]             // a typo of --no-records would write the full JSON
    [InlineData("quests", "--detail")]
    [InlineData("positions", "--palced")]
    [InlineData("records", "--details")]             // a quests option
    [InlineData("walk", "--json")]
    public void An_unknown_option_is_a_usage_error(string command, string option)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, command, path, option);
            Assert.Equal(2, code);
            Assert.Equal("", text);
            Assert.Contains($"unknown option {option} for '{command}'", err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void An_option_before_the_save_is_a_usage_error_that_says_where_the_save_goes()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "dump", "--json", path);
            Assert.Equal(2, code);
            Assert.Contains("the save file comes right after the command", err);
            Assert.DoesNotContain("no such file", err);
        }
        finally { File.Delete(path); }
    }

    // compare and extract take two files, so the error shows both places.
    [Theory]
    [InlineData("compare <a.sfs> <b.sfs> [options]", "compare", "--quests", "a.sfs", "b.sfs")]
    [InlineData("compare <a.sfs> <b.sfs> [options]", "compare", "a.sfs", "--quests", "b.sfs")]
    [InlineData("extract <file.sfs> <out.bin> [options]", "extract", "--data", "a.sfs", "out.bin")]
    public void An_option_before_the_two_files_is_a_usage_error_that_shows_both_places(string form, params string[] command)
    {
        var (code, _, err) = ToolRunner.Run(output, command);
        Assert.Equal(2, code);
        Assert.Contains($"sf-save-reader {form}", err);
        Assert.Contains("fix: both files come right after the command, then the options;", err);
    }

    [Theory]
    [InlineData("--limit", "abc")]
    [InlineData("--limit", "-3")]
    [InlineData("--type", "x")]
    public void A_bad_number_is_a_usage_error(string option, string value)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "records", path, option, value, "--redact");
            Assert.Equal(2, code);
            Assert.Contains($"{option} needs a whole number, not '{value}'", err);
            Assert.DoesNotContain(Path.GetFileName(path), err);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("records")]
    [InlineData("positions")]
    public void Limit_0_lists_everything(string command)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (_, all, _) = ToolRunner.Run(output, command, path);
            var (code, text, _) = ToolRunner.Run(output, command, path, "--limit", "0");
            Assert.Equal(0, code);
            Assert.NotEqual("", text);
            Assert.Equal(all, text);
        }
        finally { File.Delete(path); }
    }

    // A mistyped save name names no file and doesn't end in .sfs, and it still holds the player name.
    [Theory]
    [InlineData("dump", "Save1_Test-Pilot.sf")]
    [InlineData("dump", "--json", "Save1_Test-Pilot.sf")]
    [InlineData("compare", "Save1_Test-Pilot.sf", "Save2_Test-Pilot.sf")]
    [InlineData("dump", "other.sfs", "Save1_Test-Pilot.sf")]        // one file too many
    public void With_redact_the_log_hides_a_mistyped_save_name(params string[] command)
    {
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        try
        {
            var (code, _, err) = ToolRunner.Run(output, [.. command, "--redact", "--log", log]);
            Assert.NotEqual(0, code);
            string text = File.ReadAllText(log);
            Assert.Contains($"command: {command[0]} ", text);
            Assert.Contains("(save)", text);
            Assert.DoesNotContain("Test-Pilot", text + err);
        }
        finally { File.Delete(log); }
    }

    // The command forgotten: the save's name stands in its place.
    [Theory]
    [InlineData("Save1_Test-Pilot.sfs")]
    [InlineData("Save1_Test-Pilot.sfs", "--json")]
    [InlineData("Save1_Test-Pilot.sf", "Save2_Test-Pilot.sfs")]
    public void With_redact_a_save_name_in_the_command_s_place_is_hidden(params string[] args)
    {
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        try
        {
            var (code, _, err) = ToolRunner.Run(output, [.. args, "--redact", "--log", log]);
            Assert.Equal(2, code);
            string text = File.ReadAllText(log);
            Assert.Contains("command: (save)", text);
            Assert.Contains("(save)", err);
            Assert.DoesNotContain("Test-Pilot", text + err);
            Assert.Contains("Save1_Test-Pilot", ToolRunner.Run(output, args).Err);   // without --redact it is named
        }
        finally { File.Delete(log); }
    }

    // The hidden text may be a save's name or a mistyped command, so the message says what it stands for.
    [Theory]
    [InlineData("qests")]
    [InlineData("qests", "a.sfs")]
    [InlineData("Save1_Test-Pilot.sfs")]
    public void With_redact_a_hidden_command_is_called_an_unknown_command(params string[] args)
    {
        var (code, _, err) = ToolRunner.Run(output, [.. args, "--redact"]);
        Assert.Equal(2, code);
        Assert.Contains("error: unknown command (save): --redact hides what was typed, because it may be a save's name", err);
        Assert.DoesNotContain(args[0], err);
        Assert.Contains(args[0], ToolRunner.Run(output, args).Err);
    }

    [Theory]
    [InlineData("qests")]
    [InlineData("Save1.sfs")]   // a save and no command
    public void An_unknown_command_without_a_file_is_called_one(string word)
    {
        var (code, _, err) = ToolRunner.Run(output, word);
        Assert.Equal(2, code);
        Assert.Contains($"error: unknown command: {word}", err);
        Assert.Contains("error: 'quests' needs a save file", ToolRunner.Run(output, "quests").Err);
    }

    // A save given as the --data folder by mistake: one that exists, one that doesn't, and one without the .sfs ending.
    [Theory]
    [InlineData(".sfs", true)]
    [InlineData(".sfs", false)]
    [InlineData(".bak", true)]
    public void With_redact_a_save_given_as_the_data_folder_is_hidden(string ending, bool exists)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string wrong = Path.Combine(Path.GetTempPath(), $"Save1_Test-Pilot-{Guid.NewGuid():N}{ending}");
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        if (exists) File.Copy(path, wrong);
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "quests", path, "--data", wrong, "--redact", "--verbose", "--log", log);
            Assert.Equal(3, code);
            Assert.Contains("error: (save): the --data folder doesn't exist", err);
            Assert.DoesNotContain("Test-Pilot", text + err + File.ReadAllText(log));
            Assert.Contains($"error: {wrong}: the --data folder doesn't exist", ToolRunner.Run(output, "quests", path, "--data", wrong).Err);
        }
        finally { File.Delete(path); File.Delete(wrong); File.Delete(log); }
    }

    [Fact]
    public void With_redact_the_log_keeps_the_values_of_options()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        try
        {
            Assert.Equal(0, ToolRunner.Run(output, "records", path, "--type", "0", "--plugin", "Starfield.esm", "--redact", "--log", log).Code);
            Assert.Contains("command: records (save) --type 0 --plugin Starfield.esm", File.ReadAllText(log));
        }
        finally { File.Delete(path); File.Delete(log); }
    }

    [Fact]
    public void An_option_with_no_value_and_an_extra_file_are_usage_errors()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "quests", path, "--filter");
            Assert.Equal(2, code);
            Assert.Contains("--filter needs a value", err);

            (code, _, err) = ToolRunner.Run(output, "walk", path, "other.sfs", "--redact");
            Assert.Equal(2, code);
            Assert.Contains("unexpected argument", err);
            Assert.DoesNotContain("other.sfs", err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Extract_and_compare_need_both_files_before_any_option()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        string stray = Path.Combine(Environment.CurrentDirectory, "--data");
        try
        {
            // Before: extract wrote the save data to a file named "--data", and compare read "--data" as its second save.
            var (code, _, err) = ToolRunner.Run(output, "extract", path, "--data");
            Assert.Equal(2, code);
            Assert.Contains("'extract' needs its two files right after the command", err);
            Assert.False(File.Exists(stray), "extract wrote a file named --data");

            (code, _, err) = ToolRunner.Run(output, "compare", path, "--data", Path.GetTempPath(), path);
            Assert.Equal(2, code);
            Assert.Contains("'compare' needs its two files right after the command", err);

            (code, _, _) = ToolRunner.Run(output, "compare", path, path, "--verbose");
            Assert.Equal(0, code);
        }
        finally
        {
            File.Delete(path);
            File.Delete(stray);
        }
    }

    [Fact]
    public void Compare_says_that_data_does_nothing_without_quests_or_plugin()
    {
        const string note = "note: --data does nothing here: compare shows names only with --quests or --plugin";
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (plainCode, plain, plainErr) = ToolRunner.Run(output, "compare", path, path);
            Assert.DoesNotContain("--data", plainErr);
            foreach (string[] data in new[] { new[] { "--data" }, ["--data", Path.GetTempPath()] })
            {
                var (code, text, err) = ToolRunner.Run(output, ["compare", path, path, .. data]);
                Assert.Equal(plainCode, code);
                Assert.Equal(plain, text);
                Assert.Contains(note, err);
            }
            Assert.DoesNotContain(note, ToolRunner.Run(output, "compare", path, path, "--quests", "--data", Path.GetTempPath()).Err);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("dump")]
    [InlineData("dump", "--json")]
    [InlineData("walk")]
    [InlineData("size")]
    [InlineData("extract")]
    public void A_command_that_shows_no_names_says_that_data_does_nothing(string command, string? option = null)
    {
        string note = $"note: --data does nothing here: {command} shows no names from the game's plugins";
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        var made = new List<string>();
        string[] Args(params string[] data)
        {
            if (command != "extract") return option == null ? [command, path, .. data] : [command, path, option, .. data];
            made.Add(Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.bin"));
            return [command, path, made[^1], .. data];
        }
        try
        {
            var (plainCode, plain, plainErr) = ToolRunner.Run(output, Args());
            Assert.DoesNotContain("--data", plainErr);
            foreach (string[] data in new[] { new[] { "--data" }, ["--data", Path.GetTempPath()] })
            {
                var (code, text, err) = ToolRunner.Run(output, Args(data));
                Assert.Equal(plainCode, code);
                if (command != "extract") Assert.Equal(plain, text);
                Assert.Contains(note, err);
            }
        }
        finally
        {
            File.Delete(path);
            foreach (string f in made) File.Delete(f);
        }
    }

    [Fact]
    public void Help_after_other_arguments_shows_the_help()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "positions", path, "--placed", "--help");
            Assert.Equal(0, code);
            Assert.Contains("options for every command:", text);
            Assert.Contains("for the commands that show --data above (the others", text);   // dump, walk, size and extract ignore it
            Assert.DoesNotContain("unknown option", err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Version_after_other_arguments_shows_the_version()
    {
        // README and the usage list --version among the options for every command (code review round 8).
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "records", path, "--version");
            Assert.Equal(0, code);
            Assert.StartsWith("sf-save-reader ", text.Trim());
            Assert.DoesNotContain("unknown option", err);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("--version", "--log", "x.log")]
    [InlineData("version", "--log", "x.log")]
    [InlineData("--version", "--redact", "--log", "x.log", "--verbose")]
    [InlineData("--log", "x.log", "--version")]
    public void Version_with_a_log_shows_the_version(params string[] args)
    {
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        try
        {
            var (code, text, err) = ToolRunner.Run(output, [.. args.Select(a => a == "x.log" ? log : a)]);
            Assert.Equal(0, code);
            Assert.StartsWith("sf-save-reader ", text);
            Assert.Equal("", err);
        }
        finally { File.Delete(log); }
    }

    [Theory]
    [InlineData("--version", "foo")]
    [InlineData("--version", "--log")]                    // --log with no file name
    [InlineData("--version", "--log", "--redact")]
    public void Version_with_a_real_mistake_stays_an_error(params string[] args)
    {
        var (code, text, _) = ToolRunner.Run(output, args);
        Assert.Equal(2, code);
        Assert.Equal("", text);
    }

    // Before: every one of these got the line about where the files go, or no fix: line at all.
    [Theory]
    [InlineData("give each save once", "compare", "--good", "a.sfs", "a.sfs", "--bad", "b.sfs", "--quests")]
    [InlineData("give each save once, after --good or after --bad", "compare", "--good", "a.sfs", "--bad", "a.sfs", "--quests")]
    [InlineData("add --quests, or --plugin", "compare", "--good", "a.sfs", "--bad", "b.sfs")]
    [InlineData("may have come out empty", "compare", "--good", "", "--bad", "b.sfs", "--quests")]
    [InlineData("the plugin's name after --plugin", "records", "a.sfs", "--plugin", "")]
    [InlineData("put the whole path in quotes", "walk", "a.sfs", "b.sfs")]
    [InlineData("a path with spaces goes in quotes", "compare", "--good", "a.sfs", "--bad", "b.sfs", "--quests", "--data", @"D:\Made", @"Up\Data")]
    [InlineData("check the spelling of the option", "walk", "a.sfs", "--json")]
    [InlineData("write the value right after --filter", "quests", "a.sfs", "--filter")]
    [InlineData("for example --type 8", "records", "a.sfs", "--type", "x")]
    [InlineData("for example --limit 100", "records", "a.sfs", "--limit", "-1")]
    [InlineData("for example --top 20", "size", "a.sfs", "--top", "x")]
    [InlineData("leave --lang out for English", "quests", "a.sfs", "--lang", "../x")]
    [InlineData("take out --quests or --plugin", "compare", "a.sfs", "b.sfs", "--quests", "--plugin", "x.esm")]
    [InlineData("or take out --lang", "compare", "a.sfs", "b.sfs", "--lang", "de")]
    [InlineData("add --json, or take out --no-records", "dump", "a.sfs", "--no-records")]
    [InlineData("add --data auto", "positions", "a.sfs", "--placed")]
    [InlineData("give --log a new file name", "dump", "a.sfs", "--log")]
    [InlineData("give a command and a save file", "--redact")]
    [InlineData("right after the command", "quests")]
    [InlineData("use a command from the usage below", "qests")]
    [InlineData("use a command from the usage below", "qests", "a.sfs")]
    public void Each_usage_error_has_its_own_fix_line(string expected, params string[] args)
    {
        var (code, text, err) = ToolRunner.Run(output, args);
        Assert.Equal(2, code);
        Assert.Equal("", text);
        string fix = Assert.Single(err.Split('\n'), l => l.StartsWith("fix: "));
        Assert.Contains(expected, fix);
    }

    [Fact]
    public void The_log_holds_the_stack_trace_one_frame_per_line()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.sfs");
        string log = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.log");
        File.WriteAllText(path, "not a save");
        try
        {
            Assert.Equal(3, ToolRunner.Run(output, "dump", path, "--log", log).Code);
            string text = File.ReadAllText(log);
            Assert.DoesNotContain("\\n", text);          // before: the whole trace was one line with escaped line breaks
            Assert.True(File.ReadAllLines(log).Count(l => l.Contains(" at ")) >= 2, text);
        }
        finally
        {
            File.Delete(path);
            File.Delete(log);
        }
    }

    [Fact]
    public void The_documented_options_still_work()
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            Assert.Equal(0, ToolRunner.Run(output, "dump", path, "--json", "--no-records", "--redact").Code);
            Assert.Equal(0, ToolRunner.Run(output, "records", path, "--type", "0", "--limit", "1", "--json", "--plugin", "Starfield.esm").Code);
            Assert.Equal(0, ToolRunner.Run(output, "quests", path, "--filter", "x", "--details", "--json", "--lang", "en").Code);
            Assert.Equal(0, ToolRunner.Run(output, "positions", path, "--plugin", "Starfield.esm", "--filter", "8", "--limit", "5").Code);
            Assert.Equal(0, ToolRunner.Run(output, "dump", path, "--data", "--verbose").Code);   // --data: an option for every command
        }
        finally { File.Delete(path); }
    }

    // Created objects have no plugin, so an empty name listed them all.
    [Theory]
    [InlineData("records", "")]
    [InlineData("records", " ")]
    [InlineData("positions", "")]
    [InlineData("compare", "")]
    [InlineData("compare --good --bad", "")]
    public void An_empty_plugin_name_is_a_usage_error(string command, string name)
    {
        string path = ToolRunner.WriteSfs(OutpostTests.Save().Build()), other = ToolRunner.WriteSfs(OutpostTests.Save().Build());
        try
        {
            string[] saves = command switch
            {
                "compare" => ["compare", path, other],
                "compare --good --bad" => ["compare", "--good", path, "--bad", other],
                _ => [command, path],
            };
            var (code, text, err) = ToolRunner.Run(output, [.. saves, "--plugin", name]);
            Assert.Equal(2, code);
            Assert.Equal("", text);
            Assert.Contains("--plugin needs a plugin's file name", err);
        }
        finally { File.Delete(path); File.Delete(other); }
    }

    [Theory]
    [InlineData("records")]
    [InlineData("positions")]
    public void A_plugin_the_save_does_not_list_gives_a_warning(string command)
    {
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, command, path, "--plugin", "NoSuchMod.esm");
            Assert.Equal(1, code);
            Assert.Contains("NoSuchMod.esm isn't in the save's plugin list", err);

            // A listed plugin with no matching record is not an error.
            (code, _, err) = ToolRunner.Run(output, command, path, "--plugin", "made-up-full.esm");
            Assert.Equal(0, code);
            Assert.DoesNotContain("isn't in the save's plugin list", err);
        }
        finally { File.Delete(path); }
    }
}
