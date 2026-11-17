# Architecture review and debt round 2

Baseline: `949257d`. The original review judged domain boundaries stronger than
UI ownership, with moderate overall health (approximately 6/10 by engineering
judgment). Its historical assessment remains in that commit. This follow-up
records implemented changes and remaining debt without completing backlog feature IDs.
**The requested 20% application-code reduction has not been achieved.**
New operation owners, immutable analysis inputs and history accounting add code;
removing retired docking paths, repeated XML indexing and command wrappers does
not offset that addition. No feature removal, minification or source relocation
is counted as a reduction.

## Implemented changes

| Area | Result |
|---|---|
| Analysis ownership | `ReviewAnalysis` owns content/profile caches, serializes workers and rejects superseded results. Comparison and validation run over private snapshots. View-only refreshes reuse published results. |
| Transaction history | Undo and Redo share a 64-entry/128 MiB resource budget. Unchanged resources share private arrays. The nearest snapshot is retained even if it alone exceeds the byte budget; the UI explains retention and trimming. |
| Mutation notifications | Session buffers are exposed through a read view. Direct draft changes notify the session; clean acceptance suppresses redundant notifications. Detached buffers are unsubscribed. Resource writes and explicitly dirty documents carry revisions. |
| Stale transactions | Undo, style changes and corrections reject stale publication. Applying drafts retains edits typed after staging. Snapshot restore preserves metadata, import warnings and source identity without reopening standalone HTML assets from disk. |
| Commands | A router owns registrations, availability checks, execution gating and keyboard resolution. Search metadata has one catalog; startup verifies that every catalog item has a handler. Main, source and floating-window shortcuts use the shared resolver. |
| Search and navigation | `DocumentSearch` captures search inputs outside the view. Independent latest-operation owners cancel obsolete work; late cleanup cannot cancel a newer request. Split preview exposes its completion task and cancels on retirement. |
| Input replacement | Nested input leases preserve originally disabled controls and overlapping locks. Book/project replacement disables obsolete editors while the model and views are replaced. |
| Exact source indexing | Language, structure, folding, navigation and Design range mapping share `SourceXml`. It preserves UTF-16 offsets, CRLF, namespaces, quoted attributes and empty-element boundaries. Tolerant completion remains separate. |
| Dense rules | Inspection runs through named rule operations. Workspace recovery has a document-specific restore function. Structural commands reuse their parsed element list. |
| Retired paths | Removed the unused self-owned docking layout, global layout file, Center region and fallback tab construction. Component tests exercise the production external-region constructor. |
| Regression isolation | Every native case owns its windows, temporary files and appearance settings. Tests await actual command, preview and synchronization tasks instead of fixed delays. Validation findings use an injected analysis port rather than private-field injection. A CI check enforces the Core/UI dependency boundary. |

## Measurements

Run `python3 scripts/measure_codebase.py --baseline 949257d`. Scope: handwritten
`src` C#/AXAML, excluding Assets/bin/obj; tests and documentation are reported
separately.

| Application metric | Before | After |
|---|---:|---:|
| Bytes | 780,969 | 789,955 (+1.15%) |
| Nonblank lines | 10,402 | 10,765 |
| Nonwhitespace characters | 658,064 | 666,404 |
| Source files | 109 | 119 |

`StudioWindow` has 172 direct fields (184 before), 37 bool fields (39 before),
and about 75.7k syntax tokens (77.5k before). It still accounts for about 74%
of App C#. The smaller field count does not establish independent ownership of
the document workspace. Production code still contains 137 FindControl sites.

The Roslyn scan uses the same token-window method as the baseline review.
Identifier/literal-blind candidates indicate similar structure, not removable code.

| Minimum token window | Exact coverage before | After | Shape candidates before | After |
|---|---:|---:|---:|---:|
| 30 | 3.22% | 2.78% | 18.38% | 17.86% |
| 50 | 0.30% | 0.22% | 4.43% | 4.54% |
| 80 | 0% | 0% | 1.51% | 1.60% |

A local single-pass probe used 1,200 paragraphs per book, one changed passage,
and a 4 MiB random resource in each book. Initial synchronous input capture took
88 ms; full background analysis took 3.80 s. The next 100 view/PDF-only analysis requests
took 4.34 ms total, with exactly one published comparison and validation run.
Five committed text edits retained 4,875,009 resource bytes across five history
entries, sharing the unchanged asset. These are diagnostic observations on this
workspace, not benchmark guarantees or total-process memory measurements.

## Remaining debt and acceptance limits

- [x] Separate comparison/validation work from visual refresh and freeze worker inputs.
- [x] Bound committed history and share unchanged resource storage.
- [x] Share command execution/shortcut and operation-lifetime mechanisms.
- [x] Unify exact XML indexing, remove retired docking paths and isolate native cases.
- [ ] Reduce total application code by 20%. The target is 624,775 bytes or less.
- [ ] Decompose the document workspace further. `StudioWindow` still owns rendering,
  command workflow callbacks and presentation policy across its partial files.
  Moving them into one large ViewModel would preserve the coupling.
- [ ] Finish mutation-boundary migration. Public DOMs, resource byte arrays and
  persistence DTOs remain mutable compatibility surfaces. Direct in-place array
  or DOM mutation without the resource setter/Dirty marker is not tracked by
  analysis stamps. Snapshots already captured are independently owned.
- [ ] Replace remaining runtime control-name wiring and private-reflection test
  access where a focused component boundary is introduced. This round does not
  claim that all 137 FindControl sites or all test internals have been removed.
- [ ] Profile larger real-world books. Input capture still serializes dirty DOMs
  and copies changed resources synchronously before background analysis.

The scaling and lifecycle improvements are implemented; the broader architectural
redesign and size goal remain open. Passing tests establish the exercised
preservation contracts, not the absence of all architectural debt.

## Verification

The final Release build passes with zero warnings/errors; all 132 Core and 222
native GUI checks pass, including oversized-history Redo, blocked replacement and
responsive validation regressions. Packaging (4), CI policy (8), runner
manifest/parser, actionlint, icons, the generated feature checklist and all 487
local Markdown links pass. Documentation is consolidated here rather than adding
a second follow-up report.
See [checkpoint](design/LOOP-STATUS.md) for the final evidence and remote CI status.
