# sf-save-reader: audits

Backfilled on 2026-12-04 from our review notes; each review ran on the date in its heading.

## Release review of 0.13.0 (2027-01-02)

- Both reviews covered the whole release diff from v0.12.0: `/code-review high`, set to show older bugs and nits too, up to 95422d4, and `/security-review` up to f369d95. Round 2 of the code review checked only the fixes, up to f369d95.
- The code review had 11 and 0 findings, 3 and 0 of them blocking. The security review had none. A review by hand before it had 7 small notes.
- Fixed on the way:
  - A ship that a mod renames kept its old name.
  - The README's example also listed ships that the player doesn't own.
  - A code comment and six sentences in the documents weren't true.
- Left as they are, seen only on made-up input or in the code:
  - The warning about a damaged plugin speaks of the ship's statistics also when only its parts were asked for.
  - A program that first asks `LoadShipRecords` for a random list then gets `NoParts` in place of `RandomList`.
  - There is no limit on the length of a chain of records. The longest one in the game has 4.
- Checked on the game's data: its 1,522 ships give 1,206 with parts and 316 random ones, also with the game's own BlueprintShips-Starfield.esm, which overrides most of them.
- Checked on real mods: 11 ships of our own are the same as the files that they were built from, and the 36 ships that a replacer mod changes come with its names and parts.
- Checked on real saves: where the save has a part list of its own and the ship wasn't rebuilt, every part is in the same place. 20 runs of four commands on four saves print the same as 0.12.0.
- Not checked: whether the game shows a name for the 87 ships whose record gives none.
- `/simplify` was skipped: the release changes under 300 lines of code, tests left out.

## Release review of 0.12.0 (2027-01-02)

- Both reviews covered the whole release diff, e5117ec to f26cb17: `/code-review high`, set to show older bugs and nits too, and `/security-review`. Rounds 2 and 3 checked only the fixes, up to 648ee16.
- Three rounds. The code review had 9, 2 and 0 findings, 3, 2 and 0 of them blocking. The security review had 1, 1 and 0, 1 of them blocking in round 1. No vulnerability.
- Fixed on the way:
  - PRIVACY.md and README.md said that `ship --data` reads two form lists. It now reads form lists and constructible objects.
  - Two grav drives of a mod counted as one when the mod had added them to one of the game's own lists, and no part of the ship was the game's. Round 2 found the same with the menu entry in a third plugin. Both have a test.
  - A sentence in CHANGELOG.md wasn't true for a ship with two parts outside the menu.
- Left as they are, all seen only on made-up input:
  - The note about overrides doesn't name a plugin that changes only the ship builder's menu (README.md says so).
  - Engines are still told by their thrust.
  - A list inside a list isn't followed. None of 176 installed plugins has a constructible object that makes one.
- Checked on the game's data and a real mod: the 1,522 ships in Starfield.esm give the same class, jump range, mobility and landing check as in 0.11.0. With TN's Hab Tweaks 1.2, 0.11.0 gave 89 of them two or three grav drives and lost the class of 74. 0.12.0 does neither. The check against 74 ships of public lists gives the results of 0.9.0.
- Checked on four real saves: six commands print the same as 0.11.0.
- Not checked: DarkStar, and the jump range on the game's own screen with TN's Hab Tweaks.
- `/simplify` was skipped: the release changes under 300 lines of code.

## Release review of 0.11.0 (2026-12-29)

- Both reviews covered the whole release diff, 949a85d to 2c7915b: `/code-review high`, set to show older bugs and nits too, and `/security-review`.
- Two rounds. Round 1 of the code review had 9 findings, 2 of them blocking: `items --data --filter` gave no warning about missing plugins, and one new test failed on Linux because its made-up save had no player. The security review had 2, 1 of them blocking: PRIVACY.md didn't say that the output can hold items and credits. No vulnerability.
- Round 2 checked only the fixes, up to 6595111. No fault in the code blocks. Two untrue sentences, in README.md and PRIVACY.md, were corrected after it, and documents need no further round.
- Left as they are:
  - A player's record whose physics state names references is refused. None of our saves has one.
  - Every failure to read the inventory gets the advice to look for a newer release, also for a damaged save.
  - The advice for a record without an inventory has no test of its own.
- Checked on real saves: 48 saves give the same rows, stacks, flags and favorite slots as a second reader (2,582 rows), all 1,011 archived saves of version 153 are read, and 64 runs of 8 older commands print the same as 0.10.0, apart from the two new lines of `dump`.
- The new sentences of the docs were checked against the program by someone who didn't write them. The sentences corrected after that were checked against the program by the session that wrote them.
- Checked in the game: the credits, all 22 items on the inventory screen, their counts, the 5 equipped ones and the favorite are the same as in the output for that save. The one other item belongs to a mod that was removed.
- `/simplify` ran, because the release changes 359 lines of code: one shared reader for what follows a position, and three small cleanups.

## Release review of 0.10.0 (2026-12-29)

- Both reviews covered the whole release diff, `v0.9.0`'s public commit 4517b33 to 72c169e: `/code-review high`, set to show older bugs and nits too, and `/security-review`.
- One round. The code review had 7 findings, 1 of them blocking: a sentence in AGENTS.md that still said the list of the player's ships isn't read. The security review had 6, none blocking, and no vulnerability.
- The fix changed only README.md and AGENTS.md, which now also name one more cause of exit code 3, so no second round was needed.
- Left as they are, all seen only on made-up or damaged saves:
  - When the game's list can't be read, the ship quest's list isn't shown in its place, because that list can be wrong.
  - When the ship quest can't be read, `previousHomeShip` is `false` in the JSON output, not unknown, and `ship` and `ship-files --ship` don't give that reason for a ship they can't find.
  - A home ship that the game names but doesn't list as owned would be marked as only in the ship quest's list. A home ship that only the quest names isn't shown.
- Checked on 32 real saves against a second reader written for this check: the owned ships, the home ship and the quest's list agree in all 31 of version 153, and the older one is refused.
- `/simplify` was skipped: the release changes under 300 lines of code.

## Release review of 0.9.0 (2026-12-24)

- Both reviews covered the whole release diff, `v0.8.0..73c0485`. `/code-review high` was set to show older bugs and nits too, and both ran in every round.
- It took 6 rounds, with 13, 8, 10, 8, 7 and 9 findings, of which 4, 3, 2, 2, 1 and 0 were blocking. Round 6, on 73c0485, was clean. No round found a security vulnerability.
- Fixed on the way, each with a test where the program changed:
  - Wrong numbers: totals are now added in the same precision as in the game; a heavy ship's mass showed as 3,499.9999; a hull or cargo of billions turned negative; a module effect with a condition on its magic effect record was counted.
  - Reasons: each of the jump range, mobility and landing check now has its own reason when it isn't shown, also in the JSON output.
  - Mods: a number that is infinite or NaN stopped the JSON output, and then for one round hid the rest of that mod's parts.
- Judged not blocking and left as they are. All need an unusual or damaged mod:
  - One number that can't be used hides the jump range, mobility and landing check together, and an uncounted effect on the mass hides the ship builder's jump range too.
  - A weapon number that is bad in one mod and put right by a partial override in another still brings the warning.
  - Messages: a missing equipment module can make the mass too high, and the warning says "too low"; a plugin cut off behind its settings gets "can't read its game settings" though they were read; numbers too big to add up hide the note about missing plugins.
  - A mod's mobility limit that isn't a whole percent is shown rounded.
- Checked on the game's data: 74 of the game's own ships (jump range, crew, hull and class agree for all, the reactor for 73 and the cargo for 72; the cause of the three differences isn't known), and three ships against numbers written out in the game.
- The only changes after 73c0485 are in the docs: this section, README.md and CHANGELOG.md.

## Release review of 0.8.0 (2026-12-24)

- Both reviews covered the whole release diff, `v0.7.2..3466038`. `/code-review high` was set to show older bugs and nits too.
- It took 11 rounds. In round 1 the `/security-review` part was done by hand; from round 2 on both ran every time. Round 11, on 3466038, was clean: 7 and 2 findings, none blocking. No round found a security vulnerability.
- Fixed on the way, each with a test where the program changed:
  - Wrong or missing numbers: missile launchers showed a small part of their damage; the power of a weapon group with different parts was wrong; missing plugins that can change a ship's parts weren't named.
  - `--redact`: a ship's name showed in a write error, in `--ship=NAME`, as the location in `dump` and `compare`, and after a backslash before a closing quote.
  - Names from a save: on a console with code page 437 a sign such as a music note became a control character.
  - Messages and docs that were wrong or misled.
- Judged not blocking and left as they are:
  - Statistics: a part or weapon override that is flagged as deleted still counts, and a weapon's damage other than hull, shield and EM isn't shown (none of 174 real plugins has such a case). The name of a part or weapon comes from the plugin that made it, so a new name from another mod isn't shown (one of the 174 renames three ship weapons; the numbers are right). README, "Limits", says all three. A record with a number that is NaN or infinite stops `ship --json`. The order of two unrelated overrides behind a partial one is a guess that isn't marked.
  - Writing: `extract` leaves an unfinished file when the disk fills up, and says nothing about it (older than 0.8.0). Warnings are lost when a `ship-files` write fails part way.
  - Messages: a mistyped `--ship` or `--filter` in front of a text with quotation marks gets the message about file names. The advice to leave out the backslash doesn't fit the top folder of a drive (README, "Put the path in quotes").
  - `--redact`: part of a folder path can stay visible (PRIVACY.md).
- Checked on real saves: 33 ships in 27 saves read without an error or a warning, and 18 runs with `--redact` over the commands showed no ship, player or folder name (a further run stopped, because its second save is from an older game version).
- The only changes after 3466038 are in the docs: this section, README.md and CHANGELOG.md.

## Release review of 0.7.2 (2026-12-22)

- Both reviews covered the whole release diff, `v0.7.1..708c171` (7 commits).
- `/code-review high`, set to show older bugs and nits too, took 2 rounds.
  - Round 1, on 41b62f4, had 8 findings, 2 of them blocking. Both were untrue lines in the docs, fixed with a test in 708c171: the README and AGENTS.md named only `--help` and `--version` as the cases that don't end with exit code 3 on a full disk, and AGENTS.md said that the `error:` line always names the file.
  - Round 2, on 708c171, had 9 findings, none blocking. Most were repeats from round 1.
- `/security-review` took 1 round, on 708c171, and was clean, with no finding. It checked that a master's name from a plugin still can't lead to a file outside the two folders, that the added warnings are printed with control characters escaped, that `extract` still can't write over the save or another file, and that the new messages don't show what `--redact` hides.
- Judged not blocking and left as they are:
  - Plugins: a file of full length whose missing part is only zeros can get no warning (6 of 144 made-up files; the README says so); a compressed record whose size field is damaged, or that has under 4 bytes of data, loses its name without a warning; and extra bytes after a plugin's last group bring the warning about a cut-off file (none of the 173 plugins in one game Data folder has any).
  - Screen output and log: a screen output that was opened without write access is still blamed on the save, with the right exit code; a `--log` file on a disk that fills up during the run is blamed on the save too (judged from the code, not reproduced); on a full disk, `--help`, `--version`, a run with no arguments, and a command whose error messages or log are on that disk too, end with an unhandled error (the docs say so); and the log doesn't name a cut-off plugin, which only the warning on the screen does.
  - Folders: the Documents Data folder isn't recognized when it is given through a link or junction (judged from the code, not reproduced).
  - Library: `SaveBody` still keeps only its first 20 warnings, which are about bad form numbers in a damaged save.
- The only changes after 708c171 are in the docs: this section, the date in CHANGELOG.md, the run with no arguments in the lines about a full disk (README.md, AGENTS.md and CHANGELOG.md), and the README's line about zeros.

## Release review of 0.7.1 (2026-12-22)

- Both reviews covered the whole release diff, `v0.7.0..9d11780` (14 commits).
- `/code-review high`, set to show older bugs and nits too, took 2 rounds of 12 findings each.
  - Round 1, on 6ac91ef, found 2 blocking findings, each fixed with a test: with `compare --good` and `--bad`, the `fix:` line for a `--data` path with spaces and no quotes was only about where the saves go (936cfe4), and the README's privacy section named only one of the two cases in which the Steam libraries are searched (9d11780).
  - Round 2 found nothing blocking on 9d11780, and nothing in the two fixes. Nine of its findings were repeats from round 1 or the test runs before it.
- `/security-review` took 1 round, on 9d11780, and was clean, with no finding. It checked that a master's name from a plugin can't lead to a file outside the two folders, that `extract` still can't write over the save or another file, and that the new messages don't show what `--redact` hides.
- Judged not blocking and left as they are (most were judged from the code, not reproduced):
  - The two Data folders: if STARFIELD_DATA names the Documents folder and that folder holds a copy of Starfield.esm, the game's own folder "wasn't found" although Steam has it; with the Documents folder as `--data`, every run warns that it has no Starfield.esm and ends with exit code 1, as in 0.7.0; the Documents folder isn't recognized when it is given through a junction with another name; and `--verbose` doesn't list the folders that were tried.
  - A full drive: when the screen output goes to a file there, commands other than `extract` still give an error that reads as if the save were at fault; `extract` leaves a cut-off output file, and says that it failed; and a `--log` file on a drive that fills up during `extract` isn't handled.
  - Options: `--version --data` is an unknown command; `walk --json` gets the general advice to check the option's spelling; and `--limit` with a number too large for it is told to use a whole number.
  - Library: a `FindMastersDir` function that throws, or that gives an empty folder name, isn't caught.
  - Docs and tests: AGENTS.md doesn't list `--placed` without `--data` among the cases of exit code 2 (the command says so itself), and one test can print both "NOT TESTED here" and "Tested" if another test runs at the same moment.
- The only changes after 9d11780 are this section and the date in CHANGELOG.md.

## Release review of 0.7.0 (2026-12-22)

- Both reviews covered the whole release diff, `v0.6.0..9addf20` (27 commits).
- `/code-review high` took 7 rounds and found 11 blocking findings in all. Each code fix has a test, and each round after the first also reviewed the fixes of the round before. Round 7 found nothing blocking on 9addf20.
  - Round 1 found 4: a test failed on a PC that has the `Documents\My Games\Starfield\Data` folder (2cfa9bb), the warning about missing plugins gave only one of its two reasons (73dcdba), the error line in the log didn't name the save (9d52a61), and AGENTS.md was wrong about an empty save name (c2d00ca).
  - Round 2 found 4: the same warning was wrong when that Documents folder is the `--data` folder (5a96449), a mistyped command without a file got the wrong error (9b73231), `--help` said that `--data` works with every command (c7dfb1c), and the docs didn't say that the Documents folder can be on a network drive or in OneDrive (37dd80e).
  - Round 3 found 1: when `extract` couldn't write its output file, the error was about the save (cdb4809).
  - Round 4 found 1: the README's list of exit codes didn't cover that error (b488350).
  - Round 5 found nothing blocking on b488350. The Windows CI run then failed in one test, because the runner could list a folder that the test had made unlistable. The test now checks that first (0440cf2); the program didn't change. That opened the review again.
  - Round 6 found 1: `extract --redact` showed the full path of a save's name typed without its `.sfs` ending (9addf20).
- `/security-review` took 2 rounds, on b488350 and on 9addf20. Both were clean, with no finding. They checked that a master's name from a plugin can't lead to a file outside the two folders.
- Judged not blocking and left as they are: with `--redact`, a save's name given as the `--data` folder without its `.sfs` ending still shows; a warning about the Documents folder shows its full path, also with `--redact` (the docs say so); `extract` leaves a cut-off output file when the drive fills up; on Linux, `extract` refuses an output name that differs from the save's only in letter case; and with the Documents folder as the `--data` folder, masters that are only in the game's own Data folder count as full plugins, with a warning for each. That warning says "isn't in the Data folder" and doesn't name the folder. If `extract` can't print its last line (the screen output goes to a file on a full drive), the error is about the output file, although that file is complete.
- The only change after 9addf20 is this section.

## Release review of 0.6.0 (2026-12-22)

- Both reviews covered the whole release diff, `v0.5.0..c771841` (6 commits).
- `/code-review high` took 3 rounds. Round 1 found 2 blocking findings: `compare --good --bad --quests` didn't list a quest that was starting in every bad save and running in every good one, and an empty save name after `--good` or `--bad` crashed the program (both fixed in 86ed34e). Round 2 found 1: with several saves, `compare --plugin` said a record "differs in" a part when only some of the good and bad saves differed in it (c771841). Each was fixed with a test before the next round. Round 3 found nothing blocking on c771841.
- `/security-review` round 1 was clean on c771841, with no finding.
- Judged not blocking and left as they are: `compare --plugin` stops with exit code 3 on a save whose global data or procedural instance table can't be walked, or that holds two records of one form (none of 98 saves checked does); a quest record that stores no quest flags is compared as "stopped", as `quests` shows it (none of 340,511 quest records in 408 saves is like that); and, as in earlier versions, with `--redact` a save given by mistake as the `--data` folder is named in the error.
- The docs changes after c771841 are this section and the date in CHANGELOG.md.

## Release review of 0.5.0 (2026-12-22)

- Both reviews covered the whole release diff, `v0.4.0..f57fd80` (12 commits).
- `/code-review high` took 3 rounds. Round 1 found 2 blocking findings: the `outposts` count of other created objects left out those whose records name no base object (fixed in 146498e), and `--redact` still showed a save name given in the command's place or as an extra argument (f31b332). Round 2 found 1: the same count left out hazards (f57fd80). Each was fixed with a test before the next round. Round 3 was clean on f57fd80.
- `/security-review` round 1 was clean on f57fd80, with no finding.
- Judged not blocking and left as they are: if two outpost beacons shared a cell, each would count the other's objects as "other created objects" (none of the 56 beacons in 39 saves shares a cell); with `--redact`, a mistyped save name that also stands where an option's value goes still shows; and a hand-made save that lists the same struct twice in its script data can end `size` with an error instead of a warning (no game save is known to do this).
- The docs changes after f57fd80 are this section, the date in CHANGELOG.md, and the wording in README.md and PRIVACY.md that `--redact` doesn't hide folder paths, such as the `--data` folder.

## Release review of 0.4.0 (2026-12-17)

- Both reviews covered the whole release diff, `e5a47c0..be1d540` (public main against the reviewed commit).
- `/code-review high` took 6 rounds. Rounds 1 to 5 each found 1 blocking finding, and each was fixed with a test before the next round: round 1 and round 2 found that the "a guess" note on `positions --placed` could name a plugin that could not win (fixed in e17723e and 3f0bfa5), round 3 found that the order within a kind was read from current plugin headers instead of the save's own grouping (8885b65), and rounds 4 and 5 found that `--redact` still showed the output name of `extract` in the log, first in the command line and then when the command was typed in another letter case (a18d381 and be1d540). Round 6 was clean on be1d540.
- `/security-review` round 1 was clean on be1d540, with no finding.
- Round 6's one finding, the cap of 8 times the file size on a claimed unpacked size, was judged not blocking: real saves run 1.7 to 3.4 times, and none is near 8. It stays as it is.

## Release review of 0.3.0 (2026-12-11)

- Both reviews covered the whole release diff, `v0.2.0..350a6ab` against public main `4a71031` (9 commits), run as headless sessions with ToolReviews\run_reviews.py: `/code-review high` and `/security-review`, 10 passes each (passes 2 to 7 saw a wrong base because the review clone's origin/HEAD followed `git pull`; passes 8 to 10 are on the exact range and have the receipts).
- `/security-review`: no finding in any pass.
- `/code-review high`: pass 1 found two real problems in the new override reader (a full plugin overriding a light plugin's reference was never read; a `\\?\` volume path was read as a relative path), fixed with tests. Passes 2 to 5 found how to pick the winner among several overriders (the save lists full, then light, then medium plugins, so the order comes from master lists, followed through chains) and that deleted or disabled flags are not read (kept as a documented limit after two opposite findings). Pass 6 and 7 found nits only. Pass 8 found a privacy sentence about a network Steam library that was too mild and an uncapped packed BA2 size, both fixed. Passes 9 and 10 found no blocking defect: the open items are the documented ordering limit between unrelated full and light overriders, the flags limit, speed of the override scan, and nits.
- CI on Linux (not the reviews) found that the shared out-paths test set requires a colon in an output name to be refused on every system, so the Windows-only colon rule was reverted before the release (the tag v0.3.0 was pushed once, CI failed before any release was made, and the tag was moved to the fixed commit).
- Left as known limits or next steps: ambiguous winner between unrelated overriders of different kinds, deleted or disabled override flags, buffered reads in the override scan, `Write(char)` of a lone surrogate half, a NaN header float in `dump --json` (pre-existing), extra Starfield file names for `--log`.
## Release review of 0.2.0 (2026-12-10)

- Both reviews covered the whole release diff, `v0.1.3..5d31dd1` (24 commits).
- `/code-review high` took 9 rounds. Rounds 1 to 8 each found 1 or 2 blocking findings, and each was fixed with a test before the next round. Round 1 found a file named `--data` being written by `extract`, and a CHANGELOG line that claimed too much. Round 2 found PRIVACY.md missing from the zip, and raw bidi marks in the docs. Rounds 4 to 7 found doc lines that misled: the `positions` JSON key, the `(save)` label, `--placed` and overrides, and letter-case twins. Round 8 found that `--version` after a command was a usage error. Round 9 was clean on 5d31dd1.
- `/security-review` round 1 was clean on 5d31dd1, with 0 findings.
- Findings that didn't block, such as damaged-input labels, `--log` through a link, the `OutPath` list and Linux case twins, are Known limits lines or next steps.

## Full-source review of 0.1.3 (2026-12-03)

- Two reviews of the whole source at the released tag: `/code-review high` and `/security-review`. Our review notes call this Round 4. It was the first full-source review since the release reviews below.
- The code review reported 4 important findings and 5 nits. The security review reported 0 findings.
- Nothing blocked a release. One triage item (R9) was a private script path in FORMAT.md, and a docs-only push on 2026-12-03 (commit 8f1b25f) removed it.
- The other 8 triage items are leftovers: one plugin scan per base object, a 1-byte last chunk, size overflows on hand-made plugins and archives, `dump --json` on a damaged save, `--data` warnings that leave exit code 0, and a dead size check. They are recorded in our review notes (Round 4, 2026-12-03) and are open next steps for the tool.

## Release review of 0.1.0 (2026-11-20)

- Before the first release, `/code-review` and `/security-review` were set to cover the whole public reader (every commit of the reader work), and the notes say the release went out after both reviews. The notes do not record the code review's level, round count or findings, or the security review's result.
- Two review sessions the same day led to concrete changes: character names in the docs and source were reworded to neutral labels, and the history was squashed to one commit. The release zip was then rebuilt from a fresh clone and scanned.
