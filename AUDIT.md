# sf-save-reader: audits

Backfilled on 2026-12-04 from ToolReviews\NOTES.md and the tool's notes; each review ran on the date in its heading.

## Full-source review of 0.1.3 (2026-12-03)

- Two reviews of the whole source at the released tag: `/code-review high` and `/security-review`. Our review notes call this Round 4. It was the first full-source review since the release reviews below.
- The code review reported 4 important findings and 5 nits. The security review reported 0 findings.
- Nothing blocked a release. One triage item (R9) was a private script path in FORMAT.md, and a docs-only push on 2026-12-03 (commit 8f1b25f) removed it.
- The other 8 triage items are leftovers: one plugin scan per base object, a 1-byte last chunk, size overflows on hand-made plugins and archives, `dump --json` on a damaged save, `--data` warnings that leave exit code 0, and a dead size check. They are recorded in our review notes (Round 4, 2026-12-03) and are open next steps for the tool.

## Release review of 0.1.0 (2026-11-20)

- Before the first release, `/code-review` and `/security-review` were set to cover the whole public reader (every commit of the reader work), and the notes say the release went out after both reviews. The notes do not record the code review's level, round count or findings, or the security review's result.
- Two review sessions the same day led to concrete changes: character names in the docs and source were reworded to neutral labels, and the history was squashed to one commit. The release zip was then rebuilt from a fresh clone and scanned.
