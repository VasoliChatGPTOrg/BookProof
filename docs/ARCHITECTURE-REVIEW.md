# Architecture review

Domain components have stronger ownership than the desktop shell.
StudioWindow still coordinates multiple lifecycles across partials.

| Area | Current boundary |
|---|---|
| Storage | Immutable source, scan and resource bytes. Cancellable archive reads and atomic writes. Separate archive IO, manifest and recovery. |
| Editing | Sessions own draft versions and transactions. Native edits invalidate document revisions. Content stamps guard replacing committed books. Apply parses a private book on a worker and retains newer drafts. BookStyles owns named style identity and created style classes. |
| Analysis | Privately owned worker inputs, cancellation and stale-result guards. Shared XML indexing, UTF-16 coordinates and patch application. Live validation skips inventory rows. |
| UI | A command binding owns execution and availability; startup verification checks every catalog entry and placed command control. Workspace tabs are selected by identity, not position. Pane headers share their renderer lifetime. Document tabs retain their UI controls across refreshes and reordering. The PDF pane uses the project viewport state. File writes share lock and completion handling. |
| Appearance | Themes own the primary workspace and Inspector metrics. Native Design uses canonical CSS properties. Comparison decoration remains in the view. |
| Diagnostics | Localized finding details use the same resource templates as invariant JSON fields. Crash reporting retains application-directory and user-data fallback paths. |
| State | ReviewProject replaces books, scan, profile, options, mapping, rectangles, verifications, review state and workspace only at construction or through EditingSession, and every edit advances the session version. The validation profile is immutable. Book DOMs stay readable live trees; all edits go through `ContentDocument.Edit` or session transactions, and any native mutation is observed through the document mutation version before Dirty or serialization is read. WorkspaceState is the deliberately mutable runtime UI state; saving captures a normalized copy synchronously, so later edits cannot change a save in progress. |
| Organization | Core folders group files by responsibility inside one `BookProof.Core` domain namespace; only Markup and Localization have their own. This is deliberate: namespaces do not change accessibility, `Book` declares its editing members in the Editing folder, and the desktop would import every folder namespace again. Long Core routines are split into completion, layout, comparison, reference, replacement, location and restore phases. |

## Measurements

| Application metric | Original `9c505b3` | Target baseline `b83bfb6` | Current |
|---|---:|---:|---:|
| Syntax tokens | 162,485 | 216,843 | 226,083 |
| C# syntax tokens | 159,342 | 185,423 | 190,199 |
| Nonblank source/data lines | 10,537 | 29,038 | 30,323 |
| Tokens per nonblank line | 15.42 | 7.47 | 7.47 |
| 95th percentile tokens per code line | 46 | 24 | 23 |
| Code lines above 40 tokens | 769 | 177 | 170 |

The size target is at most 173,474 syntax tokens, 20% below the
`b83bfb6` measurement. Compared with `8e6b107`, typed tab identities,
confirmation choices, command placement verification, PDF request
cancellation, session-owned PDF annotations, options, review state and scan
replacement, session-owned books and profile, named language tag rules,
the split language dialog and seven split Core routines added 2,491 C# and
19 resource tokens, 2,510 in total, and 421 nonblank lines. Rerun
`python3 scripts/measure_codebase.py --baseline 8e6b107` to reproduce the
pass comparison.
[CLEANUP.md](CLEANUP.md)

Owner-thread DOM serialization and the uninterruptible native PDF render
are deliberate boundaries. The remaining risks include live DOM and
workspace compatibility APIs and coordination across the desktop shell. [Debt register](../TECHNICAL-DEBT.md) ·
[Verification](design/LOOP-STATUS.md)
