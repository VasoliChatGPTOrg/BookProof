# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 188 of 196 design issues are closed in GitHub. Checkpoints 161 and 171 are recorded; run 445 reconciles the owned results at checkpoint 181. The next checkpoint is 191. GitHub owns stable IDs, area labels and completion evidence. |
| Verified source | `cc2f257811a22cd520e06d1f616d3ff23a25b017` |
| Compiler | SDK 11.0.100, C# 15, net10.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 288 Core and 419 GUI checks, four packaging checks, 47 CI policy checks, formatting and both clone checks passed in run 445 |
| Repetition signals | Run 445 application scope: 383,757 syntax tokens, 51,472 nonblank lines, density 7.4556 and p95 25. Baseline `5c2a070`: 229,956 tokens / 30,946 nonblank lines / p95 23; the feature range grows by 66.88% in tokens and 20,526 nonblank lines. Tests: 266,490 tokens / 25,601 nonblank lines / density 10.4094 / p95 31. Four source regions retain 206 clone tokens; the separate shrink-only test list has 585 regions / 35,452 tokens. |
| Other checks | Formatter, typed resources, runner parser, actionlint, icons and feature checklist passed |
| Distribution | All seven packages and four archive checksums are published as 0.3.0.445. The isolated Windows x64 single-file EXE passed `--verify-distribution` in run 445. |
| Earlier CI evidence | [Run 44631463637](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44631463637) passed build, formatter, Core, GUI, packaging, CI policy and clone checks for `698359b`, and its seven packages went to the published [BookProof 0.3.0.303](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.303) release. Run 296 had its release draft refused once with HTTP 403 "Resource not accessible by integration", so delivery is recorded per run. [Run 44538790765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44538790765) passed build, formatter, Core, GUI, packaging and CI policy tests on the Linux guest for `913b084`, the first green commit after the package update; its seven packages went straight to the published [BookProof 0.3.0.253](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.253) release. [Run 44460148398](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44460148398) passed build, Core, GUI, packaging and CI policy tests on the Linux guest for `f31aefd`. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020) passed tests and seven distribution jobs on the VMware guests for `f51757a`. [Run for `42d7cfb`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44442150592) is separate. |
| Current verification | [Run 445, test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136802120991) passed all checks for `cc2f257`. All eight owned issues are closed with that descendant evidence. [BookProof 0.3.0.445](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.445) publishes all seven packages and four checksums, including the [Windows x64 EXE](https://github.com/VasoliChatGPTOrg/BookProof/releases/download/build-0.3.0.445/BookProof-0.3.0.445-win-x64.exe). |
| Current authoring batch | #217 (`df47678`) is closed with the existing run 468 test job for descendant `fff10b4`; no older Actions run was inspected. #220 (`30c3d4b`) and #203 / TD-18 await GitHub evidence. TD-18 gives permanent controls constructor-owned panels (including the PDF inspector follow-up) and removes all 51 Studio late-initializer declarations with existing GUI tests unchanged. Static parsing, control names, formatting and clone checks pass. Application tokens 423,270 → 424,243; nonblank lines 56,665 → 56,766; density 7.4697 → 7.4735; p95 remains 25. Tests and clone counts are unchanged. The next fix #230 conservatively indexes wide-encoded XML resources and adds one Core regression across ten cases; its GitHub execution is pending. #231 compares XML names with the HTML proof before normalization/refactor suggestions and adds one Core regression across all modes. Run 481 found a byte-type inference error in #230, fixed in `00727cd`; Core/GUI were skipped there. #203 also finishes PDF-inspector ownership. #232 retains uncertain foreign encodings and adds one Core regression; #233 bounds optimizer tracking across book replacement and adds one GUI regression. These are the first two implementations of the next batch. Passing descendant evidence remains pending; inspect only the latest main/push run. |
| Feature batch | REVIEW-10 (#37) retains stable review decisions across unrelated edits and invalidates changed content. #208 presents whole books in Compare while Edit retains resource tabs. Their new and existing regressions pass in run 445, including caret/focus/editor identity and strict viewport alignment. Other runner ownership remains on each issue. |
| Accessibility batch | THEME-10 (#54), THEME-11 (#55), QUALITY-01 (#57) and SAVE-09 (#52) are closed with run 368 evidence. THEME-06 (#53) is assigned to `VasoliClaude`; its remaining Text inspector command geometry depends on EPUB-04 (#40). |
| Quality review | The [monthly quality workflow](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44808175054) passed for checkpoints 161/171. The open [November review](https://github.com/VasoliChatGPTOrg/BookProof/issues/202) remains the checklist for the broader audit. |

The main Inspector uses themed spacing, margins and CSS preview sizing.
The docking regression verifies these dimensions in the main and floating
windows. PDF consumers and archive tests use immutable `PdfContent`.
Persistence checks still cover input mutation, a later PDF replacement
during saving, and reopening workspaces with and without a PDF.

TD-02 is addressed: workspace tabs are selected by identity, confirmation
prompts return typed choices, and window construction verifies that every
catalog entry and placed command control has a handler, with placeholders
for unimplemented features listed once as pending placements. TD-04 is
addressed: in-flight PDF page requests cancel when their source retires, and
the remaining owner-thread serialization, native render and atomic write
boundaries are deliberate. TD-09 is reduced further: the session owns every
PDF rectangle, verification, calibration, page offset, comparison option
and review-state change, and replaces the scan and moves its page. TD-14 is
addressed: language tags are read through named BCP 47 subtag rules, the
language dialog constructor is split by responsibility, and source
completion, source layout, semantic comparison, HTML reference lookup,
replacement preview, design location mapping and workspace restore are split
into named phases. The single Core namespace is a recorded decision. TD-09
also routes book and validation profile replacement through the session, and
validation results record whether they audited an original instead of
holding the live books. TD-09 is addressed: the validation profile is
immutable, the project workspace is session-owned, DOM edits are observed
through the mutation version and workspace saves capture a normalized copy.
TD-12 is accepted as resolved by the owner; a person reviews visual parity
with M08 later. TD-01 is resolved: file writes, the displayed scan, source
column and linked split sizing, the replacement preview, PDF zoom
(`PdfZoom`), dock drop targets and floating tool windows
(`DockDropTargets`, `FloatingToolWindow`), synchronization planning
(`SyncPlanner`), file command availability (`FileCommandRules`), Find
results (`FindResults`) and the Code context menu (`SourceContextMenu`) have
owners outside the window, Core keeps buffers, drafts and history in separate
session parts, and the window only coordinates them with no method above 66
nonblank lines. [Run 44550661818](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44550661818)
passed build, formatter, Core, GUI, packaging and CI policy tests for
`d91f737`; its release draft was refused with HTTP 403, so delivery of that
build is recorded separately. TD-16 is resolved: pickers,
writers, confirmation choices, editor dialogs and appearance settings come
from the composition root, the window has no override delegates, and
[run 44548215885](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44548215885)
passed the test job for `e472f30`. PDFtoImage stays on 5.2.1 because later releases move to
SkiaSharp 4 while Avalonia 12.1 uses SkiaSharp 3.119; a CI check keeps every
SkiaSharp package in the desktop restore on one native release.

TD-13 and TD-17 are resolved: styled properties are generated from
attributed partial properties, a CI clone check rejects new duplicated blocks
in `src` with a list of existing ones that may only shrink, commands keep one
catalog definition including their tone, source edits revalidate through
`SourceSnapshot`, and dialog headings and explanations come from shared
factories. The architecture review lists every owner.
[Run 44628636414](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44628636414)
passed the test job for the generator at `e01d2ab`.

TD-07 is addressed: dialog, PDF, panel, dock, workspace and preview
geometry lives in StudioLayout, and skin-role regressions cover dialogs,
PDF controls, Find, the code surface, icons and the command palette.
TD-15 is addressed by the successful VMware build and native distribution
check. Technical debt is tracked in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200); see also the
[architecture review](../ARCHITECTURE-REVIEW.md) and
[runner handoff](../RUNNER-HANDOFF.md).

TD-19, TD-20, TD-21 and TD-22 are resolved with run 445 evidence: one command
failure policy reports unexpected failures, Linked Split has one axis constructor,
restore/source/search phases have explicit owners, and recurring GUI arrangements
share fixtures. The clone check covers source and tests separately, with lists
that may only shrink. Isolated TD-22 keeps all named cases and assertions and
leaves application source unchanged.
