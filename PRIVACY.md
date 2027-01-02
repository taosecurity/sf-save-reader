# Privacy

sf-save-reader runs on your own computer. It collects no data and sends nothing anywhere.

## What it does not do

- It makes no network connections of its own. It only reads files, but Windows fetches a file over the network when its folder is on a network drive or in OneDrive. That can be a save or a folder you name. It can also be one of two folders you didn't name:
  - `Documents\My Games\Starfield\Data`, when your Documents folder is on a network drive or in OneDrive. It is looked for only in a run with `--data` in which a plugin's master is missing, and what "What it reads" below lists is read there.
  - A Steam library on a network drive that Steam's `libraryfolders.vdf` lists: `--data auto` looks there for Starfield.esm, and if the game is there, that folder is read (read-only) like a local Data folder. Name the folder with `--data <folder>` to avoid the search. The same search runs when the `--data` folder is `Documents\My Games\Starfield\Data` and a master is missing; then only what "What it reads" lists for that case is read in the folder it finds.
- It has no telemetry, analytics, crash reporting or update checks.
- It never changes a save or any game file.
- It starts no other program.

## What it reads

- the save or saves you name (`.sfs`; `compare` takes two or more), which it opens for reading only;
- with `--data` (or `--data auto`), the game's Data folder, to turn names and form IDs into readable names: the
  plugins' headers and records and their string tables (loose `.strings` files, or the plugin's own `.ba2`
  archives). `positions --placed` uses `--data` the same way, to read where the plugins placed each reference, `ships` to read the template of a ship that a plugin placed, and
  `ship` and `ship-files` to read the names. For its statistics, `ship` also reads the records of ship parts,
  weapons, enchantments and magic effects, form lists, constructible objects (they put a part into the ship
  builder's menu), and the game settings, which it looks for in every plugin of the save. The
  automatic search looks at the `STARFIELD_DATA` environment variable, Steam's `libraryfolders.vdf` and
  the Game Pass folders, only to find a folder that holds `Starfield.esm`.
- with `--data`, `Documents\My Games\Starfield\Data`, when that folder exists and a plugin names a master that
  the Data folder doesn't have: only its list of file names and the header of that master are read there.
- with `Documents\My Games\Starfield\Data` as the `--data` folder, when a plugin names a master that isn't there:
  the game's own Data folder, found as `--data auto` finds it (above), passing over the Documents folder itself.
  Only its list of file names and the header of that master are read there.

## What it writes

It prints its results to the console. Nothing else is written unless you ask:

- `--log <file>` writes a troubleshooting log to the file you name (created or replaced). There is no log file unless
  you ask for one. `--verbose` prints the same lines on the console instead. The log refuses a game or mod file name
  (`.sfs`, `.esm`, `.esp`, `.esl`, `.ba2` and the like), a folder, a name with a colon or ending in a dot, a file you
  also gave as input and any file that starts like a save, so it can't overwrite a save or a mod.
- `ship-files <save> <folder>` writes a ship file (`.ship.json`) into the folder you name, for each ship that you own
  and that has a part list in the save, or for the one ship that `--ship` names. It makes the folder if it is missing. It never overwrites a file. See "What a ship file holds" below.
- `extract <save> <out.bin>` writes the save's decompressed data to a new file. It never overwrites a file, and it
  refuses the same names as `--log`. That file
  holds everything in the save, including the player's name, so treat it like the save itself.

The output and the log name the save file, the player's name, the plugins in the save and your quest, location, ship and outpost
data. The output of `items` also shows your credits and everything you carry; the log holds only how many items there are. The log also lists the paths it used, so it can include your Windows user name. They also show the names of your ships, and of other people's ships that have a part list, unless you use `--redact`. Read them before you share them,
also with `--redact`: it hides the folder of `ship-files`, and the `--data` folder in the note below, but no other folder path.
A note of `ship` about plugins of the save that aren't there names the `--data` folder, also in `--json`.
A warning about a master that is missing names the `--data` folder, and the second folder that was searched without
its path. A warning about that second folder itself (a damaged master there, or a folder that can't be listed) holds
its full path, also with `--redact`, and the log then leaves the path out. The path of
`Documents\My Games\Starfield\Data` holds your Windows user name, and the path of the game's own Data folder can too.

## What a ship file holds

A ship file is meant for sharing. It holds the ship's name, the save's game version, the tool's version, the ship's
template, parts, positions, rotations, paint and weapon groups, the named objects inside with their positions,
and the names of the plugins that those come from. With `--data` it also holds the names of the parts and objects. The file is named after the ship.

It doesn't hold the character's name or ID, the save's file name, cargo, crew, money, quests, or form numbers that
only mean something in that save. Three things in it can still say something about you, so read the file before you
share it:

- the ship's name is your own text;
- the plugin names show some of the mods you use;
- the objects inside can include things that you dropped or left in the ship, not only decorations.

## `--redact`

`--redact` replaces the save's file name and the player's name with `(redacted)` in the output, and the save's file
name with `(save)` in error lines and the log. In a `compare` run the save's label stands before it, as in
`Good 2 (save)`. The folder of `ship-files` shows as `(folder)`. Other paths stay, such as the `--data` folder in a warning or the log. Ship names are hidden on the screen and in the log, but not in a ship file or its file name. The location that `dump` and `compare` show is hidden too, because in a save made aboard a ship it is the ship's name. Plugin names, quest states, items and the rest of your ship and outpost data stay. So does the modded mark that `dump` shows. The format has no platform or account ID field that sf-save-reader reads.

## Personal data

sf-save-reader handles none beyond what is in your own save and file paths, as described above. Nothing leaves your
computer unless you copy the output somewhere yourself.

## Downloading it

Downloading sf-save-reader from GitHub is covered by GitHub's own
[privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
sf-save-reader's author receives only the public download counts GitHub shows.

## Questions

Open an issue at https://github.com/taosecurity/sf-save-reader/issues.
