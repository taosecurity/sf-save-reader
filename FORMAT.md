# Starfield save format (.sfs)

This file describes how a Starfield save is laid out, for anyone writing a reader. It covers save version 153 (engine version 27), which Starfield writes from 1.16.236 on, as far as we have seen. The code addresses are from 1.16.244. It describes the container, the header, the plugin list, the change forms, the quest state inside quest records, positions, ships, outposts and the player's inventory, the file name's modded mark, the global data entries and the tables at the end of the save. It holds format descriptions only. No game code, pseudocode or disassembly is in it.

Each fact carries a tag that says where it came from:

- `[code 0x…]`: read in the game's own save or load code (Starfield.exe 1.16.244, in a read-only Ghidra project). The address is the function or table where the fact can be seen.
- `[file]`: checked in real save files.
- `[public doc: …]`: from a public format document or tool. StarfieldSaveTool (Nexus-Mods/StarfieldSaveTool, by insomnious) is credited for the container and the header field names.
- `[class name]`: the name of a class, taken from the type names that the game program itself carries, in the same read-only project.

Status: written on 2026-11-10 (public-parser plan, wave 2 and the step after it). The global data entries, the string table and the procedural instance table were added on 2026-12-13.

All numbers are little-endian unless a line says otherwise. A **string** is a u16 byte count followed by that many UTF-8 bytes, with no terminator `[file]`.

## The container (the .sfs file itself)

The file is a `BCPS` container holding the save data in zlib chunks `[file]`, `[public doc: StarfieldSaveTool]`.

| Offset | Type | Meaning |
|---|---|---|
| 0x00 | 4 bytes | magic `BCPS` |
| 0x04 | u32 | container version, 1 |
| 0x08 | u64 | offset of the chunk-size table (0x48 in every sample) |
| 0x18 | u64 | offset of the first chunk: the end of the chunk-size table, rounded up (0x100 for most saves, 0x2D0 for a 159-chunk save) |
| 0x20 | u64 | total size of the decompressed save data |
| 0x30 | u32 | chunk size before compression: 0x40000 (256 KB) |
| 0x38 | u32 | alignment: 16 |
| 0x44 | 4 bytes | compression tag `ZIP ` (zlib) |

- sf-save-reader refuses a file whose total size at 0x20 is more than 8 times the file's own size (real saves unpack to 1.7 to 3.4 times their size), before it reserves any memory.
- The chunk-size table holds one u32 per chunk: the chunk's compressed size. The number of chunks is the total size divided by the chunk size, rounded up.
- Each chunk is a zlib stream that decompresses to 256 KB (the last one to whatever is left). The next chunk starts at the next 16-byte boundary after the previous one ends.
- **Stored chunks.** A chunk whose size in the table equals its full uncompressed size (256 KB, or what is left for the last one) and which isn't a zlib stream is stored as is: copy it straight into the save data `[file]`. The game does this when zlib can't make the chunk smaller, which happens for data that is already compressed inside the save. Seen in 4 of 1,010 archive saves (all large version-153 saves from one playthrough, 27 or 28 stored chunks each, all inside the last large section). Checks: no zlib chunk in the archive is full size; the stored chunks hold random-looking data (8.00 bits per byte); with them copied, each save rebuilds to exactly the size at 0x20 and the header, plugin list and section table read without warnings. A full-size chunk is tried as zlib only when its first two bytes are a valid zlib header (RFC 1950), and falls back to stored if that fails.
- Joined in order, the chunks give the **save data**. Every other offset in this file is measured from the start of the save data.
- Game Pass saves sit inside another container first; see HarukaMa/starfield-xgp-import.

## The header

`[file]`, `[public doc: StarfieldSaveTool]` for the field names, `[code 0x14182FD70]` (the header writer) for the save number.

| Type | Field |
|---|---|
| 12 bytes | magic `SFS_SAVEGAME` |
| u32 | header size, counted from the byte after this field |
| u32 | engine version: 27 |
| u8 | save version: 153 (0x99) |
| u32 | save number: the manual-save counter, written for every save type `[code 0x14182FD70]` |
| string | player name |
| u32 | player level |
| string | location name |
| string | play time, as the game shows it (for example `0d.5h.6m.0 days.5 hours.6 minutes`) |
| string | race |
| u16 | gender |
| f32 | experience |
| f32 | experience needed for the next level |
| u64 | save time, a Windows FILETIME (UTC) |

The header-size field covers these and possibly more bytes. Skip to (offset of the byte after the header-size field) + header size. The location name changes length, so the fields after it have no fixed offsets.

After the header come `[file]`, `[code 0x141814220]` (the writer starts with the same three fields):

| Type | Field |
|---|---|
| u8 | save version again (153) |
| string | game version that wrote the save (for example `1.16.244.0`) |
| string | game version the character was created in |
| u16 | plugin-info size: the location table starts this many bytes after the 2 padding bytes that follow |
| u16 | padding |

## The plugin list

`[file]` on 13 of 13 PC saves; `[public doc: StarfieldSaveTool]` for the pre-1.16 layout.

1. u8: number of full plugins, then that many plugin entries.
2. u16: number of light plugins, then that many plugin entries.
3. For save versions 108 and above: u32 number of medium plugins, then that many plugin entries `[file]`, `[code 0x141813760]`. StarfieldSaveTool reads this list only from version 122, but every archive save of versions 109, 110, 111 and 119 has it (193 saves; in version 119 it holds `SFBGS006.esm`). Version 107 and earlier don't have it. No version-108 save has been seen: that it starts there is what the game's reader does.
4. For save versions 109 and above (seen in 109-111, 119, 122, 140, 143 and 153; absent in 107 and earlier): a u16, meaning unknown. It is 1 in every sample except one version-122 save (game 1.12.36), where it is 4 `[file]`. StarfieldSaveTool's layout doesn't have it. A reader can tell it's there because the location table starts 2 bytes later than the plugin entries end.

A plugin entry is:

- string: file name (for example `Starfield.esm`);
- for save versions 140 and above: a u8 "has extra" flag. If it's nonzero, the **Creation block** follows: string Creation name, string Creation ID, string flags, and a u8 (achievement-friendly).
- for save versions 120 to 139: no flag byte. The Creation block follows every plugin **except** the official ones. In version 120 the block has no achievement-friendly byte; that byte starts at version 121 `[code 0x141812E80]`. No save of version 120 or 121 has been seen.
- which plugins are official in versions 120 to 139: StarfieldSaveTool names `Starfield.esm`, `Constellation.esm`, `OldMars.esm`, `BlueprintShips-Starfield.esm`, `SFBGS003.esm`, `SFBGS006.esm`, `SFBGS007.esm` and `SFBGS008.esm` `[public doc: StarfieldSaveTool]`, `[file]`. The game (1.16.244) also takes `ShatteredSpace.esm`, `SFBGS050.esm`, `SFBGS004.esm`, `SFBGS00D.esm`, `SFBGS047.esm`, `TestData.esm`, `BlueprintShips`, `BlueprintShips-TestData.esm`, and a name whose part after its first `-` is one of the DLC or update files, such as `BlueprintShips-SFBGS050.esm` `[code 0x140425850]`. Both rules give the same answer on all 10 version-122 saves we have. StarfieldSaveTool's rule was checked on a version-122 save with mods (3 mods, 4 mod plugins): with this rule the list ends exactly where the plugin-info size says, and the location table after it reads cleanly. Without it, the first mod plugin's block is read as the next plugin's name, which gave the old misread of 4,101 plugins. The mod plugins' blocks there hold an empty Creation name and ID and a 6-byte flags string.
- below save version 120: the file name only.

sf-save-reader 0.13.0 still reads the medium list from version 109 and the Creation block from version 122, so it can list the plugins of a save of version 108, 120 or 121 wrongly.

The location table starts at (offset after the padding u16) + plugin-info size `[file]`.

The order of the plugins gives the plugin indexes used by the form IDs inside the save: full plugins by their position in the full list, light plugins by their position in the light list, and medium plugins by their position in the medium list (see "Form ID → plugin").

## Form ID → plugin

A form ID names its plugin through its top bits. These are Starfield's public plugin rules (xEdit, Mutagen), and the game's own form-ID array loader decodes them in the same way `[code 0x14180ADE0]`:

| Top byte | Plugin kind | Plugin index | Form number |
|---|---|---|---|
| `FE` | light | bits 12–23 | bits 0–11 |
| `FD` | medium | bits 16–23 | bits 0–15 |
| `FF` | none: created during play | — | — |
| anything else | full | the top byte | bits 0–23 |

Inside the save, the indexes refer to the save's own plugin list, not to the current load order.

## Where the parts are: the location table

After the plugin list comes a table of 25 u32 values. The game writes 100 zero bytes there first, writes the sections, then goes back and fills the table in `[code 0x141814220]`. The loader reads the same 100 bytes `[code 0x141815620]`. Offsets are measured from the start of the decompressed save stream.

| Slot | Meaning | Source |
|---|---|---|
| `[0]` | Start of the form-ID array | `[code 0x141814220]`, `[code 0x141815620]` |
| `[1]` | Start of a small section written after the form-ID array (8 bytes in every sample save) | `[code 0x141814220]`, `[file]` |
| `[2]` | Start of global data 1 | `[code 0x141814220]` |
| `[3]` | Start of global data 2 | `[code 0x141814220]` |
| `[4]` | Start of the change forms | `[code 0x141814220]`, `[code 0x141815620]` |
| `[5]` | Start of global data 3, which is also where the change forms end | `[code 0x141814220]`, `[file]` |
| `[6]`, `[7]`, `[8]` | Number of entries in global data 1, 2 and 3 | `[code 0x141814220]` |
| `[9]` | Number of change records | `[code 0x141814220]` (counted once per record written), `[file]` |
| `[10]` | Not written by the save code; 0 in every sample | `[code 0x141814220]`, `[file]` |
| `[11]` | Start of the type directory | `[code 0x141814220]`, `[code 0x141815620]` |
| `[12]`–`[24]` | Not written; 0 in every sample | `[code 0x141814220]`, `[file]` |

The sections are written in this order: global data 1, global data 2, change forms, global data 3, the form-ID array, the slot `[1]` section, the type directory, the string table and the procedural instance table, which ends the stream `[code 0x141814220]`. That's why slot `[11]` is always slot `[1]` + 8 in the samples. The last two have no slot in the location table; global data types 0 and 2 hold their positions (see "Global data entries" and "After the type directory").

## Global data entries (location slots `[2]`, `[3]` and `[5]`)

The three global data tables are written by one function, called three times: for entry types 0 to 16 (global data 1), 100 to 124 (global data 2) and 1000 to 1009 (global data 3) `[code 0x1418237F0]`. A type with nothing to save is left out `[code 0x141824A60]`, so a table can hold fewer entries than its range. Slots `[6]`, `[7]` and `[8]` give the entry counts (17, 21 and 9 in our saves).

Each entry starts with a u32 type. What follows depends on the type `[code 0x1418237F0]`:

| Types | After the type |
|---|---|
| 0 and 2 | A u32 file position, filled in when the save is finished: type 0 holds where the string table starts, and type 2 where the procedural instance table starts (see "After the type directory"). There is no length. |
| 1, 3, 101, 102 and 1000 | A VSVAL count, that many u16 string indexes (into the string table), then a u32 length and that many bytes `[code 0x1418236C0]`. |
| 1009 | Nothing: the entry is the type alone `[file]`. |
| every other type | A u32 length and that many bytes. Types 4, 6, 15 and 1001 write their data straight to the file, with the same layout `[code 0x141825820]`. |

So a reader that takes every entry as "type, length, data" gets lost at type 0, which has no length, at the string-index lists, and at type 1009.

What some types hold:

| Type | Holds | Source |
|---|---|---|
| 1 | misc stats | `[class name]` |
| 4 | the galaxy's component data: ship templates and the ships changed in the ship builder (see "Ships changed in the ship builder") | `[class name]`, `[code 0x1418222F0]` |
| 5 | the instanced forms database, a store of forms made as instances | `[code 0x14132BF40]`, `[class name]` |
| 6 | the galaxy storage (stars and planets): a row of component lists, one of which links ships to their cells (see "From a ship to its interior") | `[code 0x141822570]`, `[class name]` |
| 7 | the planet manager's data | `[code 0x1418B1EB0]` |
| 8 | the global variables | `[class name]` |
| 15 | the input enable layers | `[code 0x1418237F0]` |
| 100 and 1000 | the process lists | `[code 0x1418237F0]` |
| 113 | the menu topic manager | `[code 0x1418237F0]` |
| 1001 | the script (Papyrus) virtual machine | `[code 0x1418237F0]` |

The loader reads the same entries `[code 0x141824020]` and follows the positions in types 0 and 2 to the string table `[code 0x14140A200]` and the procedural instance table `[code 0x14180C360]`.

`[file]`: in three of our saves (12 MB, 38 MB and 116 MB unpacked), walking each table with these rules reads exactly the slot's entry count and ends exactly where the next section starts. The two biggest entries are type 5 (0.7 MB, 8.0 MB and 4.5 MB) and type 1001 (1.6 MB, 5.4 MB and 10.0 MB). Every other entry stays under 1 MB.

### The script (Papyrus) data

The data of the type 1001 entry holds the parts below, in this order. Every name is a u32 index into the entry's own string table, not into the save's.

| Part | Layout |
|---|---|
| version | u16, 10 in every save we've read |
| string table | u32 count, then for each string a u16 length and that many bytes |
| type table | u32 script type count, u32 struct type count. For each script type: name, parent name, u32 variable count and that many (name, type name) pairs, u32 guard count and that many names. For each struct type: name, u32 member count and that many (name, type name) pairs |
| object table | u32 count, then for each script object: u64 object ID, script type name, the form it is attached to (u16 kind, u16, a 3-byte refid) and a u8. An object whose kind is 3 has one more byte |
| detached objects | u32 count, then for each object that isn't attached to a form: u64 object ID, script type name |
| struct table | u32 count, then for each struct: u64 struct ID, struct type name |
| array table | u32 count, then for each array: u64 array ID, u8 element type (1 to 7, as in the variable types below), the type name (element types 1 and 7 only), u32 length |
| stack table | u32 (the next stack ID), u32 count, then for each running script: u32 stack ID and a u8 |
| object data | u32 count, then for each object that has data: u64 object ID, u8 flags, the state name (only when flag 0x20 is clear), a u32 (only with flag 0x40), a u32 (only with flag 0x04), u32 variable count and that many variables, and with flag 0x80 the guards: u32 count, then for each one a u32 and two lists, each a u32 count and that many u32 |
| struct data | for each struct of the struct table: u64 struct ID, a u8, u32 member count and that many variables |
| array data | for each array of the array table: u64 array ID and its elements as variables; the array table has the length |

The struct data and the array data have no count of their own.

**A variable** is a u8 type and its value:

| Type | Value |
|---|---|
| 0 | nothing (an empty variable) |
| 1 | an object: script type name, u64 object ID |
| 2 | a string: a u32 index into the entry's string table |
| 3, 4 | an int, a float: 4 bytes |
| 5 | a bool: 1 byte |
| 6 | a Var: the variable it holds follows, with its own type byte |
| 7 | a struct: struct type name, u64 struct ID |
| 11 to 17 | an array of the type 10 lower: the type name (11 and 17 only), then the u64 array ID |

What follows the array data (the running scripts themselves, queues and event registrations) isn't described here.

`[file]`: checked on seven of our own save-version-153 saves from five characters, with 1.0 MB to 10.0 MB of script data. Every part reads to its end, each script object's type is a string of the table, and every object, struct and array ID in the three data parts is in its table. What is left after the array data is 0.5% to 1.7% of the entry. In the biggest one, half of the entry belongs to one script, `ArmillaryScript`: 3,485 objects with their structs and arrays.

## VSVAL: variable-size count

Counts in the change forms and the type directory are stored as a VSVAL.

- Writing `[code 0x14140C7A0]`: a value below 0x40 takes 1 byte, below 0x4000 takes 2 bytes, and up to 0x3FFFFFFF takes 4 bytes. The stored number is `value << 2`, with the size tag in the low 2 bits: 0 = 1 byte, 1 = 2 bytes, 2 = 4 bytes. The writer never produces tag 3; a larger value is not written at all.
- Reading `[code 0x141809400]` (the main save stream) and `[code 0x141865370]` (a record's own buffer): read the first byte; the low 2 bits give the size; read that many bytes as a little-endian number; the value is that number `>> 2`.
- **Tag 3:** the two readers disagree about it (one treats it as a tag byte followed by a plain u32, the other doesn't read further), and the writer never writes it. A reader should treat tag 3 as an error.
- `[file]`: tag 3 doesn't occur in any of the 13 sample saves.
- `[public doc: UESP, Skyrim and Fallout 4 save file format]` describes the same encoding for the older games.

## Refids: 3-byte form references

Change records name forms with a 3-byte refid.

- **Byte order:** big-endian. The value is `byte0 << 16 | byte1 << 8 | byte2` `[code 0x1418599A0]`. The writer stores the high byte first in the same way `[code 0x141814220]`.
- **Kind** = the top 2 bits of the 24-bit value (`value >> 22`). The other 22 bits are the payload.

| Kind | Meaning | How to get the form ID |
|---|---|---|
| 0 | Index into the form-ID array | Look up the payload in the form-ID array (next section). 0 means no form. |
| 1 | A form from the first plugin (form ID top byte `00`) | `payload` (top byte `00`) |
| 2 | A form created during play (top byte `FF`) | `0xFF000000 | payload` |
| 3 | Never written | Treat as an error |

Sources:

- The loader decodes kinds exactly as in the table `[code 0x1418599A0]`. Kind 3 isn't a separate case there: the loader would treat it like kind 1. The writer never produces it.
- The writer picks the kind from the form ID `[code 0x141814220]`: top byte `00` gives kind 1, top byte `FF` gives kind 2, and anything else (other full, light `FE` and medium `FD` plugins, and form ID 0) goes through the form-ID array as kind 0 `[code 0x14180AAB0]`.
- After decoding, the game passes kinds 1 and 2 through a remapping table that fixes up IDs when the load order or created IDs have changed `[code 0x14180B410]`. A save reader should report the stored value: it's what the save says, before any fix-up for the current game.
- `[file]`: in the 13 sample saves, about 46,000 references per save are kind 0, 392,000 kind 1 and 104,000 kind 2. Kind 3 never occurs.
- `[public doc: UESP, Skyrim and Fallout 4 save file format]` describes the same 2-bit scheme. Starfield's own meaning of kind 1 (first-plugin forms only) comes from the code above.

## The form-ID array (location slot `[0]`)

- **Layout:** u32 count, then that many u32 form IDs `[code 0x14180ADE0]` (loader), `[code 0x14180AC10]` (writer).
- **Index base:** a kind-0 refid whose payload is `i` names entry `i - 1` of the array (the first entry is index 1). Index 0 is kept for "no form". The loader puts form ID 0 at index 0 before it reads the array, then numbers the array's entries 1, 2, 3 and so on in file order `[code 0x141815620]`, `[code 0x14180ADE0]`. The writer gives out indexes starting at 1, and when saving it writes the count minus the reserved slot and then the entries for indexes 1 onward `[code 0x14180AAB0]`, `[code 0x14180AC10]`.
- **Form IDs in the array** use the save's own plugin numbering. The loader turns each one into the current load order: top byte `FE` = light plugin with its index in bits 12–23, top byte `FD` = medium plugin with its index in bits 16–23, anything else = a full plugin by its top byte `[code 0x14180ADE0]`. This matches the public plugin rules (xEdit, Mutagen). An entry whose plugin isn't loaded still takes up its index.
- `[file]`: in every sample save, every kind-0 refid with a nonzero payload is between 1 and the array's count. In Save44 the array holds 62,440 IDs (4 + 62,440 × 4 = 249,764 bytes, the section's size).

## The type directory (location slot `[11]`)

The type directory gives each change record its save form type. The change records themselves don't carry it.

- **Layout:** a VSVAL group count, then for each group: a u8 save form type and a VSVAL run length `[code 0x141815620]` (loader), `[code 0x141814220]` (writer).
- **Meaning:** the groups are in record order. The first run's records are the first `run` change records, and so on. The writer sorts the records first and starts a new group whenever the type changes `[code 0x141814220]`.
- The loader reads the directory only for save versions above 0x46 (70). For older saves it gets the types by reading every record header first `[code 0x141815620]`. Save version 153 has a directory.
- `[file]`: in all 13 sample saves the runs add up exactly to slot `[9]` (57,397 to 57,404 records, 29 groups in Save44).

## After the type directory: the string table and the procedural instance table

After the type directory, the writer adds two more parts and then ends the stream `[code 0x141814220]`. Neither has a location slot. Before writing each one, the writer goes back to the 4-byte position that global data type 0 or type 2 left open, stores the part's start there, and returns to the end.

**The string table** comes first `[code 0x14140A090]` (writer), `[code 0x14140A200]` (loader). It starts right where the type directory ends `[file]`.

- **Layout:** a u16 count, then for each string a u16 length and that many bytes.
- The string indexes in change records and in global data types 1, 3, 101, 102 and 1000 point into it.
- `[file]`: 1,682 to 3,861 strings (36 KB to 102 KB) in our saves.

**The procedural instance table** follows the string table and runs to the last byte of the save data `[code 0x14180BBC0]` (writer), `[code 0x14180C360]` (loader).

- **Layout:**
  1. Two u32 that the writer copies from the game's created-FormID fields `[code 0x14180BBC0]`. The first is 0xFF000800 in every save we've read, the start of the range of FormIDs the game gives forms created during play. The second is the top of the "baseline" range the game records for created FormIDs at a full reset (a fresh game or a fresh-start load), not the live counter `[code 0x141893DF0]`.
  2. A u32 count of references.
  3. If the count isn't 0, four blocks, each a u32 byte length and then that many bytes. Blocks 1, 2 and 3 each hold a u32 count and then one u32 per reference: together they are a 12-byte key for each reference `[file]`. Block 4 holds the references' FormIDs as runs: a u32 run count, then for each run a u32 first FormID and a u32 length `[file]`.
- **The key** is the reference's procedural instance data (extra data type 0xEF) `[code 0x140B21590]`, `[public doc: CommonLibSF, ExtraDataTypes.h]`. For a form that isn't loaded, the writer reuses the key it already holds for that FormID `[code 0x14180C1B0]`. The loader rebuilds the map from FormIDs to keys and back `[code 0x14180C360]`.
- **Kinds of key.** The first word of the key (block 1) says what kind of key it is:

  | First word | Kind |
  |---|---|
  | 0 | made from the key or form of the object's parent, such as the pieces of something the game spawned |
  | top four bits 0xA | made new for one object, such as a ship |
  | `pcgk` | an object placed on a planet's surface |
  | `pece` | a planet's outdoor cell |
  | `ppws`, `pwsc` | the world made for one planet |
  | `cspk` | the contents of a pack-in |
  | another number | not known. In our saves the top byte is always 00, so it looks like a FormID |

  The tags are four lower-case letters, stored in reading order. What each kind stands for is our reading of how the game makes the keys, not something the save says. `[file]`: in seven of our own saves from five characters, every key is one of these kinds. Kind 0 is the most common in each (61% to 99% of the references).
- **What it is for** isn't proven. The likely reading: it keeps objects that the game placed by procedure on the same FormID when their place is generated again, since the key comes from how the object was generated and the map works both ways.
- **The created-FormID range** is 0xFF000800 to 0xFF3FFFFF, 4,192,256 IDs, set after the plugins load `[code 0x1405994A0]`. It is shared by everything the game creates during play, so the highest FormID in the runs shows how much of that range the procedurally placed objects reach.
- `[file]`: in three of our saves, the runs cover exactly the reference count (128,738, 954,540 and 1,343,749 references), and the table ends at the last byte of the save data. Its highest FormIDs are 0xFF03A8B2, 0xFF12EE29 and 0xFF182AA2: about 6%, 30% and 38% of the created-FormID range. In the save with 1,343,749 references the table takes 16.2 MB, 43% of the unpacked save, while the save has only 48,018 change records.

## Save form types (fact 13)

The u8 in the type directory is a save form type, not the engine's form-type number. The loader turns it into an engine form type through a fixed table of 59 entries `[code table 0x144A53290]`. Values 0x3B and above map to "none". The writer uses the reverse table, which the game fills at startup. The names come from CommonLibSF's `FormType` enum, which uses the same engine numbers.

| Save type | Record | Save type | Record | Save type | Record |
|---|---|---|---|---|---|
| 0 | REFR | 20 | MSTT | 40 | PCON |
| 1 | ACHR | 21 | FURN | 41 | FLST |
| 2 | PMIS | 22 | WEAP | 42 | LVLN |
| 3 | PGRE | 23 | AMMO | 43 | LVLI |
| 4 | PBEA | 24 | KEYM | 44 | LVSP |
| 5 | PFLA | 25 | ALCH | 45 | PARW |
| 6 | CELL | 26 | IDLM | 46 | ENCH |
| 7 | INFO | 27 | NOTE | 47 | TERM |
| 8 | QUST | 28 | CLAS | 48 | INNR |
| 9 | NPC_ | 29 | FACT | 49 | AFFE |
| 10 | ACTI | 30 | PACK | 50 | LVLP |
| 11 | TACT | 31 | NAVM | 51 | LVSC |
| 12 | ARMO | 32 | WOOP | 52 | LVLB |
| 13 | BOOK | 33 | MGEF | 53 | PPLA |
| 14 | CONT | 34 | SMQN | 54 | PEMI |
| 15 | DOOR | 35 | SCEN | 55 | PCMT |
| 16 | INGR | 36 | LCTN | 56 | PCCN |
| 17 | LIGH | 37 | RELA | 57 | PCBN |
| 18 | MISC | 38 | PHZD | 58 | engine form type 216 (not named in CommonLibSF) |
| 19 | STAT | 39 | PBAR | | |

- So save form type 0 = placed objects (REFR) and 1 = actors (ACHR). Records of these types with refid kind 2 are objects and actors created during play.
- `[file]`: on 2026-10-26 the forms of type 8 records were looked up in the plugins and were all `QUST`, and types 7, 34 and 35 were `INFO`, `SMQN` and `SCEN`. All four match this table.

## The change records (location slots `[4]` to `[5]`)

There are slot `[9]` records, one after another, from slot `[4]` to exactly slot `[5]`. Each one is:

1. **Flags**, u8. Each bit says whether an optional field is present `[code 0x14185E180]` (loader), `[code 0x14185DFF0]` (writer).
2. If flag bit 0 (0x01): a **u8 record version**. If absent, the record's version is the save version. The writer adds this byte only when they differ.
3. The record's own **refid**, 3 bytes (see Refids).
4. If flag bit 1 (0x02): **u32 change flags**. **If absent, the change flags are 0x80008000**, not 0: the writer leaves the field out exactly when the value is 0x80008000, and the loader fills that value in.
5. If flag bit 3 (0x08): **VSVAL reference count**. If absent, 0.
6. If flag bit 4 (0x10): **VSVAL string count**. If absent, 0.
7. If flag bit 5 (0x20): **VSVAL data size**. If absent, 0.
8. The **references**: reference-count refids, 3 bytes each `[code 0x141863E00]`.
9. The **string indexes**: string-count u16 values `[code 0x141863E00]`. They point into the save's string table, whose position global data type 0 holds (see "After the type directory").
10. The **data**: data-size bytes. For save version 153 the data is stored as is. The loader has a decompression path, but the version-153 header has no field for an uncompressed size `[code 0x141864B20]`.

Other flag bits:

- Bit 2 (0x04) is neither written nor read by the game `[code 0x14185DFF0]`, `[code 0x14185E180]`. It adds no field.
- Bits 6 and 7 aren't used. A reader should refuse a record with them set: that most likely means the reader is lost.

The loader chooses the header reader by save version. 0x141863E00 (which uses 0x14185E180) is the one for save versions 0x4A (74) and above, so it covers 153. Older saves use other readers `[code 0x141815620]`.

When the game loads a record's data, the record's references come from the reference list in order (each "read a form" step in the record's loader takes the next one), not from the data bytes `[code 0x1418650D0]`. This is the rule the quest-state decoding relies on.

`[file]`: walking all 13 sample saves with exactly these rules reads slot `[9]` records and ends exactly at slot `[5]` in every save (checked on 2026-11-10 with a small walker script that was written from this file and not from any other parser). In those saves:

- flag bits 0, 2, 6 and 7 never occur;
- about 5,350 records per save have no change-flags field (so their flags are 0x80008000). They're all save types 0, 1 and 38 (REFR, ACHR, PHZD). Every quest record (type 8) has the field.

## Quest state (the data of save type 8 records)

Quest records (save form type 8, `QUST`) hold the quest's state. The layout comes from the game's quest save and load functions: `[code 0x140D0F2E0]` (save), `[code 0x140D0FF00]` (load) and the base form's save `[code 0x1405DF980]`. They were read on 2026-10-26, and the block order and the sizes of the simple blocks were checked again in the loader on 2026-11-10. The meanings of the quest flags and objective states come from the game's Papyrus functions (IsRunning, IsCompleted, IsObjectiveDisplayed and so on, registered at `[code 0x1420CCAF0]`), which test the same fields that the save writes.

**References aren't in the data bytes.** Every place below that names a form takes the next refid from the record's reference list, in order (see "The change records"). The first reference is always the quest itself.

The data has one block for each change-flag bit that is set, in this order:

| Change-flag bit | Block |
|---|---|
| 0 (0x1) | base form data: u32 form flags, then a u16 |
| 1 (0x2) | u32 quest flags: 0x1 = enabled, 0x2 = completed, 0x80 = start or stop pending, 0x800 = active (the tracked quest). Other bits aren't identified. |
| 2 (0x4) | a u32 (meaning not identified) |
| 31 (0x80000000) | **stages**: VSVAL count, then for each one a u16 stage index and a u8 "done" flag (nonzero = done). The game sets the quest's current stage to the highest stage marked done `[code 0x140D0FF00]`. |
| 29 (0x20000000) | **objectives**: VSVAL count, then for each one three u32: objective index, state, value. States: 1 = shown, 2 = completed, 3 = completed and shown, 4 = failed, 5 = failed and shown. |
| 28 (0x10000000) | **aliases**: u8 "has instance" flag; u16 count, then that many references; u32 count, then for each alias a u32 alias ID, a u8 "created" flag, one reference, and 4 more references if the flag is set (see "Created aliases" below); u32 count, then for each a u32 ID and a reference; then a u8, and if it's nonzero the story event that started the quest: u32 type, u32 field, u32 value count, then for each value a u32 kind followed by a reference (kinds 0, 1, 2, 4 and 5) or a u32 (kind 3). |
| 27 (0x8000000) | u32, then VSVAL count, then for each entry: a u32; a VSVAL count of (u32, reference, reference, u32); a VSVAL count of (reference, u32); a u16; a u8 |
| 26 (0x4000000) | a u8 |
| 25 (0x2000000) | a u8, then two u32 |
| 24 (0x1000000) | a VSVAL |

Status rules from the Papyrus functions: enabled + pending = starting; enabled = running; pending only = stopping; neither = stopped. "Running" and "starting" also depend on fields that aren't saved, so a quest shown as running may still be starting.

`[file]`: on all 13 PC saves, 798 of 798 quest records decode with the data bytes and the reference list both used up exactly. In those saves every quest record has the change-flags field. `[in game]`: confirmed on 2026-11-10 by a controlled pair of saves (one faction questline finished in game; all 14 of its quests read as done at stage 10000, matching the game's script log).

**Created aliases** (corrected 2026-12-10). This file first said 3 more references for an alias whose "created" flag is set. None of our own saves has such an alias, so that count was never checked on a save. The first one seen was in an outside PC save (game 1.16.244, about 230 mods): one quest record with change flags 0x9C000002, 2,800 references and 15,012 data bytes, where the alias list holds a single created alias. `[file]`: with 3 more references the blocks use every data byte but only 2,799 of the 2,800 references, and the quest's story event (a change-location event, value kinds 0, 2, 2, 3) reads as (created reference, created reference, none). With 4 more references every byte and every reference is used, and the event reads as (actor, none, location), the same shape as all 991 other change-location events in that save and in 11 of our own save-version-153 saves. Across those 12 saves (7,264 quest records), this is the only record with a created alias. What the 4 references mean isn't identified.

### The player's ships

**A save has two lists of the player's ships, and they can differ** (corrected 2026-12-29: this file first knew only the quest's list, and called every ship in it owned).

- **The game's own list** is the 28th component list of global data entry 6, in the row whose owner is the player, 00000014 (see "The lists after the ship cells"). It says which ships the player has: the View Ships menu shows it `[code 0x1413E4430]`, `[code 0x1413EC0D0]`, and so does the menu of a ship services technician `[code 0x1413E4640]`. It also names the home ship.
- **The ship quest's list** is in the aliases of `SQ_PlayerShip` (below). The game's scripts keep it.

Buying and selling a ship change both lists. The script functions `Game.AddPlayerOwnedShip` and `Game.RemovePlayerOwnedShip` change only the game's `[code 0x14130BF70]`, `[code 0x14130C360]`.

| The ship is | What it means |
|---|---|
| in both lists | The player owns it. |
| only in the quest's | The player doesn't have it any more, and the quest wasn't told. |
| only in the game's | The player has it, and the quest wasn't told. |

`[file]`: in 24 of our own save-version-153 saves the lists are the same in 19. In 3 of the other 5 the quest still lists 0017E6EC, the prototype ship that the quest "The Best There Is" takes back. In 4 the game's list has one ship more. In all 24 both name the same home ship. The change record of a ship agrees with the game's list: in 16 of these saves it has the reference pair (none), 00000014 for exactly the ships in that list (45 of 45 ships).

**The quest `SQ_PlayerShip`** (Starfield.esm, form 000174A2) keeps its list in its aliases. Added 2026-12-21 from our own saves and the game's own plugins only.

In the alias list, an alias that holds several forms has one entry for each form, with the same alias ID in each. Three aliases name ships:

| Alias ID | Name in the plugin | Holds |
|---|---|---|
| 16 | `HomeShip` | the home ship |
| 18 | `PlayerShips` | the quest's list of the player's ships, one entry each |
| 19 | `PreviousHomeShip` | the home ship before that one |

Each entry is the ship's reference: one that a plugin placed (the Frontier is Starfield.esm 0003F7E8), or one created during play. The template a created ship was made from is its base object (see "The base object of a created reference"); for a placed ship it is in the plugin. Ship templates are GBFM records. A ship changed in the ship builder has a part list of its own in global data entry 4 (see "Ships changed in the ship builder"). This file first said that no field we know marks such a ship (corrected 2026-12-24).

`[file]`: in five of our own save-version-153 saves from four characters the quest's record decodes exactly and alias 18 holds 11, 5, 4, 3 and 1 ships. The home ship is among them in all five. In one save the previous home ship isn't, and its record names no template.

## Reference positions (save types 0 and 1)

The records of placed objects (save type 0, REFR) and actors (save type 1, ACHR) can hold where the save puts them. Added 2026-12-10 from our own saves and the game's own plugins. Corrected 2026-12-24 from the game's save and load code: this section first gave change flag 0x02000000 as the only sign of a position, and more records have one.

**Which records.** The start of a record depends on its form ID and its change flags, tested in this order `[code 0x141832F00]`, `[code 0x141835610]`:

| Condition | References first | Data first |
|---|---|---|
| created during play, and 0x8000 clear | the cell, **the base object** | position block |
| 0x02000000 or 0x8 set | the cell, another form | position block, then two i16 |
| 0x2 or 0x4 set | the cell | position block |
| 0x8000 set | the cell | nothing |
| none of these | none | nothing |

The next reference is the record's own form. In a few records the first reference is a worldspace, not a cell. The "another form" of the second row is usually the same as the first reference, and otherwise most often another cell or a worldspace.

**The position block** `[code 0x141835C20]`:

| Bytes | Field |
|---|---|
| 1 | flags: bit 0 = an x angle follows, bit 1 = a y angle, bit 2 = a z angle. Bits 3 and 4 = the last byte of the block is left out. Bits 5 to 7 were never seen. |
| 12 | x, y, z: little-endian floats, in the same units as a plugin's placed position |
| 4 each | the angles the flags name, in the order x, y, z: little-endian floats, in radians. An angle the save leaves out is 0. |
| 1 | only when bits 3 and 4 are both clear; not identified |

**After the block** (and the two i16, where the table has them), in this order:

- with change flag 0x4, the physics state: a version byte; when that is above 3, a u16 count of references and a u16 count of strings (the record's next ones; both counts are 0 in the saves we checked); then a VSVAL size and that many bytes `[code 0x140B75360, 0x141867200]`;
- with 0x1, 6 bytes of form data: u32 form flags, then a u16 `[code 0x1405DF980]`;
- with 0x10, the **scale**: a float, 1 = normal `[code 0x140B29700]`. Without 0x10 the save holds no scale for the reference.

More data can follow, which isn't identified.

`[file]`: in 15 of our own save-version-153 saves from 14 characters, all 2,247,128 records of save types 0 and 1 have their own form exactly where the table puts it, and every scale read for an object is a sensible number. In 11 saves the wider rule finds 453,136 positions where change flag 0x02000000 alone finds 183,602, and those 183,602 are read the same. In a different, earlier set of 11 saves, all 350,989 records with 0x02000000 have a flags byte between 0x00 and 0x17, and every stored angle is between -π and 2π. Checked against the plugins:

- References the save keeps at their placed spot: in two of those saves, 352 references from the Shattered Space plugin have the saved x, y and z within 0.01 of the plugin's DATA position. Every angle the save stores matches the plugin's angle about the same axis (x: 19 of 19, y: 14 of 14, z: 269 of 269), and each angle the save leaves out is 0 in the plugin.
- First references: the 25 different first references of those records that belong to the Shattered Space plugin are 24 CELL records and 1 WRLD.

## The base object of a created reference (save types 0, 1 and 38)

A reference that a plugin placed has its base object (what it is a copy of) in the plugin. References created during play (refid kind 2) aren't in any plugin, and only some of their records name the base. Added 2026-12-21 from our own saves and the game's own plugins only; no engine code was read for it.

**The rule.** In the record of a created object, actor or hazard (save types 0, 1 and 38), look at change flag 0x8000:

- **Clear:** the second reference is the base object. The first is the cell or worldspace the reference is in, and the third is the record's own form.
- **Set** (also when the change flags are absent, since they are then 0x80008000): the record doesn't name its base. The second reference is then the same as the first, the record's own form, or another cell or worldspace, or the list is laid out in another way.

Don't use the rule on a reference a plugin placed. When its second reference differs from the first, it is most often another cell or a worldspace, never the base object.

`[file]`: tested on five of our own save-version-153 saves from four characters (levels 6 to 165):

- **139,989 created records have the flag clear.** All of them have their own form third and a plugin's form second.
- Looked up in the plugins, every one of those 139,989 second references is something the game can place, and none is a cell or a worldspace: all 28,982 actors name an NPC_ record, all 1,536 hazards a HAZD record, and the 109,471 objects name furniture, statics, items, leveled lists, pack-ins, ship templates (GBFM) and the like.
- **737,831 created records of these types have the flag set**, so the rule gives no base for them: 71% to 95% of them, depending on the save.
- References a plugin placed, with their own form third: the second reference is never the base object the plugin gives them (0 of 23,326). When it differs from the first, it is a worldspace or a cell in most records.

## Ships changed in the ship builder (global data type 4)

Added 2026-12-24, with the two sections after it, from the game's save and load code and our own saves.

**How to get to a ship.** Global data entry 4 holds each changed ship's name, template, parts and colors. Entry 6 says which ships the player owns (see "The player's ships"), and it links each ship to its interior cell, and the change records whose first reference is that cell are the objects inside.

### IDs in entries 4 and 6

Both entries are a row of lists of the game's component database `[code 0x1418237F0]`, `[code 0x141822570]`. In them a form is a **u32 that holds a refid value**: the same 24-bit value as a 3-byte refid (see "Refids"), but little-endian and with a top byte of 0 `[code 0x14186BD40]`, `[code 0x14186BC80]`, `[code 0x1418599A0]`. 0 means no form. Below, **ID** means this field.

A list is a u32 row count, then the rows. A row starts with the ID of the thing it belongs to and a u16, which is 0 in every row of entry 4 `[file]`.

### List 1: ship templates

Entry 4 holds two lists, one after the other, and nothing else `[code 0x141824020]`, `[code 0x1418222F0]`, `[code 0x14182DFC0]`. The first is SpaceshipTemplate `[class name]`, `[code 0x142166930]` (writer), `[code 0x142166C50]` (loader). A u32 count, then for each ship:

| Type | Field |
|---|---|
| ID | the ship's reference |
| u16 | 0 |
| ID | a ship template (a GBFM form). For a ship that is also in list 2, it is the created base form that list 2 names (8 of 8) `[file]`. |
| u64 | pair count |
| 2 × ID each | pairs of forms, meaning not identified |

It holds ships of every kind, not only the player's (3,317 rows in one save). A reader needs it only to find where list 2 starts.

### List 2: the changed ships

CustomShipComponent `[class name]`, `[code 0x1412FA330]`, `[code 0x1412F7300]` (writer), `[code 0x1412FA590]`, `[code 0x1412F6D70]` (loader). A u32 count, then for each ship:

| Type | Field |
|---|---|
| ID | the ship's reference |
| u16 | 0 |
| ID | the template the ship was made from (a GBFM form) |
| ID | the ship's own base form, created during play. It has no change record: the loader makes it again from the template under this form ID `[code 0x1412F9490]`. |
| u32 | 3, the number of weapon groups |
| 3 × u32 | the weapon groups: the number of a part, or 0xFFFFFFFF for an empty group (BGSSpaceshipWeaponBinding `[class name]`) |
| u32 | part count |
| 72 bytes each | the parts (next table) |
| u32 + bytes | the ship's name: a u32 byte count, then UTF-8 text with no terminator `[code 0x140654F90]` |
| i32 | an index into a keyword list of the game, or -1 for none `[code 0x1412F69C0]`. Always -1 in our saves. |

The values are taken from the ship as it is when the game is saved `[code 0x1412F69C0]`, `[code 0x1412F6B80]`. The loader drops a ship that has no parts `[code 0x1412F8830]`.

**A part (72 bytes)** `[code 0x1412F7300]`, `[code 0x1412F9C60]`, `[code 0x1412F9CE0]`:

| Type | Field |
|---|---|
| ID | the part's base form |
| 3 × f32 | position x, y, z |
| 3 × f32 | rotation about x, y, z, in radians |
| u32 | color mask |
| u32 | 3, the number of colors |
| 9 × f32 | three colors: red, green and blue of the first, then of the second, then of the third |

**The part number isn't stored.** The loader numbers the parts 0, 1, 2 and so on in the order of the list `[code 0x1412F7080]`, `[code 0x14045DCA0]`, and the weapon groups use those numbers. A part whose form is gone (its plugin was removed) is skipped without using a number `[code 0x1412F7080]`, so in the game the numbers after it move down by one.

**Colors.** Each value is a float from 0 to 1. The mask says which of the three colors the part has of its own: bit 0 the first, bit 1 the second, bit 2 the third. For a clear bit the game looks for that color in the part's named color row instead `[code 0x14093E430]`, `[code 0x142145E20]`. So 0 means default paint, and 7 means that all three are set. All eight values from 0 to 7 occur `[file]`. A ship part row in a plugin's GBFM record (BODV, 40 bytes) holds the same 9 floats and then the same mask `[code 0x14045B9F0]`, `[file]`. A plugin's part can also have extra, named color rows, which the save doesn't hold.

`[file]`: in 534 of our own save-version-153 saves from 14 characters, the two lists use every byte of the entry. They hold 754 ships with 40,451 parts (many saves are of the same character, so the same ship is counted again).

- Every color whose mask bit is clear is stored as 0, 0, 0. In 15 of those saves, from all 14 characters, no color whose bit is set is black (1,426 set, 1,745 clear).
- Every weapon group is empty or the number of a part in the list.
- One ship was compared with an export of the same ship made in the game 13 months earlier: 48 of 49 parts have the same form, number, position, rotation, mask and colors in the same order, with one constant height difference of 0.438. The last part was swapped since. The weapon groups are the same. That ship has no third color, so the comparison says nothing about it.

### Which ships are in the list

| The ship is | What it means |
|---|---|
| owned and in list 2 | The save holds its name, parts and colors. |
| owned and not in list 2 | The save holds no part list for it. It has the parts of its template, which are in the plugin (see "Ships in a plugin"). |
| in list 2 and not owned | A ship with a part list of its own that the player doesn't own when the game is saved. Why it is there isn't known. |

So list 2 can't stand in for the list of owned ships. Whether the ship builder is the only thing that puts a ship in list 2 isn't proven.

`[file]`: in the 534 saves, 526 of the ships in alias 18 of `SQ_PlayerShip` are in list 2, 1,898 aren't, and 228 ships in list 2 aren't in alias 18. (Counted before we knew the game's own list.) Ships created during play and ships a plugin placed can both be in it. Wherever the record of a ship in list 2 names a base object, it is the template that list 2 names (638 of 638).

## Ships in a plugin

Added 2027-01-02. This is a plugin's record, not a part of a save: the parts of a ship that list 2 doesn't have. The numbers are from Starfield.esm of game version 1.16.244, which has 1,522 such records `[file]`.

**From the save to the record.** A ship created during play usually names its GBFM form as its base object. For a ship that a plugin placed, go from the placed reference (REFR) to its base.

A GBFM record holds components, each between a BFCB (its name) and a BFCE. Three of them hold the parts, weapon groups and paint:

| Component | Subrecord | Field |
|---|---|---|
| Blueprint_Component | BUO4 | the parts, 36 bytes each: u32 form, 4 bytes not known (not always 0), 3 x f32 position, 3 x f32 rotation in radians, u32 part number |
| | BODC | starts the paints of the next part; there is one for each part, in the same order |
| | BODS | the name of a paint scheme, such as DEFAULT |
| | BODV | that scheme's 9 x f32 colors and u32 mask, as in list 2 |
| BGSSpaceshipWeaponBindings_Component | SHWB | 3 x u32: the part number of each weapon group, or 0xFFFFFFFF for none |
| BGSExternalComponentDataSource_Component | EXCN, EXCI | pairs: the name of a component, and the form that it comes from instead |
| | EXBS | the name of the ship's paint scheme; it can be empty |

- **Part numbers can have gaps**, other than in list 2. To compare the weapon groups with a save's, turn each number into the part's place in the list.
- **The parts can be another record's.** In 1,097 of the records, Blueprint_Component comes from another form, and the weapon groups from the same one. The ship's own list is then an old copy, in most records with other parts. The chain can have up to 4 records. For 316 ships it ends in a list (LVLB) from which the game picks a ship at random. The name (FULL in TESFullName_Component) can come from another record in the same way.
- **Paint.** One ship whose EXBS names a scheme and one where it is empty were compared with the game's own part list in a save. The first wore the scheme that it names, the second DEFAULT. 78 ships have paints and no scheme that can be told like this.
- **Overrides.** The game's own BlueprintShips-Starfield.esm overrides 356 of these records, with the same parts, weapon groups and worn paint.

`[file]`: for these two ships and one more from a plugin, every part that is in both lists has the same place and rotation, apart from one shift of the whole ship of up to 0.6.

## From a ship to its interior (global data type 6)

Entry 6 is a row of component lists too `[code 0x141822570]`. The 21st, SpaceshipLinkedCell `[class name]`, links a ship to its cells `[code 0x1409271A0]` (list), `[code 0x140921300]` (row). The lists carry no length, so a reader has to walk the 20 before it. Each is a u32 count, then rows of ID, u16 and the body below. In this table a string is a **u32** byte count, then the bytes.

| List | Body of a row | Source |
|---|---|---|
| 1 | string | `[code 0x1424B5AA0]` |
| 2 | ID, 12 bytes | `[code 0x14140E8C0]` |
| 3 | string, 25 bytes | `[code 0x14140EB70]` |
| 4 | 1 byte | `[code 0x14140EE40]` |
| 5 | 4 bytes | `[code 0x14140F0B0]` |
| 6 | string, 1 byte | `[code 0x14140F320]` |
| 7 | 4 bytes | `[code 0x14140F5A0]` |
| 8 | ID | `[code 0x14140F810]` |
| 9 | ID | `[code 0x14140FA80]` |
| 10 | ID, ID | `[code 0x14140FCF0]` |
| 11 | the row is ID, ID, u16, then 16 bytes, ID | `[code 0x14140FF80]` |
| 12 | nothing | `[code 0x141410220]` |
| 13 | 25 bytes | `[code 0x141410470]` |
| 14 | ID | `[code 0x141410770]` |
| 15 | 60 bytes | `[code 0x1414109E0]` |
| 16 | 12 bytes | `[code 0x141410C60]` |
| 17 | 5 strings, 4 bytes | `[code 0x141410EE0]` |
| 18 | u32 flags, u16, u32, u32 count, that many IDs. If flag 8 is set: u64 count, then for each ID, 2 bytes, u64 count, that many IDs. Then u64 count and 12 bytes each. | `[code 0x141411190]`, `[code 0x142337790]` |
| 19 | the row is ID, ID, u16, with no body | `[code 0x1414113F0]` |
| 20 | ID, ID, string, 6 bytes | `[code 0x140964470]` |
| 21 | the ship cells (next table) | `[code 0x1409271A0]` |

A row of list 21:

| Type | Field |
|---|---|
| ID | the ship's reference |
| u16 | not identified |
| ID | **the ship's interior cell** |
| ID, ID | two more IDs, each a form or 0, not identified |
| ID | a second cell of the ship, not identified |
| ID, ID | the same two for the second cell |
| u8 | 1 if two more IDs follow, else 0 |

The interior cell is a cell created during play, or a cell of the plugin when the ship has no copy of its own. What lists 1 to 20 mean isn't identified.

`[file]`: in the 534 saves, every ship in alias 18 and every ship in list 2 of entry 4 has a row. In 15 of them, all 30 items placed in decorating mode aboard a ship are in the first cell, and none is in the second.

### The lists after the ship cells

Added 2026-12-29. The game writes 43 lists in this order `[code 0x141822570]`, and they fill the entry. The table is written like the one above; names are `[class name]`. Three things break the pattern: list 27 has no row count, a single u32 that belongs to no list stands before list 32, and list 38 has a part whose length is in the data.

| List | Name | Body of a row | Source |
|---|---|---|---|
| 22 | PendingLandingEvent | nothing | `[code 0x140927400]` |
| 23 | PendingRampEvent | nothing | `[code 0x140927640]` |
| 24 | PendingDestructionEvent | nothing | `[code 0x140927880]` |
| 25 | CTWorldspaceCloneInfo | ID, ID, ID, u64 count, that many pairs of IDs | `[code 0x140BC3F60]` |
| 26 | PendingDialogueOnEndEvent | ID | `[code 0x140D4ABE0]` |
| 27 | not known | **no row count and no u16.** A row is ID, ID, 8 bytes, ID, 17 bytes. A u32 of 0 where the next row's first ID would be ends the list. | `[code 0x140AD5F20]` |
| 28 | ShipManagementComponent | **the ships of an owner** (next table) | `[code 0x14130FBA0]`, `[code 0x14130CE90]` |
| 29 | BGSActivityTrackerComponent | activities (below) | `[code 0x140602E00]`, `[code 0x1406009E0]` |
| 30 | ScannableComponent | u8, ID, ID | `[code 0x141309660]` |
| 31 | SpaceshipWeaponBindingComponent | 3 u32 | `[code 0x141310970]` |
| | *(the single u32)* | | `[code 0x141822570]` |
| 32 | not known | 96 bytes | `[code 0x1414143F0]` |
| 33 | not known | 88 bytes | `[code 0x1414145B0]` |
| 34 | not known | 180 bytes | `[code 0x141414790]` |
| 35 | not known | 88 bytes, 4 IDs | `[code 0x141414A50]` |
| 36 | not known | u32 count, that many IDs | `[code 0x141414C90]` |
| 37 | WorkshopItemColorComponent | u8, u32 count, 12 bytes each | `[code 0x141327000]` |
| 38 | UnloadedComponent of DisplayCaseComponent | u32 size. If it isn't 0: that many bytes, u16 count, 3 bytes (a refid) each | `[code 0x141303D30]`, `[code 0x14067D050]` |
| 39 | DisplayCaseComponent | u8, u16 count, then for each: u16 count, that many IDs | `[code 0x141303FA0]`, `[code 0x1412FD300]` |
| 40 | CalculatedPackinData | u16 count, that many IDs | `[code 0x14182CEA0]` |
| 41 | SpaceshipEffectsComponent | u32 count, then for each: u32 count, that many u32, 3 u32 | `[code 0x14214CC50]` |
| 42 | VehicleRuntimeComponent | 34 bytes, u16 count, then for each u32 and 4 IDs, then u8 | `[code 0x1421A08E0]`, `[code 0x14131BED0]` |
| 43 | VehicleManagementComponent | ID, u8, u64 count, then for each ID, u32, u32 count and 12 bytes each, then u32 | `[code 0x1413127E0]`, `[code 0x141311330]` |

A row of list 28:

| Type | Field |
|---|---|
| ID | the owner: 00000014 is the player. Others can own ships too, and have rows of their own |
| u16 | not identified |
| ID | the home ship, or 0 |
| u32, IDs | the number of owned ships, then the ships |
| ID | the outpost beacon last used for crew, or 0 |
| u32, IDs | the number of crew members without a post, then the crew members |

A row of list 29 is ID, u16, then a u16 number of groups. A group is an ID, a u16, a u16 number of activities, the activities, and twice a u32 count with that many IDs. An activity is 12 bytes, its type's name as a string, a part that depends on the type, a u32 and a u8:

| Type of activity | The part in between |
|---|---|
| Apply Magic Effect | u32 count, IDs, u32 count, then for each a u16 and an ID |
| Actor Value, Sprint | 9 bytes |
| Build Workshop Item, Player Pickpocket | twice u32 count, IDs |
| Consume, Craft, Harvest, LootContainer, Barter, Dock Ship, Land Planet, Lose Enemy, ShipBuilder, ShipCollection, Scan Surface | u32 count, IDs |
| Bleedout, Research Completed, Cripple Limb, Destroy Ship, Grav Jump, Kill, Location Discovered, Lockpick, Produce, Reload Weapon, Scan Planet, Speech Challenge, Take Actor Damage, Take Hit Damage | nothing |

`[file]`: 39 saves of version 153 read to the last byte of the entry this way. Lists 2, 3, 5 to 10, 16, 17, 23, 24 and 37 have no row in any of them, and 5 of the 30 activity types don't occur, so those rest on the code alone.

## Objects inside a ship

An object inside a ship is a placed object (save type 0) whose first reference is the ship's interior cell. Its record holds its position, rotation and scale (see "Reference positions"), and names what it is only when change flag 0x8000 is clear (see "The base object of a created reference"). Most objects in a ship have the flag set.

- **Placed in decorating mode:** the record has the keyword `WorkshopItemKeyword` (Starfield.esm 00054BA6) among its references. An item the player only dropped or moved doesn't have it, and nothing we know tells it from an item the game put there.
- **Not there any more:** an object that was removed can keep its record. Its form flags (after the position block, with change flag 0x1) then have 0x20 or 0x800 set. In a plugin's record header these bits mean deleted and initially disabled `[public doc: xEdit]`. `[file]`: in 35 saves of 14 characters, 25 of the 3,948 objects that name what they are in changed ships have one or both. None of the 67 placed in decorating mode do.
- **The ship's space and the cell's space are the same.** An object's position uses the same axes, units and zero point as the part positions in entry 4. `[file]`: in the ship that was compared with its export, two decorations differ from the export by the same height as the parts, 0.438, and by nothing else. In 15 saves, 17 objects have the x and y of a part of the ship they are in. Compared with the parts of another ship in the same save, none of 251 objects do.

## Outposts

An outpost has no record of its own kind. It is a beacon placed during play, a location, and the objects linked to the beacon. Added 2026-12-21 from our own saves and the game's own plugins only; no engine code was read for it.

**The beacon** is a created object (save type 0) whose base object (see the section above) is `OutpostBeaconActivator` (Starfield.esm 002C60E9). SFBGS050.esm has three faction versions of it (local forms 038AC8, 038AC9 and 038ACA), which none of our saves holds.

The links below are pairs in a record's reference list: a Starfield.esm keyword or location reference type, and right after it the form it leads to.

| In the record of | Keyword or type | Next reference |
|---|---|---|
| an object of the outpost | 00054BA6 (`WorkshopItemKeyword`) | the outpost's beacon |
| the beacon | 00038C0B (`WorkshopLinkCenter`) | the beacon's marker, a created object |
| the location | 003E8651 (`OutpostBeacon_RefType`) | the beacon. Many outpost locations don't have this pair |

**The location** is a created LCTN record (save type 36) that names the keyword `LocTypeOutpost` (Starfield.esm 000234F1). To get from a beacon to its location, take the beacon's marker: the marker's record names the location. A quest can make outpost locations too. They name a keyword of the quest's plugin as well, and no beacon leads to them.

**The objects** can lie in several cells, and each names the beacon in its own record. Some beacons have no linked object at all, though their cell holds other created objects. Why isn't known, so a count of linked objects is a floor. No field we know says which planet an outpost is on, or who placed its beacon.

`[file]`: checked on five of our own save-version-153 saves from four characters. Three of them hold 15, 6 and 2 beacons.

- All 23 beacons lead through their marker to a location of their own. The `OutpostBeacon_RefType` pair is there for 14 of them and names the same beacon each time.
- 11 of the 23 beacons have linked objects, 7 to 1,264 each and 4,258 in all, in one to five cells. Every linked object is a created reference that names its base object, and none names two beacons.
- One save has three more outpost locations, each with a different quest keyword of SFBGS050.esm.

## The player's inventory

Added 2026-12-29. The player is the actor record (save type 1) of form 00000014. Change flag 0x20 or 0x08000000 says that the record holds an inventory. The inventory has no place that the save names: everything in front of it has to be read exactly.

References and strings take no data bytes. "A reference" and "a string" below mean the next entry of the record's reference list or string list. A reference that names nothing is there too, as the entry 0.

**The order** `[code 0x140B29700, 0x141916B30, 0x141832F00, 0x141832FD0]`:

1. The position block and what follows it, up to the physics state, as in "Reference positions".
2. The actor's fixed part: u32 flags; 4 bytes; with flag bit 0, 4 bytes; with bit 1, 1 byte; then 5 bytes. The meaning isn't identified.
3. The record's own form, 1 reference. A reader can check here that it isn't lost.
4. With change flag 0x1, the 6 bytes of form data, and with 0x10, the scale.
5. With any of the change flags 0xA6071B40, a list of extra data (below).
6. The inventory.

**The inventory** `[code 0x1406447C0, 0x140641180]`: a VSVAL count of rows, and for each row:

| Field | Meaning |
|---|---|
| 1 reference | the item |
| VSVAL | how many stacks |
| for each stack | a list of extra data, then a u32: how many items |
| u32 | flags. Any of bits 0 to 2 = equipped `[code 0x140B66510]` |
| u8 | the favorite slot, 0 to 11, or 0xFE for none |

An item can have more than one row, so its number is the sum of all its rows and stacks. Credits are the item 0000000F of Starfield.esm.

**A list of extra data** `[code 0x14051EA30]` is a VSVAL count, and for each entry a kind byte and what that kind holds. Nothing gives an entry's size, so a reader has to know the kind. "A list" has a VSVAL count in front unless the table says something else. Kinds are in hex:

| Kinds | What each holds |
|---|---|
| 1B 3A FD | nothing |
| 20 42 45 5F 62 6A 7E 86 88 8F 99 A0 C0 C1 D1 D2 | 1 reference |
| 1A | 2 references |
| 1D 46 4A 50 98 | 1 byte |
| 15 | 2 bytes |
| 21 23 25 26 2A 2C 2D 4F 54 57 64 9C B4 B9 C5 CF D9 DD | 4 bytes |
| 24 72 AB | 8 bytes |
| AF | 24 bytes |
| 22 | a VSVAL whose third bit is the sign, so the value starts at bit 3 |
| 36 B7 | 1 reference, 1 byte |
| 97 9B | 1 reference, 2 bytes |
| 3B 53 92 D8 | 1 reference, 4 bytes |
| 28 | 1 reference, 6 bytes |
| 7B BD | 1 reference, 9 bytes |
| 29 | 1 reference, 25 bytes |
| A8 | 1 reference, 64 bytes |
| 1F | 2 references, 1 byte (the owner) |
| 17 | 2 references, 7 bytes |
| 16 | 2 references, 16 bytes |
| 7C | 2 references, 32 bytes |
| DA | 5 references, 5 bytes |
| B3 C4 E2 | a list: 1 reference for each entry |
| 19 84 | a list: 1 reference and 1 byte |
| 80 CB | a list: 1 reference and 4 bytes |
| 69 | a list: 1 reference and 8 bytes |
| 71 | a list: 1 reference and 9 bytes |
| 4C | a list: 2 references and 1 byte |
| E7 | a list: 2 references and 4 bytes |
| C2 | a list: 4 bytes |
| 32 | a list: 8 bytes |
| E6 | a list with a u32 count: 5 bytes |
| AA EE | a list with a u32 count: 1 reference and 4 bytes |
| BE CA | a list: 1 string for each entry |
| 0C | a list of references, then a list of bytes |
| 2F | a flags byte: bits 0, 2, 3 and 5 = 4 bytes each, bits 1 and 4 = a reference each. Then a second flags byte: bits 0 and 1 = a reference each |
| 33 | what is attached to an item: a flags byte. Bit 0: 2 bytes. Bit 1: a count n, then 3 bits for each entry, packed into bytes, then n references, then 1 byte for each of an entry's first two bits that is set |
| 41 | a list: a flags byte, and with bit 0 a float |
| 56 | a list of 1 reference and 1 byte, then 2 references and 2 bytes |
| 6B | 2 references, 9 bytes, then a list with 2 strings, 4 references and 44 bytes for each entry, then 7 references and 39 bytes |
| 7F | 2 references, 16 bytes, then a list of 4 references and 25 bytes |
| 95 | a list: a reference, and unless it is empty a u16, and unless that is 0xFFFF 40 more bytes. After the list, 4 bytes |
| 96 | the text shown for an item: a flags byte. Bits 0 to 2: a reference each. Bit 3: a count, a VSVAL when bit 7 is set and else 4 bytes. Bit 4: 2 bytes. With bits 1 to 3 all clear: a string. Bit 5: a list of a string and 4 bytes. Bit 6: a list of a string and a reference |
| BF | actor values, two lists. Each has a count n, then bits packed into bytes, then n references, then a float for each bit that is set. The first list has 1 bit for each entry, the second has 3 |
| DE | a list: a reference, then a list of 8 bytes |
| E3 E5 | a list with a u32 count: a reference, 6 bytes, then a list of references |
| EA | 1 byte, and a reference when it is 0 |
| EB | 1 byte, then a list of 5 bytes |

These are all the kinds that a stack can hold, and most of those that an actor can. Not worked out here: 14, 18, 2B, 30, 66, 9D, A5, BC, CC and D6, which an actor can have by the game's own table, and those that only other references have. The table also names 49, C8, C9 and E8 for an actor, but the writer writes nothing for them.

`[file]`: in 48 of our own save-version-153 saves, a second reader that was written separately gives the same rows, stacks, flags and slots (2,582 rows). In all 1,011 of our saves of that version, the whole inventory reads without an unknown kind.

## The file name's modded mark

Added 2026-12-29. This isn't in the save but in its file name, which the game builds as `<kind><number>_<ID><mark><name>_<play time>_<date and time>_<level>_<universe>_4.sfs` `[code 0x14184EEC0]`. The kind is `Save`, `Autosave`, `Quicksave` or `Exitsave`, the ID is 8 hex digits, and the name is the player's name in hex.

- The mark is `M` when the game counts the session as modded, and `_` when it doesn't. The code can also write an `S` in front of the `M` or in place of the `_`, which none of our saves has. What it stands for isn't known.
- The session counts as modded `[code 0x1405986C0]` when the player's game is marked as modded, when a console command that turns achievements off was used, or when an active plugin counts as a mod.
- A plugin counts as a mod `[code 0x1405B4570]` unless it is Starfield.esm, is on the game's list of its own files, is listed in `Starfield.ccc`, or has the header flag of a ship blueprint file. No plugin counts while the game's Creations manager says that every active Creation is achievement friendly (what its value means: `[public doc: SF-AchievementFriendly, GAME.md]`).
- The game's own list `[code 0x142CC8060]` is `Constellation.esm`, `OldMars.esm`, `ShatteredSpace.esm`, `SFBGS050.esm`, `SFBGS003.esm`, `SFBGS004.esm`, `SFBGS006.esm`, `SFBGS007.esm`, `SFBGS008.esm`, `SFBGS00D.esm` and `SFBGS047.esm`.
- The game works this out again each time it saves `[code 0x14184EEC0]`. Whether a save keeps the mark of the player's game isn't known.

`[file]`: of 1,495 saves in our archive, 496 have the `M`. 22 of those list only the game's own files. Of the 997 without it, 658 list other plugins, so no `M` doesn't mean no mods. Why isn't known: a mod that keeps achievements on could do it.

## Not in this file

- What the global data entries hold, beyond their layout, the owners named above, entry 4, the lists of entry 6 that are named above, and the script (Papyrus) data up to the running scripts.
- The data inside records of other types, the inventories of anyone but the player (they have the same layout), what follows the inventory in an actor's record, a ship's own record (its damage and fuel), and what follows the scale in the record of a placed object.
- The 8 bytes of the slot `[1]` section, and what the procedural instance keys hold beyond their kind.

## Credits

ReSaver Plus (its own reader for records with extra data) was the starting point for the list of extra data kinds. The layouts here were read in the game's code. How to look for the modded mark in the code: the notes of [SF-AchievementFriendly](https://github.com/atgrau/SF-AchievementFriendly) (atgrau).

GhidraSQL v0.0.8, and v0.0.9 for the ships (Elias Bachaalany), was used read-only to query the Ghidra project. Engine form-type names and the name of extra data type 0xEF: CommonLibSF. Container and header field names: StarfieldSaveTool (insomnious). The names of the deleted and initially disabled form flags, and where ship part (GBFM) and weapon (WEAP) records keep the values the library reads for ship statistics: xEdit's public definitions. The same for enchantments (ENCH), magic effects (MGEF), form lists (FLST), constructible objects (COBJ) and game settings (GMST): the public definitions of xEdit and Mutagen. VSVAL and refid scheme for the older games: UESP. The public source of ReSaver Plus pointed us to the game's own list of ships in entry 6; the layout here was read from the game's code.
