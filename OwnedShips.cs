namespace SfsReader;

/// <summary>One ship from the game's list of the player's ships.</summary>
/// <param name="Form">The ship's reference: a plugin's, or one created during play.</param>
/// <param name="Owned">Whether it is in the list of owned ships (a home ship outside that list isn't).</param>
/// <param name="Base">For a created ship, the template it was made from, when its change record names one
/// (<see cref="BaseObject"/>); null otherwise. A ship a plugin placed has its base in the plugin.</param>
public sealed record OwnedShip(FormRef Form, bool Owned, bool Home, bool PreviousHome, FormRef? Base);

/// <summary>Reads the player's ships from the aliases of the quest that keeps them (FORMAT.md, "The player's ships").</summary>
public static class OwnedShips
{
    /// <summary>The quest SQ_PlayerShip: its plugin and form number.</summary>
    public const string QuestPlugin = "Starfield.esm";
    public const uint QuestLocalId = 0x174A2;
    /// <summary>The quest's alias IDs: HomeShip, PlayerShips (one entry per ship) and PreviousHomeShip.</summary>
    public const uint HomeShip = 16, PlayerShips = 18, PreviousHomeShip = 19;

    /// <summary>The owned ships in the save's order, then a home or previous home ship that isn't among them.</summary>
    /// <param name="inner">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">The save has no record of the quest, or the record holds no aliases or
    /// doesn't decode.</exception>
    public static IReadOnlyList<OwnedShip> Read(byte[] inner, SaveBody body)
    {
        var record = body.Records.FirstOrDefault(r => r.FormType == 8 && r.Form.LocalId == QuestLocalId
                                                      && r.Form.Plugin.Equals(QuestPlugin, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("the save has no record of the quest that lists the player's ships (SQ_PlayerShip)");
        var quest = QuestState.Decode(inner, record);
        if (quest.Aliases == null)
            throw new InvalidDataException("the save's record of the quest that lists the player's ships (SQ_PlayerShip) holds no aliases");

        List<FormRef> Held(uint alias) => quest.Aliases.Where(a => a.Id == alias && !a.Form.IsNull).Select(a => a.Form).ToList();
        List<FormRef> owned = Held(PlayerShips), home = Held(HomeShip), previous = Held(PreviousHomeShip);
        var ships = owned.Concat(home).Concat(previous).DistinctBy(f => f.FormId).ToList();
        var ids = ships.Select(f => f.FormId).ToHashSet();
        var records = body.Records.Where(r => r.FormType == 0 && ids.Contains(r.Form.FormId)).DistinctBy(r => r.Form.FormId)
            .ToDictionary(r => r.Form.FormId);
        bool In(List<FormRef> list, FormRef f) => list.Any(x => x.FormId == f.FormId);
        return ships.Select(f => new OwnedShip(f, In(owned, f), In(home, f), In(previous, f),
            records.TryGetValue(f.FormId, out var r) ? BaseObject.Of(r) : null)).ToList();
    }
}
