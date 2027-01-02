using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SfsReader;

/// <summary>Writes one ship as a ship file: a small JSON file with its parts, paint, weapon groups and decorations, and
/// nothing that only means something in the save it came from.</summary>
public static class ShipFile
{
    /// <summary>The layout's version.</summary>
    public const int Version = 1;
    public const string Extension = ".ship.json";

    /// <summary>Why this ship can't be written, or null when it can: a part that no plugin holds has no name another
    /// game would know, and leaving it out would leave a hole in the ship.</summary>
    public static string? Problem(CustomShip ship)
    {
        if (ship.Parts.Count == 0) return "its part list is empty";
        int count = ship.Parts.Count(p => !InPlugin(p.Form));
        return count == 0 ? null : $"{count} of its parts are in no plugin the save lists";
    }

    static bool InPlugin(FormRef f) => !f.IsNull && !f.IsCreated && !f.Plugin.StartsWith('?');

    /// <summary>The decorations a ship file can hold: the objects that are still there and whose record names
    /// what they are, as a plugin's form.</summary>
    public static List<ShipObject> Decorations(IEnumerable<ShipObject> objects) => objects.Where(o => !o.Removed && o.Base is { } b && InPlugin(b)).ToList();

    /// <summary>The ship file's text.</summary>
    /// <param name="name">A form's name in the game, or null; null when no names were asked for.</param>
    /// <param name="designer">Who designed the ship, when it isn't known to be the player.</param>
    public static string Text(CustomShip ship, IReadOnlyList<ShipObject> decorations, string gameVersion, string madeBy, Func<FormRef, string?>? name, string? designer = null)
    {
        static string Key(FormRef f) => $"{f.LocalId:X6}:{f.Plugin}";
        return JsonSerializer.Serialize(new
        {
            shipFile = Version, name = ship.Name, designer, madeBy, gameVersion,
            template = InPlugin(ship.Template) ? Key(ship.Template) : null,
            weaponGroups = ship.WeaponGroups,
            parts = ship.Parts.Select(p => new
            {
                id = p.Id, part = Key(p.Form), name = name?.Invoke(p.Form), position = p.Position.ToArray(), rotation = p.Rotation.ToArray(), paint = p.Paint,
            }),
            decorations = decorations.Select(o => new
            {
                item = Key(o.Base!.Value), name = name?.Invoke(o.Base!.Value), placed = o.Decoration,
                position = new[] { o.Position.X, o.Position.Y, o.Position.Z },
                rotation = new[] { o.Position.AngleX ?? 0, o.Position.AngleY ?? 0, o.Position.AngleZ ?? 0 },
                scale = o.Scale,
            }),
            plugins = ship.Parts.Select(p => p.Form.Plugin).Concat(decorations.Select(o => o.Base!.Value.Plugin)).Distinct(StringComparer.OrdinalIgnoreCase),
        }, new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Converters = { new OneLine() } }) + "\n";
    }

    /// <summary>Writes a position, a rotation or a color on one line, so that a person can read the file.</summary>
    sealed class OneLine : JsonConverter<float[]>
    {
        public override float[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, float[] value, JsonSerializerOptions options) =>
            writer.WriteRawValue($"[{string.Join(", ", value.Select(v => JsonSerializer.Serialize(v)))}]");
    }

    /// <summary>A file name for each ship name, in the same order: characters that a file name can't hold on Windows
    /// become _, and a number goes behind a name that is already taken (letter case doesn't count).</summary>
    public static List<string> FileNames(IEnumerable<string> shipNames)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return shipNames.Select(n =>
        {
            string safe = SafeName(n), file = safe;
            for (int i = 2; !taken.Add(file); i++) file = $"{safe} ({i})";
            return file + Extension;
        }).ToList();
    }

    /// <summary>Names Windows keeps for devices, whatever follows the first dot.</summary>
    static readonly HashSet<string> Reserved = new(["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        .. Enumerable.Range(0, 10).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" }), "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"], StringComparer.OrdinalIgnoreCase);

    static string SafeName(string name)
    {
        var sb = new StringBuilder();
        // Whole code points, so a cut never leaves half of one. A ship name's length has no limit in the save.
        foreach (var r in name.EnumerateRunes())
        {
            if (sb.Length >= 80) break;
            string s = r.ToString();
            sb.Append(r.Value == 0xFFFD || "<>:\"/\\|?*".Contains(s) || SafeText.OneLine(s) != s ? "_" : s);
        }
        string safe = sb.ToString().Trim().TrimEnd('.', ' ').TrimStart('.');
        if (safe.Length == 0) return "ship";
        return Reserved.Contains(safe.Split('.')[0].Trim()) ? "_" + safe : safe;
    }
}
