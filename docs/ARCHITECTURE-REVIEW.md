# Architecture review and cleanup

Original cleanup baseline: `9c505b3`; round-2 baseline: `949257d`.
The original review judged domain boundaries stronger than
UI ownership, with moderate overall health (approximately 6/10 by engineering
judgment). Its historical assessment remains in that commit. This follow-up
records implemented changes and remaining debt without completing backlog feature IDs.
The latest continuation starts from `ae92b36`: immutable resources and focused projection phases.
**The requested 20% application-code reduction has not been achieved.**
New operation owners, immutable analysis inputs and history accounting add code;
removing retired docking paths, repeated XML indexing and command wrappers does
not offset that addition. No feature removal, minification or source relocation
is counted as a reduction.

## Implemented changes

| Area | Result |
|---|---|
| Analysis ownership | `ReviewAnalysis` owns content/profile caches, serializes workers and rejects superseded results. Comparison and validation run over private snapshots. View-only refreshes reuse published results. |
| Transaction history | Undo and Redo share a 64-entry/128 MiB resource budget. Immutable resources share storage across text/style edits and restore, without a separate content-copy cache. The nearest snapshot is retained even if it alone exceeds the byte budget. |
| Resource ownership | ResourceMap stores ImmutableArray values in a persistent ImmutableDictionary. Reads cannot mutate resource bytes; explicit replacement advances its revision only when content changes. Snapshot capture shares the map; navigation/search inputs remain frozen when the live map changes. |
| Mutation notifications | Session buffers are exposed through a read view. Direct draft changes notify the session; clean acceptance suppresses redundant notifications. Detached buffers are unsubscribed. Resource writes and explicitly dirty documents carry revisions. |
| Stale transactions | Undo, style changes and corrections reject stale publication. Applying drafts retains edits typed after staging. Snapshot restore preserves metadata, import warnings and source identity without reopening standalone HTML assets from disk. |
| Commands | A router owns registrations, availability checks, execution gating and keyboard resolution. Search metadata has one catalog; startup verifies that every catalog item has a handler. Main, source and floating-window shortcuts use the shared resolver. |
| Search and navigation | `DocumentSearch` captures search inputs outside the view. Independent latest-operation owners cancel obsolete work; late cleanup cannot cancel a newer request. Split preview exposes its completion task and cancels on retirement. |
| Input replacement | Nested input leases preserve originally disabled controls and overlapping locks. Book/project replacement disables obsolete editors while the model and views are replaced. |
| Exact source indexing | Language, structure, folding, navigation and Design range mapping share `SourceXml`. It preserves UTF-16 offsets, CRLF, namespaces, quoted attributes and empty-element boundaries. Tolerant completion remains separate. |
| Dense rules | Inspection runs through named rule operations. Workspace recovery has a document-specific restore function. Structural commands reuse their parsed element list. |
| Projection phases | Build delegates to an owner with separate main-text, note-ordering, traversal, visibility and annotation methods, each at most 30 physical lines. Notes-only mode captures main reference/page positions without tokenizing the main text. |
| Stylesheet attachment | Synchronous per-document attachment replaces an artificial async wrapper and a temporary Book used only to decorate a replacement document. Publication still follows validation and cancellation checks. |
| Tool panel boundaries | Find and Problems own their controls, selection guards, option/filter state and accessible result rendering. The Window supplies command/navigation callbacks. The panels can run without a StudioWindow; names, command IDs and docked/floating behavior remain compatible. |
| Document view ownership | Each book pane owns its editors, Design anchors/revisions, scroll surfaces, cached models and cleanup callbacks. Keys are resource paths within a typed book-side owner. Partial rebuilds retain the other side; failed construction and unattached controls release resources too. Retired Code/Design controls cannot overwrite current drafts. |
| Source analysis | Folding and matching accept a theme host and update callback instead of StudioWindow. LatestOperation replaces a second cancellation/generation implementation; superseded or disposed work cannot publish. |
| Shared presentation | Basic control builders no longer depend on the Window. Shared helpers replace 31 repeated accessibility descriptions without changing their text. A semantic compiler scan removed 54 unused imports; explicit interface implementations were retained. |
| Shared imports | Four UI framework/domain global imports replace 187 repeated directives. Native editor aliases remain explicit at the two newly ambiguous uses; compilation and GUI regressions verify resolution. |
| Modern C# | Collection expressions retain explicit ordinal comparers, a labeled continue removes a nested-loop flag, and a field-backed property removes redundant state. Descriptive local names preserve intent. |
| Shared policy | Completion and structural edits share phrasing-element classification. Regex timeouts, suggestion limits, source-analysis bounds and PDF rendering/cache limits are named in their owning components. One PDF input-size check replaces three copies; policy values remain unchanged. |
| Retired paths | Removed the unused self-owned docking layout, global layout file, Center region and fallback tab construction. Component tests exercise the production external-region constructor. |
| Regression isolation | Every native case owns its windows, temporary files and appearance settings. Tests await actual command, preview and synchronization tasks instead of fixed delays. Validation findings use an injected analysis port rather than private-field injection. A CI check enforces the Core/UI dependency boundary. |

## Syntax-token measurements

Primary size is language syntax tokens, not characters, UTF-8 bytes or identifier
length. C# uses the SDK's Roslyn lexer; comments, trivia, EOF, missing and synthetic
zero-width tokens are excluded. Every identifier/literal is one token regardless
of length. AXAML counts element delimiters/names, attribute names/assignments/values
and nonblank literal text; each name/value is one unit. Source C#/AXAML totals use
the same scope throughout, excluding Assets/bin/obj. C# test tokens are separate.

Run `python3 scripts/measure_codebase.py --baseline 9c505b3`. Pass `--dotnet` or set
`BOOKPROOF_DOTNET` when the pinned SDK executable is not on PATH. Tests verify that
longer descriptive names do not increase the result and minification cannot reduce
it. Byte/character counts remain secondary diagnostics.

| Application metric | Cleanup start `9c505b3` | Round 2 start `949257d` | This round `ae92b36` | Current |
|---|---:|---:|---:|---:|
| Syntax tokens | 162,485 | 160,090 | 163,373 | 162,598 |
| Nonblank lines | 10,537 | 10,402 | 22,634 | 22,043 |
| 95th-percentile tokens/code line | 46 | 46 | 24 | 25 |
| Maximum tokens/code line | 141 | 141 | 97 | 97 |
| Code lines above 40 tokens | 769 | 739 | 228 | 227 |

This round removes 775 tokens (0.47%) and 591 nonblank lines. Shared imports remove
repeated syntax; immutable storage and explicit projection ownership add typed code
while improving preservation and maintainability. Formatting receives no token credit.
The original-start comparison is still **0.07% more tokens**. Required
control-flow braces add syntax tokens; Allman layout and statement/list expansion
add physical lines while reducing density. These formatting costs are kept visible.
The 20% target is not achieved. Identifier shortening and packing statements onto
one line provide no credit. No source is moved outside the measured scope.

## Style and toolchain

The repository pins .NET SDK 11.0.100 and C# 15; the application retains the .NET 10
runtime target. Directory.Build.props enables nullable analysis and treats warnings
as errors for application, tests and tools. IDE rules live in [.editorconfig](../.editorconfig),
including explicit Rider/ReSharper automatic-property settings.
`python3 scripts/format_code.py`
verifies the complete policy; add `--write` to apply it. The CI test job runs this
check. Supported IDE rules cover spacing, Allman braces, naming and modern-language
suggestions. The SDK-only tool completes exact operator spacing and brace exceptions
that standard EditorConfig cannot fully express.

Control-flow bodies require braces except a single return/break/continue; else-if
chains remain flat. Plain automatic properties stay on one line; executable
accessors retain block layout. Expression bodies and using declarations remain appropriate.
Short array/collection initializers may stay inline; the formatter limits their
item/token count and width, preserves internal comments and leaves nested initializers expanded.
Nonempty parentheses/square brackets contain spaces; empty pairs are `()` and `[]`.
Lambda/expression arrows have spaces; logical negation and null-forgiving `!`
attach to their operand. Dots, pointer arrows and colons stay unspaced.
Block/declaration/initializer braces use Allman;
interpolation and inline property patterns retain their language layout. Comments,
literals, book fixtures and markup content are preserved. Descriptive domain names
and shallow control flow take precedence over artificially short code.
Modernization also means explicit ownership, typed domain models, immutable worker
inputs and cancellable asynchronous operations. C# 15 includes useful earlier
features; language novelty alone is not a reason to rewrite a working abstraction.

Find/Problems presentation state, primitive builders and document-view resource
ownership are extracted from the Window. Runtime FindControl sites remain at 102
(down from 137 before the panel extraction). Document rendering/workflow policy
and mutable compatibility APIs still need work.
Previous clone measurements remain in the historical commits; formatting changes
make physical-line comparisons to those snapshots unsuitable as size evidence.

An earlier round-2 local single-pass probe, before immutable resources, used 1,200 paragraphs per book, one changed passage,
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
- [x] Extract Find/Problems presentation state and shared control construction from the Window.
- [x] Separate book-pane resource ownership and reject edits from retired views.
- [x] Reuse operation cancellation for source analysis and remove its Window dependency.
- [x] Freeze resource bytes and map snapshots; remove the redundant snapshot asset-copy cache.
- [x] Split projection construction into focused methods and preserve exact scope/offset behavior.
- [x] Attach CSS to replacement documents directly without a staging Book or artificial async wrapper.
- [ ] Reduce application syntax tokens by 20% from the original cleanup start (162,485 to 129,988 or fewer).
- [ ] Decompose the document workspace further. `StudioWindow` still owns rendering,
  command workflow callbacks and presentation policy across its partial files.
  Moving them into one large ViewModel would preserve the coupling.
- [ ] Finish mutation-boundary migration. Public DOMs, OriginalBytes/PdfBytes arrays
  and persistence DTOs remain mutable compatibility surfaces. Direct DOM mutation
  without the Dirty marker is not tracked by analysis stamps. Resource bytes and
  captured maps are now immutable; document editing still uses the explicit replacement API.
- [ ] Replace remaining runtime control-name wiring and private-reflection test
  access where a focused component boundary is introduced. This round does not
  claim that the remaining 102 FindControl sites or all test internals have been removed.
- [ ] Profile larger real-world books. Input capture still serializes dirty DOMs
  and copies changed resources synchronously before background analysis.

The scaling and lifecycle improvements are implemented; the broader architectural
redesign and size goal remain open. Passing tests establish the exercised
preservation contracts, not the absence of all architectural debt.

## Verification

The strict C# 15 Release build passes without warnings/errors: 135 Core, 227
native GUI, 4 packaging and 17 CI policy/measurement/style checks pass, along with
the formatter, runner parser, actionlint, icons and generated checklist. An isolated
compiler-policy probe rejects an intentional nullable dereference as CS8602
in an isolated project importing the shared props. All 496 local Markdown links resolve.
Projection compatibility was also checked against the `ae92b36` implementation in
624 combinations: text, tokens, styled segments, blocks, pages, reference maps and
annotations match. The committed regression exercises all 24 scope/option combinations.
Source/CI references are recorded in the checkpoint. Documentation remains
consolidated here rather than adding another report.
See [checkpoint](design/LOOP-STATUS.md) for the final evidence and remote CI status.
