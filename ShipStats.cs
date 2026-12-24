namespace SfsReader;

/// <summary>How a statistic comes from the parts' numbers.</summary>
public enum StatRule
{
    /// <summary>Every part's number added up.</summary>
    Sum,
    /// <summary>A rating of an engine model, not added up: the slowest engine's counts.</summary>
    SlowestEngine,
    /// <summary>A rating of an engine model, not added up: the lowest and the highest engine's.</summary>
    EngineRange,
}

/// <summary>One statistic: its heading, its name in the JSON output and in the text, and its actor value in Starfield.esm.</summary>
public sealed record StatKind(string Heading, string Key, string Label, uint ActorValue, StatRule Rule = StatRule.Sum);

/// <summary>A statistic of one ship. <paramref name="Highest"/> differs from <paramref name="Value"/> only for an engine
/// rating on a ship with different engines.</summary>
public sealed record StatValue(StatKind Kind, double Value, double Highest);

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
/// A ship's statistics from its parts' records, before skills, crew and power settings. The rules reproduce every number
/// of three ships exported from the game (sums for all but the engine ratings); those ships had one engine model each, so
/// the rule for the top speed with different engines isn't checked against the game.
/// </summary>
public sealed class ShipStats
{
    const string Game = "Starfield.esm";
    /// <summary>The keywords of a part's link to its weapon, and to the actor value of the power it uses.</summary>
    const uint LinkedWeapon = 0x179DD, LinkedPower = 0x179DE;
    const uint EngineForce = 0xACDC;
    /// <summary>The keyword of a weapon that fires missiles or torpedoes: SpaceshipMissileWeapon of Starfield.esm.</summary>
    const uint MissileWeapon = 0x155C6C;
    /// <summary>The damage types a ship weapon's record names beside its hull damage.</summary>
    public const uint ShieldDamage = 0x1EDE8, EmDamage = 0x23190;

    /// <summary>The statistics shown, in order.</summary>
    public static readonly IReadOnlyList<StatKind> Kinds =
    [
        new("Core", "hull", "hull", 0x2D4),
        new("Core", "mass", "mass", 0xACDB),
        new("Core", "reactorPower", "reactor power", 0x1018),
        new("Core", "reactorHealth", "reactor health", 0x1EF0CA),
        new("Core", "repairRate", "repair rate", 0x1CAC0),
        new("Defense", "shieldHealth", "shield health", 0x24A05F),
        new("Defense", "shieldRegen", "shield regen in combat", 0x5BFA7),
        new("Defense", "shieldRegenOutOfCombat", "shield regen out of combat", 0x90A9),
        new("Defense", "shieldMaxPower", "shield max power", 0x1ECCD),
        new("Defense", "shieldSystemHealth", "shield system health", 0x1EE8C9),
        new("Defense", "scanJammer", "scan jammer", 0x1AE52C),
        new("Capacity", "cargo", "cargo", 0x2DC),
        new("Capacity", "shieldedCargo", "shielded cargo", 0x2B344),
        new("Capacity", "fuel", "He-3 fuel", 0x854F),
        new("Capacity", "passengerSlots", "passenger slots", 0x1E7DE),
        new("Capacity", "crew", "crew", 0x40CE0),
        new("Capacity", "crewStations", "crew stations", 0x2CC9EA),
        new("Capacity", "crewRating", "crew rating", 0x19080),
        new("Movement", "topSpeed", "top speed", 0x278988, StatRule.SlowestEngine),
        new("Movement", "reverseSpeed", "reverse speed", 0x278986, StatRule.EngineRange),
        new("Movement", "strafeSpeed", "strafe speed", 0x278987, StatRule.EngineRange),
        new("Movement", "boostSpeed", "boost speed", 0x1886, StatRule.EngineRange),
        new("Movement", "boostFuel", "boost fuel", 0x1885, StatRule.EngineRange),
        new("Movement", "boostRecharge", "boost recharge rate", 0x6A256, StatRule.EngineRange),
        new("Movement", "engineThrust", "engine thrust", EngineForce),
        new("Movement", "maneuveringThrust", "maneuvering thrust", 0xACDE),
        new("Movement", "strafeForce", "strafe force", 0x2A9542),
        new("Movement", "engineMaxPower", "engine max power", 0xACDD),
        new("Movement", "engineHealth", "engine health", 0x1EF0CD),
        new("Movement", "gravJumpThrust", "grav jump thrust", 0x2BFAFD),
        new("Movement", "gravDriveMaxPower", "grav drive max power", 0x8223),
        new("Movement", "gravDriveHealth", "grav drive health", 0x1EF0CB),
        new("Movement", "landerThrust", "lander thrust", 0x30B58A),
    ];

    /// <summary>The class keywords, lowest first.</summary>
    static readonly (string Class, uint Keyword)[] Classes = [("A", 0x26FE57), ("B", 0x26FE56), ("C", 0x26FE55), ("M", 0x26FE54)];

    readonly List<(ShipPart Part, ShipRecord Record)> parts = [];

    /// <summary>The highest class of the parts (A, B, C or M), or null when none has one.</summary>
    public string? Class { get; }
    /// <summary>How many parts are engines.</summary>
    public int Engines { get; }
    public IReadOnlyList<WeaponGroup> Weapons { get; }
    /// <summary>The parts whose record wasn't found: every number leaves them out.</summary>
    public IReadOnlyList<ShipPart> NotFound { get; }
    /// <summary>The weapons (of <see cref="Weapons"/>) whose record wasn't found.</summary>
    public IReadOnlyList<FormKey> WeaponsNotFound { get; }
    /// <summary>The parts and weapons whose record another plugin overrides.</summary>
    public IReadOnlyList<(FormKey Key, ShipRecord Record)> Changed { get; }
    /// <summary>How many of the parts' numbers name a curve table, which isn't applied.</summary>
    public int CurveValues { get; }

    static FormKey KeyOf(ShipPart p) => new(p.Form.Plugin, p.Form.LocalId);

    /// <summary>Reads the parts' and their weapons' records from the game's plugins and works out the statistics.</summary>
    public ShipStats(CustomShip ship, GameData game)
    {
        game.LoadShipRecords(ship.Parts.Select(KeyOf));
        var notFound = new List<ShipPart>();
        foreach (var p in ship.Parts)
            if (game.ShipRecordOf(KeyOf(p)) is { } r) parts.Add((p, r)); else notFound.Add(p);
        NotFound = notFound;
        Class = Classes.LastOrDefault(c => parts.Any(p => p.Record.Keywords.Contains(new(Game, c.Keyword)))).Class;
        Engines = parts.Count(IsEngine);
        CurveValues = parts.Sum(p => p.Record.CurveValues);

        var byPart = parts.ToDictionary(p => p.Part.Id, p => p.Record);
        // Some plugins spell a master's name in lower case: the save's own spelling is shown.
        string Spelled(string plugin) => game.LoadOrder?.FirstOrDefault(x => x.Name.Equals(plugin, StringComparison.OrdinalIgnoreCase)).Name ?? plugin;
        FormKey? WeaponOf(int part) => byPart.TryGetValue(part, out var r) && r.Links.TryGetValue(new(Game, LinkedWeapon), out var w)
            ? w with { Plugin = Spelled(w.Plugin) } : null;
        double? PowerOf(int part) => byPart.TryGetValue(part, out var r) && r.Links.TryGetValue(new(Game, LinkedPower), out var value)
            && r.Values.TryGetValue(value, out float v) ? v : null;
        var bound = ship.WeaponGroups.Select((part, i) => (Number: i + 1, Part: part)).Where(x => x.Part != null)
            .Select(x => (x.Number, Part: x.Part!.Value, Weapon: WeaponOf(x.Part!.Value))).ToList();
        game.LoadShipRecords(bound.Where(x => x.Weapon != null).Select(x => x.Weapon!.Value));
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
        Changed = ship.Parts.Select(KeyOf).Concat(Weapons.Where(w => w.Weapon != null).Select(w => w.Weapon!.Value)).Distinct()
            .Select(k => (k, game.ShipRecordOf(k))).Where(x => x.Item2 is { ChangedBy.Length: > 0 }).Select(x => (x.k, x.Item2!)).ToList();
    }

    /// <summary>Every statistic of <see cref="Kinds"/> for this ship.</summary>
    public IReadOnlyList<StatValue> All() => Kinds.Select(Get).ToList();

    static bool IsEngine((ShipPart Part, ShipRecord Record) p) => p.Record.Values.ContainsKey(new(Game, EngineForce));

    /// <summary>The ship's number for an actor value of Starfield.esm; 0 when no part sets it.</summary>
    public StatValue Get(StatKind kind)
    {
        var key = new FormKey(Game, kind.ActorValue);
        var set = parts.Where(p => (kind.Rule == StatRule.Sum || IsEngine(p)) && p.Record.Values.ContainsKey(key))
            .Select(p => (double)p.Record.Values[key]).ToList();
        if (set.Count == 0) return new(kind, 0, 0);
        return kind.Rule == StatRule.Sum ? new(kind, set.Sum(), set.Sum()) : new(kind, set.Min(), set.Max());
    }
}
