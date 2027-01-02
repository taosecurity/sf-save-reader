# sf-save-reader

sf-save-reader reads a Starfield save (`.sfs`) and tells you what is in it: the character, the game version, the plugins (mods) the save depends on, the state of every quest, and the player's items, ships and outposts. Use it to see what a save remembers about a mod you removed, or to compare two saves. It is also good for keeping a copy of every ship you changed before you go through the Unity, for sharing a ship's layout, and for reading a ship's numbers.

It only reads. It never changes, moves or locks a save, and it never uploads anything. C# authors can also use it as a library for tools that check saves.

Download the latest zip from [Releases](https://github.com/taosecurity/sf-save-reader/releases).

## First command

Unzip `sf-save-reader-<version>.zip`, open a Command Prompt in the `sf-save-reader-<version>` folder it makes (see Install), and show what a save holds:

```
sf-save-reader dump "%USERPROFILE%\Documents\My Games\Starfield\Saves\Save1_XXXXXXXX_0_....sfs"
```

Put the path in quotes, because save folders and names often have spaces. Leave out a backslash before the closing quote: write `"D:\My Ships"`, not `"D:\My Ships\"`. Windows can read the second form as a name that goes on, and the command is then refused. Write the top folder of a drive without quotes, as `E:\`: `"E:"` is the folder that is open on that drive.

For AI assistants: step-by-step instructions are in [AGENTS.md](AGENTS.md).

## Example

These excerpts come from a real save of a new character in a large mod list (the Star Wars Genesis Wabbajack list, 169 plugins). Mod names were changed, and lines marked `...` were left out to keep them short.

`dump --redact` shows the header and the plugin list, with the player name, the location and the file name hidden:

```
> sf-save-reader dump "Exitsave0_....sfs" --redact
File            (redacted)
Container       BCPS v1, ZIP x41 chunks of 262,144, align 16, 3,218,128 -> 10,649,236 bytes
Engine / save   27 / 153  (header 120 bytes)
Save number     3
Player          (redacted), level 1, HumanRace, gender 0
Experience      145 / 1000
Location        (redacted)
Playtime        0 days 0 hours 4 minutes
Saved (UTC)     2026-11-17 22:56:10.878
Game version    1.16.244.0 (created 1.16.244.0)
Plugins         169 (114 full, 49 light, 6 medium)
Not official    157 plugins that don't come with the game, its updates or its DLC
Modded mark     yes: the M in the file name says that the game counted this session as modded when it saved
  full   Starfield.esm
  full   ShatteredSpace.esm
  full   SFBGS00D.esm
  full   SFBGS050.esm
  full   NewModA.esm
  ...
  full   NewModB.esm
  ...
Counts          global data 1/2/3 = 17/21/9, change forms = 28564
Sections (label = Fallout 4 naming, inference)
  0x00000000        10,421  header+plugins
  0x000028B5           100  location table
  0x00002919       535,700  global data 1
  0x000855AD        26,891  global data 2
  0x0008BEB8     8,382,504  change forms
  0x0088A6E0     1,036,832  global data 3
  0x00987900        90,368  form ID array
  0x0099DA00       566,420  table 3
```

`quests --data` lists every quest the save holds, with its state and its name from the plugins in the Data folder:

```
> sf-save-reader quests "Exitsave0_....sfs" --data "D:\Games\Starfield\Data"
00003448 Starfield.esm:3448                      running, stage 1510  One Small Step  [MQ101]
...
001C0F26 Starfield.esm:1C0F26                    stopped, completed, stage 200  Board and Lodging  [FFLodge01]
...
597 quest records: 597 decoded exactly, 0 not decoded
```

"stage -" means that no stage of the quest is done yet. Add `--filter <text>` to show only matching quests, and `--details` to list each quest's stages (a `*` marks a done stage) and objective states:

```
> sf-save-reader quests "Exitsave0_....sfs" --data "D:\Games\Starfield\Data" --filter "Board and Lodging" --details
001C0F26 Starfield.esm:1C0F26                    stopped, completed, stage 200  Board and Lodging  [FFLodge01]
    stages: 10* 20 30 50 100 200*
    objectives: 10=3 20=2
597 quest records: 597 decoded exactly, 0 not decoded
```

`walk --redact` reads every change record and checks that the save's own counts and offsets agree:

```
> sf-save-reader walk "Exitsave0_....sfs" --redact
File            (redacted)
Form-ID array   22,591 IDs at 0x987900
Type directory  21 groups, 28,564 records
Change records  28,564 read (slot [9] = 28,564), from 0x8BEB8 to 0x88A6E0 (slot [5] = 0x88A6E0, exact)
References      767,303: kind 0 = 447,749, kind 1 = 242,915, kind 2 = 76,639
...
Created records 15,272
Quest records   597
```

## Install

**From the release zip (Windows):**

1. Download `sf-save-reader-<version>.zip` from [Releases](https://github.com/taosecurity/sf-save-reader/releases).
2. Right-click the zip, choose **Extract All**, and pick a new, empty folder.
3. Open the `sf-save-reader-<version>` folder inside it in File Explorer, click the address bar at the top, type `cmd` and press Enter. A Command Prompt window opens in that folder, ready for the commands in this README.
4. Run `sf-save-reader --version`. It should print the version number.

The program needs the .NET 10 runtime; a newer .NET alone doesn't run it. If it says .NET is missing, install the ".NET Runtime 10" from [dot.net](https://dotnet.microsoft.com/download/dotnet/10.0). The SHA-256 checksum of each zip is in the `.zip.sha256` file next to it on the Releases page; check it with `certutil -hashfile sf-save-reader-<version>.zip SHA256` if you like.

**From source (for developers):** you need Git and the .NET SDK 10 or later.

```
git clone https://github.com/taosecurity/sf-save-reader
cd sf-save-reader
dotnet build -c Release
```

The program is then `bin\Release\net10.0\sf-save-reader.exe`.

## Words used here

- **Plugin:** a mod's data file (`.esm`, `.esp` or `.esl`). It adds or changes records in the game.
- **Light plugin:** a plugin flagged to use a small slot, so it doesn't count toward the limit of about 250 full plugins. Medium plugins are a middle size between light and full.
- **Record:** one thing in a plugin, such as a weapon, a quest, a location or a setting. The game calls a loaded record a form.
- **FormID:** a record's number, such as `0002B560`. The first two digits depend on the load order, so the output also writes forms as `Plugin.esm:2B560` (the plugin, then the number inside it).
- **EditorID:** a record's readable name, such as `MQ101`, shown in square brackets.
- **Change record:** an entry in a save file that holds what changed in one record during play. The game also calls these change forms.
- **BCPS:** the name of the compressed container a Starfield save is packed in. The reader unpacks it first.
- **VSVAL:** a small variable-length number format that Bethesda saves use for counts and sizes.
- **BA2:** Bethesda's archive format. Plugins can keep their string tables (the in-game names) inside `.ba2` files.

## What it reads

- **Every save version:** the container, the header (player name, level, location, play time, game version) and the plugin list (full, medium and light plugins, with each Creation's name; see Limits for versions 108, 120 and 121).
- **Save version 153 only (seen from Starfield 1.16.236 on, and in 1.16.244):** the change records, the quest state, the ships, the outposts and the player's items. This release reads change records for save version 153 only. For older saves `dump` shows the header and plugin list, `size` shows the sections, and `walk`, `records`, `quests`, `positions`, `ships`, `ship`, `ship-files`, `outposts`, `items` and `compare` with `--quests` or `--plugin` refuse the save (exit code 3). Load an old save in the current game and save again to get a version-153 save.
- A save version newer than 153 is refused, because its layout may have changed. Look for a newer release then.
- A quest with no done stage has no current stage: the text output shows `stage -` and the JSON shows `"stage": null`.

The format is written up in [FORMAT.md](FORMAT.md), with where each fact came from.

## Commands

| Command | What it does |
|---|---|
| `dump <save> [--json [--no-records]]` | Container, header, plugin list and section sizes, and two lines about mods (below). `--json` adds every change record (version 153); with `--no-records` it leaves them out (`body` is `null`), which takes well under a second on a big save. |
| `walk <save>` | Reads every change record and prints a summary (counts by kind, and whether the walk ended exactly where the save says). |
| `records <save> [--type N] [--plugin NAME] [--limit N] [--data [DIR]] [--lang CODE] [--json]` | Change records, numbered from 0. `--plugin` keeps one plugin's records; `--type 8` keeps quests. `--limit N` lists the first N; `--limit 0` lists all, as leaving it out does (the same for `positions`). |
| `quests <save> [--data [DIR]] [--lang CODE] [--filter TEXT] [--details] [--json]` | Quest state. `--details` adds the stage list (`*` = done) and objective states. |
| `positions <save> [--plugin NAME] [--filter TEXT] [--limit N] [--data [DIR]] [--placed] [--lang CODE] [--json]` | Where the save holds each placed object and actor that moved or changed, or that the game created during play: x, y, z, angles (degrees) and cell. `--placed` (needs `--data`) adds where the plugin places it and the distance. |
| `size <save> [--top N] [--json]` | What takes the space in the save: each section with its share and what it holds, the global data entries by type, the string table and the procedural instance table, and the change records by type and by plugin, split into forms that changed and objects the game created during play. Each list keeps its N biggest rows (default 10, `--top 0` keeps all) and sums the rest. The global data, the tables at the end and the change records need version 153; older saves get the sections only. |
| `ships <save> [--data [DIR]] [--lang CODE] [--json]` | The ships the player owns, the home ship and the one before it, the template each was made from (named with `--data`), and each ship's name and number of parts when the save has its part list. A ship that only the ship quest still lists is shown and marked as not owned. Other people's ships with a part list are listed too. |
| `ship <save> --ship NAME\|ID [--data [DIR]] [--lang CODE] [--json]` | One ship: its parts with position, rotation and paint, its weapon groups, and the objects inside. `--data` adds names and statistics, with the jump range, mobility and landing check. |
| `ship-files <save> <folder> [--ship NAME\|ID] [--data [DIR]] [--lang CODE]` | Writes a ship file (`.ship.json`) for each owned ship that has a part list, or for one ship. It never overwrites a file. |
| `outposts <save> [--data [DIR]] [--lang CODE] [--json]` | The outpost beacons, and for each one its location, the objects linked to it by cell, and the 5 most common kinds (named with `--data`; `--json` lists every kind). |
| `items <save> [--data [DIR]] [--lang CODE] [--filter TEXT] [--json]` | The player's credits and items: how many of each, what is equipped, and the favorite slots (named with `--data`). `--filter` keeps the items whose name, form number or plugin holds the text. |
| `compare <a.sfs> <b.sfs> [--quests [--data [DIR]] [--lang CODE]]` | Header fields, plugins and sections that differ between two saves. With `--quests`, the quests that differ instead. |
| `compare <a.sfs> <b.sfs> --plugin NAME [--data [DIR]] [--lang CODE]` | The plugin's change records that only one of the two saves has, or that differ. |
| `compare --good <saves> --bad <saves> --quests \| --plugin NAME [--data [DIR]] [--lang CODE]` | What tells several good saves from several bad ones: quest state, or one plugin's change records. |
| `extract <save> <out.bin>` | Writes the decompressed save data to a new file (it never overwrites a file, and it refuses the same names as `--log`). |

Options for every command: `--verbose`, `--log <file>`, `--redact` (below), `--help` and `--version`. `--lang <code>` picks the language of names (default `en`; a value that is not a language code is a usage error). `--no-records` goes only with `dump --json`.

The Example above shows `dump`, `quests` and `walk`. Here are `records`, `positions`, `ships`, `ship`, `ship-files`, `outposts`, `items`, `size` and `compare`.

### `records`: one plugin's change records

`records` lists change records, numbered from 0. This run keeps the first six records of `Starfield.esm` and adds their names from the Data folder:

```
> sf-save-reader records "Save44_....sfs" --plugin Starfield.esm --limit 6 --data "C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data" --redact
#0      0x000EAD27 type 29  00010B30 Starfield.esm:10B30                     change 0x00000002  1 refs, 4 bytes  Crimson Fleet  [CrimeFactionCrimsonFleet]
#1      0x000EAD38 type 29  0001C21C Starfield.esm:1C21C                     change 0x00000004  51 refs, 401 bytes  Player Faction  [PlayerFaction]
#2      0x000EAF6D type 29  0004CE24 Starfield.esm:4CE24                     change 0x00000002  1 refs, 4 bytes  (no name)  [GroupFactionCrimsonFleet]
#3      0x000EAF7E type 29  0004CE25 Starfield.esm:4CE25                     change 0x00000002  1 refs, 4 bytes  (no name)  [GroupFactionEcliptic]
#4      0x000EAF8F type 29  000638E5 Starfield.esm:638E5                     change 0x00000002  1 refs, 4 bytes  Freestar Collective  [CrimeFactionFreestar]
#5      0x000EAFA0 type 29  00106C31 Starfield.esm:106C31                    change 0x00000004  7 refs, 49 bytes  (no name)  [PlayerFriendFaction]
```

Each line gives the record's number, where it starts in the save, its form type (29 is a faction), its FormID, the change flags, its size, and the form's name and EditorID. Use `--plugin <Mod.esm>` to see what a save still holds for one mod.

### `positions`: where the save holds objects and actors

For each placed object or actor whose position the save stores, `positions` prints x, y, z, the angles the save keeps (in degrees; `-` where it leaves one out) and the cell. That covers things that moved or changed and objects the game created during play. This run uses a made-up test save with two records:

```
> sf-save-reader positions MadeUp.sfs
00000812 Starfield.esm:812                       x       1.50  y      -2.25  z      10.00  angles x - y - z 90.0  cell 00000800 Starfield.esm:800
00000814 Starfield.esm:814                       x       7.00  y       8.00  z       9.00  angles x 0.0 y 0.0 z 180.0  cell 00000801 Starfield.esm:801
2 position records: 2 decoded, 0 not decoded, 2 shown
```

With `--data`, each line also names the object, but an object that the game created during play has no name here. With `--data --placed`, each line adds where the reference is placed and how far apart the two positions are. That shows a save that kept an old position after a new version of a mod moved a reference. A mod that moves another plugin's reference does it with an override: `--placed` reads the winning override, the last plugin in the save's plugin list that overrides the reference, and the line then ends with `(override in <plugin>)` (and `--json` names it in `placedFrom`). `--plugin` and `--filter` narrow the list; `--json` writes the same data. The layout is in [FORMAT.md](FORMAT.md), "Reference positions".

Limits of `positions`: `--placed` reads overrides only from plugins that are in the Data folder and list the reference's plugin as a master, and uses the save's plugin list order to choose between overriding plugins (a plugin that lists another as a master wins over it; the save doesn't say how its full, light and medium plugins interleave, so between two unrelated overriders of different kinds the choice is a guess, and the line then says "a guess: ... may win instead", with those plugins in `placedMayAlsoWin` in the JSON).

Also for `positions`: an override's deleted and initially disabled flags aren't looked at; the saved and the placed position may be in different cells; the first reference is called "cell" although it can be a worldspace; `positions` doesn't show the form flags and the scale that can follow the position block ([FORMAT.md](FORMAT.md) describes them), and what follows those isn't identified; and the second reference, which `positions` doesn't show, is identified only in part: for an object created during play whose change flags leave out 0x8000 it is the base object (what the object is a copy of), and otherwise it is most often the same as the first, another cell or worldspace, or the record's own form. In our tests it was never the base object of a reference a plugin placed ([FORMAT.md](FORMAT.md), "The base object of a created reference").

### `ships`: the player's ships

`ships` lists the ships the player owns, marks the home ship and the one before it, and shows the template each was made from. For a ship that has a part list in the save, it also shows the ship's name and number of parts. Other ships with a part list, which the player doesn't own, follow with their form ID, name and number of parts. `--data` adds the template names.

This run and the three after it use a made-up save and made-up plugins. Every name and number in them is invented.

```
> sf-save-reader ships MadeUp.sfs
Owned ships     3
  FF000812 (created)  "Paper Kite"  (home ship)
    made from Starfield.esm:900
    9 parts, in a part list of its own in the save
  00000901 Starfield.esm:901
    made from a template its plugin names (--data shows it)
    no part list of its own in the save
  FF000813 (created)  "Tin Heron"
    made from Starfield.esm:900
    2 parts, in a part list of its own in the save
Other ships with a part list of their own  1, which the player doesn't own
  FF000820 (created)  "Sold One"  1 part
Scripted ship parts in the whole save
          1  ArmillaryScript: armillaries (part of a ship's grav drive)
          0  TrapPressurizedTankScript: pressurized tanks
Note: ...
```

A ship gets a part list of its own in the save when it is changed in the ship builder. A ship without one has the parts of its template, which the save doesn't list. The counts of scripted ship parts at the end are for the whole save, other people's ships too.

**The save has two lists of the player's ships, and they can differ.** The owned ships are the ones in the game's own list, which its View Ships menu shows. The quest `SQ_PlayerShip` keeps a second list, which scripts use. When they differ, the ship is marked and a note is added:

- `not owned: only in the ship quest's list`: the player doesn't have the ship any more. For example, a quest took it back, as "The Best There Is" does with its prototype ship.
- `not in the ship quest's list`: the player has the ship, but scripts that ask the quest don't see it.

If you make mods: `AddPlayerOwnedShip` of the quest's script `SQ_PlayerShipScript` adds a ship to both lists. `Game.AddPlayerOwnedShip` and `Game.RemovePlayerOwnedShip` change only the game's own list.

### `ship`: one ship's parts, weapons, objects and statistics

`ship` shows one ship. Give `--ship` the ship's name (letter case doesn't matter) or the form ID that `ships` shows, such as `FF000812`. A ship that was never changed in the ship builder has no name in the save's part lists, so give its form ID. If two ships have the same name, the command lists their form IDs and stops.

```
> sf-save-reader ship MadeUp.sfs --ship "Paper Kite" --data Data
Ship            "Paper Kite"  FF000812 (created), owned by the player, the home ship
Made from       Starfield.esm:900
Parts           9 (number, position, angles in degrees, paint, part)
    0  x    0.00  y    2.50  z   -1.00  angles x 0.0 y 0.0 z 0.0  paint #1A334C - #B2CCE6  Starfield.esm:710  Made-Up Cockpit  [MadeUpMade-UpCockpit]
    1  x    1.00  y    2.50  z   -1.00  angles x 0.0 y 0.0 z 0.0  paint default  Starfield.esm:713  Turret Fore  [MadeUpTurretFore]
...
Weapon groups
  1  part 1, Starfield.esm:713  Turret Fore  [MadeUpTurretFore]
     2 on the ship (parts 1, 2), power 3 each, 6 in all
     each: hull damage 22, shield damage 11, EM damage 7, automatic, shots per second 4, range 750 to 3,000, critical hit x 2, magazine 24
  2  empty
  3  empty
Objects inside  3 that the save names, 1 of them placed in decorating mode
  placed  x    1.00  y    1.00  z    2.00  angles x 0.0 y 0.0 z 28.6  Starfield.esm:701
  other   x    2.00  y    1.00  z    2.00  angles x 0.0 y 0.0 z 28.6  scale 1.50  Made-Up-Full.esm:900
  other   x    6.00  y    1.00  z    2.00  angles x 0.0 y 0.0 z 28.6  FF000F00 (created)
  1 more has a position, but its record doesn't say what it is
  2 more are marked as deleted or disabled, so they aren't in the ship any more
Statistics (before skills, crew and power settings)
  Core
    class                      B
    hull                       101
    mass                       180
    reactor power              20
...
  Capacity
    cargo                      240, 40 of it shielded
...
    crew                       2, the lower of crew stations 2 and crew rating 3
  Movement
    jump range                 23 light years (22 in the ship builder, which leaves out what modules do to the mass)
    mobility                   71 of 100 (below 60 is low for class B)
    landing gear               enough: rating 2, 1 needed
    engines                    2
    top speed                  130
...
  Equipment modules
    Hollow Rivets              mass -10%
    not in these numbers, because they work in another way: Lucky Horseshoe
Note: the statistics are values before skills, crew and power settings. The weapon numbers come from the game's records and weren't compared with the numbers the game shows.
Note: parts of the ship have different speed or boost ratings. Of each rating, the game takes the lowest.
```

- **Positions.** They are in the ship's own space: +y is the bow, +x is starboard, and +z is up.
- **Paint.** `default` means the part keeps its own colors. Otherwise there are three colors, and `-` marks one that stays the default.
- **Objects.** `placed` marks an item placed in the ship's decorating mode. `other` can be the player's or the game's, and the save doesn't say which.
- **Statistics.** They need `--data` and come from the records of the parts, weapons and equipment modules and from the ship builder's settings and lists, with the plugins of DLC and mods included. If a part's plugin is missing, a warning names it, and the numbers are incomplete. If other plugins of the save aren't in the Data folder, a note gives their number and names up to five: any change they make to parts, weapons and the ship builder's rules isn't in the numbers (below). A note names each plugin whose version of a part, weapon, module effect or ship builder rule is used, and says so when another plugin may win instead. It doesn't name a plugin that only changes the ship builder's menu.
- **Missiles and torpedoes.** A weapon group that fires them shows no damage, and a note says so. Their damage is in the record of their explosion, which sf-save-reader doesn't read.
- **A ship with no part list.** `ship` still shows its template and the objects inside that the save names.

This run uses a Data folder that lacks one of the save's plugins:

```
> sf-save-reader ship MadeUp.sfs --ship "Tin Heron" --data OldData
Ship            "Tin Heron"  FF000813 (created), owned by the player
...
Note: 1 plugin(s) of the save aren't in OldData, so the statistics leave out any change they make to ship parts, weapons and the ship builder's rules (the mods were removed since the save, or are only in the game's other Data folder? It has two: its own and Documents\My Games\Starfield\Data): MadeUpLight1.esm
```

With Mod Organizer 2, start sf-save-reader from it, or every mod is missing ("Where saves and plugins are" below).

#### How the numbers are worked out

The rules were read from the game's program. They were checked against 74 of the game's own ships (hull, crew and jump range), and they give every number in the in-game exports of three ships. Those exports don't include the repair rate or the weapon numbers. The mobility was checked against two ships, and the landing check wasn't compared with the game's screen.

- **Jump range.** It is in light years, before the Astrodynamics skill and crew, and 30 is the most a ship can have. "Too heavy to grav jump without skills" means that the grav drive can't move this mass far enough. With the skill the ship may still jump. The ship builder leaves out what equipment modules do to the mass, but the ship itself doesn't, so both numbers are shown when they differ. For a ship that is too heavy, only the ship builder's number is shown, and the line says when a module's change to the mass isn't in it. A grav drive is a part in the category Grav Drives of the ship builder's menu, as in the game. A mod's hab that adds grav jump thrust isn't a second drive, but its thrust counts. When no part of the ship is in that category, as on the Starborn ships, its grav jump thrust counts as one drive.
- **Mobility.** It is the ship builder's number from 0 to 100. Under a limit that depends on the reactor's class, the ship builder warns that it is low, and so does this line. It counts what equipment modules do to the mass, but uses the engines' own power, whatever a module does to it, as the ship builder does. The Panoptes Atlas engines turn a ship by values of their own. A ship with one of them shows no mobility, and the line says why.
- **Landing gear.** The landing gear needs a rating of 1 for every 200 of mass. This too leaves out what equipment modules do to the mass.
- **Class.** It is the reactor's class, and none when the reactor has none. The reactor is a part in the category Reactors of the ship builder's menu. When no part of the ship is in that category, the part with the most reactor power counts as the reactor. A ship without any reactor power shows the highest class of its parts.
- **Hull.** The game shows 1 more than the parts add up to, and so does this line. Hull, crew and cargo are cut to whole numbers, as in the game. In the JSON output, `cargo`, `shieldedCargo`, `crewStations` and `crewRating` keep their decimals.
- **Different parts.** Most numbers are added up. Of the speed and boost ratings and of scan jammers, the lowest part's number counts.
- **Equipment modules.** They are parts of the ship, and what they do is read from their records: first what they add, then their percentages. Of modules of the same kind the game may count only one, and the line of the other says so. The mass is shown with its decimals, and the game's screens show whole numbers, so the ship builder can show 1 more. A module that works in another way, such as with a script, or whose records name no effect, is named but changes no number here. An effect on one of the numbers shown that sf-save-reader can't work out, such as one that works only for a time or under a condition, is named in a warning. If it could change the mass, or its record can't be read, the jump range and the mobility aren't shown. If it could change the grav jump thrust, the jump range isn't shown.
- **Mods.** The game keeps these rules in its settings and lists, and a mod can change them. sf-save-reader reads both from the installed plugins, and the note about overrides (above) names the plugin and the settings it sets. The jump range, mobility and landing check always add the parts' numbers up, whatever the lists say, as in the game.

If a part isn't found, the jump range, mobility and landing check aren't shown. The same goes when a number of a part or of the ship builder's settings can't be used, because it names a curve table or, in a damaged mod, isn't finite. The line, and `missing` in the JSON output, say why. If a mod's numbers are too big to add up, no statistics are shown, and a warning says so.

### `ship-files`: keep or share a ship

`ship-files` writes one `.ship.json` file for every ship the player owns and that has a part list in the save. With `--ship` it writes one ship, owned or not. The folder is made if it is missing, and it can already hold other files. A new folder can't have a name like a game or mod file, such as `MyShips.zip`, and no folder's name can end in a dot or a space. If any file it would write is already there, nothing is written. If a write fails, for example on a full disk, the unfinished file is deleted.

A ship is skipped with a warning when its part list is empty or names a part that is in no plugin the save lists.

```
> sf-save-reader ship-files MadeUp.sfs MyShips
  Paper Kite.ship.json  9 parts, 2 objects inside (1 placed in decorating mode)
  Tin Heron.ship.json  2 parts, 1 object inside (0 placed in decorating mode)
warning: 1 object(s) inside are made from something in no plugin the save lists, so they aren't in the files
Note: 1 more object(s) inside aren't in the files, because the save doesn't say what they are.
Note: ...
wrote 2 ship file(s) to MyShips; skipped 2: 1 with no part list of its own in the save, 1 that the player doesn't own
```

The file name is the ship's name. Characters that Windows doesn't allow become `_`, a long name is cut, and a second ship with the same name gets `(2)`. A run that finds no ship to write ends with exit code 1. If the folder or a file is refused, or `--ship` matches no ship, the exit code is 2.

#### What a ship file holds

A ship file is a small UTF-8 JSON file. Positions are in the ship's own space, and angles are in radians.

| Field | What it is |
|---|---|
| `shipFile` | The version of the layout, now 1. |
| `name` | The ship's name, as the player typed it. In this and every other text in the file, an apostrophe, a sign such as `&`, or a letter outside English is written as a JSON escape, such as `\u0027`. |
| `designer` | A credit that a person can type in. The commands write `null`. |
| `madeBy` | The tool and version that wrote the file. |
| `gameVersion` | The game version of the save. |
| `template` | The record the ship was made from, or `null`. |
| `weaponGroups` | For each of the three groups, the `id` of one part, or `null`. |
| `parts` | Each part's `id`, `part`, `name`, `position`, `rotation` and `paint` (`null`, or three colors from 0 to 1). |
| `decorations` | Each named object inside: `item`, `name`, `placed`, `position`, `rotation` and `scale`. |
| `plugins` | The plugins that the parts and objects come from. |

A record is written as six hex digits, a colon, and the plugin's file name. The `name` of a part or object is `null` without `--data`, and with it when no name was found: the record has none, or its plugin isn't in the Data folder.

A ship file leaves out the character, the save's file name, the cargo, the crew, and form numbers that only mean something in that save. It does hold the ship's name, the plugin names, and every named object inside, which can include things that you left lying around.

**From a ship file back to a ship.** [BuildKit](https://github.com/taosecurity/BuildKit) 0.12.0 and later builds a plugin that sells the ship at a vendor. It is a C# library, so it needs the .NET SDK, and the plugin needs Ship Vendor Framework. The objects inside don't come along yet. See "Ship files" in its README.

### `outposts`: beacons and what is linked to them

`outposts` lists each outpost beacon with its location, the objects linked to it by cell, and the 5 most common kinds (`--data` names them; `--json` lists every kind). This excerpt is one of 6 outposts in a save, without `--data`:

```
> sf-save-reader outposts "Save12_....sfs" --redact
Outposts        6
  ...
  beacon FF07C0F7 in cell FF069235, location FF092695
          558  linked objects in 1 cell(s): 558 in FF069235
             31  Starfield.esm:18246D
             26  Starfield.esm:332540
             25  Starfield.esm:43
             20  Starfield.esm:1824A9
             18  Starfield.esm:2BC9D6
            438  of 238 other kinds
           29  other created objects in the beacon's cell
  ...
Note: ...
```

The counts are a floor: an object is counted when its record names the beacon, and some objects near a beacon don't. The save also doesn't show which planet an outpost is on, or who placed its beacon. Outpost locations that no beacon leads to, such as a quest's, are listed at the end.

### `items`: the player's credits and items

`items` lists what the player carries. This run is on a save of a level-8 character with one mod, which adds none of these items (lines marked `...` were left out):

```
> sf-save-reader items "Save4_....sfs" --data
Credits         87,650
Items           50 different
        156  002BAE3F Starfield.esm:2BAE3F  1.5kV LZR Cartridge  [AmmoLaserSmall]
        296  002B5590 Starfield.esm:2B5590  6.5mm CT  [Ammo65mm]
  ...
          2  00016758 Starfield.esm:16758  Cutter  [Cutter]  (favorite slot 10)
          1  00052792 Starfield.esm:52792  Deep Mining Space Helmet  [Spacesuit_Miner_Helmet]  (equipped)
  ...
         20  0000ABF9 Starfield.esm:ABF9  Med Pack  [Aid_MedPack]  (favorite slot 9)
  ...
Note: ...
```

- It is the player's whole inventory in the save, which may not be exactly what the game's inventory screen shows. What is in containers, in the ship's cargo or with a companion isn't listed.
- Items of the same kind are one line, also when the game keeps them apart. Two Cutters with different modifications count as 2.
- Each item has the name of its record. The game can show a longer name, because it adds words to the names of weapons, spacesuits and packs: its `Modified Calibrated Eon` is `Eon` here, and its `Constellation Pack` is `Constellation`. A name that you gave an item isn't shown, and its modifications aren't listed.
- The favorite slots are numbered from 0 to 11, as in the save. These aren't the keys that the game's quick menu shows: a Med Pack in slot 9 was at the key `0` there, the tenth place.

### Is the save modded? The two lines in `dump`

sf-save-reader knows no single mark in a save that says whether it is modded, so `dump` shows two different things:

- **Not official** counts the plugins in the save's list that don't come with the game, its updates or its DLC. This is the line to go by. Creations count too, also Bethesda's own.
- **Modded mark** is a letter `M` that the game writes into a save's file name, right after the character's 8-digit ID. The game works this out each time it saves. It writes the `M` when a mod is active, when the game being played already counts as modded, or after certain console commands. Creations that are all marked as achievement friendly don't count for it.

The two often differ. In our own saves, many with mods have no `M`, and a few with only the game's own files have one. So "no" doesn't mean that the save is without mods. "Can't tell" means that the file was renamed, or isn't named as the game names a save.

### `size`: what makes a save big

`size` adds up the parts of the save by size, and reads the change records as `walk` does. This run is on a save of a level-61 character with 62 plugins (lines marked `...` were left out):

```
> sf-save-reader size "Save44_....sfs" --top 3 --redact
File            (redacted)
On disk         4,783,200 bytes (compressed)
Unpacked        11,625,464 bytes, save version 153, 62 plugins
Sections (bytes unpacked, share of the unpacked save)
  header+plugins                   5,269   0.0%  the save header (character, place, play time) and the plugin list
  location table                     100   0.0%  where each section starts
  global data 1                  934,862   8.0%  engine state, types 0 to 16 (listed below)
  ...
  change forms                 7,157,901  61.6%  everything the game changed or created during play (the change records)
  global data 3                1,609,352  13.8%  engine state, types 1000 to 1009, with the script (Papyrus) data (listed below)
  ...
  string table                    37,027   0.3%  the strings that change records and global data point to by number
  procedural instance table    1,609,504  13.8%  keeps objects the game placed by procedure on the same FormID when their place is generated again; probably
Global data by entry type (top 3 by bytes in each table)
         bytes  type  what it holds
  global data 1: 17 entries, 934,862 bytes
       662,988     5  instanced forms database (one record per generated object instance)
       124,060     6  galaxy storage (stars and planets)
       109,285     7  planet manager
        38,529        (14 more types)
  ...
  global data 3: 9 entries, 1,609,352 bytes
     1,603,143  1001  script (Papyrus) data
         3,138  1000  process lists, second part
         1,547  1007  type 1007
         1,524        (6 more types)
Script (Papyrus) data  1,603,143 bytes
         bytes  share     count  part
            10   0.0%         1  header: the entry's type and length, and the script data's version
        83,872   5.2%     3,473  strings: script, variable and state names, and text
        31,624   2.0%     1,043  types: the variables of each script type and struct type
       840,884  52.5%    42,044  object table: one row for each script object: its script and the form it is attached to
            28   0.0%         2  detached objects: script objects that aren't attached to a form
        53,728   3.4%     4,477  struct table: one row for each struct
        15,442   1.0%       922  array table: one row for each array
             8   0.0%         0  stack table: one row for each running script
       328,453  20.5%    16,272  object data: the variables of the script objects
       158,595   9.9%     4,477  struct data: the members of the structs
        75,065   4.7%       922  array data: the elements of the arrays
        15,434   1.0%            the rest: running scripts, queues and event registrations; not decoded
Script types (top 3 by bytes): their script objects, with the variables, structs and arrays those hold
         bytes  share   objects  script
       217,292  13.6%       151  armillaryscript
       102,490   6.4%     2,770  TrapPressurizedTankScript
        96,580   6.0%     4,829  ReferenceAlias
     1,055,813  65.9%    34,296  (1,209 more script types)
String table    1,573 strings, 37,027 bytes
Procedural instance table  124,717 references, 1,609,504 bytes
  It probably keeps objects the game placed by procedure on the same FormID when their place is generated again.
  Highest FormID in it: FF03B7A8, 5.8% of the way through the range the game gives created objects (FF000800 to FF3FFFFF)
  References by the kind of their key:
       106,417  85.3%  parent: a key made from the object's parent, such as the pieces of something the game spawned
         8,759   7.0%  other: a number whose meaning isn't known
         8,012   6.4%  generated: a key made new for one object, such as a ship
  ...
Change records  57,397 records, 7,157,901 bytes
  changed          21,937 records    2,968,957 bytes  41.5%  forms from plugins that changed during play
  created          35,460 records    4,188,944 bytes  58.5%  objects the game created during play (form IDs FF...)
By type (top 3 by bytes)
         bytes   records   changed        bytes   created        bytes  type
     4,146,347    47,677    16,379    1,247,850    31,298    2,898,497  0 REFR
     2,698,036     3,426     1,996    1,526,053     1,430    1,171,983  1 ACHR
       133,846       798       798      133,846         0            0  8 QUST
  ...
```

The record bytes count each record whole (its header, its reference and string lists, and its data), so they add up to the change forms section; `size` warns if they don't. Two more lists follow. "By plugin, changed forms" says which plugins' forms the save holds changes for. "Created objects by the plugins they point to" is a hint at which mod made the objects created during play: such an object has no plugin of its own, so the list counts the plugins named in its references (usually the base object it was made from, and also its cell and keywords). One record can point to several plugins, so those rows overlap.

What the sections hold: the change records are read, and the meanings of the other sections come from the game's save code (FORMAT.md). The three global data tables are walked entry by entry and listed by entry type, with a plain name where the type is known. Of what the entries hold, only the script (Papyrus) data is broken down.

**Script data:** the list of parts (strings, types, the tables of script objects, structs and arrays, and their data) adds up to the whole entry; what isn't decoded, such as the running scripts, is "the rest". The script types follow, by the bytes of their script objects with the variables, structs and arrays those hold. `--top` works on that list too. A part that doesn't read is a warning (exit code 1) and is counted in the rest.

The last section, which `dump` and `compare` call "table 3", is split into the slot [1] section, the type directory, the string table and the procedural instance table. That last table holds a key for every object the game placed by procedure and gave a FormID, so it grows as more places are generated. The references are also counted by the kind of their key, such as objects placed on a planet's surface; what each kind stands for is our reading of the game. "Highest FormID" shows how far those objects reach into the range of FormIDs the game gives created objects (FF000800 to FF3FFFFF, about 4.2 million). In one of our saves, the table took 43% of a 38 MB unpacked save and reached 38% of that range.

Created objects are usually the biggest part of the change records: in our saves they made up 58% of the change records of a 4.8 MB save and 76% of a 46 MB one.

For an older save, `size` shows the sections only. If the global data or the tables at the end don't read exactly to where the next part starts, `size` says so in a warning (exit code 1) and shows "table 3" whole.

### `dump --json --no-records`: the header only

`dump --json --no-records` writes the JSON header, container and plugin list without reading any change record, so `body` is `null` (as for an older save). Use it to check a save's plugin list quickly. Without `--json` it is a usage error (exit code 2).

### `compare`: what differs between two saves

This run compares a manual save with the exit save made six seconds later:

```
> sf-save-reader compare "Save44_....sfs" "Exitsave0_....sfs" --redact
A  (redacted)
B  (redacted)

Header fields that differ:
  SaveNumber           A=44  B=45   (manual-save counter; only manual saves increment it)
  SaveTimeUtc          A=2026-10-21 18:34:44.619  B=2026-10-21 18:34:50.301   (real-world save time)

Plugin list: identical (62)

Structure: same section order and table counts
  section                size A       size B     delta  bytes differing (same-size sections)
  header+plugins          5,269        5,269         0  5
  location table            100          100         0  8
  global data 1         934,862      934,862         0  604
  global data 2          21,600       21,600         0  224
  change forms        7,157,901    7,158,869      +968  -
  global data 3       1,609,352    1,609,352         0  46
  form ID array         249,764      249,764         0  0
  table 3             1,646,616    1,646,603       -13  -
  total              11,625,464   11,626,419      +955

Note: the save type (Autosave/Quicksave/Save/Exitsave) is in the file name only; nothing inside the file records it.
```

#### `--quests`: the quests that differ

With `--quests`, `compare` lists the quests whose status, completed flag, done stages or objectives differ, in four groups by which save has the quest running. The plugin and section report isn't printed. This excerpt compares two saves of one character, without `--data` (with it, each quest has its name). The mod name was changed:

```
> sf-save-reader compare "Save12_....sfs" "Save13_....sfs" --quests --redact
A  (redacted)
B  (redacted)

Quests running in A only: 8
  ...
  00110C1F Starfield.esm:110C1F
    A: running, stage 10
    B: stopped, completed, stage 100
    stages done in B only: 100
    objectives: A 10=3 20=1; B 10=3 20=3
  ...
Quests running in B only: 25
  0500081C NewModA.esm:81C
    A: no record (its plugin isn't in this save's list)
    B: running, stage -
  ...
Quests running in both that differ: 2
  ...
Quests running in neither that differ: 20
  ...
Note: objectives are shown as index=state: 1 shown, 2 completed, 3 completed and shown, 4 failed, 5 failed and shown.
```

Quests are matched by plugin and number inside the plugin, so two saves with different load orders compare correctly. The four groups count a quest that is still starting as running. A save with no record of a quest counts as not running with nothing done, and an objective in state 0 counts as not there. A quest that doesn't decode is named in a message and left out (exit code 1).

#### `--good` and `--bad`: what the bad saves share

When you have several saves with a problem and several without it, name each group. `compare` then lists what every bad save has and no good one (status, completed, stages done, objective states), and also the reverse, since a stage missing from every bad save can matter as much as an extra one. Each group takes one or more `.sfs` files, and every save goes after `--good` or `--bad`. This excerpt is from one good save and two bad ones:

```
> sf-save-reader compare --good "Save12_....sfs" --bad "Save13_....sfs" "Save14_....sfs" --quests --redact
Good 1  (redacted)
Bad 1  (redacted)
Bad 2  (redacted)

Quests running in every bad save and no good one: 14
  0500081C NewModA.esm:81C
    every bad save, no good one: running
  ...
  000E87A9 Starfield.esm:E87A9
    every bad save, no good one: running; stages done 5 10; objectives 10=1
  ...
Quests running in every good save and no bad one: 7
  ...
  002D88B8 Starfield.esm:2D88B8
    every bad save, no good one: completed; stages done 100; objectives 10=3
    every good save, no bad one: running; objectives 10=1
  ...
Other quests with state that every save of one group has and none of the other: 24
  ...
```

#### `--plugin`: one mod's change records

With `--plugin <Mod.esm>`, `compare` lists the change records of that plugin that only one save has, or that differ. It compares each record's type, change flags, references, strings and data bytes. It says which of these differ, not what the bytes mean. The record version isn't compared. Objects the game created during play belong to no plugin, so they aren't listed. This excerpt's mod name was changed:

```
> sf-save-reader compare "Save12_....sfs" "Save13_....sfs" --plugin NewModB.esm --redact
A  (redacted)  (141 records of NewModB.esm)
B  (redacted)  (145 records of NewModB.esm)

Records in A only: 0

Records in B only: 4
  FD00672F NewModB.esm:672F
    B: type 7, change 0x80000000, 1 refs, 0 strings, 0 bytes
  ...
Records in both that differ: 27
  ...
  FD000051 NewModB.esm:51
    A: type 8, change 0x9C000002, 2210 refs, 0 strings, 11104 bytes
    B: type 8, change 0x9C000002, 1677 refs, 0 strings, 8439 bytes
    differs in: references, data
  ...
```

It works with `--good` and `--bad` too: a record is then listed when no good save's record equals any bad save's, and having no record counts as a state of its own. `differs in` then names the parts that differ between every good and every bad save that has a record, and `differs between some of the saves only` names the others. If none of the saves lists the plugin, a warning says so (exit code 1). If only some do, each save's line shows it.

`--quests` and `--plugin` can't be used together, and `compare` has no `--json`.

### Names from the game's plugins: `--data`

With `--data <folder>`, `records`, `quests`, `positions`, `ships`, `ship`, `ship-files`, `outposts`, `items` and `compare` with `--quests` or `--plugin` add names, read from the plugins in that folder (localized names from `Strings\` or the plugins' BA2 archives). For its statistics, `ship` also reads the records of ship parts, weapons, enchantments and magic effects, form lists, constructible objects (they put a part into the ship builder's menu), and the game settings. `--data` alone (or `--data auto`) looks for the folder in this order:

1. the `STARFIELD_DATA` environment variable;
2. every Steam library: `...\steamapps\common\Starfield\Data`;
3. Game Pass / Xbox app: `X:\XboxGames\Starfield\Content\Data` on each fixed drive.

A plugin's master that isn't in that folder is also looked for in `Documents\My Games\Starfield\Data`, when that folder exists, because the game loads plugins from there too. Only its list of file names and the header of the missing master are read there, to tell whether the master is light, medium or full, which decides how the plugin numbers its own records. Plugins that are only there still give no names, `positions --placed` reads no overrides from there, and on Linux the folder inside the Proton prefix isn't looked in.

It works the other way round too: with `Documents\My Games\Starfield\Data` as the `--data` folder, a missing master is looked for in the game's own Data folder: the first folder in the order above that holds `Starfield.esm` and isn't that Documents folder. Only its list of file names and the header of that master are read there, so plugins that are only there give no names. When the Documents folder holds no `Starfield.esm`, a warning says so: the game's own records then have no names, and for those you give the game's own Data folder. A master that is in neither folder counts as full, with a warning that names the folders searched, and then the plugin's own records may get no names.

`quests --data` also warns about quest records whose plugin isn't in the folder (the mod was removed since the save, or is only in the game's other Data folder: it has two, its own and `Documents\My Games\Starfield\Data`) and about a quest record whose form is now something else in its plugin (the mod changed since the save).

### Where saves and plugins are

- **Steam:** saves are in `Documents\My Games\Starfield\Saves`; the Data folder is `C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data` (or the Steam library you installed to).
- **Game Pass / Xbox app:** the game is in `X:\XboxGames\Starfield\Content`. The saves are kept inside the Xbox app's own container files (in the game's folder under `%LOCALAPPDATA%\Packages`), not as `.sfs` files. Export them to `.sfs` first, for example with HarukaMa's [starfield-xgp-import](https://github.com/HarukaMa/starfield-xgp-import), then run sf-save-reader on the exported file.
- **Vortex:** Vortex deploys mods into the game's real Data folder, so `--data` with the game's Data folder sees your mods.
- **Mod Organizer 2:** MO2 keeps mods in its own `mods` folder and shows them in Data only to programs it starts. Add `sf-save-reader.exe` as an executable in MO2 (with arguments such as `quests "<save>" --data "<game>\Data"`) and run it from MO2, so the mods' plugins are seen. Run outside MO2, only the plugins really in Data (the base game and Creations) get names, and a note of `ship` says that its statistics leave out what the other mods change.

## Privacy: `--redact`

sf-save-reader collects nothing and makes no network calls of its own. A save or folder that it reads can be on a network drive or in OneDrive, though, also one you didn't name: your Documents folder (with `--data`, when a master is missing) or a Steam library (with `--data auto`, or with the Documents folder as `--data` when a master is missing; see the limits below). See [PRIVACY.md](PRIVACY.md) for what it reads and writes.

A save's file name holds the character ID and the player name (in hex), and the header holds the player name. `--redact` replaces both with `(redacted)` in the output, and the file name with `(save)` in error lines and the log, so you can share the output. The folder of `ship-files` becomes `(folder)`.

It also hides ship names on the screen and in the log, and the location that `dump` and `compare` show, because that is the ship's name in a save made aboard a ship. A ship file still holds its ship's name, and `ship-files` still names each file after its ship. In a `compare` run the save's label stands before the placeholder in error lines and the log, as in `Good 2 (save)`. Plugin names, quest states, items and the rest of your ship and outpost data stay. So does the modded mark, but not the ID in front of it. So do other paths, such as the `--data` folder in a warning or the log: if yours holds your Windows user name, change it before you share them.

A warning about a master that is missing names the second folder that was searched without its path. A warning about that second folder itself (a damaged master there, or a folder that can't be listed) holds its full path, also with `--redact`; the log then leaves the path out. The path of `Documents\My Games\Starfield\Data` has your user name, and the path of the game's own Data folder can too. The format has no platform or account ID field that sf-save-reader reads.

## Logging and troubleshooting

- `--verbose` writes what the reader read and decided to the error stream (stderr): the file and container sizes, the header and plugin counts, how many change records were read and whether they ended where the save says, which Data folder was used, which plugins were scanned and how many forms were found, where names came from (a loose strings file or which BA2), and how long each part took.
- `--log <file>` writes the same lines, with times, to a file (the file is created or replaced; to protect your saves and mods it refuses a game or mod file name such as `.sfs`, `.esm`, `.esp`, `.esl`, `.ba2` or `.zip`, a folder, a name with a colon or ending in a dot or a space, a file you also gave as input, and any file that starts like a save). There is no log file unless you ask for one. A command that is refused for a quotation mark in a file or folder name writes no log, and an older log stays as it was.
- Errors name the file and say how to fix the problem, for example:

```
error: Save12.sfs: save version 143 (game 1.14.74.0) isn't supported; this reader reads save version 153 only
fix: sf-save-reader 0.13.0 reads change records for save version 153 (seen from Starfield 1.16.236 on) only; ...
```

For a bug report, run the command again with `--log sf-save-reader.log --redact` and attach the log.

Exit codes: 0 = done; 1 = done with warnings (or some quest or position records didn't decode), or `ship-files` wrote no file; 2 = usage error (an unknown command or option, an option before the save file, a missing value or a bad number, on Windows a file or folder name with a quotation mark, a `--ship` that is given twice or matches no ship or several ships, or a `ship-files` folder or file that is refused); 3 = error (the file can't be read, isn't a save, or its version isn't supported, the ships' part lists are damaged (`ship` and `ship-files`; `ships` warns and ends with 1), the game's list of the player's ships can't be read (`ship-files` without `--ship`; `ships` warns and ends with 1), `ship-files` can't write a file, or `extract` can't write its output file, or can't print its result line after writing it, `items` can't read the player's inventory, or a command's screen output can't be written, for example on a full disk). `--help`, `--version` and a run with no arguments, and a command whose error messages or `--log` file are on the full disk too, end with an unhandled error there, not with 3.

## JSON output

`dump --json`, `records --json`, `quests --json`, `positions --json`, `size --json`, `ships --json`, `ship --json`, `outposts --json` and `items --json` write one JSON object with `schemaVersion` (1 in sf-save-reader 0.13.0), `tool` (name and version), `file` and the data (`modded`, `save` and `body`, `records`, `quests`, `positions`, `size`, `ships` with `otherShipsWithPartList`, `otherShips`, `scriptedParts` and `notes`, `ship` with `notes`, `outposts` with `otherOutpostLocations` and `notes`, or `credits` and `items` with `notes`). `size` holds the script data under `scriptData` and the key kinds under `proceduralInstances.keyKinds`. A new field may be added without a new schema version; a field that is renamed or removed raises it.

`modded` has `fileNameMark` (`true`, `false`, or `null` when the file name can't tell) and `pluginsNotOfficial`, the number. Each item in `items --json` has `form`, `formId`, `plugin`, `localId`, `name`, `count`, `equipped` and `favoriteSlots` (empty for none).

Each ship in `ships --json` has `owned` (it is in the game's own list), `inQuestList` (the ship quest lists it; `null` if the quest's list can't be read), `name`, `hasPartList` and `partCount`. `otherShips` lists the ships with a part list that the player doesn't own and that aren't in `ships` (a home ship, a previous home ship or a ship that only the quest lists is there, with `owned` false), with `form`, `formId`, `name` and `partCount`; `otherShipsWithPartList` is their number. If the owned ships can't be read, `ships` is `null` and `otherShips` holds every ship with a part list, the player's own too. If the part lists can't be read, `hasPartList`, `otherShips` and `otherShipsWithPartList` are `null`. In `ship --json`, `owned` and `homeShip` are `null` if the owned ships can't be read. The `ship` object of `ship --json` has `name`, `form`, `formId`, `plugin`, `localId`, `owned`, `homeShip`, `template`, `hasPartList`, `parts`, `weaponGroups`, `interiorCell`, `objects`, `unnamedObjects`, `removedObjects` and `statistics` (`null` without `--data`, without a part list, or when a mod's numbers are too big to add up). An `interiorCell` that is `null` means that what is inside isn't known: `objects` is then empty and the two counts are 0. `statistics` has `shipClass`, the number of `engines`, the number of `partsNotFound`, and `values` with every number by its name. A value is a number, but `reverseSpeed`, `strafeSpeed`, `boostSpeed`, `boostFuel` and `boostRecharge` are always an object with `lowest` and `highest`; the lowest is the ship's number. `crew` is the ship's crew, `cargo` leaves the shielded cargo out, and `totalCargo` has both.

`statistics` also has these fields. The first three are `null` when they aren't known:

- `jumpRange` has `lightYears` (what the ship itself has: `null` when it is too heavy or has two or more grav drives), `inShipBuilder`, `tooHeavy` and the number of `gravDrives`.
- `mobility` has `value`, `lowBelow` (the limit; `null` without a reactor that has a class) and `low`.
- `landing` has `rating`, `needed` and `enough`. The first two are rounded to 4 decimals, and `enough` compares the exact numbers.
- `missing` says why `jumpRange`, `mobility` or `landing` is `null`, by its name. It is empty when none is.
- `equipmentModules` lists each module with its `part`, its `module` record, its `effects` and `doesMore` (it does something that isn't in the numbers). An effect has the `statistic` it changes (a name in `values`, or `null`), the `change`, `percent` (a `change` of -0.2 is then 20% less) and `counted`. `counted` is `false` when the game takes only one module of this kind and takes another one, and when the effect can't be worked out. Only the second has an entry in `notes`.

In `weaponGroups`, `powerEach` is `null` when the weapons of a group use different amounts of power, and `powerTotal` is the power of them all. Both are `null` without statistics, or when a part's record doesn't say how much it uses. `damage`, `shieldDamage` and `emDamage` are `null` for missiles and torpedoes, when the weapon's record has no such damage, and when the numbers aren't known. The angles of `ship --json` are in radians, as in a ship file. The `notes` of `ship --json` hold the notes of the text output, the parts and weapons that weren't found, the parts, weapons and settings with a number that can't be used, the module effects that aren't in the numbers, a mod's numbers that are too big to add up, and the interior cells that can't be read. Other warnings, such as a plugin that can't be read, are only in the error output, and exit code 1 says that there were some. The angles of `positions --json` are in degrees.

## Using it as a library

Reference `SfsReader.csproj` from your project (namespace `SfsReader`):

```csharp
var (container, save) = SaveFile.Open(path);          // header and plugin list
var body = SaveBody.Parse(container.Inner, save);     // change records (version 153)
foreach (var r in body.Records.Where(r => r.FormType == 8))
{
    var q = QuestState.Decode(container.Inner, r);
    Console.WriteLine($"{r.Form} {q.Status} stage {q.CurrentStage?.ToString() ?? "-"}");
}
var game = new GameData(@"C:\...\Starfield\Data") { Log = Console.Error.WriteLine };
```

`Inventory.OfPlayer` gives the player's inventory rows, credits included. `ModdedMark` tells about mods. For ships, `OwnedShips.Read` gives the player's ships, `CustomShips.Read` the part lists and interior cells, `ShipObject.In` the objects in a cell, `ShipStats` the statistics, and `ShipFile.Text` a ship file. Set `GameData.LoadOrder` to the save's plugins before `ShipStats`, or the statistics leave out what mods change.

A ship that was never changed in the ship builder has no part list in the save. `GameData.ShipsFromRecords` gives the parts, paint and weapon groups that its record in the plugin has, or says why there are none (`NoShipParts`):

```csharp
var owned = OwnedShips.Read(container.Inner, save, body, []);
var lists = CustomShips.Read(container.Inner, save, body);
game.LoadOrder = save.Plugins.Select(p => (p.Name, p.Kind)).ToList();
var bought = owned.Where(o => o.Owned && lists.Find(o.Form.FormId) == null).Select(o => (o.Form, o.Base ?? o.Form)).ToList();
foreach (var r in game.ShipsFromRecords(bought))
    Console.WriteLine(r.Ship != null ? $"{r.Ship.Name}: {r.Ship.Parts.Count} parts" : $"{r.Record}: {r.Why}");
```

These are the parts in the plugin now, not something that the save says. The commands `ship` and `ship-files` don't use this.

## Limits

- Read-only: it opens saves for reading only, shared, and writes only the files you ask for (`--log`, `extract`, `ship-files`).
- Of what the global data entries hold, only the script (Papyrus) data, the ships' part lists and cells, and the list of the player's ships are read. Of the change records' data, it reads quests, positions, the outposts' links and the player's inventory, not the inventory of anyone else (see FORMAT.md, "Not in this file").
- `items` needs to know everything that stands in front of the inventory in the save. If it meets something it doesn't know, it names it and lists nothing (exit code 3). All 1,011 of our own version-153 saves are read.
- The list of official plugins is that of game version 1.16.244. A file that a later update or DLC adds counts as not official until a new release of sf-save-reader.
- A ship that was never changed in the ship builder has no part list in the save, so `ship` can't list its parts and `ship-files` skips it. The library can read them from the ship's record (see "Using it as a library").
- A ship that the game picked at random from a list gets no parts from the library: the save names the list's ship, not the one that was picked. Some ships get parts without paint (`PaintUnsure`), because their record doesn't settle which paint scheme they wear.
- Most objects inside a ship can't be named, because their records don't say what they are. They are counted, and a ship file leaves them out.
- Statistics are values before skills, crew and power settings. The weapon numbers weren't compared with the game's screen. Missiles and torpedoes show no damage, because explosions aren't read. The shots of two EM weapons, EMP-80 and EMP-200, seem to explode too, so they may do more hull and shield damage than shown.
- With engines of different kinds, the lowest of each rating counts. The game's program says so, but no ship with different engines was compared with the game's screen.
- An equipment module's effect that works only under a condition, such as in combat, isn't in the statistics.
- A ship file can't be loaded into the game. sf-save-reader writes it and never changes a save.
- `outposts` counts are a floor, and the save doesn't show which planet an outpost is on.
- Change records, quests, ships, outposts and items: save version 153 only (above).
- The plugin list of a save of version 108, 120 or 121 can come out wrong: the game's code shows that these versions store it a little differently than sf-save-reader expects. We have no save of these versions to test with.
- A save whose header claims more than 8 times the file's own size in save data is refused as damaged (real saves unpack to under 3.5 times).
- It doesn't run the game's scripts, so "running" may still be "starting" for a quest that just began (FORMAT.md, "Quest state").
- `dump --json` on a damaged version-153 save prints the header and plugin list with `body` null and a warning in `save.Warnings`, and ends with exit code 1.
- With `--data`, `records`, `quests`, `positions`, `ships`, `ship`, `ship-files`, `outposts`, `items` and `compare` with `--quests` or `--plugin` print one warning line (exit code 1) when records they read belong to plugins that aren't in the Data folder. It names up to five of these plugins, and their records get no names. Other missing plugins of the save aren't mentioned there. For a ship with a part list, `ship` also counts the other plugins of the save that aren't there, and names up to five, in a note that leaves the exit code alone, because their changes to parts, weapons and the ship builder's rules aren't in the statistics. `positions --placed` says "placed: not found" for each such record.
- Names from a save or a plugin (the player name, plugin and master names, record names) are printed on one line: a control character, line break, bidi mark or zero-width character in a name appears as an escape such as `\n` or `\u202e`, so a crafted name can't fake a line or change your terminal. A sign that an old console code page would turn into a control character, such as a music note, appears as an escape too (`\u266a`). The JSON output keeps them as JSON escapes.
- With `--data`, a plugin file that is cut off isn't always noticed. A file cut off exactly between two top-level groups, or right after its header, looks whole and gets no warning. Neither does a cut behind the last form the save needs, because reading stops there (`positions --placed` and `ship` read the plugins that can override a reference or a ship part to the end, so they see such a cut in those). A file of full length whose missing part is only zeros can also get no warning.
- With `--data`, a plugin that lists itself or a loop of plugins as masters gets no warning: sf-save-reader reads each master's header once for its kind and never follows masters, so nothing loops.
- With `--data`, a plugin with both the light and the medium flag counts as medium, without a warning. None of the game's plugins has both.
- With `--data`, a plugin header whose `XXXX` size runs past the header's end is read up to that point, without a warning; nothing past the header is read.
- On a case-sensitive file system (Linux), when two Data files or two Strings folders have names that differ only in letter case, sf-save-reader reads one of them (the exact spelling when there is one, else the first in sorted order). For a name the run looks up, it warns and names the one it read. Keep only one of the two: a Windows folder normally can't hold such a pair.
- That case rule doesn't cover BA2 archives: of two archives whose names match except for letter case, the first in sorted order that holds the strings file is read, without a warning.
- With `--data`, the name of a ship part or weapon comes from the plugin that made it, so a new name that another mod gives it isn't shown. The statistics take the winning override, also when that copy is flagged as deleted. Of a weapon's damage they show hull, shield and EM only. In 174 plugins that were checked, one mod renames three ship weapons, no ship part is renamed, no ship part or weapon is flagged as deleted, and no ship weapon has another kind of damage.
- `--placed` reads each plugin that overrides a shown reference's plugin through to the end, one record header at a time, so with many large mods it can take a while. For its statistics, `ship --data` reads only some groups of a plugin. It reads those of ship parts, weapons, enchantments, magic effects, form lists and constructible objects from the plugins that hold the records it needs and from those that have one of these plugins as a master. It reads the game settings from every plugin of the save, because any of them can change one. So a damaged plugin that has nothing to do with ships can bring a warning too. It looks up names in the plugins of the ship's parts, weapons, objects and template.
- With `--data`, a plugin record is read whole into memory: a plugin with a record over 256 MB (no real plugin has one) can stop the run with an error instead of a warning for that plugin.
- `--log`, `extract` and `ship-files` refuse an output name with a colon on every system, Linux included, so a command works the same everywhere.
- `--data auto` also tries a network folder listed in Steam's `libraryfolders.vdf`. If Starfield.esm is there, that folder is read (read-only) like a local Data folder, over the network. Steam writes that file; name the folder with `--data <folder>` to avoid the search. The same search runs when the `--data` folder is `Documents\My Games\Starfield\Data` and a master is missing.

## Not yet

The price isn't shown.

## Similar tools

Two other community tools move ships, which sf-save-reader doesn't do.

- **Starfield Ship Transfer Tool.** This Windows program by MAXst191 copies a ship you changed from one save into another ([Nexus 18534](https://www.nexusmods.com/starfield/mods/18534)).
- **Transfer Spaceships Across Universes.** This SFSE plugin by LarannKiar exports a ship's layout and decorations in the game and imports them with console commands ([Nexus 13449](https://www.nexusmods.com/starfield/mods/13449)).

## Found a mistake?

Open an issue: https://github.com/taosecurity/sf-save-reader/issues

## Credits

sf-save-reader is made by Richard Bejtlich. It builds on:

- [StarfieldSaveTool](https://github.com/Nexus-Mods/StarfieldSaveTool) by insomnious: the container layout and the header field names.
- UESP: the VSVAL and form-reference scheme of the older games, and the plugin and BA2 layouts (with xEdit and Mutagen).
- HarukaMa's starfield-xgp-import, for Game Pass saves.
- CommonLibSF, for engine form-type names.
- [xEdit](https://github.com/TES5Edit/TES5Edit)'s public definitions, for where ship part and weapon records keep their values, and for the deleted and disabled form flags. With those of [Mutagen](https://github.com/Mutagen-Modding/Mutagen), also for enchantments, magic effects, form lists, constructible objects and game settings.

## License

MIT, see [LICENSE](LICENSE).
