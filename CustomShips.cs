using System.Text;

namespace SfsReader;

/// <summary>One part of a ship (FORMAT.md, "Ships changed in the ship builder").</summary>
/// <param name="Id">The part's number: 0, 1, 2 and so on, in the order of the save's list. The save doesn't store it.</param>
/// <param name="Position">x, y and z in the ship's own space: +y is the bow, +x starboard, +z up.</param>
/// <param name="Rotation">The angles about x, y and z in radians.</param>
/// <param name="ColorMask">Bit 0, 1 or 2 is set when the part has that color of its own.</param>
/// <param name="Colors">Three colors of three floats (red, green, blue, from 0 to 1), one after another.</param>
public sealed record ShipPart(int Id, FormRef Form, IReadOnlyList<float> Position, IReadOnlyList<float> Rotation,
                              uint ColorMask, IReadOnlyList<float> Colors)
{
    /// <summary>The part's three colors, null for one that is the part's default; null when all three are.</summary>
    public IReadOnlyList<float[]?>? Paint => ColorMask == 0 ? null
        : Enumerable.Range(0, 3).Select(i => (ColorMask >> i & 1) == 0 ? null : Colors.Skip(3 * i).Take(3).ToArray()).ToArray();
}

/// <summary>A ship with a part list of its own in the save, whoever owns it.</summary>
/// <param name="Form">The ship's reference.</param>
/// <param name="Template">The template the ship was made from.</param>
/// <param name="WeaponGroups">For each of the three groups the number of a part, or null for an empty group.</param>
public sealed record CustomShip(FormRef Form, FormRef Template, IReadOnlyList<int?> WeaponGroups, IReadOnlyList<ShipPart> Parts, string Name);

/// <summary>
/// The ships the save keeps a part list for (global data type 4), and from type 6 each ship's interior cell and the list
/// of the player's ships. Written from
/// FORMAT.md; it covers save version 153. Every count is checked against the bytes left before anything is read for it.
/// </summary>
public sealed class CustomShips
{
    /// <summary>The ships in the save's order.</summary>
    public IReadOnlyList<CustomShip> Ships { get; private init; } = [];
    /// <summary>Each ship's interior cell by the ship's form ID, for owned ships and others alike.</summary>
    public IReadOnlyDictionary<uint, FormRef> Cells { get; private init; } = new Dictionary<uint, FormRef>();
    /// <summary>Why the interior cells couldn't be read (<see cref="Cells"/> is then empty), or null.</summary>
    public string? CellsProblem { get; private init; }

    /// <summary>The ship with this form ID, or null when the save has no part list for it.</summary>
    public CustomShip? Find(uint formId) => Ships.FirstOrDefault(s => s.Form.FormId == formId);

    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">The part lists are damaged or laid out in another way.</exception>
    public static CustomShips Read(byte[] d, SaveGame g, SaveBody body)
    {
        var entries = Entries(d, g);
        var ids = new Ids(new SaveBody.PluginTable(g), body.FormIds);
        // The game leaves out a type that has nothing to save.
        var ships = Entry(entries, 4) is (long at, long end) ? ReadShips(new SaveBody.Cursor(d, at, end), end, ids) : [];
        try
        {
            var cells = Entry(entries, 6) is (long at6, long end6) ? ReadCells(new SaveBody.Cursor(d, at6, end6), end6, ids) : [];
            return new CustomShips { Ships = ships, Cells = cells };
        }
        catch (InvalidDataException e) { return new CustomShips { Ships = ships, CellsProblem = e.Message }; }
    }

    /// <summary>The home ship (a null form when there is none) and the ships of one owner, from the game's own list
    /// (FORMAT.md, "The player's ships").</summary>
    /// <exception cref="InvalidDataException">The owner has no list, or the lists are damaged or laid out in another way.</exception>
    internal static (FormRef Home, List<FormRef> Ships) ReadFleet(byte[] d, SaveGame g, SaveBody body, uint owner)
    {
        var ids = new Ids(new SaveBody.PluginTable(g), body.FormIds);
        if (Entry(Entries(d, g), 6) is (long at, long end))
        {
            var cur = new SaveBody.Cursor(d, at, end);
            SkipLists(ref cur, end, 1, 27);
            int rows = Count(cur.U32(), 22, ref cur, end, "owners of ships");
            for (int i = 0; i < rows; i++)
            {
                var who = ids.Form(ref cur);
                cur.U16();
                var home = ids.Form(ref cur);
                var ships = new List<FormRef>();
                for (int n = Count(cur.U32(), 4, ref cur, end, "owned ships"); n > 0; n--) ships.Add(ids.Form(ref cur));
                if (who.FormId == owner) return (home, ships);
                Skip(ref cur, 1, 0, 0);                                                       // an outpost beacon
                Skip(ref cur, Count(cur.U32(), 4, ref cur, end, "crew members"), 0, 0);
            }
        }
        throw new InvalidDataException("the save has no list of the player's ships");
    }

    static IReadOnlyList<GlobalDataEntry> Entries(byte[] d, SaveGame g)
    {
        var section = g.Sections.Single(s => s.Name == "global data 1");
        return SaveTables.Walk(d, section.Offset, section.Offset + section.Size, g.GlobalData1Count, "global data 1");
    }

    /// <summary>Where the data of the entry with this type starts (after the type and the length) and ends.</summary>
    static (long, long)? Entry(IReadOnlyList<GlobalDataEntry> entries, uint type) =>
        entries.FirstOrDefault(e => e.Type == type) is { } e ? (e.Offset + 8, e.Offset + e.Size) : null;

    /// <summary>The form an ID field names: a refid value in a u32 whose top byte is 0.</summary>
    sealed class Ids(SaveBody.PluginTable plugins, uint[] formIds)
    {
        public static uint Raw(ref SaveBody.Cursor cur)
        {
            uint v = cur.U32();
            if (v >> 24 != 0) throw new InvalidDataException($"0x{v:X8} at 0x{cur.Pos - 4:X} isn't a form reference");
            return v;
        }

        public FormRef Form(ref SaveBody.Cursor cur)
        {
            uint v = Raw(ref cur);
            if (v >> 22 == 0 && v > formIds.Length)
                throw new InvalidDataException($"the form reference at 0x{cur.Pos - 4:X} names form-ID array entry {v}, but the array has {formIds.Length}");
            return plugins.Resolve(v, formIds);
        }
    }

    /// <summary>A count that must fit the bytes left, at <paramref name="least"/> bytes a row.</summary>
    static int Count(ulong n, int least, ref SaveBody.Cursor cur, long end, string what) =>
        n <= (ulong)((end - cur.Pos) / least) ? (int)n
            : throw new InvalidDataException($"the save says it has {n} {what} at 0x{cur.Pos:X}, which don't fit in the {end - cur.Pos} bytes left");

    static void Three(ref SaveBody.Cursor cur, string what)
    {
        uint n = cur.U32();
        if (n != 3) throw new InvalidDataException($"{n} {what} at 0x{cur.Pos - 4:X}, where this reader knows 3");
    }

    static float[] Floats(ref SaveBody.Cursor cur, int n)
    {
        var f = new float[n];
        for (int i = 0; i < n; i++)
        {
            f[i] = cur.F32();
            if (!float.IsFinite(f[i])) throw new InvalidDataException($"a ship part holds a value that isn't a number at 0x{cur.Pos - 4:X}");
        }
        return f;
    }

    static List<CustomShip> ReadShips(SaveBody.Cursor cur, long end, Ids ids)
    {
        // List 1, the ship templates: only its length matters here.
        int templates = Count(cur.U32(), 18, ref cur, end, "ship templates");
        for (int i = 0; i < templates; i++)
        {
            Ids.Raw(ref cur); cur.U16(); Ids.Raw(ref cur);
            cur.Skip(8L * Count(cur.U64(), 8, ref cur, end, "template pairs"), "template pairs");
        }
        var ships = new List<CustomShip>();
        int count = Count(cur.U32(), 42, ref cur, end, "ships with a part list");
        for (int i = 0; i < count; i++)
        {
            var form = ids.Form(ref cur);
            cur.U16();
            var template = ids.Form(ref cur);
            Ids.Raw(ref cur);                                      // the ship's own base form, which only this save knows
            Three(ref cur, "weapon groups");
            uint[] groups = [cur.U32(), cur.U32(), cur.U32()];
            var parts = new ShipPart[Count(cur.U32(), 72, ref cur, end, "ship parts")];
            for (int p = 0; p < parts.Length; p++)
            {
                var part = ids.Form(ref cur);
                float[] position = Floats(ref cur, 3), rotation = Floats(ref cur, 3);
                uint mask = cur.U32();
                if (mask > 7) throw new InvalidDataException($"color mask 0x{mask:X} at 0x{cur.Pos - 4:X}, where this reader knows 0 to 7");
                Three(ref cur, "colors");
                parts[p] = new ShipPart(p, part, position, rotation, mask, Floats(ref cur, 9));
            }
            if (groups.FirstOrDefault(x => x != uint.MaxValue && x >= parts.Length, uint.MaxValue) is var bad and not uint.MaxValue)
                throw new InvalidDataException($"a weapon group of {form} names part {bad}, but the ship has {parts.Length} parts");
            var name = new byte[Count(cur.U32(), 1, ref cur, end, "bytes in a ship's name")];
            for (int b = 0; b < name.Length; b++) name[b] = cur.U8();
            cur.U32();                                             // an index into a keyword list, or -1
            ships.Add(new CustomShip(form, template, groups.Select(x => x == uint.MaxValue ? (int?)null : (int)x).ToArray(), parts, Encoding.UTF8.GetString(name)));
        }
        if (cur.Pos != end) throw new InvalidDataException($"the ships' part lists end at 0x{cur.Pos:X}, but their entry ends at 0x{end:X}");
        return ships;
    }

    /// <summary>The 21st component list links each ship to its interior cell. The lists have no length, so the 20
    /// before it are walked (FORMAT.md, "From a ship to its interior").</summary>
    static Dictionary<uint, FormRef> ReadCells(SaveBody.Cursor cur, long end, Ids ids)
    {
        SkipLists(ref cur, end, 1, 20);
        var cells = new Dictionary<uint, FormRef>();
        int ships = Count(cur.U32(), 31, ref cur, end, "ship cells");
        for (int i = 0; i < ships; i++)
        {
            var ship = ids.Form(ref cur);
            cur.U16();
            var inside = ids.Form(ref cur);
            Skip(ref cur, 5, 0, 0);
            MoreIds(ref cur);
            if (!inside.IsNull) cells.TryAdd(ship.FormId, inside);
        }
        return cells;
    }

    /// <summary>Walks the component lists of global data type 6 with these numbers (FORMAT.md has each one's rows).</summary>
    static void SkipLists(ref SaveBody.Cursor cur, long end, int first, int last)
    {
        for (int list = first; list <= last; list++)
        {
            if (list == 27)                                        // no count: a row starts with an ID, and a 0 ends the list
            {
                while (Ids.Raw(ref cur) != 0) { Skip(ref cur, 1, 0, 8); Skip(ref cur, 1, 0, 17); }
                continue;
            }
            int rows = Count(cur.U32(), 6, ref cur, end, $"rows in component list {list}");
            for (int i = 0; i < rows; i++)
            {
                Skip(ref cur, 1, 0, 0);
                if (list is 11 or 19) Skip(ref cur, 1, 0, 0);      // these two have a second ID before the u16
                cur.U16();
                switch (list)
                {
                    case 1: Skip(ref cur, 0, 1, 0); break;
                    case 2: Skip(ref cur, 1, 0, 12); break;
                    case 3: Skip(ref cur, 0, 1, 25); break;
                    case 4: Skip(ref cur, 0, 0, 1); break;
                    case 5 or 7: Skip(ref cur, 0, 0, 4); break;
                    case 6: Skip(ref cur, 0, 1, 1); break;
                    case 8 or 9 or 14: Skip(ref cur, 1, 0, 0); break;
                    case 10: Skip(ref cur, 2, 0, 0); break;
                    case 11: cur.Skip(16, "component"); Skip(ref cur, 1, 0, 0); break;
                    case 13: Skip(ref cur, 0, 0, 25); break;
                    case 15: Skip(ref cur, 0, 0, 60); break;
                    case 16: Skip(ref cur, 0, 0, 12); break;
                    case 17: Skip(ref cur, 0, 5, 4); break;
                    case 18: Hierarchy(ref cur); break;
                    case 20: Skip(ref cur, 2, 1, 6); break;
                    case 21: Skip(ref cur, 6, 0, 0); MoreIds(ref cur); break;
                    case 25: Skip(ref cur, 3, 0, 0); Skip(ref cur, 2 * Count(cur.U64(), 8, ref cur, end, "pairs of form references"), 0, 0); break;
                    case 26: Skip(ref cur, 1, 0, 0); break;
                }
            }
        }

        void Hierarchy(ref SaveBody.Cursor cur)
        {
            uint flags = cur.U32();
            cur.Skip(6, "component");
            Skip(ref cur, Count(cur.U32(), 4, ref cur, end, "form references"), 0, 0);
            if ((flags & 8) != 0)
            {
                int groups = Count(cur.U64(), 14, ref cur, end, "groups of form references");
                for (int i = 0; i < groups; i++)
                {
                    Skip(ref cur, 1, 0, 2);
                    Skip(ref cur, Count(cur.U64(), 4, ref cur, end, "form references"), 0, 0);
                }
            }
            cur.Skip(12L * Count(cur.U64(), 12, ref cur, end, "component values"), "component values");
        }
    }

    static void Skip(ref SaveBody.Cursor cur, int idCount, int strings, int bytes)
    {
        for (int i = 0; i < idCount; i++) Ids.Raw(ref cur);
        for (int i = 0; i < strings; i++) cur.Skip(cur.U32(), "string");
        cur.Skip(bytes, "component");
    }

    /// <summary>The end of a ship cell's row: a flag, and two more IDs when it is set.</summary>
    static void MoreIds(ref SaveBody.Cursor cur)
    {
        byte more = cur.U8();
        if (more > 1) throw new InvalidDataException($"ship cell flag {more} at 0x{cur.Pos - 1:X}, where this reader knows 0 and 1");
        if (more == 1) Skip(ref cur, 2, 0, 0);
    }
}

/// <summary>An object inside a ship (FORMAT.md, "Objects inside a ship").</summary>
/// <param name="Base">What the object is, or null when its record doesn't name it.</param>
/// <param name="Scale">1 = normal, also when the save holds no scale for it.</param>
/// <param name="Decoration">Whether it was placed in the ship's decorating mode.</param>
/// <param name="Removed">Whether its form flags say it is deleted or disabled: the game has taken it away, though the
/// save still holds its record.</param>
public sealed record ShipObject(FormRef Form, FormRef? Base, RefPosition Position, float Scale, bool Decoration, bool Removed)
{
    /// <summary>The form flags for deleted (0x20) and disabled (0x800), as in a plugin's record header.</summary>
    public const uint RemovedFlags = 0x820;
    /// <summary>The keyword a decorating-mode item names: WorkshopItemKeyword of Starfield.esm.</summary>
    public const uint DecorationKeyword = 0x54BA6;

    /// <summary>The placed objects (save type 0) in these cells whose record holds a position, by the cell's form ID.
    /// <paramref name="problems"/> gets a line for each record that doesn't decode.</summary>
    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    public static ILookup<uint, ShipObject> In(byte[] d, SaveBody body, IReadOnlySet<uint> cells, List<string> problems)
    {
        var found = new List<ShipObject>();
        foreach (var r in body.Records)
        {
            if (r.FormType != 0 || r.References.Count == 0 || !cells.Contains(r.References[0].FormId) || !Positions.Applies(r)) continue;
            try
            {
                var p = Positions.Decode(d, r);
                var (formFlags, held) = Positions.After(d, r);
                float scale = held ?? 1;
                if (!new[] { p.X, p.Y, p.Z, p.AngleX ?? 0, p.AngleY ?? 0, p.AngleZ ?? 0, scale }.All(float.IsFinite))
                    throw new InvalidDataException($"{r.Form}: its position holds a value that isn't a number");
                found.Add(new ShipObject(r.Form, BaseObject.Of(r), p, scale,
                    r.References.Any(f => f.LocalId == DecorationKeyword && f.Plugin.Equals("Starfield.esm", StringComparison.OrdinalIgnoreCase)),
                    ((formFlags ?? 0) & RemovedFlags) != 0));
            }
            catch (InvalidDataException e) { problems.Add(e.Message); }
        }
        return found.ToLookup(o => o.Position.Cell.FormId);
    }
}
