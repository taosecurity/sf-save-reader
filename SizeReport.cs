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

/// <summary>
/// What takes the space in a save: the size on disk and unpacked, each section, and the change records by type and by
/// plugin. It only adds up what <see cref="SaveGame"/> and <see cref="SaveBody"/> already read; nothing new is decoded.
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
    /// <summary>Whether the sections add up to the unpacked size, and the change records to their section.</summary>
    public bool SectionsAddUp { get; init; }
    public bool? RecordsAddUp { get; init; }
    public List<string> Warnings { get; } = [];

    /// <summary>What each section holds, in plain words. "Probably" marks a meaning taken from Fallout 4's layout
    /// (FORMAT.md, "Not in this file"), not from this game's code.</summary>
    public static string Meaning(string section) => section switch
    {
        "header+plugins" => "the save header (character, place, play time) and the plugin list",
        "location table" => "where each section starts",
        "global data 1" => "engine state tables; not decoded",
        "global data 2" => "more engine state tables; not decoded",
        "change forms" => "everything the game changed or created during play (the change records)",
        "global data 3" => "probably mostly script (Papyrus) data, as in Fallout 4; not decoded",
        "form ID array" => "the form IDs that the change records point to",
        "table 3" => "the record type list and data this reader doesn't decode",
        _ => "",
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
        var sections = g.Sections.Select(s => new SizeSection(s.Name, s.Offset, s.Size,
            unpacked == 0 ? 0 : Math.Round(100.0 * s.Size / unpacked, 2), Meaning(s.Name))).ToList();
        long sectionSum = sections.Sum(s => s.Size);
        SizeRecords? records = body == null ? null : Records(body, top);
        bool? recordsAddUp = null;
        var warnings = new List<string>();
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
