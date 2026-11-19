# BookProof technical debt register

## Current status

Verified source `801f8b8`. This register lists only open debt. Resolved items
and findings are removed; their history remains in git and in the
[verification checkpoint](docs/design/LOOP-STATUS.md), which also records test
counts, packages and GitHub Actions status.

Five of the original 15 items remain: four are reduced and the size target is
open. TD-02 through TD-08, TD-10, TD-11 and TD-15 are resolved.

| ID | Status | Remaining work |
| --- | --- | --- |
| TD-01 | Reduced | StudioWindow still coordinates file, document, navigation, PDF and review workflows across 37 partials with 9,444 nonblank lines. |
| TD-09 | Reduced | Live DOM, the settable books, scan bytes, scan page and validation profile on ReviewProject, and the mutable persisted workspace records remain. |
| TD-12 | Reduced | Full visual sign-off against M08 needs a person; four dark captures still differ by 2 to 79 pixels per image. |
| TD-13 | Open | 224,341 application syntax tokens at `801f8b8` against the target of at most 173,474, so 50,867 must be removed. |
| TD-14 | Reduced | Several long methods still combine grammar branches or construction steps that named parts would explain. |

## Open findings

### TD-01 The desktop shell owns too much

`StudioWindow` partials share private state across shell construction,
commands, loaders, navigation, PDF, rendering and review. Extract
responsibilities around ownership and testable behavior; a single large view
model would retain the same coupling. The longest window methods are
`ComparisonColumns` (124 lines), `RefreshWorkspaceAsync` (122),
`LinkedSplitLayout` (121), `PreviewFindReplacementAsync` (117), `LivePdfPane`
(115), `BuildRibbon` (115), `BindDesignParagraph` (112), `RefreshBookExplorer`
(111), `NavigateSourceAsync` (106), `BuildInspector` (104) and
`NavigateSelectedChangeAsync` (100).

| Area | Files | Open coupling |
| --- | --- | --- |
| Documents | [Live](src/BookProof.App/Studio/Documents/StudioWindow.Live.cs), [Design](src/BookProof.App/Studio/Documents/StudioWindow.Design.cs), [DocumentTabs](src/BookProof.App/Studio/Documents/StudioWindow.DocumentTabs.cs), [Reading](src/BookProof.App/Studio/Documents/StudioWindow.Reading.cs), [SourceColumns](src/BookProof.App/Studio/Documents/StudioWindow.SourceColumns.cs), [Context](src/BookProof.App/Studio/Documents/StudioWindow.Context.cs) | Refresh, Code surfaces and Design rendering depend on the window. One context update fans out into headers, tabs, diagnostics, history, search, zoom, sync and position work. |
| Editing | [SourceEditing](src/BookProof.App/Studio/Editing/StudioWindow.SourceEditing.cs), [SourceNavigation](src/BookProof.App/Studio/Editing/StudioWindow.SourceNavigation.cs), [DraftHistory](src/BookProof.App/Studio/Editing/StudioWindow.DraftHistory.cs) | Context menus, completion, language edits, navigation and undo routing share window state. |
| Files | [FileOperations](src/BookProof.App/Studio/Files/StudioWindow.FileOperations.cs) | Picker, save, load, replace, export, gating and error navigation live in the window. |
| Navigation | [Sync](src/BookProof.App/Studio/Navigation/StudioWindow.Sync.cs), [ChangeNavigation](src/BookProof.App/Studio/Navigation/StudioWindow.ChangeNavigation.cs), [Explorer](src/BookProof.App/Studio/Navigation/StudioWindow.Explorer.cs), [Split](src/BookProof.App/Studio/Navigation/StudioWindow.Split.cs), [LinkedScrolling](src/BookProof.App/Studio/Navigation/StudioWindow.LinkedScrolling.cs), [PositionStatus](src/BookProof.App/Studio/Navigation/StudioWindow.PositionStatus.cs) | Target choice, mapping, publication and positioning are combined in long methods. Keep Locked and Manual rules explicit with two or three panels. |
| PDF | [Pdf](src/BookProof.App/Studio/Pdf/StudioWindow.Pdf.cs), [PdfAlignment](src/BookProof.App/Studio/Pdf/StudioWindow.PdfAlignment.cs), [PdfAnnotations](src/BookProof.App/Studio/Pdf/StudioWindow.PdfAnnotations.cs) | Pane construction, page loading, bitmap preparation, zoom and mapping controls share the window. Separate scan and view lifetimes. |
| Review | [Find](src/BookProof.App/Studio/Review/StudioWindow.Find.cs), [Review](src/BookProof.App/Studio/Review/StudioWindow.Review.cs), [Problems](src/BookProof.App/Studio/Review/StudioWindow.Problems.cs), [Validation](src/BookProof.App/Studio/Review/StudioWindow.Validation.cs) | Result dispatch, preview and replace, review state and finding navigation share one window. |
| Shell | [StudioWindow](src/BookProof.App/Studio/Shell/StudioWindow.cs), [Ribbon](src/BookProof.App/Studio/Shell/StudioWindow.Ribbon.cs), [WorkspaceLayout](src/BookProof.App/Studio/Shell/StudioWindow.WorkspaceLayout.cs), [DockWorkspace](src/BookProof.App/Workspace/DockWorkspace.cs) | The constructor builds the whole shell; ribbon layout is long imperative code; dock drag heuristics, content ownership and float windows share one class. |
| Core | [EditingSession](src/BookProof.Core/Editing/EditingSession.cs) | Buffers, book replacement, draft apply, text replacement, snapshots and undo/redo share one session type. |

### TD-09 Public mutation can bypass analysis and snapshot assumptions

| Finding | Files |
| --- | --- |
| `ContentDocument.Dom` is a live, publicly mutable DOM. Native mutation is detected through the document mutation version, but callers are not forced through an explicit edit boundary. | [ContentDocument](src/BookProof.Core/Books/ContentDocument.cs), [Book](src/BookProof.Core/Books/Book.cs), [SourceEditing](src/BookProof.Core/Editing/SourceEditing.cs) |
| `ReviewProject` still exposes settable books, scan bytes, scan name, scan page and validation profile. Session-owned state should change through EditingSession like options, mapping, rectangles, verifications and review state already do. | [ReviewProject](src/BookProof.Core/Review/ReviewProject.cs), [StudioWindow.Pdf](src/BookProof.App/Studio/Pdf/StudioWindow.Pdf.cs) |
| Persisted workspace records are mutable classes with public collections, shared by runtime workflow and serialization. Keep saved values stable when separating them. | [WorkspaceState](src/BookProof.Core/Workspace/WorkspaceState.cs), [WorkspaceLayouts](src/BookProof.Core/Workspace/WorkspaceLayouts.cs), [WorkspaceDocking](src/BookProof.Core/Workspace/WorkspaceDocking.cs), [DocumentPresentation](src/BookProof.Core/Workspace/DocumentPresentation.cs), [WorkspacePersistence](src/BookProof.Core/Workspace/WorkspacePersistence.cs) |
| Validation results reference mutable book instances. | [ValidationState](src/BookProof.Core/Review/ValidationState.cs) |

### TD-12 Visual parity with M08

Review density, icon distance, title bar, dock and tab surfaces and the
contextual Code/Split/Design control against the approved M08 direction.
Check optional rulers and browsing modes at compact and expanded sizes, Edit
and two- and three-way Compare, in Light and Dark. Six captures match pixel for
pixel; four dark captures differ by 2 to 79 pixels per image. Source reading
and tests cannot establish visual sign-off.

### TD-13 Size target

The target was redefined at `b83bfb6` to at most 173,474 application syntax
tokens, 20% below the 216,843 measured then. Generated accessors and RESX/JSON
count. Measure actual removal of duplicated behavior, simpler branches and
methods split along responsibility boundaries; identifier length, moving data
to resources and minification do not count. Reproduce with
`python3 scripts/measure_codebase.py --baseline b83bfb6`.

### TD-14 Language and organization cleanup

| Finding | Location |
| --- | --- |
| `Normalize` (105 lines) handles all BCP 47 subtags in one method. Named grammar subrules should carry the structure while preserving invariant token values. | [LanguageTag](src/BookProof.Core/Editing/LanguageTag.cs) |
| The dialog constructor (171 lines) mixes choice data, control creation, validation and callbacks. | [LanguageDialog](src/BookProof.App/Dialogs/LanguageDialog.cs) |
| `Suggest` (206 lines), `Analyze` (151), `CompareSemantics` (128) and `HtmlReference` (108) combine several grammar or comparison cases each. | [SourceCompletion](src/BookProof.Core/Source/SourceCompletion.cs), [SourceLayout](src/BookProof.Core/Source/SourceLayout.cs), [Inspector.Comparison](src/BookProof.Core/Review/Inspection/Inspector.Comparison.cs), [SourceNavigation](src/BookProof.Core/Source/SourceNavigation.cs) |
| Core folders are grouped physically, but 60 Core files share the `BookProof.Core` namespace; only Markup and Localization have their own. | [src/BookProof.Core](src/BookProof.Core) |
