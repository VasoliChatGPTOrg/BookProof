# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 160 of 192 design tasks are closed with verification evidence. Checkpoint 151 is reconciled; the next checkpoint is 161. GitHub owns stable IDs, area labels and completion evidence. |
| Verified source | `afb579f0cad507bc7325fe50d68fd50c143d3841` |
| Compiler | SDK 11.0.100, C# 15, net10.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 215 Core and 337 GUI checks, four packaging checks, 43 CI policy checks, formatting and the clone check passed |
| Repetition signals | Run 379 application scope: 307,149 syntax tokens, 41,483 nonblank lines, 7.40 tokens per nonblank line and p95 25 tokens per line. Baseline `5c2a070`: 229,956 tokens, 30,946 nonblank lines and p95 23. This feature/localization range grew 33.57% in tokens and 10,537 nonblank lines, including complete English/Serbian catalogs. Four existing clones retain 206 tokens; no new blocks. |
| Other checks | Formatter, typed resources, runner parser, actionlint, icons and feature checklist passed |
| Distribution | The isolated Windows x64 single-file EXE passed `--verify-distribution` on the Windows guest at `f51757a`. |
| Earlier CI evidence | [Run 44631463637](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44631463637) passed build, formatter, Core, GUI, packaging, CI policy and clone checks for `698359b`, and its seven packages went to the published [BookProof 0.3.0.303](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.303) release. Run 296 had its release draft refused once with HTTP 403 "Resource not accessible by integration", so delivery is recorded per run. [Run 44538790765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44538790765) passed build, formatter, Core, GUI, packaging and CI policy tests on the Linux guest for `913b084`, the first green commit after the package update; its seven packages went straight to the published [BookProof 0.3.0.253](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.253) release. [Run 44460148398](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44460148398) passed build, Core, GUI, packaging and CI policy tests on the Linux guest for `f31aefd`. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020) passed tests and seven distribution jobs on the VMware guests for `f51757a`. [Run for `42d7cfb`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44442150592) is separate. |
| Current verification | [Run 379, test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44760113082/job/136372156325) passed all checks for `afb579f`. All seven packages and four archive checksums are published in [BookProof 0.3.0.379](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.379), including the [Windows x64 EXE](https://github.com/VasoliChatGPTOrg/BookProof/releases/download/build-0.3.0.379/BookProof-0.3.0.379-win-x64.exe). |
| Feature batch | EDIT-11 (#22) and EDIT-12 (#23) are verified at `afb579f` and closed by `VasoliChatGPT`. EDIT-13 (#24, `91c24a2`), EDIT-15 (#25, `7e0b0a9`) and EDIT-16 (#26, `8a59d52`) and EDIT-17 (#27) are implemented by `VasoliChatGPT` and await verification. [SAVE-09 #52](https://github.com/VasoliChatGPTOrg/BookProof/issues/52) (crash recovery with explicit version selection) is implemented by `VasoliClaude` at `335e6f4` and awaits verification. |
| Accessibility batch | THEME-12, QUALITY-03, QUALITY-04 and QUALITY-05 remain closed with run 354 evidence. [THEME-06 #53](https://github.com/VasoliChatGPTOrg/BookProof/issues/53), [THEME-10 #54](https://github.com/VasoliChatGPTOrg/BookProof/issues/54), [THEME-11 #55](https://github.com/VasoliChatGPTOrg/BookProof/issues/55) and [QUALITY-01 #57](https://github.com/VasoliChatGPTOrg/BookProof/issues/57) were reopened by `VasoliClaude`: their regressions covered less than the requirement (reopening comments list each gap). `f319413`, `41f2ab0` and `b23783b` add the missing checks: contact sheets in CI and OS contrast changes, contrast on dialogs, floating windows, PDF 3-way, menus, tooltips, pointer/pressed states, difference runs and the caret, keyboard reach of every panel, ribbon/document tab switching and menu keyboard use. THEME-06 stays open until EPUB-04, EDIT-13 and EDIT-16 connect the seven reserved geometries. |
| Quality review | The [monthly quality workflow](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44720668102) was dispatched for checkpoint 151. The open [November review](https://github.com/VasoliChatGPTOrg/BookProof/issues/202) remains the checklist for the broader audit. |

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
