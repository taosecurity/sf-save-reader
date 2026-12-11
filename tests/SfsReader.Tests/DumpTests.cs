using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>`dump --json --no-records`: the header and plugin list without reading any change record. The save is
/// made up; its one change record is broken on purpose (a flags byte with bits 6 and 7 set).</summary>
public class DumpTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static FakeSave BrokenRecordSave() => new()
    {
        Groups = [(1, 1)],
        Records = [[0xC0, 0x00, 0x00, 0x00, 0x00, 0x00]],
    };

    [Fact]
    public void Dump_json_no_records_never_reads_the_change_records()
    {
        string path = ToolRunner.WriteSfs(BrokenRecordSave().Build());
        try
        {
            // The full JSON reads the change records; the broken one leaves the header and plugin list with a warning.
            var (code, full, _) = ToolRunner.Run(output, "dump", path, "--json");
            Assert.Equal(1, code);
            Assert.Contains("change record #0", JsonDocument.Parse(full).RootElement.GetProperty("save").GetProperty("Warnings")[0].GetString());
            string err;
            // `walk` reads them too, and stops.
            Assert.Equal(3, ToolRunner.Run(output, "walk", path).Code);

            // --no-records leaves them unread: the header and plugin list come out and the run ends cleanly.
            (code, var text, err) = ToolRunner.Run(output, "dump", path, "--json", "--no-records");
            Assert.Equal(0, code);
            Assert.DoesNotContain("change record", err);
            var root = JsonDocument.Parse(text).RootElement;
            Assert.Equal(JsonValueKind.Null, root.GetProperty("body").ValueKind);
            var save = root.GetProperty("save");
            Assert.Equal(153, save.GetProperty("SaveVersion").GetInt32());
            var plugins = save.GetProperty("Plugins").EnumerateArray().Select(p => p.GetProperty("Name").GetString()).ToList();
            Assert.Equal(["Starfield.esm", "Made-Up-Full.esm", "MadeUpLight0.esm", "MadeUpLight1.esm", "MadeUpMedium0.esm"], plugins);
            Assert.True(root.GetProperty("container").GetProperty("FileSize").GetInt64() > 0);
        }
        finally { File.Delete(path); }
    }
}
