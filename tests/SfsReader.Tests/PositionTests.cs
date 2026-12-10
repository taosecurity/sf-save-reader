using System.Text.Json;

namespace SfsReader.Tests;

/// <summary>Made-up position blocks (FORMAT.md, "Reference positions"). Every form number, cell and coordinate is
/// invented.</summary>
public class PositionTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static FormRef Ref(uint id) => new() { RefId = 0x400000 | id, FormId = id, Plugin = "Starfield.esm", LocalId = id };
    static readonly FormRef Self = Ref(0x812), Cell = Ref(0x800), Other = Ref(0x900);

    /// <summary>A position block: flags, x, y, z, the angles the flags name, then 9 made-up bytes that follow it in
    /// real records and that the reader doesn't decode.</summary>
    static byte[] Block(byte flags, float x, float y, float z, params float[] angles)
    {
        var w = new Writer().U8(flags).F32(x).F32(y).F32(z);
        foreach (var a in angles) w.F32(a);
        return w.Bytes([1, 2, 3, 4, 5, 6, 7, 8, 9]).ToArray();
    }

    static ChangeRecord Rec(byte[] data, byte type = 0, uint changeFlags = Positions.ChangeFlag, bool hasChangeFlags = true,
                            params FormRef[] refs) => new()
    {
        Index = 3, FormType = type, Form = Self, ChangeFlags = changeFlags, HasChangeFlags = hasChangeFlags,
        References = refs.Length > 0 ? refs : [Cell, Cell, Self, Other], DataOffset = 0, DataSize = data.Length,
    };

    [Theory]
    [InlineData((byte)0x08, null, null, null)]
    [InlineData((byte)0x10, null, null, null)]
    [InlineData((byte)0x09, 0.5f, null, null)]
    [InlineData((byte)0x0A, null, 0.5f, null)]
    [InlineData((byte)0x0C, null, null, 0.5f)]
    [InlineData((byte)0x05, 0.5f, null, 1.5f)]
    [InlineData((byte)0x0F, 0.5f, 1.0f, 1.5f)]
    [InlineData((byte)0x04, null, null, 0.5f)]
    public void Flag_bits_0_1_2_say_which_angles_follow_x_y_z(byte flags, float? ax, float? ay, float? az)
    {
        var angles = new[] { ax, ay, az }.Where(a => a != null).Select(a => a!.Value).ToArray();
        var d = Block(flags, 1.25f, -2.5f, 300f, angles);
        var p = Positions.Decode(d, Rec(d));
        Assert.Equal((1.25f, -2.5f, 300f), (p.X, p.Y, p.Z));
        Assert.Equal(ax, p.AngleX);
        Assert.Equal(ay, p.AngleY);
        Assert.Equal(az, p.AngleZ);
        Assert.Equal(13 + 4 * angles.Length, p.BytesUsed);
        Assert.Equal(flags, p.Flags);
        Assert.Equal(Cell, p.Cell);
    }

    [Fact]
    public void Unknown_flag_bits_are_refused()
    {
        var d = Block(0x28, 1, 2, 3);
        var e = Assert.Throws<InvalidDataException>(() => Positions.Decode(d, Rec(d)));
        Assert.Contains("bit 5, 6 or 7", e.Message);
    }

    [Fact]
    public void A_block_longer_than_the_data_is_refused()
    {
        var d = new Writer().U8(0x0F).F32(1).F32(2).F32(3).F32(0.1f).F32(0.2f).ToArray(); // the z angle is missing
        var e = Assert.Throws<InvalidDataException>(() => Positions.Decode(d, Rec(d)));
        Assert.Contains("need 25 bytes", e.Message);
        var tiny = new byte[] { 0x08, 0, 0 };
        Assert.Throws<InvalidDataException>(() => Positions.Decode(tiny, Rec(tiny)));
    }

    [Fact]
    public void Fewer_than_three_references_is_refused()
    {
        var d = Block(0x08, 1, 2, 3);
        var e = Assert.Throws<InvalidDataException>(() => Positions.Decode(d, Rec(d, refs: [Cell, Self])));
        Assert.Contains("2 reference(s)", e.Message);
    }

    [Fact]
    public void Only_placed_references_and_actors_with_the_flag_stored_apply()
    {
        var d = Block(0x08, 1, 2, 3);
        Assert.True(Positions.Applies(Rec(d, type: 0)));
        Assert.True(Positions.Applies(Rec(d, type: 1, changeFlags: 0x02000001)));
        Assert.False(Positions.Applies(Rec(d, type: 8)));                         // a quest
        Assert.False(Positions.Applies(Rec(d, changeFlags: 0x00000001)));        // no position change
        Assert.False(Positions.Applies(Rec(d, changeFlags: 0x80008000, hasChangeFlags: false)));
        Assert.Throws<InvalidDataException>(() => Positions.Decode(d, Rec(d, type: 8)));
    }

    [Fact]
    public void Distance_is_the_straight_line_between_saved_and_placed()
    {
        var d = Block(0x08, 3, 4, 12);
        var p = Positions.Decode(d, Rec(d));
        Assert.Equal(13.0, Positions.Distance(p, new Placement(0, 0, 0, 0, 0, 0)), 5);
        Assert.Equal(180.0, Positions.Degrees(MathF.PI), 4);
    }

    // ---- a made-up save, read the way the positions command reads it ----

    /// <summary>A change record with change flags, a reference count and a data size (flags byte 0x2A).</summary>
    static byte[] SaveRecord(uint self, uint cell, uint changeFlags, byte[] data)
    {
        var w = new Writer().U8(0x2A).Ref(1, self).U32(changeFlags).Vsval(4).Vsval((uint)data.Length);
        w.Ref(1, cell).Ref(1, cell).Ref(1, self).Ref(1, 0x900);
        return w.Bytes(data).ToArray();
    }

    internal static FakeSave Save() => new()
    {
        Groups = [(0, 2), (1, 1)],
        Records =
        [
            SaveRecord(0x812, 0x800, 0x02000000, Block(0x0C, 1.5f, -2.25f, 10f, MathF.PI / 2)),
            SaveRecord(0x813, 0x800, 0x00000001, new Writer().U32(0).U16(0).ToArray()),   // no position block
            SaveRecord(0x814, 0x801, 0x02000001, Block(0x0F, 7f, 8f, 9f, 0f, 0f, MathF.PI)),
        ],
    };

    [Fact]
    public void A_made_up_save_gives_each_position_record()
    {
        var d = Save().Build();
        var g = SaveGame.Parse(d);
        var body = SaveBody.Parse(d, g);
        Assert.Empty(body.Warnings);
        var recs = body.Records.Where(Positions.Applies).ToList();
        Assert.Equal(2, recs.Count);
        var a = Positions.Decode(d, recs[0]);
        Assert.Equal("Starfield.esm:812", recs[0].Form.ToString().Split(' ')[^1]);
        Assert.Equal((1.5f, -2.25f, 10f, MathF.PI / 2), (a.X, a.Y, a.Z, a.AngleZ!.Value));
        Assert.Equal(0x800u, a.Cell.LocalId);
        var b = Positions.Decode(d, recs[1]);
        Assert.Equal(1, recs[1].FormType);
        Assert.Equal((7f, 8f, 9f, MathF.PI), (b.X, b.Y, b.Z, b.AngleZ!.Value));
        Assert.Equal(0x801u, b.Cell.LocalId);
    }

    [Fact]
    public void The_positions_command_prints_text_and_json()
    {
        string path = ToolRunner.WriteSfs(Save().Build());
        try
        {
            var (code, text, err) = ToolRunner.Run(output, "positions", path);
            Assert.Equal(0, code);
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, lines.Length);
            Assert.Contains("x       1.50  y      -2.25  z      10.00  angles x - y - z 90.0  cell", lines[0]);
            Assert.Contains("Starfield.esm:800", lines[0]);
            Assert.Contains("angles x 0.0 y 0.0 z 180.0", lines[1]);
            Assert.Contains("2 position records: 2 decoded, 0 not decoded, 2 shown", err);

            (code, text, err) = ToolRunner.Run(output, "positions", path, "--json", "--limit", "1");
            Assert.Equal(0, code);
            var rows = JsonDocument.Parse(text).RootElement.GetProperty("positions");
            Assert.Equal(1, rows.GetArrayLength());
            var row = rows[0];
            Assert.Equal(-2.25, row.GetProperty("y").GetDouble());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("angles").GetProperty("x").ValueKind);
            Assert.Equal(90.0, row.GetProperty("angles").GetProperty("z").GetDouble());
            Assert.Equal("0x0C", row.GetProperty("positionFlags").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("placed").ValueKind);
            Assert.Contains("2 decoded, 0 not decoded, 1 shown", err);   // --limit shows fewer but counts every record

            (code, _, err) = ToolRunner.Run(output, "positions", path, "--placed");
            Assert.Equal(2, code);
            Assert.Contains("--placed needs --data", err);
        }
        finally { File.Delete(path); }
    }
}
