using System.Text;

namespace SfsReader;

/// <summary>Reads the start of the save's script (Papyrus) data, up to the list of script objects. Written from
/// FORMAT.md, "The script (Papyrus) data"; it covers save version 153.</summary>
public static class PapyrusData
{
    /// <summary>The global data entry type that holds the script data (in global data 3).</summary>
    public const uint EntryType = 1001;
    /// <summary>The script data version this reader knows.</summary>
    public const ushort KnownVersion = 10;

    /// <summary>How many script objects the save holds of each script type (names compared without regard to case).</summary>
    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">There is no script data, or it doesn't read as FORMAT.md says.</exception>
    public static IReadOnlyDictionary<string, int> CountObjects(byte[] d, SaveTables tables)
    {
        var entry = tables.GlobalData.SelectMany(t => t).FirstOrDefault(e => e.Type == EntryType)
            ?? throw new InvalidDataException($"the save has no script data (global data type {EntryType})");
        // The entry is its type (u32), its length (u32) and the data.
        var cur = new SaveBody.Cursor(d, entry.Offset + 8, entry.Offset + entry.Size);
        ushort version = cur.U16();
        if (version != KnownVersion)
            throw new InvalidDataException($"the script data is version {version}; this reader knows version {KnownVersion}");

        uint count = cur.U32();
        cur.Need(2L * count, "script string table");
        var strings = new string[count];
        for (uint i = 0; i < count; i++)
        {
            ushort len = cur.U16();
            long at = cur.Pos;
            cur.Skip(len, "script string");
            strings[i] = Encoding.UTF8.GetString(d, (int)at, len);
        }

        uint scripts = cur.U32(), structs = cur.U32();
        for (uint i = 0; i < scripts; i++)
        {
            cur.Skip(8, "script type");                          // name, parent
            cur.Skip(8L * cur.U32(), "script type variables");   // (name, type) pairs
            cur.Skip(4L * cur.U32(), "script type guards");      // names
        }
        for (uint i = 0; i < structs; i++)
        {
            cur.Skip(4, "struct type");
            cur.Skip(8L * cur.U32(), "struct type members");
        }

        uint objects = cur.U32();
        cur.Need(20L * objects, "script object table");
        var byType = new int[count];
        for (uint i = 0; i < objects; i++)
        {
            cur.Skip(8, "script object ID");
            uint type = cur.U32();
            if (type >= count)
                throw new InvalidDataException($"script object #{i} names string {type}, but the script data has {count} strings");
            byType[type]++;
            ushort kind = cur.U16();
            cur.Skip(kind == 3 ? 7 : 6, "script object handle"); // u16, 3-byte form reference, u8; kind 3 has one byte more
        }

        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < byType.Length; i++)
            if (byType[i] > 0) result[strings[i]] = result.GetValueOrDefault(strings[i]) + byType[i];
        return result;
    }
}
