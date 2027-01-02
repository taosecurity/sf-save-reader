using System.Text.Json;
using System.IO.Compression;
using System.Text;

namespace SfsReader.Tests;

/// <summary>GameData against made-up plugins written to a temporary Data folder. Every plugin, name and form ID is
/// invented. Includes both unusual own-record numberings (NOTES.md "Known bug", S3): a full plugin numbering its own
/// records one past its master count, and a medium plugin using the full style.</summary>
public sealed class GameDataTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("sfsreader-gamedata-").FullName;

    public void Dispose() => Directory.Delete(dir, true);

    // ---- made-up plugin writer ----

    internal static byte[] Sub(string type, byte[] data) =>
        new Writer().Ascii(type).U16((ushort)data.Length).Bytes(data).ToArray();
    internal static byte[] Z(string s) => [.. Encoding.UTF8.GetBytes(s), 0];
    internal static byte[] U32(uint v) => BitConverter.GetBytes(v);

    internal static byte[] Record(string type, uint formId, byte[] body, bool compress = false, uint flags = 0)
    {
        if (compress)
        {
            var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(body);
            body = [.. U32((uint)body.Length), .. ms.ToArray()];
            flags |= 0x40000;
        }
        return new Writer().Ascii(type).U32((uint)body.Length).U32(flags).U32(formId).U32(0).U16(0).U16(0).Bytes(body).ToArray();
    }

    internal static byte[] Group(string label, params byte[][] records)
    {
        var inner = records.SelectMany(r => r).ToArray();
        return new Writer().Ascii("GRUP").U32((uint)(24 + inner.Length)).Ascii(label).U32(0).U32(0).U32(0).Bytes(inner).ToArray();
    }

    void Plugin(string name, uint flags, string[] masters, params byte[][] groups) => WritePlugin(dir, name, flags, masters, groups);

    internal static void WritePlugin(string dir, string name, uint flags, string[] masters, params byte[][] groups)
    {
        var hdr = new Writer().Bytes(Sub("HEDR", new byte[12]));
        foreach (var m in masters) hdr.Bytes(Sub("MAST", Z(m))).Bytes(Sub("DATA", new byte[8]));
        var h = hdr.ToArray();
        var w = new Writer().Ascii("TES4").U32((uint)h.Length).U32(flags).U32(0).U32(0).U16(0).U16(0).Bytes(h);
        foreach (var g in groups) w.Bytes(g);
        File.WriteAllBytes(Path.Combine(dir, name), w.ToArray());
    }

    static FormRef Ref(string plugin, uint local) => new() { RefId = 1, FormId = 0x01000000 | local, Plugin = plugin, LocalId = local };

    void Masters()
    {
        Plugin("MadeUpMaster.esm", 0x1, [], Group("QUST", Record("QUST", 0x00000800, [.. Sub("EDID", Z("MasterQuest")), .. Sub("FULL", Z("Master Quest"))])));
        Plugin("MadeUpLight.esm", 0x101, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000801, Sub("EDID", Z("LightThing")))));
        Plugin("MadeUpMedium.esm", 0x401, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000802, Sub("EDID", Z("MediumThing")))));
    }

    // ---- own-record rule ----

    [Theory]
    [InlineData(0x01000900u, 1, 0, 0, 0x900u)]     // full style, index = full master count
    [InlineData(0x02000900u, 1, 0, 0, 0x900u)]     // full style, one past the count (Genesis SuitPowerCores)
    [InlineData(0x00000900u, 1, 0, 0, null)]       // the master's record
    [InlineData(0xFD010900u, 1, 1, 0, 0x900u)]     // medium style, index = medium master count
    [InlineData(0xFD000900u, 1, 1, 0, null)]       // the medium master's record
    [InlineData(0xFE001900u, 1, 0, 1, 0x900u)]     // light style, index = light master count
    [InlineData(0xFE000900u, 1, 0, 1, null)]       // the light master's record
    [InlineData(0xFF000900u, 1, 0, 0, null)]       // never a plugin record
    public void Own_record_rule(uint fid, int full, int medium, int light, uint? own) =>
        Assert.Equal(own, GameData.OwnLocal(fid, full, medium, light));

    [Fact]
    public void Full_plugin_numbering_its_own_records_one_past_its_masters()
    {
        Masters();
        Plugin("OddFull.esm", 0x1, ["MadeUpMaster.esm"],
            Group("MISC", Record("MISC", 0x020071B1, Sub("EDID", Z("OddFullThing"))), Record("MISC", 0x00000800, Sub("EDID", Z("Override")))));
        var gd = new GameData(dir);
        gd.Load("OddFull.esm", [0x71B1, 0x800]);
        Assert.Equal("OddFullThing", gd.Get(Ref("OddFull.esm", 0x71B1))!.EditorId);
        Assert.Null(gd.Get(Ref("OddFull.esm", 0x800))); // an override of the master's record, not its own
        Assert.Contains(gd.Warnings, w => w.Contains("OddFull.esm: no record 800"));
    }

    [Fact]
    public void Medium_plugin_using_the_full_style()
    {
        Masters();
        // masters: one full, one light, one medium; own records in the full style 01xxxxxx and the medium style FD01xxxx
        Plugin("OddMedium.esm", 0x401, ["MadeUpMaster.esm", "MadeUpLight.esm", "MadeUpMedium.esm"],
            Group("QUST", Record("QUST", 0x0100084F, Sub("EDID", Z("OddMediumQuest")))),
            Group("MISC", Record("MISC", 0xFD010850, Sub("EDID", Z("MediumStyle"))), Record("MISC", 0xFD000802, Sub("EDID", Z("MediumOverride")))));
        var gd = new GameData(dir);
        gd.Load("OddMedium.esm", [0x84F, 0x850, 0x802], warnMissing: false);
        Assert.Equal("(no name)  [OddMediumQuest]", gd.Describe(Ref("OddMedium.esm", 0x84F)));
        Assert.Equal("(no name)  [MediumStyle]", gd.Describe(Ref("OddMedium.esm", 0x850)));
        Assert.Null(gd.Get(Ref("OddMedium.esm", 0x802)));
        Assert.Empty(gd.Warnings);
    }

    [Fact]
    public void Light_plugin_in_the_light_and_full_styles()
    {
        Masters();
        Plugin("MyLight.esm", 0x101, ["MadeUpMaster.esm", "MadeUpLight.esm"],
            Group("MISC", Record("MISC", 0xFE001810, Sub("EDID", Z("LightStyle"))), Record("MISC", 0x01000811, Sub("EDID", Z("FullStyle")))));
        var gd = new GameData(dir);
        Assert.Equal("(no name)  [LightStyle]", gd.Describe(Ref("MyLight.esm", 0x810)));
        Assert.Equal("(no name)  [FullStyle]", gd.Describe(Ref("MyLight.esm", 0x811)));
    }

    // ---- a second folder for masters ----

    /// <summary>Makes the second folder and moves these plugins there from the Data folder.</summary>
    string SecondFolder(params string[] moved)
    {
        string second = Directory.CreateDirectory(Path.Combine(dir, "Second")).FullName;
        foreach (var name in moved) File.Move(Path.Combine(dir, name), Path.Combine(second, name));
        return second;
    }

    /// <summary>A plugin with one master, whose own record is numbered as the master's kind asks for: 00xxxxxx after
    /// a light or medium master only, 01xxxxxx after a full one.</summary>
    void Child(string master, bool fullMaster) =>
        Plugin("Child.esm", 0x1, [master], Group("MISC", Record("MISC", fullMaster ? 0x01000900u : 0x00000900u, Sub("EDID", Z("ChildThing")))));

    [Theory]
    [InlineData("MadeUpLight.esm", "light")]
    [InlineData("MadeUpMedium.esm", "medium")]
    [InlineData("MadeUpMaster.esm", "full")]
    public void A_master_only_in_the_second_folder_counts_as_its_real_kind(string master, string kind)
    {
        Masters();
        Child(master, kind == "full");
        string second = SecondFolder(master);
        var log = new List<string>();
        var gd = new GameData(dir, mastersDir: second) { Log = log.Add };
        Assert.Equal("(no name)  [ChildThing]", gd.Describe(Ref("Child.esm", 0x900)));
        Assert.Empty(gd.Warnings);
        Assert.Contains($"Child.esm: master {master} is only in the second folder: {kind} plugin", log);

        // Only the header is used: the master's own records still have no names.
        Assert.False(gd.HasPlugin(master));
        Assert.Null(gd.Get(Ref(master, kind switch { "light" => 0x801u, "medium" => 0x802u, _ => 0x800u })));

        // Without the second folder, the master counts as full, with a warning.
        gd = new GameData(dir);
        Assert.Equal(kind == "full" ? "(no name)  [ChildThing]" : "", gd.Describe(Ref("Child.esm", 0x900)));
        Assert.Equal([$"Child.esm: master {master} isn't in {dir}; counted as a full plugin"], gd.Warnings);
    }

    [Fact]
    public void A_master_in_both_folders_counts_as_the_copy_in_the_data_folder()
    {
        Plugin("Twice.esm", 0x1, []);
        string second = SecondFolder("Twice.esm");
        Plugin("Twice.esm", 0x101, []);
        Child("Twice.esm", fullMaster: false);
        var gd = new GameData(dir, mastersDir: second);
        Assert.Equal("(no name)  [ChildThing]", gd.Describe(Ref("Child.esm", 0x900)));
        Assert.Empty(gd.Warnings);
    }

    [Fact]
    public void A_master_in_neither_folder_keeps_the_warning()
    {
        Child("NotThere.esm", fullMaster: true);
        string second = SecondFolder();
        var gd = new GameData(dir, mastersDir: second);
        Assert.Equal("(no name)  [ChildThing]", gd.Describe(Ref("Child.esm", 0x900)));
        Assert.Equal([$"Child.esm: master NotThere.esm isn't in {dir} or {second}; counted as a full plugin"], gd.Warnings);

        // A folder that was looked for has a name for this warning, which can leave out a path with the user's name.
        gd = new GameData(dir) { FindMastersDir = () => (second, "the other folder") };
        gd.Load("Child.esm", [0x900]);
        Assert.Equal([$"Child.esm: master NotThere.esm isn't in {dir} or the other folder; counted as a full plugin"], gd.Warnings);
    }

    [Fact]
    public void The_second_folder_is_looked_for_once_and_only_when_a_master_is_missing()
    {
        Masters();
        Plugin("Child.esm", 0x1, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000900, Sub("EDID", Z("ChildThing")))));
        Plugin("Other.esm", 0x1, ["GoneA.esm", "GoneLight.esm"], Group("MISC", Record("MISC", 0x01000900, Sub("EDID", Z("OtherThing")))));
        Plugin("GoneLight.esm", 0x101, []);
        string second = SecondFolder("GoneLight.esm");
        int looked = 0;
        var gd = new GameData(dir) { FindMastersDir = () => { looked++; return (second, "the other folder"); } };
        Assert.Equal("(no name)  [ChildThing]", gd.Describe(Ref("Child.esm", 0x900)));
        Assert.Equal(0, looked);
        Assert.Equal("(no name)  [OtherThing]", gd.Describe(Ref("Other.esm", 0x900)));
        Assert.Equal(1, looked);
    }

    [Fact]
    public void A_damaged_master_in_the_second_folder_is_named_with_the_folder()
    {
        Child("Damaged.esm", fullMaster: true);
        string second = SecondFolder();
        File.WriteAllBytes(Path.Combine(second, "Damaged.esm"), new byte[30]);
        var gd = new GameData(dir, mastersDir: second);
        Assert.Equal("(no name)  [ChildThing]", gd.Describe(Ref("Child.esm", 0x900)));
        Assert.Equal([$"Child.esm: can't read the header of its master Damaged.esm in {second} (not a plugin (no TES4 header)); counted as a full plugin"],
                     gd.Warnings);
    }

    [Fact]
    public void A_second_folder_that_cannot_be_listed_is_a_warning()
    {
        Child("NotThere.esm", fullMaster: true);
        string second = SecondFolder();
        void Icacls(params string[] args)
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("icacls", [second, .. args]) { RedirectStandardOutput = true })!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.Equal(0, p.ExitCode);
        }
        if (OperatingSystem.IsWindows()) Icacls("/deny", "*S-1-1-0:(RD)"); // everyone: no listing
        else File.SetUnixFileMode(second, UnixFileMode.UserExecute);
        try
        {
            // Some accounts can list the folder all the same (root on Linux, the Windows CI runner), and then only the
            // second warning is left. So the test first tries the listing itself, with the call GameData uses.
            bool listed;
            try { _ = Directory.EnumerateFiles(second).Count(); listed = true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { listed = false; }
            output.WriteLine(listed ? "NOT TESTED here: the listing warning (this account can list the folder in spite of the denial)"
                                    : "Tested: the listing warning (this account can't list the folder)");

            var gd = new GameData(dir, mastersDir: second);
            Assert.Equal("(no name)  [ChildThing]", gd.Describe(Ref("Child.esm", 0x900)));
            Assert.Equal(listed ? 1 : 2, gd.Warnings.Count);
            if (!listed) Assert.StartsWith($"{second}: can't list the folder (", gd.Warnings[0]);
            Assert.Equal($"Child.esm: master NotThere.esm isn't in {dir} or {second}; counted as a full plugin", gd.Warnings[^1]);
        }
        finally
        {
            if (OperatingSystem.IsWindows()) Icacls("/remove:d", "*S-1-1-0");
            else File.SetUnixFileMode(second, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // ---- names ----

    [Theory]
    [InlineData("<ID=000048F3>DarkStar.MPb-Mark-V Obliterator", "DarkStar.MPb-Mark-V Obliterator")]
    [InlineData("<ID=000048", "<ID=000048")]                 // too short to hold the tag
    [InlineData("A <ID=000048F3> Gun", "A <ID=000048F3> Gun")]
    public void The_tag_in_front_of_a_name_is_left_out_as_the_game_does(string inPlugin, string shown)
    {
        Plugin("Tagged.esm", 0x1, ["MadeUpMaster.esm"], Group("GBFM", Record("GBFM", 0x01000900, [.. Sub("EDID", Z("TaggedGun")), .. Sub("FULL", Z(inPlugin))])));
        Assert.Equal(shown, new GameData(dir).Get("Tagged.esm", 0x900)!.Name);
    }

    [Fact]
    public void Compressed_record_and_plain_name()
    {
        Masters();
        Plugin("Plain.esm", 0x1, ["MadeUpMaster.esm"],
            Group("WEAP", Record("WEAP", 0x01000900, [.. Sub("EDID", Z("ZipGun")), .. Sub("FULL", Z("Zip Gun"))], compress: true)));
        var gd = new GameData(dir);
        var r = gd.Get(Ref("Plain.esm", 0x900))!;
        Assert.Equal("WEAP", r.Signature);
        Assert.Equal("Zip Gun  [ZipGun]", gd.Describe(Ref("Plain.esm", 0x900)));
        Assert.Equal("Master Quest  [MasterQuest]", gd.Describe(Ref("MadeUpMaster.esm", 0x800)));
    }

    [Fact]
    public void Placed_reference_position_comes_from_its_DATA_subrecord()
    {
        Masters();
        byte[] Data(params float[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
        Plugin("Placed.esm", 0x1, ["MadeUpMaster.esm"],
            Group("STAT", Record("STAT", 0x01000900, Sub("EDID", Z("MadeUpRock")))),
            Group("CELL", Record("REFR", 0x01000901, [.. Sub("EDID", Z("MadeUpRockRef")), .. Sub("NAME", U32(0x01000900)),
                                                      .. Sub("DATA", Data(1.5f, -2f, 30f, 0f, 0f, MathF.PI))]),
                          Record("REFR", 0x01000902, [.. Sub("NAME", U32(0x01000900)), .. Sub("DATA", Data(1f, 2f))])), // DATA too short
            Group("MISC", Record("MISC", 0x01000903, [.. Sub("EDID", Z("NotPlaced")), .. Sub("DATA", Data(1f, 2f, 3f, 4f, 5f, 6f))])));
        var gd = new GameData(dir);
        int scans = 0;
        gd.Log = line => { if (line.Contains("scanned for")) scans++; };
        gd.LoadMany([Ref("Placed.esm", 0x901), Ref("Placed.esm", 0x902), Ref("Placed.esm", 0x903)]);
        Assert.Equal(2, scans); // one pass for the three forms, one for their base object
        Assert.Equal(new Placement(1.5f, -2f, 30f, 0f, 0f, MathF.PI), gd.Get(Ref("Placed.esm", 0x901))!.Placed);
        Assert.Null(gd.Get(Ref("Placed.esm", 0x902))!.Placed);
        Assert.Null(gd.Get(Ref("Placed.esm", 0x903))!.Placed); // a MISC's DATA isn't a placement
        Assert.Equal("(no name)  [MadeUpRockRef -> MadeUpRock]", gd.Describe(Ref("Placed.esm", 0x901)));
        Assert.Equal(2, scans); // the base object was already read
    }

    static byte[] Strings(params (uint Id, string Text)[] items)
    {
        var data = new Writer();
        var dirW = new Writer();
        foreach (var (id, text) in items) { dirW.U32(id).U32((uint)data.Length); data.Bytes(Z(text)); }
        return new Writer().U32((uint)items.Length).U32((uint)data.Length).Bytes(dirW.ToArray()).Bytes(data.ToArray()).ToArray();
    }

    [Fact]
    public void Localized_name_from_a_loose_strings_file()
    {
        Masters();
        Plugin("Loc.esm", 0x81, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000900, [.. Sub("EDID", Z("LocThing")), .. Sub("FULL", U32(0x42))])));
        Directory.CreateDirectory(Path.Combine(dir, "Strings"));
        File.WriteAllBytes(Path.Combine(dir, "Strings", "Loc_en.strings"), Strings((0x41, "Wrong"), (0x42, "Made-Up Thing")));
        Assert.Equal("Made-Up Thing  [LocThing]", new GameData(dir).Describe(Ref("Loc.esm", 0x900)));
    }

    [Fact]
    public void The_log_says_what_was_scanned_and_where_names_came_from()
    {
        Masters();
        Plugin("LogLoc.esm", 0x81, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000900, [.. Sub("EDID", Z("LogThing")), .. Sub("FULL", U32(0x42))])));
        Directory.CreateDirectory(Path.Combine(dir, "Strings"));
        File.WriteAllBytes(Path.Combine(dir, "Strings", "LogLoc_en.strings"), Strings((0x42, "Logged Thing")));
        var log = new List<string>();
        var gd = new GameData(dir) { Log = log.Add };
        gd.Load("LogLoc.esm", [0x900, 0x901], warnMissing: false);
        Assert.Contains(log, l => l.StartsWith("LogLoc.esm: full plugin, localized, masters 1 full / 0 medium / 0 light"));
        Assert.Contains(log, l => l.StartsWith("LogLoc.esm: scanned for 2 form(s), found 1"));
        Assert.Contains(log, l => l.StartsWith("LogLoc.esm: names from loose ") && l.EndsWith("LogLoc_en.strings"));
    }

    [Fact]
    public void Localized_name_from_the_plugins_ba2()
    {
        Masters();
        Plugin("LocBa.esm", 0x81, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000900, [.. Sub("EDID", Z("BaThing")), .. Sub("FULL", U32(7))])));
        var file = Strings((7, "Archived Name"));
        var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(file);
        var packed = ms.ToArray();
        string name = "strings/LocBa_de.strings";
        long dataAt = 32 + 36, namesAt = dataAt + packed.Length;
        var w = new Writer().Ascii("BTDX").U32(2).Ascii("GNRL").U32(1).U64((ulong)namesAt).U32(1).U32(0)
            .U32(0).Ascii("stri").U32(0).U32(0).U64((ulong)dataAt).U32((uint)packed.Length).U32((uint)file.Length).U32(0xBAADF00D)
            .Bytes(packed).Str(name);
        File.WriteAllBytes(Path.Combine(dir, "LocBa - Localization.ba2"), w.ToArray());
        Assert.Equal("Archived Name  [BaThing]", new GameData(dir, "de").Describe(Ref("LocBa.esm", 0x900)));
    }

    [Fact]
    public void Plugin_and_loose_strings_are_found_in_any_spelling()
    {
        // Linux and Proton file systems are case-sensitive; a save may spell the plugin differently from the file.
        Masters();
        Plugin("MixedCase.esm", 0x81, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000900, [.. Sub("EDID", Z("CaseThing")), .. Sub("FULL", U32(0x42))])));
        Directory.CreateDirectory(Path.Combine(dir, "strings"));
        File.WriteAllBytes(Path.Combine(dir, "strings", "MIXEDCASE_en.strings"), Strings((0x42, "Any Case Thing")));
        var gd = new GameData(dir);
        Assert.True(gd.HasPlugin("mixedcase.ESM"));
        Assert.Equal("Any Case Thing  [CaseThing]", gd.Describe(Ref("mixedcase.esm", 0x900)));
        Assert.Empty(gd.Warnings);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("..\\x")]
    [InlineData("a/b")]
    public void A_language_that_is_a_path_is_refused(string lang)
    {
        var e = Assert.Throws<ArgumentException>(() => new GameData(dir, lang));
        Assert.Contains("isn't a language code", e.Message);
        Assert.Equal("de", new GameData(dir, "de").Language);
    }

    [Fact]
    public void A_plugins_ba2_is_found_in_any_spelling()
    {
        Masters();
        Plugin("CaseBa.esm", 0x81, ["MadeUpMaster.esm"], Group("MISC", Record("MISC", 0x01000900, [.. Sub("EDID", Z("CaseBaThing")), .. Sub("FULL", U32(7))])));
        var file = Strings((7, "Archived Any Case"));
        var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(file);
        var packed = ms.ToArray();
        string name = "strings/CaseBa_en.strings";
        long dataAt = 32 + 36, namesAt = dataAt + packed.Length;
        var w = new Writer().Ascii("BTDX").U32(2).Ascii("GNRL").U32(1).U64((ulong)namesAt).U32(1).U32(0)
            .U32(0).Ascii("stri").U32(0).U32(0).U64((ulong)dataAt).U32((uint)packed.Length).U32((uint)file.Length).U32(0xBAADF00D)
            .Bytes(packed).Str(name);
        File.WriteAllBytes(Path.Combine(dir, "caseba - localization.BA2"), w.ToArray());
        Assert.Equal("Archived Any Case  [CaseBaThing]", new GameData(dir).Describe(Ref("CaseBa.esm", 0x900)));
    }

    [Fact]
    public void Placed_reference_is_described_by_its_base_object()
    {
        Masters();
        Plugin("Refs.esm", 0x1, ["MadeUpMaster.esm"],
            Group("CONT", Record("CONT", 0x01000900, [.. Sub("EDID", Z("BoxBase")), .. Sub("FULL", Z("Supply Box"))])),
            Group("CELL", Record("REFR", 0x01000901, Sub("NAME", U32(0x01000900))), Record("REFR", 0x01000902, Sub("NAME", U32(0x00000800))),
                Record("REFR", 0x01000903, [.. Sub("EDID", Z("BoxRef")), .. Sub("NAME", U32(0x01000900))])));
        var gd = new GameData(dir);
        Assert.Equal("Supply Box  [BoxBase]", gd.Describe(Ref("Refs.esm", 0x901)));
        Assert.Equal("Master Quest  [MasterQuest]", gd.Describe(Ref("Refs.esm", 0x902))); // base in the master
        Assert.Equal("Supply Box  [BoxRef -> BoxBase]", gd.Describe(Ref("Refs.esm", 0x903))); // own editor ID and the base's
    }

    [Fact]
    public void Missing_plugin_and_unknown_forms()
    {
        Masters();
        var gd = new GameData(dir);
        Assert.False(gd.HasPlugin("NotThere.esm"));
        Assert.False(gd.HasPlugin("?light 5"));
        Assert.True(gd.HasPlugin("madeupmaster.esm"));
        Assert.Equal("", gd.Describe(Ref("NotThere.esm", 0x800)));
        Assert.Equal("", gd.Describe(new FormRef { FormId = 0xFF000001, Plugin = "", LocalId = 1 }));
        Assert.Null(gd.Get(Ref("MadeUpMaster.esm", 0x999)));
        Assert.Empty(gd.Warnings); // Get never warns about missing forms
        gd.Load("MadeUpMaster.esm", [0x998]);
        Assert.Single(gd.Warnings);
    }

    // ---- the commands with --data, on a made-up save and a made-up Data folder ----

    /// <summary>A made-up change record of type 0 for Starfield.esm form <paramref name="self"/>: change flags, one
    /// reference (itself) and 4 data bytes.</summary>
    static byte[] SaveRecord(uint self) =>
        new Writer().U8(0x02 | 0x08 | 0x20).Ref(1, self).U32(0x1).Vsval(1).Vsval(4).Ref(1, self).U32(0).ToArray();

    /// <summary>A made-up Starfield.esm with three placed references, each on its own base object.</summary>
    void PlacedPlugin() =>
        Plugin("Starfield.esm", 0x1, [],
            Group("STAT", Record("STAT", 0x00000900, Sub("EDID", Z("MadeUpRockA"))), Record("STAT", 0x00000904, Sub("EDID", Z("MadeUpRockB"))),
                          Record("STAT", 0x00000905, Sub("EDID", Z("MadeUpRockC")))),
            Group("CELL", Record("REFR", 0x00000901, Sub("NAME", U32(0x00000900))), Record("REFR", 0x00000902, Sub("NAME", U32(0x00000904))),
                          Record("REFR", 0x00000903, Sub("NAME", U32(0x00000905)))));

    [Fact]
    public void Records_with_data_reads_the_base_objects_in_one_pass()
    {
        PlacedPlugin();
        string path = ToolRunner.WriteSfs(new FakeSave { Groups = [(0, 3)], Records = [SaveRecord(0x901), SaveRecord(0x902), SaveRecord(0x903)] }.Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "records", path, "--data", dir, "--verbose");
            Assert.Equal(0, code);
            Assert.Contains("(no name)  [MadeUpRockA]", text);
            Assert.Contains("(no name)  [MadeUpRockC]", text);
            // one pass for the three references, one for their three base objects (not one per base object)
            Assert.Equal(2, err.Split('\n').Count(l => l.Contains("Starfield.esm: scanned for")));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Ships_with_data_names_the_placed_ship_and_every_template()
    {
        Plugin("Starfield.esm", 0x1, [],
            Group("GBFM", Record("GBFM", 0x00000900, Sub("EDID", Z("MadeUpShipA"))), Record("GBFM", 0x00000902, Sub("EDID", Z("MadeUpShipB"))),
                          Record("GBFM", 0x00000905, [.. Sub("EDID", Z("MadeUpShipC")), .. Sub("FULL", Z("Made-Up Hauler"))])),
            Group("CELL", Record("REFR", 0x00000901, [.. Sub("EDID", Z("MadeUpShipRef")), .. Sub("NAME", U32(0x00000905))])));
        string path = ToolRunner.WriteSfs(ShipTests.Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "ships", path, "--data", dir);
            Assert.Equal(0, code);
            Assert.Equal("", err);
            text = text.Replace("\r", "");
            Assert.Contains("  00000901 Starfield.esm:901  [MadeUpShipRef]\n    made from Starfield.esm:905  Made-Up Hauler  [MadeUpShipC]\n", text);
            Assert.Contains("  FF000812 (created)  (home ship)\n    made from Starfield.esm:900  (no name)  [MadeUpShipA]\n", text);
            Assert.Contains("  FF000813 (created)\n    made from a template the save doesn't name\n", text);

            // A Data folder without the plugin: no names, and a warning for the plugin.
            string empty = Directory.CreateDirectory(Path.Combine(dir, "Empty")).FullName;
            (code, text, err) = ToolRunner.Run(output, "ships", path, "--data", empty);
            Assert.Equal(1, code);
            Assert.Contains("made from a template that wasn't found in the Data folder", text);
            Assert.Contains("aren't in " + empty, err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Outposts_with_data_names_the_kinds_and_what_a_location_names()
    {
        Plugin("Starfield.esm", 0x1, [],
            Group("STAT", Record("STAT", 0x00000900, [.. Sub("EDID", Z("MadeUpWall")), .. Sub("FULL", Z("Made-Up Wall"))])));
        Plugin("SFBGS050.esm", 0x1, ["Starfield.esm"], Group("KYWD", Record("KYWD", 0x01000777, Sub("EDID", Z("MadeUpQuestPlace")))));
        string path = ToolRunner.WriteSfs(OutpostTests.Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "outposts", path, "--data", dir);
            Assert.Equal(0, code);
            Assert.Equal("", err);
            Assert.Contains("2  Starfield.esm:900  Made-Up Wall  [MadeUpWall]", text);
            Assert.Contains("FF000831  names SFBGS050.esm:777  (no name)  [MadeUpQuestPlace]", text);

            // A Data folder without the plugins: no names, and a warning.
            string empty = Directory.CreateDirectory(Path.Combine(dir, "Empty")).FullName;
            (code, text, err) = ToolRunner.Run(output, "outposts", path, "--data", empty);
            Assert.Equal(1, code);
            Assert.Contains("aren't in " + empty, err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Outposts_counts_the_records_of_missing_plugins_not_the_kinds_of_object()
    {
        // Four linked objects (two of one kind) and a beacon from Starfield.esm; a beacon and a location's name from SFBGS050.esm.
        var save = OutpostTests.Save();
        string path = ToolRunner.WriteSfs(save.Build());
        // One more location, which names two forms of SFBGS050.esm and one of Starfield.esm: one record.
        save.Records.Add(OutpostTests.Location(0x833, (0, 1), (0, 2), (1, 0x903), (1, 0x234F1)));
        save.Groups[2] = (36, 4);
        string more = ToolRunner.WriteSfs(save.Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "outposts", path, "--data", dir);
            Assert.Equal(1, code);
            Assert.Contains("7 record(s) belong to 2 plugin(s) that aren't in", err);
            Assert.Contains("Starfield.esm (5), SFBGS050.esm (2)", err);

            (_, _, err) = ToolRunner.Run(output, "outposts", more, "--data", dir);
            Assert.Contains("8 record(s) belong to 2 plugin(s) that aren't in", err);
            Assert.Contains("Starfield.esm (6), SFBGS050.esm (3)", err);
        }
        finally { File.Delete(path); File.Delete(more); }
    }

    [Fact]
    public void Ships_counts_each_ship_of_a_missing_plugin_once()
    {
        // The plugin's ship, and the two created ships whose template the save names.
        string path = ToolRunner.WriteSfs(ShipTests.Save().Build());
        try { Assert.Contains("3 record(s) belong to 1 plugin(s) that aren't in", ToolRunner.Run(output, "ships", path, "--data", dir).Err); }
        finally { File.Delete(path); }
    }

    /// <summary>A made-up save with one type-0 record and one quest record (running, stage 10).</summary>
    static string RecordAndQuestSave()
    {
        var quest = new Writer().U32(0x1).Vsval(1).U16(10).U8(1).ToArray();
        return ToolRunner.WriteSfs(new FakeSave
        {
            Groups = [(0, 1), (8, 1)],
            Records = [SaveRecord(0x901), new Writer().U8(0x02 | 0x08 | 0x20).Ref(1, 0x123).U32(0x80000002).Vsval(1)
                                              .Vsval((uint)quest.Length).Ref(1, 0x123).Bytes(quest).ToArray()],
        }.Build());
    }

    [Fact]
    public void Data_folder_warnings_end_with_exit_code_1()
    {
        string path = RecordAndQuestSave();
        string empty = Directory.CreateDirectory(Path.Combine(dir, "Empty")).FullName;
        try
        {
            // A folder with no Starfield.esm: the save's plugins aren't there, so nothing gets a name.
            foreach (var command in new[] { "records", "quests", "positions" })
            {
                var (code, _, err) = ToolRunner.Run(output, command, path, "--data", empty);
                Assert.Equal(1, code);
                Assert.Contains("has no Starfield.esm; is it the game's Data folder?", err);
            }
            var (_, _, qerr) = ToolRunner.Run(output, "quests", path, "--data", empty);
            Assert.Contains("1 quest record(s) belong to 1 plugin(s) that aren't in", qerr);
            // Both warnings name the other reason too, in words that hold whichever of the two folders --data names.
            const string Why = @"(the mods were removed since the save, or are only in the game's other Data folder? It has two: its own and Documents\My Games\Starfield\Data): Starfield.esm (";
            Assert.Contains(Why, qerr);
            Assert.Contains(Why, ToolRunner.Run(output, "records", path, "--data", empty).Err);

            // A warning from reading the plugins: a localized plugin with no strings file.
            Plugin("Starfield.esm", 0x81, [],
                Group("CELL", Record("REFR", 0x00000901, [.. Sub("EDID", Z("MadeUpRef")), .. Sub("FULL", U32(0x42))])));
            var (rcode, rtext, rerr) = ToolRunner.Run(output, "records", path, "--data", dir);
            Assert.Equal(1, rcode);
            Assert.Contains("[MadeUpRef]", rtext);
            Assert.Contains("warning: Starfield.esm: no Starfield_en.strings", rerr);

            // No warning: exit 0.
            PlacedPlugin();
            Assert.Equal(0, ToolRunner.Run(output, "records", path, "--data", dir).Code);
        }
        finally { File.Delete(path); }
    }

    /// <summary>The program looks for a missing master in the user's Documents. A test can move that folder on Linux
    /// only, so on Windows this checks the other outcome: a master in neither folder. The real folder is
    /// <see cref="The_real_documents_folder_is_searched_both_ways"/>.</summary>
    [Fact]
    public void A_master_only_in_the_documents_folder_counts_as_its_real_kind()
    {
        string home = Path.Combine(dir, "Home");
        string documents = Directory.CreateDirectory(Path.Combine(home, "Documents", "My Games", "Starfield", "Data")).FullName;
        CheckMasterInDocuments(home, documents, found: !OperatingSystem.IsWindows());
    }

    /// <summary><paramref name="found"/>: whether <paramref name="documents"/> is the Documents folder the program
    /// sees.</summary>
    void CheckMasterInDocuments(string home, string documents, bool found)
    {
        Plugin("DocsLight.esm", 0x101, []);
        File.Move(Path.Combine(dir, "DocsLight.esm"), Path.Combine(documents, "DocsLight.esm"));
        Plugin("Starfield.esm", 0x1, ["DocsLight.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("EDID", Z("MadeUpRef")))));
        string path = RecordAndQuestSave();
        try
        {
            var (code, text, err) = ToolRunner.RunAtHome(home, output, "records", path, "--data", dir);
            if (!found)
            {
                Assert.Equal(1, code);
                Assert.Contains($"warning: Starfield.esm: master DocsLight.esm isn't in {dir}", err);
            }
            else
            {
                Assert.Equal((0, ""), (code, err));
                Assert.Contains("[MadeUpRef]", text);
            }

            // The log says which folder; with --redact without the path, which holds the user's name. When the program
            // doesn't see the made-up one, that is the real Documents folder, which has a Starfield Data folder on some PCs.
            string? second = found ? documents : DataFolder.InDocuments(dir);
            (_, _, err) = ToolRunner.RunAtHome(home, output, "records", path, "--data", dir, "--verbose");
            Assert.Equal(second != null, err.Contains($"masters that aren't there are looked for in {second}"));
            (_, _, err) = ToolRunner.RunAtHome(home, output, "records", path, "--data", dir, "--verbose", "--redact");
            Assert.DoesNotContain(home, err);
            Assert.DoesNotContain(documents, err);
            Assert.Equal(second != null, err.Contains(@"are looked for in Documents\My Games\Starfield\Data"));

            // A master in neither folder: the warning names both, the second one without the path.
            Plugin("Starfield.esm", 0x1, ["NotThere.esm"], Group("CELL", Record("REFR", 0x01000901, Sub("EDID", Z("MadeUpRef")))));
            foreach (string[] more in new[] { Array.Empty<string>(), ["--redact"] })
            {
                (code, _, err) = ToolRunner.RunAtHome(home, output, ["records", path, "--data", dir, .. more]);
                Assert.Equal(1, code);
                string folders = second == null ? dir : dir + @" or Documents\My Games\Starfield\Data";
                Assert.Equal($"warning: Starfield.esm: master NotThere.esm isn't in {folders}; counted as a full plugin", err.Trim());
            }

            // With every master in the --data folder, no second folder is looked for.
            Plugin("Starfield.esm", 0x1, [], Group("CELL", Record("REFR", 0x00000901, Sub("EDID", Z("MadeUpRef")))));
            (code, _, err) = ToolRunner.RunAtHome(home, output, "records", path, "--data", dir, "--verbose");
            Assert.Equal(0, code);
            Assert.DoesNotContain("are looked for in", err);
        }
        finally { File.Delete(path); }
    }

    /// <summary>The other direction: --data names the Documents folder, and the master is in the game's own Data folder.
    /// Like the test above, it needs a moved home folder, so it runs on Linux only; on Windows the real folder is
    /// <see cref="The_real_documents_folder_is_searched_both_ways"/>.</summary>
    [Fact]
    public void With_the_documents_folder_as_data_a_missing_master_is_looked_for_in_the_games_own_folder()
    {
        if (OperatingSystem.IsWindows())
        {
            output.WriteLine("NOT TESTED here: the Documents folder as --data (a test can't move that folder on Windows)");
            return;
        }
        output.WriteLine("Tested: the Documents folder as --data");
        string home = Path.Combine(dir, "Home");
        string documents = Directory.CreateDirectory(Path.Combine(home, "Documents", "My Games", "Starfield", "Data")).FullName;
        CheckDocumentsAsData(home, documents);
    }

    /// <summary>STARFIELD_DATA can name the Data folder in Documents, and that folder can hold a Starfield.esm of its
    /// own: the search for the game's own folder goes on past it. Linux only, where the made-up Steam folder is found
    /// without STARFIELD_DATA.</summary>
    [Fact]
    public void A_STARFIELD_DATA_that_names_the_documents_folder_does_not_end_the_search_for_the_games_own()
    {
        if (OperatingSystem.IsWindows())
        {
            output.WriteLine("NOT TESTED here: STARFIELD_DATA naming the Documents folder (a test can't move that folder on Windows)");
            return;
        }
        output.WriteLine("Tested: STARFIELD_DATA naming the Documents folder");
        string home = Path.Combine(dir, "Home");
        string documents = Directory.CreateDirectory(Path.Combine(home, "Documents", "My Games", "Starfield", "Data")).FullName;
        string game = Directory.CreateDirectory(Path.Combine(home, ".steam", "steam", "steamapps", "common", "Starfield", "Data")).FullName;
        void PluginIn(string folder, string name, uint flags, string[] masters)
        {
            Plugin(name, flags, masters);
            File.Move(Path.Combine(dir, name), Path.Combine(folder, name), overwrite: true);
        }
        PluginIn(game, "Starfield.esm", 0x1, []);
        PluginIn(game, "GameLight.esm", 0x101, []);
        PluginIn(documents, "Starfield.esm", 0x1, ["GameLight.esm"]);
        var record = new Writer().U8(0x02 | 0x08 | 0x20).Ref(0, 1).U32(0x1).Vsval(1).Vsval(4).Ref(0, 1).U32(0).ToArray();
        string path = ToolRunner.WriteSfs(new FakeSave { FormIds = [0x00000901], Groups = [(0, 1)], Records = [record] }.Build());
        try
        {
            var (code, _, err) = ToolRunner.RunAtHome(home, documents, output, "records", path, "--data", documents);
            Assert.Equal((0, ""), (code, err));
        }
        finally { File.Delete(path); }
    }

    /// <summary><paramref name="documents"/> is the Documents folder the program sees. The game's own folder is a
    /// made-up Steam one in <paramref name="home"/>; Windows finds it only through STARFIELD_DATA.</summary>
    void CheckDocumentsAsData(string home, string documents)
    {
        string game = Directory.CreateDirectory(Path.Combine(home, ".steam", "steam", "steamapps", "common", "Starfield", "Data")).FullName;
        string? starfieldData = OperatingSystem.IsWindows() ? game : null;
        (int Code, string Out, string Err) Run(params string[] args) => ToolRunner.RunAtHome(home, starfieldData, output, args);
        void PluginIn(string folder, string name, uint flags, string[] masters, params byte[][] groups)
        {
            Plugin(name, flags, masters, groups);
            File.Move(Path.Combine(dir, name), Path.Combine(folder, name), overwrite: true);
        }
        PluginIn(game, "Starfield.esm", 0x1, []);
        PluginIn(game, "GameLight.esm", 0x101, []);
        PluginIn(documents, "Made-Up-Full.esm", 0x1, ["GameLight.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("EDID", Z("MadeUpRef")))));
        // A record of Made-Up-Full.esm: the first entry of the save's form ID list, as itself and as its one reference.
        var record = new Writer().U8(0x02 | 0x08 | 0x20).Ref(0, 1).U32(0x1).Vsval(1).Vsval(4).Ref(0, 1).U32(0).ToArray();
        string path = ToolRunner.WriteSfs(new FakeSave { FormIds = [0x01000901], Groups = [(0, 1)], Records = [record] }.Build());
        const string Own = "the game's own Data folder";
        string noGame = $"warning: {documents} has no Starfield.esm: it is the Data folder in Documents, so the game's own records " +
                        $"have no names; for those, give the game's own Data folder{Environment.NewLine}";
        try
        {
            var (code, text, err) = Run("records", path, "--data", documents);
            Assert.Equal((1, noGame), (code, err));
            Assert.Contains("[MadeUpRef]", text);

            // The log names the folder that was found; with --redact without its path, which nobody typed.
            (_, _, err) = Run("records", path, "--data", documents, "--verbose");
            Assert.Contains($"masters that aren't there are looked for in {game}{Environment.NewLine}", err);
            (_, _, err) = Run("records", path, "--data", documents, "--verbose", "--redact");
            Assert.Contains($"masters that aren't there are looked for in {Own}{Environment.NewLine}", err);
            Assert.DoesNotContain(game, err);

            // The warning names both folders, and says so when the game's own wasn't found.
            File.Delete(Path.Combine(game, "GameLight.esm"));
            (_, _, err) = Run("records", path, "--data", documents);
            Assert.Equal($"{noGame}warning: Made-Up-Full.esm: master GameLight.esm isn't in {documents} or {Own}; counted as a full plugin{Environment.NewLine}", err);
            // Without the made-up game folder, Windows would go on to a game installed on this PC.
            if (OperatingSystem.IsWindows() && DataFolder.Find() != null)
            {
                output.WriteLine("NOT TESTED here: the game's own Data folder not found (a game is installed)");
                return;
            }
            File.Delete(Path.Combine(game, "Starfield.esm"));
            (_, _, err) = Run("records", path, "--data", documents);
            Assert.Equal($"{noGame}warning: Made-Up-Full.esm: master GameLight.esm isn't in {documents}, and {Own} wasn't found; counted as a full plugin{Environment.NewLine}", err);
        }
        finally { File.Delete(path); }
    }

    /// <summary>Windows has no way to move the Documents folder for a test, so this one writes made-up plugins into
    /// the real one. It does that only when SFS_TEST_REAL_DOCUMENTS is set, as CI does on its Windows runner, which is
    /// thrown away afterwards, and only into a folder it makes itself.</summary>
    [Fact]
    public void The_real_documents_folder_is_searched_both_ways()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("SFS_TEST_REAL_DOCUMENTS") is not { Length: > 0 })
        {
            output.WriteLine("NOT TESTED here: the real Documents folder (Windows only, and only with SFS_TEST_REAL_DOCUMENTS set)");
            return;
        }
        string root = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        Assert.NotEqual("", root);
        string documents = Path.Combine(root, "My Games", "Starfield", "Data");
        Assert.False(Directory.Exists(documents), $"{documents} is there already; this test writes only into a folder it makes");
        var made = new List<string>();   // deepest first
        for (string folder = documents; !Directory.Exists(folder); folder = Path.GetDirectoryName(folder)!) made.Add(folder);
        Directory.CreateDirectory(documents);
        try
        {
            string home = Path.Combine(dir, "Home");
            CheckMasterInDocuments(home, documents, found: true);
            CheckDocumentsAsData(home, documents);
        }
        finally
        {
            foreach (var name in new[] { "DocsLight.esm", "Made-Up-Full.esm" }) File.Delete(Path.Combine(documents, name));
            foreach (var folder in made) Directory.Delete(folder);   // fails on anything this test didn't put there
        }
        output.WriteLine("Tested: the real Documents folder, both ways");
    }

    [Fact]
    public void Compare_names_the_quests_and_records_that_differ()
    {
        string a = RecordAndQuestSave(), b = ToolRunner.WriteSfs(new FakeSave().Build());
        string empty = Directory.CreateDirectory(Path.Combine(dir, "Empty")).FullName;
        try
        {
            Plugin("Starfield.esm", 0x1, [],
                Group("QUST", Record("QUST", 0x00000123, [.. Sub("EDID", Z("MadeUpQuest")), .. Sub("FULL", Z("A Made-Up Quest"))])));
            var (code, text, _) = ToolRunner.Run(output, "compare", a, b, "--quests", "--data", dir);
            Assert.Equal(0, code);
            Assert.Contains("[MadeUpQuest]", text);
            Assert.Contains("A Made-Up Quest", text);

            (code, _, var err) = ToolRunner.Run(output, "compare", a, b, "--quests", "--data", empty);
            Assert.Equal(1, code);
            Assert.Contains("1 quest record(s) belong to 1 plugin(s) that aren't in", err);

            foreach (string[] saves in new[] { new[] { a, b }, ["--good", a, "--bad", b] })
                foreach (string[] what in new[] { new[] { "--quests" }, ["--plugin", "Starfield.esm"] })
                {
                    (code, text, _) = ToolRunner.Run(output, ["compare", .. saves, .. what, "--data", dir, "--lang", "en"]);
                    Assert.Equal(0, code);
                    Assert.Contains("A Made-Up Quest", text);
                    (code, _, err) = ToolRunner.Run(output, ["compare", .. saves, .. what, "--data", empty]);
                    Assert.Equal(1, code);
                    Assert.Contains("belong to 1 plugin(s) that aren't in", err);
                }
        }
        finally { File.Delete(a); File.Delete(b); }
    }

    // ---- every warning is kept ----

    [Fact]
    public void Every_warning_is_kept_however_many_there_are()
    {
        // 60 plugins with a master that is nowhere, then one cut off inside a record: the last one is the one to act on.
        var names = Enumerable.Range(1, 60).Select(i => $"MadeUp{i:00}.esm").ToList();
        foreach (var name in names)
            Plugin(name, 0x1, ["Gone.esm"], Group("MISC", Record("MISC", 0x01000900, Sub("EDID", Z("MadeUpThing")))));
        Plugin("Starfield.esm", 0x1, []);
        Plugin("ZCut.esm", 0x1, ["Starfield.esm"], Group("MISC", Record("MISC", 0x01000900, Sub("EDID", Z("CutThing")))));
        string cut = Path.Combine(dir, "ZCut.esm");
        File.WriteAllBytes(cut, File.ReadAllBytes(cut)[..^1]);
        names.Add("ZCut.esm");

        var gd = new GameData(dir);
        foreach (var name in names) gd.Load(name, [0x900], warnMissing: false);
        Assert.Equal(names, gd.Warnings.Select(w => w.Split(':')[0]));
        Assert.Contains("can't read its records (", gd.Warnings[^1]);

        // The command prints them all.
        string path = ToolRunner.WriteSfs(new FakeSave
        {
            Full = ["Starfield.esm", .. names],
            FormIds = [.. names.Select((_, i) => (uint)(i + 1) << 24 | 0x900)],
            Groups = [(0, (uint)names.Count)],
            Records = [.. names.Select((_, i) => new Writer().U8(0x02 | 0x08 | 0x20).Ref(0, (uint)i + 1).U32(0x1).Vsval(1).Vsval(4)
                                                             .Ref(0, (uint)i + 1).U32(0).ToArray())],
        }.Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "records", path, "--data", dir);
            Assert.Equal(1, code);
            var warnings = err.Split('\n').Where(l => l.StartsWith("warning: ")).ToList();
            Assert.Equal(60, warnings.Count(l => l.Contains("master Gone.esm isn't in")));
            Assert.Contains(warnings, l => l.Contains("ZCut.esm: can't read its records ("));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_same_warning_is_kept_once()
    {
        var gd = new GameData(dir);
        gd.Load("NotThere.esm", [0x900]);
        gd.Load("NotThere.esm", [0x901]);
        Assert.Equal([$"NotThere.esm: not in {dir}"], gd.Warnings);
    }

    // ---- overrides of placed references (--placed) ----

    static byte[] Floats(params float[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();

    /// <summary>Starfield.esm with two placed references (0x901 at x 1, 0x902 at x 2), and two plugins that move 0x901.</summary>
    void OverridePlugins()
    {
        Plugin("Starfield.esm", 0x1, [],
            Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(1, 0, 0, 0, 0, 0))),
                          Record("REFR", 0x00000902, Sub("DATA", Floats(2, 0, 0, 0, 0, 0)))));
        Plugin("MoverA.esp", 0x0, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(10, 0, 0, 0, 0, 0)))));
        // Compressed on purpose: a real override is often stored that way.
        Plugin("MoverB.esp", 0x0, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(20, 0, 0, 0, 0, 0)), compress: true)));
    }

    /// <summary>A save's plugin list for <see cref="GameData.LoadOrder"/>: "light:" or "medium:" before a name files it
    /// under that kind, as the save does; any other name is full.</summary>
    static List<(string Name, string Kind)> Order(params string[] names) =>
        names.Select(n => n.Split(':') is [var kind, var name] ? (name, kind) : (n, "full")).ToList();

    [Fact]
    public void The_winning_override_in_the_load_order_gives_the_placed_position()
    {
        OverridePlugins();
        var forms = new[] { Ref("Starfield.esm", 0x901), Ref("Starfield.esm", 0x902) };

        var gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverA.esp", "MoverB.esp") };
        gd.LoadMany(forms);
        Assert.Equal(1f, gd.Get(forms[0])!.Placed!.X);   // before ResolveOverrides: the plugin's own position
        gd.ResolveOverrides(forms);
        Assert.Equal(20f, gd.Get(forms[0])!.Placed!.X);
        Assert.Equal("MoverB.esp", gd.Get(forms[0])!.PlacedFrom);
        Assert.Equal(2f, gd.Get(forms[1])!.Placed!.X);   // nobody overrides 0x902
        Assert.Equal("", gd.Get(forms[1])!.PlacedFrom);

        // The other order: MoverA loads last and wins; a plugin that isn't in the load order is ignored.
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverB.esp", "MoverA.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal(10f, gd.Get(forms[0])!.Placed!.X);
        Assert.Equal("MoverA.esp", gd.Get(forms[0])!.PlacedFrom);
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverA.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal(10f, gd.Get(forms[0])!.Placed!.X);

        // Without a load order nothing changes.
        gd = new GameData(dir);
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal(1f, gd.Get(forms[0])!.Placed!.X);
        Assert.Empty(gd.Warnings);
    }

    [Fact]
    public void An_override_counts_wherever_the_save_lists_its_plugin()
    {
        // The save lists full plugins, then light, then medium, so a master can come after its override in the list;
        // listing the master is what makes a plugin an override.
        OverridePlugins();
        var forms = new[] { Ref("Starfield.esm", 0x901) };
        var gd = new GameData(dir) { LoadOrder = Order("MoverA.esp", "Starfield.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal(10f, gd.Get(forms[0])!.Placed!.X);
        Assert.Equal("MoverA.esp", gd.Get(forms[0])!.PlacedFrom);
    }

    [Fact]
    public void A_plugin_that_lists_the_other_as_a_master_wins_whatever_the_order_of_the_save_list()
    {
        // The save lists full, then light, then medium plugins: a light plugin that moves a reference and a full
        // patch that depends on it and moves it again are listed patch first.
        OverridePlugins();
        Plugin("MoverC.esp", 0x0, ["Starfield.esm", "MoverA.esp"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(30, 0, 0, 0, 0, 0)))));
        var forms = new[] { Ref("Starfield.esm", 0x901) };
        var gd = new GameData(dir) { LoadOrder = Order("MoverC.esp", "Starfield.esm", "MoverA.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal(30f, gd.Get(forms[0])!.Placed!.X);
        Assert.Equal("MoverC.esp", gd.Get(forms[0])!.PlacedFrom);

        // Three overriders: B (unrelated, listed last) doesn't beat C, which depends on A; and A is beaten by C.
        gd = new GameData(dir) { LoadOrder = Order("MoverC.esp", "Starfield.esm", "MoverA.esp", "MoverB.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverB.esp", gd.Get(forms[0])!.PlacedFrom);   // B and C are unrelated: the later in the list wins
        gd = new GameData(dir) { LoadOrder = Order("MoverB.esp", "MoverC.esp", "Starfield.esm", "MoverA.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverC.esp", gd.Get(forms[0])!.PlacedFrom);   // A is last in the list but C lists it as a master

        // A dependency through a plugin that overrides nothing: D lists C, C lists A. A is last in the list; D wins.
        Plugin("MoverD.esp", 0x0, ["Starfield.esm", "MoverE.esp"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(40, 0, 0, 0, 0, 0)))));
        Plugin("MoverE.esp", 0x0, ["Starfield.esm", "MoverA.esp"], Group("MISC", Record("MISC", 0x00000950, Sub("EDID", Z("Unrelated")))));
        gd = new GameData(dir) { LoadOrder = Order("MoverD.esp", "MoverE.esp", "Starfield.esm", "MoverA.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverD.esp", gd.Get(forms[0])!.PlacedFrom);
    }

    [Fact]
    public void Positions_placed_shows_the_override_and_its_plugin()
    {
        OverridePlugins();   // the made-up save lists Starfield.esm, then Made-Up-Full.esm
        Plugin("Made-Up-Full.esm", 0x0, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000812, Sub("DATA", Floats(100, 0, 0, 0, 0, 0)))));
        Plugin("Starfield.esm", 0x1, [], Group("CELL", Record("REFR", 0x00000812, Sub("DATA", Floats(1.5f, -2.25f, 10, 0, 0, 0))),
                                                     Record("REFR", 0x00000814, Sub("DATA", Floats(7, 8, 9, 0, 0, 0)))));
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, text, _) = ToolRunner.Run(output, "positions", path, "--data", dir, "--placed");
            Assert.Equal(0, code);
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Contains(lines, l => l.Contains("placed x     100.00") && l.Contains("(override in Made-Up-Full.esm)"));
            Assert.Contains(lines, l => l.Contains("placed x       7.00") && !l.Contains("override"));
            (_, text, _) = ToolRunner.Run(output, "positions", path, "--data", dir, "--placed", "--json");
            Assert.Contains("\"placedFrom\": \"Made-Up-Full.esm\"", text);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Unrelated_overriders_of_different_kinds_mark_the_winner_as_uncertain()
    {
        // The save lists full plugins, then light, then medium, and doesn't say how they interleave in the load
        // order, so between an unrelated full and light overrider the choice is a guess. Before: shown as certain.
        OverridePlugins();
        Plugin("MoverL.esm", 0x100, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(50, 0, 0, 0, 0, 0)))));
        var forms = new[] { Ref("Starfield.esm", 0x901) };
        var gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverA.esp", "MoverB.esp", "light:MoverL.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverL.esm", gd.Get(forms[0])!.PlacedFrom);
        // Only B is named: A and B are both full, and B comes after A in the list, so A can't win. Before: A and B.
        Assert.Equal(["MoverB.esp"], gd.Get(forms[0])!.PlacedMayAlsoWin);

        // Two unrelated full overriders: the save's list orders them, so the winner is certain.
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverA.esp", "MoverB.esp") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverB.esp", gd.Get(forms[0])!.PlacedFrom);
        Assert.Empty(gd.Get(forms[0])!.PlacedMayAlsoWin);

        // A full patch that lists the light plugin as a master wins for certain.
        Plugin("MoverP.esp", 0x0, ["Starfield.esm", "MoverL.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(60, 0, 0, 0, 0, 0)))));
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverP.esp", "light:MoverL.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverP.esp", gd.Get(forms[0])!.PlacedFrom);
        Assert.Empty(gd.Get(forms[0])!.PlacedMayAlsoWin);
    }

    [Fact]
    public void A_plugin_that_loads_before_the_winner_through_a_master_is_not_named_as_a_guess()
    {
        // The medium MoverM.esm lists MoverB.esp as a master, and B is listed after A (both full), so A loads before
        // M and can't win. Before: "a guess: MoverA.esp may win instead".
        OverridePlugins();
        Plugin("MoverM.esm", 0x400, ["Starfield.esm", "MoverB.esp"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(30, 0, 0, 0, 0, 0)))));
        var forms = new[] { Ref("Starfield.esm", 0x901) };
        var gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverA.esp", "MoverB.esp", "medium:MoverM.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverM.esm", gd.Get(forms[0])!.PlacedFrom);
        Assert.Empty(gd.Get(forms[0])!.PlacedMayAlsoWin);

        // The same through a master that doesn't override the reference: MoverN.esm needs MoverC.esp, listed after A.
        Plugin("MoverC.esp", 0x0, ["Starfield.esm"], Group("MISC", Record("MISC", 0x00000950, Sub("EDID", Z("Unrelated")))));
        Plugin("MoverN.esm", 0x400, ["Starfield.esm", "MoverC.esp"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(40, 0, 0, 0, 0, 0)))));
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverA.esp", "MoverC.esp", "medium:MoverN.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverN.esm", gd.Get(forms[0])!.PlacedFrom);
        Assert.Empty(gd.Get(forms[0])!.PlacedMayAlsoWin);

        // With C listed before A, that link says nothing about A, so the choice stays a guess.
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverC.esp", "MoverA.esp", "medium:MoverN.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverN.esm", gd.Get(forms[0])!.PlacedFrom);
        Assert.Equal(["MoverA.esp"], gd.Get(forms[0])!.PlacedMayAlsoWin);
    }

    [Fact]
    public void A_plugin_made_light_since_the_save_is_ordered_by_the_save_kind()
    {
        // MoverX.esp is light now, but the save files it under full, so the save's list doesn't order it against the
        // light MoverL.esm: the choice is a guess. Before: X was chained before L by its header kind, and L was shown
        // as the certain winner.
        OverridePlugins();
        Plugin("MoverX.esp", 0x100, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(70, 0, 0, 0, 0, 0)))));
        Plugin("MoverL.esm", 0x100, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000901, Sub("DATA", Floats(50, 0, 0, 0, 0, 0)))));
        var forms = new[] { Ref("Starfield.esm", 0x901) };
        var gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "MoverX.esp", "light:MoverL.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverL.esm", gd.Get(forms[0])!.PlacedFrom);
        Assert.Equal(["MoverX.esp"], gd.Get(forms[0])!.PlacedMayAlsoWin);

        // Filed under light in the save, X is listed before L in the same group, so L wins for certain.
        gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "light:MoverX.esp", "light:MoverL.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal("MoverL.esm", gd.Get(forms[0])!.PlacedFrom);
        Assert.Empty(gd.Get(forms[0])!.PlacedMayAlsoWin);
    }

    [Fact]
    public void Positions_placed_says_when_the_override_is_a_guess()
    {
        OverridePlugins();   // the made-up save lists Starfield.esm, Made-Up-Full.esm, then the light MadeUpLight0.esm
        Plugin("Made-Up-Full.esm", 0x0, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000812, Sub("DATA", Floats(100, 0, 0, 0, 0, 0)))));
        Plugin("MadeUpLight0.esm", 0x100, ["Starfield.esm"], Group("CELL", Record("REFR", 0x00000812, Sub("DATA", Floats(200, 0, 0, 0, 0, 0)))));
        Plugin("Starfield.esm", 0x1, [], Group("CELL", Record("REFR", 0x00000812, Sub("DATA", Floats(1.5f, -2.25f, 10, 0, 0, 0))),
                                                     Record("REFR", 0x00000814, Sub("DATA", Floats(7, 8, 9, 0, 0, 0)))));
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            var (code, text, _) = ToolRunner.Run(output, "positions", path, "--data", dir, "--placed");
            Assert.Equal(0, code);
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Contains(lines, l => l.Contains("placed x     200.00") && l.Contains("(override in MadeUpLight0.esm, a guess: Made-Up-Full.esm may win instead)"));
            Assert.Contains(lines, l => l.Contains("placed x       7.00") && !l.Contains("override"));
            (_, text, _) = ToolRunner.Run(output, "positions", path, "--data", dir, "--placed", "--json");
            using var doc = JsonDocument.Parse(text);
            var rows = doc.RootElement.GetProperty("positions").EnumerateArray().ToList();
            var guessed = rows.Single(r => r.GetProperty("placedFrom").GetString() == "MadeUpLight0.esm");
            Assert.Equal("Made-Up-Full.esm", guessed.GetProperty("placedMayAlsoWin").EnumerateArray().Single().GetString());
            Assert.Equal(0, rows.Single(r => r.GetProperty("placedFrom").GetString() == "Starfield.esm").GetProperty("placedMayAlsoWin").GetArrayLength());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Positions_with_a_limit_reads_only_the_shown_records()
    {
        PlacedPlugin();
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());   // two position records, cells 0x800 and 0x801
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "positions", path, "--data", dir, "--limit", "1", "--verbose");
            Assert.Equal(0, code);
            Assert.Contains("Starfield.esm: scanned for 2 form(s)", err);   // one record and its cell, not both records and both cells
            Assert.DoesNotContain("scanned for 4 form(s)", err);
            Assert.Contains("2 decoded, 0 not decoded, 1 shown", err);

            (_, _, err) = ToolRunner.Run(output, "positions", path, "--data", dir, "--verbose");
            Assert.Contains("Starfield.esm: scanned for 4 form(s)", err);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Records_and_positions_with_data_note_records_of_plugins_that_are_not_in_the_folder()
    {
        PlacedPlugin();   // Starfield.esm only; the save's records belong to Made-Up-Full.esm
        byte[] data = new Writer().U8(0x0C).F32(1).F32(2).F32(3).F32(0.5f).Bytes([1, 2, 3, 4, 5, 6, 7, 8, 9]).ToArray();
        var rec = new Writer().U8(0x2A).Ref(0, 1).U32(0x02000000).Vsval(4).Vsval((uint)data.Length)
            .Ref(0, 1).Ref(0, 1).Ref(0, 1).Ref(0, 1).Bytes(data).ToArray();
        string path = ToolRunner.WriteSfs(new FakeSave { FormIds = [0x01000812], Groups = [(0, 1)], Records = [rec] }.Build());
        try
        {
            foreach (var command in new[] { "records", "positions" })
            {
                var (code, _, err) = ToolRunner.Run(output, command, path, "--data", dir);
                Assert.Equal(1, code);
                Assert.Contains("1 record(s) belong to 1 plugin(s) that aren't in", err);
                Assert.Contains("Made-Up-Full.esm (1)", err);
            }
            // Without --data nothing is looked up, so there is nothing to note.
            Assert.Equal(0, ToolRunner.Run(output, "records", path).Code);
        }
        finally { File.Delete(path); }
    }

    // ---- a plugin that is cut off ----

    /// <summary>Patch.esm with two groups, of three and two records of one size, written up to a cut. Returns the words
    /// the warning should have, with the offsets of this file.</summary>
    string CutPlugin(string cut, string type, uint[] ids, byte[] body)
    {
        var records = ids.Select(id => Record(type, id, body)).ToArray();
        Plugin("Patch.esm", 0x1, ["Starfield.esm"]);
        string path = Path.Combine(dir, "Patch.esm");
        int first = (int)new FileInfo(path).Length, record = records[0].Length;
        byte[] one = Group(type, records[..3]), two = Group(type, records[3..]);
        int second = first + one.Length, end = second + two.Length;
        string InHeader(int length, int header) => $"the file is cut off at 0x{length:X}, inside the record or group header at 0x{header:X}";
        string InGroup(int length, int groupEnd) => $"the file is cut off at 0x{length:X}, inside a group that ends at 0x{groupEnd:X}";
        var (size, words) = cut switch
        {
            "inside the first group header" => (first + 10, InHeader(first + 10, first)),
            "after the first group header" => (first + 24, InGroup(first + 24, second)),
            "inside a record header" => (first + 24 + record + 23, InHeader(first + 24 + record + 23, first + 24 + record)),
            "after a record header" or "inside a record" => (first + 24 + record + (cut == "inside a record" ? 26 : 24),
                                                             $"record at 0x{first + 24 + record:X} runs past the end of the file"),
            "between two records" => (first + 24 + record, InGroup(first + 24 + record, second)),
            "inside the second group header" => (second + 1, InHeader(second + 1, second)),
            "between two records of the second group" => (second + 24 + record, InGroup(second + 24 + record, end)),
            "after the plugin header" => (first, ""),
            "between the two groups" => (second, ""),
            "nowhere" => (end, ""),
            _ => throw new ArgumentException(cut),
        };
        File.WriteAllBytes(path, ((byte[])[.. File.ReadAllBytes(path), .. one, .. two])[..size]);
        return words;
    }

    /// <summary>Each cut, and how many of the five records are whole before it.</summary>
    public static TheoryData<string, int> Cuts => new()
    {
        { "inside the first group header", 0 },
        { "after the first group header", 0 },
        { "inside a record header", 1 },
        { "after a record header", 1 },
        { "inside a record", 1 },
        { "between two records", 1 },
        { "inside the second group header", 3 },
        { "between two records of the second group", 4 },
        // The file looks whole at these two: every group in it is complete, and nothing read here says that more
        // should follow. So there is no warning (README, Limits).
        { "after the plugin header", 0 },
        { "between the two groups", 3 },
        { "nowhere", 5 },
    };

    [Theory]
    [MemberData(nameof(Cuts))]
    public void A_cut_off_plugin_is_a_warning_when_a_form_is_missing(string cut, int found)
    {
        uint[] ids = [0x01000900, 0x01000901, 0x01000902, 0x01000903, 0x01000904];
        string words = CutPlugin(cut, "MISC", ids, Sub("EDID", Z("PatchThing")));
        var forms = ids.Select(id => Ref("Patch.esm", id & 0xFFFFFF)).ToList();
        var gd = new GameData(dir);
        Plugin("Starfield.esm", 0x1, []);
        gd.LoadMany(forms);
        Assert.Equal(found, forms.TakeWhile(f => gd.Describe(f) == "(no name)  [PatchThing]").Count());   // the names before the cut stay
        Assert.Equal(words.Length == 0 ? [] : [$"Patch.esm: can't read its records ({words})"], gd.Warnings);

        // With every form before the cut, the read stops at the last one and never meets the cut.
        gd = new GameData(dir);
        gd.LoadMany(forms.Take(found));
        Assert.Empty(gd.Warnings);

        // A form that a whole plugin doesn't have is no sign of a cut.
        if (cut != "nowhere") return;
        gd.LoadMany([Ref("Patch.esm", 0x999)]);
        Assert.Null(gd.Get(Ref("Patch.esm", 0x999)));
        Assert.Empty(gd.Warnings);
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void A_cut_off_plugin_with_overrides_is_a_warning(string cut, int found)
    {
        uint[] ids = [0x901, 0x902, 0x903, 0x904, 0x905];
        string words = CutPlugin(cut, "REFR", ids, Sub("DATA", Floats(10, 0, 0, 0, 0, 0)));
        Plugin("Starfield.esm", 0x1, [], Group("CELL", [.. ids.Select(id => Record("REFR", id, Sub("DATA", Floats(1, 0, 0, 0, 0, 0))))]));
        var forms = ids.Select(id => Ref("Starfield.esm", id)).ToList();
        var gd = new GameData(dir) { LoadOrder = Order("Starfield.esm", "Patch.esm") };
        gd.LoadMany(forms);
        gd.ResolveOverrides(forms);
        Assert.Equal(found, forms.TakeWhile(f => gd.Get(f) is { PlacedFrom: "Patch.esm", Placed.X: 10f }).Count());
        Assert.All(forms.Skip(found), f => Assert.Equal(1f, gd.Get(f)!.Placed!.X));
        Assert.Equal(words.Length == 0 ? [] : [$"Patch.esm: can't read its records for overrides ({words})"], gd.Warnings);
    }

    [Fact]
    public void A_cut_right_after_an_inner_group_is_inside_the_outer_one()
    {
        byte[] inner = Group("CELL", Record("MISC", 0x01000900, Sub("EDID", Z("InnerThing")))), last = Record("MISC", 0x01000901, []);
        Plugin("Patch.esm", 0x1, ["Starfield.esm"], Group("WRLD", inner, last));
        Plugin("Starfield.esm", 0x1, []);
        string path = Path.Combine(dir, "Patch.esm");
        byte[] whole = File.ReadAllBytes(path);
        File.WriteAllBytes(path, whole[..^last.Length]);
        var gd = new GameData(dir);
        gd.LoadMany([Ref("Patch.esm", 0x900), Ref("Patch.esm", 0x901)]);
        Assert.Equal("(no name)  [InnerThing]", gd.Describe(Ref("Patch.esm", 0x900)));
        Assert.Equal([$"Patch.esm: can't read its records (the file is cut off at 0x{whole.Length - last.Length:X}, inside a group that ends at 0x{whole.Length:X})"],
                     gd.Warnings);
    }

    [Fact]
    public void The_commands_name_a_cut_off_plugin_and_end_with_exit_code_1()
    {
        // The save uses 0x812 and 0x814 of Starfield.esm, which is cut off between the two, and lists Made-Up-Full.esm,
        // whose override of 0x812 is followed by a cut.
        byte[] where = Sub("DATA", Floats(1, 0, 0, 0, 0, 0)), first = Record("REFR", 0x812, where), second = Record("REFR", 0x814, where);
        string game = Path.Combine(dir, "Starfield.esm"), mod = Path.Combine(dir, "Made-Up-Full.esm");
        Plugin("Starfield.esm", 0x1, [], Group("CELL", first, second));
        Plugin("Made-Up-Full.esm", 0x0, ["Starfield.esm"], Group("CELL", first, second));
        string path = ToolRunner.WriteSfs(PositionTests.Save().Build());
        try
        {
            Assert.Equal(0, ToolRunner.Run(output, "positions", path, "--data", dir, "--placed").Code);

            File.WriteAllBytes(mod, File.ReadAllBytes(mod)[..^second.Length]);
            var (code, text, err) = ToolRunner.Run(output, "positions", path, "--data", dir, "--placed");
            Assert.Equal(1, code);
            Assert.Contains("(override in Made-Up-Full.esm)", text);
            Assert.Contains("warning: Made-Up-Full.esm: can't read its records for overrides (the file is cut off at 0x", err);

            File.WriteAllBytes(game, File.ReadAllBytes(game)[..^(second.Length - 5)]);
            (code, _, err) = ToolRunner.Run(output, "records", path, "--data", dir);
            Assert.Equal(1, code);
            Assert.Contains("warning: Starfield.esm: can't read its records (the file is cut off at 0x", err);
        }
        finally { File.Delete(path); }
    }

    // ---- a damaged plugin or archive is skipped with a warning or an error that names it ----

    [Fact]
    public void An_XXXX_size_near_2_GB_does_not_stop_the_read()
    {
        Plugin("Huge.esm", 0x1, [], Group("MISC", Record("MISC", 0x00000900,
            [.. Sub("EDID", Z("BeforeHuge")), .. Sub("XXXX", U32(0x7FFFFFF0)), .. new Writer().Ascii("FULL").U16(0).ToArray()])));
        var gd = new GameData(dir);
        gd.Load("Huge.esm", [0x900], warnMissing: false);
        Assert.Equal("BeforeHuge", gd.Get(Ref("Huge.esm", 0x900))!.EditorId);
    }

    [Fact]
    public void A_ba2_entry_with_a_huge_unpacked_size_is_refused_by_name()
    {
        byte[] packed = [1, 2, 3, 4];
        long dataAt = 32 + 36, namesAt = dataAt + packed.Length;
        var w = new Writer().Ascii("BTDX").U32(2).Ascii("GNRL").U32(1).U64((ulong)namesAt).U32(1).U32(0)
            .U32(0).Ascii("stri").U32(0).U32(0).U64((ulong)dataAt).U32((uint)packed.Length).U32(0xF0000000).U32(0xBAADF00D)
            .Bytes(packed).Str("strings/Huge_en.strings");
        string file = Path.Combine(dir, "Huge - Localization.ba2");
        File.WriteAllBytes(file, w.ToArray());
        var e = Assert.Throws<InvalidDataException>(() => Ba2.ReadFile(file, "strings/Huge_en.strings"));
        Assert.Contains("Huge - Localization.ba2", e.Message);
        Assert.Contains("unpacked", e.Message);

        // Through GameData the archive is skipped with a warning that names the plugin, and the run goes on.
        Plugin("Huge.esm", 0x81, [], Group("MISC", Record("MISC", 0x00000900, [.. Sub("EDID", Z("HugeThing")), .. Sub("FULL", U32(7))])));
        var gd = new GameData(dir);
        Assert.Equal("(no name)  [HugeThing]", gd.Describe(Ref("Huge.esm", 0x900)));
        Assert.Contains(gd.Warnings, x => x.StartsWith("Huge.esm: no Huge_en.strings"));
    }

    // ---- case twins (Linux): one rule for files and the Strings folder ----

    [Fact]
    public void Of_case_twins_the_exact_spelling_wins_else_the_first_sorted_and_the_warning_names_the_one_read()
    {
        string a = Path.Combine(dir, "Data", "SFSE"), b = Path.Combine(dir, "Data", "sfse");
        Assert.Equal(a, GameData.PickCaseTwin([b, a], a, out var w));
        Assert.Contains("SFSE and sfse differ only in letter case; reading SFSE", w);
        Assert.Equal(b, GameData.PickCaseTwin([b, a], b, out w));
        Assert.Contains("reading sfse", w);
        Assert.Equal(a, GameData.PickCaseTwin([b, a], Path.Combine(dir, "Data", "Sfse"), out w));   // neither exact: sorted first
        Assert.Contains("reading SFSE", w);
        Assert.Equal(a, GameData.PickCaseTwin([a], a, out w));
        Assert.Null(w);
    }

    [Fact]
    public void On_a_case_sensitive_file_system_a_looked_up_twin_warns_and_an_unrelated_pair_does_not()
    {
        Directory.CreateDirectory(Path.Combine(dir, "Strings"));
        Directory.CreateDirectory(Path.Combine(dir, "strings"));
        if (Directory.GetDirectories(dir).Length < 2) return;   // Windows and macOS: one folder, nothing to test
        Plugin("Twin.esm", 0x81, [], Group("MISC", Record("MISC", 0x00000900, [.. Sub("EDID", Z("TwinThing")), .. Sub("FULL", U32(0x42))])));
        File.WriteAllBytes(Path.Combine(dir, "Strings", "Twin_en.strings"), Strings((0x42, "Exact Spelling")));
        File.WriteAllBytes(Path.Combine(dir, "strings", "Twin_en.strings"), Strings((0x42, "Other Spelling")));
        File.WriteAllBytes(Path.Combine(dir, "Unrelated.txt"), []);
        File.WriteAllBytes(Path.Combine(dir, "unrelated.txt"), []);
        var gd = new GameData(dir);
        Assert.Equal("Exact Spelling  [TwinThing]", gd.Describe(Ref("Twin.esm", 0x900)));
        Assert.Contains(gd.Warnings, x => x.Contains("differ only in letter case; reading Strings"));
        Assert.DoesNotContain(gd.Warnings, x => x.Contains("nrelated"));
    }

    [Fact]
    public void With_redact_a_missing_data_folder_is_named_as_the_data_folder()
    {
        string path = RecordAndQuestSave();
        string nope = Path.Combine(dir, "NoSuchDataFolder");
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "records", path, "--data", nope, "--redact");
            Assert.Equal(3, code);
            Assert.Contains($"error: {nope}: the --data folder doesn't exist", err);
            Assert.DoesNotContain("(save)", err);

            // A missing save is still hidden.
            (code, _, err) = ToolRunner.Run(output, "records", path + ".gone.sfs", "--redact");
            Assert.Equal(3, code);
            Assert.Contains("error: (save): ", err);
            Assert.DoesNotContain(Path.GetFileName(path), err);
        }
        finally { File.Delete(path); }
    }
}
