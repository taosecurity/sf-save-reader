namespace SfsReader;

/// <summary>How a statistic comes from the parts' numbers.</summary>
public enum StatRule
{
    /// <summary>Every part's number added up.</summary>
    Sum,
    /// <summary>The lowest number of the parts that have one: the ratings of engines, and scan jammers.</summary>
    Lowest,
    /// <summary>The sum cut to a whole number, plus 1.</summary>
    Hull,
    /// <summary>The crew stations or the crew rating, whichever is lower, each cut to a whole number.</summary>
    Crew,
    /// <summary>The cargo and the shielded cargo, each cut to a whole number.</summary>
    TotalCargo,
}

/// <summary>One statistic: its heading, its name in the JSON output and in the text, and its actor value in Starfield.esm.</summary>
public sealed record StatKind(string Heading, string Key, string Label, uint ActorValue, StatRule Rule = StatRule.Sum);

/// <summary>A statistic of one ship. <paramref name="Highest"/> differs from <paramref name="Value"/> only when the lowest
/// number of the parts counts and the parts have different ones, as with an engine rating on a ship with different engines.</summary>
public sealed record StatValue(StatKind Kind, double Value, double Highest);

/// <summary>What the statistics do with an effect of an equipment module.</summary>
public enum EffectUse
{
    Counted,
    /// <summary>The game takes only one module of this kind, and it takes another one.</summary>
    Replaced,
    /// <summary>It isn't in the numbers, because this reader can't tell what the game does with it.</summary>
    NotUnderstood,
}

/// <summary>What an equipment module does to a statistic.</summary>
/// <param name="Statistic">The statistic; null when the module's records don't say or weren't found.</param>
/// <param name="Change">What is added, or with <paramref name="Percent"/> the part of the whole (-0.2 takes away 20%).</param>
public sealed record ModuleEffect(StatKind? Statistic, double Change, bool Percent, EffectUse Use);

/// <summary>An equipment module, which is a part of the ship. <paramref name="Effects"/> holds what it does to the statistics
/// shown, and <paramref name="DoesMore"/> says that it does something that isn't one of them.</summary>
public sealed record EquipmentModule(ShipPart Part, IReadOnlyList<ModuleEffect> Effects, bool DoesMore);

/// <summary>One of a ship's three weapon groups that isn't empty.</summary>
/// <param name="Number">1, 2 or 3.</param>
/// <param name="Part">The part the save binds the group to.</param>
/// <param name="Weapon">The weapon record that part links to; null when the part's record wasn't found or links to none.</param>
/// <param name="Parts">Every part of the ship with that same weapon (only the bound one when the weapon isn't known).</param>
/// <param name="PowerEach">The power one of them uses, or null when they differ or a part doesn't say.</param>
/// <param name="PowerTotal">The power all of them use, or null when a part doesn't say.</param>
/// <param name="Numbers">The weapon record's numbers, or null when it wasn't found. For a missile they hold no damage.</param>
/// <param name="Missile">Whether it fires missiles or torpedoes: their damage is in the record of their explosion, which
/// isn't read, and the small damage in the weapon's own record would mislead.</param>
public sealed record WeaponGroup(int Number, int Part, FormKey? Weapon, IReadOnlyList<int> Parts, double? PowerEach, double? PowerTotal, WeaponNumbers? Numbers, bool Missile);

/// <summary>
/// A ship's statistics from its parts' records, before skills, crew and power settings, the way the game's ship builder works
/// them out: most numbers are added up, of some the lowest counts, and equipment modules change the result. The rules were
/// read from the game's program. They give every number of three ships exported from the game.
/// </summary>
public sealed class ShipStats
{
    const string Game = "Starfield.esm";
    /// <summary>The keywords of a part's link to its weapon, and to the actor value of the power it uses.</summary>
    const uint LinkedWeapon = 0x179DD, LinkedPower = 0x179DE;
    const uint EngineForce = 0xACDC, EnginePower = 0xACDD, ManeuveringThrust = 0xACDE;
    const uint Hull = 0x2D4, Mass = 0xACDB, ReactorPower = 0x1018, GravJumpThrust = 0x2BFAFD, LanderRating = 0x30B58A;
    public const uint ShieldedCargo = 0x2B344, CrewStations = 0x2CC9EA, CrewRating = 0x19080;
    const uint Cargo = 0x2DC;
    /// <summary>The game's lists of the values that are added up and of those where the lowest part's counts.</summary>
    static readonly FormKey SummedList = new(Game, 0xB7EE), LowestList = new(Game, 0x2900AB);
    /// <summary>The game update that brought equipment modules: the keyword of a part's link to its enchantment, and the
    /// actor value every module has.</summary>
    static readonly FormKey LinkedEnchantment = new("SFBGS00D.esm", 0x43B10), IsModule = new("SFBGS00D.esm", 0x8AA92);
    /// <summary>The values whose changes by a module the ship builder counts, and the statistic each is shown as.</summary>
    static readonly IReadOnlyDictionary<uint, uint> ModuleValues = new Dictionary<uint, uint>
    {
        [Hull] = Hull, [Mass] = Mass, [ReactorPower] = ReactorPower, [EnginePower] = EnginePower, [0x1ECCD] = 0x1ECCD, [0x8223] = 0x8223,
        [0x278988] = 0x278988, [0x5BFA8] = 0x24A05F,
    };
    /// <summary>An engine with one of these (its own pitch, roll and yaw acceleration) turns by them, not by its thrust.</summary>
    static readonly uint[] OwnTurnRates = [0x34AFE7, 0x34AFED, 0x398E13, 0x34AFE4, 0x34AFEB, 0x398E12];
    /// <summary>The keyword of a weapon that fires missiles or torpedoes: SpaceshipMissileWeapon of Starfield.esm.</summary>
    const uint MissileWeapon = 0x155C6C;
    /// <summary>The damage types a ship weapon's record names beside its hull damage.</summary>
    public const uint ShieldDamage = 0x1EDE8, EmDamage = 0x23190;

    /// <summary>The statistics shown, in order.</summary>
    public static readonly IReadOnlyList<StatKind> Kinds =
    [
        new("Core", "hull", "hull", Hull, StatRule.Hull),
        new("Core", "mass", "mass", Mass),
        new("Core", "reactorPower", "reactor power", ReactorPower),
        new("Core", "reactorHealth", "reactor health", 0x1EF0CA),
        new("Core", "repairRate", "repair rate", 0x1CAC0),
        new("Defense", "shieldHealth", "shield health", 0x24A05F),
        new("Defense", "shieldRegen", "shield regen in combat", 0x5BFA7),
        new("Defense", "shieldRegenOutOfCombat", "shield regen out of combat", 0x90A9),
        new("Defense", "shieldMaxPower", "shield max power", 0x1ECCD),
        new("Defense", "shieldSystemHealth", "shield system health", 0x1EE8C9),
        new("Defense", "scanJammer", "scan jammer", 0x1AE52C, StatRule.Lowest),
        new("Capacity", "cargo", "cargo", Cargo),
        new("Capacity", "shieldedCargo", "shielded cargo", ShieldedCargo),
        new("Capacity", "totalCargo", "cargo and shielded cargo", Cargo, StatRule.TotalCargo),
        new("Capacity", "fuel", "He-3 fuel", 0x854F),
        new("Capacity", "passengerSlots", "passenger slots", 0x1E7DE),
        new("Capacity", "crew", "crew", CrewStations, StatRule.Crew),
        new("Capacity", "crewStations", "crew stations", CrewStations),
        new("Capacity", "crewRating", "crew rating", CrewRating),
        new("Movement", "topSpeed", "top speed", 0x278988, StatRule.Lowest),
        new("Movement", "reverseSpeed", "reverse speed", 0x278986, StatRule.Lowest),
        new("Movement", "strafeSpeed", "strafe speed", 0x278987, StatRule.Lowest),
        new("Movement", "boostSpeed", "boost speed", 0x1886, StatRule.Lowest),
        new("Movement", "boostFuel", "boost fuel", 0x1885, StatRule.Lowest),
        new("Movement", "boostRecharge", "boost recharge rate", 0x6A256, StatRule.Lowest),
        new("Movement", "engineThrust", "engine thrust", EngineForce),
        new("Movement", "maneuveringThrust", "maneuvering thrust", ManeuveringThrust),
        new("Movement", "strafeForce", "strafe force", 0x2A9542),
        new("Movement", "engineMaxPower", "engine max power", EnginePower),
        new("Movement", "engineHealth", "engine health", 0x1EF0CD),
        new("Movement", "gravJumpThrust", "grav jump thrust", GravJumpThrust),
        new("Movement", "gravDriveMaxPower", "grav drive max power", 0x8223),
        new("Movement", "gravDriveHealth", "grav drive health", 0x1EF0CB),
        new("Movement", "landerThrust", "lander thrust", LanderRating),
    ];

    /// <summary>Categories of the ship builder's menu (<see cref="PartsIn"/>). The game tells a reactor or a grav drive by them: a
    /// mod's hab can add to the reactor power or the grav jump thrust without being one.</summary>
    public const uint ReactorCategory = 0x29C475, GravDriveCategory = 0x29C474, EngineCategory = 0x29C46D, ShieldCategory = 0x29C476;

    /// <summary>The class keywords, lowest first.</summary>
    static readonly (string Class, uint Keyword)[] Classes = [("A", 0x26FE57), ("B", 0x26FE56), ("C", 0x26FE55), ("M", 0x26FE54)];

    readonly List<(ShipPart Part, ShipRecord Record)> parts = [];
    readonly HashSet<FormKey> summed, lowest;
    readonly ILookup<FormKey, FormKey> categories;

    /// <summary>The reactor's class (A, B, C or M), which is the ship's in the game; null when it has none. Without a reactor,
    /// the highest class of the parts, or null when none has one.</summary>
    public string? Class { get; }
    public bool HasReactor { get; }
    /// <summary>The ship's equipment modules, in the order of its parts.</summary>
    public IReadOnlyList<EquipmentModule> Modules { get; }
    /// <summary>Why the jump range, the mobility or the landing check isn't known (it is null then), by its name in the JSON output.</summary>
    public IReadOnlyDictionary<string, string> Missing => missing;
    readonly Dictionary<string, string> missing = [];
    public JumpRange? Jump { get; }
    public Mobility? Mobility { get; }
    public Landing? Landing { get; }
    /// <summary>The settings of the ship builder that a plugin other than the game's own sets.</summary>
    public IReadOnlyList<(string Name, GameSetting Setting)> ChangedSettings { get; }
    /// <summary>How many parts are engines.</summary>
    public int Engines { get; }
    public IReadOnlyList<WeaponGroup> Weapons { get; }
    /// <summary>The parts whose record wasn't found: every number leaves them out.</summary>
    public IReadOnlyList<ShipPart> NotFound { get; }
    /// <summary>The weapons (of <see cref="Weapons"/>) whose record wasn't found.</summary>
    public IReadOnlyList<FormKey> WeaponsNotFound { get; }
    /// <summary>The records behind the statistics that another plugin overrides: parts, weapons, the enchantments and magic
    /// effects of equipment modules, and the game's two lists.</summary>
    public IReadOnlyList<(FormKey Key, ShipRecord Record)> Changed { get; }
    /// <summary>The parts, settings of the ship builder and weapons with a number that can't be used (<see cref="ShipRecord.Unusable"/>).</summary>
    public IReadOnlyList<string> Unusable { get; }

    static FormKey KeyOf(ShipPart p) => new(p.Form.Plugin, p.Form.LocalId);

    /// <summary>The parts that are in this category of the ship builder's menu, in the ship's order.</summary>
    public IReadOnlyList<ShipPart> PartsIn(uint category) => parts.Select(p => p.Part).Where(p => categories[KeyOf(p)].Contains(new(Game, category))).ToList();

    /// <summary>Reads the parts' and their weapons' records from the game's plugins and works out the statistics.</summary>
    public ShipStats(CustomShip ship, GameData game)
    {
        game.LoadShipRecords(ship.Parts.Select(KeyOf).Append(SummedList).Append(LowestList));
        summed = [.. game.ShipRecordOf(SummedList)?.Forms ?? []];
        lowest = [.. game.ShipRecordOf(LowestList)?.Forms ?? []];
        var notFound = new List<ShipPart>();
        foreach (var p in ship.Parts)
            if (game.ShipRecordOf(KeyOf(p)) is { } r) parts.Add((p, r)); else notFound.Add(p);
        NotFound = notFound;
        string? ClassOf(IEnumerable<ShipRecord> records) => Classes.LastOrDefault(c => records.Any(r => r.Keywords.Contains(new(Game, c.Keyword)))).Class;
        categories = game.LoadBuilderCategories(ship.Parts.Select(KeyOf).ToHashSet());
        // The game takes the first reactor of the menu. A ship of another owner can have one that the menu doesn't offer.
        var reactor = PartsIn(ReactorCategory).Take(1).Select(p => game.ShipRecordOf(KeyOf(p))!).ToList();
        if (reactor.Count == 0) reactor = parts.Select(p => p.Record).Where(r => Number(r, ReactorPower) > 0).OrderByDescending(r => Number(r, ReactorPower)).Take(1).ToList();
        HasReactor = reactor.Count > 0;
        Class = ClassOf(HasReactor ? reactor : parts.Select(p => p.Record));
        Engines = parts.Count(IsEngine);

        var byPart = parts.ToDictionary(p => p.Part.Id, p => p.Record);
        // Some plugins spell a master's name in lower case: the save's own spelling is shown.
        string Spelled(string plugin) => game.LoadOrder?.FirstOrDefault(x => x.Name.Equals(plugin, StringComparison.OrdinalIgnoreCase)).Name ?? plugin;
        FormKey? WeaponOf(int part) => byPart.TryGetValue(part, out var r) && r.Links.TryGetValue(new(Game, LinkedWeapon), out var w)
            ? w with { Plugin = Spelled(w.Plugin) } : null;
        double? PowerOf(int part) => byPart.TryGetValue(part, out var r) && r.Links.TryGetValue(new(Game, LinkedPower), out var value)
            && r.Values.TryGetValue(value, out float v) ? v : null;
        var bound = ship.WeaponGroups.Select((part, i) => (Number: i + 1, Part: part)).Where(x => x.Part != null)
            .Select(x => (x.Number, Part: x.Part!.Value, Weapon: WeaponOf(x.Part!.Value))).ToList();
        var enchantments = parts.Select(p => p.Record.Links.TryGetValue(LinkedEnchantment, out var e) ? e : (FormKey?)null).OfType<FormKey>().ToList();
        game.LoadShipRecords(bound.Where(x => x.Weapon != null).Select(x => x.Weapon!.Value).Concat(enchantments));
        var effects = enchantments.SelectMany(e => game.ShipRecordOf(e)?.Effects ?? []).Select(e => e.Effect).ToList();
        game.LoadShipRecords(effects);
        Modules = ModulesOf(game);
        Weapons = bound.Select(x =>
        {
            // A group is every part with the bound part's weapon: fore and aft turrets are different parts with one weapon.
            IReadOnlyList<int> same = x.Weapon == null ? [x.Part] : parts.Where(p => WeaponOf(p.Part.Id) == x.Weapon).Select(p => p.Part.Id).ToList();
            var power = same.Select(PowerOf).ToList();       // two parts with one weapon can use different amounts
            var record = x.Weapon is { } w ? game.ShipRecordOf(w) : null;
            bool missile = record?.Keywords.Contains(new(Game, MissileWeapon)) ?? false;
            var numbers = missile ? record!.Weapon with { Damage = null, DamageTypes = new Dictionary<FormKey, uint>() } : record?.Weapon;
            return new WeaponGroup(x.Number, x.Part, x.Weapon, same, power.Distinct().Count() == 1 ? power[0] : null, power.Contains(null) ? null : power.Sum(), numbers, missile);
        }).ToList();
        WeaponsNotFound = Weapons.Where(w => w.Weapon != null && w.Numbers == null).Select(w => w.Weapon!.Value).Distinct().ToList();
        Changed = ship.Parts.Select(KeyOf).Concat(Weapons.Where(w => w.Weapon != null).Select(w => w.Weapon!.Value))
            .Concat(enchantments).Concat(effects).Append(SummedList).Append(LowestList).Distinct()
            .Select(k => (k, game.ShipRecordOf(k))).Where(x => x.Item2 is { ChangedBy.Length: > 0 }).Select(x => (x.k, x.Item2!)).ToList();

        var settings = game.LoadSettings(ShipBuilder.SettingNames);
        List<string> unusable = [.. parts.Where(p => p.Record.Unusable).Select(p => $"{KeyOf(p.Part)}").Distinct(), .. settings.Where(x => !float.IsFinite(x.Value.Value)).Select(x => x.Key)];
        Unusable = [.. unusable, .. Weapons.Select(w => w.Weapon).OfType<FormKey>().Distinct().Where(w => game.ShipRecordOf(w) is { Unusable: true }).Select(w => $"{w}")];
        var builder = new ShipBuilder(settings);
        ChangedSettings = builder.Changed;
        // Each number has its own reason. The ship builder takes the engines' power and maneuvering thrust and all of the
        // landing check as the parts have them, so what a module does to those doesn't matter.
        string? incomplete = NotFound.Count > 0 ? "a part wasn't found" : unusable.Count > 0 ? "a part or a setting has a number that can't be used" : null;
        string? NotCounted(params uint[] values) => NotUnderstood.Any(x => x.Effect.Statistic is not { } k || values.Contains(k.ActorValue))
            ? "an equipment module has an effect that isn't counted" : null;
        bool Known(string number, string? why) => why == null || !missing.TryAdd(number, why);
        float partsMass = Sum(Mass), mass = (float)WithModules(Mass, partsMass);
        if (Known("jumpRange", incomplete ?? NotCounted(Mass, GravJumpThrust)))
            // A drive that the menu doesn't offer jumps too, but the game doesn't count it when it looks for a second one.
            Jump = builder.Jump(Math.Max(PartsIn(GravDriveCategory).Count, Sum(GravJumpThrust) > 0 ? 1 : 0), Sum(GravJumpThrust), partsMass, mass);
        if (Known("mobility", incomplete ?? NotCounted(Mass) ?? (parts.Any(TurnsByItself) ? "an engine has turning rates of its own, which this reader doesn't work out" : null)))
            Mobility = builder.TurnRate(TurningForce(), mass, HasReactor ? Class : null);
        if (Known("landing", incomplete)) Landing = builder.Lands(Sum(LanderRating), partsMass);
    }

    /// <summary>Each engine's maneuvering thrust times its power, added up.</summary>
    float TurningForce() => parts.Aggregate(0f, (sum, p) => sum + Number(p.Record, ManeuveringThrust) * Number(p.Record, EnginePower));

    /// <summary>The effects of modules that may change a statistic but aren't in it.</summary>
    public IEnumerable<(EquipmentModule Module, ModuleEffect Effect)> NotUnderstood =>
        Modules.SelectMany(m => m.Effects.Where(e => e.Use == EffectUse.NotUnderstood).Select(e => (m, e)));

    /// <summary>Every equipment module with what it does to the statistics.</summary>
    List<EquipmentModule> ModulesOf(GameData game)
    {
        var modules = new List<(ShipPart Part, List<ModuleEffect> Effects)>();
        var doesMore = new HashSet<int>();
        var counted = new Dictionary<(FormKey Group, FormKey Value), (List<ModuleEffect> List, int At)>();
        foreach (var (part, record) in parts)
        {
            bool linked = record.Links.TryGetValue(LinkedEnchantment, out var enchantment);
            if (!linked && !record.Values.ContainsKey(IsModule)) continue;
            var list = new List<ModuleEffect>();
            modules.Add((part, list));
            if (!linked) { doesMore.Add(part.Id); continue; }
            if (game.ShipRecordOf(enchantment) is not { } e) { list.Add(new(null, 0, false, EffectUse.NotUnderstood)); continue; }
            foreach (var x in e.Effects)
            {
                if (game.ShipRecordOf(x.Effect) is not { Magic: { } magic } effect) { list.Add(new(null, 0, false, EffectUse.NotUnderstood)); continue; }
                double change = magic.NoSize ? 0 : magic.Lowers ? -x.Size : x.Size;
                bool ofGame = magic.Value?.Plugin.Equals(Game, StringComparison.OrdinalIgnoreCase) ?? false;
                var value = magic.Value.GetValueOrDefault();
                uint shownAs = ModuleValues.GetValueOrDefault(value.LocalId, value.LocalId);
                if (!ofGame || change == 0 && x.Plain || Kinds.FirstOrDefault(k => k.ActorValue == shownAs && k.Rule != StatRule.Crew) is not { } kind) { doesMore.Add(part.Id); continue; }
                bool understood = e.Always && x.Plain && effect.Always && magic.Plain && ModuleValues.ContainsKey(value.LocalId);
                var use = understood ? EffectUse.Counted : EffectUse.NotUnderstood;
                if (understood && magic.Group is { } group)
                {
                    // Of the effects in one group the game keeps one, and the order of the parts counts. A later one takes the place
                    // of the one before when its number isn't smaller, or when it alone of the two is in percent.
                    if (counted.TryGetValue((group, value), out var o))
                    {
                        var other = o.List[o.At];
                        if (x.Percent && !other.Percent || Math.Abs(other.Change) <= Math.Abs(change)) o.List[o.At] = other with { Use = EffectUse.Replaced };
                        else use = EffectUse.Replaced;
                    }
                    if (use == EffectUse.Counted) counted[(group, value)] = (list, list.Count);
                }
                list.Add(new(kind, change, x.Percent, use));
            }
        }
        return modules.Select(m => new EquipmentModule(m.Part, m.Effects, doesMore.Contains(m.Part.Id))).ToList();
    }

    static float Number(ShipRecord r, uint value) => r.Values.GetValueOrDefault(new(Game, value));

    /// <summary>The numbers of the parts that have one; 0 when none has.</summary>
    List<float> NumbersOf(uint value) => parts.Where(p => p.Record.Values.ContainsKey(new(Game, value))).Select(p => Number(p.Record, value)).DefaultIfEmpty(0).ToList();

    /// <summary>The sum as the game works it out: in floats, one part after the other. It can be a hair off the exact one, which
    /// decides where the game cuts it to a whole number.</summary>
    float Sum(uint value) => NumbersOf(value).Aggregate(0f, (sum, v) => sum + v);

    /// <summary>What the parts give without the modules: their sum, or their lowest and highest number where the lowest counts. The
    /// game's own lists say which, and a mod can change them; for a value in neither, <paramref name="rule"/> decides.</summary>
    (float Value, float Highest) OfParts(uint value, StatRule rule = StatRule.Sum) =>
        lowest.Contains(new(Game, value)) || rule == StatRule.Lowest && !summed.Contains(new(Game, value))
            ? (NumbersOf(value).Min(), NumbersOf(value).Max()) : (Sum(value), Sum(value));

    /// <summary>The same as the whole number the ship builder cuts it to.</summary>
    public double Whole(uint value) => Math.Truncate(OfParts(value).Value);

    /// <summary>A number with what the equipment modules do to it: first what they add, then their percentages, added up. With
    /// <paramref name="cut"/> each step is cut to a whole number, as the ship builder does with the hull.</summary>
    double WithModules(uint value, double number, bool cut = false)
    {
        float added = 0, share = 0;
        foreach (var e in Modules.SelectMany(m => m.Effects).Where(e => e.Use == EffectUse.Counted && e.Statistic!.ActorValue == value))
            if (e.Percent) share += (float)e.Change; else added += (float)e.Change;
        if (!cut) return (share + 1) * ((float)number + added);
        double whole = Math.Truncate(number) + Math.Truncate(added);
        return Math.Truncate((float)whole * share) + whole;
    }

    /// <summary>A float as the decimal number it stands for: 7 digits of it hold, and 4 decimals are shown.</summary>
    public static double Shown(double v) => double.IsInteger(v) || !double.IsFinite(v) ? v : Math.Round((double)(decimal)(float)v, 4);

    /// <summary>False when the numbers of a damaged mod add up to more than a float holds, so that nothing can be shown.</summary>
    public bool Finite => All().All(x => double.IsFinite(x.Value + x.Highest)) && (Landing == null || double.IsFinite(Landing.Rating + Landing.Needed));

    /// <summary>Every statistic of <see cref="Kinds"/> for this ship.</summary>
    public IReadOnlyList<StatValue> All() => Kinds.Select(Get).ToList();

    static bool TurnsByItself((ShipPart Part, ShipRecord Record) p) => OwnTurnRates.Any(v => Number(p.Record, v) != 0);

    /// <summary>An engine has a thrust, or turning rates of its own (the game's class M engines have no thrust value).</summary>
    static bool IsEngine((ShipPart Part, ShipRecord Record) p) => p.Record.Values.ContainsKey(new(Game, EngineForce)) || TurnsByItself(p);

    /// <summary>The ship's number for an actor value of Starfield.esm; 0 when no part sets it.</summary>
    public StatValue Get(StatKind kind)
    {
        double? whole = kind.Rule switch
        {
            StatRule.Crew => Math.Min(Whole(CrewStations), Whole(CrewRating)),
            StatRule.TotalCargo => Whole(Cargo) + Whole(ShieldedCargo),
            StatRule.Hull => WithModules(Hull, Whole(Hull) + (parts.Count > 0 ? 1 : 0), cut: true),
            _ => null,
        };
        if (whole is double n) return new(kind, n, n);
        var (value, highest) = OfParts(kind.ActorValue, kind.Rule);
        return new(kind, Shown(WithModules(kind.ActorValue, value)), Shown(WithModules(kind.ActorValue, highest)));
    }
}
