using System.Text;

namespace SfsReader;

/// <summary>A form by its plugin and form number. The plugin's letter case doesn't matter: plugins spell a master's
/// name in different ways.</summary>
public readonly record struct FormKey(string Plugin, uint LocalId)
{
    public bool Equals(FormKey other) => LocalId == other.LocalId && string.Equals(Plugin, other.Plugin, StringComparison.OrdinalIgnoreCase);
    public override int GetHashCode() => HashCode.Combine(LocalId, StringComparer.OrdinalIgnoreCase.GetHashCode(Plugin ?? ""));
    public override string ToString() => $"{Plugin}:{LocalId:X}";
}

/// <summary>What a ship weapon's record says about its shots.</summary>
/// <param name="Damage">Hull damage.</param>
/// <param name="DamageTypes">Other damage by its type's form, such as shield damage.</param>
/// <param name="FiringType">0 = single, 1 = burst, 2 = automatic.</param>
public sealed record WeaponNumbers(float? Damage, float? MinRange, float? MaxRange, float? OutOfRangeMult, float? CritMult,
                                   uint? Magazine, byte? FiringType, byte? BurstCount, float? ShotsPerSecond, float? BurstDelay,
                                   float? RechargeTime, float? RechargeDelay, IReadOnlyDictionary<FormKey, uint> DamageTypes);

/// <summary>The fields of a ship part (GBFM) or weapon (WEAP) record that a ship's statistics need.</summary>
/// <param name="Values">The property sheet: actor value and number.</param>
/// <param name="Links">The linked forms by their keyword.</param>
/// <param name="CurveValues">How many entries of the property sheet name a curve table, which isn't read.</param>
public sealed record ShipRecord(string Signature, IReadOnlyDictionary<FormKey, float> Values, IReadOnlyDictionary<FormKey, FormKey> Links,
                                IReadOnlySet<FormKey> Keywords, int CurveValues, WeaponNumbers Weapon)
{
    /// <summary>The plugin with the winning override; empty when nothing overrides the record. The override need not change
    /// any of these fields, and what a partial one leaves out comes from the copies before it.</summary>
    public string ChangedBy { get; init; } = "";
    /// <summary>Other plugins whose override may win instead (<see cref="PluginRecord.PlacedMayAlsoWin"/>).</summary>
    public IReadOnlyList<string> MayAlsoWin { get; init; } = [];
}

public sealed partial class GameData
{
    readonly Dictionary<FormKey, ShipRecord?> shipRecords = [];

    /// <summary>The fields of a ship part's or weapon's record after <see cref="LoadShipRecords"/>; null when it wasn't found.</summary>
    public ShipRecord? ShipRecordOf(FormKey key) => shipRecords.GetValueOrDefault(key);

    /// <summary>Reads these ship parts (GBFM) and weapons (WEAP): each plugin's own record, then the winning override of
    /// the plugins in <see cref="LoadOrder"/> that are in the Data folder, by the rule of <see cref="ResolveOverrides"/>.
    /// Only those two groups of a plugin are read.</summary>
    public void LoadShipRecords(IEnumerable<FormKey> keys)
    {
        var want = keys.Where(k => !shipRecords.ContainsKey(k) && HasPlugin(k.Plugin)).ToHashSet();
        if (want.Count == 0) return;
        foreach (var k in want) shipRecords[k] = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var origins = want.Select(k => k.Plugin).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var order = (LoadOrder ?? []).Select(x => x.Name).ToList();
        var overrides = new OverrideOrder(LoadOrder ?? []);
        var copies = new Dictionary<FormKey, List<(string Plugin, bool Partial, ShipFields Fields)>>();
        int scanned = 0;
        // In the save's order, which the choice between overrides relies on; a plugin the save's list lacks comes first.
        foreach (var p in origins.Except(order, StringComparer.OrdinalIgnoreCase).Concat(order).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!HasPlugin(p)) continue;
            try
            {
                var masters = overrides.Masters[p.ToLowerInvariant()] = ReadHeader(PluginPath(p)).Masters.Select(m => m.ToLowerInvariant()).ToHashSet();
                if (!origins.Contains(p) && !origins.Overlaps(masters) || Info(p) is not { } info) continue;
                scanned++;
                ScanShipRecords(p, info, want, copies);
            }
            catch (Exception e) when (IsDamage(e)) { Warn($"{p}: can't read its ship parts and weapons ({e.Message})"); }
        }
        foreach (var (key, list) in copies)
        {
            var own = list.FirstOrDefault(c => IsOwn(c.Plugin, key));
            var others = list.Where(c => !IsOwn(c.Plugin, key)).ToList();
            if (others.Count == 0) { shipRecords[key] = own.Fields.ToRecord(); continue; }
            var (winner, rivals) = overrides.Pick(others, c => c.Plugin);
            // A partial copy holds only what it changes: what it leaves out comes from the copies before it.
            // Those are put in load order by the same rule: the winner of the ones left comes last each time.
            var inOrder = new List<(string Plugin, bool Partial, ShipFields Fields)>();
            while (others.Count > 0)
            {
                inOrder.Insert(0, overrides.Pick(others, c => c.Plugin).Winner);
                others.Remove(inOrder[0]);
            }
            var fields = own.Fields;
            foreach (var c in inOrder)
                fields = !c.Partial ? c.Fields : fields == null ? null : c.Fields.Over(fields);
            if (fields == null) continue;   // only partial copies are left: the record they change isn't there
            shipRecords[key] = fields.ToRecord() with { ChangedBy = winner.Plugin, MayAlsoWin = rivals };
        }
        Log?.Invoke($"ship parts and weapons: {scanned} plugin(s) read, {copies.Keys.Count(k => shipRecords[k] != null)} of {want.Count} record(s) found, {clock.ElapsedMilliseconds} ms");

        static bool IsOwn(string plugin, FormKey key) => plugin.Equals(key.Plugin, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The fields one copy of a record holds; null for one it leaves out.</summary>
    sealed record ShipFields(string Signature, Dictionary<FormKey, float>? Values, Dictionary<FormKey, FormKey>? Links, HashSet<FormKey>? Keywords,
                             int CurveValues, WeaponNumbers Weapon, Dictionary<FormKey, uint>? DamageTypes)
    {
        public ShipFields Over(ShipFields b) => this with
        {
            Values = Values ?? b.Values, CurveValues = Values != null ? CurveValues : b.CurveValues,
            Links = Links ?? b.Links, Keywords = Keywords ?? b.Keywords, DamageTypes = DamageTypes ?? b.DamageTypes,
            Weapon = new WeaponNumbers(Weapon.Damage ?? b.Weapon.Damage, Weapon.MinRange ?? b.Weapon.MinRange, Weapon.MaxRange ?? b.Weapon.MaxRange,
                Weapon.OutOfRangeMult ?? b.Weapon.OutOfRangeMult, Weapon.CritMult ?? b.Weapon.CritMult, Weapon.Magazine ?? b.Weapon.Magazine,
                Weapon.FiringType ?? b.Weapon.FiringType, Weapon.BurstCount ?? b.Weapon.BurstCount, Weapon.ShotsPerSecond ?? b.Weapon.ShotsPerSecond,
                Weapon.BurstDelay ?? b.Weapon.BurstDelay, Weapon.RechargeTime ?? b.Weapon.RechargeTime, Weapon.RechargeDelay ?? b.Weapon.RechargeDelay,
                new Dictionary<FormKey, uint>()),
        };

        public ShipRecord ToRecord() => new(Signature, Values ?? [], Links ?? [], Keywords ?? [], CurveValues,
            Weapon with { DamageTypes = DamageTypes ?? [] });
    }

    /// <summary>One pass over the plugin's GBFM and WEAP groups: adds its copy of each wanted record, its own or an override.</summary>
    void ScanShipRecords(string plugin, PluginInfo info, HashSet<FormKey> want, Dictionary<FormKey, List<(string, bool, ShipFields)>> copies)
    {
        using var fs = new FileStream(PluginPath(plugin), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        long len = fs.Length, pos = info.FirstGroup, groupsEnd = 0;
        var h = new byte[24];
        while (pos + 24 <= len)
        {
            fs.Position = pos;
            fs.ReadExactly(h);
            uint size = BitConverter.ToUInt32(h, 4);
            string sig = Encoding.ASCII.GetString(h, 0, 4);
            if (sig == "GRUP")
            {
                if (size < 24) throw new InvalidDataException($"group at 0x{pos:X} has size {size}");
                groupsEnd = Math.Max(groupsEnd, pos + size);
                // A top-level group (type 0) names the one record type it holds, so any other type is stepped over whole.
                bool skip = BitConverter.ToUInt32(h, 12) == 0 && Encoding.ASCII.GetString(h, 8, 4) is not ("GBFM" or "WEAP");
                pos += skip ? size : 24;
                continue;
            }
            long next = pos + 24 + size;
            if (next > len) throw new InvalidDataException($"record at 0x{pos:X} runs past the end of the file");
            if (sig is "GBFM" or "WEAP" && Owner(plugin, info, BitConverter.ToUInt32(h, 12)) is { } o && want.Contains(new FormKey(o.Plugin, o.Local)))
            {
                var data = new byte[size];
                fs.ReadExactly(data);
                uint flags = BitConverter.ToUInt32(h, 8);
                if (Inflate(plugin, sig, flags, data) is { } plain)
                {
                    var key = new FormKey(o.Plugin, o.Local);
                    if (!copies.TryGetValue(key, out var list)) copies[key] = list = [];
                    list.Add((plugin, (flags & 0x4000) != 0, FieldsOf(plugin, info, sig, plain)));
                }
            }
            pos = next;
        }
        CheckEnd(Math.Min(pos, len), len, groupsEnd);
    }

    /// <summary>Record layout: public plugin docs (xEdit, Mutagen). A GBFM record is a run of components: BFCB holds the
    /// component's name and BFCE closes it. The weapon fields sit at fixed places in the WEAP subrecords.</summary>
    static ShipFields FieldsOf(string plugin, PluginInfo info, string sig, byte[] d)
    {
        Dictionary<FormKey, float>? values = null;
        Dictionary<FormKey, FormKey>? links = null;
        HashSet<FormKey>? keywords = null;
        Dictionary<FormKey, uint>? types = null;
        var w = new WeaponNumbers(null, null, null, null, null, null, null, null, null, null, null, null, new Dictionary<FormKey, uint>());
        int curves = 0;
        string component = "";
        FormKey? keyword = null;
        FormKey? Key(int at) => Owner(plugin, info, BitConverter.ToUInt32(d, at)) is { } o ? new FormKey(o.Plugin, o.Local) : null;
        float F(int at) => BitConverter.ToSingle(d, at);
        foreach (var (type, at, len) in Subrecords(d))
        {
            if (type == "BFCB") component = ZString(d, at, len);
            else if (type == "BFCE") component = "";
            else if (type == "PRPS" && component == "BGSPropertySheet_Component")
            {
                values ??= [];
                for (int p = at; p + 12 <= at + len; p += 12)
                {
                    if (Key(p) is not { } value) continue;
                    values[value] = F(p + 4);
                    if (BitConverter.ToUInt32(d, p + 8) != 0) curves++;
                }
            }
            else if (type == "FLKW" && len >= 4 && component == "BGSFormLinkData_Component") keyword = Key(at);
            else if (type == "FLFM" && len >= 4 && component == "BGSFormLinkData_Component")
            {
                if (keyword is { } k && Key(at) is { } linked) (links ??= [])[k] = linked;
                keyword = null;
            }
            // A weapon holds its keywords outside any component.
            else if (type == "KWDA" && (component == "BGSKeywordForm_Component" || sig == "WEAP" && component.Length == 0))
            {
                keywords ??= [];
                for (int p = at; p + 4 <= at + len; p += 4) if (Key(p) is { } k) keywords.Add(k);
            }
            else if (sig != "WEAP") continue;
            else if (type == "WAM2" && len >= 8) w = w with { Magazine = BitConverter.ToUInt32(d, at + 4) };
            else if (type == "WDMG" && len >= 20)
                w = w with { Damage = F(at), MinRange = F(at + 4), MaxRange = F(at + 8), OutOfRangeMult = F(at + 12), CritMult = F(at + 16) };
            else if (type == "DAMA")
            {
                types ??= [];
                for (int p = at; p + 12 <= at + len; p += 12) if (Key(p) is { } t) types[t] = BitConverter.ToUInt32(d, p + 4);
            }
            else if (type == "WFIR" && len >= 45)
                w = w with { FiringType = d[at], BurstCount = d[at + 1], ShotsPerSecond = F(at + 21), BurstDelay = F(at + 41) };
            else if (type == "QNAM" && len >= 12) w = w with { RechargeTime = F(at + 4), RechargeDelay = F(at + 8) };
        }
        return new ShipFields(sig, values, links, keywords, curves, w, types);
    }
}
