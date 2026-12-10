# sf-save-reader: audits

Backfilled on 2026-12-04 from our review notes; each review ran on the date in its heading.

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
