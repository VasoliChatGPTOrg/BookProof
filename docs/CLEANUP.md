# Refactor evidence

Baseline: `9c505b3`, after checkpoint 131. Reproduce measurements with
`python3 scripts/measure_codebase.py --baseline 9c505b3`.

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

Next: refactor fixtures and split monolithic test programs by concern without
changing src. Record the application boundary commit/tree, retain case order and
assertions, then compare complete passing case lists and rerun the suite.
