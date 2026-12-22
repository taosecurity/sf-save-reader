namespace SfsReader;

/// <summary>One global data entry (FORMAT.md, "Global data entries"): its type, where it starts and how many bytes it
/// takes, type word included. <see cref="PointsTo"/> is the file position held by types 0 and 2.</summary>
public sealed record GlobalDataEntry(uint Type, long Offset, long Size, uint StringRefs, uint? PointsTo);

/// <summary>The save string table (FORMAT.md, "The string table").</summary>
public sealed record StringTableInfo(long Offset, long Size, int Count);

/// <summary>The procedural instance table (FORMAT.md, "The procedural instance table"). <see cref="HighestFormId"/>
/// is the highest FormID its runs cover (null when it has none).</summary>
public sealed record ProceduralTableInfo(long Offset, long Size, uint HeaderFirst, uint HeaderSecond, uint References,
                                         uint Runs, long FormIdsInRuns, uint? HighestFormId)
{
    /// <summary>How many references have a key of each kind (<see cref="SaveTables.KeyKind"/>).</summary>
    public IReadOnlyDictionary<string, long> KeyKinds { get; init; } = new Dictionary<string, long>();
}

/// <summary>
/// The global data tables and everything after the form-ID array, walked by entry and part without decoding what the
/// entries hold. Written from FORMAT.md; it covers save version 153.
/// </summary>
public sealed class SaveTables
{
    /// <summary>The created-FormID range the game hands out (FORMAT.md, "The procedural instance table").</summary>
    public const uint CreatedFirst = 0xFF000800, CreatedLast = 0xFF3FFFFF;

    /// <summary>Global data 1, 2 and 3, each in file order.</summary>
    public IReadOnlyList<IReadOnlyList<GlobalDataEntry>> GlobalData { get; private init; } = [];
    /// <summary>The section at slot [1]: from slot [1] to slot [11].</summary>
    public long SlotOneOffset { get; private init; }
    public long SlotOneSize { get; private init; }
    public long TypeDirectoryOffset { get; private init; }
    public long TypeDirectorySize { get; private init; }
    public StringTableInfo StringTable { get; private init; } = new(0, 0, 0);
    public ProceduralTableInfo ProceduralTable { get; private init; } = new(0, 0, 0, 0, 0, 0, 0, null);

    /// <summary>Types whose entry has a string-index list before its length (FORMAT.md).</summary>
    static readonly HashSet<uint> StringListTypes = [1, 3, 101, 102, 1000];

    /// <summary>Walks the three global data tables and the tail. Returns null for a save version other than 153.
    /// Throws <see cref="InvalidDataException"/> when a part doesn't end exactly where the next one starts.</summary>
    public static SaveTables? Read(byte[] d, SaveGame g)
    {
        if (!SaveBody.SupportedSaveVersions.Contains(g.SaveVersion)) return null;
        if (g.LocationTable.Length < 12) throw new InvalidDataException("the location table wasn't read");
        var t = g.LocationTable;
        var tables = new List<IReadOnlyList<GlobalDataEntry>>();
        foreach (var (name, count) in new[] { ("global data 1", t[6]), ("global data 2", t[7]), ("global data 3", t[8]) })
        {
            var s = g.Sections.Single(x => x.Name == name);
            tables.Add(Walk(d, s.Offset, s.Offset + s.Size, count, name));
        }

        // The tail: the slot [1] section, the type directory, the string table and the procedural instance table, in
        // that order to the end of the data. "table 3" is the section from slot [1] to the end.
        var tail = g.Sections.Single(x => x.Name == "table 3");
        if (tail.Offset != t[1] || tail.Offset + tail.Size != d.LongLength)
            throw new InvalidDataException($"the section at slot [1] (0x{t[1]:X}) isn't the last one in the save");
        if (t[11] < t[1] || t[11] > d.LongLength)
            throw new InvalidDataException($"the type directory (slot [11] = 0x{t[11]:X}) doesn't follow slot [1] (0x{t[1]:X})");
        long typeDirEnd = TypeDirectoryEnd(d, t[11]);

        var all = tables.SelectMany(x => x).ToList();
        uint strAt = PointerOf(all, 0, "string table"), procAt = PointerOf(all, 2, "procedural instance table");
        if (strAt != typeDirEnd)
            throw new InvalidDataException($"the string table is said to start at 0x{strAt:X}, but the type directory ends at 0x{typeDirEnd:X}");
        var str = ReadStrings(d, strAt);
        if (procAt != str.Offset + str.Size)
            throw new InvalidDataException($"the procedural instance table is said to start at 0x{procAt:X}, but the string table ends at 0x{str.Offset + str.Size:X}");
        var proc = ReadProcedural(d, procAt);
        if (proc.Offset + proc.Size != d.LongLength)
            throw new InvalidDataException($"the procedural instance table ends at 0x{proc.Offset + proc.Size:X}, but the save data ends at 0x{d.LongLength:X}");

        return new SaveTables
        {
            GlobalData = tables, SlotOneOffset = t[1], SlotOneSize = t[11] - t[1],
            TypeDirectoryOffset = t[11], TypeDirectorySize = typeDirEnd - t[11], StringTable = str, ProceduralTable = proc,
        };
    }

    /// <summary>Walks <paramref name="count"/> entries from <paramref name="start"/>; they must end exactly at <paramref name="end"/>.</summary>
    public static IReadOnlyList<GlobalDataEntry> Walk(byte[] d, long start, long end, uint count, string name)
    {
        var cur = new SaveBody.Cursor(d, start, end);
        var list = new List<GlobalDataEntry>();
        for (uint i = 0; i < count; i++)
        {
            long at = cur.Pos;
            try
            {
                uint type = cur.U32();
                uint refs = 0;
                uint? points = null;
                if (type is 0 or 2) points = cur.U32();               // a file position, filled in at the end of the save
                else if (type != 1009)                                // 1009 is the type word alone
                {
                    if (StringListTypes.Contains(type))
                    {
                        refs = cur.Vsval();
                        cur.Skip(2L * refs, "string index list");
                    }
                    uint len = cur.U32();
                    cur.Skip(len, "entry data");
                }
                list.Add(new GlobalDataEntry(type, at, cur.Pos - at, refs, points));
            }
            catch (InvalidDataException e)
            {
                throw new InvalidDataException($"{name} entry #{i} at 0x{at:X}: {e.Message}", e);
            }
        }
        if (cur.Pos != end)
            throw new InvalidDataException($"{name}: {count} entries end at 0x{cur.Pos:X}, but the section ends at 0x{end:X}");
        return list;
    }

    static uint PointerOf(List<GlobalDataEntry> all, uint type, string what) =>
        all.FirstOrDefault(e => e.Type == type)?.PointsTo
        ?? throw new InvalidDataException($"global data has no type {type} entry (where the {what} starts)");

    /// <summary>The type directory (FORMAT.md): a VSVAL group count, then a u8 type and a VSVAL run per group.</summary>
    static long TypeDirectoryEnd(byte[] d, long start)
    {
        var cur = new SaveBody.Cursor(d, start, d.LongLength);
        uint groups = cur.Vsval();
        for (uint i = 0; i < groups; i++) { cur.U8(); cur.Vsval(); }
        return cur.Pos;
    }

    /// <summary>u16 count, then for each string a u16 length and the bytes.</summary>
    public static StringTableInfo ReadStrings(byte[] d, long start)
    {
        var cur = new SaveBody.Cursor(d, start, d.LongLength);
        int n = cur.U16();
        for (int i = 0; i < n; i++) cur.Skip(cur.U16(), "string");
        return new StringTableInfo(start, cur.Pos - start, n);
    }

    /// <summary>Two u32, a u32 reference count, then (if it isn't 0) four blocks of a u32 length and the bytes. The
    /// fourth block holds the FormIDs as runs: a u32 run count, then (first FormID, length) pairs.</summary>
    public static ProceduralTableInfo ReadProcedural(byte[] d, long start)
    {
        var cur = new SaveBody.Cursor(d, start, d.LongLength);
        uint first = cur.U32(), second = cur.U32(), n = cur.U32();
        uint runs = 0;
        long covered = 0;
        uint? highest = null;
        var kinds = new Dictionary<string, long>();
        if (n != 0)
        {
            // Block 1 holds the word of each key that says what kind of key it is.
            uint len1 = cur.U32(), words = cur.U32();
            if (words != n || len1 != 4 + 4L * n)
                throw new InvalidDataException($"procedural instance block 1 is {len1} bytes with {words} words, which doesn't fit {n} references");
            cur.Need(4L * n, "procedural instance block 1");
            for (uint i = 0; i < n; i++)
            {
                string kind = KeyKind(cur.U32());
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            }
            for (int b = 2; b <= 3; b++) cur.Skip(cur.U32(), $"procedural instance block {b}");
            uint len = cur.U32();
            long blockEnd = cur.Pos + len;
            cur.Need(len, "procedural instance block 4");
            runs = cur.U32();
            if (4L + 8L * runs != len)
                throw new InvalidDataException($"procedural instance block 4 is {len} bytes, which doesn't fit {runs} runs");
            for (uint i = 0; i < runs; i++)
            {
                uint id = cur.U32(), count = cur.U32();
                if (count == 0) continue;
                covered += count;
                ulong last = (ulong)id + count - 1;
                if (last > uint.MaxValue)
                    throw new InvalidDataException($"procedural instance run {i} (FormID {id:X8}, {count} IDs) runs past FFFFFFFF");
                if (highest is null || last > highest) highest = (uint)last;
            }
            if (cur.Pos != blockEnd) throw new InvalidDataException("procedural instance block 4 didn't read to its end");
            // One FormID per reference: the runs cover exactly the reference count in every save we've read.
            if (covered != n)
                throw new InvalidDataException($"the procedural instance runs cover {covered} FormIDs, but the table has {n} references");
        }
        return new ProceduralTableInfo(start, cur.Pos - start, first, second, n, runs, covered, highest) { KeyKinds = kinds };
    }

    /// <summary>The kind of a procedural key, from its first word (FORMAT.md, "The procedural instance table"): "parent"
    /// (0), "generated" (top four bits 0xA), the tag itself (four lower-case letters), or "other".</summary>
    public static string KeyKind(uint word)
    {
        if (word == 0) return "parent";
        if (word >> 28 == 0xA) return "generated";
        Span<char> tag = [(char)(word & 0xFF), (char)(word >> 8 & 0xFF), (char)(word >> 16 & 0xFF), (char)(word >> 24)];
        foreach (char c in tag)
            if (c is < 'a' or > 'z') return "other";
        return new string(tag);
    }

    /// <summary>The share (percent) of the created-FormID range used up to <paramref name="formId"/>; null outside it.</summary>
    public static double? RangeShare(uint? formId) =>
        formId is uint f && f >= CreatedFirst && f <= CreatedLast
            ? Math.Round(100.0 * (f - CreatedFirst + 1) / ((double)CreatedLast - CreatedFirst + 1), 2)
            : null;
}
