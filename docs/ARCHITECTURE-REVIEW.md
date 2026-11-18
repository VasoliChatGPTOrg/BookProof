# Architecture review and cleanup

Original cleanup baseline: `9c505b3`; round-2 baseline: `949257d`.
The original review judged domain boundaries stronger than
UI ownership, with moderate overall health (approximately 6/10 by engineering
judgment). Its historical assessment remains in that commit. This follow-up
records implemented changes and remaining debt without completing backlog feature IDs.
The current continuation starts from `4859801`: markup vocabulary, localized errors and theme geometry.
**The requested 20% application-code reduction has not been achieved.**
Explicit ownership, validation, localization resources and generated accessors add
code/data. Removing duplication has not offset that addition. No feature removal, minification or source relocation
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
| Configuration and DI | A per-workspace composition root injects analysis, search, native PDF cache and validated options. Embedded defaults support a standalone EXE; an optional adjacent JSON file overrides individual values. Startup rejects invalid dimensions, timing and render limits. |
| Status presentation | DocumentStatusText and ValidationStatusText format localized identity/status data. Typed validation phases preserve missing/failed/pending/draft/stale priority; the Window only updates its owned controls. Problem filtering and icons depend on typed severity, never translated labels. |
| Validation ownership | ValidationCheck freezes one findings enumeration and caches counts. A shared export-blocking rule and first-error selection replace repeated queries and the mutable export-block flag. Analysis currency checks resource, document and metadata revisions for both navigation and JSON reports, including same-instance edits. Live checks stream against captured stamps without allocating replacement arrays. |
| Localization | App has 689 neutral English entries; Core has 142 error/recovery templates. Both use generated typed accessors, checked templates and ResourceManager fallback. Exception parameters and existing English output remain compatible. Inspection captions and nested status fragments remain open. |
| Markup vocabulary | Canonical HTML/EPUB elements, attributes, XML namespaces and CSS names replace repeated literals. Frozen/immutable grammar groups compose shared classifications while preserving different editing, Design, projection, style and completion policies. |
| Theme geometry | StudioLayout.axaml owns 46 window metrics across 15 roles plus shared control geometry. DynamicResource replaces constructor defaults; native actual/user/saved bounds retain priority. Floating placement reads theme defaults before monitor fitting. Main-window startup geometry still uses validated JSON. |
| Source organization | App components use module namespaces; Window partials use seven functional subfolders. Core files are grouped by domain while preserving public namespaces. No source folder has more than ten C# files; CI guards a twelve-file maximum. Physical moves do not establish new architectural boundaries. |
| Shared imports | Four UI framework/domain imports removed 187 repeated directives earlier. Module imports now expose the grouped desktop components; native editor aliases remain explicit. |
| Modern C# | Semantic null-check modernization preserves supported equality behavior. Ordinary property storage already uses `field`; Avalonia styled-property accessors retain GetValue/SetValue for bindings and themes. Crash report construction uses raw interpolation with stable diagnostic field constants and preserves exact exception text. |
| Shared policy | Completion and structural edits share phrasing-element classification. Regex timeouts, suggestion limits, source-analysis bounds and PDF rendering/cache limits are named in their owning components. One PDF input-size check replaces three copies; policy values remain unchanged. |
| Retired paths | Removed the unused self-owned docking layout, global layout file, Center region and fallback tab construction. Component tests exercise the production external-region constructor. |
| Regression isolation | Every native case owns its windows, temporary files and appearance settings. Tests await actual command, preview and synchronization tasks instead of fixed delays. Validation findings use an injected analysis port rather than private-field injection. A CI check enforces the Core/UI dependency boundary. |

## Syntax-token measurements

Primary size is syntax tokens, independent of identifier/literal length, comments
and whitespace. The SDK Roslyn lexer measures C#; the XML reader measures AXAML and
RESX delimiters/names/values; the JSON reader measures configuration tokens including
separators. All application source, generated resource accessors and non-asset RESX/JSON
are included. Assets/bin/obj remain excluded. Density uses C#/AXAML lines only;
C# test tokens and documentation are reported separately.

Run `python3 scripts/measure_codebase.py --baseline 9c505b3`; pass `--dotnet` or set
`BOOKPROOF_DOTNET` when required. Tests prove that descriptive names and minification
do not reduce tokens, and externalized resources/configuration stay in scope.

| Application metric | Original `9c505b3` | Previous `4859801` | Current |
|---|---:|---:|---:|
| Total syntax tokens | 162,485 | 183,172 | 195,769 |
| C#/AXAML tokens | 162,485 | 172,329 | 179,815 |
| RESX/configuration tokens | 0 | 10,843 | 15,954 |
| Nonblank source/data lines | 10,537 | 24,751 | 26,195 |
| 95th-percentile tokens/code line | 46 | 24 | 24 |
| Maximum tokens/code line | 141 | 97 | 97 |
| Code lines above 40 tokens | 769 | 228 | 235 |

This continuation adds 12,597 tokens (6.88%): 7,486 C#/AXAML and 5,111 resource/configuration
tokens. Canonical protocol names, localization accessors/templates and
dynamic theme setters add explicit code/data while removing duplicate classifications
and hardcoded constructor metrics. The total is 20.48% above the original baseline.
**The 20% reduction target remains unmet.** This round improves central ownership and
skin/localization support; it does not reduce size. No implementation is moved outside
the measured scope, and formatting/identifier shortening receive no credit.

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
attach to their operand. Dots, pointer arrows and namespace `::` stay unspaced;
ternary `?`/`:` have spaces and other colons use normal C# layout. Custom accessors
occupy separate lines; nontrivial members and logical phases have blank-line separation.
Block/declaration/initializer braces use Allman;
interpolation and inline property patterns retain their language layout. Comments,
literals, book fixtures and markup content are preserved. Descriptive domain names
and shallow control flow take precedence over artificially short code.
Modernization also means explicit ownership, typed domain models, immutable worker
inputs and cancellable asynchronous operations. C# 15 includes useful earlier
features; language novelty alone is not a reason to rewrite a working abstraction.

Find/Problems presentation state, primitive builders and document-view resource
ownership are extracted from the Window. Runtime FindControl sites are reduced from 97 to 95 through owned validation
labels; the earlier panel extraction had reduced them from 137 to 102. Document rendering/workflow policy
and mutable compatibility APIs still need work.
Previous clone measurements remain in the historical commits; formatting changes
make physical-line comparisons to those snapshots unsuitable as size evidence.

Earlier performance probes and clone observations remain historical evidence in
previous commits; they are not current benchmark guarantees.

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
- [x] Introduce validated embedded JSON defaults and per-workspace DI ownership.
- [x] Extract document-status formatting, localize the migrated UI text and preserve styled-property behavior.
- [x] Distinguish ternary/namespace colons and separate working members/accessors in the formatter.
- [x] Group source files by responsibility without moving implementation outside measurements.
- [x] Unify validation phases, immutable finding counts, export blocking and source currency.
- [x] Reject same-instance stale findings and mark their exported reports stale without altering drafts.
- [x] Separate localized validation/problem presentation from raw severity contracts.
- [x] Centralize HTML/CSS/XML vocabulary and immutable structural groups.
- [x] Move application exception messages and domain recovery warnings into localization catalogs.
- [x] Move dialog/floating-window defaults and shared builder metrics into theme resources.
- [ ] Finish the legacy literal/policy audit: inspection captions, nested status fragments,
  remaining behavioral limits, command/control IDs, inner-control geometry and persisted-data
  recovery defaults still need localization, typed models or appropriately scoped constants. Do not localize
  protocol tokens or move genuine book data into UI resources.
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
  claim that all remaining FindControl sites or all test internals have been removed.
- [ ] Profile larger real-world books. Input capture still serializes dirty DOMs
  and copies changed resources synchronously before background analysis.

The scaling and lifecycle improvements are implemented; the broader architectural
redesign and size goal remain open. Passing tests establish the exercised
preservation contracts, not the absence of all architectural debt.

## Verification

The strict C# 15 Release build passes without warnings/errors: 140 Core, 239
native GUI, 4 packaging and 24 CI policy/measurement/style checks pass, along with
the formatter, runner parser, actionlint, icons and generated checklist. An isolated
compiler-policy probe rejects an intentional nullable dereference as CS8602
in an isolated project importing the shared props. All 500 local Markdown links resolve.
This round also compared the `ae92b36` implementation in
624 combinations: text, tokens, styled segments, blocks, pages, reference maps and
annotations match. The committed regression exercises all 24 scope/option combinations.
The preceding configuration round verified a self-contained Linux single-file publish from a
directory containing only the executable, including DI/defaults, UI resources,
bundled samples/font/licenses and native PDF rendering. This does not establish
Windows execution verification for this source. Source/CI references are in the checkpoint. Documentation remains
consolidated here rather than adding another report.
See [checkpoint](design/LOOP-STATUS.md) for the final evidence and remote CI status.
