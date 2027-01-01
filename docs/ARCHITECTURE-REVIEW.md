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
| Organization | [Core](../src/BookProof.Core/BookProof.Core.csproj) owns shared document locations, selection contracts and small value helpers. [Markup](../src/BookProof.Markup/HtmlGrammar.cs) owns vocabulary and grammar. [BookModel](../src/BookProof.BookModel/Books/Book.cs) owns the live book and its documents. [Projects](../src/BookProof.Projects/Editing/EditingSession.cs) owns editing sessions. |

## Document lifetime and changes (#648)

A workspace owns the service provider. Each view of a document owns a
[session scope](../src/BookProof.Modules/SessionScope.cs). Changing the UI
language creates a new scope around the same `EditingSession`, preserving
drafts and Undo. Replacing a book on one side can keep the same session and
scope, so workers must still check whether individual buffers are current.

1. Register a document worker with `AddScoped<ISessionParticipant<EditingSession>, TWorker>()`
   in its module. Composition validates the lifetime before startup. Keep
   command binding and availability in the command registry.
2. Bind to the session in `Activate`. Treat `OnChanged` as a request to read
   the current state on the dispatcher. Each participant works independently.
   A worker needing the original change details can use
   [`ObserveChanges`](../src/BookProof.Projects/Editing/State/EditingSession.Observation.cs)
   and dispose its subscription on that dispatcher.
3. Capture worker inputs before leaving the dispatcher. Check the request
   ticket and input version before publishing. In `Dispose`, cancel outstanding
   work and release view callbacks. The host retires the scope when it replaces
   the session, transfers the workspace to a new window or closes the view.
4. State that a window feature keeps for the document outside a module is a
   window view. Register it with `SessionViews.Add` in the feature's own
   registration method ([`SessionViews`](../src/BookProof.Shell/Sessions/SessionViews.cs)).
   For each document the window observes, the
   [observation](../src/BookProof.Shell/Sessions/SessionObservation.cs) opens one
   new view per registration after the module participants, passes it each change
   after them and ends it once with them. A view that owns work implements
   `ISessionParticipant<EditingSession>`; a feature that only resets window state
   or connects the window to a module participant registers that method. The
   owner of the replacement names no feature, and
   [the lifecycle check](../tests/BookProof.Build.Tests/SessionLifecycleTests.cs)
   follows every registered method (#661). A feature that follows changes of
   the document passes that method as the second argument, or alone to
   `SessionViews.OnChange`. The owner of the change delivery refreshes only what
   the window itself shows; reactions must not depend on one another's order.

A notification records the kind, version and dirty state at publication.
Draft changes also identify the book side and file. Saving can clear the dirty
flag without increasing the version. Studio discards queued notifications
for a retired view or a superseded state. The existing `Changed` event and
typed subscriptions share one publication. A revision notification reports
the commit while the editor may still be refreshing buffers.

[Draft review](../src/BookProof.Findings/DraftReviewMonitor.cs) and
[style cleanup](../src/BookProof.Formatting/DraftStyleOptimizer.cs) use this
lifetime. Every other `LatestOperation`, in the window or in a module, says beside
its field whether a replacement of the session resets it or why it is kept. The
[session replacement check](../tests/BookProof.Build.Tests/SessionLifecycleTests.cs)
finds the fields itself, refuses one without a policy and follows each stated
reset from the replacement to the cancellation (#634).

An owner that a window feature creates on first use ends with the window. The
property that creates it adds it to the window's
[owned resources](../src/BookProof.Modules/OwnedResources.cs), which release the
latest one first (#581). CA2213 keeps the declared fields complete. It does not
see what a property creates for itself, so the lifecycle check covers those.

## Measurements

[January review #711](https://github.com/VasoliChatGPTOrg/BookProof/issues/711) compares [96fc8cfde](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53150160923)
with [96d6f4ca](https://github.com/VasoliChatGPTOrg/BookProof/issues/400). Application syntax tokens grew from 612,162 to
1,523,076 and nonblank lines from 80,420 to 205,187. The 95th percentile
held at 26 tokens per line. Of the 910,914 added tokens, 689,690 were C#
and 201,074 were resources. Tests are measured separately. The table below
preserves the earlier baseline.

| Application metric | Original `9c505b3` | Baseline `5c2a070` | Verified `cc2f257` |
|---|---:|---:|---:|
| Syntax tokens | 162,485 | 229,956 | 383,757 |
| C# syntax tokens | 159,342 | 194,044 | 295,660 |
| Nonblank source/data lines | 10,537 | 30,946 | 51,472 |
| Tokens per nonblank line | 15.42 | 7.43 | 7.46 |
| 95th percentile tokens per code line | 46 | 23 | 25 |
| Code lines above 40 tokens | 769 | 170 | 235 |

Syntax tokens are a signal for repetition, not a size target: features may
add code, and a change reduces repetition when a recurring pattern gets one
owner, table or generator or a duplicated block disappears without hiding
behavior. Density, renaming, minification and moving data out of the measured
scope never count. The test job reports the measurement against `5c2a070`;
committed source counts, including RESX/JSON and checked-in generated files,
while build output in `obj` does not and its generator does. The
[repetition-measurement skill](../.agents/skills/repetition-measurement/SKILL.md)
explains how to read it. In the earlier `7cecd3a` to `ba91227` range, the count grew by 680
tokens (0.3%) with p95 tokens per line unchanged: the styled-property
generator, startup checks for repeated IDs and shortcuts, the snapshot owner
and the clone check add behavior, and the removed accessors, clones and
repeated condition chains offset most of it.
[CLEANUP.md](CLEANUP.md)

[Run 445](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136802120991)
verifies REVIEW-10 (#37), TD-19 through TD-22 (#204–#207), whole-book Compare
(#208), direct formatting (#218) and named-style promotion (#219) at `cc2f257`.
The range from verified `5372c0d` grows application syntax tokens by 20,434 and
nonblank lines by 2,589; p95 stays 25. This is feature growth, not a reduction.
Isolated TD-20 removes a layout policy copy (11 tokens / six nonblank lines).
Isolated TD-22 reduces tests by 3,150 tokens / 197 nonblank lines, with `src`
unchanged. Current tests measure 266,490 tokens / 25,601 nonblank lines, density
10.4094 and p95 31. The clone lists now contain four source regions / 206 tokens
and 585 test regions / 35,452 tokens. Later shrinkage also reflects changed test
contracts and is not all structural reduction.

The [November review](quality/2026-11-review.md) records the whole-codebase pass
at `1ac3234`, the comparison with the earlier finding snapshot, retained pins,
resolved debt and the TD-23/24/25 follow-ups, closed with run 500 at `4afe789`.
Native macOS launch verification is separate from successful cross-publication.

## Established owners

Look here before writing a pattern again, and add a row when a pattern gets an
owner. Open technical debt is tracked in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/611).

| Pattern | Owner | Commit |
| --- | --- | --- |
| macOS package integrity | `BookProof.Packaging` generates the bundle manifest and localized launcher. The launcher verifies all listed files before per-copy consent. Run `node scripts/packaging/verify-macos.cjs <directory> --version <version>` on an extracted test copy on macOS for native tamper, refusal and startup verification. | #235 / `4bcb97f` |
| Avalonia release family | `Directory.Build.props` owns `AvaloniaVersion`; Desktop, Fluent, Inter and Headless consume that one verified release. AvaloniaEdit keeps its independent package version | TD-23 / #236 |
| Localization accessors | Build-time generator over the RESX catalogs | `0f3f3d3` |
| Window control construction | `InspectorPanel`, `CorrectionPanel`, `NavigationPanel`, `DocumentSurface`, `RibbonPanel`, `StatusPanel`, `ValidationPanel`, `PdfAlignmentPanel` and `PdfInspectorPanel` construct permanent controls in their constructors. Existing `FindPanel` and `ProblemsPanel` are created once by the window constructor; shell hosts and `EditingSession` are assigned there. Named controls and handlers retain their existing identities | TD-18 / #203 |
| Styled properties | `[ StyledProperty ]` partial properties; `BookProof.Generators` emits registration, shared ownership and accessors | `eef8f74` |
| Duplicated blocks | CI clone check with a list that may only shrink | `808e592` |
| Command failures | `CommandFailurePolicy` classifies cancellation, data/IO/XML errors and explicit `BookOperationRefusedException` domain refusals. Unexpected exceptions use injected `ICrashReports` and the production crash writer. Command entry covers guards/dialogs as well as handlers; asynchronous panel failures share the policy while retaining currency checks | TD-19 |
| Command definitions | One catalog definition per command with title, category, shortcut and tone; one handler registration in the owning module; startup verification of IDs, shortcuts, handlers and placements | `917ab29` |
| Table column placement | `TableGeometry.FreeColumn` serves tolerant native rendering and strict `TableGrid` editing | EDIT-08 |
| Table structure and metadata | `SourceTables`, `TableStructure` and `TableColumns` retain XML owners, spans, row groups and explicit header associations | EDIT-08 |
| Shared form text fields | `StudioDialog.TextField` registers accessible image/table/note inputs | EDIT-09 |
| Note vocabulary and reciprocal links | `NoteSemantics`, `FootnoteSources` and `SourceFootnotes` share note recognition, immutable source indexing and atomic edits across resources | EDIT-09 |
| XML text ownership | `XhtmlSourceEdit` and `XmlTextSync` retain XML element identities and source annotations while the Design text editor changes text | EDIT-09 |
| Revision source snapshots and writable content | `CaptureRevisionSources` overlays drafts for link/note catalogs; `RequireRevisionContent` guards image/note transactions | EDIT-09 |
| Printed-page metadata and references | `PageSemantics`, `SourcePageMarkers` and `PageMarkerReferences` preserve word text and rename local XML links atomically | EDIT-10 |
| Inline insertion carets | `SourceStructure.PhrasingParent` validates body text insertion for images, notes and printed-page markers | EDIT-10 |
| Clipboard sanitization and source ranges | `ClipboardSanitizer` emits inert supported inline content; `SourcePaste` splits surviving owners without duplicate IDs; `SourceTextRuns` shares lexical spans and character-boundary checks with inline formatting | EDIT-11 |
| Named-style promotion | `StylePromotion` derives explicit candidates from generated edits and checks shared-rule provenance; immutable `StyleUpdateInputs` cross the transaction boundary. `GeneratedStyleCleanup` proves computed equivalence before removing selected properties. `CssPropertyDialog` shares checked-field validation and `ParagraphDialogContext` shares stale-approval guards | #219 |
| Direct CSS ownership | `DirectStylesheet` owns persistent namespaced local rules, residual property rewriting and metadata validation; `DirectFormatting` owns transaction preparation and conformance; `DirectFormattingCascade` verifies provenance and computed values in private models. `SourceStylesheetLink` preserves exact source offsets while linking only edited XHTML | #218 |
| Style gallery state | `StyleGalleryPresentation` owns content, real command registrations and its typed selector; `RibbonPanel` retains the complete current presentation from construction. Replacing it retires the old real registrations. Every remaining command placement has a handler | TD-24 / #237 |
| Book style management | `BookThemes` captures immutable role definitions and preserves current style identity when applying them; `BookThemeStore` owns the canonical saved library. `BookStyles.SaveMany` updates one named stylesheet. The injected theme dialog and `StyleManagementContext` share existing revision transactions and reject stale approvals. Gallery and palette actions share `NamedStyleCommands` | #217 |
| Style optimization | `GeneratedStyleNormalization` plans local class patches, `GeneratedSpanNormalization` and `GeneratedEmphasisNormalization` prove neutral wrapper changes through `GeneratedStyleAppearance`. `ClassReferenceIndex` caches immutable per-resource liveness facts across snapshots. `StyleOptimizer` and `StyleRefactoring` prepare explicit scopes and approved paragraph suggestions; `DraftStyleOptimizer` owns delayed workspace work, bounds tracking to current buffers across book replacement and `DraftStyleNormalization` keeps Design cleanup inside Apply. Named-style dialog/worker data shares `NamedStyleSnapshot` with themes | #220 |
| Source transformation offsets | `SourceClassEditing` and `SourceStylesheetLink.Preview` own exact lexical patches. `SourceFileTransformation` composes stages and maps workspace locations; `SourceOffsetMapping` retains line anchors and bounds character refinement in changed CSS/OPF regions. `SourceBuffer.CurrentTransformation` exists only during its synchronous change event so the current Code editor can retain its caret and viewport | #220 |
| Direct inline mark changes | `SourceInlineFormatting` shares selection validation, mark neutralization and directional range mapping for toggle, clear, capture and paint; `InlineFormats` owns the four supported marks | EDIT-12 |
| Author-text typography | `TypographyText` groups decoded language-scoped text and lexical origins; `TypographyPreviewBuilder` owns sequential correction passes and selection maps; `SourceCharacterUnits` shares entity/CRLF units with Design navigation | EDIT-13 |
| Semantic source references | `SourceElement` shares namespace-aware page, note-reference and backlink recognition for source editing | EDIT-13 |
| Accessible dialog choices and content command controls | `StudioDialog.ChoiceField` owns typed labeled choices; `ContentCommandControls` shares command catalog placement; `ContentTextRange` and `ResumeContentParagraph` retain native insertion affinity and focus | EDIT-13 |
| View-only text guides | `TextGuidePainter` draws against the existing text layout for `DesignTextBlock` and the native `DesignEditorGuides` overlay; `TextGuideOptions` carries immutable display preferences | EDIT-15 |
| Viewport drawing clips | `ViewportClip` shares ancestor clipping for text guides, source indentation guides and bracket highlights | EDIT-15 |
| Shared history scope and stepping | `EditingSession.DescribeHistory` and `StepHistoryAsync` serve toolbar, editor context menus and the history overview; immutable `HistoryOverview` separates active draft steps from bounded Revision transactions | EDIT-16 |
| Source draft and saved-project facts | `SourceBuffer.CaptureEditState` supplies immutable `SourceEditState` to history and pending-draft overviews; `EditingSession.CaptureChanges` distinguishes unapplied buffers from a project requiring Save; `DocumentStatusText.EditState` also names pane-header states | EDIT-17 |
| Change overview | `ChangeOverviewData` captures visible committed positions and bounded density bands; `ChangeOverview` delegates mouse/keyboard choices to the existing Changes selection/navigation; `ChangeDescriptions` shares localized source locations with cards | DIFF-08 |
| Change type evidence | `ChangeAssessment` distinguishes text evidence from possible omissions; `ComparisonClassifier` restores immutable book snapshots on its worker; `MatchedStructure` and `ProjectedCoverage` compare matched text owners without adding editable hunks; `OpenAnalyzedSourceAsync` guards exact-source navigation for evidence and validation | DIFF-11 |
| Review action semantics | `EditingSession.ReviewChangeAsync` separates decision-only Accept from staged Restore/Apply, resolves the fresh baseline hunk and retains atomic history; `ReviewQueueCursor` preserves displayed queue order and filter scope while Apply advances after success | REVIEW-05 |
| Scoped review batches | `PreviewAcceptBatch` captures only filter-visible targets and file identities; `AcceptBatchAsync` validates them on private snapshots; decision deltas share bounded Undo/Redo without replacing books or unrelated decisions. `ReviewContext` shares snapshot/guard policy, and history accounts for decision payloads as well as resource assets | REVIEW-08 |
| Review decision retention | `ReviewDecisionInputs` and `PreparedRevision` stage the unique matching baseline/content identities with every committed edit; shared history revalidates restored decisions against the current Original/scope. `ReviewAnalysis` supplies currency before the session reconciles imported or external changes | REVIEW-10 |
| Compared book identity | `WorkspaceState.ScopeFor` derives spine-wide Compare content without changing the stored Edit scope. `StudioWindow.BookTabs` owns source tabs and book-wide draft state; Edit retains resource tabs, and explicit auxiliary resources keep their Code views | #208 |
| Linked Split axis | `LinkedSplitLayout.CreateAxis` creates typed row or column definitions through the selected Avalonia length/minimum properties. One resize handler owns proportional minimums, and disposal detaches both resize and ratio observation | TD-20 |
| Restore and source-reading phases | `DocumentViewRestore` owns location, selection and reading normalization; `DesignDocument.BlockContaining` owns element-to-block lookup. CSS references split scanning from value parsing, and `SourceXml` splits traversal, opening elements and attributes | TD-21 |
| Search input boundary | `SearchInputCapture` owns live source/draft capture and emits immutable inputs and resource snapshots. `DocumentSearch` owns asynchronous matching and result assembly; workers do not read the captured live-book result map | TD-21 |
| GUI test arrangements | `GuiSuite.BookFixtures` owns loaded book pairs, single Revision workspaces, the LinkBook caret in either editor and project-manifest rewrites. Named cases retain every assertion and choose their own actions | TD-22 |
| Dialog content grids | `StudioDialog.DialogContentGrid` owns the themed heading/list/action grid shared by evidence and batch previews | REVIEW-08 |
| Native clipboard lifetime | Injected `IWorkspaceClipboard` captures one disposable transfer; paste dialogs and workers use immutable `ClipboardContent` and stale-context guards | EDIT-11 |
| Resource manifest registration | `BookAssets` registers styles and images, shares relative reference rules and retains existing identities | EDIT-07 |
| Valid-draft revision transactions | `RevisionTransactionAsync` stages immutable snapshots, adopts reloaded edited books and retains a preceding draft checkpoint | EDIT-10 |
| Content dialog snapshots | `ContentDialogContext` captures selection, source, profile and session version; `ShowContentTransactionAsync` restores image/note transaction selections | EDIT-09 |
| Lexical attribute updates | `SourceAttributes` escapes values and preserves unrelated tag bytes | EDIT-07 |
| Source edits that capture, ask, revalidate and apply | `SourceSnapshot` with `SourceLive` and `OwnsSource` | `87afc8c` |
| Dialog headings and explanations | `DialogTitle` and `WrappedText` | `2bfba61` |
| Refused-command guard | `Refused` and `CommandRefused` | `853243d` |
| Grammar and profile name sets | Named groups and one set helper | `ea4e444` |
| Search preparation and comparison projection | `SourceSearch.Prepare` and `ComparisonEngine.Project` | `808e592` |

The **Check duplicated code blocks** step runs `dotnet run --project tools/BookProof.CodeMetrics -c Release -- clones`. It
checks `src` and `tests` independently for runs of at least 40 syntax tokens,
with identifiers compared exactly and literals as placeholders. Existing entries
live in `scripts/clone-allowlist.json` and `scripts/test-clone-allowlist.json`;
removed or shrunk entries must be recorded with `--write`. The listed source pairs are the shared optional parameters of
the raw and rendered search entry points, which keep one public call shape,
and the CSS declarations of the default body and heading styles, which are
data. A source clone recorded with `--accept-new` gets a row here with its reason;
that option cannot add test clones.

TD-22 establishes the test list after consolidating 149 repeated workspace
arrangements, four caret preparations and four project JSON rewrites. It retains
592 legacy regions / 36,108 tokens from existing fixture and assertion contracts,
down from 645 / 41,332 before the refactor. These named regression scenarios stay
intact; remaining repetitions are reduced incrementally, and the list may only
shrink. New test cases must use the shared fixtures or give repeated behavior an
owner. The test-only change preserves every existing `Test` invocation and `Check`
argument, and adds four CI policy checks for scope isolation and shrink-only rules.

Command placements keep their own labels because the ribbon, inspector and
placeholders name the same command differently, and command IDs stay stable
protocol strings that startup verification checks. Dialogs and panels stay
built from shared C# factories: their text is localized and often conditional,
and markup would repeat the field structure that `Pair`, `Row`, `Number` and
the factories above own. AXAML holds templates, styles and geometry in
`StudioLayout.axaml` and `StudioStyles.axaml`, and in the theme file of each module
(#649).

Primary constructors and restored-setting normalization were examined: the
remaining explicit constructors carry invariants or would widen access, and
the restore fallbacks are already typed and explicit. Rejected because they
change encoding or measurement rather than code, or make it worse: RESX to
JSON, dropping `xml:space`, string-key lookups, sentences assembled from
fragments or merged by parameter (they break Serbian agreement), exception
factories, a generic guarded-subscription wrapper, optional braces, and merging
delegate overloads.

Owner-thread DOM serialization and the uninterruptible native PDF render
are deliberate boundaries. The remaining risks include live DOM and
workspace compatibility APIs and coordination across the desktop shell.
The [command independence audit](design/ARCHITECTURE-AUDIT-527.md) (#527) measures that coordination and proposes TD-79 to TD-87.
[Technical debt](https://github.com/VasoliChatGPTOrg/BookProof/issues/611) ·
[Verification](design/LOOP-STATUS.md)
