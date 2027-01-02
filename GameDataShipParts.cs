namespace SfsReader;

/// <summary>One part in a ship's record.</summary>
/// <param name="Id">The part's number in the record. The numbers can have gaps, and the weapon groups name a part by it.</param>
/// <param name="Form">The part; null for no form.</param>
/// <param name="Paints">The part's colors in each paint scheme that the record holds for it.</param>
public sealed record ShipBasePart(uint Id, FormKey? Form, IReadOnlyList<float> Position, IReadOnlyList<float> Rotation, IReadOnlyList<ShipPaint> Paints);

/// <summary>A part's colors in one paint scheme, as in <see cref="ShipPart"/>.</summary>
/// <param name="Scheme">The scheme's name, such as DEFAULT or TRADE AUTHORITY.</param>
public sealed record ShipPaint(string Scheme, uint ColorMask, IReadOnlyList<float> Colors);

/// <summary>What the record of a whole ship (GBFM) holds, by itself: see <see cref="GameData.ShipsFromRecords"/> for the record that counts.</summary>
/// <param name="Weapons">For each of the three groups the number of a part, or <see cref="NoWeapon"/>.</param>
/// <param name="PartsFrom">The record that the parts and weapon groups come from instead; the ones here are then an old copy.</param>
/// <param name="NameFrom">The record that the name comes from instead.</param>
/// <param name="Scheme">The paint scheme that the ship wears; empty when the record names none.</param>
/// <param name="Damaged">A list of parts or paints has a length or a number that can't be right.</param>
public sealed record ShipBase(IReadOnlyList<ShipBasePart> Parts, IReadOnlyList<uint> Weapons, FormKey? PartsFrom, FormKey? NameFrom, string Scheme, bool Damaged)
{
    public const uint NoWeapon = 0xFFFFFFFF;
    /// <summary>The name of the winning copy. Looked up only when asked for, since it can be in a file of strings.</summary>
    internal Func<string>? Name { get; init; }
}

/// <summary>Why a ship's record gives no parts.</summary>
public enum NoShipParts
{
    /// <summary>The save doesn't say which record the ship was made from.</summary>
    NotNamed,
    /// <summary>The plugin isn't in the Data folder.</summary>
    NoPlugin,
    /// <summary>The plugin has no such record, or can't be read.</summary>
    NoRecord,
    /// <summary>The ship is one of a list (LVLB), and the game picked it at random.</summary>
    RandomList,
    /// <summary>The record is there and holds no parts.</summary>
    NoParts,
    /// <summary>The list of parts is damaged, or the records name one another in a circle.</summary>
    Damaged,
}

/// <summary>A ship as its record in a plugin has it, which is what the player bought.</summary>
/// <param name="Ship">The ship in the form of one from the save's own part lists; null when there are no parts. Its name is the record's, and can be empty.</param>
/// <param name="Why">Why there are no parts; null when there are.</param>
/// <param name="Record">The record that holds the parts, or the one where the search ended; empty for <see cref="NoShipParts.NotNamed"/>.</param>
/// <param name="PaintUnsure">The ship's paint can't be told: no part has the scheme that the ship should wear, or another record
/// in the chain names a scheme. The parts are then given without paint.</param>
/// <param name="ChangedBy">The plugin whose override of <paramref name="Record"/> wins; empty for none. It isn't always a mod:
/// the game's own BlueprintShips-Starfield.esm overrides most of the game's ships.</param>
/// <param name="MayAlsoWin">Other plugins whose override may win instead (<see cref="ShipRecord.MayAlsoWin"/>).</param>
public sealed record RecordShip(CustomShip? Ship, NoShipParts? Why, FormKey Record, bool PaintUnsure, string ChangedBy, IReadOnlyList<string> MayAlsoWin);

public sealed partial class GameData
{
    /// <summary>A ship that was never changed in the ship builder has no part list in the save. This gives the parts that the
    /// record it was made from has, in the same order as <paramref name="ships"/>. A placed ship leads to its base record. A
    /// record can take its parts and its name from another one (FORMAT.md, "Ships in a plugin"). Set <see cref="LoadOrder"/> first: without it, overrides are left out.</summary>
    /// <param name="ships">Each ship's own form, and the form it was made from: <see cref="OwnedShip.Base"/>, or the ship's own for one that a plugin placed.</param>
    public IReadOnlyList<RecordShip> ShipsFromRecords(IReadOnlyList<(FormRef Ship, FormRef From)> ships)
    {
        var first = ships.Select(s => new FormKey(s.From.Plugin ?? "", s.From.LocalId)).ToArray();
        LoadShipRecords(first, WholeShipTypes);
        // What isn't a ship record can be a placed ship.
        LoadMany(ships.Select(s => s.From).Where((_, i) => ShipRecordOf(first[i]) == null));
        for (int i = 0; i < first.Length; i++)
            if (ShipRecordOf(first[i]) == null && Get(ships[i].From) is { BasePlugin.Length: > 0 } placed) first[i] = new(placed.BasePlugin, placed.BaseLocalId);

        var parts = Follow(first, s => s.PartsFrom);
        var names = Follow(first, s => s.NameFrom).Select(c => c[^1]).ToArray();
        return [.. ships.Select((s, i) => s.From.IsNull || s.From.IsCreated ? new(null, NoShipParts.NotNamed, default, false, "", [])
            : FromRecord(s.Ship, parts[i], ShipRecordOf(names[i])?.Ship?.Name?.Invoke() ?? ""))];
    }

    /// <summary>From each record to the one that it points to, and on to the last one. Every step reads each plugin once. A
    /// circle ends with the record that comes up again.</summary>
    List<FormKey>[] Follow(FormKey[] from, Func<ShipBase, FormKey?> next)
    {
        var chains = from.Select(k => new List<FormKey> { k }).ToArray();
        for (var open = chains.ToList(); open.Count > 0;)
        {
            LoadShipRecords(open.Select(c => c[^1]), WholeShipTypes);
            open = open.Where(c =>
            {
                if (ShipRecordOf(c[^1])?.Ship is not { } ship || next(ship) is not { } then) return false;
                bool circle = c.Contains(then);
                c.Add(then);
                return !circle;
            }).ToList();
        }
        return chains;
    }

    RecordShip FromRecord(FormRef self, List<FormKey> chain, string name)
    {
        var key = chain[^1];
        var record = ShipRecordOf(key);
        RecordShip No(NoShipParts why) => new(null, why, key, false, record?.ChangedBy ?? "", record?.MayAlsoWin ?? []);
        if (!HasPlugin(key.Plugin)) return No(NoShipParts.NoPlugin);
        if (record == null) return No(Get(key.Plugin, key.LocalId) == null ? NoShipParts.NoRecord : NoShipParts.NoParts);
        if (record.Signature == "LVLB") return No(NoShipParts.RandomList);
        if (chain.IndexOf(key) < chain.Count - 1 || record.Ship?.Damaged == true) return No(NoShipParts.Damaged);
        if (record.Ship is not { Parts.Count: > 0 } ship) return No(NoShipParts.NoParts);

        var schemes = chain.Select(k => ShipRecordOf(k)?.Ship?.Scheme ?? "").ToList();
        string scheme = schemes[0].Length > 0 ? schemes[0] : "DEFAULT";
        bool painted = ship.Parts.Any(p => p.Paints.Count > 0);
        bool unsure = painted && (schemes[0].Length == 0 && schemes.Any(s => s.Length > 0) || !ship.Parts.Any(p => p.Paints.Any(x => x.Scheme == scheme)));
        var list = ship.Parts.Select((p, i) =>
        {
            var paint = unsure ? null : p.Paints.FirstOrDefault(x => x.Scheme == scheme);
            return new ShipPart(i, p.Form is { } f ? Ref(f) : default, p.Position, p.Rotation, paint?.ColorMask ?? 0, paint?.Colors ?? new float[9]);
        }).ToList();
        var places = ship.Parts.Select((p, i) => (p.Id, i)).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.i);
        int?[] groups = [.. Enumerable.Range(0, 3).Select(g => g < ship.Weapons.Count && places.TryGetValue(ship.Weapons[g], out int at) ? at : (int?)null)];
        return new(new(self, Ref(chain[0]), groups, list, name), null, key, unsure, record.ChangedBy, record.MayAlsoWin);
    }

    /// <summary>A plugin's form as the save with this <see cref="LoadOrder"/> numbers it and spells its plugin. For a plugin that the order lacks, the form ID is only the form number.</summary>
    FormRef Ref(FormKey key)
    {
        uint id = key.LocalId;
        string plugin = key.Plugin;
        if (LoadOrder?.FirstOrDefault(p => p.Name.Equals(key.Plugin, StringComparison.OrdinalIgnoreCase)) is { Kind: { } kind, Name: { } name })
        {
            plugin = name;
            uint index = (uint)LoadOrder.Where(p => p.Kind == kind).TakeWhile(p => p.Name != name).Count();
            id |= kind switch { "light" => 0xFE000000 | index << 12, "medium" => 0xFD000000 | index << 16, _ => index << 24 };
        }
        return new() { FormId = id, Plugin = plugin, LocalId = key.LocalId };
    }

    /// <summary>The fields of a ship that one copy of its record holds; null for one that it leaves out.</summary>
    sealed class ShipBaseFields
    {
        const string Blueprint = "Blueprint_Component", Bindings = "BGSSpaceshipWeaponBindings_Component", Sources = "BGSExternalComponentDataSource_Component";
        public static readonly HashSet<string> Components = [Blueprint, Bindings, Sources];

        public List<ShipBasePart>? Parts { get; private set; }
        public FormKey? PartsFrom { get; private set; }
        public Func<string>? Name { get; set; }
        readonly List<List<ShipPaint>> rows = [];
        uint[]? weapons;
        FormKey? nameFrom;
        string? scheme;
        string source = "";
        bool hasSources, damaged;

        /// <summary>One subrecord of one of the three components. In the list of parts (BUO4) a part takes 36 bytes: its form, 4 bytes
        /// not known, x, y and z, three angles, and its number. After the list, BODC starts the paints of the next part, BODS names a
        /// paint scheme, and BODV has its three colors and their mask.</summary>
        public void Read(string component, string type, byte[] d, int at, int len, Func<int, FormKey?> key)
        {
            float[] Floats(int from, int n)
            {
                float[] v = [.. Enumerable.Range(0, n).Select(i => BitConverter.ToSingle(d, from + 4 * i))];
                damaged |= !v.All(float.IsFinite);
                return v;
            }
            switch (component, type)
            {
                case (Blueprint, "BFCB"): Parts = []; break;
                case (Sources, "BFCB"): hasSources = true; break;
                case (Blueprint, "BUO4"):
                    damaged |= len % 36 != 0;
                    for (int p = at; p + 36 <= at + len; p += 36)
                        Parts!.Add(new(BitConverter.ToUInt32(d, p + 32), key(p), Floats(p + 8, 3), Floats(p + 20, 3), []));
                    break;
                case (Blueprint, "BODC"): rows.Add([]); break;
                case (Blueprint, "BODS") when rows.Count > 0: rows[^1].Add(new(ZString(d, at, len), 0, new float[9])); break;
                case (Blueprint, "BODV") when len >= 40 && rows.Count > 0 && rows[^1].Count > 0:
                    rows[^1][^1] = rows[^1][^1] with { Colors = Floats(at, 9), ColorMask = BitConverter.ToUInt32(d, at + 36) };
                    break;
                case (Blueprint, "BODS" or "BODV"): damaged = true; break;
                case (Bindings, "SHWB") when len >= 12: weapons = [.. Enumerable.Range(0, 3).Select(i => BitConverter.ToUInt32(d, at + 4 * i))]; break;
                case (Sources, "EXCN"): source = ZString(d, at, len); break;
                case (Sources, "EXCI") when len >= 4 && source == Blueprint: PartsFrom = key(at); break;
                case (Sources, "EXCI") when len >= 4 && source == "TESFullName_Component": nameFrom = key(at); break;
                case (Sources, "EXBS"): scheme = ZString(d, at, len); break;
            }
        }

        /// <summary>This copy over an earlier one: a component that this one leaves out comes from the other, whole.</summary>
        public ShipBaseFields Over(ShipBaseFields b)
        {
            var r = new ShipBaseFields { Parts = Parts ?? b.Parts, Name = Name ?? b.Name, weapons = weapons ?? b.weapons, damaged = damaged || Parts == null && b.damaged };
            r.rows.AddRange(Parts != null ? rows : b.rows);
            var s = hasSources ? this : b;
            (r.PartsFrom, r.nameFrom, r.scheme, r.hasSources) = (s.PartsFrom, s.nameFrom, s.scheme, s.hasSources);
            return r;
        }

        public ShipBase ToBase() => new([.. (Parts ?? []).Select((p, i) => i < rows.Count ? p with { Paints = rows[i] } : p)], weapons ?? [], PartsFrom, nameFrom, scheme ?? "", damaged) { Name = Name };
    }
}
