# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | At the GitHub migration, 132 of 192 design tasks were complete. GitHub [verified all 192 parent links](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44548785395/job/135646523773). The [epics](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+label%3Aepic) track live progress. Next checkpoint 141. |
| Verified source | `698359b` |
| Compiler | SDK 11.0.100, C# 15, net10.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 153 Core and 262 GUI checks, four packaging and 32 CI policy, measurement, style and clone checks passed, and the clone check found only the listed blocks |
| Other checks | Formatter, typed resources, runner parser, actionlint, icons and feature checklist passed |
| Distribution | The isolated Windows x64 single-file EXE passed `--verify-distribution` on the Windows guest at `f51757a`. |
| GitHub Actions | [Run 44631463637](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44631463637) passed build, formatter, Core, GUI, packaging, CI policy and clone checks for `698359b`, and its seven packages went to the published [BookProof 0.3.0.303](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.303) release. Run 296 had its release draft refused once with HTTP 403 "Resource not accessible by integration", so delivery is recorded per run. [Run 44538790765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44538790765) passed build, formatter, Core, GUI, packaging and CI policy tests on the Linux guest for `913b084`, the first green commit after the package update; its seven packages went straight to the published [BookProof 0.3.0.253](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.253) release. [Run 44460148398](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44460148398) passed build, Core, GUI, packaging and CI policy tests on the Linux guest for `f31aefd`. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020) passed tests and seven distribution jobs on the VMware guests for `f51757a`. [Run for `42d7cfb`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44442150592) is separate. |
| Feature batch | The editor-first workspace is complete. [UI-13, implementation and passing CI](https://github.com/VasoliChatGPTOrg/BookProof/issues/3) |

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
