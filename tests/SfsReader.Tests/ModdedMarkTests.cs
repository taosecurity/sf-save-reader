using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>dump's two lines about mods (FORMAT.md, "The file name's modded mark"). The names are made up.</summary>
public class ModdedMarkTests(Xunit.Abstractions.ITestOutputHelper output)
{
    const string Rest = "546573745F50696C6F74_000054_20260604150938_60_0_4.sfs";

    [Theory]
    [InlineData("Save9_0A1B2C3DM" + Rest, true)]
    [InlineData("Exitsave0_0A1B2C3DM" + Rest, true)]
    [InlineData("Quicksave0_0A1B2C3DSM" + Rest, true)]
    [InlineData("Autosave3_0A1B2C3D_" + Rest, false)]
    [InlineData("Save9_0A1B2C3DS" + Rest, false)]
    [InlineData("Save9_0A1B2C3D_4D_000054_20260604150938_60_0_4.sfs", false)]      // a player named "M"
    [InlineData("Save9_0A1B2C3D__0100054_20260604150938_60_0_4.sfs", false)]       // no player name, 100 days played
    [InlineData("MySave.sfs", null)]
    [InlineData("Save9_0A1B2C3DM.sfs", null)]
    [InlineData("Modded.sfs", null)]
    public void The_file_name_says_whether_the_game_marked_the_save(string name, bool? mark) =>
        Assert.Equal(mark, ModdedMark.OfFileName(Path.Combine("folder_0A1B2C3DM", name)));

    [Fact]
    public void Only_the_files_of_the_game_and_its_dlc_are_official()
    {
        static Plugin P(string name) => new(name, "full", false, null, null, null, null);
        Assert.Equal(0, ModdedMark.NotOfficial([P("Starfield.esm"), P("shatteredspace.esm"), P("SFBGS00D.esm"), P("BlueprintShips-SFBGS050.esm")]));
        // Bethesda's Creations and names that only look like the game's.
        Assert.Equal(4, ModdedMark.NotOfficial([P("Starfield.esm"), P("sfbgs00b.esm"), P("BlueprintShips-sfta03.esm"), P("SFBGS999.esm"), P("StarfieldCommunityPatch.esm")]));
    }

    [Theory]
    [InlineData("Save9_0A1B2C3DM" + Rest, "Modded mark     yes: the M in the file name", true)]
    [InlineData("Save9_0A1B2C3D_" + Rest, "Modded mark     no: the file name has no M", false)]
    [InlineData("other.sfs", "Modded mark     can't tell: the file name isn't one the game gives a save", null)]
    public void Dump_shows_both_and_redact_hides_only_the_name(string name, string line, bool? mark)
    {
        string dir = Directory.CreateTempSubdirectory("sfs-modded-").FullName, path = Path.Combine(dir, name);
        File.Move(ToolRunner.WriteSfs(PositionTests.Save().Build()), path);
        try
        {
            var (_, text, _) = ToolRunner.Run(output, "dump", path, "--redact");
            Assert.Contains(line, text);
            Assert.Contains("Not official    4 plugins that don't come with", text);   // all but Starfield.esm
            Assert.DoesNotContain("0A1B2C3D", text);
            var modded = JsonDocument.Parse(ToolRunner.Run(output, "dump", path, "--json", "--no-records").Out).RootElement.GetProperty("modded");
            Assert.Equal(mark, modded.GetProperty("fileNameMark").Deserialize<bool?>());
            Assert.Equal(4, modded.GetProperty("pluginsNotOfficial").GetInt32());
        }
        finally { Directory.Delete(dir, true); }
    }
}
