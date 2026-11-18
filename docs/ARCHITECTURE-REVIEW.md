# Architecture review

Domain components have stronger ownership than the desktop shell.
StudioWindow still coordinates multiple lifecycles across partials.

| Area | Current boundary |
|---|---|
| Storage | Immutable source, scan and resource bytes. Cancellable archive reads and atomic writes. Separate archive IO, manifest and recovery. |
| Editing | Sessions own draft versions and transactions. Native tree changes invalidate document revisions. Snapshots reuse unchanged encoded markup and retain independent valid or invalid drafts. |
| Analysis | Privately owned worker inputs, cancellation and stale-result guards. Shared exact XML indexing and patch application. |
| UI | Shared router and shortcut catalog. Panels retain typed controls. Rendered documents own their model and draft revision. Each book pane owns its Code and Design scrolling. File writes share lock and completion handling. |
| Appearance | Themes own the primary workspace metrics. Native Design uses canonical CSS properties. Comparison decoration remains in the view. |
| Diagnostics | Localized findings preserve invariant JSON fields. Crash reporting retains application-directory and user-data fallback paths. |

## Measurements

| Application metric | Original `9c505b3` | Prior `0d5a014` | Current |
|---|---:|---:|---:|
| Syntax tokens | 162,485 | 209,769 | 210,050 |
| C# syntax tokens | 159,342 | 183,203 | 182,972 |
| Nonblank source/data lines | 10,537 | 28,043 | 28,099 |
| 95th percentile tokens per code line | 46 | 24 | 24 |
| Code lines above 40 tokens | 769 | 224 | 198 |

This pass changes the C# count by -231 tokens and the full count by
+281 tokens. The full count includes theme resources, localized messages
and generated getters. Line wrapping reduces density without changing token
count. The total is 29.27% above the original baseline and the 129,988
target remains open. Rerun `python3 scripts/measure_codebase.py --baseline 0d5a014`.
[CLEANUP.md](CLEANUP.md)

The main open risks are first-time DOM serialization, live DOM and DTO
compatibility APIs, and command and view orchestration across the shell.
[Debt register](../TECHNICAL-DEBT.md) · [Verification](design/LOOP-STATUS.md)
