# Command independence and agent context locality audit (#527)

The first audit of the principle in AGENTS.md, "Architecture and agent context
locality": commands should be horizontally independent and vertically
dependent on explicit, cohesive domain contracts, so that an agent can
understand, change and verify one responsibility with little context.
This report covers the audit only. Remediation is proposed as separate
technical-debt findings (TD-79 to TD-87) for the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/611).
It changes no source code and no tests.

## Reviewed state

| Item | Value |
| --- | --- |
| Reviewed SHA | `1ff5c2d8` (main, 8 December 2026) |
| CI at the reviewed SHA | None. `1ff5c2d8` received only dependency-update runs. The nearest full build is [829](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48054164436) at `89757356`; its `test` and `test-macos` jobs failed (tracked by #626 and #627). The newest passing Linux `test` job is build [820](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48033686374/job/147365025889) at `cf78955c`. The audit is static, so these CI results do not affect its findings. |
| Later change | `b5d81a6c` (#393) arrived during the audit. It changes `RefreshCitationsUnavailable` to compose `RevisionUnavailable()` and does not alter any finding. |
| Scope | `src/BookProof.App` (the command catalog, router, `StudioWindow` partials and the dialog seam), the Core session contracts the handlers call, and `tests/BookProof.App.Tests` and `tests/ci` as the verification surface |
| Not built or run | No build and no tests were run. Every number comes from source text and git history at the reviewed SHA. |

### Method

1. **Command inventory.** `scripts/command_matrix.py` (the #471 matrix
   generator) supplied each catalog ID's registration file, placements,
   naming tests and coverage documents. `rg` found every `Register` and
   `RegisterPrefix` call, every `CommandRefused`/`CommandUnavailable` literal
   and every ID-specific branch outside a handler.
2. **Cross-partial reference graph.** This covers the 171 files that declare
   `partial class StudioWindow`. The script records the members each partial
   declares at class indentation (fields, properties, methods and constants).
   It keeps only names that exactly one partial declares. It then counts an
   unqualified reference to such a name from another partial as an edge. Member
   access after `.`, string literals and comments are excluded. This
   heuristic undercounts, because overloads and names declared twice are
   dropped, and it slightly overcounts a few nested-type property names. The
   appendix gives the procedure.
3. **Change context per representative change.** For each sampled handler and
   its availability predicate, the closure of `StudioWindow` members reachable
   by unqualified reference was computed at depths 1, 2 and 3. The closure
   records the members, their files and the lines in their declarations. Core
   types are not expanded, because they are the intended vertical contracts.
4. **Parallel-work hotspots.** `git log --since=2026-10-01 --name-only` up to
   the reviewed SHA measured how often commits that touch `Studio/` partials
   also touch shared hub files. Renames and moves in that period inflate the
   counts slightly.
5. **Cross-check against existing debt.** All `technical-debt` issues were
   read, from TD-12 to TD-78. A finding that an open or closed TD already
   covers is referenced, not repeated.

The size numbers below are context, not targets. AGENTS.md asks for
judgement by knowledge, invariants and tests affected, not by line or file
counts.

## Inventory

### Catalog, router and placement

- `Commands/StudioCommandCatalog.cs` holds **351** catalog definitions,
  including `TableEditingCommands` and `ValidationCategoryCommands`.
  `PrintRibbonCommands` adds the print family. Each definition is one
  `CommandDefinition(Id, Title, Category, Shortcut, Tone, Icon)` record. The
  largest categories are Compare (35), Workspace (33), EPUB (31), Review (27),
  View (26) and References (23).
- `Commands/CommandRouter.cs` resolves exact IDs first and then the first
  matching prefix (`Resolve`, lines 87–88). `IsExecuting` serializes
  execution, and `VerifyCatalog` (lines 96–125) fails startup for repeated
  IDs or shortcuts, catalog or placed IDs without a handler, and stale
  pending placements.
- **Registration sites:** 334 catalog IDs register in exactly one file, 349
  of 351 register inside `StudioWindow` partials, and nine have no literal
  registration because a table or prefix registers them. There are 21 prefix
  registrations, such as `font-size:` and `select-style:`.
- **Handler files:** 78 partials own catalog handlers. The largest are
  `StudioWindow.Typography.cs` (32), `SourceEditing.cs` (25),
  `WorkspaceLayout.cs` (22), `ViewPreferences.cs` (18), `Actions.cs` (16) and
  `Pdf.cs` (16).
- **Placement:** 83 IDs have no ribbon or menu placement (palette or keyboard
  only), 165 have one placement and 103 have two or more.
- **Tests:** a GUI or Core test names every catalog ID, with
  `UNTESTED_LIMIT = 0` in `tests/ci/test_command_matrix.py`. 185 IDs are
  named by one test file and 166 by two or more.
- **Execution path.** Clicks, shortcuts, the palette and context menus all go
  through `StudioWindow.ExecuteAsync(id)` (`Shell/Commands/StudioWindow.Actions.cs:261`),
  and then through `ExecuteCommandAsync` and `CommandRouter.ExecuteAsync`.
  The 21 places where UI code calls another command by ID (`ExecuteAsync( "paste" )`,
  `"close-document"`, `"focus-book"` and others) go through this same path,
  so they pick up availability and failure policy. They are not direct calls
  into another handler.

### Implementation and state access

- `StudioWindow` is **one class over 171 partial files** with 24,997 nonblank
  lines, 47.8% of the 52,276 nonblank C# lines in `BookProof.App`. A heuristic
  declaration count finds about 124 readonly and 108 mutable instance fields
  and 40 settable properties. TD-28 (#581) measured 127 partials, 18,881
  lines, 117 fields and 89 mutable ones at `a7bb1594`, so the shell has grown
  since that issue was filed.
- **Cross-partial graph:** 1,608 file-to-file edges, with a median fan-out of
  7 and a median fan-in of 3. One strongly connected component holds **170
  of the 171 partials**. Only `Shell/StudioWindow.Licenses.cs` is outside it.
  Folders separate the partials, but every responsibility can reach every
  other through shared members.
- **Most-shared members** (number of other partials that reference them):

| Member | Declared in | Partials | Classification |
| --- | --- | ---: | --- |
| `Session` (`EditingSession`) | `Documents/StudioWindow.Live.cs:8` | 127 | Necessary. It is the transaction, undo and draft owner, and a vertical domain contract. |
| `GlobalStatus` | `Shell/StudioWindow.cs` | 112 | Necessary (status presentation). |
| `State` (`WorkspaceState`) | `Shell/StudioWindow.cs` | 97 | Partly accidental: 89 public settable properties (`Core/Workspace/WorkspaceState.cs`), written from 39 partials. See TD-83. |
| `_commandRouter` | `Shell/Commands/StudioWindow.Actions.cs:8` | 76 | Necessary for registration. |
| `Dialogs` (`IStudioDialogs`) | `Shell/StudioWindow.cs` | 49 | Necessary test seam. |
| `Views` | `Documents/StudioWindow.Live.cs:15` | 45 | Necessary view registry. |
| `RefreshLiveAsync` | `Documents/StudioWindow.Live.cs:90` | 44 | Contract implicit. See TD-86. |
| `CommandRefused` | `Shell/Commands/StudioWindow.CommandSearch.cs:49` | 40 | Necessary revalidation after `await`, but placed in the palette partial. See TD-85. |
| `PdfFocused` | `Pdf/StudioWindow.Pdf.cs:22` | 27 | Shared mutable flag, written at 11 sites in 7 partials. |
| `UpdateContentCommands` | `Editing/StudioWindow.ContentEditing.cs:39` | 25 | Accidental hub. See TD-82. |
| `_sourceEdits` (`LatestOperation`) | `Editing/StudioWindow.SourceEditing.cs:164` | 24 (+18 through `RunContentDialogAsync`) | Accidental shared cancellation domain. See TD-80. |
| `RevisionUnavailable` | `Shell/StudioWindow.WorkspaceLayout.cs:892` | 24 | Necessary rule, misplaced. See TD-85. |
| `_analysis` | `Review/StudioWindow.Validation.cs` | 13 | Necessary (comparison and validation owner). |
| `_scan` | `Pdf/StudioWindow.Pdf.cs` | 12 | PDF scan owner, shared by synchronization and status readers. |

### Catalog independence and implementation independence

**Catalog and placement independence is strong.** A command has one
definition, one registration and startup verification. Placements refer to
IDs, not handlers. The matrix and its CI ratchet keep every command tested
and documented. Adding a command does not require editing another
command's definition.

**Implementation independence is weak.** Every handler is a private member
of one class and can read or write any of the 108 mutable fields. Shared
behavior is reached by convention rather than through a narrow contract:
the cancellation slot, the post-edit refresh, the availability refresh list,
the active-document writes and the session-change fan-out. The compiler
cannot show which partials a change affects. The member closure below and
the hub co-change rates show the cost.

### Vertical contracts that work as intended

These boundaries already meet the principle. Findings should not erode them.

- **Core domain owners behind `EditingSession`.** The session is 43 thin
  partials (2,564 nonblank lines) that delegate to domain types inside one
  revision transaction. For example,
  `Core/Editing/Transactions/EditingSession.PageMarkers.cs` composes
  `SourcePageMarkers` and `PageMarkerReferences` inside
  `RevisionTransactionAsync`. `tests/ci/test_architecture.py` enforces the
  Core dependency direction.
- **Immutable plans across the worker boundary.** `RefreshCitationsAsync`
  (`References/StudioWindow.CitationRefresh.cs`) prepares a
  `CitationRefresh.Prepare` plan on a worker and checks
  `Session.CitationRefreshRefusal` before and after the dialog. The commit is
  one session transaction.
- **Composition root.** `Startup/StudioRuntime.cs` is the only place that
  calls `GetRequiredService`. No handler uses a hidden service lookup. The
  ambient statics are immutable (`ShortcutConvention.Current`) or are
  framework theme reads (`Application.Current` in `StudioAppearance`).
- **Failure policy.** `CommandFailurePolicy` (TD-19) gives every command one
  exception path.
- **Pure rule owners.** `FileCommandRules.Unavailable` takes explicit inputs.
- **Disposal completeness is executable.** `Shell/StudioWindow.Disposal.cs`
  lists 22 `LatestOperation` owners, and CA2213 keeps the list complete
  (TD-38).
- **Tests drive commands by ID.** GUI tests call `Execute( studio, id )` and
  script dialogs through `ScriptedDialogs`, so a handler can move between
  partials without any test change.

## Coupling found

### Commands that depend on unrelated commands

- **ID-specific policy in the dispatcher.** `ExecuteCommandAsync`
  (`Actions.cs:288–319`) branches on eight view-command IDs while the PDF
  pane has focus, and on `save`/`export` and validation cancel. The PDF
  branch duplicates the availability those eight commands already declare
  through `SelectedSourceBook` (`Documents/StudioWindow.ViewPreferences.cs:216–224`).
  It also uses a different, untested message. See TD-84.
- **An open prefix catches unrelated IDs.** `RegisterPrefix( "focus-", … )`
  (`Shell/StudioWindow.WorkspaceLayout.cs:281, 886`) resolves every ID that
  starts with `focus-`. The handler lives in the palette partial
  (`FocusToolAsync`, `CommandSearch.cs:223`) and silently returns for an
  unknown pane. See TD-79.
- **Necessary interactions, kept as they are:** validation cancel bypassing
  the busy router (`Actions.cs:304–311`), the `show-blocking-error`
  exception inside `ShowFileBlockCoreAsync` (`Files/StudioWindow.FileOperations.cs:546`,
  within the file family), and UI events that invoke commands by ID.

### Implicit ordering and shared-state assumptions

1. **The workspace refresh cancels its caller.** `RefreshLiveAsync` →
   `RebuildWorkspace` → `CleanupLiveViews` calls `_sourceEdits.Cancel()`
   (`Documents/StudioWindow.Live.cs:117, 129, 616`). Every workflow that runs
   on `_sourceEdits` therefore loses ticket currency when it refreshes, and
   must refresh last. The sampled workflows (`ScopedSource.cs:77`,
   `ProofingLigatures.cs:40`, `Attributes.cs:53`, `Bibliography.cs:82`) follow
   this rule, but nothing states or checks it.
2. **A hook runs after every command.** The `finally` in `ExecuteAsync`
   (`Actions.cs:272–277`) queues draft style optimization after every
   command, unless one of two suppression scopes owned by
   `StyleOptimization.cs` is active. Every session change queues it again
   (`FileOperations.cs:70–73`).
3. **Attach order.** `AttachActions` (`Actions.cs:26–64`) must register
   commands before `_actionsAttached = true`. `UpdateContentCommands` and
   eight other members return early until that flag is set.
4. **The interface culture is applied per command.**
   `CultureInfo.CurrentUICulture = _interfaceCulture` (`Actions.cs:263`) runs
   on each command entry, and the catalog is cached per UI culture. Code that
   bypasses `ExecuteAsync` reads whatever culture the thread has.
5. **Router exclusivity is the global lock.** `IsExecuting` makes a running
   command block every other command. Work outside the router (typing
   completion, background style optimization, session-change queues) checks
   `CommandExecuting` by itself in `StyleOptimization.cs:28`. Elsewhere it
   relies on `LatestOperation` currency.

### Hidden service lookups

None found outside the composition root. Two minor upward references remain:
`Dialogs/StudioDialog.cs:28` downcasts its owner to `StudioWindow` to report
event failures, and `Shell/Panels/DocumentSurface.cs:31–32` reads grid-row
constants from `StudioWindow`. Both are small and stable, so no finding is
proposed for them.

### Circular dependencies

- **Across projects:** none. CI enforces the dependency direction.
- **Within the shell:** the cycles are total, because 170 partials form one
  component. Compile-time cycles inside a class are harmless. The issue is
  that no folder boundary limits what a change can affect.
- **Shell and components:** the two upward references above form the only
  cycles between components.

### Mutable state without a cohesive owner

- **`_sourceEdits`**, one "newest wins" `LatestOperation`, is shared by 36
  direct `RunAsync` sites in 23 partials and by the `RunContentDialogAsync`
  wrapper (33 call sites). These cover citations, the Zotero library,
  bibliography, accessibility audit, proofing runs and replacements, style
  management and optimization, automation, transform rules, paragraph and
  character formatting, language editing and typing completion. See TD-80.
- **Session-scoped feature state** is reset and refreshed from
  `FileOperations.cs:23–44, 68–88`. That code writes other partials' private
  fields directly (`_draftReviewRefresh`, `_draftReview`, `_findContext`,
  `FindTask`, `_search.Current`). See TD-81.
- **Active document selection.** `ActivateBookSource`
  (`Pdf/StudioWindow.Pdf.cs:249–290`) maintains one set of invariants. Ten
  direct writes of `State.ActiveSide` and `State.ActivePath` in eight partials
  maintain subsets of it. See TD-83.
- **`PdfFocused`** is a property over `State.PdfFocused` and is written at 11
  sites in 7 partials. This audit records it as evidence for TD-28 and TD-83
  rather than as a separate finding.

### Coordination concentrated in the shell

The following members coordinate across families. For each one, adding a
feature means editing a file that the feature does not own.

| Hub | Location | What it knows |
| --- | --- | --- |
| `RegisterCommands` | `Actions.cs:326–395` | 48 family registration calls plus 18 inline registrations (15 References, Zotero and audit commands, plus licenses and two search commands) |
| `ExecuteCommandAsync` | `Actions.cs:281–324` | View-command IDs, file commands and validation cancel |
| `AttachActions` and the `Closed` handler | `Actions.cs:26–64, 238–258` | Attach order of 14 subsystems and shutdown order of about ten |
| `ObserveFileSession` and `OnFileSessionChanged.Update` | `FileOperations.cs:23–88` | Reset of about 13 per-session states and refresh of about 14 features in at least nine partials |
| `UpdateContentCommands` | `ContentEditing.cs:39–142` | 63 literal IDs plus 8 ID lists from other partials, and panel refreshes for publication, automation, Zotero, proofing, dictionaries, bookmarks and print profile |
| `RebuildWorkspace` | `Live.cs:126–160` | About 20 updates across review, explorer, tabs, styles, PDF and file commands |

**Parallel-work cost.** Since 1 October, 605 commits changed `Studio/`
partials. **68% of them (411) also touched at least one hub file:**

| Hub file | Commits | Share |
| --- | ---: | ---: |
| `StudioWindow.Actions.cs` (old and new paths) | 167 | 28% |
| `StudioCommandCatalog.cs` | 163 | 27% |
| `StudioWindow.cs` (constructor and fields) | 132 | 22% |
| `StudioWindow.Live.cs` | 115 | 19% |
| `IStudioDialogs.cs` / `StudioDialogs.cs` | 79 | 13% |
| `StudioWindow.ContentEditing.cs` | 79 | 13% |
| `StudioWindow.FileOperations.cs` | 68 | 11% |
| `UiText.resx` (for reference) | 284 | 47% |

Some of this coupling is necessary: the catalog and the RESX catalogs are
intended single owners of identity and text. The edits there are
append-only, cost little context and conflict only textually. The
registration list, the availability list and the session fan-out are
different. Each requires knowing other families' members, and two agents who
add unrelated features edit the same method bodies.

## Representative changes

The closure counts are `StudioWindow` members reachable from the handler and
its availability predicate. Core contracts are counted once as named
dependencies and are not expanded.

| # | Change (sample) | Depth 1 members / files / lines | Depth 2 | Depth 3 | Edits outside the feature | Invariants an agent must know | Regression tests |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | Change the licenses window (`licenses`, ordinary, isolated) | 1 / 1 / 29 | 1 / 1 / 29 | 1 / 1 / 29 | Registration line in the shell (`Actions.cs:372`) | None beyond the dialog | `GuiSuite.ShellCommandCoverage` |
| 2 | Change thematic-break insertion (`insert-thematic-break`, ordinary content command) | 9 / 5 / 71 | 24 / 10 / 181 | 49 / 17 / 407 | Must be listed in `UpdateContentCommands` (`ContentEditing.cs:111`) to refresh its enabled state | Draft-only edit, one undo step, revalidation after `await` (`CommandRefused`), heading refusal in Core `SourceBreaks`, refresh with `captureLocations: false` | `GuiSuite.Breaks` (6 cases); `CoreSuite.StyleUsage` covers `SourceBreaks` |
| 3 | Add a print font step (`print-font-grow`, ordinary settings command) | 5 / 3 / 29 | 8 / 4 / 48 | 13 / 4 / 66 | None in code. The preview refresh depends on `Session.Changed` reaching `FileOperations.Update` → `QueuePrintPreview` | The profile change must raise a session change. TD-78 (#625) is a failure of exactly this implicit path. | `GuiSuite.PrintSettings`, `GuiSuite.PrintRibbons` (name the ID); `GuiSuite.PrintSettingPreview` |
| 4 | Change citation refresh (`refresh-citations`, risk sample with a worker, dialog and transaction) | 11 / 7 / 174 | 41 / 22 / 437 | 112 / 33 / 986 | Registration in the shell (`Actions.cs:387`); listed in `UpdateContentCommands` (`ContentEditing.cs:102`) | Shares `_sourceEdits` with 30+ unrelated workflows, refresh must be last (ordering assumption 1), and stale-plan refusal happens before and after the dialog | Four GUI suites (`CitationRefresh`, `CitationInsertion`, `CitationNotes`, `BibliographySettings`) and `CoreSuite.CitationRefresh` |
| 5 | Change PDF anchor setting (`set-anchor`, risk sample with sync state) | 9 / 6 / 98 | 22 / 8 / 163 | 37 / 11 / 311 | None | `CancelSynchronization` before the mapping changes, `_pdfSelectedAnchor`, and the file-write lock | `GuiSuite.PdfNavigation`, `GuiSuite.ReviewAndPresentation` |
| 6 | Add a session-scoped background feature (cross-cutting; modeled on the draft review in `Review/StudioWindow.DraftReview.cs`) | n/a | n/a | n/a | `FileOperations.cs:35–37` (reset), `:81` (refresh), `Disposal.cs:18`, the `RegisterCommands` list, the catalog, and possibly `UpdateContentCommands` and three dialog-seam files | Reset on session replacement (unchecked), refresh on change (unchecked), disposal (CA2213-checked) | Only the feature's own tests. Nothing detects a missing reset or refresh. |

**Reading.** Ordinary commands whose domain work lives in Core (samples 2, 3
and 5) are cheap. Their depth-2 context stays at 10 files or fewer, and the
domain invariants are tested in Core. Costs grow when a workflow uses the
shared plumbing (sample 4: 22 files at depth 2) or adds session-scoped state
(sample 6: four or five hub files, with no check for an omission). Most of
that context is accidental. The citation workflow does not need to know about
typing completion or the style optimizer. Through `_sourceEdits` and the
post-command hook, it nevertheless interacts with both.

## Findings

Priority weighs regression and maintenance risk and the context it saves
against the implementation cost. Every remedy is incremental and keeps
existing behavior and tests. None of them proposes rewriting or splitting
`StudioWindow` wholesale; that remains TD-28 (#581), which these findings
break into independently verifiable steps.

### TD-79 — Open `focus-` prefix registration defeats startup handler verification (P1, small)

- **Evidence.** `RegisterPrefix( "focus-", … )`
  (`Shell/StudioWindow.WorkspaceLayout.cs:281, 886`). `Resolve` falls back to
  the first matching prefix (`Commands/CommandRouter.cs:87–88`), so
  `HasHandler` reports true for any `focus-*` ID. `VerifyCatalog` and
  `CustomWorkspaces.KnownCommand` (`Shell/Workspaces/StudioWindow.CustomWorkspaces.cs:26`)
  therefore accept misspelled or removed focus commands. `FocusToolAsync`
  (`Shell/Commands/StudioWindow.CommandSearch.cs:223–226`) returns silently
  for an unknown pane. Seven catalog IDs (`focus-changes`, `focus-book`,
  `focus-inspector`, `focus-correction`, `focus-validation`, `focus-find` and
  `focus-pdf-alignment`) have no explicit registration. The #471 matrix lists
  no handler for `focus-changes` and attributes `focus-find` to ribbon files.
  Every other prefix ends in `:`, and no catalog ID contains `:`.
- **Representative-change cost.** Renaming a pane or a focus command passes
  startup verification and the matrix, and fails only when a person clicks it.
- **Remedy.** Make prefix bindings validate their suffix: for example, an
  `accepts` predicate on `RegisterPrefix`, with `HasHandler` and availability
  consulting it, and `KnownPane` for `focus-`. Move `FocusToolAsync` to the
  docking partials. Keep the existing IDs, because saved custom workspaces
  and tests (`GuiSuite.Docking.cs:431–444`) store them.
- **Verification.** Add a router unit test beside the existing one
  (`GuiSuite.ShellAndSources.cs:33`): an unknown suffix has no handler and
  `VerifyCatalog` rejects it. The docking test keeps all six focus round
  trips. The matrix then lists a handler for every `focus-*` ID.

### TD-80 — One cancellation slot couples unrelated source-changing workflows (P1, medium)

- **Evidence.** `_sourceEdits` (`Editing/StudioWindow.SourceEditing.cs:164`)
  is a single `LatestOperation`. `Begin()` cancels the previous ticket
  (`Infrastructure/LatestOperation.cs:23–28`). There are 36 direct
  `RunAsync` sites in 23 partials and 33 more through `RunContentDialogAsync`
  (`ContentEditing.cs:219`), across references, styles, proofing,
  automation, transforms, audit and content dialogs. Three additional
  dependencies make the slot fragile:
  - Typing completion starts a ticket on the same slot
    (`SourceEditing.cs:203`), outside the router and while the input gate is
    open, which is locked only for loads (`Live.cs:30`, `FileOperations.cs:287, 380`).
  - Style optimization's Cancel button cancels the slot itself
    (`Documents/Formatting/StudioWindow.StyleOptimization.cs:85`).
  - `CleanupLiveViews` cancels it on every rebuild (`Live.cs:616`).
- **Risk.** A workflow's worker phase, such as the ligature preview or the
  citation plan, can be superseded by a keystroke in the source editor.
  `RunAsync` swallows the resulting `OperationCanceledException`
  (`LatestOperation.cs:18`) with no status. This interaction is plausible
  from the code but was not reproduced. Whether cross-family supersession is
  intended is not documented anywhere. Two agents changing citations and
  completion have to coordinate without knowing it.
- **Remedy.** First, state the intended policy and give it an owner. If it is
  "one source-changing workflow at a time, newest wins", move the slot and
  `RunContentDialogAsync` into one small owner type with that documented
  contract. Then move typing completion and other non-command background
  work, which should not supersede a command, to their own
  `LatestOperation`. This follows the existing per-feature fields such as
  `_liveProofing` and `_findWork`. Do not split the remaining workflows
  speculatively.
- **Verification.** Add a GUI regression for the chosen policy: typing in
  Code during a citation-refresh or ligature-preview worker phase either
  leaves the workflow running or reports its cancellation. Existing style,
  citation and proofing suites must stay green. A CI check can confine
  `_sourceEdits.RunAsync` to the owner.

### TD-81 — Session lifecycle fan-out has no owner and no completeness check (P1, medium)

- **Evidence.** `ObserveFileSession` (`Files/StudioWindow.FileOperations.cs:23–44`)
  resets about 13 per-session states of other features. It assigns private
  fields that those features own (`_draftReviewRefresh`, `_draftReview`,
  `_findContext`, `FindTask` and `_search.Current`). `OnFileSessionChanged.Update`
  (`:68–88`) hand-lists about 14 refreshes in at least nine partials. The
  `Closed` handler (`Actions.cs:238–258`) is a third list. Disposal is the
  only list a tool checks (CA2213). Of the 22 `LatestOperation` owners, the
  session replacement cancels about six explicitly. The others rely on
  per-feature currency guards that an agent has to read one by one.
- **Related.** TD-78 (#625, `PrintSettings.Change` raises no `Edited`
  notification) is a concrete defect on this path. TD-78 fixes that defect;
  TD-81 is the structural owner for the class of omissions it belongs to.
  TD-38 (#538) established the disposal list.
- **Representative-change cost.** Sample 6 in the table above: four or five
  hub files, with no check for an omission.
- **Remedy.** Have each feature partial expose `ResetForSession()` and
  `OnSessionChanged()`, called from one list that the file-session owner
  holds, so `FileOperations` stops writing other features' fields. Then add
  a CI source check, like the existing ones in `tests/ci`, that every
  `LatestOperation` field is either reset on session replacement or
  annotated as session-independent.
- **Verification.** The new check fails when a `LatestOperation` is added
  without a classification. A GUI regression that replaces the session while
  draft review, find and live proofing are pending keeps its current
  outcome. The TD-78 tests stay green.

### TD-82 — Content command availability refresh is a hand-maintained ID enumeration (P2, medium)

- **Evidence.** `UpdateContentCommands` (`Editing/StudioWindow.ContentEditing.cs:39–142`)
  enumerates 63 literal IDs and 8 ID lists declared in other partials
  (`InlineCommandIds`, `CharacterFormattingCommandIds`, `TypographyCommandIds`,
  `ProofingNavigationCommands`, `ProblemNavigationCommands`,
  `ValidationRibbonCommands`, `ListCommandIds` and `TableEditingCommands.Ids`).
  It then calls seven unrelated panel refreshes. 25 partials call it. Another
  47 `Commands.GetValueOrDefault( id )` loops in 30 other partials repeat the same
  `IsEnabled = CommandUnavailable( id ) is null` step for their own families.
  A command that is placed and has an availability predicate but is missing
  from these lists keeps a stale enabled state. No test checks this. The file
  changed in 79 commits since 1 October.
- **Remedy.** Add one `RefreshCommandAvailability()` that walks `Commands`,
  the map of placed controls, and applies `CommandUnavailable`, which the
  router already answers for every ID. Measure its cost over the 351 IDs
  before wiring it in. Keep the family hooks only for state other than
  availability, such as toggle checks, counters and panels. Remove a family
  loop only after the generic refresh covers it.
- **Verification.** Add a GUI regression: after opening a Revision, focusing
  the PDF and closing the Revision, every placed control's `IsEnabled`
  equals `CommandUnavailable( id ) is null`. Existing availability checks
  (for example `GuiSuite.PrintOutput.cs:21` and `GuiSuite.ValidationAndFind.cs:459`)
  stay unchanged.

### TD-83 — Active document selection is written past its operation (P2, small to medium)

- **Evidence.** `ActivateBookSource` (`Pdf/StudioWindow.Pdf.cs:249–290`;
  it is placed in the PDF partial although it is general) cancels
  synchronization, stops scroll animation and clears resource inspection. It
  also normalizes scope and mode and sets `PdfFocused`,
  `ActiveSide`/`ActivePath`, `ActiveResources[ side ]` and the view editor,
  and then updates status, context and inspector. Ten direct writes in eight
  partials set subsets of that. For example, `Structure/StudioWindow.Files.cs:48–49, 112–113`
  set the side and path but not `ActiveResources`, and rely on
  `RefreshLiveAsync` → `ReconcileActiveDocument`. The other writes are in
  `SourceEditing.cs:519–520`, `Reading.cs:97`, `Live.cs:38, 207–215`,
  `ReferenceSources.cs:46`, `Review.cs:48–51` and `Sync.cs:596`.
  `WorkspaceState` exposes 89 public settable properties.
- **Remedy.** Move `ActivateBookSource` to the documents partials and add a
  variant for "select after a structural change; a rebuild follows". Route
  the direct writers through it one at a time. Do not encapsulate all of
  `WorkspaceState` here; that belongs to TD-28.
- **Verification.** A CI source check allows `State.ActiveSide =` and
  `State.ActivePath =` only in the owner and in restore code. Reading-position
  and selection suites (`GuiSuite.Docking`, the split and floating document
  tests, `PdfNavigation`) stay green. Add a regression for "add a document,
  then switch sides" that checks `ActiveResources`.

### TD-84 — The dispatcher repeats view-command availability (P2, small)

- **Evidence.** `ExecuteCommandAsync` (`Shell/Commands/StudioWindow.Actions.cs:315–319`)
  refuses `view-code`, `view-split`, `view-design`, `pages`, `continuous`,
  `current-html`, `entire-epub` and `ruler` while the PDF pane has focus, with
  `UiText.SelectAnEPUBSourceToChangeItsEditorOr`. Their own availability
  predicates already refuse in that state through `SelectedSourceBook`
  (`Documents/StudioWindow.ViewPreferences.cs:216–224`), so the palette and
  the enabled state report one reason while execution reports another. No
  test names that string.
- **Remedy.** Keep one policy. If the PDF-specific message is wanted, move it
  into the commands' availability predicates and delete the dispatcher
  branch. The `save`/`export` and validation-cancel branches remain, because
  they are router-level necessities.
- **Verification.** Add a GUI regression: with the PDF pane focused, each of
  the eight commands reports the same reason through `CommandUnavailable`
  and through execution. The view-switching suites stay unchanged.

### TD-85 — Shared command plumbing lives in unrelated partials (P3, small)

- **Evidence.** `CommandUnavailable`, `Refused` and `CommandRefused` (40
  users) live in the palette partial (`Shell/Commands/StudioWindow.CommandSearch.cs:36–49`).
  `RevisionUnavailable` (24 users) lives in the layout partial
  (`Shell/StudioWindow.WorkspaceLayout.cs:892`). Fifteen
  References/Zotero/audit registrations sit inline in the shell's
  `RegisterCommands` (`Actions.cs:372–393`). Every other family registers
  from its own partial. `Actions.cs` was touched by 28% of Studio commits.
- **Remedy.** Move the command availability and revalidation helpers to
  `Shell/Commands` beside the router binding, and move the reference
  registrations into a `RegisterReferenceCommands` in the References partials.
  These are moves only, with no change in behavior.
- **Verification.** The build, `VerifyCatalog` at startup and the
  `test_command_matrix.py` handler attribution stay unchanged. Measure the
  token delta under the TD-13 rules.

### TD-86 — The post-edit refresh contract is implicit (P3, small)

- **Evidence.** 85 calls to `RefreshLiveAsync` in 44 partials, 57 with
  `captureLocations: true` and 28 with `false`. A full `RebuildWorkspace`
  (`Live.cs:126–160`) is the default reaction to any edit, although
  `Session.Changed` already runs the change fan-out (TD-81). The flag decides
  whether reading positions are captured before the rebuild, which is the
  AGENTS.md rule to preserve selections and reading positions. The rebuild
  also cancels `_sourceEdits` (ordering assumption 1). Command authors choose
  between the two modes by copying a neighbouring handler.
- **Remedy.** Name the existing cases as intent-revealing members, for
  example `RefreshAfterDraftEditAsync()` for `false` and
  `RefreshAfterStructureChangeAsync()` for `true`, with the reading-position
  and ticket rules in their documentation. Migrate callers mechanically. Any
  narrower refresh is a separate, measured change.
- **Verification.** The change is behavior-neutral. Reading-position suites
  stay green, and a CI check confines bare `RefreshLiveAsync(` calls to the
  owner.

### TD-87 — GUI tests synchronize on 27 feature-specific task hooks (P3, medium)

- **Evidence.** `StudioWindow` exposes 27 `internal Task …Task` properties for
  tests (`LiveProofingTask`, `TypingCompletionTask`, `BackgroundStyleTask`,
  `PrintPreviewTask`, `SynchronizationTask`, `SelectedChangeTask` and others),
  awaited 205 times in `tests/BookProof.App.Tests`. Tests reach 177 distinct
  window members. A test author has to know which background work a command
  starts. Recent load flakiness was fixed one hook at a time: TD-76 (#622),
  TD-77 (#624) and TD-28's GUI checks (#580). TD-72 (#614) already gave
  session disposal one owner.
- **Remedy.** Add one window-level `WhenIdleAsync()` that awaits the router's
  `LastExecution` and the background tasks already tracked by
  `Work`/`LatestOperation`, and have `Execute` use it. Keep feature hooks only
  where a test checks an intermediate state.
- **Verification.** Use the existing load runs from TD-76 and TD-77. No test
  assertion changes, and the hooks retire gradually, with their provenance
  moved to the surviving tests as AGENTS.md requires.

### Considered and not proposed

- **Splitting the catalog or the RESX catalogs per family.** These are
  intended single owners of identity and text. Their edits are append-only
  and cost little context. `TableEditingCommands` shows a family split where
  one is useful.
- **Breaking up `IStudioDialogs`** (82 members, 3 files per new scripted
  dialog). It is a deliberate test seam with mechanical, low-context edits.
  55 direct `new …Dialog` constructions in 34 partials are outside it. That
  is acceptable for dialogs that tests do not script; record the rule in the
  seam's documentation the next time it is touched.
- **Extracting every command into a class.** The handlers are already small,
  and their domain work is in Core. Moving them would not remove the shared
  plumbing above, which is the actual coupling.
- **New interfaces for `Session` or `State`.** These are necessary vertical
  contracts. Narrowing `WorkspaceState` belongs to TD-28 (#581), step by step.

## Relation to existing debt

| Existing | Relation |
| --- | --- |
| TD-28 #581 (StudioWindow size and mutable state) | Umbrella. TD-80, TD-81, TD-83 and TD-85 are independently verifiable slices of it and do not duplicate it. |
| TD-29 #528 (suppression scopes) | Closed. `SuppressionScope` is the owner, and the findings above use it as is. |
| TD-34 #533 (mockup isolation) | Closed. No mockup branches were found in the sampled handlers. |
| TD-38 #538 (disposal) | Closed. Its CA2213 completeness model is what TD-81 proposes for session replacement. |
| TD-19 #204 (command failures) | Closed. A good owner; unchanged. |
| TD-24 #237 (style gallery registrations) | Closed. Gallery registrations are retired correctly; not affected. |
| TD-72 #614, TD-76 #622, TD-77 #624 | Precedents for TD-87. |
| TD-78 #625 (print settings notification) | Open. A concrete defect in the area TD-81 covers. Fix TD-78 independently. |

## Acceptance criteria status

- Reviewed SHA, CI state, command families, good and problematic boundaries,
  and locality and propagation assessment: recorded above.
- Separate debt issues: proposed as TD-79 to TD-87 for transcription under
  #611. None are created by this commit.
- Prioritization: P1 is TD-79, TD-80 and TD-81; P2 is TD-82, TD-83 and
  TD-84; P3 is TD-85, TD-86 and TD-87.
- Audit completion and remediation are separate. This report completes the
  audit; remediation is complete only when each TD closes with its own CI
  evidence.
- The principle is present in AGENTS.md ("Architecture and agent context
  locality", line 111 references #527) and in the code-quality review
  checklist (`.github/ISSUE_TEMPLATE/code-quality-review.md:38`).

## What could not be assessed

- **Runtime confirmation.** No build or GUI run was made, at the owner's
  request, because the machine was shared and heavily loaded. The
  supersession interaction in TD-80 is inferred from the code and is
  unverified.
- **Exact field counts.** The field and property counts are regular-expression
  heuristics. They are not comparable one for one with TD-28's earlier
  method.
- **Non-App heads and Print.** `BookProof.SingleView`, the mobile and browser
  heads and `BookProof.Print` were not inventoried command by command. Their
  command surface is smaller and reuses Core.
- **Graphify.** The code graph was not used. All numbers come from scripts at
  the reviewed SHA and can be reproduced with the appendix.

## Appendix — reproducing the measurements

```sh
# Command inventory (#471 matrix rows: handlers, placements, tests)
python3 -c "import importlib.util as u;s=u.spec_from_file_location('m','scripts/command_matrix.py');m=u.module_from_spec(s);s.loader.exec_module(m);print(len(list(m.rows())))"

# Shared-slot, refresh and availability call sites
rg -c '_sourceEdits.RunAsync' src/BookProof.App/Studio
rg -o 'RefreshLiveAsync\([^)]*\)' src/BookProof.App/Studio | sort | uniq -c
rg -n 'State\.Active(Side|Path) = ' src/BookProof.App

# Hub co-change since 1 October
git log 1ff5c2d8 --since=2026-10-01 --name-only --format='@@%h' -- src/BookProof.App
```

The cross-partial graph collects declarations with
`^    (modifiers)+ type name (\(|=|;|\{|=>|$)` in each `partial class StudioWindow`
file. It keeps names declared in exactly one file and adds an edge
`A → B` when file A contains an unqualified identifier (not preceded by `.`,
outside strings and comments) that B declares. Tarjan's algorithm then gives
the strongly connected components. The member closure uses the same
declarations: a member's body extends to the next declaration at class
indentation, and the closure follows unqualified references breadth-first to
depth 3.
