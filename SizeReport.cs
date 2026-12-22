namespace SfsReader;

/// <summary>One section of the unpacked save data, with its share of the whole and what it holds in plain words.</summary>
public sealed record SizeSection(string Name, long Offset, long Size, double Share, string Meaning);

/// <summary>A number of change records and the bytes they take (each record's header, lists and data).</summary>
public sealed record SizeCount(long Count, long Bytes);

/// <summary>Change records of one save form type, split into forms from plugins that changed and forms created during play.</summary>
public sealed record SizeTypeRow(int Type, string Record, long Count, long Bytes, long ChangedCount, long ChangedBytes,
                                 long CreatedCount, long CreatedBytes);

/// <summary>Change records grouped by a plugin.</summary>
public sealed record SizePluginRow(string Plugin, long Count, long Bytes);

/// <summary>The rows left out of a top list, summed: how many rows, records and bytes.</summary>
public sealed record SizeRest(int Rows, long Count, long Bytes);

/// <summary>The change records broken down by type and by plugin.</summary>
public sealed record SizeRecords(
    long Count, long Bytes, SizeCount Changed, SizeCount Created,
    IReadOnlyList<SizeTypeRow> ByType, SizeRest? ByTypeRest,
    IReadOnlyList<SizePluginRow> ByPlugin, SizeRest? ByPluginRest,
    IReadOnlyList<SizePluginRow> CreatedPointsTo, SizeRest? CreatedPointsToRest);

/// <summary>One global data entry type: its number, a plain name and its bytes (type word included).</summary>
public sealed record SizeGlobalEntry(uint Type, string Name, long Bytes);

/// <summary>One global data table (global data 1, 2 or 3): its entries by bytes, the biggest first.</summary>
public sealed record SizeGlobalTable(string Section, long Offset, long Bytes, int Entries,
                                     IReadOnlyList<SizeGlobalEntry> ByType, SizeRest? ByTypeRest);

/// <summary>The save string table: how many strings and the bytes it takes.</summary>
public sealed record SizeStringTable(long Offset, long Bytes, int Strings);

/// <summary>The script (Papyrus) data: its parts in file order, and its script types by bytes. The script types are null
/// when a part didn't read; <see cref="UnheldBytes"/> is the structs and arrays that belong to no script object.</summary>
public sealed record SizeScriptData(long Offset, long Bytes, IReadOnlyList<PapyrusPart> Parts,
                                    IReadOnlyList<PapyrusScript>? ByScript, SizeRest? ByScriptRest, long? UnheldBytes);

/// <summary>How many references of the procedural instance table have one kind of key.</summary>
public sealed record SizeKeyKind(string Kind, long References, string Meaning);

/// <summary>The procedural instance table: how many references it keys, its bytes, the highest FormID in its runs,
/// that FormID's share (percent) of the created-FormID range FF000800 to FF3FFFFF, and the references by key kind.</summary>
public sealed record SizeProcedural(long Offset, long Bytes, long References, long Runs, long FormIdsInRuns,
                                    string? HighestFormId, double? RangeShare, string HeaderFirst, string HeaderSecond,
                                    IReadOnlyList<SizeKeyKind> KeyKinds);

/// <summary>
/// What takes the space in a save: the size on disk and unpacked, each section, the global data entries by type, the
/// parts after the form-ID array, the script data by part and by script type, and the change records by type and by
/// plugin. The other global data entries are counted by type and size; what they hold isn't decoded.
/// </summary>
public sealed class SizeReport
{
    /// <summary>The .sfs file's size on disk (compressed).</summary>
    public long FileSize { get; init; }
    /// <summary>The size of the unpacked save data.</summary>
    public long UnpackedSize { get; init; }
    public int SaveVersion { get; init; }
    public int Plugins { get; init; }
    public IReadOnlyList<SizeSection> Sections { get; init; } = [];
    /// <summary>Null when the change records weren't read (another save version, or a damaged body).</summary>
    public SizeRecords? ChangeRecords { get; init; }
    /// <summary>Global data 1, 2 and 3 by entry type; null when they weren't walked (another save version, or a
    /// table that didn't read to its end).</summary>
    public IReadOnlyList<SizeGlobalTable>? GlobalData { get; init; }
    /// <summary>Null when the global data wasn't walked, or the save has no script data.</summary>
    public SizeScriptData? ScriptData { get; init; }
    /// <summary>Null when the tail wasn't read; then the sections end with "table 3".</summary>
    public SizeStringTable? StringTable { get; init; }
    public SizeProcedural? ProceduralInstances { get; init; }
    /// <summary>Whether the sections add up to the unpacked size, and the change records to their section.</summary>
    public bool SectionsAddUp { get; init; }
    public bool? RecordsAddUp { get; init; }
    public List<string> Warnings { get; } = [];

    /// <summary>What each section holds, in plain words. <paramref name="walked"/> says whether the global data and
    /// the tail were walked (save version 153); without that, "probably" marks a meaning taken from Fallout 4's layout.</summary>
    public static string Meaning(string section, bool walked = false) => section switch
    {
        "header+plugins" => "the save header (character, place, play time) and the plugin list",
        "location table" => "where each section starts",
        "global data 1" => walked ? "engine state, types 0 to 16 (listed below)" : "engine state tables; not decoded",
        "global data 2" => walked ? "more engine state, types 100 to 124 (listed below)" : "more engine state tables; not decoded",
        "change forms" => "everything the game changed or created during play (the change records)",
        "global data 3" => walked ? "engine state, types 1000 to 1009, with the script (Papyrus) data (listed below)"
                                  : "probably mostly script (Papyrus) data, as in Fallout 4; not decoded",
        "form ID array" => "the form IDs that the change records point to",
        "table 3" => "the record type list and data this reader doesn't decode",
        "slot [1] section" => "a small section after the form ID array; not decoded",
        "type directory" => "the record type of each run of change records",
        "string table" => "the strings that change records and global data point to by number",
        "procedural instance table" => ProceduralMeaning,
        _ => "",
    };

    /// <summary>What the procedural instance table is for (FORMAT.md: a strong guess from the code that writes it).</summary>
    public const string ProceduralMeaning =
        "keeps objects the game placed by procedure on the same FormID when their place is generated again; probably";

    /// <summary>What each kind of key in the procedural instance table stands for (FORMAT.md, "The procedural instance
    /// table"). The names come from how the game makes the keys; what a tag stands for is our reading of it.</summary>
    static string KeyMeaning(string kind) => kind switch
    {
        "parent" => "a key made from the object's parent, such as the pieces of something the game spawned",
        "generated" => "a key made new for one object, such as a ship",
        "pcgk" => "objects placed on a planet's surface",
        "pece" => "a planet's outdoor cells",
        "ppws" or "pwsc" => "the world made for one planet",
        "cspk" => "the contents of a pack-in",
        "other" => "a number whose meaning isn't known",
        _ => "a tag this reader doesn't know",
    };

    /// <summary>Plain names of the global data entry types that FORMAT.md names; others are "type N".</summary>
    public static string GlobalTypeName(uint type) => type switch
    {
        0 => "where the string table starts",
        1 => "misc stats",
        2 => "where the procedural instance table starts",
        4 => "galaxy component data",
        5 => "instanced forms database (one record per generated object instance)",
        6 => "galaxy storage (stars and planets)",
        7 => "planet manager",
        8 => "global variables",
        15 => "input enable layers",
        100 => "process lists",
        113 => "menu topic manager",
        1000 => "process lists, second part",
        1001 => "script (Papyrus) data",
        _ => $"type {type}",
    };

    /// <summary>Save form types (FORMAT.md, "Save form types"): the record each type number stands for.</summary>
    static readonly string[] TypeNames =
    [
        "REFR", "ACHR", "PMIS", "PGRE", "PBEA", "PFLA", "CELL", "INFO", "QUST", "NPC_",
        "ACTI", "TACT", "ARMO", "BOOK", "CONT", "DOOR", "INGR", "LIGH", "MISC", "STAT",
        "MSTT", "FURN", "WEAP", "AMMO", "KEYM", "ALCH", "IDLM", "NOTE", "CLAS", "FACT",
        "PACK", "NAVM", "WOOP", "MGEF", "SMQN", "SCEN", "LCTN", "RELA", "PHZD", "PBAR",
        "PCON", "FLST", "LVLN", "LVLI", "LVSP", "PARW", "ENCH", "TERM", "INNR", "AFFE",
        "LVLP", "LVSC", "LVLB", "PPLA", "PEMI", "PCMT", "PCCN", "PCBN", "engine type 216",
    ];

    public static string TypeName(int type) => type >= 0 && type < TypeNames.Length ? TypeNames[type] : "unknown";

    /// <summary>The group name for a changed record's plugin: the plugin from the save's list, or a placeholder.</summary>
    static string PluginOf(FormRef f) => f.IsNull ? "(no form)" : f.Plugin.Length == 0 ? "(unknown)" : f.Plugin;

    /// <summary>Builds the report. <paramref name="body"/> is null when the change records weren't read;
    /// <paramref name="top"/> is how many rows each list keeps (0 = all), the rest summed.</summary>
    public static SizeReport Build(SfsContainer c, SaveGame g, SaveBody? body, int top)
    {
        long unpacked = c.Inner.LongLength;
        var warnings = new List<string>();
        // The global data entries and the parts after the form-ID array (save version 153). A part that doesn't end
        // where the next one starts is a warning, and the report falls back to the sections alone.
        SaveTables? tables = null;
        try { tables = SaveTables.Read(c.Inner, g); }
        catch (InvalidDataException e)
        {
            warnings.Add($"the global data and the end of the save can't be walked ({e.Message}); only the sections are shown for them");
        }
        var parts = g.Sections.Select(s => (s.Name, s.Offset, s.Size)).ToList();
        if (tables != null)
        {
            // Split "table 3" (slot [1] to the end) into its four parts.
            int i = parts.FindIndex(s => s.Name == "table 3");
            parts.RemoveAt(i);
            parts.InsertRange(i,
            [
                ("slot [1] section", tables.SlotOneOffset, tables.SlotOneSize),
                ("type directory", tables.TypeDirectoryOffset, tables.TypeDirectorySize),
                ("string table", tables.StringTable.Offset, tables.StringTable.Size),
                ("procedural instance table", tables.ProceduralTable.Offset, tables.ProceduralTable.Size),
            ]);
        }
        var sections = parts.Select(s => new SizeSection(s.Name, s.Offset, s.Size,
            unpacked == 0 ? 0 : Math.Round(100.0 * s.Size / unpacked, 2), Meaning(s.Name, tables != null))).ToList();
        long sectionSum = sections.Sum(s => s.Size);
        SizeScriptData? scriptData = null;
        if (tables != null)
        {
            try
            {
                var p = PapyrusData.Read(c.Inner, tables);
                if (p.Stopped != null) warnings.Add($"the script data can't be read to its end ({p.Stopped}); the parts after that are counted as the rest");
                var (kept, rest) = p.Scripts == null ? (null, null) : ((IReadOnlyList<PapyrusScript>?, SizeRest?))Cut(p.Scripts.ToList(), top, x => (x.Objects, x.Bytes));
                scriptData = new SizeScriptData(p.Offset, p.Bytes, p.Parts, kept, rest, p.UnheldBytes);
            }
            catch (InvalidDataException e) { warnings.Add($"the script data can't be read: {e.Message}"); }
        }
        SizeRecords? records = body == null ? null : Records(body, top);
        bool? recordsAddUp = null;
        if (sectionSum != unpacked)
            warnings.Add($"the sections add up to {sectionSum:N0} bytes, but the unpacked save is {unpacked:N0} bytes");
        if (records != null)
        {
            // The change forms section runs from slot [4] to the next section, which is slot [5] in every save we've seen.
            long changeSection = sections.Where(s => s.Name == "change forms").Sum(s => s.Size);
            recordsAddUp = records.Bytes == changeSection;
            if (recordsAddUp == false)
                warnings.Add($"the change records add up to {records.Bytes:N0} bytes, but the change forms section is {changeSection:N0} bytes");
        }
        var report = new SizeReport
        {
            FileSize = c.FileSize, UnpackedSize = unpacked, SaveVersion = g.SaveVersion, Plugins = g.Plugins.Count,
            Sections = sections, ChangeRecords = records, SectionsAddUp = sectionSum == unpacked, RecordsAddUp = recordsAddUp,
            GlobalData = tables == null ? null : Global(g, tables, top),
            ScriptData = scriptData,
            StringTable = tables == null ? null
                : new SizeStringTable(tables.StringTable.Offset, tables.StringTable.Size, tables.StringTable.Count),
            ProceduralInstances = tables == null ? null : Procedural(tables.ProceduralTable),
        };
        report.Warnings.AddRange(warnings);
        return report;
    }

    static SizeRecords Records(SaveBody body, int top)
    {
        var recs = body.Records;
        // A record's bytes run from its flags byte to the next record's (the last one to the end of the change records),
        // so the header, the reference and string lists and the data are all counted, and the total is the section size.
        var size = new long[recs.Count];
        for (int i = 0; i < recs.Count; i++)
            size[i] = (i + 1 < recs.Count ? recs[i + 1].Offset : body.ChangeFormsEnd) - recs[i].Offset;

        var byType = new Dictionary<int, long[]>();   // count, bytes, changed count, changed bytes, created count, created bytes
        var byPlugin = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        var pointsTo = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        long changedN = 0, changedB = 0, createdN = 0, createdB = 0;
        for (int i = 0; i < recs.Count; i++)
        {
            var r = recs[i];
            long b = size[i];
            bool created = r.Form.IsCreated;
            if (!byType.TryGetValue(r.FormType, out var t)) byType[r.FormType] = t = new long[6];
            t[0]++; t[1] += b;
            if (created)
            {
                t[4]++; t[5] += b; createdN++; createdB += b;
                // Which plugins a created object points to (usually the base object it was made from, also cells and
                // keywords): a hint at which mod made it, counted once per plugin per record.
                foreach (var p in r.References.Where(x => !x.IsNull && !x.IsCreated).Select(PluginOf).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!pointsTo.TryGetValue(p, out var q)) pointsTo[p] = q = new long[2];
                    q[0]++; q[1] += b;
                }
            }
            else
            {
                t[2]++; t[3] += b; changedN++; changedB += b;
                string p = PluginOf(r.Form);
                if (!byPlugin.TryGetValue(p, out var q)) byPlugin[p] = q = new long[2];
                q[0]++; q[1] += b;
            }
        }

        var types = byType.OrderByDescending(x => x.Value[1]).ThenBy(x => x.Key)
            .Select(x => new SizeTypeRow(x.Key, TypeName(x.Key), x.Value[0], x.Value[1], x.Value[2], x.Value[3], x.Value[4], x.Value[5])).ToList();
        var (typeTop, typeRest) = Cut(types, top, x => (x.Count, x.Bytes));
        var (pluginTop, pluginRest) = Cut(Rows(byPlugin), top, x => (x.Count, x.Bytes));
        var (pointTop, pointRest) = Cut(Rows(pointsTo), top, x => (x.Count, x.Bytes));
        return new SizeRecords(recs.Count, size.Sum(), new SizeCount(changedN, changedB), new SizeCount(createdN, createdB),
                               typeTop, typeRest, pluginTop, pluginRest, pointTop, pointRest);
    }

    static List<SizeGlobalTable> Global(SaveGame g, SaveTables tables, int top)
    {
        var list = new List<SizeGlobalTable>();
        for (int i = 0; i < tables.GlobalData.Count; i++)
        {
            string name = $"global data {i + 1}";
            var entries = tables.GlobalData[i];
            // Bytes by type (a type appears once per table in every save we've seen; a repeat is summed).
            var rows = entries.GroupBy(e => e.Type)
                .Select(x => new SizeGlobalEntry(x.Key, GlobalTypeName(x.Key), x.Sum(e => e.Size)))
                .OrderByDescending(x => x.Bytes).ThenBy(x => x.Type).ToList();
            var (kept, rest) = Cut(rows, top, x => (1L, x.Bytes));
            var s = g.Sections.Single(x => x.Name == name);
            list.Add(new SizeGlobalTable(name, s.Offset, s.Size, entries.Count, kept, rest));
        }
        return list;
    }

    static SizeProcedural Procedural(ProceduralTableInfo p) => new(
        p.Offset, p.Size, p.References, p.Runs, p.FormIdsInRuns,
        p.HighestFormId is uint h ? $"{h:X8}" : null, SaveTables.RangeShare(p.HighestFormId),
        $"{p.HeaderFirst:X8}", $"{p.HeaderSecond:X8}",
        p.KeyKinds.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new SizeKeyKind(x.Key, x.Value, KeyMeaning(x.Key))).ToList());

    static List<SizePluginRow> Rows(Dictionary<string, long[]> d) =>
        d.OrderByDescending(x => x.Value[1]).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
         .Select(x => new SizePluginRow(x.Key, x.Value[0], x.Value[1])).ToList();

    static (List<T> Kept, SizeRest? Others) Cut<T>(List<T> rows, int top, Func<T, (long Count, long Bytes)> sum)
    {
        if (top <= 0 || rows.Count <= top) return (rows, null);
        var rest = rows.Skip(top).Select(sum).ToList();
        return (rows.Take(top).ToList(), new SizeRest(rest.Count, rest.Sum(x => x.Count), rest.Sum(x => x.Bytes)));
    }
}
