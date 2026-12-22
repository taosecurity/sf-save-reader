namespace SfsReader;

/// <summary>A quest whose state differs between two saves. A side is null when that save has no record of the quest.</summary>
public sealed record QuestDifference(FormRef Form, QuestState? A, QuestState? B)
{
    public bool RunningInA => A?.Enabled ?? false;
    public bool RunningInB => B?.Enabled ?? false;
    /// <summary>The done stages of each side that the other side doesn't have done.</summary>
    public IReadOnlyList<ushort> StagesOnlyInA => QuestCompare.Done(A).Except(QuestCompare.Done(B)).Order().ToList();
    public IReadOnlyList<ushort> StagesOnlyInB => QuestCompare.Done(B).Except(QuestCompare.Done(A)).Order().ToList();
    public bool ObjectivesDiffer => !QuestCompare.Objectives(A).SequenceEqual(QuestCompare.Objectives(B));
}

/// <summary>Quest state that every save of one group has and no save of the other. Running counts a quest that is
/// starting; the status tells the two apart.</summary>
/// <param name="Status">The group's status ("running or starting" when its saves differ), or an empty text when a save
/// of the other group has it too or the quest is stopped in a save of this group.</param>
public sealed record QuestTraits(string Status, bool Running, bool Completed, IReadOnlyList<ushort> Stages, IReadOnlyList<(uint Index, uint State)> Objectives)
{
    public bool Any => Status.Length > 0 || Completed || Stages.Count > 0 || Objectives.Count > 0;

    public override string ToString() => string.Join("; ", new[]
    {
        Status, Completed ? "completed" : "",
        Stages.Count > 0 ? $"stages done {string.Join(" ", Stages)}" : "",
        Objectives.Count > 0 ? $"objectives {string.Join(" ", Objectives.Select(o => $"{o.Index}={o.State}"))}" : "",
    }.Where(s => s.Length > 0));
}

/// <summary>A quest that tells the good saves from the bad ones.</summary>
public sealed record QuestSplit(FormRef Form, QuestTraits BadOnly, QuestTraits GoodOnly);

/// <summary>Compares the quest state of two saves, or of good and bad saves (compare --quests).</summary>
public static class QuestCompare
{
    /// <summary>One save's quests by plugin and object ID, never by raw FormID: a save numbers its forms by its own
    /// plugin list. A record that didn't decode has no state and is named in <see cref="Errors"/>.</summary>
    public sealed class SaveQuests
    {
        public Dictionary<(string Plugin, uint Id), (FormRef Form, QuestState? State)> ByKey { get; } = [];
        public List<string> Errors { get; } = [];

        public static SaveQuests Read(byte[] inner, SaveBody body)
        {
            var s = new SaveQuests();
            foreach (var r in body.Records.Where(r => r.FormType == 8))
            {
                QuestState? q = null;
                try { q = QuestState.Decode(inner, r); }
                catch (InvalidDataException e) { s.Errors.Add(e.Message); }
                s.ByKey[Key(r.Form)] = (r.Form, q);
            }
            return s;
        }
    }

    /// <summary>A form's plugin and object ID; a form created during play has no plugin and keeps its FormID.</summary>
    internal static (string Plugin, uint Id) Key(FormRef f) => f.IsCreated ? ("", f.FormId) : (f.Plugin.ToLowerInvariant(), f.LocalId);

    /// <summary>The quests that differ, by plugin and object ID. A quest that didn't decode in either save is left
    /// out: its state isn't known. A quest with no record counts as not running with nothing done.</summary>
    public static List<QuestDifference> Between(SaveQuests a, SaveQuests b)
    {
        var list = new List<QuestDifference>();
        foreach (var key in a.ByKey.Keys.Union(b.ByKey.Keys).Order())
        {
            bool inA = a.ByKey.TryGetValue(key, out var qa), inB = b.ByKey.TryGetValue(key, out var qb);
            if ((inA && qa.State is null) || (inB && qb.State is null)) continue;
            if (!Same(qa.State, qb.State)) list.Add(new QuestDifference(inA ? qa.Form : qb.Form, qa.State, qb.State));
        }
        return list;
    }

    /// <summary>The quests with state that every bad save has and no good one, or the other way round. As in
    /// <see cref="Between"/>, a quest that didn't decode in one of the saves is left out, and no record counts as not
    /// running with nothing done. The form is the first save's that has a record, the bad saves first.</summary>
    public static List<QuestSplit> Split(IReadOnlyList<SaveQuests> good, IReadOnlyList<SaveQuests> bad)
    {
        var list = new List<QuestSplit>();
        foreach (var key in bad.Concat(good).SelectMany(s => s.ByKey.Keys).Distinct().Order())
        {
            var records = bad.Concat(good).Where(s => s.ByKey.ContainsKey(key)).Select(s => s.ByKey[key]).ToList();
            if (records.Any(r => r.State is null)) continue;
            var inBad = bad.Select(s => s.ByKey.GetValueOrDefault(key).State).ToList();
            var inGood = good.Select(s => s.ByKey.GetValueOrDefault(key).State).ToList();
            var split = new QuestSplit(records[0].Form, Only(inBad, inGood), Only(inGood, inBad));
            if (split.BadOnly.Any || split.GoodOnly.Any) list.Add(split);
        }
        return list;
    }

    /// <summary>What every state in <paramref name="these"/> has and none in <paramref name="those"/>.</summary>
    static QuestTraits Only(List<QuestState?> these, List<QuestState?> those)
    {
        bool Flag(Func<QuestState?, bool> has) => these.All(has) && !those.Any(has);
        List<T> Items<T>(Func<QuestState?, IEnumerable<T>> of) =>
            these.Select(of).Aggregate((x, y) => x.Intersect(y)).Except(those.SelectMany(of)).ToList();
        var status = these.Select(StatusOf).Distinct().Order(StringComparer.Ordinal).ToList();
        bool told = !status.Contains("stopped") && !status.Intersect(those.Select(StatusOf)).Any();
        return new QuestTraits(told ? string.Join(" or ", status) : "", Flag(q => q?.Enabled ?? false), Flag(q => q?.Completed ?? false), Items(Done), Items(Objectives));
    }

    static bool Same(QuestState? a, QuestState? b) =>
        StatusOf(a) == StatusOf(b) && (a?.Completed ?? false) == (b?.Completed ?? false)
        && Done(a).SequenceEqual(Done(b)) && Objectives(a).SequenceEqual(Objectives(b));

    static string StatusOf(QuestState? q) => q?.Status ?? "stopped";

    internal static IEnumerable<ushort> Done(QuestState? q) => (q?.Stages ?? []).Where(s => s.Done).Select(s => s.Index).Distinct().Order();

    /// <summary>Index and state of each objective that has a state; state 0 is the same as not being in the record.</summary>
    internal static IEnumerable<(uint Index, uint State)> Objectives(QuestState? q) =>
        (q?.Objectives ?? []).Where(o => o.State != 0).Select(o => (o.Index, o.State)).Order();

    const string ObjectiveNote = "Note: objectives are shown as index=state: 1 shown, 2 completed, 3 completed and shown, 4 failed, 5 failed and shown.";

    /// <param name="name">The quest's name, or an empty text.</param>
    public static void Print(IReadOnlyList<QuestSplit> rows, Func<FormRef, string> name)
    {
        Group("Quests running in every bad save and no good one", rows.Where(r => r.BadOnly.Running));
        Group("Quests running in every good save and no bad one", rows.Where(r => r.GoodOnly.Running));
        Group("Other quests with state that every save of one group has and none of the other",
              rows.Where(r => !r.BadOnly.Running && !r.GoodOnly.Running));
        if (rows.Any(r => r.BadOnly.Objectives.Count + r.GoodOnly.Objectives.Count > 0)) Console.WriteLine(ObjectiveNote);

        void Group(string title, IEnumerable<QuestSplit> group)
        {
            var list = group.ToList();
            Console.WriteLine($"{title}: {list.Count:N0}");
            foreach (var r in list)
            {
                Console.WriteLine($"  {r.Form}{(name(r.Form) is { Length: > 0 } n ? "  " + n : "")}");
                if (r.BadOnly.Any) Console.WriteLine($"    every bad save, no good one: {r.BadOnly}");
                if (r.GoodOnly.Any) Console.WriteLine($"    every good save, no bad one: {r.GoodOnly}");
            }
            Console.WriteLine();
        }
    }

    /// <param name="name">The quest's name, or an empty text.</param>
    public static void Print(IReadOnlyList<QuestDifference> rows, SaveGame a, SaveGame b, Func<FormRef, string> name)
    {
        Group("Quests running in A only", rows.Where(r => r.RunningInA && !r.RunningInB));
        Group("Quests running in B only", rows.Where(r => !r.RunningInA && r.RunningInB));
        Group("Quests running in both that differ", rows.Where(r => r.RunningInA && r.RunningInB));
        Group("Quests running in neither that differ", rows.Where(r => !r.RunningInA && !r.RunningInB));
        if (rows.Any(r => r.ObjectivesDiffer)) Console.WriteLine(ObjectiveNote);

        void Group(string title, IEnumerable<QuestDifference> group)
        {
            var list = group.ToList();
            Console.WriteLine($"{title}: {list.Count:N0}");
            foreach (var r in list)
            {
                Console.WriteLine($"  {r.Form}{(name(r.Form) is { Length: > 0 } n ? "  " + n : "")}");
                Console.WriteLine($"    A: {State(r.A, a, r.Form)}");
                Console.WriteLine($"    B: {State(r.B, b, r.Form)}");
                if (r.StagesOnlyInA.Count > 0) Console.WriteLine($"    stages done in A only: {string.Join(" ", r.StagesOnlyInA)}");
                if (r.StagesOnlyInB.Count > 0) Console.WriteLine($"    stages done in B only: {string.Join(" ", r.StagesOnlyInB)}");
                if (r.ObjectivesDiffer) Console.WriteLine($"    objectives: A {ObjectiveText(r.A)}; B {ObjectiveText(r.B)}");
            }
            Console.WriteLine();
        }
    }

    static string State(QuestState? q, SaveGame g, FormRef form) =>
        q != null ? $"{q.Status}{(q.Completed ? ", completed" : "")}, stage {q.CurrentStage?.ToString() ?? "-"}"
        : form.IsCreated || g.Plugins.Any(p => p.Name.Equals(form.Plugin, StringComparison.OrdinalIgnoreCase)) ? "no record"
        : "no record (its plugin isn't in this save's list)";

    static string ObjectiveText(QuestState? q) =>
        string.Join(" ", Objectives(q).Select(o => $"{o.Index}={o.State}")) is { Length: > 0 } s ? s : "(none)";
}
