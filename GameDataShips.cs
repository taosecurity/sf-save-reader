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

/// <summary>One effect of an enchantment (ENCH), as an equipment module of a ship links to one.</summary>
/// <param name="Effect">The magic effect record (MGEF), which says what is changed.</param>
/// <param name="Percent">The size is a part of the whole (0.2 is 20%), not a number to add.</param>
/// <param name="Plain">Nothing else decides about it: it has a size that can be used, no duration, no condition, and no field this reader doesn't know.</param>
public sealed record EnchantmentEffect(FormKey Effect, float Size, bool Percent, bool Plain);

/// <summary>What a magic effect (MGEF) changes.</summary>
/// <param name="Plain">It changes a value (archetype 0 or 34) of the ship itself all the time, and nothing resists or scales it.</param>
/// <param name="Value">The actor value it changes; null for none.</param>
/// <param name="Group">Of the effects with the same group, only the strongest counts; null when it is in none.</param>
/// <param name="Lowers">It takes away instead of adding.</param>
/// <param name="NoSize">The size of its enchantment doesn't count.</param>
public sealed record MagicEffect(bool Plain, FormKey? Value, FormKey? Group, bool Lowers, bool NoSize);

/// <summary>A game setting (GMST) as the plugins leave it.</summary>
/// <param name="Plugin">The plugin the value comes from.</param>
/// <param name="MayAlsoWin">Other plugins whose value may win instead (<see cref="PluginRecord.PlacedMayAlsoWin"/>).</param>
public sealed record GameSetting(float Value, string Plugin, IReadOnlyList<string> MayAlsoWin);

/// <summary>The fields of a record that a ship's statistics need: a ship part (GBFM), a weapon (WEAP), and what they and
/// the ship builder's rules point to (ENCH, MGEF, FLST), and what puts a part into the ship builder's menu (COBJ).</summary>
/// <param name="Values">The property sheet: actor value and number.</param>
/// <param name="Links">The linked forms by their keyword.</param>
/// <param name="Unusable">It has a number that this reader can't use: one that names a curve table, or isn't finite (damage).</param>
public sealed record ShipRecord(string Signature, IReadOnlyDictionary<FormKey, float> Values, IReadOnlyDictionary<FormKey, FormKey> Links,
                                IReadOnlySet<FormKey> Keywords, bool Unusable, WeaponNumbers Weapon)
{
    /// <summary>The plugin with the winning override; empty when nothing overrides the record. The override need not change
    /// any of these fields, and what a partial one leaves out comes from the copies before it.</summary>
    public string ChangedBy { get; init; } = "";
    /// <summary>Other plugins whose override may win instead (<see cref="PluginRecord.PlacedMayAlsoWin"/>).</summary>
    public IReadOnlyList<string> MayAlsoWin { get; init; } = [];
    /// <summary>The forms of a form list (FLST), or the recipe filters of a constructible object (COBJ).</summary>
    public IReadOnlyList<FormKey> Forms { get; init; } = [];
    /// <summary>What a constructible object (COBJ) makes: a part, or a list of parts that are variants of one another.</summary>
    public FormKey? Makes { get; init; }
    /// <summary>The effects of an enchantment (ENCH).</summary>
    public IReadOnlyList<EnchantmentEffect> Effects { get; init; } = [];
    /// <summary>False for an enchantment (ENCH) that something sets off or that works on something else than the ship, and for a
    /// magic effect (MGEF) with a condition.</summary>
    public bool Always { get; init; } = true;
    /// <summary>What a magic effect (MGEF) changes; null for another record, or one this reader can't read.</summary>
    public MagicEffect? Magic { get; init; }
    /// <summary>What a GBFM record holds as a whole ship. A ship part's is null or has no parts; null for another record.</summary>
    public ShipBase? Ship { get; init; }
}

public sealed partial class GameData
{
    readonly Dictionary<FormKey, ShipRecord?> shipRecords = [];

    static readonly HashSet<string> ShipTypes = ["GBFM", "WEAP", "ENCH", "MGEF", "FLST", "COBJ"], WholeShipTypes = ["GBFM", "LVLB"], MenuTypes = ["COBJ", "FLST"], SettingTypes = ["GMST"];

    /// <summary>The fields of a ship part's, a weapon's or another such record after <see cref="LoadShipRecords"/>; null when it wasn't found.</summary>
    public ShipRecord? ShipRecordOf(FormKey key) => shipRecords.GetValueOrDefault(key);

    /// <summary>Reads these ship parts (GBFM), weapons (WEAP), enchantments (ENCH), magic effects (MGEF), form lists
    /// (FLST) and constructible objects (COBJ): each plugin's own record, then the winning override of the plugins in <see cref="LoadOrder"/> that are in
    /// the Data folder, by the rule of <see cref="ResolveOverrides"/>. Only those groups of a plugin are read.</summary>
    public void LoadShipRecords(IEnumerable<FormKey> keys) => LoadShipRecords(keys, ShipTypes);

    void LoadShipRecords(IEnumerable<FormKey> keys, HashSet<string> types)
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
                ScanGroups(p, info, types, want.Contains, (sig, key, flags, plain) =>
                {
                    if (!copies.TryGetValue(key, out var list)) copies[key] = list = [];
                    list.Add((p, (flags & 0x4000) != 0, FieldsOf(p, info, sig, plain)));
                });
            }
            catch (Exception e) when (IsDamage(e)) { Warn($"{p}: can't read all of its records for the ship's statistics ({e.Message})"); }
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
        Log?.Invoke($"ship statistics: {scanned} plugin(s) read, {copies.Keys.Count(k => shipRecords[k] != null)} of {want.Count} record(s) found, {clock.ElapsedMilliseconds} ms");

        static bool IsOwn(string plugin, FormKey key) => plugin.Equals(key.Plugin, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The categories these parts have in the ship builder's menu: the first recipe filter of each record (COBJ) that
    /// makes the part, by itself or in a list of variants. A part that nothing makes isn't in the result.</summary>
    public ILookup<FormKey, FormKey> LoadBuilderCategories(IReadOnlySet<FormKey> parts)
    {
        var makers = new List<(FormKey Key, FormKey Makes)>();
        var lists = new HashSet<FormKey>();
        var scanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var origins = parts.Select(k => k.Plugin).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A plugin names a form only when the form is its own or its master's. So the lists with a part are in the plugins that
        // can name the part, and what makes such a list is in those that can name the list: it can be another mod's or the game's.
        ScanThoseNaming(origins);
        ScanThoseNaming(lists.Select(k => k.Plugin).ToHashSet(StringComparer.OrdinalIgnoreCase));
        // Any copy of a record can bring a part in. Which copy counts is decided below, by LoadShipRecords.
        void ScanThoseNaming(HashSet<string> owners)
        {
            foreach (var p in (LoadOrder ?? []).Select(x => x.Name).Concat(owners).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (scanned.Contains(p) || !HasPlugin(p)) continue;
                try
                {
                    if (!owners.Contains(p) && !owners.Overlaps(ReadHeader(PluginPath(p)).Masters) || Info(p) is not { } info) continue;
                    scanned.Add(p);
                    ScanGroups(p, info, MenuTypes, _ => true, (sig, key, _, plain) =>
                    {
                        var fields = FieldsOf(p, info, sig, plain);
                        if (fields.Makes is { } made) makers.Add((key, made));
                        else if (sig == "FLST" && fields.Forms?.Any(parts.Contains) == true) lists.Add(key);
                    });
                }
                catch (Exception e) when (IsDamage(e)) { scanned.Add(p); Warn($"{p}: can't read all of its records for the ship builder's menu ({e.Message})"); }
            }
        }
        var wanted = makers.Where(m => parts.Contains(m.Makes) || lists.Contains(m.Makes)).Select(m => m.Key).ToHashSet();
        LoadShipRecords(wanted.Concat(lists));
        return wanted.Select(ShipRecordOf).OfType<ShipRecord>().Where(r => r.Makes != null && r.Forms.Count > 0)
            .SelectMany(r => (lists.Contains(r.Makes!.Value) ? ShipRecordOf(r.Makes.Value)?.Forms ?? [] : [r.Makes.Value]).Where(parts.Contains).Select(part => (part, Category: r.Forms[0])))
            .Distinct().ToLookup(x => x.part, x => x.Category);
    }

    /// <summary>The game settings (GMST) with these names. The game knows a setting by its
    /// name, so a plugin can also change one with a record of its own; the winner is the one the plugins of
    /// <see cref="LoadOrder"/> decide, as for an override. A setting that no plugin holds is left out.</summary>
    public IReadOnlyDictionary<string, GameSetting> LoadSettings(IReadOnlySet<string> names)
    {
        const string game = "Starfield.esm";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var order = (LoadOrder ?? []).Select(x => x.Name).ToList();
        var overrides = new OverrideOrder(LoadOrder ?? []);
        var copies = new Dictionary<string, List<(string Plugin, float Value)>>(StringComparer.OrdinalIgnoreCase);
        int scanned = 0;
        foreach (var p in order.Prepend(game).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!HasPlugin(p)) continue;
            try
            {
                overrides.Masters[p.ToLowerInvariant()] = ReadHeader(PluginPath(p)).Masters.Select(m => m.ToLowerInvariant()).ToHashSet();
                scanned++;
                ScanGroups(p, null, SettingTypes, _ => true, (_, _, _, plain) =>
                {
                    string name = "";
                    float? value = null;
                    foreach (var (type, at, len) in Subrecords(plain))
                        if (type == "EDID") name = ZString(plain, at, len);
                        else if (type == "DATA" && len >= 4) value = BitConverter.ToSingle(plain, at);
                    if (value is not float v || !names.Contains(name)) return;
                    if (!copies.TryGetValue(name, out var list)) copies[name] = list = [];
                    list.Add((p, v));
                });
            }
            catch (Exception e) when (IsDamage(e)) { Warn($"{p}: can't read its game settings ({e.Message})"); }
        }
        Log?.Invoke($"game settings: {scanned} plugin(s) read, {copies.Count} of {names.Count} setting(s) found, {clock.ElapsedMilliseconds} ms");
        return copies.ToDictionary(c => c.Key, c =>
        {
            var ((plugin, value), rivals) = overrides.Pick(c.Value, x => x.Plugin);
            return new GameSetting(value, plugin, rivals);
        }, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The fields one copy of a record holds; null for one it leaves out.</summary>
    sealed record ShipFields(string Signature, Dictionary<FormKey, float>? Values, Dictionary<FormKey, FormKey>? Links, HashSet<FormKey>? Keywords,
                             bool Unusable, WeaponNumbers Weapon, Dictionary<FormKey, uint>? DamageTypes,
                             List<FormKey>? Forms, FormKey? Makes, List<EnchantmentEffect>? Effects, MagicEffect? Magic, bool? Always,
                             ShipBaseFields? Ship)
    {
        public ShipFields Over(ShipFields b) => this with
        {
            Values = Values ?? b.Values, Unusable = Unusable || Values == null && b.Unusable, Always = Always ?? b.Always,
            Links = Links ?? b.Links, Keywords = Keywords ?? b.Keywords, DamageTypes = DamageTypes ?? b.DamageTypes,
            Forms = Forms ?? b.Forms, Makes = Makes ?? b.Makes, Effects = Effects ?? b.Effects, Magic = Magic ?? b.Magic,
            Ship = Ship == null ? b.Ship : b.Ship == null ? Ship : Ship.Over(b.Ship),
            Weapon = new WeaponNumbers(Weapon.Damage ?? b.Weapon.Damage, Weapon.MinRange ?? b.Weapon.MinRange, Weapon.MaxRange ?? b.Weapon.MaxRange,
                Weapon.OutOfRangeMult ?? b.Weapon.OutOfRangeMult, Weapon.CritMult ?? b.Weapon.CritMult, Weapon.Magazine ?? b.Weapon.Magazine,
                Weapon.FiringType ?? b.Weapon.FiringType, Weapon.BurstCount ?? b.Weapon.BurstCount, Weapon.ShotsPerSecond ?? b.Weapon.ShotsPerSecond,
                Weapon.BurstDelay ?? b.Weapon.BurstDelay, Weapon.RechargeTime ?? b.Weapon.RechargeTime, Weapon.RechargeDelay ?? b.Weapon.RechargeDelay,
                new Dictionary<FormKey, uint>()),
        };

        public ShipRecord ToRecord() => new(Signature, Values ?? [], Links ?? [], Keywords ?? [], Unusable,
            Weapon with { DamageTypes = DamageTypes ?? [] }) { Forms = Forms ?? [], Makes = Makes, Effects = Effects ?? [], Magic = Magic, Always = Always ?? true, Ship = Ship?.ToBase() };
    }

    /// <summary>One pass over the plugin's top-level groups of these record types: hands over each wanted record, its own
    /// or an override, with its type, form, flags and data. Without
    /// <paramref name="info"/> the forms aren't worked out, for records that are found by their name.</summary>
    void ScanGroups(string plugin, PluginInfo? info, HashSet<string> types, Func<FormKey, bool> want, Action<string, FormKey, uint, byte[]> found)
    {
        using var fs = new FileStream(PluginPath(plugin), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        long len = fs.Length, pos = info?.FirstGroup ?? ReadHeader(PluginPath(plugin)).End, groupsEnd = 0;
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
                bool skip = BitConverter.ToUInt32(h, 12) == 0 && !types.Contains(Encoding.ASCII.GetString(h, 8, 4));
                pos += skip ? size : 24;
                continue;
            }
            long next = pos + 24 + size;
            if (next > len) throw new InvalidDataException($"record at 0x{pos:X} runs past the end of the file");
            if (types.Contains(sig) && (info == null ? (plugin, 0) : Owner(plugin, info, BitConverter.ToUInt32(h, 12))) is { } o && want(new FormKey(o.Plugin, o.Local)))
            {
                var data = new byte[size];
                fs.ReadExactly(data);
                uint flags = BitConverter.ToUInt32(h, 8);
                if (Inflate(plugin, sig, flags, data) is { } plain) found(sig, new FormKey(o.Plugin, o.Local), flags, plain);
            }
            pos = next;
        }
        CheckEnd(Math.Min(pos, len), len, groupsEnd);
    }

    /// <summary>Record layout: public plugin docs (xEdit, Mutagen). A GBFM record is a run of components: BFCB holds the
    /// component's name and BFCE closes it. The weapon fields sit at fixed places in the WEAP subrecords, and those of a
    /// magic effect in its DATA subrecord. In an enchantment, EFID starts an effect and the subrecords after it belong to it.</summary>
    ShipFields FieldsOf(string plugin, PluginInfo info, string sig, byte[] d)
    {
        Dictionary<FormKey, float>? values = null;
        Dictionary<FormKey, FormKey>? links = null;
        HashSet<FormKey>? keywords = null;
        Dictionary<FormKey, uint>? types = null;
        List<FormKey>? forms = null;
        FormKey? makes = null;
        List<EnchantmentEffect>? effects = null;
        MagicEffect? magic = null;
        var w = new WeaponNumbers(null, null, null, null, null, null, null, null, null, null, null, null, new Dictionary<FormKey, uint>());
        bool unusable = false;
        bool? always = null;
        ShipBaseFields? ship = null;
        string component = "";
        FormKey? keyword = null;
        FormKey? Key(int at) => Owner(plugin, info, BitConverter.ToUInt32(d, at)) is { } o ? new FormKey(o.Plugin, o.Local) : null;
        float? F(int at, bool curve = false)
        {
            float v = BitConverter.ToSingle(d, at);
            unusable |= curve || !float.IsFinite(v);
            return float.IsFinite(v) ? v : null;
        }
        foreach (var (type, at, len) in Subrecords(d))
        {
            if (type == "BFCB") component = ZString(d, at, len);
            else if (type == "BFCE") component = "";
            if (sig == "GBFM" && type == "FULL" && component == "TESFullName_Component")
            {
                string text = info.Localized ? "" : ZString(d, at, len);
                uint id = info.Localized && len >= 4 ? BitConverter.ToUInt32(d, at) : 0;
                (ship ??= new()).Name = () => WithoutTag(id != 0 ? Lookup(plugin, id) : text);
            }
            else if (sig == "GBFM" && ShipBaseFields.Components.Contains(component)) (ship ??= new()).Read(component, type, d, at, len, Key);
            else if (type is "BFCB" or "BFCE") continue;
            else if (type == "PRPS" && component == "BGSPropertySheet_Component")
            {
                values ??= [];
                for (int p = at; p + 12 <= at + len; p += 12)
                {
                    if (Key(p) is not { } value) continue;
                    if (F(p + 4, curve: BitConverter.ToUInt32(d, p + 8) != 0) is float number) values[value] = number;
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
            else if (sig == "FLST" && type == "LNAM" && len >= 4) { if (Key(at) is { } form) (forms ??= []).Add(form); }
            else if (sig == "COBJ" && type == "CNAM" && len >= 4) makes = Key(at);
            else if (sig == "COBJ" && type == "FNAM")
            {
                forms ??= [];
                for (int p = at; p + 4 <= at + len; p += 4) if (Key(p) is { } filter) forms.Add(filter);
            }
            else if (sig == "ENCH" && type == "ENIT" && len >= 14) always = d[at + 8] == 0 && d[at + 13] == 0;      // cast type constant, target self
            else if (sig == "ENCH" && type == "EFID" && len >= 4) (effects ??= []).Add(new(Key(at) ?? default, 0, false, true));
            else if (sig == "ENCH" && effects != null)
                effects[^1] = type switch
                {
                    "EFIT" when len >= 12 => F(at) is not float size ? effects[^1] with { Plain = false }
                        : effects[^1] with { Size = size, Plain = effects[^1].Plain && BitConverter.ToUInt32(d, at + 8) == 0 },      // the duration
                    "EFIF" when len >= 4 && BitConverter.ToUInt32(d, at) <= 1 => effects[^1] with { Percent = d[at] == 1 },
                    "MUID" => effects[^1],
                    _ => effects[^1] with { Plain = false },      // a condition (CTDA) among them
                };
            else if (sig == "MGEF" && type == "DATA" && len == 136)
            {
                uint flags = BitConverter.ToUInt32(d, at + 106);
                // Archetype at 80, cast type and target at 100, what resists it at 64; the flags let difficulty or power change its size.
                bool plain = BitConverter.ToUInt32(d, at + 80) is 0 or 34 && BitConverter.ToUInt16(d, at + 100) == 0 && BitConverter.ToUInt32(d, at + 64) == 0 && (flags & 0x280000) == 0;
                magic = new(plain, Key(at + 56), Key(at), (flags & 4) != 0, (flags & 0x400) != 0);
            }
            else if (sig == "MGEF" && type == "CTDA") always = false;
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
        return new ShipFields(sig, values, links, keywords, unusable, w, types, forms, makes, effects, magic, always, ship);
    }
}
