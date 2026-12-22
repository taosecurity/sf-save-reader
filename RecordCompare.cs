using System.Text;

namespace SfsReader;

/// <summary>What one save holds for a form: the parts of its change record that can be compared between saves.
/// References are named by plugin and object ID and strings by their text, because their numbers differ between saves.</summary>
public sealed record SavedRecord(FormRef Form, byte Type, uint ChangeFlags, IReadOnlyList<(string Plugin, uint Id)> References,
                                 IReadOnlyList<string> Strings, byte[] Data)
{
    /// <summary>The parts that differ from another save's record of the same form; empty when the two are the same.</summary>
    public IEnumerable<string> DiffersIn(SavedRecord other)
    {
        if (Type != other.Type) yield return "type";
        if (ChangeFlags != other.ChangeFlags) yield return "change flags";
        if (!References.SequenceEqual(other.References)) yield return "references";
        if (!Strings.SequenceEqual(other.Strings)) yield return "strings";
        if (!Data.AsSpan().SequenceEqual(other.Data)) yield return "data";
    }

    public override string ToString() => $"type {Type}, change 0x{ChangeFlags:X8}, {References.Count} refs, {Strings.Count} strings, {Data.Length} bytes";
}

/// <summary>One save of a comparison: its label (A, B, Good 1, Bad 1) and the plugin's change records by object ID.</summary>
public sealed record SavedRecords(string Label, IReadOnlyDictionary<uint, SavedRecord> ById)
{
    public static SavedRecords Read(string label, byte[] inner, SaveGame g, SaveBody body, string plugin)
    {
        var records = body.Records.Where(r => r.Form.Plugin.Equals(plugin, StringComparison.OrdinalIgnoreCase)).ToList();
        var strings = records.Any(r => r.StringIndexes.Count > 0) ? StringTable(inner, SaveTables.Read(inner, g)!.StringTable) : [];
        return new SavedRecords(label, records.ToDictionary(r => r.Form.LocalId, r => new SavedRecord(r.Form, r.FormType, r.ChangeFlags,
            [.. r.References.Select(QuestCompare.Key)],
            [.. r.StringIndexes.Select(i => i < strings.Count ? strings[i] : $"?string {i}")],
            inner.AsSpan((int)r.DataOffset, r.DataSize).ToArray())));
    }

    /// <summary>The save's strings, one character for each byte: they are only compared, never shown.</summary>
    static List<string> StringTable(byte[] inner, StringTableInfo table)
    {
        var cur = new SaveBody.Cursor(inner, table.Offset, table.Offset + table.Size);
        var list = new List<string>(cur.U16());
        for (int i = 0; i < table.Count; i++)
        {
            ushort length = cur.U16();
            long at = cur.Pos;
            cur.Skip(length, "string");
            list.Add(Encoding.Latin1.GetString(inner, (int)at, length));
        }
        return list;
    }
}

/// <summary>A form whose record tells two groups of saves apart. An entry is null when that save has no record of it.</summary>
public sealed record RecordDifference(IReadOnlyList<(string Label, SavedRecord? Record)> First, IReadOnlyList<(string Label, SavedRecord? Record)> Second)
{
    public FormRef Form => First.Concat(Second).First(x => x.Record != null).Record!.Form;
    public bool InFirstOnly => First.All(x => x.Record != null) && Second.All(x => x.Record == null);
    public bool InSecondOnly => First.All(x => x.Record == null) && Second.All(x => x.Record != null);
    /// <summary>The parts that differ between the records of the two groups: in every pair of a first and a second
    /// save that both have a record, or in some of those pairs only (such a part doesn't tell the groups apart).</summary>
    public (IReadOnlyList<string> Every, IReadOnlyList<string> Some) Parts()
    {
        var pairs = First.Where(x => x.Record != null)
            .SelectMany(x => Second.Where(y => y.Record != null).Select(y => x.Record!.DiffersIn(y.Record!).ToList())).ToList();
        var counts = pairs.SelectMany(p => p).GroupBy(p => p).ToList();
        return ([.. counts.Where(c => c.Count() == pairs.Count).Select(c => c.Key)], [.. counts.Where(c => c.Count() < pairs.Count).Select(c => c.Key)]);
    }
}

/// <summary>Compares one plugin's change records between two saves, or between good and bad saves (compare --plugin).</summary>
public static class RecordCompare
{
    /// <summary>The records that differ between every save of the first group and every save of the second. Having no
    /// record counts as a state of its own, so a record that only one group has differs.</summary>
    public static List<RecordDifference> Between(IReadOnlyList<SavedRecords> first, IReadOnlyList<SavedRecords> second)
    {
        var list = new List<RecordDifference>();
        foreach (uint id in first.Concat(second).SelectMany(s => s.ById.Keys).Distinct().Order())
        {
            List<(string, SavedRecord? Record)> Of(IReadOnlyList<SavedRecords> saves) => [.. saves.Select(s => (s.Label, s.ById.GetValueOrDefault(id)))];
            var (a, b) = (Of(first), Of(second));
            if (!a.Any(x => b.Any(y => Same(x.Record, y.Record)))) list.Add(new RecordDifference(a, b));
        }
        return list;
    }

    static bool Same(SavedRecord? a, SavedRecord? b) => a == null || b == null ? a == b : !a.DiffersIn(b).Any();

    /// <param name="titles">The titles of the records in the first group only, in the second only, and of the others.</param>
    /// <param name="name">The form's name, or an empty text.</param>
    public static void Print(IReadOnlyList<RecordDifference> rows, (string First, string Second, string Others) titles, Func<FormRef, string> name)
    {
        Group(titles.First, rows.Where(r => r.InFirstOnly));
        Group(titles.Second, rows.Where(r => r.InSecondOnly));
        Group(titles.Others, rows.Where(r => !r.InFirstOnly && !r.InSecondOnly));

        void Group(string title, IEnumerable<RecordDifference> group)
        {
            var list = group.ToList();
            Console.WriteLine($"{title}: {list.Count:N0}");
            foreach (var r in list)
            {
                Console.WriteLine($"  {r.Form}{(name(r.Form) is { Length: > 0 } n ? "  " + n : "")}");
                foreach (var (label, record) in r.First.Concat(r.Second))
                    if (record != null || !r.InFirstOnly && !r.InSecondOnly) Console.WriteLine($"    {label}: {record?.ToString() ?? "no record"}");
                var (every, some) = r.Parts();
                if (every.Count > 0) Console.WriteLine($"    differs in: {string.Join(", ", every)}");
                if (some.Count > 0) Console.WriteLine($"    differs between some of the saves only: {string.Join(", ", some)}");
            }
            Console.WriteLine();
        }
    }
}
