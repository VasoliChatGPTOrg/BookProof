# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

On 2026-11-27 this runner refreshed main through `56704cc` and pushed #220 at
`30c3d4b`, preserving #221's corrected source positions. #217 (`df47678`) is now
closed with the already recorded passing descendant `fff10b4` and run 468 test
job; ancestry was checked without inspecting an older Actions run. Delivery for
that range is already recorded below at 0.3.0.472.

#203 / TD-18 is the third implementation in this five-implementation batch.
Eight panel owners construct permanent controls in their constructors; existing
Find/Problems owners, shell hosts and the editing session are assigned by the
window constructor. All 51 late-initializer declarations in the Studio partials
are gone, with control names, layout and the GUI suite unchanged. Against
`30c3d4b`, application tokens grow 423,270 → 424,243 (+973), nonblank lines
56,665 → 56,766 (+101), density 7.4697 → 7.4735 and p95 stays 25. This is growth
for explicit ownership, not code reduction. Tests remain 286,347 tokens /
27,356 nonblank lines, density 10.4674 and p95 32. Clones remain four source
regions / 206 tokens and 578 test regions / 35,099 tokens. Static C# parsing,
named-control inventory, formatting and clone checks pass; no local build or
suite ran. GitHub execution for #203 and #220 remains pending. Inspect only the
latest Actions run after five implementations, then retain the actual tested
SHA/job before closing either issue.

#216 and #225 are closed. #63/#215/#224 and #226–#229 belong to `VasoliClaude`;
check live ownership before choosing another task. Main includes that runner's
continuous PDF and smooth synchronization work. Never take or close another
runner's issue.

#230 is the fourth implementation: unusual-extension XML resources now enter
the class-reference index when their UTF-16/UTF-32 opening bytes or big-endian
UTF-32 BOM identify possible markup, including encoded leading whitespace.
Uncertain decoding retains rules conservatively. One Core regression covers
ten encoding/whitespace cases and exact resource bytes. Static parsing,
formatting and clones pass; GitHub execution remains pending. Against
`42f92e7`, application tokens 424,243 → 424,378, nonblank lines 56,766 → 56,772,
density 7.4735 → 7.4751, p95 25; tests 286,347 → 286,575 tokens,
27,356 → 27,385 lines, density 10.4674 → 10.4647, p95 32 → 31.

#231 is implementation five: the appearance-proof gate compares XML element,
namespace and attribute names with the HTML model before normalization or named
style suggestions. Uppercase and prefixed names that change under parsing are
skipped with localized text. One Core regression covers three source contexts
in all three modes. Existing lowercase XHTML tests remain unchanged. Static
syntax, resource parity, formatting and clones pass; no local build or suite ran.
application: tokens 424,378 → 424,468, nonblank lines 56,772 → 56,777, density 7.4751 → 7.4761, p95 25 → 25.
tests: tokens 286,575 → 286,803, nonblank lines 27,385 → 27,412, density 10.4647 → 10.4627, p95 31 → 31.
The five-implementation threshold is now reached. Inspect only the latest
main/push Actions run, fix its actual failures and reconcile owned issues with
its tested SHA and test job. Do not close the other runner's issues.

Latest run 481 (`110b645`) failed its Release build at
`ClassReferenceIndex.WideXmlPrefix`: collection-expression inference chose
`int` for the BOM bytes. The `StartsWith<byte>` call now states the byte element
type. Formatting, packaging policy, CI policy and both clone checks passed in
[test job 140496059438](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/45996058946/job/140496059438);
Core/GUI were skipped after compilation failed. No issue is closed from this run.

The #203 follow-up also constructs the permanent PDF inspector through
`PdfInspectorPanel`, removing seven nullable UI fields, their use-site
assertions and the stale session-construction comment. PDF absence remains
runtime state; controls exist for the full window lifetime. Nine panel owners
now cover the permanent shell controls. Existing GUI tests are unchanged;
static parsing, formatting and clones pass. Against `00727cd`:
application: tokens 424,471 → 424,543; nonblank lines 56,777 → 56,777; density 7.4761 → 7.4774; p95 25 → 25.
tests: tokens 286,803 → 286,803; nonblank lines 27,412 → 27,412; density 10.4627 → 10.4627; p95 31 → 31.

#232 keeps unsupported encoding declarations in foreign XML within the existing
uncertainty policy instead of aborting style cleanup. Its Core regression checks
the localized notice, retained rules and exact resource bytes; the shared
foreign-resource Apply assertion removes a repeated protocol without weakening
coverage. Against `7401357`, application tokens/lines are unchanged at
424,543 / 56,777 (density 7.4774, p95 25); tests grow 286,803 → 286,973 tokens
and 27,412 → 27,429 lines (density 10.4627 → 10.4624, p95 31).
Static C# parsing, formatting and clones pass. No local build or suite ran.
This is the first new implementation after the five-implementation inspection.
Run 481's repair is `00727cd`; the latest observed pending run is 483 for
`7401357`. Only latest main/push runs are inspected.

The free monthly review #202 is assigned to this runner. Whole-graph inventory,
source clone reasons, diagnostic suppression search, service/Core boundaries,
local-only operation and packaged skill parity are prepared. Tree-sitter's
single full-repository parse error is the valid C# 15 labeled `continue` in
`Comparison.Update.cs`, not a compiler diagnosis. No new verified review
finding or passing review baseline is claimed before the current test job passes.

#233 bounds `DraftStyleOptimizer` tracking to the session's current buffers,
removes retired/invalid pending entries and cancels work when no eligible entry
remains. One GUI regression defers cleanup, replaces the book in the same
session, verifies zero retired tracking and then normalizes a replacement draft
without committed history. Static parsing, formatting and clone checks pass;
GitHub execution is pending. Against `84f2d4f`:
application: tokens 424,543 → 424,632; nonblank lines 56,777 → 56,787; density 7.4774 → 7.4776; p95 25 → 25.
tests: tokens 286,973 → 287,252; nonblank lines 27,429 → 27,460; density 10.4624 → 10.4607; p95 31 → 31.
This is implementation two after the initial five-implementation inspection.

Latest run 485 for `1dbdf99` failed compilation in
[test job 140502974584](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/45998104696/job/140502974584).
It found the duplicate `StatusPanel.ZoomSlider` declaration, a static test helper
calling the instance `Check`, and a missing test localization import. All three
are corrected together; no assertion changed. A static panel-member inventory
also confirms there are no duplicate property names. Core/GUI execution remains
pending; no issue is closed from a failed build.

The #231 follow-up excludes namespace-qualified/wildcard XML attribute selectors
from the HTML appearance proof; HTML parsing does not preserve those attribute
namespaces. The existing source-model regression now covers five contexts in
three modes (15 cases), and the successful refactor case retains the ordinary
`[lang|='sr']` dash-match selector. Static parsing, formatting and clones pass.
No local build or suite ran. Against `022121d`:
application: tokens 424,625 → 424,654; nonblank lines 56,786 → 56,789; density 7.4776 → 7.4778; p95 25 → 25.
tests: tokens 287,258 → 287,310; nonblank lines 27,461 → 27,468; density 10.4606 → 10.4598; p95 31 → 31.

The optimizer preserves author markup through lexical stages and a conservative
computed-appearance/text proof. Code cleanup folds into its latest draft Undo;
Design cleanup is deferred to Apply to retain its active DOM nodes. Apply keeps an
unnormalized captured candidate when a newer draft arrives, preserving its class
definitions. CSS/OPF transformations retain current native Code carets through the
buffer's synchronous mapping event, and map stored readings through the session.

Against `56704cc`, application syntax tokens grow from 404,708 to 423,270;
nonblank lines from 54,541 to 56,665, density 7.4203 to 7.4697 and p95 stays 25.
Tests grow from 280,247 to 286,347 tokens and 26,781 to 27,356 nonblank lines;
density is 10.4644 to 10.4674 and p95 stays 32. The feature grows overall.
Clone checks retain four source regions / 206 tokens and 578 test regions /
35,099 tokens, with no new allowed clones. No local build or suite ran.

#217's compact Home, dedicated Styles gallery and book theme sets are closed
with the recorded run 468 evidence below. Its five Core and four GUI regressions
retain identity, direct/imported formatting, library/export/history, refusals,
responsive controls, Find, dialog cancellation and stale drafts.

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
long operations; `LargeBookBudgets`/`LargeWorkBudgets` hold the large-input budgets.

Source `fff10b4361dd9561597ef86304892f0c85d16727` passed the Release build, formatting,
Core, GUI, packaging, CI policy and clone checks in
[run 468](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/45842841375/job/139989295993)
(locally at the same commit: Core 294/294, GUI 431/431). Its Windows desktop jobs never ran
because the Windows guest went offline. Delivery is recorded for descendant `84caf32`:
[run 472](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/45913807881) passed its
test job, built the Windows packages on `BP-WIN-RUNNER` (both standalone x64/x86 EXEs passed
`--verify-distribution`) and published all seven packages and four archive checksums as
[BookProof 0.3.0.472](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.472).
`VasoliClaude` closed these issues with the run 468 test job:

| Issue | Result | Implementation |
|---|---|---|
| #40 / EPUB-04, #53 / THEME-06 | Every supplied icon is placed; `ReservedIcons` is empty | `f4f220e`, `eada87c`, `509d4f9` |
| #209 | Divider sync control; navigation by viewport readings only when the reading moved | `77dbc13`, `c924c34`, `7d05e18` |
| #221 | Parser-implied elements have no source start (`DesignDocument.SourceStart`) | `6def199` |
| #222 | Repeated recovered errors grouped into counted `BookProof-error-*` reports | `59e301c` |
| #216 | View panel toggles, document context in the global status bar, window chrome on the ribbon tab row | `cbde657`–`fff10b4` |
| #223 / UI-14 | Search Everywhere over actions, text, structure, files and changes | `84bf36b`, `a4bed73`, `fe65dba` |

Runs 464–467 found three shell regressions that are now covered: AvaloniaEdit's caret
bring-into-view request scrolled the stacked Code view's outer viewer (`ReplaceCaretLineRequest`
answers it inside the editor), the primary Export command lost contrast while hovered, and the
ribbon remembered its last focused command as its Tab entry point (it now re-enters at the
selected ribbon tab). #63 (QUALITY-09, `fcb754c`) passed the same job but stays open for the
manual macOS pass in `docs/PLATFORMS.md`.

#209 was reopened after a user test of 0.3.0.472 with the #215 Kant corpus: the compared
panes scrolled independently, and the divider control sat at the top of the divider with
its hover lock unreachable. The comparison of the whole HTML against the 18-file EPUB took
about 20 s (Myers diff over 63k against 165k tokens), and every scroll cancelled the
navigation map build that synchronization waited for. Large comparison regions are now split
at common unique tokens (`ComparisonEngine.DiffTokens`, exact diff up to 4,000 tokens), and
one background map build serves every request until its inputs change. The divider control
sits in the divider's middle with Sync now, a lock that stays visible, and an options menu.
The corpus files are not committed: `GuiSuite.KantCorpus.cs` verifies their SHA-256 and runs
only when `BOOKPROOF_KANT_CORPUS` names their folder (with the old code the EPUB followed
22 s after continuous scrolling; now 0.2 s).

The earlier handoff counted 194 of 197 design issues closed before #209 was
reopened. That count is historical; use live issues for ownership and scope.
The user resumed outstanding work, including the unassigned TD-18 item.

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
THEME-06 (#53) was closed with run 468 once its reserved geometries were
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
The Linux guest runner is active; the Windows guest `bookproof-windows-vm` is offline, and
Windows jobs run on the organization runner `BP-WIN-RUNNER`, matched by the default
self-hosted/Windows/X64 labels. Self-hosted mode is the default and
uploads verified packages from the job workspace straight to GitHub Releases. Setting `BOOKPROOF_SELF_HOSTED` to `false`
selects GitHub-hosted runners, which remain subject to the account billing limit.
[Guest setup](SELF-HOSTED-RUNNERS.md) · [Checksum repair](RUNNER-MANIFEST-REPAIR.md)

New-chat prompt

> Read AGENTS.md, docs/RUNNER-HANDOFF.md, its linked checkpoint and the open
> technical-debt issues. Inspect the working tree and continue the requested phase.
> Preserve regression coverage and all feature IDs. Push each completed
> change and verify the matching GitHub Actions SHA.
