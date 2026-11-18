# Architecture review

Domain components have stronger ownership than the desktop shell.
StudioWindow still coordinates multiple lifecycles across partials.

| Area | Current boundary |
|---|---|
| Storage | Immutable source, scan and resource bytes. Cancellable archive reads and atomic writes. Separate archive IO, manifest and recovery. |
| Editing | Sessions own draft versions and transactions. Snapshots share bytes, restore without recompression, and retain independent valid or invalid drafts. |
| Analysis | Privately owned worker inputs, cancellation and stale-result guards. Shared exact XML indexing and patch application. |
| UI | Shared router and shortcut catalog. Panels retain typed controls. Rendered documents own their model and draft revision. |
| Appearance | Themes own the primary workspace metrics. Native Design uses canonical CSS properties. Comparison decoration remains in the view. |
| Diagnostics | Localized findings preserve invariant JSON fields. Crash reporting retains application-directory and user-data fallback paths. |

## Measurements

| Application metric | Original `9c505b3` | Audit `0b0510e` | Current |
|---|---:|---:|---:|
| Syntax tokens | 162,485 | 195,769 | 209,769 |
| Nonblank source/data lines | 10,537 | 26,195 | 28,043 |
| 95th percentile tokens per code line | 46 | 24 | 24 |
| Code lines above 40 tokens | 769 | 235 | 224 |

The total is 29.10% above the original baseline. The reduction goal
requires at most 129,988 tokens. Localized accessors and themes add measured
source/data even where they centralize duplicated rules. Measure again with
`python3 scripts/measure_codebase.py --baseline 9c505b3`.
[CLEANUP.md](CLEANUP.md)

The main open risks are synchronous live DOM capture, live DOM and DTO
compatibility APIs, and command and view orchestration across the shell.
[Debt register](../TECHNICAL-DEBT.md) · [Verification](design/LOOP-STATUS.md)
