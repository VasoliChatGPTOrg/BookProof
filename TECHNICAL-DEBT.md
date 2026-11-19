# BookProof technical debt register

## Current status

Verified source `913b084`. This register lists only open debt. Resolved items
and findings are removed; their history remains in git and in the
[verification checkpoint](docs/design/LOOP-STATUS.md), which also records test
counts, packages and GitHub Actions status.

Three items remain: TD-01 and the composition finding TD-16 are reduced, and
the size target TD-13 is open. TD-02 through TD-12, TD-14 and TD-15 are
resolved; TD-12 is accepted as resolved with its visual sign-off left to a
later review by a person.

| ID | Status | Remaining work |
| --- | --- | --- |
| TD-01 | Reduced | StudioWindow still coordinates file, document, navigation, PDF and review workflows across 37 partials with 9,305 nonblank lines; no window method exceeds 81 nonblank lines. |
| TD-13 | Open | 227,853 application syntax tokens at `f781f5f` against the target of at most 173,474, so 54,379 must be removed. |
| TD-16 | Reduced | Pickers and writers are injected; eleven nullable `*Override` delegates on `StudioWindow` still stand in for choice and dialog services, and the appearance preference is static mutable state. |

## Open findings

### TD-01 The desktop shell owns too much

`StudioWindow` partials share private state across shell construction,
commands, loaders, navigation, PDF, rendering and review. Extract
responsibilities around ownership and testable behavior; a single large view
model would retain the same coupling. File writes, the displayed scan, source
column and linked split sizing and the replacement preview already have their
own owners. After the method splits verified at `913b084`, the longest window
methods are `RefreshWorkspaceAsync` and
`LiveSplit` (81 nonblank lines each), `UpdateStyleInspector` (75),
`LoadProjectAsync` (73), `ChangeWorkspaceLayoutAsync` (71) and
`UpdateEditorContext` (70). The partials grew from 9,210 to 9,305 nonblank
lines because the splits add signatures and summaries without removing
behavior.

Command registration such as `RegisterWorkspaceCommands` is a dispatch table,
not object composition: each handler is a closure over window state, and the
router owns availability and the file-write gate. Registering those closures
in the container would leave every handler dependent on the whole window and
add a cycle between the window and its router. Move a command family together
with the owner extracted for it, and let that owner register its commands
through a small module contract that the window enumerates from the
composition root.

| Area | Files | Open coupling |
| --- | --- | --- |
| Documents | [Live](src/BookProof.App/Studio/Documents/StudioWindow.Live.cs), [Design](src/BookProof.App/Studio/Documents/StudioWindow.Design.cs), [DocumentTabs](src/BookProof.App/Studio/Documents/StudioWindow.DocumentTabs.cs), [Reading](src/BookProof.App/Studio/Documents/StudioWindow.Reading.cs), [SourceColumns](src/BookProof.App/Studio/Documents/StudioWindow.SourceColumns.cs), [Context](src/BookProof.App/Studio/Documents/StudioWindow.Context.cs) | Refresh, Code surfaces and Design rendering depend on the window. One context update fans out into headers, tabs, diagnostics, history, search, zoom, sync and position work. |
| Editing | [SourceEditing](src/BookProof.App/Studio/Editing/StudioWindow.SourceEditing.cs), [SourceNavigation](src/BookProof.App/Studio/Editing/StudioWindow.SourceNavigation.cs), [DraftHistory](src/BookProof.App/Studio/Editing/StudioWindow.DraftHistory.cs) | Context menus, completion, language edits, navigation and undo routing share window state. |
| Files | [FileOperations](src/BookProof.App/Studio/Files/StudioWindow.FileOperations.cs) | `FileWriteState` owns the write gate and failures; pickers, save, load, replace, export and error navigation still live in the window. |
| Navigation | [Sync](src/BookProof.App/Studio/Navigation/StudioWindow.Sync.cs), [ChangeNavigation](src/BookProof.App/Studio/Navigation/StudioWindow.ChangeNavigation.cs), [Explorer](src/BookProof.App/Studio/Navigation/StudioWindow.Explorer.cs), [Split](src/BookProof.App/Studio/Navigation/StudioWindow.Split.cs), [LinkedScrolling](src/BookProof.App/Studio/Navigation/StudioWindow.LinkedScrolling.cs), [PositionStatus](src/BookProof.App/Studio/Navigation/StudioWindow.PositionStatus.cs) | Target choice, mapping, publication and positioning are combined in long methods. Keep Locked and Manual rules explicit with two or three panels. |
| PDF | [Pdf](src/BookProof.App/Studio/Pdf/StudioWindow.Pdf.cs), [PdfAlignment](src/BookProof.App/Studio/Pdf/StudioWindow.PdfAlignment.cs), [PdfAnnotations](src/BookProof.App/Studio/Pdf/StudioWindow.PdfAnnotations.cs) | `LivePdfScan` owns scan identity, render state and the raster; page loading, bitmap preparation, zoom and mapping controls still share the window. |
| Review | [Find](src/BookProof.App/Studio/Review/StudioWindow.Find.cs), [Review](src/BookProof.App/Studio/Review/StudioWindow.Review.cs), [Problems](src/BookProof.App/Studio/Review/StudioWindow.Problems.cs), [Validation](src/BookProof.App/Studio/Review/StudioWindow.Validation.cs) | Result dispatch, preview and replace, review state and finding navigation share one window. |
| Shell | [StudioWindow](src/BookProof.App/Studio/Shell/StudioWindow.cs), [Ribbon](src/BookProof.App/Studio/Shell/StudioWindow.Ribbon.cs), [WorkspaceLayout](src/BookProof.App/Studio/Shell/StudioWindow.WorkspaceLayout.cs), [DockWorkspace](src/BookProof.App/Workspace/DockWorkspace.cs) | The constructor builds the whole shell; ribbon tabs are separate builders; dock drag heuristics, content ownership and float windows share one class. |
| Core | [EditingSession](src/BookProof.Core/Editing/EditingSession.cs) | Buffers, book replacement, draft apply, text replacement, snapshots and undo/redo share one session type. |

### TD-13 Size target

The target was redefined at `b83bfb6` to at most 173,474 application syntax
tokens, 20% below the 216,843 measured then. Generated accessors and RESX/JSON
count. Measure actual removal of duplicated behavior, simpler branches and
methods split along responsibility boundaries; identifier length, moving data
to resources and minification do not count. Reproduce with
`python3 scripts/measure_codebase.py --baseline b83bfb6`.

### TD-16 Services bypass the composition root

`Startup/StudioRuntime.cs` composes options, analysis, search, the PDF page
cache, workspace files and workspace storage for one workspace; `StudioWindow`
receives the whole runtime and copies its services. `IWorkspaceStorage` now
owns the open and save pickers and the project, EPUB and report writers, and
the test suite registers a scripted substitute through
`StudioRuntime.Create( configure: … )`; the six path and writer delegates are
gone. Eleven nullable delegates on the window still replace injected services
as test seams:

| Kind | Delegates |
| --- | --- |
| Choices | `ConfirmChoiceOverride`, `CloseDocumentChoiceOverride`, `PdfReplacementChoiceOverride` |
| Dialogs | `CleanupDialogOverride`, `SourceTagDialogOverride`, `LanguageDialogOverride`, `SourceLineDialogOverride`, `SourceViewDialogOverride`, `PresentationDialogOverride`, `StyleDialogOverride`, `PdfRegionDialogOverride` |

Each call site branches between the delegate and the real dialog, and the
tests assign the remaining delegates 65 times. `StudioAppearance` keeps
the current preference and a settable settings path in static state.

Inject narrow services for choices and dialogs through `StudioRuntime` in the
same way, and register test substitutes there instead of assigning window
fields. Dialog and picker services take the owning window
per call or are created in the window's scope, so no service keeps a stale
owner. Appearance becomes an application-lifetime service because the theme
applies to the whole application. Keep controls, visual trees and handlers that
close over window state out of the container. Removing the delegate fields and
their call-site branches also counts toward TD-13.
