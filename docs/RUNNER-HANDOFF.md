# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

Source `3acc45fa74a7cfb6b944f565797357cb68cc9a49` passed the strict Release build,
formatting, all 228 Core and 361 GUI checks, four packaging checks, 43 CI policy
checks and the clone check in
[run 395](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44799020286/job/136509807600).
Checkpoints 161 and 171 are reconciled and 171 design issues are closed.
`VasoliChatGPT` closed EDIT-13 (#24, reviewed language-scoped typography), EDIT-15
(#25, view-only text guides), EDIT-16 (#26, shared history) and EDIT-17 (#27,
consistent pending-draft state) with that tested descendant and published release.
The later source `cf574c63deb158b2e7be918f3d7dca65fc913b73` passed the strict build,
formatting, 238 Core and 373 GUI checks, packaging, CI policy and clone checks in
[run 408](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44809926584/job/136544061728).
It fixes projected source lines and DOM/CSS navigation using `InspectionSourceIndex`
and preserves requested navigation during refresh. All seven distributions and four archive checksums are published as 0.3.0.408;
the other runner owns closure of their feature issues.
DIFF-08 (#30, assigned to `VasoliChatGPT`) adds the visible
committed-hunk overview, both source tracks, filter/review state, bounded drawing
and mouse/keyboard navigation through the existing selection owner. Six GUI
regressions cover navigation, filters, invalid drafts, localization/themes and
dense maps; GitHub verification is pending.
DIFF-11 (#31, assigned to `VasoliChatGPT`) adds localized type evidence on change
cards and a read-only filtered report for text, punctuation, possible omissions,
paragraph/block structure, direct/declared styles, CSS sources and semantic
roles/findings. Suggestions explicitly require review. Worker inputs are immutable
book snapshots; evidence and validation share exact-source navigation with draft
and stale-owner guards. Eight Core and five GUI regressions await GitHub verification.
Two runners work in parallel: `VasoliChatGPT` and `VasoliClaude`. Take only
unassigned issues, assign yourself first, and leave the other runner's assigned issues alone.
THEME-10 (#54), THEME-11 (#55), QUALITY-01 (#57) and SAVE-09 (#52) are closed with
[run 368](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44749991968/job/136335586504);
THEME-06 (#53) stays open until its reserved geometries (EPUB-04, EDIT-13, EDIT-16) are
connected. `VasoliClaude` closed VALID-01/02/05/07 and SAVE-03 (#47–#51) with run 379 and
EPUB-09/10 (#45, #46) with
[run 395](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44799020286/job/136509807600),
whose `3acc45f` also makes the source pane role check compare each role with its own text
width (the Draft role is narrower than Read-only). EPUB-08 contents editing (#44, `4d57a32`),
EPUB-07 attribute editing (#43, `e5c643a`) and EPUB-03 file operations (#39, `fe7d0cf`)
await verification. Book structure commands live in `Studio/Structure`, package writes go
through `PackageDocument`, and Metadata, Contents, Attributes and file name dialogs share
`StudioDialog.ScrollingForm`.
Technical debt is tracked as `technical-debt` issues in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200); TD-12 needs a person's visual sign-off, and TD-18–TD-22 record the
remaining ownership, error handling, repeated layout, long routine and test fixture findings. The *Open code quality review* workflow opens a review issue with the
checklist of what to inspect on the first day of every month; run it by hand at
a ten-feature checkpoint. The
[architecture review](ARCHITECTURE-REVIEW.md#established-owners) lists the owner
of each recurring pattern.
[BookProof 0.3.0.408](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.408)
is the last confirmed complete publication, with seven packages and four archive
checksums for `cf574c6`. Check
tests and the final release job separately for each new source commit.
The monthly quality workflow was dispatched for this checkpoint in
[run 44808175054](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44808175054).
Run 296 had its release draft refused once
with HTTP 403 "Resource not accessible by integration", so check the release
job of each run and record delivery separately from tests. Take the next feature from the [open design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign). Each feature gets regression coverage and its own push. The next ten-feature checkpoint is 181.

## Verification for agents

The GitHub **Build desktop apps** workflow is the verification environment. Push,
record the SHA, and work on the next independent task while the run is queued or
executing. Use the Actions test job to confirm compilation, formatting, Core,
GUI, packaging and CI checks. Each check runs even after an earlier one fails,
so read every failed step of a run before pushing a fix; the .NET suites are
skipped only when the solution build fails. When GitHub combines pushes,
verify the tested SHA contains the change. Read failing logs selectively, push the fix, and track
the corrected run. Local builds and test suites require an explicit user request.
The test job also measures application syntax tokens; read that report as a
signal for repetition, not a size target, as the
[repetition-measurement skill](../.agents/skills/repetition-measurement/SKILL.md)
explains. Its clone check rejects new duplicated blocks in `src`; give the
behavior one owner, and run `python3 scripts/check_clones.py --write` when a
listed clone disappears or shrinks.

Track each release through publication and check its download page. Use the
[build and retention guide](CI-ARTIFACTS.md) for versions, direct assets and
marking builds to keep. The pinned SDK is .NET 11 with C# 15, the target runtime
is .NET 10, and nullable analysis and warnings-as-errors are enabled.

## GitHub and VMware runners

Track each source SHA in Actions. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020)
on `f51757a` passed tests, packaged all seven distributions and ran the
isolated Windows x64 EXE with `--verify-distribution` on the Windows guest.
Both VMware guest runners are active. Self-hosted mode is the default and
uploads verified packages from the job workspace straight to GitHub Releases. Setting `BOOKPROOF_SELF_HOSTED` to `false`
selects GitHub-hosted runners, which remain subject to the account billing limit.
[Guest setup](SELF-HOSTED-RUNNERS.md) · [Checksum repair](RUNNER-MANIFEST-REPAIR.md)

New-chat prompt

> Read AGENTS.md, docs/RUNNER-HANDOFF.md, its linked checkpoint and the open
> technical-debt issues. Inspect the working tree and continue the requested phase.
> Preserve regression coverage and all feature IDs. Push each completed
> change and verify the matching GitHub Actions SHA.
