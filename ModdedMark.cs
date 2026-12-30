using System.Text.RegularExpressions;

namespace SfsReader;

/// <summary>What tells whether a save has to do with mods (FORMAT.md, "The file name's modded mark"): the letter M that the game
/// writes into the file name, and the plugins that aren't official.</summary>
public static partial class ModdedMark
{
    /// <summary>The base game, its updates and its DLC (1.16.244): Starfield.esm, the 11 files of the game's own list, and the two
    /// ship files that come with them. Creations aren't here, Bethesda's own included.</summary>
    static readonly HashSet<string> Official = new(StringComparer.OrdinalIgnoreCase)
    {
        "Starfield.esm", "Constellation.esm", "OldMars.esm", "ShatteredSpace.esm", "SFBGS050.esm",
        "SFBGS003.esm", "SFBGS004.esm", "SFBGS006.esm", "SFBGS007.esm", "SFBGS008.esm", "SFBGS00D.esm", "SFBGS047.esm",
        "BlueprintShips-Starfield.esm", "BlueprintShips-SFBGS050.esm",
    };

    // "Save12_33FB8A3D_..." without the mark, "Save12_33FB8A3DM..." with it. The game can write an S in front of it.
    [GeneratedRegex(@"^(?:Save|Autosave|Quicksave|Exitsave)[0-9]+_[0-9A-F]{8}(?:S?(?<mark>M)|S|_)[0-9A-F]*_[0-9]{6,}_[0-9]{14}_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    /// <summary>Whether the file name says that the game counted the session as modded when it made the save; null when the name
    /// isn't one the game gives a save.</summary>
    public static bool? OfFileName(string path) => Name().Match(Path.GetFileName(path)) is { Success: true } m ? m.Groups["mark"].Success : null;

    /// <summary>How many plugins of the list don't come with the game, its updates or its DLC.</summary>
    public static int NotOfficial(IEnumerable<Plugin> plugins) => plugins.Count(p => !Official.Contains(p.Name));
}
