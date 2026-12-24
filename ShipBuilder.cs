namespace SfsReader;

/// <summary>The jump range before skills.</summary>
/// <param name="GravDrives">How many grav drives the ship has.</param>
/// <param name="LightYears">What the ship itself has, with what its equipment modules do to its mass; 0 without a grav
/// drive, and null with two or more of them or when the ship is too heavy, where only the ship builder's number is known.</param>
/// <param name="InShipBuilder">What the ship builder shows. It leaves out what equipment modules do to the mass, and shows 0
/// with two or more grav drives.</param>
/// <param name="TooHeavy">The ship builder says that the ship is too heavy to grav jump.</param>
public sealed record JumpRange(int GravDrives, int? LightYears, int InShipBuilder, bool TooHeavy);

/// <summary>The ship builder's mobility, 0 to 100. <paramref name="LowBelow"/> is the limit under which it warns about a ship
/// of this reactor class (null without a reactor that has a class), and <paramref name="Low"/> says that the ship is under it.</summary>
public sealed record Mobility(int Value, int? LowBelow, bool Low);

/// <summary>The ship builder's landing check: the landing gear's rating against the rating the mass needs.</summary>
public sealed record Landing(double Rating, double Needed, bool Enough);

/// <summary>
/// The ship builder's formulas, read from the game's program. The jump range was checked against 74 of the game's own ships
/// and the mobility against two; the landing check wasn't compared with the game's screen. The numbers in them are game
/// settings, which a plugin can change: <see cref="GameData.LoadSettings"/> reads them, and the built-in ones stand for the
/// rest. They count in floats, in the game's order, because a result is cut to a whole number at the end.
/// </summary>
public sealed class ShipBuilder(IReadOnlyDictionary<string, GameSetting> found)
{
    /// <summary>The settings the formulas use, with the game's own values.</summary>
    public static readonly IReadOnlyDictionary<string, float> BuiltIn = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
    {
        ["fSpaceshipJumpDistanceMultiplier"] = 2.7f, ["fSpaceshipGravJumpMinDistance"] = 4.6f, ["fSpaceshipGravJumpMaxDistance"] = 9.199f,
        ["fSpaceshipMinAngularAccel"] = 0.25f, ["fSpaceshipMaxAngularAccel"] = 0.78f, ["fRotationalThrusterOffsetFactor"] = 0.5f,
        ["fRotationalThrusterShipLengthOverride"] = 40, ["fRotationalThrusterShipRadiusOverride"] = 10,
        ["fspaceshipBuilderMinMobilityClassA"] = 0.7f, ["fspaceshipBuilderMinMobilityClassB"] = 0.6f,
        ["fspaceshipBuilderMinMobilityClassC"] = 0.45f, ["fspaceshipBuilderMinMobilityClassM"] = 0.35f,
        ["fSpaceshipBuilderLanderRatingMassMult"] = 0.005f,
    };
    public static readonly IReadOnlySet<string> SettingNames = BuiltIn.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The settings distances are in parsecs.</summary>
    const float LightYearsPerParsec = 3.26156f;

    float Setting(string name) => found.TryGetValue(name, out var s) ? s.Value : BuiltIn[name];

    /// <summary>The settings that a plugin gives another value than the game's own.</summary>
    public IReadOnlyList<(string Name, GameSetting Setting)> Changed =>
        BuiltIn.Where(b => found.TryGetValue(b.Key, out var s) && s.Value != (s.GameValue ?? b.Value)
            && !s.Plugin.Equals("Starfield.esm", StringComparison.OrdinalIgnoreCase)).Select(b => (b.Key, found[b.Key])).ToList();

    /// <param name="partsMass">The parts' masses added up.</param>
    /// <param name="mass">The same with what equipment modules do to it.</param>
    public JumpRange Jump(int gravDrives, float thrust, float partsMass, float mass)
    {
        if (gravDrives == 0) return new(0, 0, 0, false);
        if (gravDrives > 1) return new(gravDrives, null, 0, false);
        float min = Setting("fSpaceshipGravJumpMinDistance"), max = Setting("fSpaceshipGravJumpMaxDistance");
        float Range(float m) => m <= 0 ? 0 : Math.Min(max, MathF.Pow(m, -1 / 3f) * thrust * Setting("fSpaceshipJumpDistanceMultiplier"));
        static int LightYears(float range) => (int)(range * LightYearsPerParsec);
        float inBuilder = Range(partsMass);
        // Away from the ship builder, the game never lets the range fall below the lowest one that can jump.
        return new(1, inBuilder < min ? null : LightYears(Math.Max(min, Range(mass))), LightYears(inBuilder), inBuilder < min);
    }

    /// <param name="turningForce">Of each engine, its maneuvering thrust times its power, added up.</param>
    /// <param name="reactorClass">A, B, C or M; null without a reactor that has a class.</param>
    public Mobility TurnRate(float turningForce, float mass, string? reactorClass)
    {
        float min = Setting("fSpaceshipMinAngularAccel"), max = Setting("fSpaceshipMaxAngularAccel");
        float length = Setting("fRotationalThrusterShipLengthOverride"), radius = Setting("fRotationalThrusterShipRadiusOverride");
        float inertia = length * length * mass * (1 / 12f) + radius * radius * mass * 0.25f;
        float rate = inertia <= 0 ? min : length * 0.5f * Setting("fRotationalThrusterOffsetFactor") * (turningForce / inertia);
        float share = max > min ? (Math.Clamp(rate, min, max) - min) / (max - min) : 1;
        float? limit = reactorClass == null ? null : Setting("fspaceshipBuilderMinMobilityClass" + reactorClass);
        return new((int)(share * 100), limit is float l ? (int)MathF.Round(l * 100) : null, share < limit);
    }

    /// <param name="partsMass">The parts' masses added up: this check leaves out what equipment modules do to the mass.</param>
    public Landing Lands(float rating, float partsMass)
    {
        float needed = partsMass * Setting("fSpaceshipBuilderLanderRatingMassMult");
        return new(rating, needed, needed <= rating);
    }
}
