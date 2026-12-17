# Refactor evidence

This is the historical byte-based report. The current primary syntax-token method,
original-start comparison and style policy are in the [architecture review](ARCHITECTURE-REVIEW.md).

Baseline: `9c505b3`, after checkpoint 131. Reproduce measurements with
`dotnet run --project tools/BookProof.CodeMetrics -c Release -- report --baseline 9c505b3`.

## Application and documentation

- Shared SourceText owns exact CR/LF/CRLF line indexing and non-resolving XML
  readers, replacing independent implementations in navigation, search, language,
  structure, cleanup, formatting, source validation and Design mapping.
- OutputFile owns staging, flushing, destination revalidation, atomic replacement,
  cleanup and protected-input alias resolution for project/EPUB/report writes.
  Format-specific validation and captured input identities remain at call sites.
- SourceSelection centralizes directional selection and mapped replacement. Source
  navigation/structural/completion operations share stale-owner checks. Code caret
  and selection events use one handler.
- StudioDialog shares namescope/accessibility registration, cancellation and paired
  fields across nine dialogs. Existing named controls and layout spacing remain.
- Twenty-eight feature-level partials were folded into concern-based source,
  document, file, PDF, view and workspace modules. All code remains under src.
- Current guides replace per-feature narratives and retired-interface instructions.
  Full requirements, all 191 checkbox IDs, concise completion evidence, mockups,
  captures, packaging, runner setup/repair and crash guidance remain.

| Handwritten application metric | Before | After |
|---|---:|---:|
| C#/AXAML files | 133 | 109 |
| Nonblank lines | 10,537 | 10,402 |
| UTF-8 bytes | 789,923 | 780,969 |

This is **1.13% fewer application bytes**, not the aspirational 30%. The existing
implementation was already dense; no large unused implementation layer was found.
Removing tested behavior or compressing formatting to reach a quota was rejected.
Generated/binary Assets and bin/obj are excluded consistently; source was not moved
out of scope. Documentation under docs fell from 74 files/377,244 bytes to roughly
half that size; the measurement script includes subsequent handoff/evidence updates.
README and AGENTS were also shortened outside that docs-only metric.

Before any test refactor: clean Release build; all 127 core, 218 native GUI,
4 packaging and 7 CI policy checks passed. Runner manifest/parser, actionlint,
92-icon generation, full checkbox freshness and local Markdown link checks passed.
Logs: `/workspace/work/bookproof-implementation/refactor-app-{build-final,core-final,gui-final}.log`.

## Separate test phase

Application boundary: commit `671cc85`, src tree
`3cd42c597060ea358f727245e17da687375c443a`. The test phase changes no src files.

CoreSuite and GuiSuite replace the monolithic programs with concern-based partials
and small entry points. Shared fixtures cover sample loading, window startup,
sequential command pumping, named control lookup, byte snapshots and key strokes.
No assertions/cases were removed. Both complete PASS lists match the pre-test-refactor
lists in name and order: 127 core and 218 GUI. Original Check call counts also match.

| Test source metric | Before | After |
|---|---:|---:|
| Nonwhitespace characters | 593,235 | 564,573 |
| Nonblank lines | 5,180 | 5,344 |
| UTF-8 bytes | 633,894 | 643,715 |

Test source has 4.83% fewer nonwhitespace characters from removing repeated plumbing.
Readable class/method indentation and module boundaries increase physical bytes by
1.55%; this is reported rather than hidden through minification. All measurements
use the same file scope, including C#, Python and PowerShell tests.

After the separate test refactor: zero-warning Release build; 127 core, 218 GUI,
4 packaging, 7 CI policy checks, runner manifest/parser, actionlint, icons and
checklist checks pass. Logs: `refactor-tests-{build,core,gui}.log` in the same log
folder. Local Markdown links resolve. GitHub run `43991835122` for the application
boundary failed prepare with zero steps; downstream jobs were skipped. Local test
results are not presented as remote CI success.
