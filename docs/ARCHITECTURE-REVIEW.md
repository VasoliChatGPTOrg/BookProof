# Architecture review

Domain components have stronger ownership than the desktop shell.
StudioWindow still coordinates multiple lifecycles across partials.

| Area | Current boundary |
|---|---|
| Storage | Immutable source, scan and resource bytes. Cancellable archive reads and atomic writes. Separate archive IO, manifest and recovery. |
| Editing | Sessions own draft versions and transactions. Native edits invalidate document revisions. Content stamps guard replacing committed books. Apply parses a private book on a worker and retains newer drafts. |
| Analysis | Privately owned worker inputs, cancellation and stale-result guards. Shared exact XML indexing and patch application. |
| UI | A command binding owns execution and availability. Pane headers share their renderer lifetime. Document tabs retain their UI controls across refreshes and reordering. The PDF pane uses the project viewport state. File writes share lock and completion handling. |
| Appearance | Themes own the primary workspace metrics. Native Design uses canonical CSS properties. Comparison decoration remains in the view. |
| Diagnostics | Localized findings preserve invariant JSON fields. Crash reporting retains application-directory and user-data fallback paths. |

## Measurements

| Application metric | Original `9c505b3` | Prior `be26f36` | Current |
|---|---:|---:|---:|
| Syntax tokens | 162,485 | 212,012 | 211,975 |
| C# syntax tokens | 159,342 | 183,214 | 183,177 |
| Nonblank source/data lines | 10,537 | 28,340 | 28,345 |
| 95th percentile tokens per code line | 46 | 24 | 24 |
| Code lines above 40 tokens | 769 | 190 | 188 |

This pass changed the C# count by -37 tokens. The full count
fell by 37 with resources and markup included. The 129,988 target remains
open. Rerun `python3 scripts/measure_codebase.py --baseline be26f36`.
[CLEANUP.md](CLEANUP.md)

The remaining risks include owner-thread DOM capture, native PDF
cancellation, live DOM and workspace compatibility APIs, and coordination
across the desktop shell. [Debt register](../TECHNICAL-DEBT.md) ·
[Verification](design/LOOP-STATUS.md)
