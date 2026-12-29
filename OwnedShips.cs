namespace SfsReader;

/// <summary>One ship from the game's or the ship quest's list of the player's ships.</summary>
/// <param name="Form">The ship's reference: a plugin's, or one created during play.</param>
/// <param name="Owned">Whether it is in the game's own list, the one its View Ships menu shows.</param>
/// <param name="InQuestList">Whether the quest SQ_PlayerShip has it in its list of the player's ships; null when the
/// quest's list can't be read. The two lists can differ (FORMAT.md, "The player's ships").</param>
/// <param name="Base">For a created ship, the template it was made from, when its change record names one
/// (<see cref="BaseObject"/>); null otherwise. A ship a plugin placed has its base in the plugin.</param>
public sealed record OwnedShip(FormRef Form, bool Owned, bool? InQuestList, bool Home, bool PreviousHome, FormRef? Base);

/// <summary>Reads the player's ships: the game's own list, and the aliases of the quest that keeps a second one
/// (FORMAT.md, "The player's ships").</summary>
public static class OwnedShips
{
    /// <summary>The quest SQ_PlayerShip: its plugin and form number.</summary>
    public const string QuestPlugin = "Starfield.esm";
    public const uint QuestLocalId = 0x174A2;
    /// <summary>The quest's alias IDs: PlayerShips (one entry per ship) and PreviousHomeShip.</summary>
    public const uint PlayerShips = 18, PreviousHomeShip = 19;
    /// <summary>The player's reference, the owner of the game's list.</summary>
    public const uint Player = 0x14;

    /// <summary>The owned ships in the game's order, then the ships only the quest has: in its list, or as the previous
    /// home ship.</summary>
    /// <param name="inner">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <param name="problems">Gets a line when the quest's list can't be read; the owned ships are still returned.</param>
    /// <exception cref="InvalidDataException">The save has no list of the player's ships, or it doesn't decode.</exception>
    public static IReadOnlyList<OwnedShip> Read(byte[] inner, SaveGame g, SaveBody body, List<string> problems)
    {
        var (home, owned) = CustomShips.ReadFleet(inner, g, body, Player);
        List<FormRef>? quest = null, previous = null;
        try { (quest, previous) = QuestLists(inner, body); }
        catch (InvalidDataException e) { problems.Add($"the ship quest's list can't be read, so a ship that only the quest has isn't shown: {e.Message}"); }

        var ships = owned.Append(home).Concat(quest ?? []).Concat(previous ?? []).Where(f => !f.IsNull).DistinctBy(f => f.FormId).ToList();
        var ids = ships.Select(f => f.FormId).ToHashSet();
        var records = body.Records.Where(r => r.FormType == 0 && ids.Contains(r.Form.FormId)).DistinctBy(r => r.Form.FormId)
            .ToDictionary(r => r.Form.FormId);
        bool In(List<FormRef> list, FormRef f) => list.Any(x => x.FormId == f.FormId);
        return ships.Select(f => new OwnedShip(f, In(owned, f), quest == null ? null : In(quest, f), f.FormId == home.FormId, previous != null && In(previous, f),
            records.TryGetValue(f.FormId, out var r) ? BaseObject.Of(r) : null)).ToList();
    }

    static (List<FormRef> Ships, List<FormRef> Previous) QuestLists(byte[] inner, SaveBody body)
    {
        var record = body.Records.FirstOrDefault(r => r.FormType == 8 && r.Form.LocalId == QuestLocalId
                                                      && r.Form.Plugin.Equals(QuestPlugin, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("the save has no record of the quest SQ_PlayerShip");
        var aliases = QuestState.Decode(inner, record).Aliases
            ?? throw new InvalidDataException("the save's record of the quest SQ_PlayerShip holds no aliases");
        List<FormRef> Held(uint alias) => aliases.Where(a => a.Id == alias && !a.Form.IsNull).Select(a => a.Form).ToList();
        return (Held(PlayerShips), Held(PreviousHomeShip));
    }
}
