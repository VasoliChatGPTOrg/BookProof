# BookProof technical debt register

## Current status

Verified source `913b084`. This register lists only open debt. Resolved items
and findings are removed; their history remains in git and in the
[verification checkpoint](docs/design/LOOP-STATUS.md), which also records test
counts, packages and GitHub Actions status.

Two items remain: TD-01 is reduced and the size target TD-13 is open. TD-02
through TD-12 and TD-14 through TD-16 are resolved; TD-12 is accepted as
resolved with its visual sign-off left to a later review by a person.

| ID | Status | Remaining work |
| --- | --- | --- |
| TD-01 | Reduced | StudioWindow still coordinates file, document, navigation, PDF and review workflows across 37 partials with 9,305 nonblank lines; no window method exceeds 81 nonblank lines. |
| TD-13 | Open | 227,853 application syntax tokens at `f781f5f` against the target of at most 173,474, so 54,379 must be removed. |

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

Closing plan, one extracted owner with tests per area; the window then only
coordinates owners. Each step is marked when its commit passes GitHub:

| Step | Owner to extract | State |
| --- | --- | --- |
| Core | `SourceBuffer` in its own file; drafts and undo/redo in their own session parts sharing one revision commit; the session stays the single mutation boundary | `689197b`, verification pending |
| PDF | `PdfZoom` owns fit-width, fit-page and manual zoom steps | `0b12b64`, verification pending |
| Shell | `DockDropTargets` owns drop regions and insertion; `FloatingToolWindow` owns a floating pane | `850b122`, verification pending |
| Navigation | `SyncPlanner` maps the leader to the group and the PDF page | `a25b719`, verification pending |
| Files | `FileCommandRules` owns Save, Export and report availability and the blocking issue | `c1d174b`, verification pending |
| Review | `FindResults` owns result rows, locations and status lines | `cdcfcca`, verification pending |
| Editing | `SourceContextMenu` owns the Code menu, its enabling and command dispatch | `dee1118`, verification pending |
| Documents | Already a named coordinator: `RefreshDocumentCommands` lists the dependent updates and `DocumentStatusText` owns the status text | No change needed |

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
