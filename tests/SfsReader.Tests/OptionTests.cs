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
