# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | At the GitHub migration, 132 of 192 design tasks were complete. GitHub [verified all 192 parent links](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44548785395/job/135646523773). The [epics](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+label%3Aepic) track live progress. Next checkpoint 141. |
| Verified source | `913b084` |
| Compiler | SDK 11.0.100, C# 15, net10.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 147 Core, 250 GUI, four packaging and 27 CI policy, measurement and style checks passed |
| Other checks | Formatter, typed resources, runner parser, actionlint, icons and feature checklist passed |
| Distribution | The isolated Windows x64 single-file EXE passed `--verify-distribution` on the Windows guest at `f51757a`. |
| GitHub Actions | [Run 44538790765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44538790765) passed build, formatter, Core, GUI, packaging and CI policy tests on the Linux guest for `913b084`, the first green commit after the package update; its seven packages went straight to the published [BookProof 0.3.0.253](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.253) release. [Run 44460148398](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44460148398) passed build, Core, GUI, packaging and CI policy tests on the Linux guest for `f31aefd`. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020) passed tests and seven distribution jobs on the VMware guests for `f51757a`. [Run for `42d7cfb`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44442150592) is separate. |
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
with M08 later. TD-01 is reduced: file writes, the displayed scan, source
column and linked split sizing and the replacement preview have owners outside
the window, and no window method exceeds 81 nonblank lines. TD-16 is resolved: pickers,
writers, confirmation choices, editor dialogs and appearance settings come
from the composition root, the window has no override delegates, and
[run 44548215885](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44548215885)
passed the test job for `e472f30`. PDFtoImage stays on 5.2.1 because later releases move to
SkiaSharp 4 while Avalonia 12.1 uses SkiaSharp 3.119; a CI check keeps every
SkiaSharp package in the desktop restore on one native release.

TD-07 is addressed: dialog, PDF, panel, dock, workspace and preview
geometry lives in StudioLayout, and skin-role regressions cover dialogs,
PDF controls, Find, the code surface, icons and the command palette.
TD-15 is addressed by the successful VMware build and native distribution
check. TD-07 and TD-09 retain other findings. See the
[debt register](../../TECHNICAL-DEBT.md),
[architecture review](../ARCHITECTURE-REVIEW.md) and
[runner handoff](../RUNNER-HANDOFF.md).
