using System.IO.Compression;
using System.Text;

namespace SfsReader;

/// <summary>A plugin's own record, found by <see cref="GameData"/>.</summary>
/// <param name="Plugin">The plugin file name, as asked for.</param>
/// <param name="LocalId">The form number inside the plugin (as in <see cref="FormRef.LocalId"/>).</param>
/// <param name="FileFormId">The form ID as written in the plugin's record header.</param>
/// <param name="Signature">Record type, for example QUST.</param>
/// <param name="BasePlugin">For a placed reference (a NAME subrecord: REFR, ACHR and the other placed types), the
/// plugin of its base object; empty otherwise.</param>
/// <param name="BaseLocalId">The base object's form number in <paramref name="BasePlugin"/>.</param>
/// <param name="Placed">For a placed reference, where the plugin puts it (its DATA subrecord); null otherwise.</param>
/// <param name="PlacedFrom">Empty when <paramref name="Placed"/> is where the plugin itself places the reference;
/// otherwise the name of the later plugin whose override of the reference wins in the load order
/// (<see cref="GameData.ResolveOverrides"/>).</param>
public sealed record PluginRecord(string Plugin, uint LocalId, uint FileFormId, string Signature, string EditorId, string Name,
                                  string BasePlugin = "", uint BaseLocalId = 0, Placement? Placed = null, string PlacedFrom = "")
{
    /// <summary>Other overriders that may win instead of <see cref="PlacedFrom"/>: unrelated to it and of another kind
    /// (full, light or medium), so the save's plugin list can't order them. Empty when the winner is certain.</summary>
    public IReadOnlyList<string> PlacedMayAlsoWin { get; init; } = [];
}

/// <summary>A placed reference's position and rotation in its plugin: the DATA subrecord, six little-endian floats
/// (x, y, z, then the x, y and z angles in radians; public plugin docs: UESP, xEdit).</summary>
public sealed record Placement(float X, float Y, float Z, float AngleX, float AngleY, float AngleZ);

/// <summary>
/// Looks forms up in the plugins of a Starfield Data folder, read-only. Only a plugin's own records are kept
/// (not its overrides of master records). Plugin layout: public plugin rules (UESP, xEdit, Mutagen): a record header
/// is type, data size, flags, form ID, version control, version (24 bytes); groups are "GRUP" with a 24-byte header;
/// flag 0x40000 means the data is a u32 size and a zlib stream; the TES4 header lists the masters (MAST) and its
/// flags say light (0x100), medium (0x400) and localized (0x80).
/// <para>Form IDs inside a plugin number its masters per kind: full masters by the top byte, medium masters as
/// FD + index (bits 16-23), light masters as FE + index (bits 12-23). An index at or past the number of masters of
/// that kind is the plugin's own record, in any of the three styles (Genesis 8.8.41 has full plugins that number
/// their own records one past their master count, and medium plugins that use the full style).</para>
/// </summary>
/// <param name="dataDir">The game's Data folder.</param>
/// <param name="language">The language of names in localized plugins.</param>
/// <param name="mastersDir">Optional: see <see cref="MastersDir"/>.</param>
public sealed partial class GameData(string dataDir, string language = "en", string? mastersDir = null)
{
    public string DataDir { get; } = dataDir;
    /// <summary>A second folder, looked in only for a plugin's master that <see cref="DataDir"/> lacks, and only to read
    /// that master's header: its kind (full, light or medium) decides how the plugin numbers its own records. No record
    /// or name comes from there. Null = none.</summary>
    public string? MastersDir { get; private set; } = string.IsNullOrWhiteSpace(mastersDir) ? null : mastersDir;
    /// <summary>Finds <see cref="MastersDir"/> when it wasn't given: called once, for the first master that
    /// <see cref="DataDir"/> lacks, so a run that misses none never looks for a second folder. Name is what the
    /// warning about a master in neither folder calls it: its path can hold the user's name. With Dir null, the
    /// warning says that the folder wasn't found; with a null answer, it doesn't mention a second folder.</summary>
    public Func<(string? Dir, string Name)?>? FindMastersDir { get; init; }
    public string Language { get; } = string.IsNullOrWhiteSpace(language) ? "en"
        : IsLanguageCode(language)
            ? language
            : throw new ArgumentException($"--lang \"{language}\" isn't a language code; give one such as en, de or fr");

    /// <summary>Whether this can be a language code in a strings file name (no path characters).</summary>
    public static bool IsLanguageCode(string language) =>
        language.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !language.Contains("..") && !language.Contains('/') && !language.Contains('\\');

    /// <summary>The problems a damaged or hand-made plugin or archive can cause, which skip that file with a warning
    /// instead of stopping the run.</summary>
    static bool IsDamage(Exception e) =>
        e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OverflowException
            or IndexOutOfRangeException;

    /// <summary>The save's plugins in load order: each name and the kind the save files it under (full, light or
    /// medium), as in the save's plugin list. Needed by <see cref="ResolveOverrides"/> and <see cref="LoadShipRecords"/>
    /// (without it a mod's overrides are left out); null = unknown.</summary>
    public IReadOnlyList<(string Name, string Kind)>? LoadOrder { get; set; }

    /// <summary>Whether the folder holds a file with this name, in any spelling (for checks before a GameData exists,
    /// such as "does this folder hold Starfield.esm").</summary>
    public static bool HasFile(string dir, string name)
    {
        if (File.Exists(Path.Combine(dir, name))) return true;
        try
        {
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir)
                .Any(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
    /// <summary>Every problem met while reading the plugins, each text once and with no limit on their number.
    /// <see cref="Load"/> with its default <c>warnMissing</c> adds one for each form number a plugin doesn't have.</summary>
    public List<string> Warnings { get; } = [];
    /// <summary>Optional troubleshooting log (sf-save-reader --verbose / --log): which plugins were scanned, how many
    /// records matched, and where names came from. Null = no logging.</summary>
    public Action<string>? Log { get; set; }

    readonly Dictionary<string, bool> exists = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, PluginInfo?> infos = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Dictionary<uint, PluginRecord?>> asked = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Dictionary<uint, string>?> strings = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> warned = [];

    static bool IsPluginName(string plugin) =>
        !string.IsNullOrEmpty(plugin) && !plugin.StartsWith('?') && plugin.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>Whether the Data folder holds this plugin file.</summary>
    public bool HasPlugin(string plugin)
    {
        if (!IsPluginName(plugin)) return false;
        if (!exists.TryGetValue(plugin, out bool e))
            exists[plugin] = e = FindFile(DataDir, plugin) != null;
        return e;
    }

    // File names matched without regard to case. Windows does this anyway; on Linux (and Proton) the file system is
    // case-sensitive, while a save or a plugin's master list may spell a name differently from the file on disk.
    // Each folder is listed once per GameData: the lookups are a snapshot of the Data folder, so a caller that
    // installs files while it keeps a GameData object should make a new one.
    // One rule for files and for the Strings folder when two names differ only in case (possible on Linux): the exact
    // spelling that was asked for wins; otherwise the first in sorted order, so every run picks the same one. A warning
    // (naming the one actually read) is given only for a name the run looks up, not for every pair in the folder.
    readonly Dictionary<string, Dictionary<string, List<string>>?> listings = new(StringComparer.Ordinal);

    /// <summary>The files of the folder by name without regard to case; each value holds the paths of the files whose
    /// names differ only in case, in sorted order (one path, except for a case twin on Linux).</summary>
    Dictionary<string, List<string>>? Listing(string dir)
    {
        if (listings.TryGetValue(dir, out var l)) return l;
        l = null;
        try
        {
            if (Directory.Exists(dir))
            {
                l = new(StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.EnumerateFiles(dir).OrderBy(f => f, StringComparer.Ordinal))
                {
                    string n = Path.GetFileName(f);
                    if (!l.TryGetValue(n, out var list)) l[n] = list = [];
                    list.Add(f);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            l = null;
            Warn($"{dir}: can't list the folder ({e.Message}); files are found only by their exact name");
        }
        listings[dir] = l;
        return l;
    }

    /// <summary>Picks one of several paths whose names differ only in case: <paramref name="exact"/> when it is one of
    /// them, else the first of the sorted list. <paramref name="warning"/> says which was read, or is null when there is
    /// only one candidate.</summary>
    public static string PickCaseTwin(IReadOnlyList<string> paths, string exact, out string? warning)
    {
        var sorted = paths.OrderBy(p => p, StringComparer.Ordinal).ToList();
        string chosen = sorted.FirstOrDefault(p => p == exact) ?? sorted[0];
        warning = sorted.Count > 1
            ? $"{string.Join(" and ", sorted.Select(Path.GetFileName))} differ only in letter case; reading {Path.GetFileName(chosen)}"
            : null;
        return chosen;
    }

    /// <summary>The file's path in the folder, exact spelling first, then any spelling; null if it isn't there.</summary>
    string? FindFile(string dir, string name)
    {
        string exact = Path.Combine(dir, name);
        // Windows matches any spelling itself, and can't hold two names that differ only in case.
        if (OperatingSystem.IsWindows()) return File.Exists(exact) ? exact : Listing(dir)?.GetValueOrDefault(name)?[0];
        var twins = Listing(dir)?.GetValueOrDefault(name);
        if (twins == null) return File.Exists(exact) ? exact : null;
        string chosen = PickCaseTwin(twins, exact, out var w);
        if (w != null) Warn($"{dir}: {w}");
        return chosen;
    }

    string PluginPath(string plugin) => FindFile(DataDir, plugin) ?? Path.Combine(DataDir, plugin);

    // The loose Strings folder, any spelling ("Strings", "strings"), by the same rule.
    string? stringsDir;
    bool stringsDirLooked;
    string? StringsDir()
    {
        if (stringsDirLooked) return stringsDir;
        stringsDirLooked = true;
        string exact = Path.Combine(DataDir, "Strings");
        if (OperatingSystem.IsWindows()) return stringsDir = Directory.Exists(exact) ? exact : null;
        try
        {
            var twins = Directory.Exists(DataDir)
                ? Directory.EnumerateDirectories(DataDir)
                           .Where(d => string.Equals(Path.GetFileName(d), "Strings", StringComparison.OrdinalIgnoreCase)).ToList()
                : [];
            if (twins.Count == 0) return stringsDir = null;
            stringsDir = PickCaseTwin(twins, exact, out var w);
            if (w != null) Warn($"{DataDir}: folders {w}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stringsDir = null; }
        return stringsDir;
    }

    /// <summary>Reads the plugin's own records with these form numbers (one pass over the file for the ones not
    /// asked for before). With <paramref name="warnMissing"/>, each number the plugin doesn't have is a warning.</summary>
    public void Load(string plugin, IEnumerable<uint> localIds, bool warnMissing = true)
    {
        if (!HasPlugin(plugin)) { Warn($"{plugin}: not in {DataDir}"); return; }
        if (!asked.TryGetValue(plugin, out var known)) asked[plugin] = known = [];
        var want = localIds.Where(id => !known.ContainsKey(id)).ToHashSet();
        if (want.Count == 0) return;
        var info = Info(plugin);
        if (info == null) { foreach (var id in want) known[id] = null; return; }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Scan(plugin, info, want, known);
            Log?.Invoke($"{plugin}: scanned for {want.Count} form(s), found {want.Count(id => known.GetValueOrDefault(id) != null)}, " +
                        $"{clock.ElapsedMilliseconds} ms");
        }
        catch (Exception e) when (IsDamage(e))
        {
            Warn($"{plugin}: can't read its records ({e.Message})");
        }
        foreach (var id in want)
        {
            known.TryAdd(id, null);
            if (known[id] == null && warnMissing) Warn($"{plugin}: no record {id:X}");
        }
    }

    /// <summary>Reads these forms with one pass over each plugin, then the base objects of the placed references
    /// among them, again one pass per plugin (so <see cref="Describe"/> doesn't scan a plugin once per base object).
    /// Forms in plugins that aren't in the Data folder, created forms and empty refs are skipped without a warning.</summary>
    public void LoadMany(IEnumerable<FormRef> forms)
    {
        var list = forms.Where(f => !f.IsNull && !f.IsCreated && HasPlugin(f.Plugin)).ToList();
        foreach (var grp in list.GroupBy(f => f.Plugin, StringComparer.OrdinalIgnoreCase))
            Load(grp.Key, grp.Select(f => f.LocalId).Distinct(), warnMissing: false);
        var bases = list.Select(Get).Where(r => r != null && r.BasePlugin.Length > 0 && HasPlugin(r.BasePlugin))
                        .Select(r => (r!.BasePlugin, r.BaseLocalId));
        foreach (var grp in bases.GroupBy(b => b.BasePlugin, StringComparer.OrdinalIgnoreCase))
            Load(grp.Key, grp.Select(b => b.BaseLocalId).Distinct(), warnMissing: false);
    }

    /// <summary>The plugin's own record for this form, or null (no plugin file, not in it, created, or no form).</summary>
    public PluginRecord? Get(FormRef f)
    {
        if (f.IsNull || f.IsCreated) return null;
        return Get(f.Plugin, f.LocalId);
    }

    /// <summary>"Name  [EditorID]" for a form found in its plugin; "Name" when it has no editor ID and
    /// "(no name)  [EditorID]" when it has no name; empty when the form isn't found or has neither.
    /// A placed reference takes a missing name or editor ID from its base object, and when both have an editor ID
    /// it shows "[RefEditorID -> BaseEditorID]". (Keep this text stable: report tools built on the reader compare it.)</summary>
    public string Describe(FormRef f) => Describe(Get(f));

    /// <summary>The same text for a record already found (empty for null).</summary>
    public string Describe(PluginRecord? r)
    {
        if (r == null) return "";
        string name = r.Name, edid = r.EditorId;
        if (r.BasePlugin.Length > 0 && Get(r.BasePlugin, r.BaseLocalId) is { } b)
        {
            if (name.Length == 0) name = b.Name;
            if (edid.Length == 0) edid = b.EditorId;
            else if (b.EditorId.Length > 0) edid = $"{edid} -> {b.EditorId}";
        }
        return (name.Length > 0, edid.Length > 0) switch
        {
            (true, true) => $"{name}  [{edid}]",
            (true, false) => name,
            (false, true) => $"(no name)  [{edid}]",
            _ => "",
        };
    }

    /// <summary>The plugin's own record with this form number, or null.</summary>
    public PluginRecord? Get(string plugin, uint localId)
    {
        if (!HasPlugin(plugin)) return null;
        if (!asked.TryGetValue(plugin, out var known) || !known.ContainsKey(localId))
        {
            Load(plugin, [localId], warnMissing: false);
            known = asked.GetValueOrDefault(plugin);
        }
        return known?.GetValueOrDefault(localId);
    }

    void Warn(string w)
    {
        if (warned.Add(w)) Warnings.Add(w);
    }

    // ---- plugin header ----

    sealed record PluginInfo(uint Flags, string[] Full, string[] Medium, string[] Light, long FirstGroup)
    {
        public bool Localized => (Flags & 0x80) != 0;
        public int FullMasters => Full.Length;
        public int MediumMasters => Medium.Length;
        public int LightMasters => Light.Length;
    }

    /// <summary>The plugin a form ID written inside <paramref name="plugin"/> belongs to, and its form number.</summary>
    static (string Plugin, uint Local)? Owner(string plugin, PluginInfo info, uint fileFormId)
    {
        if (fileFormId == 0) return null;
        if (OwnLocal(fileFormId, info.FullMasters, info.MediumMasters, info.LightMasters) is uint own) return (plugin, own);
        uint top = fileFormId >> 24;
        // OwnLocal said it isn't the plugin's own, so each index is below its master count. (A form ID that still
        // indexes past a list would be an IndexOutOfRangeException, which Load reports as a warning for that plugin.)
        return top switch
        {
            0xFD => (info.Medium[(fileFormId >> 16) & 0xFF], fileFormId & 0xFFFF),
            0xFE => (info.Light[(fileFormId >> 12) & 0xFFF], fileFormId & 0xFFF),
            0xFF => null,
            _ => (info.Full[top], fileFormId & 0xFFFFFF),
        };
    }

    PluginInfo? Info(string plugin)
    {
        if (infos.TryGetValue(plugin, out var i)) return i;
        infos[plugin] = null;
        try
        {
            var (flags, masters, end) = ReadHeader(PluginPath(plugin));
            List<string> full = [], medium = [], light = [];
            foreach (var m in masters)
            {
                switch (KindOf(m, plugin))
                {
                    case "medium": medium.Add(m); break;
                    case "light": light.Add(m); break;
                    default: full.Add(m); break;
                }
            }
            Log?.Invoke($"{plugin}: {PluginKind(flags)} plugin{((flags & 0x80) != 0 ? ", localized" : "")}, masters " +
                        $"{full.Count} full / {medium.Count} medium / {light.Count} light");
            return infos[plugin] = new PluginInfo(flags, full.ToArray(), medium.ToArray(), light.ToArray(), end);
        }
        catch (Exception e) when (IsDamage(e))
        {
            Warn($"{plugin}: can't read its header ({e.Message})");
            return null;
        }
    }

    /// <summary>"full", "medium" or "light" from the TES4 flags. A master that is neither in the Data folder nor in
    /// <see cref="MastersDir"/> counts as full (with a warning): the game wouldn't load the plugin then anyway.</summary>
    string KindOf(string master, string forPlugin)
    {
        string? path = HasPlugin(master) ? PluginPath(master) : null;
        string from = "";
        if (path == null) LookForMastersDir();
        if (path == null && MastersDir != null && IsPluginName(master) && (path = FindFile(MastersDir, master)) != null)
            from = $" in {MastersDir}";
        if (path == null)
        {
            string second = mastersDirName == null ? "" : MastersDir == null ? $", and {mastersDirName} wasn't found" : $" or {mastersDirName}";
            Warn($"{forPlugin}: master {master} isn't in {DataDir}{second}; counted as a full plugin");
            return "full";
        }
        try
        {
            string kind = PluginKind(ReadHeader(path).Flags);
            if (from.Length > 0) Log?.Invoke($"{forPlugin}: master {master} is only in the second folder: {kind} plugin");
            return kind;
        }
        catch (Exception e) when (IsDamage(e))
        {
            Warn($"{forPlugin}: can't read the header of its master {master}{from} ({e.Message}); counted as a full plugin");
            return "full";
        }
    }

    string? mastersDirName = string.IsNullOrWhiteSpace(mastersDir) ? null : mastersDir;
    bool lookedForMastersDir;
    void LookForMastersDir()
    {
        if (lookedForMastersDir) return;
        lookedForMastersDir = true;
        if (MastersDir == null && FindMastersDir?.Invoke() is var (found, name)) (MastersDir, mastersDirName) = (found, name);
    }

    /// <summary>Plugin kind from the TES4 header flags: medium (0x400), light (0x100) or full.</summary>
    public static string PluginKind(uint flags) => (flags & 0x400) != 0 ? "medium" : (flags & 0x100) != 0 ? "light" : "full";

    static (uint Flags, string[] Masters, long End) ReadHeader(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        var h = new byte[24];
        fs.ReadExactly(h);
        if (Encoding.ASCII.GetString(h, 0, 4) != "TES4")
            throw new InvalidDataException("not a plugin (no TES4 header)");
        uint size = BitConverter.ToUInt32(h, 4), flags = BitConverter.ToUInt32(h, 8);
        if (size > fs.Length - 24) throw new InvalidDataException("TES4 header runs past the end of the file");
        var data = new byte[size];
        fs.ReadExactly(data);
        var masters = new List<string>();
        foreach (var (type, at, len) in Subrecords(data))
            if (type == "MAST") masters.Add(ZString(data, at, len));
        return (flags, masters.ToArray(), 24 + size);
    }

    /// <summary>Is this form ID (as written in the plugin) one of the plugin's own records? Returns its form number.</summary>
    public static uint? OwnLocal(uint fileFormId, int fullMasters, int mediumMasters, int lightMasters)
    {
        uint top = fileFormId >> 24;
        if (top == 0xFD) return ((fileFormId >> 16) & 0xFF) >= mediumMasters ? fileFormId & 0xFFFF : null;
        if (top == 0xFE) return ((fileFormId >> 12) & 0xFFF) >= lightMasters ? fileFormId & 0xFFF : null;
        if (top == 0xFF) return null;
        return top >= fullMasters ? fileFormId & 0xFFFFFF : null;
    }

    // ---- record scan ----

    void Scan(string plugin, PluginInfo info, HashSet<uint> want, Dictionary<uint, PluginRecord?> known)
    {
        string path = PluginPath(plugin);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
        long len = fs.Length, pos = info.FirstGroup, groupsEnd = 0;
        var h = new byte[24];
        int left = want.Count;
        while (pos + 24 <= len && left > 0)
        {
            fs.Position = pos;
            fs.ReadExactly(h);
            uint size = BitConverter.ToUInt32(h, 4);
            if (h[0] == 'G' && h[1] == 'R' && h[2] == 'U' && h[3] == 'P')
            {
                if (size < 24) throw new InvalidDataException($"group at 0x{pos:X} has size {size}");
                groupsEnd = Math.Max(groupsEnd, pos + size);
                pos += 24; // the group's records follow its header
                continue;
            }
            uint rflags = BitConverter.ToUInt32(h, 8), fid = BitConverter.ToUInt32(h, 12);
            long next = pos + 24 + size;
            if (next > len) throw new InvalidDataException($"record at 0x{pos:X} runs past the end of the file");
            if (OwnLocal(fid, info.FullMasters, info.MediumMasters, info.LightMasters) is uint local && want.Contains(local)
                && !known.ContainsKey(local))
            {
                var data = new byte[size];
                fs.ReadExactly(data);
                string sig = Encoding.ASCII.GetString(h, 0, 4);
                var (edid, full, bp, bl, placed) = Names(plugin, info, sig, rflags, data);
                known[local] = new PluginRecord(plugin, local, fid, sig, edid, full, bp, bl, placed);
                left--;
            }
            pos = next;
        }
        if (left > 0) CheckEnd(pos, len, groupsEnd);
    }

    /// <summary>For a pass that read a plugin to its end: throws when the file is cut off there, inside a header or with
    /// the rest of a group missing. A cut between two top-level groups can't be seen. This comes after the pass, not at the
    /// group's header, so that what stands before the cut is still read.</summary>
    /// <param name="pos">Where the pass stopped.</param>
    /// <param name="len">The length of the file.</param>
    /// <param name="groupsEnd">The farthest end that a group's header gives.</param>
    static void CheckEnd(long pos, long len, long groupsEnd)
    {
        if (pos < len) throw new InvalidDataException($"the file is cut off at 0x{len:X}, inside the record or group header at 0x{pos:X}");
        if (groupsEnd > len) throw new InvalidDataException($"the file is cut off at 0x{len:X}, inside a group that ends at 0x{groupsEnd:X}");
    }

    (string EditorId, string Name, string BasePlugin, uint BaseLocal, Placement? Placed) Names(string plugin, PluginInfo info, string sig, uint rflags, byte[] data)
    {
        if (Inflate(plugin, sig, rflags, data) is not { } plain) return ("", "", "", 0, null);
        data = plain;
        string edid = "", name = "";
        uint baseId = 0;
        Placement? where = null;
        bool placed = PlacedTypes.Contains(sig);
        foreach (var (type, at, len) in Subrecords(data))
        {
            if (type == "EDID" && edid.Length == 0) edid = ZString(data, at, len);
            else if (type == "FULL" && name.Length == 0)
                name = info.Localized ? (len >= 4 ? Lookup(plugin, BitConverter.ToUInt32(data, at)) : "") : ZString(data, at, len);
            else if (type == "NAME" && placed && baseId == 0 && len >= 4) baseId = BitConverter.ToUInt32(data, at);
            else if (type == "DATA" && placed && where == null && len >= 24)
                where = new Placement(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8),
                                      BitConverter.ToSingle(data, at + 12), BitConverter.ToSingle(data, at + 16), BitConverter.ToSingle(data, at + 20));
        }
        var owner = baseId == 0 ? null : Owner(plugin, info, baseId);
        return (edid, WithoutTag(name), owner?.Plugin ?? "", owner?.Local ?? 0, where);
    }

    /// <summary>The record's data, decompressed when its flags say so; null (with a warning when it is damaged) when it
    /// can't be read.</summary>
    byte[]? Inflate(string plugin, string sig, uint rflags, byte[] data)
    {
        if ((rflags & 0x40000) == 0) return data;
        if (data.Length < 4) return null;
        int outSize = BitConverter.ToInt32(data, 0);
        if (outSize < 0 || outSize > 256 << 20) return null;
        var outBuf = new byte[outSize];
        try
        {
            using var z = new ZLibStream(new MemoryStream(data, 4, data.Length - 4), CompressionMode.Decompress);
            z.ReadExactly(outBuf);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException)
        {
            Warn($"{plugin}: a compressed {sig} record doesn't decompress ({e.Message})");
            return null;
        }
        return outBuf;
    }

    /// <summary>The position in a placed reference record's DATA subrecord, or null.</summary>
    Placement? PlacementOf(string plugin, string sig, uint rflags, byte[] data)
    {
        if (Inflate(plugin, sig, rflags, data) is not { } plain) return null;
        foreach (var (type, at, len) in Subrecords(plain))
            if (type == "DATA" && len >= 24)
                return new Placement(BitConverter.ToSingle(plain, at), BitConverter.ToSingle(plain, at + 4), BitConverter.ToSingle(plain, at + 8),
                                     BitConverter.ToSingle(plain, at + 12), BitConverter.ToSingle(plain, at + 16), BitConverter.ToSingle(plain, at + 20));
        return null;
    }

    // ---- overrides of placed references ----

    /// <summary>For the placed references among these forms, finds where the winning override puts each one: the
    /// last plugin in <see cref="LoadOrder"/> that overrides the reference and holds a position for it (a plugin that
    /// lists another as a master wins over it whatever their places in the list). After this,
    /// <see cref="Get(FormRef)"/> returns that position in <see cref="PluginRecord.Placed"/> and names the plugin in
    /// <see cref="PluginRecord.PlacedFrom"/>. Only plugins in the Data folder that list the reference's plugin as a
    /// master are read, each in one pass; a reference nobody overrides keeps the plugin's own position. Does nothing
    /// when <see cref="LoadOrder"/> is not set. Call it after <see cref="LoadMany"/>.</summary>
    public void ResolveOverrides(IEnumerable<FormRef> forms)
    {
        if (LoadOrder is not { Count: > 0 } order) return;
        var targets = new Dictionary<(string Plugin, uint Local), PluginRecord>();
        foreach (var f in forms.Where(f => !f.IsNull && !f.IsCreated && HasPlugin(f.Plugin)))
            if (Get(f) is { Placed: not null } r) targets[(r.Plugin.ToLowerInvariant(), r.LocalId)] = r;
        if (targets.Count == 0) return;
        var origins = targets.Keys.Select(k => k.Plugin).ToHashSet();
        var winners = new Dictionary<(string, uint), List<(string Plugin, Placement Where)>>();   // every overrider of a reference, in list order
        var overriders = new OverrideOrder(order);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int scanned = 0;
        foreach (var (p, _) in order)
        {
            if (!HasPlugin(p)) continue;
            // An override lists the plugin it overrides as a master, which also means it loads after it. (The save's
            // plugin list groups full, light and medium plugins, so a position in it can't say that.) Only the master
            // list is read here; the whole header, with its warnings, only for a plugin that overrides something.
            HashSet<string> mine;
            try
            {
                var masters = ReadHeader(PluginPath(p)).Masters.Select(m => m.ToLowerInvariant()).ToHashSet();
                mine = origins.Where(masters.Contains).ToHashSet();
                overriders.Masters[p.ToLowerInvariant()] = masters;
            }
            catch (Exception e) when (IsDamage(e))
            {
                Warn($"{p}: can't read its header, so its overrides are not looked at ({e.Message})");
                continue;
            }
            if (mine.Count == 0 || Info(p) is not { } info) continue;
            try
            {
                ScanOverrides(p, info, mine, targets.Keys, winners);
                scanned++;
            }
            catch (Exception e) when (IsDamage(e))
            {
                Warn($"{p}: can't read its records for overrides ({e.Message})");
            }
        }
        foreach (var (key, list) in winners)
        {
            var (w, rivals) = overriders.Pick(list, c => c.Plugin);
            var r = targets[key];
            asked[r.Plugin][r.LocalId] = r with { Placed = w.Where, PlacedFrom = w.Plugin, PlacedMayAlsoWin = rivals };
        }
        Log?.Invoke($"overrides: {scanned} plugin(s) read, {winners.Count} of {targets.Count} placed reference(s) overridden, {clock.ElapsedMilliseconds} ms");
    }

    /// <summary>Picks the winning override of a form from the save's plugin list and the plugins' master lists.</summary>
    sealed class OverrideOrder
    {
        /// <summary>Each plugin's masters (names in lower case), filled in as the plugins' headers are read.</summary>
        public Dictionary<string, HashSet<string>> Masters { get; } = [];
        readonly Dictionary<string, string> prevSameKind = [];
        readonly Dictionary<(string, string), bool> known = [];

        // The save's list groups full, light and medium plugins, so it orders plugins only within a kind: each plugin
        // loads after the one of its own kind listed before it, and after its masters. The kind is the save's own, not
        // the plugin's header now: a plugin made light or medium since the save is still in the save's full group.
        public OverrideOrder(IReadOnlyList<(string Name, string Kind)> order)
        {
            var lastOfKind = new Dictionary<string, string>();
            foreach (var (p, kind) in order)
            {
                string k = p.ToLowerInvariant();
                if (lastOfKind.TryGetValue(kind, out var prev) && prev != k) prevSameKind[k] = prev;
                lastOfKind[kind] = k;
            }
        }

        bool Before(string a, string b) => known.TryGetValue((a, b), out bool v) ? v : known[(a, b)] = LoadsBefore(a, b, Masters, prevSameKind);

        /// <summary>The winner of these overriders (in the order of the save's list), and the other plugins that may win
        /// instead. Call it when <see cref="Masters"/> is complete.</summary>
        public (T Winner, List<string> Rivals) Pick<T>(List<T> list, Func<T, string> plugin)
        {
            // A plugin that another overrider lists as a master loses to it, whatever their places in the save's list.
            // Of the rest, one that certainly loads before another (through master lists and the order within a kind)
            // loses too. One left wins for certain; with more (unrelated plugins of different kinds) the last in the
            // list is shown and the others are named as possible winners.
            var left = list.Where(c => !list.Any(d => DependsOn(plugin(d).ToLowerInvariant(), plugin(c).ToLowerInvariant(), Masters))).ToList();
            var free = left.Where(c => !left.Any(d =>
            {
                string a = plugin(c).ToLowerInvariant(), b = plugin(d).ToLowerInvariant();
                return a != b && Before(a, b) && !Before(b, a);
            })).ToList();
            var w = (free.Count > 0 ? free : left.Count > 0 ? left : list)[^1];
            return (w, free.Where(c => !plugin(c).Equals(plugin(w), StringComparison.OrdinalIgnoreCase)).Select(plugin).ToList());
        }
    }

    /// <summary>Whether <paramref name="plugin"/> lists <paramref name="other"/> as a master, directly or through other
    /// plugins' master lists (names in lower case; plugins not in <paramref name="masters"/> have no masters).</summary>
    static bool DependsOn(string plugin, string other, Dictionary<string, HashSet<string>> masters)
    {
        var seen = new HashSet<string> { plugin };
        var todo = new Stack<string>([plugin]);
        while (todo.Count > 0)
            foreach (var m in masters.GetValueOrDefault(todo.Pop()) ?? [])
            {
                if (m == other) return true;
                if (seen.Add(m)) todo.Push(m);
            }
        return false;
    }

    /// <summary>Whether <paramref name="a"/> certainly loads before <paramref name="b"/>: <paramref name="b"/> reaches it
    /// through master lists and, within a kind, the plugin listed before it in the save (names in lower case).</summary>
    static bool LoadsBefore(string a, string b, Dictionary<string, HashSet<string>> masters, Dictionary<string, string> prevSameKind)
    {
        var seen = new HashSet<string> { b };
        var todo = new Stack<string>([b]);
        while (todo.Count > 0)
        {
            string x = todo.Pop();
            IEnumerable<string> earlier = masters.GetValueOrDefault(x) ?? [];
            if (prevSameKind.TryGetValue(x, out var prev)) earlier = earlier.Append(prev);
            foreach (var m in earlier)
            {
                if (m == a) return true;
                if (seen.Add(m)) todo.Push(m);
            }
        }
        return false;
    }

    /// <summary>One pass over a plugin's records: for each placed record that overrides one of the wanted references
    /// (whose plugin is in <paramref name="origins"/>), adds its position to that reference's list of overriders.</summary>
    void ScanOverrides(string plugin, PluginInfo info, HashSet<string> origins, IEnumerable<(string Plugin, uint Local)> wanted,
                       Dictionary<(string, uint), List<(string Plugin, Placement Where)>> winners)
    {
        var want = wanted.Where(k => origins.Contains(k.Plugin)).ToHashSet();
        using var fs = File.OpenHandle(PluginPath(plugin), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long len = RandomAccess.GetLength(fs), pos = info.FirstGroup, groupsEnd = 0;
        var h = new byte[24];
        while (pos + 24 <= len)
        {
            if (RandomAccess.Read(fs, h, pos) < 24) break;
            uint size = BitConverter.ToUInt32(h, 4);
            if (h[0] == 'G' && h[1] == 'R' && h[2] == 'U' && h[3] == 'P')
            {
                if (size < 24) throw new InvalidDataException($"group at 0x{pos:X} has size {size}");
                groupsEnd = Math.Max(groupsEnd, pos + size);
                pos += 24;
                continue;
            }
            long next = pos + 24 + size;
            if (next > len) throw new InvalidDataException($"record at 0x{pos:X} runs past the end of the file");
            string sig = Encoding.ASCII.GetString(h, 0, 4);
            if (PlacedTypes.Contains(sig)
                && Owner(plugin, info, BitConverter.ToUInt32(h, 12)) is { } o
                && want.Contains((o.Plugin.ToLowerInvariant(), o.Local)))
            {
                // The record's flags (deleted, initially disabled) aren't looked at: its position is read as it is.
                var data = new byte[size];
                if (RandomAccess.Read(fs, data, pos + 24) < size) throw new InvalidDataException($"record at 0x{pos:X} runs past the end of the file");
                if (PlacementOf(plugin, sig, BitConverter.ToUInt32(h, 8), data) is not { } where) { pos = next; continue; }   // no position stored: not a move
                var key = (o.Plugin.ToLowerInvariant(), o.Local);
                if (!winners.TryGetValue(key, out var list)) winners[key] = list = [];
                list.Add((plugin, where));
            }
            pos = next;
        }
        CheckEnd(pos, len, groupsEnd);
    }

    /// <summary>Placed-object record types, whose NAME subrecord is the base object's form ID.</summary>
    static readonly HashSet<string> PlacedTypes = ["REFR", "ACHR", "PGRE", "PMIS", "PBEA", "PFLA", "PHZD", "PARW", "PBAR", "PCON"];

    static IEnumerable<(string Type, int At, int Len)> Subrecords(byte[] d)
    {
        int pos = 0;
        uint big = 0;
        while (pos + 6 <= d.Length)
        {
            string type = Encoding.ASCII.GetString(d, pos, 4);
            int len = BitConverter.ToUInt16(d, pos + 4);
            pos += 6;
            if (type == "XXXX" && len == 4 && pos + 4 <= d.Length) { big = BitConverter.ToUInt32(d, pos); pos += 4; continue; }
            if (big != 0) { len = (int)Math.Min(big, int.MaxValue); big = 0; }
            if ((long)pos + len > d.Length) yield break;   // long: an XXXX size near 2 GB must not wrap around
            yield return (type, pos, len);
            pos += len;
        }
    }

    static string ZString(byte[] d, int at, int len)
    {
        int end = Array.IndexOf(d, (byte)0, at, len);
        return Encoding.UTF8.GetString(d, at, (end < 0 ? at + len : end) - at);
    }

    /// <summary>A name as the game shows it. The Creation Kit can leave a tag with the text's number in front of a name, such as
    /// "&lt;ID=000048F3&gt;". The game looks for the first four characters and then leaves out 13, and so does this.</summary>
    internal static string WithoutTag(string name) => name.Length >= 13 && name.StartsWith("<ID=", StringComparison.Ordinal) ? name[13..] : name;

    // ---- localized strings ----

    string Lookup(string plugin, uint id)
    {
        if (id == 0) return "";
        if (!strings.TryGetValue(plugin, out var table))
            strings[plugin] = table = LoadStrings(plugin);
        return table != null && table.TryGetValue(id, out var s) ? s : "";
    }

    /// <summary>The plugin's .STRINGS table for the language: a loose Strings\&lt;plugin&gt;_&lt;lang&gt;.strings file first, then the
    /// plugin's own BA2 archives ("&lt;plugin&gt; - Localization.ba2" first).</summary>
    Dictionary<uint, string>? LoadStrings(string plugin)
    {
        string baseName = Path.GetFileNameWithoutExtension(plugin);
        string file = $"{baseName}_{Language}.strings";
        try
        {
            if (StringsDir() is string sdir && FindFile(sdir, file) is string loose)
            {
                Log?.Invoke($"{plugin}: names from loose {loose}");
                return ParseStrings(File.ReadAllBytes(loose));
            }
            var archives = (Listing(DataDir)?.Values.SelectMany(v => v) ?? Enumerable.Empty<string>())
                .Where(p => Path.GetFileName(p) is string n && n.StartsWith($"{baseName} - ", StringComparison.OrdinalIgnoreCase)
                            && n.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => Path.GetFileName(p).EndsWith(" - Localization.ba2", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase);
            foreach (var ba2 in archives)
            {
                byte[]? bytes;
                try { bytes = Ba2.ReadFile(ba2, "strings/" + file); }
                catch (Exception e) when (IsDamage(e))
                {
                    // One unreadable archive (an unknown BA2 version, say) doesn't stop the search in the others.
                    Log?.Invoke($"{plugin}: skipped {Path.GetFileName(ba2)} ({e.Message})");
                    continue;
                }
                if (bytes != null)
                {
                    Log?.Invoke($"{plugin}: names from {Path.GetFileName(ba2)} (strings/{file})");
                    return ParseStrings(bytes);
                }
            }
            Warn($"{plugin}: no {file} (loose or in its BA2s); names are left out");
        }
        catch (Exception e) when (IsDamage(e))
        {
            Warn($"{plugin}: can't read {file} ({e.Message}); names are left out");
        }
        return null;
    }

    /// <summary>.STRINGS: u32 count, u32 data size, count × (u32 id, u32 offset), then null-terminated strings at
    /// the offsets (counted from the start of the data).</summary>
    public static Dictionary<uint, string> ParseStrings(byte[] b)
    {
        var t = new Dictionary<uint, string>();
        if (b.Length < 8) return t;
        uint n = BitConverter.ToUInt32(b, 0);
        long dataAt = 8 + 8L * n;
        if (dataAt > b.Length) throw new InvalidDataException("strings table directory runs past the end of the file");
        for (int i = 0; i < n; i++)
        {
            uint id = BitConverter.ToUInt32(b, 8 + 8 * i), off = BitConverter.ToUInt32(b, 12 + 8 * i);
            long at = dataAt + off;
            if (at >= b.Length) continue;
            int end = Array.IndexOf(b, (byte)0, (int)at);
            t[id] = Encoding.UTF8.GetString(b, (int)at, (end < 0 ? b.Length : end) - (int)at);
        }
        return t;
    }
}

/// <summary>Reads one file from a general (GNRL) BA2 archive, read-only. Layout from public docs (UESP, BSArch):
/// "BTDX", u32 version, "GNRL", u32 file count, u64 name-table offset; versions 2 and 3 add 8 bytes, version 3 a u32
/// compression method (0 = zlib) after them; then 36 bytes per file: u32 name hash, 4-byte extension, u32 folder
/// hash, u32 flags, u64 offset, u32 packed size (0 = stored), u32 size, u32 padding. The name table holds a u16 length
/// and the path for each file.</summary>
public static class Ba2
{
    /// <summary>The largest unpacked file <see cref="ReadFile"/> accepts (256 MB, the cap record data has).</summary>
    public const int MaxEntrySize = 256 << 20;

    public static byte[]? ReadFile(string archive, string name)
    {
        using var fs = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        var h = new byte[36];
        if (fs.Length < 24) return null;
        fs.ReadExactly(h, 0, 24);
        if (Encoding.ASCII.GetString(h, 0, 4) != "BTDX" || Encoding.ASCII.GetString(h, 8, 4) != "GNRL") return null;
        uint version = BitConverter.ToUInt32(h, 4), count = BitConverter.ToUInt32(h, 12);
        long names = BitConverter.ToInt64(h, 16);
        int headerSize = version switch { 1 => 24, 2 => 32, 3 => 36, _ => throw new InvalidDataException($"{Path.GetFileName(archive)}: BA2 version {version} isn't known") };
        uint method = 0;
        if (version == 3) { fs.ReadExactly(h, 24, 12); method = BitConverter.ToUInt32(h, 32); }
        if (names <= 0 || names > fs.Length) throw new InvalidDataException($"{Path.GetFileName(archive)}: name table offset is past the end");

        fs.Position = names;
        int found = -1;
        var nb = new byte[2];
        for (int i = 0; i < count && found < 0; i++)
        {
            if (fs.Read(nb, 0, 2) < 2) break;
            int len = BitConverter.ToUInt16(nb, 0);
            var s = new byte[len];
            fs.ReadExactly(s);
            if (string.Equals(Encoding.UTF8.GetString(s).Replace('\\', '/'), name, StringComparison.OrdinalIgnoreCase)) found = i;
        }
        if (found < 0) return null;

        var e = new byte[36];
        fs.Position = headerSize + 36L * found;
        fs.ReadExactly(e);
        long offset = BitConverter.ToInt64(e, 16);
        uint packed = BitConverter.ToUInt32(e, 24), size = BitConverter.ToUInt32(e, 28);
        if (offset < 0 || offset + (packed == 0 ? size : packed) > fs.Length)
            throw new InvalidDataException($"{Path.GetFileName(archive)}: {name} runs past the end of the archive");
        // The unpacked size is checked before the buffer is allocated: a strings file is far below the cap.
        if (size > MaxEntrySize || packed > MaxEntrySize)
            throw new InvalidDataException($"{Path.GetFileName(archive)}: {name} says it is {size:N0} bytes unpacked ({packed:N0} packed), more than the {MaxEntrySize:N0} this reader accepts");
        fs.Position = offset;
        var outBuf = new byte[size];
        if (packed == 0) { fs.ReadExactly(outBuf); return outBuf; }
        if (method != 0) throw new InvalidDataException($"{Path.GetFileName(archive)}: compression method {method} isn't supported (zlib only)");
        var comp = new byte[packed];
        fs.ReadExactly(comp);
        using var z = new ZLibStream(new MemoryStream(comp), CompressionMode.Decompress);
        z.ReadExactly(outBuf);
        return outBuf;
    }
}
