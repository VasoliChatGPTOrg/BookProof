# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 147 of 192 design tasks are verified. Checkpoint 141 is reconciled; the next checkpoint is 151. At migration, 132 were complete and GitHub [verified all 192 parent links](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44548785395/job/135646523773). The [epics](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+label%3Aepic) track live progress. |
| Verified source | `71a7459` |
| Compiler | SDK 11.0.100, C# 15, net10.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 183 Core and 292 GUI checks, four packaging checks, 36 CI policy checks, formatting and the clone check passed |
| Repetition signals | Run 322 application scope has 231,167 syntax tokens and 31,192 nonblank lines, or 7.41 tokens per nonblank line. The CI baseline `5c2a070` has 229,956 tokens and 30,946 nonblank lines; this combined feature/refactor range grew 0.53% in tokens. The four listed clones retain 206 tokens, with no new blocks. |
| Other checks | Formatter, typed resources, runner parser, actionlint, icons and feature checklist passed |
| Distribution | The isolated Windows x64 single-file EXE passed `--verify-distribution` on the Windows guest at `f51757a`. |
| Earlier CI evidence | [Run 44631463637](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44631463637) passed build, formatter, Core, GUI, packaging, CI policy and clone checks for `698359b`, and its seven packages went to the published [BookProof 0.3.0.303](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.303) release. Run 296 had its release draft refused once with HTTP 403 "Resource not accessible by integration", so delivery is recorded per run. [Run 44538790765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44538790765) passed build, formatter, Core, GUI, packaging and CI policy tests on the Linux guest for `913b084`, the first green commit after the package update; its seven packages went straight to the published [BookProof 0.3.0.253](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.253) release. [Run 44460148398](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44460148398) passed build, Core, GUI, packaging and CI policy tests on the Linux guest for `f31aefd`. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020) passed tests and seven distribution jobs on the VMware guests for `f51757a`. [Run for `42d7cfb`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44442150592) is separate. |
| Current verification | [Run 332, test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44661213826/job/136040026641) passed all checks for `71a7459`; all seven packages and archive checksums are published in [BookProof 0.3.0.332](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.332), including the [Windows x64 EXE](https://github.com/VasoliChatGPTOrg/BookProof/releases/download/build-0.3.0.332/BookProof-0.3.0.332-win-x64.exe). |
| Feature batch | Design editing, lazy paragraph controls, textual resource drafts and mixed inline formatting are verified through [FLOW-10](https://github.com/VasoliChatGPTOrg/BookProof/issues/12), [CODE-09](https://github.com/VasoliChatGPTOrg/BookProof/issues/13) and [EDIT-02](https://github.com/VasoliChatGPTOrg/BookProof/issues/14). [EDIT-04](https://github.com/VasoliChatGPTOrg/BookProof/issues/15) is also verified. [EDIT-05](https://github.com/VasoliChatGPTOrg/BookProof/issues/16) is verified at `2916c6c`. [EDIT-06](https://github.com/VasoliChatGPTOrg/BookProof/issues/17) and [EDIT-07](https://github.com/VasoliChatGPTOrg/BookProof/issues/18) are verified at `71a7459`; EDIT-08 is implemented at `13333ff`; all six Core/four GUI checks pass in run 349, with whole-job verification pending. EDIT-09 is implemented with seven Core/four GUI regressions and awaits GitHub verification. |
| Pending accessibility batch | Accessibility and appearance batch, implemented and awaiting one green test job before the issues are closed: [THEME-11](https://github.com/VasoliChatGPTOrg/BookProof/issues/55), [THEME-12](https://github.com/VasoliChatGPTOrg/BookProof/issues/56), [THEME-06](https://github.com/VasoliChatGPTOrg/BookProof/issues/53), [QUALITY-03](https://github.com/VasoliChatGPTOrg/BookProof/issues/58), [QUALITY-04](https://github.com/VasoliChatGPTOrg/BookProof/issues/59), [QUALITY-01](https://github.com/VasoliChatGPTOrg/BookProof/issues/57), [QUALITY-05](https://github.com/VasoliChatGPTOrg/BookProof/issues/60) (platform shortcuts and the Serbian interface) and [THEME-10](https://github.com/VasoliChatGPTOrg/BookProof/issues/54) (OS high contrast, icon sizes and scales). Runs 333–344 failed on build, formatting or new GUI checks and each failure was corrected; `d8be114` contains every fix. Next: read that run, fix any remaining GUI failure, record the SHA, run and test job on each issue, then continue with SAVE-09 (#52). |
| Quality review | The [monthly review workflow](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44649339341) was dispatched at this checkpoint. The open [November review](https://github.com/VasoliChatGPTOrg/BookProof/issues/202) remains the checklist for the broader audit. |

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
