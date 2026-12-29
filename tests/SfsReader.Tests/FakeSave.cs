using System.Text;

namespace SfsReader.Tests;

/// <summary>Builds a made-up decompressed save (the layout of FORMAT.md, save version 153) for the fragment tests.
/// Nothing here comes from a real save: every name, number and record is invented.</summary>
sealed class FakeSave
{
    public byte SaveVersion = 153;
    public string Player = "Test Pilot";
    public string Location = "Nowhere";
    public List<string> Full = ["Starfield.esm", "Made-Up-Full.esm"];
    public List<string> Light = ["MadeUpLight0.esm", "MadeUpLight1.esm"];
    public List<string> Medium = ["MadeUpMedium0.esm"];
    public List<uint> FormIds = [];
    public List<(byte Type, uint Count)> Groups = [];
    public List<byte[]> Records = [];
    /// <summary>Added to the true slot [5] value, to test the end check.</summary>
    public int Slot5Shift;
    /// <summary>The header's experience float (a damaged save can hold NaN or infinity here).</summary>
    public float Experience = 10;
    /// <summary>Write the global data entries and the tail (string table and procedural instance table) as the game
    /// does. False gives the older made-up layout: empty global data and 16 bytes after the type directory.</summary>
    public bool Tables = true;

    /// <summary>The procedural instance table's FormID runs (first FormID, length) when <see cref="Tables"/> is set.</summary>
    public List<(uint First, uint Count)> ProceduralRuns = [(0xFF000800, 2), (0xFF000A00, 1)];

    /// <summary>The first word of each reference's key, instead of the numbers 0, 1, 2 and so on.</summary>
    public uint[]? KeyWords;

    /// <summary>The script data (global data type 1001) to write instead of the empty one in <see cref="Entries"/>.</summary>
    public byte[]? ScriptData;

    /// <summary>The data of global data types 4 (the ships' part lists) and 6 (their cells); null = no such entry.</summary>
    public byte[]? ShipLists, ShipCells;

    /// <summary>What follows the ship cells in type 6: the lists up to the game's list of the player's ships
    /// (<see cref="CustomShipTests.Fleet"/>). Null leaves <see cref="ShipCells"/> as it is.</summary>
    public byte[]? Fleet;

    /// <summary>The made-up global data entries: (table 1, 2 or 3, the entry's bytes). Types 0 and 2 get their
    /// file positions filled in when the tail is written.</summary>
    static readonly (int Table, byte[] Bytes)[] Entries =
    [
        (1, new Writer().U32(0).U32(0).ToArray()),                                                   // where the string table starts
        (1, new Writer().U32(1).Vsval(2).U16(0).U16(1).U32(3).Bytes([1, 2, 3]).ToArray()),            // string list, then length
        (1, new Writer().U32(2).U32(0).ToArray()),                                                   // where the procedural table starts
        (1, new Writer().U32(5).U32(10).Bytes(new byte[10]).ToArray()),                              // length and data
        (2, new Writer().U32(100).U32(2).Bytes([7, 7]).ToArray()),
        (2, new Writer().U32(101).Vsval(0).U32(0).ToArray()),                                        // an empty string list
        (3, new Writer().U32(1000).Vsval(1).U16(1).U32(4).Bytes([9, 9, 9, 9]).ToArray()),
        (3, new Writer().U32(1001).U32(50).U16(10).Bytes(new byte[48]).ToArray()),                   // script data: version 10, no scripts
        (3, new Writer().U32(1009).ToArray()),                                                       // the type word alone
    ];

    /// <summary>The made-up global data entry bytes of one table, for the tests' expected sizes.</summary>
    public static IEnumerable<(uint Type, int Bytes)> EntriesOf(int table) =>
        Entries.Where(e => e.Table == table).Select(e => (BitConverter.ToUInt32(e.Bytes, 0), e.Bytes.Length));

    public byte[] Build()
    {
        var w = new Writer();
        w.Ascii("SFS_SAVEGAME");
        var header = new Writer();
        header.U32(27); header.U8(SaveVersion); header.U32(7); header.Str(Player); header.U32(3);
        header.Str(Location); header.Str("0d.1h.2m.0 days.1 hours.2 minutes"); header.Str("Human"); header.U16(1);
        header.F32(Experience); header.F32(100); header.U64(0x01DB000000000000);
        w.U32((uint)header.Length); w.Bytes(header.ToArray());
        w.U8(SaveVersion); w.Str("9.9.9.0"); w.Str("9.9.9.0");

        var plugins = new Writer();
        plugins.U8((byte)Full.Count); foreach (var p in Full) Entry(plugins, p);
        plugins.U16((ushort)Light.Count); foreach (var p in Light) Entry(plugins, p);
        plugins.U32((uint)Medium.Count); foreach (var p in Medium) Entry(plugins, p);
        plugins.U16(1);
        w.U16((ushort)plugins.Length); w.U16(0); w.Bytes(plugins.ToArray());

        long table = w.Length;
        for (int i = 0; i < 25; i++) w.U32(0);
        var slots = new uint[25];
        long stringSlot = 0, procSlot = 0;
        void Table(int n)
        {
            if (!Tables) return;
            foreach (var (t, made) in Entries.Where(e => e.Table == n))
            {
                uint type = BitConverter.ToUInt32(made, 0);
                var bytes = type == 1001 && ScriptData is { } s ? new Writer().U32(1001).U32((uint)s.Length).Bytes(s).ToArray() : made;
                if (type == 0) stringSlot = w.Length + 4;
                if (type == 2) procSlot = w.Length + 4;
                w.Bytes(bytes);
                slots[5 + n]++;                       // slots [6], [7], [8]: entries in global data 1, 2, 3
            }
            foreach (var (type, data) in new[] { (4u, ShipLists), (6u, Fleet == null ? ShipCells : [.. (ShipCells ?? CustomShipTests.Cells(0))[..^4], .. Fleet]) })
            {
                if (n != 1 || data == null) continue;
                w.U32(type).U32((uint)data.Length).Bytes(data);
                slots[6]++;
            }
        }
        slots[2] = (uint)w.Length; // global data 1
        Table(1);
        slots[3] = (uint)w.Length; // global data 2
        Table(2);
        slots[4] = (uint)w.Length;
        foreach (var r in Records) w.Bytes(r);
        slots[5] = (uint)(w.Length + Slot5Shift);
        Table(3);
        slots[0] = (uint)w.Length;
        w.U32((uint)FormIds.Count); foreach (var id in FormIds) w.U32(id);
        slots[1] = (uint)w.Length;
        w.U32(0); w.U32(0);
        slots[11] = (uint)w.Length;
        w.Vsval((uint)Groups.Count);
        foreach (var (type, count) in Groups) { w.U8(type); w.Vsval(count); }
        slots[9] = (uint)Records.Count;
        long stringAt = 0, procAt = 0;
        if (Tables)
        {
            stringAt = w.Length;                      // the string table: u16 count, then u16 length and bytes
            w.U16(2).Str("ab").Str("cde");
            procAt = w.Length;                        // the procedural instance table
            uint n = (uint)ProceduralRuns.Sum(x => x.Count);
            w.U32(0xFF000800).U32(0xFF000900).U32(n);
            for (int b = 0; b < 3; b++)
            {
                w.U32(4 + 4 * n).U32(n);
                for (int i = 0; i < n; i++) w.U32(b == 0 && KeyWords is { } k ? k[i] : (uint)(b * 100 + i));
            }
            w.U32((uint)(4 + 8 * ProceduralRuns.Count)).U32((uint)ProceduralRuns.Count);
            foreach (var (first, count) in ProceduralRuns) w.U32(first).U32(count);
        }
        else w.Bytes(new byte[16]); // trailing data the reader doesn't describe

        var d = w.ToArray();
        for (int i = 0; i < 25; i++) BitConverter.GetBytes(slots[i]).CopyTo(d, table + 4 * i);
        if (Tables)
        {
            BitConverter.GetBytes((uint)stringAt).CopyTo(d, stringSlot);
            BitConverter.GetBytes((uint)procAt).CopyTo(d, procSlot);
        }
        return d;
    }

    static void Entry(Writer w, string name) { w.Str(name); w.U8(0); }

    public (SaveGame, SaveBody) Parse()
    {
        var d = Build();
        var g = SaveGame.Parse(d);
        return (g, SaveBody.Parse(d, g));
    }
}

/// <summary>Little-endian byte writer for the made-up fragments.</summary>
sealed class Writer
{
    readonly MemoryStream ms = new();
    public long Length => ms.Length;
    public byte[] ToArray() => ms.ToArray();
    public Writer U8(byte v) { ms.WriteByte(v); return this; }
    public Writer U16(ushort v) { ms.Write(BitConverter.GetBytes(v)); return this; }
    public Writer U32(uint v) { ms.Write(BitConverter.GetBytes(v)); return this; }
    public Writer U64(ulong v) { ms.Write(BitConverter.GetBytes(v)); return this; }
    public Writer F32(float v) { ms.Write(BitConverter.GetBytes(v)); return this; }
    public Writer Bytes(byte[] b) { ms.Write(b); return this; }
    public Writer Ascii(string s) { ms.Write(Encoding.ASCII.GetBytes(s)); return this; }
    public Writer Str(string s) { var b = Encoding.UTF8.GetBytes(s); U16((ushort)b.Length); ms.Write(b); return this; }
    /// <summary>A refid, big-endian, 3 bytes.</summary>
    public Writer Ref(uint kind, uint payload)
    {
        uint v = kind << 22 | payload;
        ms.WriteByte((byte)(v >> 16)); ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)v);
        return this;
    }
    /// <summary>A form in the ships' lists: the same refid value as a u32, little-endian.</summary>
    public Writer Id(uint kind, uint payload) => U32(kind << 22 | payload);
    /// <summary>A u32 byte count and the text.</summary>
    public Writer Str32(string s) { var b = Encoding.UTF8.GetBytes(s); return U32((uint)b.Length).Bytes(b); }
    /// <summary>A VSVAL in the smallest size the writer uses.</summary>
    public Writer Vsval(uint v)
    {
        if (v < 0x40) return U8((byte)(v << 2));
        if (v < 0x4000) return U16((ushort)(v << 2 | 1));
        return U32(v << 2 | 2);
    }
}
