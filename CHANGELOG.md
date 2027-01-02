# Changelog

## 0.13.0 (2027-01-02)

### Library

- **The parts of a ship that was never changed in the ship builder.** The save has no part list for a ship that was bought and left as it was. The new `GameData.ShipsFromRecords` reads its parts, paint, weapon groups and name from its record in the plugin, with the changes that other mods make to it. The result is a `CustomShip`, so `ShipStats` and `ShipFile` work with it.
- **When there are no parts, it says why** (`NoShipParts`): the save names no record, the plugin or the record is missing, the game picked the ship at random from a list, or the record has no parts or is damaged.
- `ShipFile.Text` takes a designer for the ship file. `ShipRecord.Ship` has what a ship's record holds.
- The commands are the same as in 0.12.0.

### Example

The README's example for bought ships ("Using it as a library"), on a save with two of them:

    Frontier: 20 parts
    Watchdog: 17 parts

### Checked

- Of the 1,522 ships in the game's own plugin, 1,206 give their parts, and 316 are picked at random from a list. 209 of the 1,206 have no paint in their record, and 78 more come without it because the record doesn't settle which scheme the ship wears. 87 have no name.
- Eleven ships of our own were compared with the ship files that their plugin was built from: every part, place, color and weapon group is the same.
- With a mod that replaces ships of the game, the 36 ships that it changes come with the mod's names and parts.

## 0.12.0 (2027-01-02)

### Fixes

- **A hab that adds grav jump thrust isn't a second grav drive.** With a mod such as TN's Hab Tweaks, `ship --data` gave a ship with an engineering hab two or more grav drives and a jump range of 0 light years. Grav drives are now told by their category in the ship builder's menu, as in the game. What the hab adds to the thrust still counts. When no part of the ship is in that category, its grav jump thrust counts as one drive.
- **A hab that adds reactor power isn't the reactor.** Such a hab could hide the class of the ship and the limit for low mobility. The reactor is now told by its category too. Only when no part of the ship is in it, the part with the most reactor power counts as the reactor.
- **Names have no `<ID=...>` in front.** Some mods have such a tag in their names, DarkStar's ship parts among them. The game doesn't show it, and now sf-save-reader doesn't either.

### Example

One of the game's own ships, a Stroud Vanquisher, in a made-up save with TN's Hab Tweaks 1.2, shortened:

    > sf-save-reader ship MadeUp.sfs --ship Vanquisher --data
    ...
        class                      C
    ...
        jump range                 23 light years
        mobility                   60 of 100 (below 45 is low for class C)

Before, these lines were:

        class                      the reactor has none
    ...
        jump range                 0 light years in the ship builder, because the ship has 2 grav drives
        mobility                   60 of 100

### Checked

- The 1,522 ships in the game's own plugin give the same class, jump range, mobility and landing check as in 0.11.0. With TN's Hab Tweaks, 0.11.0 gave 89 of them a second or third grav drive, and 0.12.0 gives none.
- The names were tested with made-up plugins only. We don't have DarkStar.

### Library

- New: `ShipStats.PartsIn` with the categories for reactors, grav drives, engines and shields, `GameData.LoadBuilderCategories`, and `ShipRecord.Makes`.

## 0.11.0 (2026-12-29)

### What's new

- **`items` lists the player's credits and items:** how many of each, what is equipped, and the favorite slots. `--data` adds the names, `--filter` keeps some of the items, and `--json` writes the data.
- **`dump` has two lines about mods.** One counts the plugins that don't come with the game, its updates or its DLC. The other says whether the game wrote its modded mark, a letter `M`, into the save's file name. The two can differ, and the README says why.

### Example

The items of a save of a level-8 character, shortened:

    > sf-save-reader items "Save4_....sfs" --data
    Credits         87,650
    Items           50 different
            156  002BAE3F Starfield.esm:2BAE3F  1.5kV LZR Cartridge  [AmmoLaserSmall]
    ...
              2  00016758 Starfield.esm:16758  Cutter  [Cutter]  (favorite slot 10)
    ...

The two new lines of `dump`, for a save with a large mod list:

    Not official    157 plugins that don't come with the game, its updates or its DLC
    Modded mark     yes: the M in the file name says that the game counted this session as modded when it saved

### Limits

- `items` shows what the player carries, not containers, the ship's cargo or companions. Each item has the name of its record, and the game can show a longer one (`Modified Calibrated Eon` is `Eon` here).
- As with the other commands that read records, `items` needs a save of version 153.

### For programs

- `items --json` has `credits`, `items` and `notes`.
- `dump --json` has the new field `modded`, with `fileNameMark` and `pluginsNotOfficial`.

### Library

- New: `Inventory.OfPlayer` and `ModdedMark`.

## 0.10.0 (2026-12-29)

### Fixes

- **`ships`, `ship` and `ship-files` could be wrong about which ships the player owns.** They read the list that the quest `SQ_PlayerShip` keeps. The game has a list of its own, the one its View Ships menu shows, and the two can differ. sf-save-reader now goes by the game's list. In 5 of 24 of our own saves from 2026 the lists differ: the prototype ship of the quest "The Best There Is" showed as owned after the quest took it back, and some ships the player has were left out. `ship-files` now writes those ships too, when they have a part list.
- If the ship quest can't be read, `ships` still lists the owned ships.

### What's new

- `ships` marks a ship that is in only one of the two lists, and a note says what that means. `ships --json` has the new field `inQuestList`. `owned` keeps its name and now follows the game's list.

### Example

The owned ships of a made-up save whose two lists differ, shortened:

    > sf-save-reader ships MadeUp.sfs
    Owned ships     2
      FF000813 (created)  (home ship, not in the ship quest's list)
    ...
      FF000812 (created)
    ...
      00000901 Starfield.esm:901  (previous home ship, not owned: only in the ship quest's list)
    ...
    Note: the save has two lists of the player's ships, and here they differ. ...

### Library

- `OwnedShips.Read` also takes the `SaveGame` and a list for problems, and `OwnedShip` has the new field `InQuestList`. A ship in the result isn't always owned: check `Owned`. `OwnedShips.HomeShip` is gone, because the home ship now comes from the game's list.
- FORMAT.md describes the second list of ships and all 43 component lists of global data type 6.

## 0.9.0 (2026-12-24)

### What's new

`ship` with `--data` now shows a ship's numbers the way the game does, with the jump range, the mobility and the landing check of the ship builder.

- **Jump range** in light years, before skills and crew. The line also says when a ship is too heavy to grav jump, has no grav drive, or has more than one.
- **Mobility** from 0 to 100, with the limit under which the ship builder calls it low. A ship with Panoptes Atlas engines shows none, because they turn a ship by values of their own.
- **Landing gear**: its rating, the rating the ship's mass needs, and whether it is enough.
- **Equipment modules** count. Their effects are read from the game's records, such as 20% less mass or 1 more reactor power. A module whose effect isn't in the numbers is named.
- A mod's changes to module effects and to the ship builder's settings and lists count too. The note about overridden parts and weapons now covers them, and it names the settings.
- `ship --json` has the new fields `jumpRange`, `mobility`, `landing`, `missing` (why one of these three isn't known) and `equipmentModules` in `statistics`, and `totalCargo` in `values`. The older fields keep their names.

### Example

The statistics of a made-up ship, shortened:

    > sf-save-reader ship MadeUp.sfs --ship "Paper Kite" --data Data
    ...
        cargo                      240, 40 of it shielded
    ...
        crew                       2, the lower of crew stations 2 and crew rating 3
      Movement
        jump range                 23 light years (22 in the ship builder, which leaves out what modules do to the mass)
        mobility                   71 of 100 (below 60 is low for class B)
        landing gear               enough: rating 2, 1 needed
    ...
      Equipment modules
        Hollow Rivets              mass -10%

### Fixes

0.8.0 has all of these. They change numbers in the text and in `ship --json`.

- The crew was often wrong, such as 7 where the game shows 10. It is now the lower of the crew stations and the crew rating, as in the game.
- The hull was 1 too low.
- The mass and the reactor power left out equipment modules, such as Buoyant Insulators and the Micro-Reactor.
- The class was the highest among the parts. It is now the reactor's, as in the game, and none when the reactor has none.
- The scan jammers of a ship with several were added up. The lowest counts.
- On a ship with different engines, the text showed most engine ratings as a range. The lowest counts, so it alone is shown. The JSON output still has both.
- The top speed left out a part that isn't an engine but has a speed of its own. In the game the lowest counts, whatever part it is on.
- A Panoptes Atlas engine wasn't counted among the engines.
- A damaged mod with an infinite number, or one that is no number at all (NaN), in a part or weapon stopped `ship --json` with an error. Now that number is left out, and a warning names the part or weapon. For a part, the jump range, mobility and landing check aren't shown.

### Changes

- The cargo line has the shielded cargo in it, as in the game. In the JSON output `cargo` still leaves it out.
- `ship --data` now looks for the ship builder's settings in every plugin of the save. So a damaged plugin that has nothing to do with ships can bring a warning and exit code 1.
- The crew stations and crew rating are on the crew line, and the lander thrust is the rating on the landing gear line.
- The note of `ship-files` about a ship without a part list now says how to give it one: change something in the ship builder, such as one part's color, and save the game.

### Limits

- The price isn't shown.
- An equipment module's effect that works only for a time or under a condition isn't counted. A warning names it when it changes one of the numbers shown.
- When a part or setting has a number that can't be used, the jump range, mobility and landing check are all hidden, also when only one of them needs that number.

### Library

- New: `ShipBuilder` (the jump range, mobility and landing formulas), `GameData.LoadSettings` with `GameSetting`, and in `ShipStats`: `Jump`, `Mobility`, `Landing`, `Missing`, `Modules`, `ChangedSettings` and `Finite`. Check `Finite` before you write the numbers as JSON.
- `ShipStats.Unusable`, a list of names, replaces `ShipStats.CurveValues`, a count. `ShipRecord` changed in the same way, and also holds what an enchantment, a magic effect or a form list says.
- `StatRule.SlowestEngine` and `StatRule.EngineRange` are gone. `StatRule.Lowest` replaces them: the lowest number counts, whatever part it is on.

## 0.8.0 (2026-12-24)

### What's new

sf-save-reader can now read the ships you changed in the ship builder. You can keep a copy of every changed ship before you go through the Unity, share a ship's layout, and read its numbers.

- `ship --ship NAME|ID` shows one ship: its parts with position, rotation and paint, its weapon groups, and the objects inside that the save names. Items placed in decorating mode are marked.
- With `--data`, `ship` also shows names and statistics. Parts from DLC and mod plugins count too, and a missing plugin is named. That includes a mod that adds nothing to the ship but may change its parts: the statistics then leave its changes out, and a note says so and names up to five of these mods.
- `ship-files <file.sfs> <folder>` writes a ship file (`.ship.json`) for every owned ship that has a part list, or for one ship with `--ship`. The file holds the parts, paint, weapon groups and named objects, and nothing that names the character or the save. It never overwrites a file.
- `ships` also shows each ship's name, its number of parts, and whether the save has its part list. Other people's ships with a part list are listed too, so you can use them with `ship` and `ship-files`. `ships --json` has the new fields `name`, `hasPartList`, `partCount`, `otherShipsWithPartList` and `otherShips`.
- `--redact` also hides ship names on the screen and in the log. A ship file still holds its ship's name. The location in `dump` and `compare` is hidden too, because in a save made aboard a ship it is the ship's name; earlier versions showed it.

### Example

A made-up save with three owned ships, two of which have a part list, and one other ship:

    > sf-save-reader ship-files MadeUp.sfs MyShips
      Paper Kite.ship.json  5 parts, 2 objects inside (1 placed in decorating mode)
      Tin Heron.ship.json  2 parts, 0 objects inside (0 placed in decorating mode)
    warning: 1 object(s) inside are made from something in no plugin the save lists, so they aren't in the files
    Note: 1 more object(s) inside aren't in the files, because the save doesn't say what they are.
    Note: ...
    wrote 2 ship file(s) to MyShips; skipped 2: 1 with no part list of its own in the save, 1 that the player doesn't own

### Limits

- Ships are read from save version 153 only.
- A ship that was never changed in the ship builder has no part list in the save, so its parts can't be listed.
- Most objects inside a ship can't be named, because the save doesn't say what they are.
- Statistics are values before skills, crew and power settings. The weapon numbers come from the game's records and weren't compared with the numbers the game shows.
- Missiles and torpedoes show no damage. It is in the record of their explosion, which sf-save-reader doesn't read.
- With engines of different kinds, the slowest engine sets the top speed and the other engine ratings are shown as a range.

### Not yet

- Price, jump range, mobility and a landing check aren't shown.

### Fixes

- `positions` left out every record that has a position without change flag 0x02000000, so most positions were missing. In 11 saves it now lists 453,136 records, where 0.7.2 listed 183,602. The records that 0.7.2 listed read the same. Every version since 0.2.0 had this.
- On a console with an old code page, such as 437 in the USA, a sign such as a music note in a name was written as a control character. It now appears as an escape (`\u266a`), in every command.
- On Windows, every command now refuses a file or folder name with a quotation mark, with exit code 2 and without writing a log. A backslash before a closing quote, as in `"D:\Data\"`, puts the mark there, and the options behind it became part of the name.
- `ships` said that no field is known for a ship changed in the ship builder. The save has a part list for such a ship.
- The help and the message about an older save tied save version 153 to Starfield 1.16.244 alone. They now say that it is seen from 1.16.236 on.

### Library

- New: `CustomShips` (the part lists and interior cells), `ShipObject` (the objects in a cell), `ShipStats`, `ShipFile`, and `GameData.LoadShipRecords` with `ShipRecordOf`.
- `Positions.ChangeFlag` is gone. `Positions.MovedFlags` and `Positions.PlacedFlags` replace it, and `Positions.Applies` and `Positions.Decode` follow the wider rule. New: `Positions.After`, which reads the form flags and the scale behind a position.
- FORMAT.md has new sections on ships, their interiors and the objects inside, and a corrected rule for which records hold a position.

## 0.7.2 (2026-12-22)

Run your check again with this version if more than 50 plugins gave a warning, or if a plugin may be cut off (an unfinished download or copy).

### Example

A made-up plugin that is cut off inside a record's header. 0.7.1 ended this run without a word and with exit code 0. Now the run ends with exit code 1:

    > sf-save-reader records MadeUp.sfs --data Data
    #0      0x00000150 type 8   01000800 Patch.esm:800                           change 0x00000002  1 refs, 4 bytes  (no name)  [MadeUp01000800]
    #1      0x00000161 type 8   01000801 Patch.esm:801                           change 0x00000002  1 refs, 4 bytes
    ...
    warning: Patch.esm: can't read its records (the file is cut off at 0x9B, inside the record or group header at 0x91)

### Fixes

0.7.1 has all of these. The first two were also run on 0.7.0 and 0.1.3, which have them; the others weren't tested on older versions.

- With `--data`, only the first 50 warnings about plugins were kept, so a damaged plugin behind them was never named. Every warning is now printed, each text once.
- A plugin file that was cut off inside a record or group header, or inside a group, gave no warning, and the forms behind the cut had no names without a word. It now gives a warning with the place of the cut. A file cut off exactly between two groups, or right after its header, still looks whole (README, "Limits").
- With `STARFIELD_DATA` naming `Documents\My Games\Starfield\Data`, and that folder as the `--data` folder, a missing master was not looked for in the game's own Data folder. The search now goes on past that folder.
- With that Documents folder as `--data` and no `Starfield.esm` in it, the warning asked whether it is the game's Data folder. It now says which folder it is, and to give the game's own.
- A command whose screen output couldn't be written (a full disk behind a redirected output) blamed the save and said to close the program that has it open. It now says that the screen output couldn't be written. `--help`, `--version` and a run with no arguments, and a command whose error messages or `--log` file are on the full disk too, still end with an unhandled error there.

### Library

- `GameData.Warnings` now holds every warning. A caller that uses `Load` with its default `warnMissing` can get one for each missing form.

## 0.7.1 (2026-12-22)

### Example

A usage error, whose `fix:` line is now about that error:

    > sf-save-reader records MadeUp.sfs --limit all
    error: --limit needs a whole number, not 'all'
    fix: give --limit a whole number of 0 or more, for example --limit 100; `sf-save-reader --help` lists each command's options

### Fixes

0.7.0 has all of these. Older versions weren't tested for them.

- `dump`, `walk`, `size` and `extract` accepted `--data` without a word. They now say on stderr that it does nothing there.
- `--version --log <file>` was called an unknown command. It now prints the version (and writes no log).
- A usage error's `fix:` line was often about where the save files go, or was missing. Each usage error now has a `fix:` line about that error.
- On Linux, `extract save.dat Save.dat` was refused as writing over the input save, though the two names are different files.
- `extract`: when the last result line couldn't be printed (a full disk behind a redirected output), the error read as if the output file couldn't be written. It now says that the output file is complete.
- With `--data`, `Documents\My Games\Starfield\Data` was looked for in every run. It is now looked for only when a plugin's master is missing.
- The warning about a missing master didn't say which folders were searched. It now names them; the second one without its path.
- With `Documents\My Games\Starfield\Data` as the `--data` folder, a light or medium master that is only in the game's own Data folder was counted as a full plugin, so the plugin's own records could get no names. It is now looked for there, in the folder that `--data auto` finds.

### Library

- New: `GameData.FindMastersDir`, a function that is called once, for the first missing master, to find the second folder; and `DataFolder.IsDocuments`. The `mastersDir` argument of `GameData` works as before.

## 0.7.0 (2026-12-22)

### What's new

- With `--data`, a plugin's master that isn't in the Data folder is now looked for in `Documents\My Games\Starfield\Data` too. A light or medium master that is only there is counted as what it is, so the plugin's own records get their names. Only that folder's list of file names and the header of the missing master are read. Plugins that are only there still give no names.
- In a `compare` run with `--redact`, an error says which save it is about: `Good 2 (save)`. The error line in the log now names the save too, for every command.
- `compare` without `--quests` or `--plugin` now says on stderr that `--data` does nothing there.

### Example

Made-up saves. `Save3.sfs` is not a save:

    > sf-save-reader compare --good Save1.sfs --bad Save2.sfs Save3.sfs --quests --redact
    Good 1  (redacted)
    Bad 1  (redacted)
    error: Bad 2 (save): the file is only 35 bytes, too short for a Starfield save (cut off or not a save?)
    fix: is this a Starfield .sfs save? ...

### Fixes

Older versions than 0.6.0 weren't tested for these.

- `--redact`: a save given as the `--data` folder by mistake showed its path and file name in the error. 0.6.0 has this.
- `extract --redact`: a save's name typed without its `.sfs` ending, or a folder given as the save, showed its full path in the error and the log. 0.6.0 has this.
- `outposts --data`: the warning about plugins missing from the Data folder said "record(s)" but counted kinds of object, so 500 walls of one kind read as 1. 0.6.0 has this.
- An empty `--plugin` name listed the objects created during play. It is now a usage error. 0.6.0 has this.
- `compare --good --bad`: a save given twice in one group counted as two saves that agree; it is now refused. 0.6.0 has this.
- On Linux, two saves whose paths differ only in letter case were taken for one. 0.6.0 has this.
- A light or medium master that is only in `Documents\My Games\Starfield\Data` was counted as a full plugin, so the plugin's own records could get no names. 0.6.0 has this.
- The warning about records of plugins that aren't in the Data folder gave only one reason, that the mods were removed. It now also names the other: they are only in the game's other Data folder (it has two, its own and `Documents\My Games\Starfield\Data`). 0.6.0 has this.
- A usage error of `compare` or `extract` with an option before the files showed the form with one file. 0.6.0 has this.
- With `--redact`, a mistyped command was shown only as `(save)`; it is now called an unknown command. 0.6.0 has this.
- A mistyped command without a file, or a save without a command, got "needs a save file". It is now called an unknown command. 0.6.0 has this.
- `extract`: when the output file couldn't be written (a folder that doesn't exist, or one you can't write to), the error named the save and the fix line was about the save. Both are now about the output file. 0.6.0 has this.
- `--help` now says that only the commands that show `--data` use it, that `--redact` also covers the log, and lists a status or completed difference for `compare --quests`.
- The docs: `compare --good --bad --plugin` was described as what every bad save shares; it lists the records that differ between every good and every bad save. Added: the usage errors and stderr lines of `compare`, what FORMAT.md says about the second reference of a position record, that `--redact` keeps ship and outpost data, the limit on a save's claimed size, and that the Documents folder, which `--data` now looks in, can be on a network drive or in OneDrive.

## 0.6.0 (2026-12-22)

### What's new

- `compare <a> <b> --quests` lists the quests that differ between two saves (status, completed, stages done, objectives), grouped by which save has each one running. `--data` names them.
- `compare --good <saves> --bad <saves>` with `--quests` or `--plugin NAME` takes several saves in two groups and lists what every bad save has and no good one, and the reverse.
- `compare <a> <b> --plugin NAME` lists one plugin's change records that only one save has or that differ, and which parts differ: type, change flags, references, strings or data.

### Example

Excerpts from saves of one character, with mod names changed. `compare --quests` on two saves:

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

One good save and two bad ones:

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

One mod's change records:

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

## 0.5.0 (2026-12-22)

### What's new

- New command `ships` lists the ships the player owns, says which one is the home ship and which was the one before, and shows the template each ship was made from. With `--data` it names them. It also counts two scripted ship parts (armillaries and pressurized tanks) over the whole save. The output says what it can't tell: whether a ship was changed in the ship builder, and which ship a part belongs to. `--json` writes the same data.
- New command `outposts` lists the outpost beacons in a save. For each one it shows the outpost's location, how many objects are linked to the beacon in each cell, and the most common kinds of them, which `--data` names. Outpost locations that no beacon leads to, such as a quest's, are listed apart. The output says that the counts are a floor, and that the save doesn't show which planet an outpost is on. `--json` writes the same data with every kind.
- `size` breaks down the script (Papyrus) data. It lists the parts (strings, types, the tables of script objects, structs and arrays, and their data) with counts and bytes, and what isn't decoded as "the rest", so the parts add up to the whole entry. It then lists the script types by bytes, with each type's script objects, their variables, and the structs and arrays those hold. `--top` works on this list too. A part that doesn't read is a warning (exit code 1) and is counted in the rest. In `--json` this is the new key `scriptData`.
- `size` counts the references of the procedural instance table by the kind of their key, such as objects placed on a planet's surface. In `--json` this is the new key `keyKinds` under `proceduralInstances`.
- FORMAT.md describes where a save keeps the player's ships and outposts, which object a created reference was made from, the script (Papyrus) data up to the running scripts, and the kinds of key in the procedural instance table.

### Example

`ships` on a save of a level-61 character, and one outpost of another save (lines left out):

    > sf-save-reader ships "Save44_....sfs" --redact
    Owned ships     3
      00180F16 Starfield.esm:180F16  (previous home ship)
        made from a template its plugin names (--data shows it)
      FF028566 (created)  (home ship)
        made from Starfield.esm:F31CE
    > sf-save-reader outposts "Save12_....sfs" --redact
    Outposts        6
      beacon FF07C0F7 in cell FF069235, location FF092695
              558  linked objects in 1 cell(s): 558 in FF069235
                 31  Starfield.esm:18246D

### Fixes

- `records --limit 0` and `positions --limit 0` list everything, as leaving `--limit` out does. Before, they printed nothing and gave no message.
- With `--redact`, the log's `command:` line and the "unexpected argument" error also hide a mistyped save name that names no file. Before, only a name ending in `.sfs` or naming an existing file was hidden there. A save name given where the command belongs (the command forgotten) is now hidden too, in the error and in the log.

## 0.4.0 (2026-12-17)

### What's new

- New command `size` shows what takes the space in a save. It lists each section of the unpacked save with its size, its share, and what it holds in plain words. It then breaks the change records down by type and by plugin, split into forms that changed and objects the game created during play, with record counts and bytes. A third list counts the plugins that the created objects point to, as a hint at which mod made them. Each list keeps its 10 biggest rows (`--top N` changes that, and `--top 0` keeps all) and sums the rest. `--json` writes the same data under `size`.
- `size` also walks the three global data tables entry by entry and lists each table's entries by type, with bytes and a plain name where the type is known (for example type 5, the instanced forms database, and type 1001, the script (Papyrus) data). What the entries hold isn't decoded.
- `size` splits the end of the save into its real parts: the slot [1] section, the type directory, the string table (strings and bytes) and the procedural instance table. For that last table it shows how many references it keys, its bytes, the highest FormID in it, and how far that FormID reaches into the range of FormIDs the game gives created objects (FF000800 to FF3FFFFF). The table probably keeps objects the game placed by procedure on the same FormID when their place is generated again. On a save from one of our test sessions it took 43% of the unpacked save. In `size --json`, the `sections` list names these four parts instead of "table 3", and the new keys `globalData`, `stringTable` and `proceduralInstances` hold the details.
- `size` checks its own sums: the parts must add up to the unpacked save, each global data table must end where the next section starts, and the change records must add up to the change forms section. A mismatch is a warning (exit code 1). On our saves every check passes, and the created-object counts match those of the walk.
- Older saves get the sections only. A damaged save of version 153 gets the sections with a warning (exit code 1). If the global data or the end of the save doesn't read exactly, the end of the save is shown whole as "table 3", with a warning.
- FORMAT.md describes the global data entry layout (types 0 and 2 hold a file position, types 1, 3, 101, 102 and 1000 have a list of string indexes before their length, and type 1009 is the type alone), the string table and the procedural instance table.
- The program now runs on .NET 10 instead of .NET 9, whose support from Microsoft ended on 2026-11-10. Install the ".NET Runtime 10" if it says .NET is missing. Earlier versions said a newer .NET would also run them; that was wrong, and 0.3.0 needs .NET 9 itself.

### Example

`size` on a save of a level-145 character with only official plugins (14 plugins, 46 MB on disk; lines shortened):

    > sf-save-reader size "Save2283_....sfs" --top 2 --redact
    On disk         46,020,960 bytes (compressed)
    Unpacked        115,689,045 bytes, save version 153, 14 plugins
      change forms                84,206,688  72.8%  everything the game changed or created during play (the change records)
      global data 3               10,030,260   8.7%  engine state, types 1000 to 1009, with the script (Papyrus) data (listed below)
      procedural instance table   11,644,924  10.1%  keeps objects the game placed by procedure on the same FormID when their place ...
      global data 1: 17 entries, 6,283,777 bytes
         4,486,368     5  instanced forms database (one record per generated object instance)
           968,248     7  planet manager
      global data 3: 9 entries, 10,030,260 bytes
         9,996,315  1001  script (Papyrus) data
    String table    3,861 strings, 102,022 bytes
    Procedural instance table  954,540 references, 11,644,924 bytes
      Highest FormID in it: FF12EE29, 29.5% of the way through the range the game gives created objects (FF000800 to FF3FFFFF)
    Change records  717,331 records, 84,206,688 bytes
      changed         187,858 records   20,008,036 bytes  23.8%  forms from plugins that changed during play
      created         529,473 records   64,198,652 bytes  76.2%  objects the game created during play (form IDs FF...)

### Fixes

- A file whose header claims more than 8 times its own size of save data is refused before anything is allocated (exit code 3). The error names the claimed size and the file size, and the fix line says the file is not a Starfield save, or a damaged one. Before, a 100-byte made-up file that claimed 2 GB made the reader reserve 2 GB. Real saves unpack to 1.7 to 3.4 times their size.
- `dump --json` no longer stops when a header float (experience or experience required) isn't a number: it writes `"NaN"` or `"Infinity"` as a string there, as `positions --json` already does. Before, it printed an error and no JSON.
- `extract --redact` says `wrote N bytes to (file)` instead of naming the output file, which often carries the save's name, and the log's `command:` line shows `(save)` for it. Before, it printed the output path, and the log named it too.
- A character outside the basic plane that should be escaped (for example the invisible tag characters U+E0001 to U+E007F) is now escaped even when its two halves reach the output in separate writes. Before, each half was checked alone and the character went out as it was.
- `positions --placed` says when its choice of override is a guess. The save lists full, then light, then medium plugins and doesn't say how they interleave in the load order, so between two unrelated overriders of different kinds the reader can't know which one wins. The line then reads `(override in A.esm, a guess: B.esp may win instead)`, and `--json` lists those plugins in the new key `placedMayAlsoWin` (empty when the choice is certain). Before, a guess was shown as certain.
- README "Limits" now also names four known limits: BA2 archives whose names differ only in letter case, the time `--placed` can take with many large mods, a plugin record over 256 MB, and the colon refused in output names on every system.

## 0.3.0 (2026-12-10)

### What's new

- `positions --placed` now reads the winning override. A mod that moves a reference of the game or of another mod does it with an override in its own plugin. Before, `--placed` compared the saved position only with the plugin that made the reference, so a moved reference showed a false distance. Now it compares with the winning override (a plugin that lists another as a master wins over it, else the later one in the save's plugin list), and the line ends with `(override in <plugin>)` (the JSON has a new `placedFrom` key; every existing key is unchanged). It reads only plugins in the Data folder that list the reference's plugin as a master. On a large modded save it took about 6 seconds and found 18 overridden references among 3,610.
- `records --data` and `positions --data` now print a warning line (and end with exit code 1, as `quests` does) when records belong to plugins that aren't in the Data folder. Saves from other players meet this often. Before, those records just had no names.
- `dump --json` on a damaged save of version 153 now prints the header and plugin list (`body` is `null`) with a warning in `save.Warnings`, and ends with exit code 1. Before, it printed nothing and ended with exit code 3. The output of `dump --json --no-records` and every existing JSON key are unchanged.
- On Linux, two Data files or two Strings folders whose names differ only in letter case now follow one rule: the exact spelling is read, else the first in sorted order, and a warning names the one that was read. The warning appears only for a name the run looks up.

### Example

`positions` with `--placed` on a made-up save, after a mod's plugin moved one of the game's own references (the line is shortened):

    > sf-save-reader positions MadeUp.sfs --data "D:\Games\Starfield\Data" --placed --filter 812
    00000812 Starfield.esm:812   x 1.50  y -2.25  z 10.00  angles x - y - z 90.0  cell 00000800 Starfield.esm:800
        placed x     100.00  y       0.00  z       0.00  angles x 0.0 y 0.0 z 0.0  apart 99.03  (override in MadeUpMover.esp)

### Fixes

- Option checks: `--no-records` without `--json` and a `--lang` that isn't a language code are now usage errors (exit code 2); `--lang` used to end with exit code 3 and a misleading "is this a Starfield save?" hint. `extract` onto a file that already exists also ends with exit code 2, like its other refusals. `-h` and `/?` count as a request for help only in option position, so `--filter -h` filters by "-h".
- A damaged or hand-made plugin or BA2 archive under `--data` no longer stops the run: a plugin that can't be read gives a warning that names it, an archive is skipped, and a BA2 entry that claims more than 256 MB unpacked is refused before anything is allocated. An `XXXX` size near 2 GB in a plugin no longer overflows the bounds check.
- `positions --data --limit N` without `--filter` reads names and positions only for the records it shows, so a short listing of a big save is faster.
- Angles that are `-0.0` (or round to it) are printed as `0.0` in the text and as `0` in the JSON.
- `--log` and `extract` also refuse `.exe`, `.ini` and `Plugins.txt`, and a link whose target is a game or mod file. A `\\?\` long-path prefix is accepted on Windows.
- Names are escaped by code point, so format characters outside the basic plane (for example the tag characters U+E0001 to U+E007F) are written as `\U000e0001` instead of passing through. With `--redact`, the "can't write the log file" error shows `(file)`. An error after `--data auto` found the folder now names the save again.
- A last chunk stored as one byte is now read instead of refused as cut off, and a check that could never fire was removed.
- Docs: the README table rows of `records`, `quests` and `positions` list `--lang`; PRIVACY.md and the README name the one network exception (`--data auto` may read a network library folder listed by Steam); AGENTS.md names the `positions` count line on stderr.

### Download

Download `sf-save-reader-0.3.0.zip`, unzip it to a folder and run `sf-save-reader.exe --version` in the `sf-save-reader-0.3.0` folder it makes. It needs the .NET 9 runtime (or later). The SHA-256 checksum is in `sf-save-reader-0.3.0.zip.sha256`.

## 0.2.0 (2026-12-10)

### What's new

- `positions`: a new command that prints where a save holds each placed object and actor that moved or changed since the plugin placed it: x, y and z, the angles the save stores (in degrees), and the cell it is in. With `--data` it adds names. With `--placed` it also prints where the plugin places it and how far apart the two are, which shows whether a save kept an old position after a new version of a mod moved one of its own references (it compares with the plugin that made the reference, not a later plugin's override). FORMAT.md, "Reference positions", has the layout.
- `dump --json --no-records`: the JSON header, container and plugin list without reading any change record (`body` is `null`, as for an older save). On a large modded save it took well under a second and under 200 MB of memory, where the full `dump --json` took over a minute, about 4 GB of memory and wrote over 500 MB. Use it when you only need the plugin list or the header, for example to check a save's load order.

### Example

A made-up test save with two position records (one object turned 90 degrees about z, one actor turned 180 degrees):

    > sf-save-reader positions MadeUp.sfs
    00000812 Starfield.esm:812                       x       1.50  y      -2.25  z      10.00  angles x - y - z 90.0  cell 00000800 Starfield.esm:800
    00000814 Starfield.esm:814                       x       7.00  y       8.00  z       9.00  angles x 0.0 y 0.0 z 180.0  cell 00000801 Starfield.esm:801
    2 position records: 2 decoded, 0 not decoded, 2 shown

### Fixes

- `quests`: a quest whose alias list holds a "created" alias now decodes. Such an alias carries 4 more references, not 3 as FORMAT.md said. Before, the quest was reported as not decoded ("the blocks used ... of ... references") and the command ended with exit code 1. Seen in a large modded save; FORMAT.md, "Created aliases", has the evidence. A made-up record of the same shape is now a test.
- `records --data` is faster on a big save: it reads the base objects of placed references with one pass over each plugin, where it read the plugin again for every base object it hadn't seen. A full `records --data` listing of a 14 MB save made about 7,450 such passes. The names it prints are the same.
- `records`, `quests` and `positions` with `--data` now end with exit code 1 when the Data folder gave a warning: no Starfield.esm in the folder, a plugin whose names or records can't be read, or (for `quests`) quest records from plugins of the save that aren't in it. Before, these warnings were printed but the exit code stayed 0, so a script that reads only the exit code missed them. The "no Starfield.esm" warning is now printed with the others at the end.
- A mistyped or misplaced option is now a usage error (exit code 2) that names it. Before, an unknown option was ignored, so `dump <save> --json --no-record` (a typo of `--no-records`) quietly wrote the whole JSON; an option before the save file gave "no such file"; and a bad number for `--type` or `--limit` ended with exit code 3, as if the save were at fault. `--help` and `--version` after a command still show the help or the version.
- `records` and `positions` warn (exit code 1) when `--plugin` names a plugin that isn't in the save's plugin list. Before, a typo in the name gave no output and exit code 0.
- Names from a save or a plugin are now printed with their control characters, line breaks, bidi marks and zero-width characters as escapes (`\n`, `\u001b`, `\u202e`). Before, they were printed as they were, so a crafted player name, plugin name or record name could add a fake line or send codes to the terminal. The JSON output is unchanged (its strings were already escaped).
- `--log` and `extract` now refuse a game or mod file name (`.esm`, `.esp`, `.esl`, `.ba2`, `.zip` and the like, as well as `.sfs`), a folder, a name with a colon (which on Windows writes a hidden stream into another file) and a name ending in a dot or a space, with exit code 2. Before, `--log MyMod.esm` replaced the plugin with the log. The PMT shared test sets (out paths, damaged plugins, terminal text, path spellings) are now in `tests/shared` and run with the tests.
- With `--redact`, an error about the `--data` folder (for example a folder that doesn't exist) now names that folder. Before, it was labeled `(save)`, as if the save were at fault. The save's own name is still hidden.

### Download

Download `sf-save-reader-0.2.0.zip`, unzip it to a folder and run `sf-save-reader.exe --version` in the `sf-save-reader-0.2.0` folder it makes. It needs the .NET 9 runtime (or later). The SHA-256 checksum is in `sf-save-reader-0.2.0.zip.sha256`. The zip and its checksum are now built by the release job from the released source, and the zip now holds PRIVACY.md (what the tool reads and writes), which the README links to.

## 0.1.3 (2026-11-20)

### What's new

This is a small fix release. When a save is from an older version of Starfield, the message that tells you what to do now names the tool's real version. Before, it always said "sf-save-reader 0.1". Nothing about how saves are read has changed.

### Example

A test save marked as save version 152 (an older game version) is refused with exit code 3, and the fix line names the version you are running (the file name is shortened; the test save gives its game version as 9.9.9.0):

    > sf-save-reader walk OldSave.sfs
    error: OldSave.sfs: save version 152 (game 9.9.9.0) isn't supported; this reader reads save version 153 only
    fix: sf-save-reader 0.1.3 reads change records for save version 153 (Starfield 1.16.244) only; `dump` still shows the header and plugin list of older saves. Load the save in the current game and save again to update it

### Fixes

- The fix line for a save version that isn't supported now uses the same name and version as `--version`, read from the program itself. A new test runs the program on a made-up save version 152 and checks it. The supported save version in that line now comes from the reader's own list too.

### Download

Download `sf-save-reader-0.1.3.zip`, unzip it to a folder and run `sf-save-reader.exe --version` in the `sf-save-reader-0.1.3` folder it makes. It needs the .NET 9 runtime (or later). The SHA-256 checksum is in `sf-save-reader-0.1.3.zip.sha256`.

## 0.1.2 (2026-11-20)

### What's new

This update fixes name lookups on Linux and Proton. Linux file systems are case-sensitive, so before this fix a save that spelled a plugin differently from the file in the Data folder showed no names for that plugin. Windows users see no difference.

### Example

`quests --data` names each quest from the plugins in the Data folder (lines marked `...` were left out):

    > sf-save-reader quests "Exitsave0_....sfs" --data "D:\Games\Starfield\Data"
    00003448 Starfield.esm:3448                      running, stage 1510  One Small Step  [MQ101]
    ...
    001C0F26 Starfield.esm:1C0F26                    stopped, completed, stage 200  Board and Lodging  [FFLodge01]
    ...
    597 quest records: 597 decoded exactly, 0 not decoded

### Changes

- Plugins, the Strings folder, `.strings` files and a plugin's BA2 archives are now found whatever their capitalization.
- `--data` finds `Starfield.esm` in any spelling.
- `--lang` must be a language code such as `en` or `de`.
- Tests now run on Windows and Linux for every change (GitHub Actions).

### Download

Download `sf-save-reader-0.1.2.zip`, unzip it to a folder and run `sf-save-reader.exe --version` in the `sf-save-reader-0.1.2` folder it makes. It needs the .NET 9 runtime (or later). The SHA-256 checksum is in `sf-save-reader-0.1.2.zip.sha256`.

## 0.1.1 (2026-11-20)

A small update: `dump` no longer prints empty brackets `[]` after plugins that have no Creation name, the README gained real sample output, and release builds no longer contain the folder they were built in.

## 0.1.0 (2026-11-20)

The first release: a read-only reader for Starfield `.sfs` saves that shows the header and plugin list, lists change records by plugin, decodes every quest's state, compares two saves and unpacks a save's container.
