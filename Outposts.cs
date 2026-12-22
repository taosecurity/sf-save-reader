namespace SfsReader;

/// <summary>One outpost: a beacon placed during play, and the objects whose records name it.</summary>
/// <param name="Beacon">The beacon's reference.</param>
/// <param name="BeaconBase">The beacon object it is a copy of.</param>
/// <param name="Cell">The cell the beacon is in.</param>
/// <param name="Location">The outpost's location, or null when no record leads to one.</param>
/// <param name="Linked">The records linked to the beacon, in the save's order (not the beacon itself).</param>
/// <param name="OthersInCell">How many other created references are in the beacon's cell, also those whose records name no base object.</param>
public sealed record Outpost(FormRef Beacon, FormRef BeaconBase, FormRef Cell, FormRef? Location,
                             IReadOnlyList<ChangeRecord> Linked, int OthersInCell);

/// <summary>Reads the outposts from the change records (FORMAT.md, "Outposts").</summary>
public static class Outposts
{
    const string Main = "Starfield.esm";
    /// <summary>The outpost beacons: the base game's, then the three faction versions of SFBGS050.esm.</summary>
    static readonly (string Plugin, uint LocalId)[] Beacons =
        [(Main, 0x2C60E9), ("SFBGS050.esm", 0x38AC8), ("SFBGS050.esm", 0x38AC9), ("SFBGS050.esm", 0x38ACA)];
    /// <summary>The keyword before the beacon in the record of an object that belongs to the outpost.</summary>
    const uint BelongsTo = 0x54BA6;
    /// <summary>The keyword before the beacon's marker in the beacon's record. The marker's record names the location.</summary>
    const uint MarkerLink = 0x38C0B;
    /// <summary>The keyword LocTypeOutpost, which every outpost location names.</summary>
    const uint LocTypeOutpost = 0x234F1;

    /// <summary>The outposts in the save's order, and the created outpost locations that no beacon leads to.</summary>
    public static (IReadOnlyList<Outpost> Outposts, IReadOnlyList<ChangeRecord> OtherLocations) Read(SaveBody body)
    {
        var beacons = new List<(ChangeRecord Record, FormRef Base)>();
        var locations = new Dictionary<uint, ChangeRecord>();
        var linked = new Dictionary<uint, List<ChangeRecord>>();
        foreach (var r in body.Records)
        {
            if (r.FormType == 36 && r.Form.IsCreated && r.References.Any(f => Is(f, Main, LocTypeOutpost)))
                locations.TryAdd(r.Form.FormId, r);
            if (!BaseObject.IsReference(r)) continue;
            if (BaseObject.Of(r) is FormRef b && Beacons.Any(x => Is(b, x.Plugin, x.LocalId))) beacons.Add((r, b));
            if (After(r, BelongsTo) is FormRef owner && owner.FormId != r.Form.FormId)
            {
                if (!linked.TryGetValue(owner.FormId, out var list)) linked[owner.FormId] = list = [];
                list.Add(r);
            }
        }

        // A second pass for what the beacons lead to: each one's marker, and the other objects in its cell.
        var markers = beacons.Select(b => After(b.Record, MarkerLink)?.FormId ?? 0).ToList();
        var wanted = markers.ToHashSet();
        var cells = beacons.Select(b => b.Record.References[0].FormId).ToHashSet();
        var markerLocation = new Dictionary<uint, FormRef>();
        var inCell = new Dictionary<uint, int>();
        foreach (var r in body.Records)
        {
            if (!BaseObject.IsReference(r)) continue;
            if (wanted.Contains(r.Form.FormId) && r.References.FirstOrDefault(f => locations.ContainsKey(f.FormId)) is { IsNull: false } l)
                markerLocation.TryAdd(r.Form.FormId, l);
            if (r.Form.IsCreated && r.References.Count > 0 && cells.Contains(r.References[0].FormId))
                inCell[r.References[0].FormId] = inCell.GetValueOrDefault(r.References[0].FormId) + 1;
        }

        var outposts = beacons.Select((b, i) =>
        {
            var own = linked.GetValueOrDefault(b.Record.Form.FormId) ?? [];
            var cell = b.Record.References[0];
            int linkedHere = own.Count(r => r.Form.IsCreated && r.References[0].FormId == cell.FormId);
            return new Outpost(b.Record.Form, b.Base, cell, markerLocation.TryGetValue(markers[i], out var l) ? l : null,
                               own, inCell[cell.FormId] - 1 - linkedHere);   // the 1 is the beacon
        }).ToList();
        var reached = outposts.Where(o => o.Location != null).Select(o => o.Location!.Value.FormId).ToHashSet();
        return (outposts, locations.Values.Where(l => !reached.Contains(l.Form.FormId)).ToList());
    }

    /// <summary>The plugin forms a location's record names, besides the outpost keyword.</summary>
    public static IEnumerable<FormRef> NamedBy(ChangeRecord location) =>
        location.References.Where(f => !f.IsNull && !f.IsCreated && !Is(f, Main, LocTypeOutpost)).DistinctBy(f => f.FormId);

    static bool Is(FormRef f, string plugin, uint localId) =>
        f.LocalId == localId && !f.IsCreated && f.Plugin.Equals(plugin, StringComparison.OrdinalIgnoreCase);

    /// <summary>The reference right after this Starfield.esm keyword in the record's list, or null.</summary>
    static FormRef? After(ChangeRecord r, uint keyword)
    {
        for (int i = 0; i + 1 < r.References.Count; i++)
            if (Is(r.References[i], Main, keyword)) return r.References[i + 1].IsNull ? null : r.References[i + 1];
        return null;
    }
}
