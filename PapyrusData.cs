using System.Text;

namespace SfsReader;

/// <summary>One part of the script data: how many things it holds (null for the undecoded rest) and its bytes.</summary>
public sealed record PapyrusPart(string Name, long? Count, long Bytes, string Meaning);

/// <summary>One script type: its objects, and the bytes of those objects, their variables, and the structs and arrays
/// their variables hold.</summary>
public sealed record PapyrusScript(string Script, long Objects, long Bytes);

/// <summary>The script data by part, in file order; the parts add up to the whole entry. When a part doesn't read,
/// <see cref="Stopped"/> says why, that part and all after it are in the last part, and <see cref="Scripts"/> is null.</summary>
/// <param name="Scripts">The script types by bytes, the biggest first.</param>
/// <param name="UnheldBytes">The structs and arrays that no script object's variables lead to.</param>
public sealed record PapyrusReport(long Offset, long Bytes, IReadOnlyList<PapyrusPart> Parts,
                                   IReadOnlyList<PapyrusScript>? Scripts, long? UnheldBytes, string? Stopped);

/// <summary>Reads the save's script (Papyrus) data. Written from FORMAT.md, "The script (Papyrus) data"; it covers
/// save version 153.</summary>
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
        var walk = new Walker(d, Entry(tables));
        walk.Header();
        walk.Strings();
        walk.Types();
        walk.Objects();
        return walk.ObjectsByScript();
    }

    /// <summary>The script data by part and by script type.</summary>
    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">There is no script data.</exception>
    public static PapyrusReport Read(byte[] d, SaveTables tables)
    {
        var entry = Entry(tables);
        var walk = new Walker(d, entry);
        var parts = new List<PapyrusPart>();
        string? stopped = null;
        foreach (var (name, meaning, read) in new (string, string, Func<long?>)[]
        {
            ("header", "the entry's type and length, and the script data's version", walk.Header),
            ("strings", "script, variable and state names, and text", walk.Strings),
            ("types", "the variables of each script type and struct type", walk.Types),
            ("object table", "one row for each script object: its script and the form it is attached to", walk.Objects),
            ("detached objects", "script objects that aren't attached to a form", walk.DetachedObjects),
            ("struct table", "one row for each struct", walk.Structs),
            ("array table", "one row for each array", walk.Arrays),
            ("stack table", "one row for each running script", walk.Stacks),
            ("object data", "the variables of the script objects", walk.ObjectData),
            ("struct data", "the members of the structs", walk.StructData),
            ("array data", "the elements of the arrays", walk.ArrayData),
        })
        {
            long at = walk.Pos;
            try { parts.Add(new PapyrusPart(name, read(), walk.Pos - at, meaning)); }
            catch (InvalidDataException e)
            {
                walk.Pos = at;
                stopped = $"{name}: {e.Message}";
                break;
            }
        }
        parts.Add(new PapyrusPart("the rest", null, entry.Offset + entry.Size - walk.Pos, stopped == null
            ? "running scripts, queues and event registrations; not decoded"
            : "everything from the part that can't be read (see the warning)"));
        var (scripts, unheld) = stopped == null ? walk.BytesByScript() : (null, (long?)null);
        return new PapyrusReport(entry.Offset, entry.Size, parts, scripts, unheld, stopped);
    }

    static GlobalDataEntry Entry(SaveTables tables) =>
        tables.GlobalData.SelectMany(t => t).FirstOrDefault(e => e.Type == EntryType)
        ?? throw new InvalidDataException($"the save has no script data (global data type {EntryType})");

    /// <summary>Reads the parts in file order, one method for each; every method returns the part's count.</summary>
    sealed class Walker(byte[] d, GlobalDataEntry entry)
    {
        SaveBody.Cursor cur = new(d, entry.Offset, entry.Offset + entry.Size);
        string[] strings = [];
        int[] attached = [];                                      // attached objects by type name
        readonly Dictionary<ulong, uint> objectType = [];         // object ID -> type name
        long[] objectBytes = [];                                  // bytes by type name, without structs and arrays
        // Structs and arrays in one numbering, the structs first: their bytes; then which of them a script object's own
        // variables hold (with that object's type name), and which of them each one holds.
        readonly Dictionary<ulong, int> structs = [], arrays = [];
        readonly List<long> heldBytes = [];
        readonly List<uint> arrayLengths = [];
        readonly List<(int Held, uint Type)> roots = [];
        readonly Dictionary<int, List<int>> inside = [];

        public long Pos { get => cur.Pos; set => cur.Pos = value; }

        public long? Header()
        {
            cur.Skip(8, "global data entry header");              // type, length
            ushort version = cur.U16();
            return version == KnownVersion ? 1
                : throw new InvalidDataException($"the script data is version {version}; this reader knows version {KnownVersion}");
        }

        public long? Strings()
        {
            uint count = cur.U32();
            cur.Need(2L * count, "script string table");
            strings = new string[count];
            attached = new int[count];
            objectBytes = new long[count];
            for (uint i = 0; i < count; i++)
            {
                ushort len = cur.U16();
                long at = cur.Pos;
                cur.Skip(len, "script string");
                strings[i] = Encoding.UTF8.GetString(d, (int)at, len);
            }
            return count;
        }

        public long? Types()
        {
            uint scripts = cur.U32(), structTypes = cur.U32();
            for (uint i = 0; i < scripts; i++)
            {
                cur.Skip(8, "script type");                          // name, parent
                cur.Skip(8L * cur.U32(), "script type variables");   // (name, type) pairs
                cur.Skip(4L * cur.U32(), "script type guards");      // names
            }
            for (uint i = 0; i < structTypes; i++)
            {
                cur.Skip(4, "struct type");
                cur.Skip(8L * cur.U32(), "struct type members");
            }
            return (long)scripts + structTypes;
        }

        uint ObjectType(uint i)
        {
            uint type = cur.U32();
            return type < strings.Length ? type
                : throw new InvalidDataException($"script object #{i} names string {type}, but the script data has {strings.Length} strings");
        }

        public long? Objects()
        {
            uint count = cur.U32();
            cur.Need(20L * count, "script object table");
            for (uint i = 0; i < count; i++)
            {
                long at = cur.Pos;
                ulong id = cur.U64();
                uint type = ObjectType(i);
                ushort kind = cur.U16();
                cur.Skip(kind == 3 ? 7 : 6, "script object handle"); // u16, 3-byte form reference, u8; kind 3 has one byte more
                objectType[id] = type;
                attached[type]++;
                objectBytes[type] += cur.Pos - at;
            }
            return count;
        }

        public long? DetachedObjects()
        {
            uint count = cur.U32();
            for (uint i = 0; i < count; i++)
            {
                ulong id = cur.U64();
                uint type = ObjectType(i);
                objectType[id] = type;
                objectBytes[type] += 12;
            }
            return count;
        }

        public long? Structs()
        {
            uint count = cur.U32();
            for (uint i = 0; i < count; i++)
            {
                structs[cur.U64()] = heldBytes.Count;
                cur.Skip(4, "struct type name");
                heldBytes.Add(12);
            }
            return count;
        }

        public long? Arrays()
        {
            uint count = cur.U32();
            for (uint i = 0; i < count; i++)
            {
                long at = cur.Pos;
                arrays[cur.U64()] = heldBytes.Count;
                if (cur.U8() is 1 or 7) cur.Skip(4, "array element type name"); // arrays of objects and of structs
                arrayLengths.Add(cur.U32());
                heldBytes.Add(cur.Pos - at);
            }
            return count;
        }

        public long? Stacks()
        {
            cur.Skip(4, "next stack ID");
            uint count = cur.U32();
            cur.Skip(5L * count, "stack table");
            return count;
        }

        public long? ObjectData()
        {
            uint count = cur.U32();
            for (uint i = 0; i < count; i++)
            {
                long at = cur.Pos;
                ulong id = cur.U64();
                if (!objectType.TryGetValue(id, out uint type))
                    throw new InvalidDataException($"the variables at 0x{at:X} belong to script object {id:X}, which isn't in the object table");
                byte flags = cur.U8();
                if ((flags & 0x20) == 0) cur.Skip(4, "script state name");
                if ((flags & 0x40) != 0) cur.Skip(4, "script object field");
                if ((flags & 0x04) != 0) cur.Skip(4, "script object field");
                uint variables = cur.U32();
                for (uint v = 0; v < variables; v++)
                    if (Variable() is int held) roots.Add((held, type));
                if ((flags & 0x80) != 0)
                {
                    uint guards = cur.U32();
                    for (uint g = 0; g < guards; g++)
                    {
                        cur.Skip(4, "script guard");
                        cur.Skip(4L * cur.U32(), "script guard list");
                        cur.Skip(4L * cur.U32(), "script guard list");
                    }
                }
                objectBytes[type] += cur.Pos - at;
            }
            return count;
        }

        public long? StructData()
        {
            for (int i = 0; i < structs.Count; i++)
            {
                long at = cur.Pos;
                int held = Held(structs, "struct");
                cur.Skip(1, "struct field");
                Contents(held, at, cur.U32());
            }
            return structs.Count;
        }

        public long? ArrayData()
        {
            for (int i = 0; i < arrays.Count; i++)
            {
                long at = cur.Pos;
                int held = Held(arrays, "array");
                Contents(held, at, arrayLengths[held - structs.Count]);
            }
            return arrays.Count;
        }

        int Held(Dictionary<ulong, int> table, string what)
        {
            long at = cur.Pos;
            ulong id = cur.U64();
            return table.TryGetValue(id, out int held) ? held
                : throw new InvalidDataException($"the data at 0x{at:X} belongs to {what} {id:X}, which isn't in the {what} table");
        }

        /// <summary>Reads the members of a struct or the elements of an array, and notes the structs and arrays in them.</summary>
        void Contents(int held, long start, uint count)
        {
            for (uint v = 0; v < count; v++)
                if (Variable() is int child)
                {
                    if (!inside.TryGetValue(held, out var list)) inside[held] = list = [];
                    list.Add(child);
                }
            heldBytes[held] += cur.Pos - start;
        }

        /// <summary>Reads one variable; returns the struct or array it holds, or null.</summary>
        int? Variable()
        {
            byte type;
            do type = cur.U8(); while (type == 6);                // 6 = a Var: the variable it holds follows
            switch (type)
            {
                case 0: return null;
                case 1: cur.Skip(12, "object variable"); return null;         // type name, object ID
                case 2 or 3 or 4: cur.Skip(4, "variable"); return null;       // string, int, float
                case 5: cur.Skip(1, "bool variable"); return null;
                case 7:
                    cur.Skip(4, "struct variable");                           // type name
                    return structs.TryGetValue(cur.U64(), out int s) ? s : null;
                case >= 11 and <= 17:                                         // an array of type - 10
                    if (type is 11 or 17) cur.Skip(4, "array variable");      // type name
                    return arrays.TryGetValue(cur.U64(), out int a) ? a : null;
                default: throw new InvalidDataException($"unknown variable type {type} at 0x{cur.Pos - 1:X}");
            }
        }

        public IReadOnlyDictionary<string, int> ObjectsByScript()
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < strings.Length; i++)
                if (attached[i] > 0) result[strings[i]] = result.GetValueOrDefault(strings[i]) + attached[i];
            return result;
        }

        /// <summary>The script types by bytes. A struct or array counts for the script object whose variables lead to
        /// it, directly or through other structs and arrays; when several do, for the one with the shortest path to it,
        /// and between paths of one length for the one that comes first in the file.</summary>
        public (IReadOnlyList<PapyrusScript>, long?) BytesByScript()
        {
            var bytes = (long[])objectBytes.Clone();
            var counted = new bool[heldBytes.Count];
            var queue = new Queue<(int Held, uint Type)>(roots);
            while (queue.TryDequeue(out var next))
            {
                if (counted[next.Held]) continue;
                counted[next.Held] = true;
                bytes[next.Type] += heldBytes[next.Held];
                foreach (int child in inside.GetValueOrDefault(next.Held) ?? []) queue.Enqueue((child, next.Type));
            }
            var objects = new long[strings.Length];
            foreach (uint type in objectType.Values) objects[type]++;
            var byName = new Dictionary<string, (long Objects, long Bytes)>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < strings.Length; i++)
                if (bytes[i] > 0)
                {
                    var sum = byName.GetValueOrDefault(strings[i]);
                    byName[strings[i]] = (sum.Objects + objects[i], sum.Bytes + bytes[i]);
                }
            var scripts = byName.Select(x => new PapyrusScript(x.Key, x.Value.Objects, x.Value.Bytes))
                .OrderByDescending(x => x.Bytes).ThenBy(x => x.Script, StringComparer.OrdinalIgnoreCase).ToList();
            return (scripts, heldBytes.Where((_, i) => !counted[i]).Sum());
        }
    }
}
