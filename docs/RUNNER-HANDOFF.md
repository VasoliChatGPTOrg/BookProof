# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

Source `5372c0d5ba225c3c5a5be890ea1b3b681e51bf7f` passed the strict Release build,
formatting, 258 Core and 393 GUI checks, four packaging checks, 43 CI policy checks
and the clone check in
[run 415](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44825343055/job/136596874747).
All seven packages and four archive checksums are published as 0.3.0.415.
Checkpoints 161 and 171 are reconciled; 175 design issues are closed and the next
checkpoint is 181. `VasoliChatGPT` closed EDIT-13/15/16/17 (#24–#27) with run 395,
DIFF-08 (#30) with run 411, DIFF-11 (#31) with run 413, REVIEW-05 (#34) with run 414 and REVIEW-08 (#35) with run 415.

REVIEW-08 (#35) passed seven new Core and five new GUI regressions in run 415;
its seven packages and four archive checksums are published. REVIEW-10 (#37,
assigned to `VasoliChatGPT`) now stages matching review decisions with content,
retains unchanged baseline/content identities across edits and file renames,
and invalidates obsolete identities conservatively. History revalidates decisions
against the current Original and comparison scope. Current analysis reconciles
imported or externally changed decisions; drafts never become committed evidence.
Eight Core and three GUI regressions await GitHub verification.

The user now requests at least five completed issue implementations between CI
checks. After the fifth, inspect only the latest build, fix its reported failures,
push and start the next five. Do not wait for builds or take another runner's issue.
Terminal Git transport works again after the environment restart. Earlier API
publication used a leased fast-forward; preserve the shared main history.

Current five-issue batch: REVIEW-10 (#37, `afe3b70`) is published. #208 changes
Compare to whole-book source tabs and spine-wide rendering, with three GUI
regressions for different splits, boundary scrolling, Edit transitions and explicit
stylesheet access. Both await verification after five issue implementations.
TD-20 (#205) consolidates row/column construction and proportional pane minimums
in `LinkedSplitLayout`, retaining keyboard/mouse/ratio behavior. One GUI regression
adds wide/narrow minimum coverage for both orientations; verification is pending.
Its isolated application measurement against `90917b1` is 373,170 → 373,159 syntax
tokens (−11), 50,275 → 50,269 nonblank lines (−6), density 7.4226 → 7.4232 and
p95 25 → 25. The gain is shared axis ownership, not a large size reduction.
TD-21 (#206) splits workspace location/selection restoration, CSS reference
parsing, source XML element/attribute reading and search input/matching/result
phases. Its four target methods are 33, 43, 32 and 6 nonblank lines; tests remain
unchanged. `DesignDocument.BlockContaining` also removes repeated anchor lookup.
The isolated application scope against `7ecf7df` grows by 348 syntax tokens and
37 nonblank lines (density 7.4232 → 7.4247; p95 remains 25) for explicit phase
owners and immutable search inputs. Verification is pending after the fifth issue.
TD-22 (#207) is the fifth implementation. It consolidates 149 repeated window/book
arrangements plus caret and project JSON helpers, with every existing Test call
and Check argument retained and no changes under `src`. Tests measure 261,310 →
258,160 syntax tokens (−3,150), 24,974 → 24,777 nonblank lines (−197), density
10.4633 → 10.4193 and p95 32 → 32 against `dabccd2`. The clone checker now checks
test C# independently with a shrink-only baseline of 592 regions / 36,108 tokens,
down from 645 / 41,332. Four CI policy regressions cover that policy. After its
push, inspect only the latest build, fix its reported failures, then start five more.

The five pushes are `afe3b70` (#37), `90917b1` (#208), `7ecf7df` (#205),
`dabccd2` (#206) and `e4f35c6` (#207). Latest run 435 (`44854152649`) was inspected
after the fifth: prepare was running, with no failed steps yet. Do not chase old
runs; the user requests the next build inspection after five more issue implementations.
The next authoring work is published as #218 (`74f19d1`, nine Core/four GUI
regressions) and #219 (`c13e97b`, six Core/three GUI regressions). TD-19 (#204)
is now implemented with typed intentional domain refusals, injected crash reports,
one command/operation failure policy, silent cancellation and three GUI cases.
Static checks pass; GitHub compilation/suites remain required. No local build
or suite was run.

The user's latest direction is to fix and finish every issue already claimed.
There are eight: #37, #204–#208, #218 and #219. Prioritize their latest-build
failures and passing verification before taking more work. Earlier routine
cadence was five implementations between CI inspections; this explicit finish
request now makes reconciliation of the owned backlog the active task. Never
close another runner's issues. Build 444 (`44888649428`, test job
`136799656977`) compiled with zero warnings/errors; all 288 Core checks and
418 of 419 GUI checks passed. The reported caret failure exposed that the fixture can await a retired
synchronization task while queued viewport events replace it. The shared test
pump now accepts a current-task provider and drains callbacks until that current
operation completes. Synchronization scenarios use it without weakening any
caret, focus, viewport or editor-identity assertion.
`BookPaneViews.ScrollCodeLine` also resets native Y before placing a document
line in the composite viewport, avoiding the native offset being added twice.
The next descendant test job must verify both caret and strict pixel alignment.
All eight owned issues remain open pending a fully passing test job and release.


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
[BookProof 0.3.0.415](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.415)
is the last confirmed complete publication, with seven packages and four archive
checksums for `5372c0d`. Check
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
