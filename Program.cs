using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using SfsReader;

// sf-save-reader: read-only inspection of Starfield .sfs save files. Input saves are only ever opened for reading.
// Exit codes: 0 = done, 1 = done with warnings (or quest records that didn't decode), 2 = usage error, 3 = error.

const int SchemaVersion = 1;
// Ends the warning about records of plugins that aren't in the Data folder.
const string WhyMissing = @"(the mods were removed since the save, or are only in the game's other Data folder? It has two: its own and Documents\My Games\Starfield\Data)";
string version = typeof(SaveFile).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                     .Split('+')[0] ?? "0.0.0";
string tool = $"sf-save-reader {version}";

const string Usage = """
    usage: sf-save-reader <command> <file.sfs> [options]

    commands:
      dump <file.sfs> [--json [--no-records]]
                                        container, header, plugin list and section sizes (any save version), how many
                                        plugins aren't official, and whether the file name has the game's modded mark;
                                        --json adds every change record for save version 153, unless
                                        --no-records (header and plugin list only, much faster on a big save)
      walk <file.sfs>                   read every change record and print a summary
      records <file.sfs> [--type N] [--plugin NAME] [--limit N] [--data [DIR]] [--lang en] [--json]
                                        change records (index from 0), with names from the game's plugins if --data is given;
                                        --limit 0 lists all, as leaving it out does (positions too)
      quests <file.sfs> [--data [DIR]] [--lang en] [--filter TEXT] [--details] [--json]
                                        quest state: status, current stage, stages done, objectives
      positions <file.sfs> [--plugin NAME] [--filter TEXT] [--limit N] [--data [DIR]] [--placed] [--lang en] [--json]
                                        where the save holds placed objects and actors that moved or changed,
                                        or that the game created during play
                                        (x, y, z, angles in degrees, and the cell); --placed (needs --data) adds
                                        where the plugin places each one and how far apart the two are
      size <file.sfs> [--top N] [--json]
                                        what takes the space in the save: each section, and the change records by
                                        type and by plugin, split into changed forms and objects created during play;
                                        the script (Papyrus) data by part and by script type
                                        (the N biggest rows of each list, default 10, 0 = all; the rest summed)
      ships <file.sfs> [--data [DIR]] [--lang en] [--json]
                                        the ships the player owns, the home ship, and the template each was made from
                                        (named with --data); a ship that only the ship quest still lists; the name and number
                                        of parts of each ship the save has a part list for, other people's too; how many
                                        scripted ship parts the whole save holds
      ship <file.sfs> --ship NAME|ID [--data [DIR]] [--lang en] [--json]
                                        one ship, by its name or form ID (as ships shows them): parts, paint, weapon
                                        groups and the objects inside; with --data also names and statistics,
                                        such as jump range, mobility and landing check (equipment modules count)
      ship-files <file.sfs> <folder> [--ship NAME|ID] [--data [DIR]] [--lang en]
                                        write a ship file (.ship.json: parts, paint, weapon groups, objects inside) for
                                        each owned ship the save has a part list for, or for one ship (never
                                        overwrites); with --data the parts and items have names in it
      outposts <file.sfs> [--data [DIR]] [--lang en] [--json]
                                        the outpost beacons, and for each one its location, the objects linked to it
                                        by cell, and the 5 most common kinds (named with --data; --json lists all)
      items <file.sfs> [--data [DIR]] [--lang en] [--filter TEXT] [--json]
                                        the player's credits, and each item the player carries: how many, whether it is
                                        equipped, and its favorite slot (named with --data)
      compare <a.sfs> <b.sfs> [--quests [--data [DIR]] [--lang en]]
                                        header fields, plugins and sections that differ between two saves;
                                        with --quests, the quests that differ instead: running in one save only,
                                        or with another status or completed flag, other stages done or objectives
      compare <a.sfs> <b.sfs> --plugin NAME [--data [DIR]] [--lang en]
                                        the plugin's change records that only one of two saves has, or that differ
      compare --good <saves> --bad <saves> --quests | --plugin NAME [--data [DIR]] [--lang en]
                                        several saves in two groups (one or more .sfs files in each): the quest state
                                        that every bad save has and no good one, and the other way round; or the
                                        plugin's change records that differ between every good save and every bad one
      extract <file.sfs> <out.bin>      write the decompressed save data to a NEW file (never overwrites)

    options for every command:
      --verbose                         write what the reader read and decided to stderr
      --log <file>                      write the same log to a file (created or replaced)
      --redact                          leave out the player name and the save's file name (it holds the
                                        character ID and the player name) in the output and the log, and the
                                        names of ships (a ship file still holds its ship's name), and so the location
                                        in dump and compare: in a save made aboard a ship it is the ship's name;
                                        the folder of ship-files is left out too
      --data [DIR]                      the game's Data folder, for the commands that show --data above (the others
                                        say that it does nothing there); with no folder (or "auto") it is looked for:
                                        STARFIELD_DATA, the Steam libraries, then X:\XboxGames\Starfield\Content\Data
      --help, --version

    Change records (walk, records, quests, positions, size, ships, ship, ship-files, outposts, items, compare --quests and --plugin, dump --json) are read for save version 153 (seen from Starfield 1.16.236 on) only.
    """;

const string ListsDiffer = "the save has two lists of the player's ships, and here they differ. The game's own list, which its View Ships menu shows, says what the player owns. The quest SQ_PlayerShip keeps a second list. The player doesn't have a ship that only the quest lists, and does have one that the quest doesn't list.";
const string NoPartList = "a ship gets a part list of its own in the save when it is changed in the ship builder. One without it has the parts of its template, which the save doesn't list.";

// Names from a save or a plugin can hold control characters, line breaks or bidi marks: everything printed goes
// through SafeText, which writes them as escapes. Only the help text and the JSON (whose serializer escapes them
// already) are written to the raw streams.
TextWriter rawOut = new ScreenWriter(Console.Out), rawErr = Console.Error;
Console.SetOut(new SafeText.Writer(rawOut));
Console.SetError(new SafeText.Writer(rawErr));

// Help and version words count only in command position (so `--filter help` still filters); --help, -h and /?
// anywhere after the command ask for help too, and --version for the version, as the usage lists both among the
// options for every command.
if (args.Length >= 1 && (args[0] is "--version" or "version" && OnlyForEveryCommand(args[1..])
                         || args.Skip(1).Contains("--version")))
{
    Console.WriteLine(tool);
    return 0;
}
if (args.Length == 0 || args[0] is "--help" or "-h" or "/?" or "help" || AsksForHelp(args))
{
    rawOut.WriteLine(Usage);
    return args.Length == 0 ? 2 : 0;
}

// Windows reads \" at the end of "D:\My Ships\" as a quote inside the name, which then holds the next options too, --redact
// and a ship's name among them. No file or folder name can hold a quote there, so such a command is refused before anything
// is opened, and what was typed isn't shown. The text after --ship and --filter isn't a path and may hold one.
if (OperatingSystem.IsWindows() && args.Where((a, i) => a.Contains('"') && (i == 0 || args[i - 1] is not ("--ship" or "--filter"))).Any())
{
    Console.Error.WriteLine("error: a file or folder name in the command holds a quotation mark, so the options after it may have been read as part of the name");
    Console.Error.WriteLine("fix: leave out the backslash before a closing quotation mark, as in \"D:\\My Ships\"; a ship's name goes right after --ship");
    return 2;
}

// ---- options for every command ----
var rest = new List<string>(args);
bool verbose = Take(rest, "--verbose");
bool redact = Take(rest, "--redact");
string? logPath = null;
int li = rest.IndexOf("--log");
if (li >= 0)
{
    if (li + 1 >= rest.Count || rest[li + 1].StartsWith("--"))
    {
        Console.Error.WriteLine("error: --log needs a file name, for example --log sf-save-reader.log");
        Console.Error.WriteLine("fix: give --log a new file name, for example --log sf-save-reader.log");
        return 2;
    }
    logPath = rest[li + 1];
    rest.RemoveRange(li, 2);
    // Never let a mistyped --log replace a save or a mod: refuse a game or mod file name (.sfs, .esm, .ba2 and the
    // like), a folder, a file named elsewhere on the command line, and any existing file that starts like a save.
    if (OutPath.Problem(logPath, rest.Where(a => !a.StartsWith("--") && File.Exists(a))) is string why)
    {
        Console.Error.WriteLine($"error: --log {(redact ? "(file)" : logPath)}: won't write the log there, because {why}");
        Console.Error.WriteLine("fix: give --log a new file name, for example --log sf-save-reader.log");
        return 2;
    }
}
args = rest.ToArray();

TextWriter? logFile = null;
if (logPath != null)
{
    try { logFile = new SafeText.Writer(new StreamWriter(logPath, append: false) { AutoFlush = true }); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
    {
        // e.Message can hold the path, so --redact shows neither it nor the message.
        Console.Error.WriteLine(redact ? "error: can't write the log file (file)" : $"error: can't write the log file {logPath}: {e.Message}");
        Console.Error.WriteLine("fix: give --log a path in a folder you can write to, for example your Documents folder");
        return 2;
    }
}
var clock = Stopwatch.StartNew();
void Log(string line)
{
    if (verbose) Console.Error.WriteLine($"[verbose] {line}");
    logFile?.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}");
}
Log($"{tool} on .NET {Environment.Version}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
// Whether this is the place of the folder of ship-files.
bool IsFolderArg(int i) => i == 2 && args[0].Equals("ship-files", StringComparison.OrdinalIgnoreCase);
// --redact: a save's file name holds the character ID and the player name, so every file argument
// (a .sfs name, or any argument that is an existing file) is hidden wherever it could appear.
// extract's output file doesn't exist yet when the command is logged, and its name is often the save's.
bool IsFileArg(string a, int i) => i > 0 && !a.StartsWith("--")
    && (a.EndsWith(".sfs", StringComparison.OrdinalIgnoreCase) || File.Exists(a) || (i == 2 && args[0].ToLowerInvariant() is "extract" or "ship-files"));
string shipFile = ""; // the full path of the ship file being written: its name is the ship's
string Scrub(string text)
{
    if (!redact) return text;
    if (shipFile.Length > 0) text = text.Replace(shipFile, "(file)", StringComparison.OrdinalIgnoreCase);
    for (int i = 1; i < args.Length; i++)
    {
        if (!IsFileArg(args[i], i)) continue;
        string full;
        try { full = Path.GetFullPath(args[i]); } catch (Exception) { full = args[i]; }
        // The folder of ship-files can have a plain word as its name, so only its whole path is replaced.
        bool folder = IsFolderArg(i);
        foreach (var s in new[] { full, folder ? "" : args[i], folder ? "" : Path.GetFileName(args[i]) }.Where(s => s.Length > 0)
                                                                          .OrderByDescending(s => s.Length))
            text = text.Replace(s, folder ? "(folder)" : "(save)", StringComparison.OrdinalIgnoreCase);
    }
    return text;
}
// The command line hides more: any argument that isn't a command, an option or an option's value may be a save
// name, also a mistyped one that names no file, or one in the command's place.
bool firstHidden = redact && args.Length > 0 && !IsCommand(args[0]) && !args[0].StartsWith("--");
string first = args.Length == 0 ? "" : firstHidden ? "(save)" : ShownOption(args[0], redact);
const string HiddenCommand = "unknown command (save): --redact hides what was typed, because it may be a save's name";
Log($"command: {string.Join(" ", args.Select((a, i) => i == 0 ? first : redact && args[i - 1] == "--ship" ? "(ship)" :
    redact && (IsFileArg(a, i) || !a.StartsWith("--") && args[i - 1] != "--data" && !TakesValue(args[i - 1])) ? IsFolderArg(i) ? "(folder)" : "(save)" : ShownOption(a, redact)))}");

if (args.Length < 2)
{
    Console.Error.WriteLine($"error: {(args.Length == 0 ? "no command" : firstHidden ? HiddenCommand : IsCommand(first) ? $"'{first}' needs a save file" : $"unknown command: {first}")}");
    Console.Error.WriteLine(args.Length == 0 ? "fix: give a command and a save file; the usage below shows them"
        : IsCommand(first) ? "fix: give the save file right after the command, as the usage below shows"
        : "fix: use a command from the usage below");
    rawErr.WriteLine($"\n{Usage}");
    return 2;
}

// A mistyped option is a usage error, never ignored (`--no-record` would otherwise write the whole JSON).
if (CheckOptions(args, redact) is var (usageError, usageFix))
{
    Console.Error.WriteLine($"error: {Scrub(usageError)}");
    // No fix of its own: the error is about where the files go.
    string fix = usageFix ?? (IsCompare(args[0]) && Grouped(args) ? "every save goes after --good or --bad"
        : $"{(IsFolderArg(2) ? "the save file and the folder come" : CommandSpec(args[0].ToLowerInvariant()).files == 2 ? "both files come" : "the save file comes")} right after the command, then the options");
    Console.Error.WriteLine($"fix: {fix}; `sf-save-reader --help` lists each command's options");
    Log($"usage error: {Scrub(usageError)}");
    return 2;
}

string current = args[1]; // the file named in an error
bool writing = false;     // extract or ship-files has read the save: an error is about its output
// With --redact, what stands for a save's path. compare reads several saves, so there the output's label comes first: "Good 2 (save)".
string Hidden(string save)
{
    if (!IsCompare(args[0])) return "(save)";
    var saves = Grouped(args) ? Labeled("Good").Concat(Labeled("Bad")) : [("A", args[1]), ("B", args[2])];
    string? label = saves.FirstOrDefault(s => s.Path == save).Label;
    return label == null ? "(save)" : $"{label} (save)";
}
try
{
    int code = Run();
    Log($"exit {code} after {clock.ElapsedMilliseconds} ms");
    return code;
}
catch (ScreenException e)
{
    // No fault of the save or of any other file that was read.
    Console.Error.WriteLine($"error: the screen output couldn't be written: {Scrub(e.Message)}");
    Console.Error.WriteLine("fix: send the output to a place with room, then run the command again");
    Log($"error: the screen output couldn't be written: {Scrub(e.Message)}");
    Log($"exit 3 after {clock.ElapsedMilliseconds} ms");
    return 3;
}
catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException
                              or OverflowException or ArgumentException or OutOfMemoryException)
{
    // --redact hides the save's name; an error about the --data folder names the folder, unless a save was given there by mistake.
    bool aboutData = current.StartsWith("--data") || current == Opt(args, "--data") && !IsFileArg(current, 1);
    string where = writing ? $"{args[0]} {(redact ? Scrub(Path.GetFullPath(args[2])) : args[2])}" : redact && !aboutData ? Hidden(current) : current;
    Console.Error.WriteLine($"error: {where}: {Scrub(e.Message)}");
    Console.Error.WriteLine($"fix: {Fix(e)}");
    Log($"error: {where}: {e.GetType().Name}: {Scrub(e.Message)}");
    // One frame per line: the log writer escapes line breaks inside a line.
    foreach (string frame in Scrub(e.StackTrace ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        Log(frame.TrimEnd('\r'));
    Log($"exit 3 after {clock.ElapsedMilliseconds} ms");
    return 3;
}
finally
{
    logFile?.Dispose();
}

int Run()
{
    // --data is accepted by every command; these show nothing from the game's plugins, so say so (compare has its own note).
    if (args.Contains("--data") && args[0].ToLowerInvariant() is "dump" or "walk" or "size" or "extract")
        Console.Error.WriteLine($"note: --data does nothing here: {args[0].ToLowerInvariant()} shows no names from the game's plugins");
    switch (args[0].ToLowerInvariant())
    {
        case "dump":
        {
            var (c, g) = Load(args[1]);
            if (args.Contains("--json"))
            {
                // Record output needs a body this reader knows (save version 153); older saves get the header only.
                // --no-records skips the change records (body null), which is much faster and smaller on a big save.
                bool noRecords = args.Contains("--no-records");
                SaveBody? body = null;
                if (!noRecords && SaveBody.SupportedSaveVersions.Contains(g.SaveVersion))
                {
                    try { body = ParseBody(c, g); }
                    catch (InvalidDataException e)
                    {
                        // A damaged body still gives the header and plugin list (body null), with a warning and exit 1.
                        g.Warnings.Add($"the change records can't be read ({Scrub(e.Message)}); the JSON holds the header and plugin list only");
                        Log($"dump --json: body not read: {Scrub(e.Message)}");
                    }
                }
                if (noRecords) Log("--no-records: header and plugin list only (change records not read)");
                else if (!SaveBody.SupportedSaveVersions.Contains(g.SaveVersion)) Log($"save version {g.SaveVersion}: header and plugin list only (no change records)");
                // A header float that isn't a number (NaN, infinity) is written as a string ("NaN"), as positions
                // does, rather than stopping the output.
                var node = JsonSerializer.SerializeToNode(new
                {
                    schemaVersion = SchemaVersion, tool,
                    file = FileName(args[1]), container = Describe(c),
                    modded = new { fileNameMark = ModdedMark.OfFileName(args[1]), pluginsNotOfficial = ModdedMark.NotOfficial(g.Plugins) }, save = g,
                    body = body == null ? null : new
                    {
                        formIds = body.FormIds.Length, typeGroups = body.TypeGroups, changeFormsEnd = body.ChangeFormsEnd,
                        warnings = body.Warnings, records = body.Records.Select(RecordJson),
                    },
                }, new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals })!;
                if (redact) foreach (string key in new[] { "PlayerName", "Location" }) node["save"]![key] = "(redacted)";
                rawOut.WriteLine(node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                return g.Warnings.Count + (body?.Warnings.Count ?? 0) == 0 ? 0 : 1;
            }
            PrintDump(FileName(args[1]), ModdedMark.OfFileName(args[1]), c, g);
            return g.Warnings.Count == 0 ? 0 : 1;
        }
        case "records":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            int? type = Opt(args, "--type") is string ts ? Number(ts, "--type") : null;
            string? plugin = Opt(args, "--plugin");
            int limit = Limit(args);
            var list = body.Records.Where(r => (type == null || r.FormType == type)
                                               && (plugin == null || r.Form.Plugin.Equals(plugin, StringComparison.OrdinalIgnoreCase)))
                .Take(limit).ToList();
            Log($"records: {list.Count:N0} of {body.Records.Count:N0} pass the filters");
            var game = Game(args);
            // One pass over each plugin for the records' forms, then one for the base objects of the placed references.
            game?.LoadMany(list.Select(r => r.Form));
            if (args.Contains("--json"))
                rawOut.WriteLine(JsonSerializer.Serialize(new
                    {
                        schemaVersion = SchemaVersion, tool, file = FileName(args[1]), records = list.Select(r => game == null ? RecordJson(r) : NamedRecordJson(r, game)),
                    },
                    new JsonSerializerOptions { WriteIndented = true }));
            else
                foreach (var r in list)
                    Console.WriteLine($"#{r.Index,-6} 0x{r.Offset:X8} type {r.FormType,-3} {r.Form,-48} change 0x{r.ChangeFlags:X8}" +
                                      $"{(r.HasChangeFlags ? "" : " (absent)")}  {r.References.Count} refs, {r.DataSize} bytes" +
                                      $"{(game?.Describe(r.Form) is { Length: > 0 } d ? "  " + d : "")}");
            var notes = NotListed(g, plugin).Concat(MissingPlugins(list.Select(r => r.Form), game)).ToList();
            foreach (var w in g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(notes)) Console.Error.WriteLine($"warning: {w}");
            return g.Warnings.Count + body.Warnings.Count + (game?.Warnings.Count ?? 0) + notes.Count == 0 ? 0 : 1;
        }
        case "quests":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var game = Game(args);
            var questRecords = body.Records.Where(r => r.FormType == 8).ToList();
            var notes = LoadQuestNames(questRecords.Select(r => r.Form).ToList(), game);
            string? filter = Opt(args, "--filter");
            bool details = args.Contains("--details"), json = args.Contains("--json");
            var rows = new List<object>();
            int decoded = 0, failed = 0;
            foreach (var r in questRecords)
            {
                QuestState q;
                try { q = QuestState.Decode(c.Inner, r); decoded++; }
                catch (InvalidDataException e) { failed++; Console.Error.WriteLine($"not decoded: {e.Message}"); continue; }
                string label = game?.Describe(r.Form) ?? "";
                if (filter != null && !$"{r.Form} {label}".Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                if (json)
                    rows.Add(new
                    {
                        index = r.Index, form = r.Form.ToString(), formId = $"{r.Form.FormId:X8}", plugin = r.Form.Plugin,
                        localId = $"{r.Form.LocalId:X}", name = label, status = q.Status, stage = q.CurrentStage,
                        completed = q.Completed, enabled = q.Enabled, pending = q.Pending, active = q.Active,
                        changeFlags = $"0x{r.ChangeFlags:X8}", questFlags = q.QuestFlags is uint f ? $"0x{f:X8}" : null,
                        stages = q.Stages?.Select(s => new { index = s.Index, done = s.Done }),
                        objectives = q.Objectives?.Select(o => new { index = o.Index, state = o.State, value = o.Value }),
                    });
                else
                {
                    Console.WriteLine($"{r.Form,-48} {q.Status}{(q.Completed ? ", completed" : "")}, stage {q.CurrentStage?.ToString() ?? "-"}" +
                                      $"{(label.Length > 0 ? "  " + label : "")}");
                    if (details)
                    {
                        if (q.Stages != null)
                            Console.WriteLine($"    stages: {string.Join(" ", q.Stages.Select(s => $"{s.Index}{(s.Done ? "*" : "")}"))}");
                        if (q.Objectives != null)
                            Console.WriteLine($"    objectives: {string.Join(" ", q.Objectives.Select(o => $"{o.Index}={o.State}"))}");
                    }
                }
            }
            if (json)
                rawOut.WriteLine(JsonSerializer.Serialize(new { schemaVersion = SchemaVersion, tool, file = FileName(args[1]), quests = rows },
                                                           new JsonSerializerOptions { WriteIndented = true }));
            Console.Error.WriteLine($"{decoded + failed} quest records: {decoded} decoded exactly, {failed} not decoded");
            Log($"quests: {decoded} decoded, {failed} not decoded, {rows.Count} shown");
            foreach (var w in g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(notes))
                Console.Error.WriteLine($"warning: {w}");
            return failed > 0 || g.Warnings.Count + body.Warnings.Count + (game?.Warnings.Count ?? 0) + notes.Count > 0 ? 1 : 0;
        }
        case "positions":
        {
            bool placedToo = args.Contains("--placed"), json = args.Contains("--json");
            if (placedToo && !args.Contains("--data"))
            {
                Console.Error.WriteLine("error: --placed needs --data (the game's Data folder), for example --placed --data auto");
                Console.Error.WriteLine("fix: add --data auto, or --data with the game's Data folder");
                return 2;
            }
            string? plugin = Opt(args, "--plugin"), filter = Opt(args, "--filter");
            int limit = Limit(args);
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var list = body.Records.Where(r => Positions.Applies(r)
                                               && (plugin == null || r.Form.Plugin.Equals(plugin, StringComparison.OrdinalIgnoreCase))).ToList();
            var game = Game(args);
            var toLoad = list;
            if (game != null)
            {
                // Names and positions are read only for the records that will be shown: without --filter, the first
                // --limit records that decode (with a filter, the filter needs every record's name).
                if (filter == null && limit < int.MaxValue)
                    toLoad = list.Where(r => { try { Positions.Decode(c.Inner, r); return true; } catch (InvalidDataException) { return false; } })
                                 .Take(limit).ToList();
                game.LoadMany(toLoad.Select(r => r.Form).Concat(toLoad.Where(r => r.References.Count > 0).Select(r => r.References[0])));
                if (placedToo)
                {
                    game.LoadOrder = g.Plugins.Select(pl => (pl.Name, pl.Kind)).ToList();
                    game.ResolveOverrides(toLoad.Select(r => r.Form));
                }
            }
            var rows = new List<object>();
            int decoded = 0, failed = 0, shown = 0;
            foreach (var r in list)
            {
                RefPosition p;
                try { p = Positions.Decode(c.Inner, r); decoded++; }
                catch (InvalidDataException e) { failed++; Console.Error.WriteLine($"not decoded: {e.Message}"); continue; }
                if (shown >= limit) continue; // still decode the rest, so the counts below cover every record
                string label = game?.Describe(r.Form) ?? "";
                if (filter != null && !$"{r.Form} {label}".Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                string cellLabel = game?.Describe(p.Cell) ?? "";
                shown++;
                var placedRec = placedToo ? game!.Get(r.Form) : null;
                var placed = placedRec?.Placed;
                string placedFrom = placedRec?.PlacedFrom ?? "";
                double? apart = placed == null ? null : Positions.Distance(p, placed);
                if (json)
                    rows.Add(new
                    {
                        index = r.Index, form = r.Form.ToString(), formId = $"{r.Form.FormId:X8}", plugin = r.Form.Plugin,
                        localId = $"{r.Form.LocalId:X}", type = r.FormType, name = label,
                        cell = p.Cell.ToString(), cellName = cellLabel, x = p.X, y = p.Y, z = p.Z,
                        angles = new { x = Deg(p.AngleX), y = Deg(p.AngleY), z = Deg(p.AngleZ) },
                        changeFlags = $"0x{r.ChangeFlags:X8}", positionFlags = $"0x{p.Flags:X2}",
                        placed = placed == null ? null : new
                        {
                            x = placed.X, y = placed.Y, z = placed.Z,
                            angles = new { x = Deg(placed.AngleX), y = Deg(placed.AngleY), z = Deg(placed.AngleZ) },
                        },
                        distance = apart,
                        placedFrom = placed == null ? null : placedFrom.Length > 0 ? placedFrom : placedRec!.Plugin,
                        // Overriders that may win instead (the save doesn't order full, light and medium plugins).
                        placedMayAlsoWin = placed == null ? null : placedRec!.PlacedMayAlsoWin,
                    });
                else
                {
                    Console.WriteLine($"{r.Form,-48} x {p.X,10:F2}  y {p.Y,10:F2}  z {p.Z,10:F2}  " +
                                      $"{AnglesText(p.AngleX, p.AngleY, p.AngleZ)}  cell {p.Cell}" +
                                      $"{(cellLabel.Length > 0 ? $" ({cellLabel})" : "")}{(label.Length > 0 ? "  " + label : "")}");
                    if (placedToo)
                        Console.WriteLine(placed == null
                            ? "    placed: not found (created during play, the plugin isn't in the Data folder, or the form isn't a placed reference)"
                            : $"    placed x {placed.X,10:F2}  y {placed.Y,10:F2}  z {placed.Z,10:F2}  " +
                              $"{AnglesText(placed.AngleX, placed.AngleY, placed.AngleZ)}  apart {apart:F2}" +
                              (placedFrom.Length == 0 ? ""
                               : placedRec!.PlacedMayAlsoWin.Count == 0 ? $"  (override in {placedFrom})"
                               : $"  (override in {placedFrom}, a guess: {string.Join(" or ", placedRec.PlacedMayAlsoWin)} may win instead)"));
                }
            }
            if (json)
                // A float that isn't a number (NaN, infinity) is written as a string rather than stopping the output.
                rawOut.WriteLine(JsonSerializer.Serialize(new { schemaVersion = SchemaVersion, tool, file = FileName(args[1]), positions = rows },
                    new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
                    }));
            Console.Error.WriteLine($"{list.Count} position records: {decoded} decoded, {failed} not decoded, {shown} shown");
            Log($"positions: {list.Count} records, {decoded} decoded, {failed} not decoded, {shown} shown");
            var notes = NotListed(g, plugin).Concat(MissingPlugins(toLoad.Select(r => r.Form), game)).ToList();   // the records that were loaded: the shown ones, or all with --filter
            foreach (var w in g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(notes))
                Console.Error.WriteLine($"warning: {w}");
            return failed > 0 || g.Warnings.Count + body.Warnings.Count + (game?.Warnings.Count ?? 0) + notes.Count > 0 ? 1 : 0;
        }
        case "size":
        {
            var (c, g) = Load(args[1]);
            int top = Opt(args, "--top") is string ts ? Number(ts, "--top") : 10;
            // The sections come from the header (any save version); the change records need save version 153.
            SaveBody? body = null;
            var notes = new List<string>();
            if (SaveBody.SupportedSaveVersions.Contains(g.SaveVersion))
            {
                try { body = ParseBody(c, g); }
                catch (InvalidDataException e)
                {
                    // A damaged body still gives the sections, with a warning and exit 1.
                    notes.Add($"the change records can't be read ({Scrub(e.Message)}); only the sections are shown");
                    Log($"size: body not read: {Scrub(e.Message)}");
                }
            }
            else Log($"save version {g.SaveVersion}: sections only (no change records)");
            var report = SizeReport.Build(c, g, body, top);
            report.Warnings.InsertRange(0, g.Warnings.Concat(body?.Warnings ?? []).Concat(notes));
            Log($"size: sections add up {report.SectionsAddUp}, change records add up {report.RecordsAddUp?.ToString() ?? "(not read)"}");
            if (args.Contains("--json"))
                rawOut.WriteLine(JsonSerializer.Serialize(new { schemaVersion = SchemaVersion, tool, file = FileName(args[1]), size = report },
                    new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            else PrintSize(FileName(args[1]), report, top);
            foreach (var w in report.Warnings) Console.Error.WriteLine($"warning: {w}");
            return report.Warnings.Count == 0 ? 0 : 1;
        }
        case "ships":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var game = Game(args);
            var notes = new List<string>();
            // Each part that can't be read is a warning, and the other one is still shown.
            IReadOnlyList<OwnedShip>? ships = null;
            try { ships = OwnedShips.Read(c.Inner, g, body, notes); }
            catch (InvalidDataException e) { notes.Add($"the owned ships can't be read: {e.Message}"); }
            IReadOnlyDictionary<string, int>? scripts = null;
            try { scripts = PapyrusData.CountObjects(c.Inner, SaveTables.Read(c.Inner, g)!); }
            catch (InvalidDataException e) { notes.Add($"the scripted ship parts can't be counted: {e.Message}"); }
            CustomShips? custom = null;
            try { custom = CustomShips.Read(c.Inner, g, body); }
            catch (InvalidDataException e) { notes.Add($"the ships' names and part lists can't be read: {e.Message}"); }

            // A part list names the template too, also when the ship's own record doesn't.
            ships = ships?.Select(s => s.Base == null && custom?.Find(s.Form.FormId)?.Template is { IsNull: false, IsCreated: false } t ? s with { Base = t } : s).ToList();
            game?.LoadMany((ships ?? []).SelectMany(s => s.Base is FormRef b ? new[] { s.Form, b } : [s.Form]));
            // The template: from the save for a created ship, from the plugin for a ship the plugin placed.
            var rows = (ships ?? []).Select(s =>
            {
                var placed = game?.Get(s.Form);
                string plugin = s.Base?.Plugin ?? placed?.BasePlugin ?? "";
                uint local = s.Base?.LocalId ?? placed?.BaseLocalId ?? 0;
                return (Ship: s, Name: placed?.EditorId ?? "", Plugin: plugin, Local: local,
                        BaseName: plugin.Length == 0 ? "" : game?.Describe(game.Get(plugin, local)) ?? "", Custom: custom?.Find(s.Form.FormId));
            }).ToList();
            var parts = new[] { ("ArmillaryScript", "armillaries (part of a ship's grav drive)"), ("TrapPressurizedTankScript", "pressurized tanks") }
                .Select(p => (Script: p.Item1, What: p.Item2, Objects: scripts?.GetValueOrDefault(p.Item1))).ToList();
            int owned = rows.Count(r => r.Ship.Owned);
            // Which lists a ship is in, when they don't agree.
            static string Lists(OwnedShip s) => (s.Owned, s.InQuestList) switch
            {
                (false, true) => "not owned: only in the ship quest's list",
                (true, false) => "not in the ship quest's list",
                (false, _) => "not owned",
                _ => "",
            };
            string[] shipNotes = [.. ShipNotes(), .. rows.Any(r => r.Ship.InQuestList is bool q && q != r.Ship.Owned) ? new[] { ListsDiffer } : []];
            var others = (custom?.Ships ?? []).Where(s => !rows.Any(r => r.Ship.Form.FormId == s.Form.FormId)).ToList();
            Log($"ships: {(ships == null ? "not read" : $"{owned} owned, {rows.Count - owned} other")}, script types {scripts?.Count.ToString() ?? "not read"}");

            if (args.Contains("--json"))
                rawOut.WriteLine(JsonSerializer.Serialize(new
                {
                    schemaVersion = SchemaVersion, tool, file = FileName(args[1]),
                    ships = ships == null ? null : rows.Select(r => new
                    {
                        form = r.Ship.Form.ToString(), formId = $"{r.Ship.Form.FormId:X8}", plugin = r.Ship.Form.Plugin,
                        localId = $"{r.Ship.Form.LocalId:X}", editorId = r.Name, created = r.Ship.Form.IsCreated,
                        owned = r.Ship.Owned, inQuestList = r.Ship.InQuestList, homeShip = r.Ship.Home, previousHomeShip = r.Ship.PreviousHome,
                        template = r.Plugin.Length == 0 ? null : new { plugin = r.Plugin, localId = $"{r.Local:X}", name = r.BaseName },
                        name = r.Custom == null ? null : ShipName(r.Custom), hasPartList = custom == null ? (bool?)null : r.Custom != null, partCount = r.Custom?.Parts.Count,
                    }),
                    otherShipsWithPartList = custom == null ? (int?)null : others.Count,
                    otherShips = custom == null ? null : others.Select(s => new { form = s.Form.ToString(), formId = $"{s.Form.FormId:X8}", name = ShipName(s), partCount = s.Parts.Count }),
                    scriptedParts = scripts == null ? null : parts.Select(p => new { script = p.Script, objects = p.Objects }),
                    notes = shipNotes,
                }, new JsonSerializerOptions { WriteIndented = true }));
            else
            {
                Console.WriteLine($"Owned ships     {(ships == null ? "not read (see the warning)" : owned.ToString("N0"))}");
                foreach (var r in rows)
                {
                    string roles = string.Join(", ", new[] { r.Ship.Home ? "home ship" : "", r.Ship.PreviousHome ? "previous home ship" : "",
                                                             Lists(r.Ship) }.Where(x => x.Length > 0));
                    Console.WriteLine($"  {r.Ship.Form}{(r.Custom != null ? $"  \"{ShipName(r.Custom)}\"" : "")}{(r.Name.Length > 0 ? $"  [{r.Name}]" : "")}{(roles.Length > 0 ? $"  ({roles})" : "")}");
                    Console.WriteLine("    made from " + (r.Plugin.Length > 0 ? $"{r.Plugin}:{r.Local:X}{(r.BaseName.Length > 0 ? "  " + r.BaseName : "")}" : NoTemplate(r.Ship.Form, game)));
                    if (custom != null)
                        Console.WriteLine(r.Custom != null ? $"    {Counted(r.Custom.Parts.Count, "part")}, in a part list of its own in the save" : "    no part list of its own in the save");
                }
                if (others.Count > 0)
                    Console.WriteLine($"Other ships with a part list of their own  {others.Count:N0}, {(ships == null ? "whoever owns them" : "which the player doesn't own")}");
                foreach (var s in others) Console.WriteLine($"  {s.Form}  \"{ShipName(s)}\"  {Counted(s.Parts.Count, "part")}");
                Console.WriteLine("Scripted ship parts in the whole save");
                if (scripts == null) Console.WriteLine("  not read (see the warning)");
                else foreach (var p in parts) Console.WriteLine($"  {p.Objects,9:N0}  {p.Script}: {p.What}");
                foreach (var n in shipNotes) Console.WriteLine($"Note: {n}");
            }
            var warnings = g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(notes)
                .Concat(MissingPlugins(rows.SelectMany(r => r.Ship.Base is FormRef b ? new[] { r.Ship.Form, b } : [r.Ship.Form]), game)).ToList();
            foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
            return warnings.Count == 0 ? 0 : 1;
        }
        case "ship":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var custom = CustomShips.Read(c.Inner, g, body);
            var notes = new List<string>();
            IReadOnlyList<OwnedShip>? owned = null;
            try { owned = OwnedShips.Read(c.Inner, g, body, []); }
            catch (InvalidDataException e) { notes.Add($"the owned ships can't be read: {e.Message}"); }
            if (PickShip(Opt(args, "--ship")!, custom, owned) is not FormRef form) return 2;
            var ship = custom.Find(form.FormId);
            var mine = owned?.FirstOrDefault(s => s.Form.FormId == form.FormId);
            FormRef? cell = custom.Cells.TryGetValue(form.FormId, out var inside) ? inside : null;
            string? noCells = custom.CellsProblem == null ? null : $"the ships' interior cells can't be read, so no decorations are shown: {custom.CellsProblem}";
            if (noCells != null) notes.Add(noCells);
            var undecoded = new List<string>();
            var objects = ShipObject.In(c.Inner, body, cell is FormRef ic ? new HashSet<uint> { ic.FormId } : [], undecoded).SelectMany(x => x).ToList();
            notes.AddRange(undecoded.Select(p => $"an object in the ship can't be read: {p}"));
            int removed = objects.Count(o => o.Removed);
            var named = objects.Where(o => !o.Removed && o.Base != null).ToList();
            int unnamed = objects.Count - removed - named.Count;

            var game = Game(args);
            ShipStats? stats = null;
            List<string> unseen = [], doubts = [];
            var template = ship?.Template is { IsNull: false } own ? own : mine?.Base;
            var forms = (ship?.Parts ?? []).Select(p => p.Form).Concat(named.Select(o => o.Base!.Value)).Append(form).ToList();
            if (template is FormRef tf) forms.Add(tf);
            if (game != null)
            {
                game.LoadOrder = g.Plugins.Select(pl => (pl.Name, pl.Kind)).ToList();
                if (ship != null) stats = new ShipStats(ship, game);
                if (stats is { Finite: false }) { stats = null; doubts.Add("the statistics aren't shown: a mod has numbers that are too big to add up"); }
                game.LoadMany(forms.DistinctBy(f => f.FormId).Concat((stats?.Weapons ?? []).Where(w => w.Weapon != null).Select(w => FormOf(w.Weapon!.Value))));
                if (stats != null) { doubts = StatWarnings(stats); unseen = UnseenChanges(g, stats.NotFound.Select(p => p.Form.Plugin), game, redact ? "the Data folder" : game.DataDir); }
            }
            notes.AddRange(doubts);
            Log($"ship: {ship?.Parts.Count.ToString() ?? "no"} parts, {named.Count} objects that name what they are, {unnamed} that don't, {removed} removed, " +
                $"statistics {(stats == null ? "not worked out" : "worked out")}");

            var placed = game?.Get(form);
            var view = new ShipView(form, ship, mine, owned != null, template is { IsCreated: false, IsNull: false } t ? new FormKey(t.Plugin, t.LocalId)
                : placed is { BasePlugin.Length: > 0 } ? new FormKey(placed.BasePlugin, placed.BaseLocalId) : null, cell, noCells != null, named, unnamed, removed, stats);
            if (args.Contains("--json"))
                rawOut.WriteLine(JsonSerializer.Serialize(new { schemaVersion = SchemaVersion, tool, file = FileName(args[1]), ship = ShipJson(view, game), notes = (string[])[.. noCells == null ? [] : new[] { noCells }, .. doubts, .. StatNotes(stats), .. unseen] },
                                                           new JsonSerializerOptions { WriteIndented = true }));
            else
            {
                PrintShip(view, game);
                foreach (var n in unseen) Console.WriteLine($"Note: {n}");
            }
            var warnings = g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(notes).Concat(MissingPlugins(forms, game)).ToList();
            foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
            return warnings.Count == 0 ? 0 : 1;
        }
        case "ship-files":
        {
            string folder = args[2] = OutPath.Folder(args[2]);
            if (OutPath.FolderProblem(folder) is string why)
            {
                Console.Error.WriteLine($"error: ship-files {(redact ? "(folder)" : folder)}: won't write there, because {why}");
                Console.Error.WriteLine("fix: give ship-files the name of a folder, for example MyShips");
                return 2;
            }
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var custom = CustomShips.Read(c.Inner, g, body);
            string? wanted = Opt(args, "--ship");
            var warnings = new List<string>();
            List<CustomShip> chosen;
            int noList = 0, notOwned = 0;
            bool ownsNone = false;
            if (wanted != null)
            {
                IReadOnlyList<OwnedShip>? owned = null;
                try { owned = OwnedShips.Read(c.Inner, g, body, []); }
                catch (InvalidDataException e) { warnings.Add($"the owned ships can't be read: {e.Message}"); }
                if (PickShip(wanted, custom, owned) is not FormRef form) return 2;
                chosen = custom.Find(form.FormId) is { } one ? [one] : [];
                noList = 1 - chosen.Count;
            }
            else
            {
                var owned = OwnedShips.Read(c.Inner, g, body, []).Where(s => s.Owned).Select(s => s.Form.FormId).ToHashSet();
                chosen = custom.Ships.Where(s => owned.Contains(s.Form.FormId)).ToList();
                noList = owned.Count - chosen.Count;
                ownsNone = owned.Count == 0;
                notOwned = custom.Ships.Count - chosen.Count;
            }
            var refused = chosen.Where(s => ShipFile.Problem(s) != null).ToList();
            foreach (var s in refused) warnings.Add($"\"{ShipName(s)}\" ({s.Form}) isn't written: {ShipFile.Problem(s)}");
            chosen = chosen.Except(refused).ToList();

            // Every name is checked before the first file is written.
            var files = ShipFile.FileNames(chosen.Select(s => s.Name));
            foreach (string file in files)
            {
                string path = Path.Combine(folder, file);
                string? problem = OutPath.Problem(path, [args[1]]) ?? (File.Exists(path) ? "that file is already there, and no file is ever overwritten" : null);
                if (problem == null) continue;
                Console.Error.WriteLine($"error: ship-files {(redact ? "(file)" : path)}: nothing was written, because {problem}");
                Console.Error.WriteLine("fix: give ship-files a new or an empty folder");
                return 2;
            }

            if (custom.CellsProblem != null) warnings.Add($"the ships' interior cells can't be read, so the files hold no decorations: {custom.CellsProblem}");
            var cells = chosen.Where(s => custom.Cells.ContainsKey(s.Form.FormId)).ToDictionary(s => s.Form.FormId, s => custom.Cells[s.Form.FormId].FormId);
            var undecoded = new List<string>();
            var objects = ShipObject.In(c.Inner, body, cells.Values.ToHashSet(), undecoded);
            warnings.AddRange(undecoded.Select(p => $"an object in a ship can't be read, so it isn't in the file: {p}"));
            var decorations = chosen.Select(s => ShipFile.Decorations(cells.TryGetValue(s.Form.FormId, out uint cell) ? objects[cell] : [])).ToList();
            // Nothing else can name an item that was created during play, so it stays out, and that is said.
            int createdItems = cells.Values.Distinct().Sum(cell => objects[cell].Count(o => !o.Removed && o.Base != null) - ShipFile.Decorations(objects[cell]).Count);
            if (createdItems > 0) warnings.Add($"{createdItems:N0} object(s) inside are made from something in no plugin the save lists, so they aren't in the files");
            var game = Game(args);
            var forms = chosen.SelectMany(s => s.Parts.Select(p => p.Form)).Concat(decorations.SelectMany(l => l.Select(o => o.Base!.Value))).ToList();
            game?.LoadMany(forms.DistinctBy(f => f.FormId));
            Func<FormRef, string?>? name = game == null ? null : f => game.Get(f)?.Name is { Length: > 0 } n ? n : null;

            writing = true;
            if (chosen.Count > 0) Directory.CreateDirectory(folder);
            for (int i = 0; i < chosen.Count; i++)
            {
                shipFile = Path.GetFullPath(Path.Combine(folder, files[i]));
                byte[] text = System.Text.Encoding.UTF8.GetBytes(ShipFile.Text(chosen[i], decorations[i], g.CurrentGameVersion, tool, name));
                var fs = new FileStream(shipFile, FileMode.CreateNew, FileAccess.Write);
                try { using (fs) fs.Write(text); }
                catch { File.Delete(shipFile); throw; }   // a full disk: this run made the file, and it is cut off
                Console.WriteLine($"  {(redact ? "(file)" : files[i])}  {Counted(chosen[i].Parts.Count, "part")}, " +
                                  (!cells.ContainsKey(chosen[i].Form.FormId) ? "what is inside isn't known"
                                      : $"{Counted(decorations[i].Count, "object")} inside ({decorations[i].Count(o => o.Decoration):N0} placed in decorating mode)"));
            }
            warnings.InsertRange(0, g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []));
            warnings.AddRange(MissingPlugins(forms, game));
            foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
            int unnamed = cells.Values.Distinct().Sum(cell => objects[cell].Count(o => !o.Removed && o.Base == null));
            if (unnamed > 0) Console.WriteLine($"Note: {unnamed:N0} more object(s) inside aren't in the files, because the save doesn't say what they are.");
            if (custom.CellsProblem == null && chosen.Count > cells.Count)
                Console.WriteLine($"Note: the save names no interior cell for {chosen.Count - cells.Count:N0} ship(s), so what is inside isn't in the file.");
            if (ownsNone) Console.WriteLine("Note: the player owns no ship in this save.");
            if (noList > 0) Console.WriteLine($"Note: {NoPartList} To give such a ship one, change something in the ship builder, such as one part's color, and save the game.");
            string[] skipped = [.. new[] { (noList, "with no part list of its own in the save"), (refused.Count, "with a part list that can't be written (see the warning)"),
                                           (notOwned, "that the player doesn't own") }.Where(x => x.Item1 > 0).Select(x => $"{x.Item1:N0} {x.Item2}")];
            string result = $"wrote {chosen.Count:N0} ship file(s) to {(redact ? "(folder)" : folder)}; skipped {noList + refused.Count + notOwned:N0}" +
                            (skipped.Length == 0 ? "" : $": {string.Join(", ", skipped)}");
            Console.WriteLine(result);
            Log($"ship-files: {chosen.Count} written, {noList} with no part list, {refused.Count} refused, {notOwned} not owned");
            return warnings.Count == 0 && chosen.Count > 0 ? 0 : 1;
        }
        case "items":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var game = Game(args);
            var inventory = Inventory.OfPlayer(c.Inner, body);
            long credits = inventory.Where(r => Inventory.IsCredits(r.Item)).Sum(r => r.Count);
            game?.LoadMany(inventory.Select(r => r.Item));
            // An item can have several rows (a stolen and a bought one, say): one line for each item.
            var items = inventory.Where(r => !Inventory.IsCredits(r.Item)).GroupBy(r => r.Item.FormId)
                .Select(x => (x.First().Item, Count: x.Sum(r => r.Count), Equipped: x.Any(r => r.Equipped),
                              Favorites: x.Select(r => r.Favorite).OfType<int>().Order().ToList(), Name: game?.Describe(x.First().Item) ?? "")).ToList();
            string? filter = Opt(args, "--filter");
            var rows = items.Where(i => filter == null || $"{i.Item} {i.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Item.FormId).ToList();
            Log($"items: {inventory.Count} rows, {items.Count} items besides credits, {rows.Count} shown");

            if (args.Contains("--json"))
                rawOut.WriteLine(JsonSerializer.Serialize(new
                {
                    schemaVersion = SchemaVersion, tool, file = FileName(args[1]), credits,
                    items = rows.Select(i => new
                    {
                        form = i.Item.ToString(), formId = $"{i.Item.FormId:X8}", plugin = i.Item.Plugin, localId = $"{i.Item.LocalId:X}",
                        name = i.Name, count = i.Count, equipped = i.Equipped, favoriteSlots = i.Favorites,
                    }),
                    notes = ItemNotes(),
                }, new JsonSerializerOptions { WriteIndented = true }));
            else
            {
                Console.WriteLine($"Credits         {credits:N0}");
                Console.WriteLine($"Items           {(filter == null ? "" : $"{rows.Count:N0} shown of ")}{items.Count:N0} different");
                foreach (var i in rows)
                {
                    string marks = string.Join(", ", (i.Equipped ? new[] { "equipped" } : []).Concat(i.Favorites.Select(f => $"favorite slot {f}")));
                    Console.WriteLine($"  {i.Count,9:N0}  {i.Item}{(i.Name.Length > 0 ? "  " + i.Name : "")}{(marks.Length > 0 ? $"  ({marks})" : "")}");
                }
                foreach (var n in ItemNotes()) Console.WriteLine($"Note: {n}");
            }
            var warnings = g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(MissingPlugins(items.Select(i => i.Item), game)).ToList();
            foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
            return warnings.Count == 0 ? 0 : 1;
        }
        case "outposts":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            var game = Game(args);
            var (outposts, others) = Outposts.Read(body);
            var rows = outposts.Select(o => (Outpost: o,
                Cells: o.Linked.GroupBy(r => r.References[0].FormId).Select(x => (Cell: x.First().References[0], Objects: x.Count()))
                    .OrderByDescending(x => x.Objects).ToList(),
                Kinds: o.Linked.Select(BaseObject.Of).OfType<FormRef>().GroupBy(b => b.FormId).Select(x => (Base: x.First(), Objects: x.Count()))
                    .OrderByDescending(x => x.Objects).ThenBy(x => x.Base.FormId).ToList())).ToList();
            var forms = rows.SelectMany(r => r.Kinds.Select(k => k.Base).Append(r.Outpost.BeaconBase)).Concat(others.SelectMany(Outposts.NamedBy))
                .DistinctBy(f => f.FormId).ToList();
            game?.LoadMany(forms);
            string Name(FormRef f) => game?.Describe(f) ?? "";
            Log($"outposts: {rows.Count} beacons, {rows.Sum(r => r.Outpost.Linked.Count)} linked objects, {others.Count} other outpost locations");

            if (args.Contains("--json"))
                rawOut.WriteLine(JsonSerializer.Serialize(new
                {
                    schemaVersion = SchemaVersion, tool, file = FileName(args[1]),
                    outposts = rows.Select(r => new
                    {
                        beacon = $"{r.Outpost.Beacon.FormId:X8}",
                        beaconObject = new { plugin = r.Outpost.BeaconBase.Plugin, localId = $"{r.Outpost.BeaconBase.LocalId:X}", name = Name(r.Outpost.BeaconBase) },
                        location = r.Outpost.Location is FormRef l ? $"{l.FormId:X8}" : null,
                        cell = $"{r.Outpost.Cell.FormId:X8}", linkedObjects = r.Outpost.Linked.Count, otherObjectsInBeaconCell = r.Outpost.OthersInCell,
                        cells = r.Cells.Select(x => new { cell = $"{x.Cell.FormId:X8}", objects = x.Objects }),
                        kinds = r.Kinds.Select(k => new { plugin = k.Base.Plugin, localId = $"{k.Base.LocalId:X}", name = Name(k.Base), objects = k.Objects }),
                    }),
                    otherOutpostLocations = others.Select(o => new
                    {
                        location = $"{o.Form.FormId:X8}",
                        names = Outposts.NamedBy(o).Select(f => new { plugin = f.Plugin, localId = $"{f.LocalId:X}", name = Name(f) }),
                    }),
                    notes = OutpostNotes(),
                }, new JsonSerializerOptions { WriteIndented = true }));
            else
            {
                string Shown(FormRef f) => $"{f.Plugin}:{f.LocalId:X}{(Name(f) is { Length: > 0 } n ? "  " + n : "")}";
                Console.WriteLine($"Outposts        {rows.Count:N0}");
                foreach (var r in rows)
                {
                    var o = r.Outpost;
                    Console.WriteLine($"  beacon {o.Beacon.FormId:X8} in cell {o.Cell.FormId:X8}, location {(o.Location is FormRef l ? $"{l.FormId:X8}" : "not found")}");
                    Console.WriteLine($"    {o.Linked.Count,9:N0}  linked objects" + (o.Linked.Count == 0 ? "" :
                        $" in {r.Cells.Count:N0} cell(s): {string.Join(", ", r.Cells.Select(x => $"{x.Objects:N0} in {x.Cell.FormId:X8}"))}"));
                    foreach (var k in r.Kinds.Take(5)) Console.WriteLine($"      {k.Objects,9:N0}  {Shown(k.Base)}");
                    if (r.Kinds.Count > 5) Console.WriteLine($"      {r.Kinds.Skip(5).Sum(k => k.Objects),9:N0}  of {r.Kinds.Count - 5:N0} other kinds");
                    Console.WriteLine($"    {o.OthersInCell,9:N0}  other created objects in the beacon's cell");
                }
                if (others.Count > 0) Console.WriteLine("Outpost locations that no beacon leads to (a quest's, for example)");
                foreach (var o in others)
                    Console.WriteLine($"  {o.Form.FormId:X8}" + string.Concat(Outposts.NamedBy(o).Select(f => $"  names {Shown(f)}")));
                foreach (var n in OutpostNotes()) Console.WriteLine($"Note: {n}");
            }
            // What each record names, for the warning: every beacon, linked object and location, not each kind of object once.
            var named = rows.SelectMany(r => r.Outpost.Linked.Select(x => (x.Form, Base: BaseObject.Of(x))).Append((Form: r.Outpost.Beacon, Base: (FormRef?)r.Outpost.BeaconBase)))
                .DistinctBy(x => x.Form.FormId).Select(x => x.Base is FormRef b ? new[] { b } : [])
                .Concat(others.Select(o => Outposts.NamedBy(o).ToArray()));
            var warnings = g.Warnings.Concat(body.Warnings).Concat(game?.Warnings ?? []).Concat(MissingPluginsOf(named, game)).ToList();
            foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
            return warnings.Count == 0 ? 0 : 1;
        }
        case "walk":
        {
            var (c, g) = Load(args[1]);
            var body = ParseBody(c, g);
            PrintWalk(FileName(args[1]), g, body);
            return g.Warnings.Count + body.Warnings.Count == 0 ? 0 : 1;
        }
        case "compare" when Opt(args, "--plugin") is string plugin:
            return Grouped(args)
                ? CompareRecords(plugin, Labeled("Bad"), Labeled("Good"), ("Records in every bad save and no good one",
                    "Records in every good save and no bad one", "Other records that differ between every good save and every bad one"))
                : CompareRecords(plugin, [("A", args[1])], [("B", args[2])],
                    ("Records in A only", "Records in B only", "Records in both that differ"));
        case "compare" when Grouped(args):
            return CompareGroups(SaveGroup(args, "--good"), SaveGroup(args, "--bad"));
        case "compare" when args.Length >= 3:
        {
            var (ca, a) = Load(args[1]);
            current = args[2];
            var (cb, b) = Load(args[2]);
            if (args.Contains("--quests")) return CompareQuests(ca, a, cb, b);
            Compare.Print(args[1], ca, a, args[2], cb, b, redact);
            foreach (var w in a.Warnings) Console.Error.WriteLine($"warning: A: {w}");
            foreach (var w in b.Warnings) Console.Error.WriteLine($"warning: B: {w}");
            if (args.Contains("--data")) Console.Error.WriteLine("note: --data does nothing here: compare shows names only with --quests or --plugin");
            return a.Warnings.Count + b.Warnings.Count > 0 ? 1 : 0;
        }
        case "extract" when args.Length >= 3:
        {
            // The same name checks as --log; then, as before, an existing file is never replaced.
            if (OutPath.Problem(args[2], [args[1]]) is string why)
            {
                Console.Error.WriteLine($"error: extract {Scrub(args[2])}: won't write there, because {why}");
                Console.Error.WriteLine("fix: give extract a new file name, for example save-data.bin");
                return 2;
            }
            if (File.Exists(args[2]))
            {
                Console.Error.WriteLine($"error: extract {Scrub(args[2])}: refusing to overwrite an existing file");
                Console.Error.WriteLine("fix: give extract a new output file name");
                return 2;
            }
            MustExist(args[1]);
            var c = SfsContainer.Load(args[1]);
            writing = true;
            using (var fs = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write))
                fs.Write(c.Inner);
            // --redact: the output name is often the save's name, so it is hidden too.
            try { Console.WriteLine($"wrote {c.Inner.LongLength:N0} bytes to {(redact ? "(file)" : args[2])}"); }
            catch (IOException e)
            {
                // The file is written and closed: the error is about the screen output, not about it or the save.
                string error = $"extract {Scrub(args[2])}: the output file is complete, but the result line couldn't be printed: {Scrub(e.Message)}";
                Console.Error.WriteLine($"error: {error}");
                Console.Error.WriteLine("fix: nothing has to be run again; to see the line, send the screen output to a place with room");
                Log($"error: {error}");
                return 3;
            }
            return 0;
        }
        default:
            Console.Error.WriteLine($"error: {(firstHidden ? HiddenCommand : $"unknown command or missing argument: {first}")}");
            Console.Error.WriteLine("fix: use a command from the usage below");
            rawErr.WriteLine($"\n{Usage}");
            return 2;
    }
}

// Its message doesn't hold the path, as .NET's own does: --redact can't tell that a mistyped name is a save's.
void MustExist(string path)
{
    if (!File.Exists(path))
        throw new FileNotFoundException($"no such file{(Directory.Exists(path) ? " (it is a folder; give one .sfs file)" : "")}", path);
}

(SfsContainer, SaveGame) Load(string path)
{
    current = path;
    MustExist(path);
    var t = clock.ElapsedMilliseconds;
    var (c, g) = SaveFile.Open(path);
    Log($"{(redact ? Hidden(path) : Path.GetFileName(path))}: {c.FileSize:N0} bytes, BCPS v{c.Version}, {c.ChunkSizes.Length} chunks " +
        $"({c.StoredChunks} stored) -> {c.Inner.LongLength:N0} bytes, {clock.ElapsedMilliseconds - t} ms");
    Log($"header: engine {g.EngineVersion}, save version {g.SaveVersion}, game {g.CurrentGameVersion}, " +
        $"{g.Plugins.Count} plugins ({g.Plugins.Count(p => p.Kind == "full")} full, {g.Plugins.Count(p => p.Kind == "medium")} medium, " +
        $"{g.Plugins.Count(p => p.Kind == "light")} light), {g.Warnings.Count} warning(s)");
    return (c, g);
}

SaveBody ParseBody(SfsContainer c, SaveGame g)
{
    var t = clock.ElapsedMilliseconds;
    var b = SaveBody.Parse(c.Inner, g);
    Log($"body: {b.FormIds.Length:N0} form IDs, {b.TypeGroups.Count} type groups, {b.Records.Count:N0} change records " +
        $"(slot [9] = {g.ChangeFormCount:N0}), end 0x{b.ChangeFormsEnd:X} (slot [5] = 0x{g.LocationTable[5]:X}), " +
        $"{b.Warnings.Count} warning(s), {clock.ElapsedMilliseconds - t} ms");
    return b;
}

GameData? Game(string[] a)
{
    int i = Array.IndexOf(a, "--data");
    if (i < 0) return null;
    string dir = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[i + 1] : "auto";
    if (dir.Equals("auto", StringComparison.OrdinalIgnoreCase))
    {
        string before = current;
        current = "--data auto";
        dir = DataFolder.Find(Log) ?? throw new DirectoryNotFoundException(
            "no Starfield Data folder found (looked at STARFIELD_DATA, the Steam libraries and X:\\XboxGames\\Starfield\\Content\\Data)");
        current = before;   // an error after this point is about the save again, not the search
    }
    if (!Directory.Exists(dir))
    {
        current = dir;
        throw new DirectoryNotFoundException("the --data folder doesn't exist");
    }
    Log($"--data: {dir}");
    // The game has two Data folders: when --data is the one in Documents, the second one is the game's own.
    (string?, string)? SecondFolder()
    {
        bool isDocuments = DataFolder.IsDocuments(dir);
        // STARFIELD_DATA can name the Data folder in Documents, so the search for the game's own goes on past --data.
        string? second = isDocuments ? DataFolder.Candidates().FirstOrDefault(d => GameData.HasFile(d, "Starfield.esm") && !OutPath.Same(d, dir))
                                     : DataFolder.InDocuments(dir);
        if (second == null && !isDocuments) return null;
        // The path can hold the Windows user name, and nobody typed it, so the warning about a master in neither folder
        // names the folder without it, and so does the log with --redact.
        string name = isDocuments ? "the game's own Data folder" : @"Documents\My Games\Starfield\Data";
        Log(second == null ? $"masters that aren't there: {name} wasn't found"
                           : $"masters that aren't there are looked for in {(redact ? name : second)}");
        return (second, name);
    }
    var game = new GameData(dir, Opt(a, "--lang") ?? "en") { Log = Log, FindMastersDir = SecondFolder };
    // Printed with the other warnings at the end, and counted in the exit code like them.
    if (!GameData.HasFile(dir, "Starfield.esm"))
        game.Warnings.Add(DataFolder.IsDocuments(dir)
            ? $"{dir} has no Starfield.esm: it is the Data folder in Documents, so the game's own records have no names; for those, give the game's own Data folder"
            : $"{dir} has no Starfield.esm; is it the game's Data folder?");
    return game;
}

int CompareQuests(SfsContainer ca, SaveGame a, SfsContainer cb, SaveGame b)
{
    current = args[1];
    var bodyA = ParseBody(ca, a);
    var questsA = QuestCompare.SaveQuests.Read(ca.Inner, bodyA);
    current = args[2];
    var bodyB = ParseBody(cb, b);
    var questsB = QuestCompare.SaveQuests.Read(cb.Inner, bodyB);
    var rows = QuestCompare.Between(questsA, questsB);
    var game = Game(args);
    var notes = LoadQuestNames(rows.Select(r => r.Form).ToList(), game);
    Console.WriteLine($"A  {FileName(args[1])}");
    Console.WriteLine($"B  {FileName(args[2])}");
    Console.WriteLine();
    QuestCompare.Print(rows, a, b, f => game?.Describe(f) ?? "");
    foreach (var e in questsA.Errors) Console.Error.WriteLine($"not decoded, so not compared: A: {e}");
    foreach (var e in questsB.Errors) Console.Error.WriteLine($"not decoded, so not compared: B: {e}");
    int failed = questsA.Errors.Count + questsB.Errors.Count;
    string result = $"{questsA.ByKey.Count} quest records in A, {questsB.ByKey.Count} in B: {rows.Count} quests differ, {failed} records not decoded";
    Console.Error.WriteLine(result);
    Log($"compare --quests: {result}");
    var warnings = a.Warnings.Concat(bodyA.Warnings).Select(w => $"A: {w}").Concat(b.Warnings.Concat(bodyB.Warnings).Select(w => $"B: {w}"))
        .Concat(game?.Warnings ?? []).Concat(notes).ToList();
    foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
    return failed + warnings.Count > 0 ? 1 : 0;
}

int CompareGroups(List<string> good, List<string> bad)
{
    var warnings = new List<string>();
    int failed = 0;
    // One save at a time: only its quest states are kept, not its unpacked data.
    List<QuestCompare.SaveQuests> ReadAll(List<string> paths, string group) => paths.Select((path, i) =>
    {
        var (c, g) = Load(path);
        var body = ParseBody(c, g);
        var quests = QuestCompare.SaveQuests.Read(c.Inner, body);
        Console.WriteLine($"{group} {i + 1}  {FileName(path)}");
        foreach (var e in quests.Errors) Console.Error.WriteLine($"not decoded, so not compared: {group} {i + 1}: {e}");
        failed += quests.Errors.Count;
        warnings.AddRange(g.Warnings.Concat(body.Warnings).Select(w => $"{group} {i + 1}: {w}"));
        return quests;
    }).ToList();
    var rows = QuestCompare.Split(ReadAll(good, "Good"), ReadAll(bad, "Bad"));
    var game = Game(args);
    var notes = LoadQuestNames(rows.Select(r => r.Form).ToList(), game);
    Console.WriteLine();
    QuestCompare.Print(rows, f => game?.Describe(f) ?? "");
    string result = $"{good.Count} good and {bad.Count} bad saves: {rows.Count} quests tell them apart, {failed} records not decoded";
    Console.Error.WriteLine(result);
    Log($"compare --quests: {result}");
    warnings.AddRange((game?.Warnings ?? []).Concat(notes));
    foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
    return failed + warnings.Count > 0 ? 1 : 0;
}

/// <summary>The saves of --good or --bad with their labels: Good 1, Good 2 and so on.</summary>
List<(string Label, string Path)> Labeled(string group) =>
    [.. SaveGroup(args, $"--{group.ToLowerInvariant()}").Select((path, i) => ($"{group} {i + 1}", path))];

int CompareRecords(string plugin, List<(string Label, string Path)> first, List<(string Label, string Path)> second,
                   (string First, string Second, string Others) titles)
{
    var warnings = new List<string>();
    bool listed = false;
    // One save at a time: only the plugin's records are kept, not the save's unpacked data.
    List<SavedRecords> ReadAll(List<(string Label, string Path)> saves) => saves.Select(s =>
    {
        var (c, g) = Load(s.Path);
        var body = ParseBody(c, g);
        var records = SavedRecords.Read(s.Label, c.Inner, g, body, plugin);
        bool has = NotListed(g, plugin).Count == 0;
        listed |= has;
        Console.WriteLine($"{s.Label}  {FileName(s.Path)}  ({(has ? $"{records.ById.Count:N0} records of {plugin}" : $"{plugin} isn't in its plugin list")})");
        warnings.AddRange(g.Warnings.Concat(body.Warnings).Select(w => $"{s.Label}: {w}"));
        return records;
    }).ToList();
    var rows = RecordCompare.Between(ReadAll(first), ReadAll(second));
    if (!listed) warnings.Add($"{plugin} isn't in any of these saves' plugin lists, so no record matches; `dump` lists a save's plugins");
    var game = Game(args);
    game?.LoadMany(rows.Select(r => r.Form));
    Console.WriteLine();
    RecordCompare.Print(rows, titles, f => game?.Describe(f) ?? "");
    string result = $"{first.Count + second.Count} saves: {rows.Count} records of {plugin} differ";
    Console.Error.WriteLine(result);
    Log($"compare --plugin: {result}");
    warnings.AddRange((game?.Warnings ?? []).Concat(MissingPlugins(rows.Select(r => r.Form), game)));
    foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
    return warnings.Count > 0 ? 1 : 0;
}

// A ship's name is the player's own text, so --redact hides it like the player's name.
string ShipName(CustomShip s) => redact ? "(redacted)" : s.Name;

/// <summary>The one ship with this name (whatever its letter case) or form ID; null after an error that says why there isn't one.</summary>
FormRef? PickShip(string wanted, CustomShips custom, IReadOnlyList<OwnedShip>? owned)
{
    var found = custom.Ships.Where(s => s.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Select(s => s.Form).ToList();
    string hex = wanted.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? wanted[2..] : wanted;
    if (found.Count == 0 && uint.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier, null, out uint id))
        found = custom.Ships.Select(s => s.Form).Concat((owned ?? []).Select(s => s.Form)).Where(f => f.FormId == id).DistinctBy(f => f.FormId).ToList();
    if (found.Count == 1) return found[0];
    string shown = redact ? "(ship)" : $"\"{wanted}\"";
    if (found.Count == 0)
    {
        Console.Error.WriteLine($"error: --ship {shown}: the save has no ship with that name or form ID");
        Console.Error.WriteLine("fix: `sf-save-reader ships <file.sfs>` lists the ships with their form IDs. A ship that was never changed in the ship builder has no name there, so give its form ID; put a name with spaces in quotes");
        return null;
    }
    Console.Error.WriteLine($"error: --ship {shown}: {found.Count} ships have that name");
    foreach (var f in found)
        Console.Error.WriteLine($"  {f}  {Counted(custom.Find(f.FormId)!.Parts.Count, "part")}{(owned == null ? "" : owned.Any(s => s.Owned && s.Form.FormId == f.FormId) ? ", owned by the player" : ", not owned by the player")}");
    Console.Error.WriteLine($"fix: give --ship the form ID instead, for example --ship {found[0].FormId:X8}");
    return null;
}

string FileName(string path) => redact ? "(redacted)" : Path.GetFileName(path);

string Fix(Exception e)
{
    string m = e.Message;
    return e switch
    {
        _ when writing && args[0].Equals("ship-files", StringComparison.OrdinalIgnoreCase) =>
            "give ship-files a new folder that you can write to and that has room; the files listed above, if any, are complete",
        _ when writing => "give extract an output file in a folder that exists, that you can write to and that has room for it",
        FileNotFoundException or DirectoryNotFoundException when current.StartsWith("--data") || m.Contains("--data") || m.Contains("Data folder") =>
            "give the game's Data folder with --data <folder> (Steam: ...\\steamapps\\common\\Starfield\\Data; " +
            "Game Pass: X:\\XboxGames\\Starfield\\Content\\Data), or set STARFIELD_DATA",
        FileNotFoundException or DirectoryNotFoundException =>
            "check the path. Steam saves are in Documents\\My Games\\Starfield\\Saves; put the path in quotes if it has spaces",
        UnauthorizedAccessException =>
            "this account can't read the file; copy the save to a folder you own and run the reader on the copy",
        IOException => "close the program that has the file open (the game, an editor), or copy the save first",
        InvalidDataException when m.StartsWith("the container claims") =>
            "this file is not a Starfield save, or a damaged one; try another save, or copy it again from the game's Saves folder",
        InvalidDataException when m.Contains("newer than this reader") =>
            "look for a newer sf-save-reader release; this one knows saves up to Starfield 1.16.244",
        InvalidDataException when m.StartsWith("the save has no record of the player") || m.StartsWith("the player's record holds no inventory") =>
            "items needs a save that holds the player's record and inventory; try another save",
        InvalidDataException when m.StartsWith("the player's ") =>
            "look for a newer sf-save-reader release, or report the message at https://github.com/taosecurity/sf-save-reader/issues; the other commands still read this save",
        InvalidDataException when m.StartsWith("save version") && m.Contains("isn't supported") =>
            $"{tool} reads change records for save version {string.Join(", ", SaveBody.SupportedSaveVersions)} (seen from Starfield 1.16.236 on) only; `dump` still shows " +
            "the header and plugin list of older saves. Load the save in the current game and save again to update it",
        InvalidDataException or ArgumentException or OverflowException or OutOfMemoryException =>
            "is this a Starfield .sfs save? A cut-off copy, a Game Pass save still in its container (see the README, " +
            "\"Game Pass\") or another game's save gives this. Try another save; run with --verbose and include the log in a bug report",
        FormatException => "--type, --limit and --top take whole numbers, for example --type 8 or --limit 100",
        _ => "run again with --verbose (or --log <file>) to see what was read",
    };
}

/// <summary>Whether these are only --verbose, --redact and --log with its file. No log is written for --version.</summary>
static bool OnlyForEveryCommand(string[] a)
{
    for (int i = 0; i < a.Length; i++)
    {
        if (a[i] == "--log" && i + 1 < a.Length && !a[i + 1].StartsWith("--")) i++;
        else if (a[i] is not ("--verbose" or "--redact")) return false;
    }
    return true;
}

/// <summary>Whether --help, -h or /? stands in option position after the command. -h and /? don't count as the value
/// of an option that takes one (`--filter -h` filters by "-h"); --help can't be a value (a value never starts with --).</summary>
static bool AsksForHelp(string[] a)
{
    for (int i = 1; i < a.Length; i++)
        if (a[i] == "--help" || (a[i] is "-h" or "/?" && !TakesValue(a[i - 1]))) return true;
    return false;
}

/// <summary>Whether an option is followed by a value. --data isn't listed: its folder is optional (`--data -h` asks for help).</summary>
static bool TakesValue(string option) => option is "--log" or "--type" or "--plugin" or "--limit" or "--lang" or "--filter" or "--top" or "--ship";

/// <summary>The --limit of records and positions; none, or 0, lists everything.</summary>
static int Limit(string[] a) => Opt(a, "--limit") is string s && Number(s, "--limit") is > 0 and int n ? n : int.MaxValue;

static bool Take(List<string> a, string name)
{
    bool found = a.Remove(name);
    while (a.Remove(name)) { }
    return found;
}

/// <summary>Loads the quests' names, in one pass over each plugin. Returns the notes for the quests that get no name or
/// a wrong one.</summary>
static List<string> LoadQuestNames(List<FormRef> quests, GameData? game)
{
    var notes = new List<string>();
    if (game == null) return notes;
    foreach (var grp in quests.Where(f => game.HasPlugin(f.Plugin)).GroupBy(f => f.Plugin, StringComparer.OrdinalIgnoreCase))
        game.Load(grp.Key, grp.Select(f => f.LocalId).Distinct(), warnMissing: false);
    var missing = quests.Where(f => !f.IsNull && !f.IsCreated && !f.Plugin.StartsWith('?') && !game.HasPlugin(f.Plugin))
        .GroupBy(f => f.Plugin, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count()).ToList();
    if (missing.Count > 0)
        notes.Add($"{missing.Sum(x => x.Count())} quest record(s) belong to {missing.Count} plugin(s) that aren't in {game.DataDir}, " +
                  $"so they have no names {WhyMissing}: " +
                  string.Join(", ", missing.Take(5).Select(x => $"{x.Key} ({x.Count()})")) + (missing.Count > 5 ? ", ..." : ""));
    foreach (var f in quests)
        if (game.Get(f) is { Signature: not "QUST" } other)
            notes.Add($"{f}: the form is a {other.Signature} in {other.Plugin}, not a quest (the plugin changed since the save?)");
    return notes;
}

static bool IsCompare(string command) => command.Equals("compare", StringComparison.OrdinalIgnoreCase);

/// <summary>Whether compare gets its saves in two groups (--good, --bad) instead of as two files.</summary>
static bool Grouped(string[] a) => a.Contains("--good") || a.Contains("--bad");

/// <summary>The saves after --good or --bad, up to the next option.</summary>
static List<string> SaveGroup(string[] a, string name) =>
    a.SelectMany((s, i) => s == name ? a.Skip(i + 1).TakeWhile(x => !x.StartsWith("--")) : []).ToList();

static string? Opt(string[] a, string name)
{
    int i = Array.IndexOf(a, name);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
}

/// <summary>The note for records that belong to plugins missing from the Data folder (they get no names), or none.</summary>
static List<string> MissingPlugins(IEnumerable<FormRef> forms, GameData? game) => MissingPluginsOf(forms.Select(f => new[] { f }), game);

/// <summary>The same note for records that can name several forms each: a record counts once in the total, and once for each plugin.</summary>
static List<string> MissingPluginsOf(IEnumerable<FormRef[]> records, GameData? game)
{
    if (game == null) return [];
    // A plugin name starting with '?' is an index the save's own plugin list doesn't have: not a plugin of the Data folder.
    var missing = records.SelectMany((forms, i) => forms.Where(f => !f.IsNull && !f.IsCreated && !f.Plugin.StartsWith('?') && !game.HasPlugin(f.Plugin))
                                                        .Select(f => (Record: i, f.Plugin)))
        .GroupBy(x => x.Plugin, x => x.Record, StringComparer.OrdinalIgnoreCase)
        .Select(x => (Plugin: x.Key, Records: x.Distinct().ToList())).OrderByDescending(x => x.Records.Count).ToList();
    return missing.Count == 0 ? [] :
        [$"{missing.SelectMany(x => x.Records).Distinct().Count()} record(s) belong to {missing.Count} plugin(s) that aren't in {game.DataDir}, " +
         $"so they have no names {WhyMissing}: " +
         string.Join(", ", missing.Take(5).Select(x => $"{x.Plugin} ({x.Records.Count})")) + (missing.Count > 5 ? ", ..." : "")];
}

/// <summary>The note about the save's other plugins missing from the Data folder, whose changes to ship parts and weapons
/// the statistics lack, or none. Not a warning: most saves list a mod that was removed later. <see cref="StatWarnings"/> names the plugins of the parts that weren't found (<paramref name="named"/>) already.</summary>
static List<string> UnseenChanges(SaveGame g, IEnumerable<string> named, GameData game, string where)
{
    var missing = g.Plugins.Select(p => p.Name).Where(p => !game.HasPlugin(p)).Except(named, StringComparer.OrdinalIgnoreCase).ToList();
    return missing.Count == 0 ? [] :
        [$"{missing.Count} plugin(s) of the save aren't in {where}, so the statistics leave out any change they make to ship parts, weapons and the ship builder's rules {WhyMissing}: " +
         string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? ", ..." : "")];
}

/// <summary>A warning when --plugin names a plugin the save doesn't list (a typo gives no records, not silence).</summary>
static List<string> NotListed(SaveGame g, string? plugin) =>
    plugin == null || g.Plugins.Any(p => p.Name.Equals(plugin, StringComparison.OrdinalIgnoreCase)) ? []
        : [$"{plugin} isn't in the save's plugin list, so no record matches; `dump` lists the save's plugins"];

/// <summary>How many files a command takes, and its options without and with a value. No files: not a command.</summary>
static (int files, string[] flags, string[] values) CommandSpec(string cmd) => cmd switch
{
    "dump" => (1, ["--json", "--no-records"], []),
    "walk" => (1, [], []),
    "records" => (1, ["--json"], ["--type", "--plugin", "--limit", "--lang"]),
    "quests" => (1, ["--json", "--details"], ["--lang", "--filter"]),
    "positions" => (1, ["--json", "--placed"], ["--plugin", "--filter", "--limit", "--lang"]),
    "size" => (1, ["--json"], ["--top"]),
    "ships" or "outposts" => (1, ["--json"], ["--lang"]),
    "items" => (1, ["--json"], ["--lang", "--filter"]),
    "compare" => (2, ["--quests"], ["--plugin", "--lang"]),
    "ship" => (1, ["--json"], ["--ship", "--lang"]),
    "ship-files" => (2, [], ["--ship", "--lang"]),
    "extract" => (2, [], []),
    _ => (0, [], []),
};

/// <summary>An option as the messages and the log show it. With --redact, one written as --ship=NAME, or with no space at all,
/// shows no name, and any other ends at its first character that isn't a letter or a hyphen: a save's name can follow.</summary>
static string ShownOption(string a, bool redact) => redact && a.Length > 6 && a.StartsWith("--ship", StringComparison.OrdinalIgnoreCase) ? "--ship(ship)"
    : redact && a.StartsWith("--") ? a[..Math.Min(a.Length, 1 + a.TakeWhile(c => char.IsAsciiLetter(c) || c == '-').Count())] : a;

static bool IsCommand(string a) => CommandSpec(a.ToLowerInvariant()).files > 0;

/// <summary>The usage error in a command's arguments (the options for every command already taken out), or null,
/// with its fix (null when the error is about where the files go). An unknown command is left to Run(), which says so.</summary>
static (string Error, string? Fix)? CheckOptions(string[] a, bool redact)
{
    string cmd = a[0].ToLowerInvariant();
    var spec = CommandSpec(cmd);
    if (spec.files == 0) return null;
    bool grouped = cmd == "compare" && Grouped(a);
    string form = $"sf-save-reader {cmd} {(cmd == "compare" ? "<a.sfs> <b.sfs>" : cmd == "extract" ? "<file.sfs> <out.bin>" : cmd == "ship-files" ? "<file.sfs> <folder>" : cmd == "ship" ? "<file.sfs> --ship NAME" : "<file.sfs>")} [options]";
    if (grouped)
    {
        const string usage = "sf-save-reader compare --good <saves> --bad <saves> --quests (or --plugin NAME)";
        List<string> good = SaveGroup(a, "--good"), bad = SaveGroup(a, "--bad");
        const string once = "give each save once, after --good or after --bad";
        if (good.Count == 0 || bad.Count == 0) return ($"--good and --bad each need one or more saves: {usage}", null);
        if (!a.Contains("--quests") && !a.Contains("--plugin"))
            return ($"--good and --bad go with --quests or --plugin: {usage}", "add --quests, or --plugin with a plugin's file name");
        if (good.Concat(bad).Any(string.IsNullOrWhiteSpace))
            return ($"a save after --good or --bad has an empty name: {usage}", "give each save's file name; a variable or pattern in the command may have come out empty");
        // One save in both groups (a wildcard that matched too much) would leave nothing to find.
        int both = good.FindIndex(g => bad.Exists(b => OutPath.Same(g, b)));
        if (both >= 0)
            return (redact ? $"(save) is in both --good and --bad (Good {both + 1} and Bad {bad.FindIndex(b => OutPath.Same(good[both], b)) + 1})"
                           : $"{Path.GetFullPath(good[both])} is in both --good and --bad", once);
        // One save given twice would be counted as two saves that agree.
        foreach (var (name, label, group) in new[] { ("--good", "Good", good), ("--bad", "Bad", bad) })
            for (int i = 1; i < group.Count; i++)
            {
                int same = group.FindIndex(s => OutPath.Same(s, group[i]));   // the first place of this save
                if (same < i)
                    return (redact ? $"(save) is given more than once after {name} ({label} {same + 1} and {label} {i + 1})"
                                   : $"{Path.GetFullPath(group[i])} is given more than once after {name}", once);
            }
        spec.files = 0;   // every save belongs to a group
    }
    else if (a[1].StartsWith("--")) return ($"{ShownOption(a[1], redact)} comes before the save file: {form}", null);
    // compare and extract read their two files from the first two places, so an option may not come between them.
    if (spec.files == 2 && (a.Length < 3 || a[2].StartsWith("--")))
        return ($"'{cmd}' needs its {(cmd == "ship-files" ? "save file and folder" : "two files")} right after the command: {form}", null);
    int files = 0;
    for (int i = 1; i < a.Length; i++)
    {
        string s = a[i];
        if (!s.StartsWith("--"))
        {
            if (++files > spec.files)
                return ($"unexpected argument '{(redact ? "(save)" : s)}' for '{cmd}'",
                        grouped ? "every save goes after --good or --bad, and a path with spaces goes in quotes"
                                : cmd is "ship" or "ship-files" ? "write --ship before the ship's name or form ID, and put a path or name with spaces in quotes"
                                : "remove it, or if it is part of a path with spaces, put the whole path in quotes");
            continue;
        }
        if (s == "--data")   // an option for every command; its folder is optional (Game())
        {
            if (i + 1 < a.Length && !a[i + 1].StartsWith("--")) i++;
            continue;
        }
        if (spec.flags.Contains(s)) continue;
        if (grouped && s is "--good" or "--bad")
        {
            while (i + 1 < a.Length && !a[i + 1].StartsWith("--")) i++;
            continue;
        }
        if (!spec.values.Contains(s)) return ($"unknown option {ShownOption(s, redact)} for '{cmd}'", "check the spelling of the option");
        if (i + 1 >= a.Length || a[i + 1].StartsWith("--")) return ($"{s} needs a value", $"write the value right after {s}");
        string v = a[++i];
        if (s is "--type" or "--limit" or "--top" && !(int.TryParse(v, out int n) && n >= 0))
            return ($"{s} needs a whole number, not '{v}'",
                    $"give {s} a whole number of 0 or more, for example {s} {(s == "--type" ? 8 : s == "--top" ? 20 : 100)}");
        // Created objects have no plugin, so an empty name would list them.
        if (s == "--plugin" && string.IsNullOrWhiteSpace(v))
            return ("--plugin needs a plugin's file name, for example --plugin MyMod.esm", "give the plugin's name after --plugin; `dump` lists a save's plugins");
        if (s == "--ship" && Array.IndexOf(a, s) < i - 1)
            return ("--ship is given more than once", $"give one --ship; run {cmd} once for each ship");
        if (s == "--ship" && string.IsNullOrWhiteSpace(v))
            return ("--ship needs a ship's name or form ID", "give the name or form ID after --ship; `ships` lists them");
        if (s == "--lang" && !string.IsNullOrWhiteSpace(v) && !GameData.IsLanguageCode(v))
            return ($"--lang \"{v}\" isn't a language code; give one such as en, de or fr", "leave --lang out for English, or give a code such as de");
    }
    if (cmd == "ship" && !a.Contains("--ship"))
        return ($"'ship' needs --ship with a ship's name or form ID: {form}", "add --ship with the name or form ID; `ships` lists them");
    if (cmd == "compare" && a.Contains("--quests") && a.Contains("--plugin"))
        return ("compare takes --quests or --plugin, not both; run it once for each", "take out --quests or --plugin");
    if (cmd == "compare" && a.Contains("--lang") && !a.Contains("--quests") && !a.Contains("--plugin"))
        return ("--lang goes with --quests or --plugin: sf-save-reader compare <a.sfs> <b.sfs> --quests --data --lang de", "add --quests or --plugin NAME, or take out --lang");
    if (cmd == "dump" && a.Contains("--no-records") && !a.Contains("--json"))
        return ("--no-records goes with --json: sf-save-reader dump <file.sfs> --json --no-records", "add --json, or take out --no-records");
    return null;
}

static int Number(string s, string option) =>
    int.TryParse(s, out int n) && n >= 0 ? n : throw new FormatException($"{option} needs a whole number, not '{s}'");

/// <summary>An angle in radians as degrees rounded to 0.01, or null when the save doesn't store it.</summary>
static double? Deg(float? radians) => radians is float a ? Math.Round(Positions.Degrees(a), 2) + 0.0 : null; // + 0.0: -0.0 becomes 0

/// <summary>Angles in radians as degrees for the text output, "-" for one the save doesn't store:
/// "angles x - y - z 212.9".</summary>
static string AnglesText(float? x, float? y, float? z)
{
    // A small negative angle rounds to "-0.0"; it is shown as 0.0.
    static string One(float? r) => r is float a ? Positions.Degrees(a).ToString("F1") is "-0.0" ? "0.0" : Positions.Degrees(a).ToString("F1") : "-";
    return $"angles x {One(x)} y {One(y)} z {One(z)}";
}

/// <summary>The form of a plugin's record that no save names, for a lookup in the game's plugins.</summary>
static FormRef FormOf(FormKey k) => new() { FormId = k.LocalId | 0x01000000, Plugin = k.Plugin, LocalId = k.LocalId };

/// <summary>"1 part", "2 parts".</summary>
static string Counted(int n, string thing) => $"{n:N0} {thing}{(n == 1 ? "" : "s")}";

static string StatNumber(double v) => v.ToString("#,0.####");

/// <summary>What makes a ship's statistics incomplete or doubtful.</summary>
static List<string> StatWarnings(ShipStats s)
{
    var list = new List<string>();
    if (s.NotFound.Count > 0)
        list.Add($"the statistics are incomplete: {s.NotFound.Count} part(s) weren't found (" +
                 string.Join(", ", s.NotFound.GroupBy(p => p.Form.IsNull || p.Form.IsCreated ? "in no plugin" : p.Form.Plugin, StringComparer.OrdinalIgnoreCase)
                     .Select(x => $"{x.Count()} {(x.Key == "in no plugin" ? "" : "from ")}{x.Key}")) +
                 "). Every sum can be too low, the class can be wrong, a weapon group can miss some of its weapons, and the speeds leave out any engine among them");
    foreach (var w in s.WeaponsNotFound) list.Add($"the weapon {w} wasn't found, so its group has no numbers");
    foreach (var x in s.NotUnderstood)
        list.Add($"the equipment module in part {x.Module.Part.Id} has an effect {(x.Effect.Statistic is { } k ? $"on the {k.Label} that this reader can't work out" : "whose record wasn't found or can't be read")}, so the statistics leave it out");
    if (s.Unusable.Count > 0) list.Add($"a number in {string.Join(", ", s.Unusable)} can't be used, because it names a curve table or isn't finite, so the statistics can be off");
    return list;
}

/// <summary>What the statistics are, and which plugins override the records behind them.</summary>
static string[] StatNotes(ShipStats? s)
{
    if (s == null) return [];
    var notes = new List<string>
    {
        "the statistics are values before skills, crew and power settings. The weapon numbers come from the game's records and weren't compared with the numbers the game shows.",
    };
    if (s.All().Any(v => IsSpeedRating(v.Kind) && v.Highest > v.Value))
        notes.Add("parts of the ship have different speed or boost ratings. Of each rating, the game takes the lowest.");
    if (s.Weapons.Where(w => w.Missile).Select(w => w.Number).ToList() is { Count: > 0 } missiles)
        notes.Add($"no damage is shown for weapon {string.Join(" and ", missiles.Select(n => $"group {n}"))}, which fires missiles or torpedoes: their damage is in the record of their explosion, which this reader doesn't read.");
    foreach (var w in s.Weapons.Where(w => w.Weapon == null && s.NotFound.All(p => p.Id != w.Part)))
        notes.Add($"weapon group {w.Number} shows no numbers, because the record of its part names no weapon.");
    var changed = s.Changed.Select(c => (Plugin: c.Record.ChangedBy, May: c.Record.MayAlsoWin, Sets: (string?)null))
        .Concat(s.ChangedSettings.Select(c => (c.Setting.Plugin, May: c.Setting.MayAlsoWin, Sets: (string?)$"{c.Name} to {c.Setting.Value:0.############}")));
    foreach (var x in changed.GroupBy(c => (c.Plugin, May: string.Join(" or ", c.May))))
        notes.Add($"{x.Count()} record(s) behind the statistics (parts, weapons, module effects or rules of the ship builder) are used as {x.Key.Plugin} has them{(x.Key.May.Length > 0 ? $", a guess: {x.Key.May} may win instead" : "")}. That may change the numbers, or only something else." +
                  (x.Any(c => c.Sets != null) ? $" It sets {string.Join(" and ", x.Where(c => c.Sets != null).Select(c => c.Sets))}." : ""));
    return [.. notes];
}

// + 0.0: a small negative number rounds to -0.0, which becomes 0.
static string PlaceText(float x, float y, float z) => string.Join("  ", new[] { ("x", x), ("y", y), ("z", z) }.Select(a => $"{a.Item1} {Math.Round(a.Item2, 2) + 0.0,7:F2}"));

static string PaintText(ShipPart p) => p.Paint is not { } paint ? "default"
    : string.Join(" ", paint.Select(c => c == null ? "-" : "#" + string.Concat(c.Select(v => $"{(int)Math.Round(Math.Clamp(v, 0, 1) * 255):X2}"))));

object ShipJson(ShipView v, GameData? game)
{
    string Name(FormKey k) => game?.Get(k.Plugin, k.LocalId)?.Name ?? "";
    object Item(FormRef f) => new { form = f.ToString(), plugin = f.Plugin, localId = $"{f.LocalId:X}", name = game?.Get(f)?.Name ?? "" };
    return new
    {
        name = v.Ship == null ? null : ShipName(v.Ship), form = v.Form.ToString(), formId = $"{v.Form.FormId:X8}", plugin = v.Form.Plugin, localId = $"{v.Form.LocalId:X}",
        owned = v.OwnedKnown ? v.Mine?.Owned ?? false : (bool?)null, homeShip = v.OwnedKnown ? v.Mine?.Home ?? false : (bool?)null,
        template = v.Template is { } t ? new { plugin = t.Plugin, localId = $"{t.LocalId:X}", name = game?.Describe(game.Get(t.Plugin, t.LocalId)) ?? "" } : null,
        hasPartList = v.Ship != null,
        parts = v.Ship?.Parts.Select(p => new { id = p.Id, part = Item(p.Form), position = p.Position, rotation = p.Rotation, paint = p.Paint }),
        weaponGroups = v.Ship?.WeaponGroups.Select((part, i) =>
        {
            var w = v.Stats?.Weapons.FirstOrDefault(x => x.Number == i + 1);
            return new
            {
                part, parts = w?.Parts, weapon = w?.Weapon is { } k ? new { plugin = k.Plugin, localId = $"{k.LocalId:X}", name = Name(k) } : null, powerEach = w?.PowerEach, powerTotal = w?.PowerTotal,
                damage = w?.Numbers?.Damage, shieldDamage = w?.Numbers == null ? null : Damage(w.Numbers, ShipStats.ShieldDamage),
                emDamage = w?.Numbers == null ? null : Damage(w.Numbers, ShipStats.EmDamage),
                firing = w?.Numbers == null ? null : Firing(w.Numbers), shotsPerSecond = w?.Numbers?.ShotsPerSecond,
                burstCount = w?.Numbers is { FiringType: 1 } ? w.Numbers.BurstCount : null, burstDelay = w?.Numbers is { FiringType: 1 } ? w.Numbers.BurstDelay : null,
                minRange = w?.Numbers?.MinRange, maxRange = w?.Numbers?.MaxRange, outOfRangeDamageMult = w?.Numbers?.OutOfRangeMult,
                critDamageMult = w?.Numbers?.CritMult, magazine = w?.Numbers?.Magazine, rechargeTime = w?.Numbers?.RechargeTime, rechargeDelay = w?.Numbers?.RechargeDelay,
            };
        }),
        interiorCell = v.Cell is FormRef c ? $"{c.FormId:X8}" : null,
        objects = v.Objects.Select(o => new
        {
            formId = $"{o.Form.FormId:X8}", item = Item(o.Base!.Value), placed = o.Decoration, position = new[] { o.Position.X, o.Position.Y, o.Position.Z },
            rotation = new[] { o.Position.AngleX ?? 0, o.Position.AngleY ?? 0, o.Position.AngleZ ?? 0 }, scale = o.Scale,
        }),
        unnamedObjects = v.Unnamed, removedObjects = v.Removed,
        statistics = v.Stats is not { } s ? null : new
        {
            shipClass = s.Class, engines = s.Engines, partsNotFound = s.NotFound.Count,
            jumpRange = s.Jump is { } j ? new { lightYears = j.LightYears, inShipBuilder = j.InShipBuilder, tooHeavy = j.TooHeavy, gravDrives = j.GravDrives } : null,
            mobility = s.Mobility is { } m ? new { value = m.Value, lowBelow = m.LowBelow, low = m.Low } : null,
            landing = s.Landing is { } l ? new { rating = l.Rating, needed = l.Needed, enough = l.Enough } : null,
            // Why the numbers above that are null aren't shown.
            missing = s.Missing,
            equipmentModules = s.Modules.Select(x => new
            {
                part = x.Part.Id, module = Item(x.Part.Form), doesMore = x.DoesMore,
                effects = x.Effects.Select(e => new { statistic = e.Statistic?.Key, change = Math.Round(e.Change, 4), percent = e.Percent, counted = e.Use == EffectUse.Counted }),
            }),
            values = s.All().ToDictionary(x => x.Kind.Key, x => IsSpeedRating(x.Kind) && x.Kind.Key != "topSpeed"
                ? (object)new { lowest = x.Value, highest = x.Highest } : x.Value),
        },
    };
}

/// <summary>A speed or boost rating, of which the game takes the lowest.</summary>
static bool IsSpeedRating(StatKind k) => k.Key is "topSpeed" or "reverseSpeed" or "strafeSpeed" or "boostSpeed" or "boostFuel" or "boostRecharge";

static string JumpText(ShipStats s) => s.Jump switch
{
    null => $"not shown: {s.Missing["jumpRange"]}",
    { GravDrives: 0 } => "none: the ship has no grav drive",
    { GravDrives: > 1 } j => $"0 light years in the ship builder, because the ship has {j.GravDrives:N0} grav drives",
    { TooHeavy: true } j => $"{j.InShipBuilder} light years in the ship builder: too heavy to grav jump without skills" +
        (s.Modules.Any(m => m.Effects.Any(e => e.Use == EffectUse.Counted && e.Statistic!.Key == "mass")) ? " (it leaves out what modules do to the mass)" : ""),
    { } j when j.LightYears != j.InShipBuilder => $"{j.LightYears} light years ({j.InShipBuilder} in the ship builder, which leaves out what modules do to the mass)",
    { } j => $"{j.LightYears} light years",
};

static string MobilityText(ShipStats s) => s.Mobility is not { } m ? $"not shown: {s.Missing["mobility"]}"
    : $"{m.Value} of 100{(m.LowBelow is int low ? $"{(m.Low ? ", low" : "")} (below {low} is low for class {s.Class})" : "")}";

static string LandingText(ShipStats s) => s.Landing is not { } l ? $"not shown: {s.Missing["landing"]}; the parts that were read give a rating of {StatNumber(s.All().First(x => x.Kind.Key == "landerThrust").Value)}"
    : $"{(l.Enough ? "enough" : "not enough")}: rating {StatNumber(l.Rating)}, {(!l.Enough && StatNumber(l.Needed) == StatNumber(l.Rating) ? "just over " : "")}{StatNumber(l.Needed)} needed";

/// <summary>What a module does to the statistics, such as "mass -20%, reactor power +1".</summary>
static string EffectsText(EquipmentModule m) => string.Join(", ", m.Effects.Select(e =>
    $"{e.Statistic?.Label ?? "an effect"}{(e.Change == 0 ? "" : $" {(e.Change > 0 ? "+" : "")}{StatNumber(e.Percent ? e.Change * 100 : e.Change)}{(e.Percent ? "%" : "")}")}" +
    e.Use switch { EffectUse.Replaced => " (not counted: the game takes only one module of this kind)", EffectUse.NotUnderstood => " (not counted)", _ => "" })) +
    (m.DoesMore ? ", and something that isn't in these numbers" : "");

static uint? Damage(WeaponNumbers w, uint type) => w.DamageTypes.TryGetValue(new("Starfield.esm", type), out uint v) ? v : null;
static string? Firing(WeaponNumbers w) => w.FiringType switch { 0 => "single", 1 => "burst", 2 => "automatic", _ => null };

/// <summary>What stands for the template of a ship when it isn't known.</summary>
static string NoTemplate(FormRef ship, GameData? game) => ship.IsCreated ? "a template the save doesn't name"
    : game == null ? "a template its plugin names (--data shows it)" : "a template that wasn't found in the Data folder";

void PrintShip(ShipView v, GameData? game)
{
    string Named(FormRef f) => f.IsNull ? "(no form)" : f.IsCreated ? $"{f}" : $"{f.Plugin}:{f.LocalId:X}{(game?.Describe(f) is { Length: > 0 } n ? "  " + n : "")}";
    string Key(FormKey k) => $"{k}{(game?.Describe(game.Get(k.Plugin, k.LocalId)) is { Length: > 0 } n ? "  " + n : "")}";
    string owner = !v.OwnedKnown ? "whether the player owns it isn't known (see the warning)"
        : (v.Mine is { Owned: true } ? "owned by the player" : "not owned by the player") + (v.Mine is { Home: true } ? ", the home ship" : "");
    Console.WriteLine($"Ship            {(v.Ship == null ? "" : $"\"{ShipName(v.Ship)}\"  ")}{v.Form}, {owner}");
    Console.WriteLine($"Made from       {(v.Template is { } t ? Key(t) : NoTemplate(v.Form, game))}");
    if (v.Ship == null) Console.WriteLine($"Parts           not in the save: {NoPartList}");
    else
    {
        Console.WriteLine($"Parts           {v.Ship.Parts.Count:N0} (number, position, angles in degrees, paint, part)");
        foreach (var p in v.Ship.Parts)
            Console.WriteLine($"  {p.Id,3}  {PlaceText(p.Position[0], p.Position[1], p.Position[2])}  {AnglesText(p.Rotation[0], p.Rotation[1], p.Rotation[2])}  " +
                              $"paint {PaintText(p)}  {Named(p.Form)}");
        Console.WriteLine("Weapon groups");
        for (int i = 0; i < v.Ship.WeaponGroups.Count; i++)
        {
            int? part = v.Ship.WeaponGroups[i];
            Console.WriteLine($"  {i + 1}  {(part is int n ? $"part {n}, {Named(v.Ship.Parts[n].Form)}" : "empty")}");
            if (v.Stats?.Weapons.FirstOrDefault(w => w.Number == i + 1) is not { Weapon: not null } g) continue;
            Console.WriteLine($"     {g.Parts.Count:N0} on the ship ({(g.Parts.Count == 1 ? "part" : "parts")} {string.Join(", ", g.Parts)}){(g.PowerTotal is double all ? $", power {(g.PowerEach is double pw ? $"{StatNumber(pw)} each, " : "")}{StatNumber(all)} in all" : "")}");
            if (g.Numbers is not { } w) continue;
            string One(string label, double? value) => value is double x ? $"{label} {StatNumber(x)}" : "";
            Console.WriteLine("     each: " + string.Join(", ", new[]
            {
                One("hull damage", w.Damage), One("shield damage", Damage(w, ShipStats.ShieldDamage)), One("EM damage", Damage(w, ShipStats.EmDamage)),
                Firing(w) is string f ? $"{f}{(w.FiringType == 1 ? $" of {w.BurstCount}" : "")}" : "", One("shots per second", w.ShotsPerSecond),
                w.MinRange is float a && w.MaxRange is float b ? $"range {StatNumber(a)} to {StatNumber(b)}" : "", One("critical hit x", w.CritMult), One("magazine", w.Magazine is 0 ? null : w.Magazine),
            }.Where(x => x.Length > 0)));
        }
    }
    int decorations = v.Objects.Count(o => o.Decoration);
    Console.WriteLine($"Objects inside  {(v.CellsUnread ? "not known: the ships' interior cells can't be read (see the warning)" : v.Cell == null ? "not known: the save names no interior cell for the ship" : $"{v.Objects.Count:N0} that the save names{(v.Objects.Count == 0 ? "" : $", {decorations:N0} of them placed in decorating mode")}")}");
    foreach (var o in v.Objects.OrderByDescending(o => o.Decoration))
        Console.WriteLine($"  {(o.Decoration ? "placed" : "other "),-6}  {PlaceText(o.Position.X, o.Position.Y, o.Position.Z)}  " +
                          $"{AnglesText(o.Position.AngleX ?? 0, o.Position.AngleY ?? 0, o.Position.AngleZ ?? 0)}{(o.Scale == 1 ? "" : $"  scale {o.Scale:F2}")}  {Named(o.Base!.Value)}");
    if (v.Unnamed > 0) Console.WriteLine(v.Unnamed == 1 ? "  1 more has a position, but its record doesn't say what it is" : $"  {v.Unnamed:N0} more have a position, but their records don't say what they are");
    if (v.Removed > 0) Console.WriteLine(v.Removed == 1 ? "  1 more is marked as deleted or disabled, so it isn't in the ship any more" : $"  {v.Removed:N0} more are marked as deleted or disabled, so they aren't in the ship any more");
    if (v.Stats is { } s)
    {
        Console.WriteLine("Statistics (before skills, crew and power settings)");
        void Line(string label, string text) => Console.WriteLine($"    {label,-26} {text}");
        var all = s.All();
        string Number(string key) => StatNumber(all.First(x => x.Kind.Key == key).Value);
        foreach (var heading in all.GroupBy(x => x.Kind.Heading))
        {
            Console.WriteLine($"  {heading.Key}");
            if (heading.Key == "Core") Line("class", s.Class ?? (s.HasReactor ? "the reactor has none" : "none of the parts has one"));
            if (heading.Key == "Movement")
            {
                Line("jump range", JumpText(s));
                Line("mobility", MobilityText(s));
                Line("landing gear", LandingText(s));
                Line("engines", s.Engines.ToString("N0"));
            }
            // The game's own screens show these numbers together, so the ones a line names have no line of their own.
            foreach (var x in heading)
                if (x.Kind.Key == "cargo") Line("cargo", $"{Number("totalCargo")}, {s.Whole(ShipStats.ShieldedCargo):N0} of it shielded");
                else if (x.Kind.Key == "crew") Line("crew", $"{Number("crew")}, the lower of crew stations {s.Whole(ShipStats.CrewStations):N0} and crew rating {s.Whole(ShipStats.CrewRating):N0}");
                else if (x.Kind.Key is not ("shieldedCargo" or "totalCargo" or "crewStations" or "crewRating" or "landerThrust")) Line(x.Kind.Label, StatNumber(x.Value));
        }
        if (s.Modules.Count > 0)
        {
            string Module(EquipmentModule m) => game?.Get(m.Part.Form)?.Name is { Length: > 0 } n ? n : $"{m.Part.Form.Plugin}:{m.Part.Form.LocalId:X}";
            Console.WriteLine("  Equipment modules");
            foreach (var m in s.Modules.Where(m => m.Effects.Count > 0)) Line(Module(m), EffectsText(m));
            foreach (var others in s.Modules.Where(m => m.Effects.Count == 0).GroupBy(m => m.DoesMore ? "they work in another way" : "their records name no effect", Module))
                Console.WriteLine($"    not in these numbers, because {others.Key}: {string.Join(", ", others)}");
        }
        foreach (var w in StatWarnings(s)) Console.WriteLine($"  {char.ToUpperInvariant(w[0])}{w[1..]}.");
    }
    else if (v.Ship != null) Console.WriteLine($"Statistics      {(game == null ? "need --data (the game's Data folder)" : "not shown (see the warning)")}");
    foreach (var n in StatNotes(v.Stats)) Console.WriteLine($"Note: {n}");
}

/// <summary>What the output of ships can't say, printed with every run.</summary>
static string[] ShipNotes() =>
[
    NoPartList,
    "the counts of scripted ship parts cover every place the save keeps these scripts for: other people's ships too, and some places that aren't ships. This reader can't tell which ship a scripted part belongs to.",
];

/// <summary>What the output of items can't say, printed with every run.</summary>
static string[] ItemNotes() =>
    ["the list is the player's whole inventory in the save, which may not be exactly what the game's inventory screen shows. An item that has been changed or renamed is listed under the name of its record."];

/// <summary>What the output of outposts can't say, printed with every run.</summary>
static string[] OutpostNotes() =>
[
    "the object counts are a floor. An object is linked when its record names the beacon, and some objects near a beacon don't: they are the \"other created objects\", which can also be loot, creatures, hazards and scenery. The linked objects include the parts that come with the beacon.",
    "no field is known that says which planet an outpost is on, or who placed its beacon.",
];

static object RecordJson(ChangeRecord r) => new
{
    index = r.Index, offset = r.Offset, form = r.Form.ToString(), formId = $"{r.Form.FormId:X8}", refKind = r.RefKind,
    type = r.FormType, headerFlags = r.HeaderFlags, version = r.Version, changeFlags = $"0x{r.ChangeFlags:X8}",
    hasChangeFlags = r.HasChangeFlags, dataSize = r.DataSize, strings = r.StringIndexes.Count,
    references = r.References.Select(x => x.ToString()),
};

/// <summary>The same fields plus the form's name from the game's plugins (records --json with --data).</summary>
static object NamedRecordJson(ChangeRecord r, GameData game) => new
{
    index = r.Index, offset = r.Offset, form = r.Form.ToString(), formId = $"{r.Form.FormId:X8}", refKind = r.RefKind,
    type = r.FormType, headerFlags = r.HeaderFlags, version = r.Version, changeFlags = $"0x{r.ChangeFlags:X8}",
    hasChangeFlags = r.HasChangeFlags, dataSize = r.DataSize, strings = r.StringIndexes.Count,
    references = r.References.Select(x => x.ToString()),
    name = game.Describe(r.Form),
};

static void PrintWalk(string file, SaveGame g, SaveBody b)
{
    var t = g.LocationTable;
    Console.WriteLine($"File            {file}");
    Console.WriteLine($"Form-ID array   {b.FormIds.Length:N0} IDs at 0x{t[0]:X}");
    Console.WriteLine($"Type directory  {b.TypeGroups.Count} groups, {b.TypeGroups.Sum(x => (long)x.Count):N0} records");
    Console.WriteLine($"Change records  {b.Records.Count:N0} read (slot [9] = {t[9]:N0}), from 0x{t[4]:X} to 0x{b.ChangeFormsEnd:X} " +
                      $"(slot [5] = 0x{t[5]:X}{(b.ChangeFormsEnd == t[5] ? ", exact" : ", MISMATCH")})");
    var refs = b.Records.SelectMany(r => r.References).ToList();
    Console.WriteLine($"References      {refs.Count:N0}: kind 0 = {refs.Count(x => x.Kind == 0):N0}, kind 1 = {refs.Count(x => x.Kind == 1):N0}, " +
                      $"kind 2 = {refs.Count(x => x.Kind == 2):N0}");
    Console.WriteLine($"Header flags    " + string.Join(", ", Enumerable.Range(0, 8)
        .Select(bit => $"bit {bit} = {b.Records.Count(r => (r.HeaderFlags & (1 << bit)) != 0):N0}")));
    Console.WriteLine($"No change flags {b.Records.Count(r => !r.HasChangeFlags):N0} records (types " +
                      $"{string.Join(", ", b.Records.Where(r => !r.HasChangeFlags).Select(r => r.FormType).Distinct().Order())})");
    Console.WriteLine($"Created records {b.Records.Count(r => r.RefKind == 2):N0}");
    Console.WriteLine($"Quest records   {b.Records.Count(r => r.FormType == 8):N0}");
    foreach (var w in g.Warnings.Concat(b.Warnings))
        Console.WriteLine($"WARNING         {w}");
}

static void PrintSize(string file, SizeReport s, int top)
{
    static string Pct(long part, long whole) => whole == 0 ? "-" : $"{100.0 * part / whole:F1}%";
    string topText = top == 0 ? "all rows" : $"top {top} by bytes";
    Console.WriteLine($"File            {file}");
    Console.WriteLine($"On disk         {s.FileSize:N0} bytes (compressed)");
    Console.WriteLine($"Unpacked        {s.UnpackedSize:N0} bytes, save version {s.SaveVersion}, {s.Plugins} plugins");
    Console.WriteLine("Sections (bytes unpacked, share of the unpacked save)");
    int width = Math.Max(15, s.Sections.Max(x => x.Name.Length));
    foreach (var x in s.Sections)
        Console.WriteLine($"  {x.Name.PadRight(width)} {x.Size,12:N0} {Pct(x.Size, s.UnpackedSize),6}  {x.Meaning}");
    if (s.GlobalData != null)
    {
        Console.WriteLine($"Global data by entry type ({topText} in each table)");
        Console.WriteLine($"  {"bytes",12} {"type",5}  what it holds");
        foreach (var t in s.GlobalData)
        {
            Console.WriteLine($"  {t.Section}: {t.Entries:N0} entries, {t.Bytes:N0} bytes");
            foreach (var e in t.ByType) Console.WriteLine($"  {e.Bytes,12:N0} {e.Type,5}  {e.Name}");
            if (t.ByTypeRest is SizeRest gr) Console.WriteLine($"  {gr.Bytes,12:N0} {"",5}  ({gr.Rows:N0} more types)");
        }
    }
    if (s.ScriptData is SizeScriptData sd)
    {
        Console.WriteLine($"Script (Papyrus) data  {sd.Bytes:N0} bytes");
        Console.WriteLine($"  {"bytes",12} {"share",6} {"count",9}  part");
        foreach (var p in sd.Parts)
            Console.WriteLine($"  {p.Bytes,12:N0} {Pct(p.Bytes, sd.Bytes),6} {(p.Count is long n ? n.ToString("N0") : ""),9}  {p.Name}: {p.Meaning}");
        if (sd.ByScript != null)
        {
            Console.WriteLine($"Script types ({topText}): their script objects, with the variables, structs and arrays those hold");
            Console.WriteLine($"  {"bytes",12} {"share",6} {"objects",9}  script");
            foreach (var x in sd.ByScript) Console.WriteLine($"  {x.Bytes,12:N0} {Pct(x.Bytes, sd.Bytes),6} {x.Objects,9:N0}  {x.Script}");
            if (sd.ByScriptRest is SizeRest sr)
                Console.WriteLine($"  {sr.Bytes,12:N0} {Pct(sr.Bytes, sd.Bytes),6} {sr.Count,9:N0}  ({sr.Rows:N0} more script types)");
            if (sd.UnheldBytes > 0)
                Console.WriteLine($"  {sd.UnheldBytes,12:N0} {Pct(sd.UnheldBytes.Value, sd.Bytes),6} {"",9}  (structs and arrays that belong to no script object)");
        }
    }
    if (s.StringTable is SizeStringTable st)
        Console.WriteLine($"String table    {st.Strings:N0} strings, {st.Bytes:N0} bytes");
    if (s.ProceduralInstances is SizeProcedural pi)
    {
        Console.WriteLine($"Procedural instance table  {pi.References:N0} references, {pi.Bytes:N0} bytes");
        Console.WriteLine("  It probably keeps objects the game placed by procedure on the same FormID when their place is generated again.");
        if (pi.HighestFormId != null)
            Console.WriteLine($"  Highest FormID in it: {pi.HighestFormId}" + (pi.RangeShare is double share
                ? $", {share:F1}% of the way through the range the game gives created objects ({SaveTables.CreatedFirst:X8} to {SaveTables.CreatedLast:X8})"
                : $", outside the range the game gives created objects ({SaveTables.CreatedFirst:X8} to {SaveTables.CreatedLast:X8})"));
        if (pi.KeyKinds.Count > 0)
        {
            Console.WriteLine("  References by the kind of their key:");
            foreach (var k in pi.KeyKinds) Console.WriteLine($"  {k.References,12:N0} {Pct(k.References, pi.References),6}  {k.Kind}: {k.Meaning}");
        }
    }
    var r = s.ChangeRecords;
    if (r == null)
    {
        Console.WriteLine(SaveBody.SupportedSaveVersions.Contains((byte)s.SaveVersion)
            ? "Change records  not read (see the warning)"
            : $"Change records  not read: this reader reads them for save version 153 only (this save is version {s.SaveVersion})");
        return;
    }
    Console.WriteLine($"Change records  {r.Count:N0} records, {r.Bytes:N0} bytes");
    Console.WriteLine($"  changed       {r.Changed.Count,9:N0} records {r.Changed.Bytes,12:N0} bytes {Pct(r.Changed.Bytes, r.Bytes),6}  forms from plugins that changed during play");
    Console.WriteLine($"  created       {r.Created.Count,9:N0} records {r.Created.Bytes,12:N0} bytes {Pct(r.Created.Bytes, r.Bytes),6}  objects the game created during play (form IDs FF...)");
    Console.WriteLine($"By type ({topText})");
    Console.WriteLine($"  {"bytes",12} {"records",9} {"changed",9} {"bytes",12} {"created",9} {"bytes",12}  type");
    foreach (var t in r.ByType)
        Console.WriteLine($"  {t.Bytes,12:N0} {t.Count,9:N0} {t.ChangedCount,9:N0} {t.ChangedBytes,12:N0} {t.CreatedCount,9:N0} {t.CreatedBytes,12:N0}  {t.Type} {t.Record}");
    Rest(r.ByTypeRest, "types");
    Console.WriteLine($"By plugin, changed forms ({topText})");
    Console.WriteLine($"  {"bytes",12} {"records",9}  plugin");
    foreach (var p in r.ByPlugin) Console.WriteLine($"  {p.Bytes,12:N0} {p.Count,9:N0}  {p.Plugin}");
    Rest(r.ByPluginRest, "plugins");
    Console.WriteLine($"Created objects by the plugins they point to ({topText})");
    Console.WriteLine("  A hint at which mod made them. A record can point to several plugins, so these rows overlap.");
    Console.WriteLine($"  {"bytes",12} {"records",9}  plugin");
    foreach (var p in r.CreatedPointsTo) Console.WriteLine($"  {p.Bytes,12:N0} {p.Count,9:N0}  {p.Plugin}");
    Rest(r.CreatedPointsToRest, "plugins");

    static void Rest(SizeRest? rest, string what)
    {
        if (rest != null) Console.WriteLine($"  {rest.Bytes,12:N0} {rest.Count,9:N0}  ({rest.Rows:N0} more {what})");
    }
}

static object Describe(SfsContainer c) => new
{
    c.Version, c.ChunkTableOffset, c.DataOffset, c.UncompressedSize, c.ChunkSize, c.Alignment,
    Unknown28 = $"0x{c.Unknown28:X8}", Unknown40 = $"0x{c.Unknown40:X8}", c.Compression,
    Chunks = c.ChunkSizes.Length, c.StoredChunks, c.FileSize, c.DataEnd,
};

void PrintDump(string file, bool? moddedMark, SfsContainer c, SaveGame g)
{
    Console.WriteLine($"File            {file}");
    Console.WriteLine($"Container       BCPS v{c.Version}, {c.Compression.Trim()} x{c.ChunkSizes.Length} chunks of {c.ChunkSize:N0}" +
                      $"{(c.StoredChunks > 0 ? $" ({c.StoredChunks} stored)" : "")}, align {c.Alignment}, " +
                      $"{c.FileSize:N0} -> {c.UncompressedSize:N0} bytes");
    Console.WriteLine($"Engine / save   {g.EngineVersion} / {g.SaveVersion}  (header {g.HeaderSize} bytes)");
    Console.WriteLine($"Save number     {g.SaveNumber}");
    Console.WriteLine($"Player          {(redact ? "(redacted)" : g.PlayerName)}, level {g.PlayerLevel}, {g.Race}, gender {g.Gender}");
    Console.WriteLine($"Experience      {g.Experience} / {g.ExperienceRequired}");
    Console.WriteLine($"Location        {(redact ? "(redacted)" : g.Location)}");   // aboard a ship it is the ship's name
    Console.WriteLine($"Playtime        {g.PlaytimeText}");
    Console.WriteLine($"Saved (UTC)     {g.SaveTimeUtc:yyyy-MM-dd HH:mm:ss.fff}");
    Console.WriteLine($"Game version    {g.CurrentGameVersion} (created {g.CreatedGameVersion})");
    Console.WriteLine($"Plugins         {g.Plugins.Count} ({g.Plugins.Count(p => p.Kind == "full")} full, " +
                      $"{g.Plugins.Count(p => p.Kind == "light")} light, {g.Plugins.Count(p => p.Kind == "medium")} medium)");
    int notOfficial = ModdedMark.NotOfficial(g.Plugins);
    Console.WriteLine($"Not official    {notOfficial} plugin{(notOfficial == 1 ? " that doesn't" : "s that don't")} come with the game, its updates or its DLC");
    Console.WriteLine($"Modded mark     {moddedMark switch
    {
        true => "yes: the M in the file name says that the game counted this session as modded when it saved",
        false => "no: the file name has no M (a save with mods can have none, so go by the plugins)",
        null => "can't tell: the file name isn't one the game gives a save",
    }}");
    foreach (var p in g.Plugins)
        Console.WriteLine($"  {p.Kind,-6} {p.Name}{(p.HasExtra && !string.IsNullOrEmpty(p.CreationName) ? $"  [{p.CreationName}]" : "")}");
    Console.WriteLine($"After plugins   unknown u16 = {g.PostPluginUnknown?.ToString() ?? "(absent)"}");
    Console.WriteLine($"Counts          global data 1/2/3 = {g.GlobalData1Count}/{g.GlobalData2Count}/{g.GlobalData3Count}, change forms = {g.ChangeFormCount}");
    Console.WriteLine("Sections (label = Fallout 4 naming, inference)");
    foreach (var s in g.Sections)
        Console.WriteLine($"  0x{s.Offset:X8}  {s.Size,12:N0}  {s.Name}");
    foreach (var w in g.Warnings)
        Console.WriteLine($"WARNING         {w}");
}

/// <summary>What the ship command shows. <paramref name="Ship"/> is null for a ship the save has no part list for;
/// <paramref name="Objects"/> are the ones whose record says what they are, <paramref name="Unnamed"/> counts the ones
/// whose record doesn't, and <paramref name="Removed"/> the ones that are deleted or disabled.</summary>
sealed record ShipView(FormRef Form, CustomShip? Ship, OwnedShip? Mine, bool OwnedKnown, FormKey? Template, FormRef? Cell, bool CellsUnread,
                       IReadOnlyList<ShipObject> Objects, int Unnamed, int Removed, ShipStats? Stats);

/// <summary>A write to the screen output failed. An IOException still, so that extract keeps its own words for it.</summary>
sealed class ScreenException(IOException e) : IOException(e.Message, e);

/// <summary>The screen output, so that a failed write (a full disk behind it) isn't taken for a fault of the save.</summary>
sealed class ScreenWriter(TextWriter screen) : TextWriter
{
    public override System.Text.Encoding Encoding => screen.Encoding;
    public override IFormatProvider FormatProvider => screen.FormatProvider;
    public override void Write(char value) => Write(value.ToString());
    public override void Write(string? value) => Guard(() => screen.Write(value));
    public override void WriteLine() => Guard(screen.WriteLine);
    public override void WriteLine(string? value) => Guard(() => screen.WriteLine(value));
    public override void Flush() => Guard(screen.Flush);

    static void Guard(Action write)
    {
        try { write(); }
        catch (IOException e) { throw new ScreenException(e); }
    }
}
