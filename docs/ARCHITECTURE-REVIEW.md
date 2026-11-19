# Architecture review

Domain components have stronger ownership than the desktop shell.
StudioWindow still coordinates multiple lifecycles across partials.

| Area | Current boundary |
|---|---|
| Storage | Immutable source, scan and resource bytes. Cancellable archive reads and atomic writes. Separate archive IO, manifest and recovery. |
| Editing | Sessions own draft versions and transactions. Native edits invalidate document revisions. Content stamps guard replacing committed books. Apply parses a private book on a worker and retains newer drafts. BookStyles owns named style identity and created style classes. |
| Analysis | Privately owned worker inputs, cancellation and stale-result guards. Shared XML indexing, UTF-16 coordinates and patch application. Live validation skips inventory rows. |
| UI | A command binding owns execution and availability. Pane headers share their renderer lifetime. Document tabs retain their UI controls across refreshes and reordering. The PDF pane uses the project viewport state. File writes share lock and completion handling. |
| Appearance | Themes own the primary workspace and Inspector metrics. Native Design uses canonical CSS properties. Comparison decoration remains in the view. |
| Diagnostics | Localized finding details use the same resource templates as invariant JSON fields. Crash reporting retains application-directory and user-data fallback paths. |

## Measurements

| Application metric | Original `9c505b3` | Target baseline `b83bfb6` | Current |
|---|---:|---:|---:|
| Syntax tokens | 162,485 | 216,843 | 221,032 |
| C# syntax tokens | 159,342 | 185,423 | 187,965 |
| Nonblank source/data lines | 10,537 | 29,038 | 29,571 |
| Tokens per nonblank line | 15.42 | 7.47 | 7.47 |
| 95th percentile tokens per code line | 46 | 24 | 23 |
| Code lines above 40 tokens | 769 | 177 | 176 |

The size target is at most 173,474 syntax tokens, 20% below the
`b83bfb6` measurement. Compared with `f51757a`, this pass removed 63
C# tokens and added 197 AXAML tokens. The total increased by 134 tokens
and 17 nonblank lines. Rerun `python3 scripts/measure_codebase.py --baseline f51757a`
to reproduce the pass comparison.
[CLEANUP.md](CLEANUP.md)

The remaining risks include owner-thread DOM capture, native PDF
cancellation, live DOM and workspace compatibility APIs, and coordination
across the desktop shell. [Debt register](../TECHNICAL-DEBT.md) ·
[Verification](design/LOOP-STATUS.md)
