# Architecture review

Reviewed application: `da796eb` (src unchanged since `671cc85`). This is an
engineering assessment after cleanup, not an implemented redesign. No application
or test behavior changes are part of this review.

## Verdict

**Moderate architectural health, approximately 6/10 by engineering judgment.**
The domain core has useful concepts and strong preservation safeguards. The UI has
outgrown its central coordinator. Further features will be expensive mainly because
state, workflows and rendering share ownership. This score is qualitative, not a
computed quality index or a test-coverage measurement.

The completed cleanup removed repeated plumbing and shortened documentation. It
regrouped partial files; it did not turn StudioWindow into independently owned
components. Its 1.13% application-byte reduction should not be presented as a
complete architectural redesign. A 30% safe reduction is not established by this
review; architectural improvements may initially add types and readable lines.

| Area | Assessment | Reason |
|---|---|---|
| Project boundaries | Good | App references Core; Core has no App/Avalonia reference |
| Domain abstractions | Mostly good | Drafts, projections, locations, transactions and navigation have explicit models |
| UI cohesion | Weak | One Window owns command routing, state transitions, tools, rendering and asynchronous workflows |
| State ownership | Mixed | Careful revision guards coexist with public mutable graphs and caller-managed notifications |
| Literal duplication | Low at substantial block sizes | Most remaining repeated structure is small scaffolding or declarative UI/data |
| Readability | Needs work | Long expressions and multiple statements obscure the remaining complexity |
| Regression protection | Good, with coupling debt | Broad Core/native checks; GUI cases still depend on shared state, internals and timing |

## Measured structure

Roslyn syntax scan of handwritten production C# only: 107 files, 157,036 tokens
and 701 method declarations. Assets, bin/obj, AXAML, tests and generated files are
excluded. These figures have a different scope from the cleanup's C#/AXAML totals.

- StudioWindow spans **36 partial files, 330 methods and 184 direct fields**, of
  which 39 are bool fields. It contains 77,469 tokens: **75.8% of App C#** and
  **49.3% of all production C#**. Splitting files does not isolate these members.
- There are 137 FindControl invocation sites. Many control and command relationships
  therefore depend on string names and runtime wiring rather than compiler checks.
- 439 C# lines exceed 200 characters; 737 contain at least three semicolon tokens.
  Lists, for headers and declarative UI contribute, so these are readability signals,
  not counts of defective lines.
- There are zero custom interface declarations. This does not mean zero abstraction:
  domain records, concrete services and framework interfaces provide useful contracts.
  Adding an interface to every class would not address the main ownership problems.

Examples of dense methods, measured in syntax tokens rather than physical lines:

| Method | Tokens | Lines | Interpretation |
|---|---:|---:|---|
| [ExecuteAsync](../src/BookProof.App/Studio/StudioWindow.Actions.cs#L113) | 2,301 | 157 | Routing plus workflow/state mutations; primary extraction target |
| [Inspector.Inspect](../src/BookProof.Core/Inspection.cs#L40) | 2,287 | 129 | Many rules; split into named rule functions sharing captured input |
| [WorkspaceState.Restore](../src/BookProof.Core/WorkspacePersistence.cs#L8) | 2,180 | 99 | Compatibility, normalization and resource/selection recovery intermixed |
| [LiveDesignDocuments](../src/BookProof.App/Studio/StudioWindow.Live.cs#L233) | 1,912 | 83 | Rendering, interaction and editing lifecycle combined |
| [SourceCompletion.Suggest](../src/BookProof.Core/SourceCompletion.cs#L33) | 1,674 | 75 | Genuine tolerant-parser complexity, made harder by dense notation |

## Findings, in priority order

### 1. High: StudioWindow is an application coordinator as well as a view

[RefreshLiveAsync](../src/BookProof.App/Studio/StudioWindow.Live.cs#L50) cancels
operations, captures reading state, computes comparison, runs validation, rebuilds
editors, restores selection and follows PDF. [ExecuteAsync](../src/BookProof.App/Studio/StudioWindow.Actions.cs#L113)
and [CommandUnavailable](../src/BookProof.App/Studio/StudioWindow.CommandSearch.cs#L68)
add workflow and policy decisions to the same object. A change to one feature can
interfere with focus, another panel or a still-running operation.

Extract small owners around actual lifecycles: document workspace, review/commands,
Find and navigation, and comparison/validation results. The Window should construct
controls, route user intent and render published state. MVVM is one option; a set
of presenters/controllers also works. A large ViewModel with the same fields would
preserve the problem. No additional project or dependency-injection framework is
required merely to start this extraction.

### 2. High: workflow rules are repeated across command and state paths

Command identity, labels, shortcuts, availability and execution are maintained in
[ribbon construction](../src/BookProof.App/Studio/StudioWindow.Ribbon.cs#L16),
[search definitions](../src/BookProof.App/Studio/StudioWindow.CommandSearch.cs#L12),
execution, context menus and floating-window handlers. These lists legitimately
show different presentations, but their behavior has multiple sources of truth.

Find, selected-change navigation, source navigation and status each implement their
own cancellation/context lifecycle. Compare [source context guards](../src/BookProof.App/Studio/StudioWindow.SourceNavigation.cs#L27),
[language context guards](../src/BookProof.App/Studio/StudioWindow.SourceEditing.cs#L137)
and [synchronization](../src/BookProof.App/Studio/StudioWindow.Sync.cs#L107).
The guards are necessary; manually coordinating them across the Window is the debt.

Use one command definition/registration path for execution, availability and
shortcuts, retaining surface-specific presentation. Give asynchronous features
explicit owners and captured session/resource/revision identities. Share a small
operation-lifetime helper only where semantics agree. PDF workers and independent
navigation channels must retain their distinct cancellation and publication rules.

### 3. Medium-high: mutation boundaries depend on caller discipline

[EditingSession](../src/BookProof.Core/EditingSession.cs#L59) provides useful staged
transactions and versioning, but exposes a mutable buffer list. [Book](../src/BookProof.Core/Book.cs#L36)
exposes resource bytes, DOM documents and collections; [ReviewProject](../src/BookProof.Core/ReviewProject.cs#L23)
exposes mutable review, PDF and workspace state. UI paths also assign fields and
call Touch manually. It is possible for future code to bypass the operation that
should invalidate a cache, mark Dirty or record Undo. This is a maintenance risk,
not a claim that current tests demonstrate data loss.

Separate persistence DTOs from live operations gradually. Route production mutations
through focused session/workspace methods with notifications and version changes;
expose read views at those boundaries. A read-only dictionary alone does not make
its byte arrays or DOM elements immutable. Avoid copying the entire graph just to
rename it a snapshot, and retain standalone Book mutation APIs where they serve
explicit staging/import work.

### 4. Medium: expensive work and history strategy have scaling risks

Refresh calls comparison and [CaptureValidation](../src/BookProof.App/Studio/StudioWindow.Validation.cs#L18)
synchronously before returning its Task. View-only refreshes can therefore repeat
domain analysis. This is an identifiable path for UI latency, not a measured
performance failure. Profiling representative large EPUBs is still needed.

Committed [Undo captures complete EPUB bytes](../src/BookProof.Core/EditingSession.cs#L169)
in stacks without a visible count/byte budget. Draft history already has a
[256-entry/8 MiB policy](../src/BookProof.Core/SourceBuffer.History.cs#L5), but that
does not bound committed snapshots. Repeated edits of asset-heavy books can retain
many full archives and repeatedly serialize/reparse them.

First decouple rendering from comparison/validation invalidation. Reuse results
keyed by relevant book/profile revisions. Background work needs captured stable
inputs and guarded publication; Task.Run over a mutable live Book is insufficient.
Measure memory, then introduce an explicit committed-history policy or resource
sharing/checkpoints while preserving documented Undo and byte guarantees.

### 5. Medium: some missing abstractions coexist with unnecessary density

[SourceLanguage.Read](../src/BookProof.Core/SourceLanguage.cs#L50),
[SourceStructure.Elements](../src/BookProof.Core/SourceStructure.cs#L64), source
navigation and Design mapping each traverse XML/source ranges. SourceText removed
line-index/reader duplication but did not unify element indexing. A shared exact
source index may help if its offset, namespace, empty-element and attribute contracts
are explicit. Tolerant completion over incomplete XML has different requirements;
forcing it through a strict index would be a regression.

Shorten decision chains using named predicates/results and format complex branches
normally. For example, [language target selection](../src/BookProof.Core/SourceLanguage.cs#L23)
and workspace recovery compress several decisions into a line. This can improve
readability even when line count increases. Formatting is not an architectural
boundary; extracting a method that still reads dozens of Window fields is limited.

## Duplication: measured clones and repeated responsibilities

The scan uses sliding C# token windows with nonoverlapping matching occurrences,
ignores trivia, and counts the union of matched token positions once, including
both copies. Exact matching retains identifiers/literals. Shape matching masks
identifier and literal values; it does not enforce consistent renaming or prove
that behavior is duplicated.

| Minimum matching window | Exact token coverage | Shape-candidate coverage |
|---|---:|---:|
| 30 tokens | 3.22% | 18.38% |
| 50 tokens | 0.30% | 4.43% |
| 80 tokens | 0.00% | 1.51% |

Manual samples include dock-menu construction, paired source-layout code, modal
footers, XML traversal setup and repeated property/command declarations. Many shape
matches are legitimate data/UI declarations. These percentages are **not removable
code estimates**. Semantic repetition in command policy, transaction staging and
stale-context handling can differ syntactically and escape this detector.

There is little evidence for a large layer of verbatim duplicate code that can
simply be deleted. The higher-value work is removing repeated responsibilities and
shared mutable coordination, while preserving separate domain semantics.

## Abstractions to keep and test consequences

Keep SourceBuffer, EditingSession transactions, TextProjection/Comparison,
DocumentLocation/Selection, NavigationMap and the independent PdfPageCache. They
name real concepts. OutputFile, SourceSelection and the narrow StudioDialog helper
also replace real repetition. [PdfPageCache](../src/BookProof.App/Studio/PdfPageCache.cs#L6)
is a useful example of an independent owner with bounded resources and a small
renderer seam, without an interface hierarchy.

Core's AngleSharp/DiffPlex dependencies are pragmatic, although exposing DOM objects
makes parser replacement costly. A wrapper for every DOM call would add substantial
code without a demonstrated need. Add ports at actual replaceable boundaries,
including user decisions and expensive/native work, when extraction requires them.

The verified baseline has 127 Core and 218 native GUI checks. Test refactoring
retained their names/order and assertions. This provides change protection, not a
coverage percentage or proof of architecture quality. GuiSuite still shares a
Window, process-global appearance and timing assumptions; some cases use explicit
delays. Next improvements are independent per-case fixtures and deterministic
completion signals. Keep native integration checks and move extracted workflow
rules into faster isolated tests. Changing test frameworks alone would not isolate
state, and serial GUI execution remains appropriate.

## Recommended next architectural work

1. Establish command/workspace ownership and extract one complete workflow with its
   existing preservation tests; avoid a second god object.
2. Extract Find/navigation operation lifecycles and centralize shared identity rules.
3. Separate analysis invalidation/results from visual refresh; profile latency and
   committed-history memory before selecting a storage/cache redesign.
4. Split dense validation/restore/parser decisions into named, testable operations;
   share source indexing only where strictness and byte/range contracts agree.
5. Isolate test fixtures as these boundaries become available. Add architecture
   checks for dependency direction and command wiring where they prevent regressions.

Success means fewer reasons to edit the Window, fewer callers responsible for
Touch/invalidation, stable original/draft/selection behavior, and measured resource
bounds. These recommendations are analysis, not completed TODO implementations.
