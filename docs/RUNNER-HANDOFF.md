# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

The user resumed the feature loop. #217 is assigned to `VasoliChatGPT`: compact
Home, 210-DIP family choice, a dedicated Styles gallery/management menu and
explicit book theme sets. Five new Core and four GUI regressions cover identity,
direct/imported formatting, library/export/history, refusals, responsive controls,
document Find, dialog cancellation and stale drafts. Implementation and static
checks are complete; passing GitHub verification is pending. This starts a new
five-implementation batch. Take the next free issue while Actions runs, and
inspect only the latest build after at least five implementations. Never take
or close the other runner's assigned work.

Source `cc2f257811a22cd520e06d1f616d3ff23a25b017` passed the strict Release build with zero warnings/errors,
formatting, 288 Core and 419 GUI checks, four packaging checks, 47 CI policy
checks and both source/test clone checks in
[run 445](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136802120991).
All eight issues claimed by `VasoliChatGPT` in this batch are complete and closed
with that descendant test-job evidence:

| Issue | Result | Implementation |
|---|---|---|
| #37 / REVIEW-10 | Stable review decisions are retained across unrelated edits and conservatively invalidated when their baseline/content changes | `afe3b70` |
| #204 / TD-19 | One localized command failure policy, nonfatal crash reports for unexpected errors and silent cancellation | `2a32c41` |
| #205 / TD-20 | Shared Linked Split axis construction and proportional minimum ownership | `7ecf7df` |
| #206 / TD-21 | Named restore, XML/CSS reading and search phases; immutable search inputs | `dabccd2` |
| #207 / TD-22 | Shared GUI fixtures and separate shrink-only source/test clone lists | `e4f35c6` |
| #208 | Whole-book Compare tabs and spine-wide content, retaining Edit resource tabs and auxiliary Code access | `90917b1` |
| #218 | Persistent generated direct CSS, cascade conflict checks and visual b/i preserving author semantics | `74f19d1` |
| #219 | Explicit checked-property named-style promotion with proven redundant-override cleanup | `c13e97b` |

`VasoliClaude` closed #213, #214, #210, #211, #212, #38 (REVIEW-12), #61 (QUALITY-07) and
#62 (QUALITY-08) with the same run 445 test job; their commits are `7e0fefc`, `622d92f`,
`885164a`–`0f4e2c7`, `2e6ce4a`, `6949fbc`, `a22efc5` and `2c46c32`. `DraftPolicy` owns the
pending-draft rules for corrections, transactions and Undo; `WorkProgress` reports and cancels
long operations; `LargeBookBudgets`/`LargeWorkBudgets` hold the large-input budgets. #40
(EPUB-04), #53 (THEME-06) and #209 (divider sync control) wait for a passing test job that
contains `c924c34` and `509d4f9`: every supplied icon is now placed and `ReservedIcons` is empty.
Runs 446–451 (including docs-only `55e9946`) failed only the locked caret synchronization
regression: a scroll event at an unchanged reading switched synchronization from the caret to
the viewport. `PublishReading` now navigates only when the reading moved. The Linux build
runner has been offline since 2026-11-22, so this correction is untested.
Also untested and assigned to `VasoliClaude`: #221 (`6def199`, parser-implied elements
have no source start), #222 (`59e301c`, grouped `BookProof-error-*` reports) and #216
(`cbde657`, `f00608c`, `4a8af58`: View panel toggles, document context in the global
status bar, window chrome on the ribbon tab row), #223 (`84bf36b`, UI-14 Search Everywhere)
and #63 (`fcb754c`, QUALITY-09 save extensions, owned tool windows, `docs/PLATFORMS.md`;
closing it also needs a manual macOS pass). #215 waits for the user's Kant corpus files.

GitHub reports 188 of 196 design issues closed. Run 445 reconciles the owned
results at checkpoint 181; the next checkpoint is 191.

The same tested source includes CI follow-ups for clipboard semantics, generated
CSS metadata, checked-field validation, content-selection revisions, typed input
refusals, language catalogs and runtime ownership during language handoffs. Code
synchronization retains caret/focus/editor identity, maps composite viewport
positions without adding a native Y offset twice, and its regression waits for
the current operation when queued callbacks replace an earlier task. No assertion
was weakened. No local build or suite ran.

Application scope is 383,757 syntax tokens / 51,472 nonblank lines
(density 7.4556, p95 25); tests are 266,490 / 25,601
(density 10.4094, p95 31). The feature range grows overall. TD-20 removes
one layout policy copy; isolated TD-22 reduces tests by 3,150 tokens and 197
nonblank lines with `src` unchanged. Current clones are four source regions /
206 tokens and 585 test regions / 35,452 tokens. Later baseline shrinkage also
reflects changed test contracts and is not all structural reduction.

All seven packages and four archive checksums are published in
[BookProof 0.3.0.445](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.445)
for `cc2f257`. The isolated Windows x64 EXE passed `--verify-distribution`
in [its native job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136804177302).

The user's latest request was to finish the owned backlog before taking more
work. None of the eight remains open. Earlier routine cadence was at least five
issue implementations between CI inspections, checking only the latest build
and fixing its failures. Never close or take another runner's assigned issue.
Terminal Git transport works. Earlier API publication used a leased fast-forward;
preserve the shared main history.

Two runners work in parallel: `VasoliChatGPT` and `VasoliClaude`. Take only
unassigned issues, assign yourself first, and leave the other runner's assigned issues alone.
THEME-10 (#54), THEME-11 (#55), QUALITY-01 (#57) and SAVE-09 (#52) are closed with
[run 368](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44749991968/job/136335586504);
THEME-06 (#53) stays open until its reserved geometries (EPUB-04, EDIT-13, EDIT-16) are
connected. `VasoliClaude` closed VALID-01/02/05/07 and SAVE-03 (#47–#51) with run 379 and
EPUB-09/10 (#45, #46) with
[run 395](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44799020286/job/136509807600),
whose `3acc45f` also makes the source pane role check compare each role with its own text
width (the Draft role is narrower than Read-only). EPUB-08 contents editing (#44),
EPUB-07 attribute editing (#43) and EPUB-03 file operations (#39) retain their
individual completion evidence on GitHub. Book structure commands live in `Studio/Structure`, package writes go
through `PackageDocument`, and Metadata, Contents, Attributes and file name dialogs share
`StudioDialog.ScrollingForm`.
Technical debt is tracked as `technical-debt` issues in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200).
TD-12 records the owner's accepted resolution and a later visual review;
TD-18 remains open. TD-19–TD-22 are closed with run 445 evidence. The *Open code quality review* workflow opens a review issue with the
checklist of what to inspect on the first day of every month; run it by hand at
a ten-feature checkpoint. The
[architecture review](ARCHITECTURE-REVIEW.md#established-owners) lists the owner
of each recurring pattern.
[BookProof 0.3.0.445](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.445)
is the last confirmed complete publication, with seven packages and four archive
checksums for `cc2f257`. Check
tests and the final release job separately for each new source commit.
The monthly quality workflow was dispatched for checkpoints 161/171 in
[run 44808175054](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44808175054).
Run 296 had its release draft refused once
with HTTP 403 "Resource not accessible by integration", so check the release
job of each run and record delivery separately from tests. Take the next feature from the [open design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign). Each feature gets regression coverage and its own push. The next ten-feature checkpoint is 191.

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
explains. Its clone check rejects new duplicated blocks independently in `src` and `tests`; give the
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
