# AGENTS.md: sf-save-reader

Instructions for AI assistants (and people) using sf-save-reader. Every command below was run once before release.

## 1. What it is for

sf-save-reader reads Starfield `.sfs` save files, read-only. Use it to answer questions about a save: which plugins (mods) it depends on, the game version that wrote it, the player's level and location, the state of each quest (status, current stage, stages done, objectives), which change records belong to a plugin, which ships the player owns, what parts, paint, weapons and objects a changed ship has (and its statistics), what is linked to each outpost beacon, which items and credits the player carries, whether the save has mods, what takes the space in the save, and what differs between saves (header and plugins, quests, or one plugin's change records). It is also a C# library (namespace `SfsReader`) for tools that check saves.

Use it too to write a ship file (`.ship.json`) that keeps or shares a ship's layout, for example before the character goes through the Unity.

Don't use it to edit or repair a save, or to put a ship into a game: it never writes to a save.

## 2. Prerequisites

1. Windows 10 or 11 (Linux works for the commands; `--data auto` then checks `~/.steam/steam` only).
2. To run the release zip: the .NET 10 runtime (a newer .NET alone doesn't run it). To build from source: the .NET SDK 10.0 or later (tested with 10.0.405, building for net10.0) and Git. Check with `dotnet --version`.
3. For names (`--data`): an installed copy of Starfield (Steam or Game Pass).

## 3. Install

From the release: download `sf-save-reader-<version>.zip` (latest 0.12.0; 0.11.0 was the one before) from https://github.com/taosecurity/sf-save-reader/releases and unzip it into an empty folder. The program is `sf-save-reader.exe` in the `sf-save-reader-<version>` folder inside it. The checksum is in `sf-save-reader-<version>.zip.sha256`.

From source:

```
git clone https://github.com/taosecurity/sf-save-reader
cd sf-save-reader
dotnet build -c Release
```

The program is then `bin\Release\net10.0\sf-save-reader.exe`. The commands below call it `sf-save-reader`; use the full path, or add the folder to PATH.

## 4. Prove the install works

```
sf-save-reader --version
```

Expected output: `sf-save-reader 0.13.0`, exit code 0.

To run the fragment tests (made-up data only, no saves needed): `dotnet test tests\SfsReader.Tests -c Release` (expect all tests passed).

## 5. Common tasks

Steam saves are in `%USERPROFILE%\Documents\My Games\Starfield\Saves`. Quote every path.

1. What a save holds (character, game version, plugin list):
   `sf-save-reader dump "<save.sfs>"`
2. The same as JSON (adds every change record for save version 153):
   `sf-save-reader dump "<save.sfs>" --json`
3. Check the save's change records read cleanly:
   `sf-save-reader walk "<save.sfs>"`
4. Quest state with names from the game (finds the Data folder itself):
   `sf-save-reader quests "<save.sfs>" --data`
5. One quest line's details (stages and objectives):
   `sf-save-reader quests "<save.sfs>" --data --filter "<quest name or plugin>" --details`
6. A plugin's change records (what the save remembers about one mod):
   `sf-save-reader records "<save.sfs>" --plugin "<Plugin.esm>" --data`
7. What changed between two saves:
   `sf-save-reader compare "<a.sfs>" "<b.sfs>"`
   The quests that differ instead (status, completed, stages done, objectives):
   `sf-save-reader compare "<a.sfs>" "<b.sfs>" --quests --data`
   One mod's change records that differ (type, change flags, references, strings, data; not what the bytes mean; no objects created during play):
   `sf-save-reader compare "<a.sfs>" "<b.sfs>" --plugin "<Plugin.esm>" --data`
   What tells several good saves from several bad ones (one or more saves in each group; `--quests` or `--plugin`, not both; no `--json`). `--quests` lists the quest state that every bad save has and no good one, and the reverse. `--plugin` lists the plugin's change records that differ between every good save and every bad one:
   `sf-save-reader compare --good "<good.sfs>" --bad "<bad1.sfs>" "<bad2.sfs>" --quests --data`
8. Output that is safe to share (no player name or file name):
   add `--redact` to any command (it also hides ship names on the screen and in the log, and the location that `dump` and `compare` show, which is the ship's name in a save made aboard a ship, but a ship file and its file name still hold the ship's name).
9. A log for troubleshooting:
   add `--verbose` (log to stderr) or `--log "<file.log>"` to any command.
10. The header and plugin list as JSON, fast on a big save (no change records, `body` is `null`):
    `sf-save-reader dump "<save.sfs>" --json --no-records`
11. Where the save holds objects and actors that moved or changed, or that the game created during play (x, y, z, angles in degrees, cell); `--placed` adds the plugin's own position and the distance (needs `--data`):
    `sf-save-reader positions "<save.sfs>" --data --placed --plugin "<Plugin.esm>"`
    Example output line (made-up save): `00000812 Starfield.esm:812 ... x 1.50  y -2.25  z 10.00  angles x - y - z 90.0  cell 00000800 Starfield.esm:800`
12. What makes a save big: each section with its share, the global data entries by type (type 5 is the instanced forms database, type 1001 the script (Papyrus) data), the script data by part and by script type, the string table, the procedural instance table (references, highest FormID and its share of the created-FormID range, and references by the kind of their key), and the change records by type and by plugin, split into forms that changed and objects created during play (`--top N` rows per list, default 10, 0 = all; `--json` for the data, with the keys `sections`, `globalData`, `stringTable`, `proceduralInstances` (with `keyKinds`), `scriptData` and `changeRecords`):
    `sf-save-reader size "<save.sfs>"`
    "Created objects by the plugins they point to" is a hint at which mod made them (rows overlap). Global data entries are sized by type; only the script data is broken down. If the global data or the end of the save doesn't read exactly, a warning says so (exit 1) and the last section is shown whole as "table 3".
13. The player's ships: which are owned (the game's own list), which the ship quest lists (`inQuestList`; the two can differ, and README.md says what that means), the home ship, the template each was made from, and each ship's name and number of parts when the save has its part list; then the ships with a part list that the player doesn't own, with form ID, name and number of parts (`--json` for the data; those are in `otherShips`, but a home ship, a previous home ship or a ship that only the quest lists is in `ships`, with `owned` false):
    `sf-save-reader ships "<save.sfs>" --data`
14. The outposts: each beacon, its location, and the objects linked to it (the counts are a floor; `--json` lists every kind):
    `sf-save-reader outposts "<save.sfs>" --data`
15. One ship's parts, paint, weapon groups, objects inside and statistics, by name or by the form ID that `ships` shows (a ship never changed in the ship builder has no name there: use its form ID; `--json` for the data):
    `sf-save-reader ship "<save.sfs>" --ship "<name or ID>" --data`
16. Ship files for every owned ship that has a part list (add `--ship "<name or ID>"` for one ship, owned or not):
    `sf-save-reader ship-files "<save.sfs>" "<folder>" --data`
    It never overwrites a file; if one is already there, nothing is written. A ship that was never changed in the ship builder has no part list and is skipped. A ship whose part list is empty, or names a part in no plugin the save lists, is skipped with a warning (exit 1). If a write fails, the unfinished file is deleted. The statistics and the file fields are described in README.md.
17. The player's credits and items: how many of each, what is equipped, the favorite slots (0 to 11, not the keys in the game's quick menu: slot 9 is the key `0`), with one line for each kind of item (`--filter "<text>"` keeps some, `--json` for the data):
    `sf-save-reader items "<save.sfs>" --data`
    It is the whole inventory in the save, which may not be exactly what the game's inventory screen shows. Each item has the name of its record, and the game can show a longer one (`Modified Calibrated Eon` is `Eon` here). Containers, the ship's cargo and companions aren't in it.
18. Whether a save has mods: run task 1 or task 10 and go by `Not official` (`modded.pluginsNotOfficial` in JSON), the number of plugins that don't come with the game, its updates or its DLC. `Modded mark` (`modded.fileNameMark`) says whether the game wrote an M into the file name, which means that it counted the session as modded when it saved. "No" doesn't mean that the save has no mods, and "yes" doesn't mean that it has some: don't report either that way.

## 6. Inputs and outputs

- Input: one `.sfs` file (two for `compare`, or any number in its `--good` and `--bad` groups). Game Pass saves must be exported to `.sfs` first (README, "Where saves and plugins are").
- `--data [DIR]`: the game's Data folder. With no folder: `STARFIELD_DATA`, then the Steam libraries, then `X:\XboxGames\Starfield\Content\Data`. A plugin's master that isn't in that folder is also looked for in `Documents\My Games\Starfield\Data`, when that folder exists: only its list of file names and the header of the missing master are read there, to tell a light or medium master from a full one. With that folder as `--data`, the second folder is the game's own Data folder, found as `--data` alone finds it, passing over the Documents folder itself; if the Documents folder holds no `Starfield.esm`, a warning says which folder it is and that the game's own records have no names. A warning about a master in neither folder names the second one without its path. A warning about the second folder itself (a damaged master there, or a folder that can't be listed) holds its full path, also with `--redact`; the log then leaves the path out.
- Output: text on stdout; with `--json`, one JSON object with `schemaVersion` 1, `tool`, `file` and the data (`dump --json` has `modded`, `save` and `body`; `items --json` has `credits`, `items` and `notes`; `ship --json` has `ship` and `notes`; its angles are in radians, and `statistics` is `null` without `--data`, without a part list, or when a mod's numbers are too big to add up). Warnings, the quest count line and the `positions` count line (`N position records: ... decoded, ... not decoded, ... shown`) go to stderr. So do these lines of `compare`: the count line of `--quests` (`N quest records in A, M in B: ...`, or `N good and M bad saves: ...`) and of `--plugin` (`N saves: M records of <plugin> differ`), `not decoded, so not compared: ...`, and `note: --data does nothing here: ...` when `--data` is given without `--quests` or `--plugin`. `dump`, `walk`, `size` and `extract` print that note too when `--data` is given.
- Files written: only the ones you name (the `.ship.json` files of `ship-files` in the folder you give, named after the ships and never overwritten; a folder name with a colon or ending in a dot or a space, or a new folder named like a game or mod file, is refused with exit code 2; `--log <file>`, which is replaced, but never a game or mod file name such as `.sfs`, `.esm`, `.ba2`, `.exe`, `.ini` or `Plugins.txt` (also through a link), a folder, a name with a colon or ending in a dot, a file given as input or a file that starts like a save; `extract <save> <out.bin>`, which refuses the same names and an existing file, with exit code 2). Names from a save or a plugin are printed with control characters, line breaks, bidi marks and signs that an old console code page can't show safely, such as a music note, as escapes (`\n`, `\u202e`, and `\U000e0001` for a character outside the basic plane).

## 7. Exit codes

| Code | Meaning |
|---|---|
| 0 | Done. |
| 1 | Done, with warnings (or some quest or position records didn't decode), or `ship-files` wrote no file. |
| 2 | Usage error (unknown command or option, missing argument, an option before the save file, an option with no value, a bad number for `--type`, `--limit` or `--top`, `compare` with both `--quests` and `--plugin`, with `--good` or `--bad` without the other or without `--quests` or `--plugin`, with one save in both groups, with one save given twice in a group, or with an empty save name after `--good` or `--bad`, an empty `--plugin` name, `--lang` on `compare` without `--quests` or `--plugin`, a `--lang` that is not a language code, `--no-records` without `--json`, `--log` without a file, or `--log` or `extract` naming a save, a mod file, a folder or an input, `positions --placed` without `--data`, on Windows a file or folder name with a quotation mark (a backslash before a closing quote, as in `"D:\My Ships\"`, causes that; no log is written then), `ship` without `--ship`, a `--ship` that is given twice or matches no ship or several ships, or a `ship-files` folder or file that is refused). The save file comes right after the command, then the options. |
| 3 | Error: the file is missing or unreadable, isn't a Starfield save, is cut off, or its save version isn't supported, the ships' part lists are damaged (`ship` and `ship-files`; `ships` warns and ends with 1), the game's list of the player's ships can't be read (`ship-files` without `--ship`; `ships` warns and ends with 1), `ship-files` can't write a file, or `extract` can't write its output file, or can't print its result line after writing it (the message then says the output file is complete), `items` can't read the player's inventory, or a command's screen output can't be written, for example on a full disk. `--help`, `--version` and a run with no arguments, and a command whose error messages or `--log` file are on the full disk too, end with an unhandled error there, not with 3. The `error:` line names the file (for the screen output it names none) and the `fix:` line says what to do. |

## 8. Log

No log file unless asked for. `--verbose` writes `[verbose]` lines to stderr; `--log <file>` writes the same lines with times to that file. The log holds the save's sizes, header and plugin counts, the record walk result, the Data folder used, each plugin scanned, where names came from and timings. With `--redact` the log and the error messages leave out the save's file name and path, and the folder of `ship-files` shows as `(folder)`. In a `compare` run the save's label then stands before the placeholder, as in `Good 2 (save)`.

## 9. Limits

1. It never changes, moves or locks a save, and never uploads anything. It makes no network calls of its own, but a save or folder that it reads can be on a network drive or in OneDrive: one you name, the Documents folder (with `--data`, when a master is missing) or a Steam library (with `--data auto`, or with the Documents folder as `--data` when a master is missing).
2. Change records, quests, ships, outposts and items are read for save version 153 (seen from Starfield 1.16.236 on, and in 1.16.244) only. Older saves: `dump` works (header and plugin list) and `size` shows the sections; `walk`, `records`, `quests`, `positions`, `ships`, `ship`, `ship-files`, `outposts`, `items` and `compare` with `--quests` or `--plugin` exit 3. Newer save versions are refused by `dump`, `walk`, `records`, `quests`, `positions`, `size`, `ships`, `ship`, `ship-files`, `outposts`, `items` and `compare` (`extract` only unpacks the container).
3. A quest with no done stage has no current stage (`stage -` in text, `"stage": null` in JSON).
4. Of what global data entries hold, only the script data, the ships' part lists and cells, and the list of the player's ships are read. Of the records' contents, it reads quests, positions, the outposts' links and the player's inventory, not other inventories. If `items` meets extra data of a kind it doesn't know, it names the kind, lists nothing and ends with exit code 3. A ship never changed in the ship builder has no part list, and most objects inside a ship can't be named. Statistics are values before skills, crew and power settings; weapon numbers weren't compared with the game's screen; missiles and torpedoes show no damage (`null` in JSON), because it is in their explosion's record, which isn't read; with different engines the lowest of each rating counts. `ship --data` gives the jump range, mobility and landing check of the ship builder and counts equipment modules; README.md, "How the numbers are worked out", says when one isn't shown (`null` in JSON): don't guess it then. No price.
5. Under Mod Organizer 2, run it from MO2 so `--data` sees the mods' plugins (README).
6. The format description is [FORMAT.md](FORMAT.md). Don't add facts to it from guesses.
7. `dump --json` on a damaged version-153 save prints the header and plugin list with `body` null and a warning in `save.Warnings` (exit 1).
8. With `--data`, a plugin or BA2 archive that can't be read is skipped with a warning (or a log line for an archive) that names it.
9. `records`, `quests`, `positions`, `ships`, `ship`, `ship-files`, `outposts`, `items` and `compare` with `--quests` or `--plugin`, with `--data`, print a warning (exit 1) when records belong to plugins that aren't in the Data folder. For a ship with a part list, `ship` also prints a note (exit 0) that counts the other plugins of the save that aren't there and names up to five: their changes to parts, weapons and the ship builder's rules aren't in the statistics, so don't report those as the ship's real numbers if one of them may change ship parts. A `--plugin` name the save doesn't list (for `compare`, a name none of its saves lists) gives a warning and exit 1.
10. `positions --placed` reads the winning override (from plugins in the Data folder that list the reference's plugin as a master; a plugin that lists another as a master wins over it, else the later one in the save's plugin list); the order between unrelated full, light and medium plugins isn't in the save; the saved and placed positions may be in different cells; `positions` doesn't show the form flags and the scale that can follow the position block (FORMAT.md describes them), and what follows those isn't identified; the second reference is identified only in part (for an object created during play whose change flags leave out 0x8000 it is the base object; otherwise it is most often the same as the first, another cell or worldspace, or the record's own form: FORMAT.md, "The base object of a created reference").
11. Plugins that are only in `Documents\My Games\Starfield\Data` still give no names, `positions --placed` reads no overrides from there, and on Linux the folder inside the Proton prefix isn't looked in. With that folder as the `--data` folder, the game's own Data folder is looked in only for the header of a missing master, so plugins that are only there give no names.
12. With `--data`, a plugin file cut off exactly between two top-level groups, or right after its header, gets no warning, and neither does a cut behind the last form the save needs (`positions --placed` and `ship` read the plugins that can override a reference or a ship part to the end). No warning doesn't prove a plugin is whole.
