# StudioWindow V17 workspace coverage

This matrix records the V17 workspaces as they are built in the native shell
([#429](https://github.com/VasoliChatGPTOrg/BookProof/issues/429)). The ribbons themselves still follow the
[V8.2 matrix](../ribbon-v8.2/command-coverage.md); a V17 ribbon is listed here once its own issue places it. The
[V17 reference](BookProof-v17.html) is a visual and interaction specification, not implementation evidence: a row is
**Implemented** only when the native command exists and a regression test exercises it.

## Workspace model

| Concern | Native owner | Status and issue |
| --- | --- | --- |
| Built-in workspace definitions: work mode, header ribbons, optional ribbons, first ribbon, starting arrangement | `Core/Workspace/Surfaces/WorkspaceCatalog` | Implemented, [#430](https://github.com/VasoliChatGPTOrg/BookProof/issues/430) |
| Per-workspace state: ribbon tab, layout kind, editing arrangement, panel and source-view preset | `WorkspaceState.Surfaces` | Implemented, #430 |
| Legacy migration: a project without a stored workspace opens in the workspace its work mode names | `WorkspaceCatalog.Active`, `WorkspaceState.Restore` | Implemented, #430 |
| Mode commands (`mode-edit`, `mode-compare`, layout commands) keep the workspace consistent with the work mode | `StudioWindow.SetWorkMode` | Implemented, #430 |
| Ribbon availability by workspace; optional ribbons open from More tabs | `StudioWindow.RibbonHeader` | Implemented, #430 |
| Custom workspace definitions and the visual ribbon editor | `Dialogs/Layouts/WorkspaceDesignerDialog`, `Core/Workspace/Custom/CustomRibbonEditing` | Implemented, [#431](https://github.com/VasoliChatGPTOrg/BookProof/issues/431) |
| Versioned import and export of custom workspaces | `Core/Workspace/Custom/CustomWorkspaceFile` | Implemented, [#432](https://github.com/VasoliChatGPTOrg/BookProof/issues/432) |

## Workspace commands

Every workspace command is in the shared registry and in Search Everywhere. A workspace that cannot open is listed
with its reason and does nothing when chosen. Opening a workspace changes no draft, history, selection or book byte.

| Workspace | Stable ID | Eligibility | Header ribbons (optional ribbons) | Dedicated surface |
| --- | --- | --- | --- | --- |
| Edit | `workspace-edit` | A revision is open | Home, Styles, Design, Insert, References, EPUB, Review, View | Implemented (editor) |
| Compare | `workspace-compare` | A book source is open; asks for the original when only the revision is | Home, Review, Compare, View (Styles, Design, Insert, References, EPUB) | Implemented (comparison); source selector [#433](https://github.com/VasoliChatGPTOrg/BookProof/issues/433) |
| Reading | `workspace-reading` | A revision is open | View | Reading arrangement of the editor; reflow surface and ribbons [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434), [#441](https://github.com/VasoliChatGPTOrg/BookProof/issues/441) |
| Print / Typesetting | `workspace-print` | A revision is open | View | Editor; print ribbons and preview [#442](https://github.com/VasoliChatGPTOrg/BookProof/issues/442), [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Structure | `workspace-structure` | A revision is open | EPUB, View (Home, Insert, References, Review) | Validation arrangement of the editor |
| Review / Proofing | `workspace-review` | A revision is open | Review, View (Home, Styles, References, EPUB) | Proofreading arrangement of the editor |
| Publishing | `workspace-publishing` | A revision is open | EPUB, View (Review) | Editor |
| Styles / Typography | `workspace-styles` | A revision is open | Styles, Design, View (Home) | Editor |
| References / Research | `workspace-references` | A revision is open | References, View (Home, Insert) | Editor |
| Accessibility | `workspace-accessibility` | A revision is open | Review, EPUB, View | Validation arrangement of the editor |
| Automation | `workspace-automation` | A revision is open | View (EPUB) | Editor |
| Workspace Designer | `workspace-designer` | A revision is open | View | Editor; ribbon editor `workspace-customize`, #431 |

Contextual ribbons (Table, Image, Footnote, Link, Source) follow the selection in every workspace. The header picker
names the open workspace, lists the built-in ones above the layouts and marks the open one; Edit and Compare keep
showing their layout's name.

## Custom workspaces

A custom workspace is a definition over a built-in workspace: the built-in tabs it shows and offers, its own ribbon
tabs with groups of command placements (stable command ID and size), the tab it opens with, and its arrangement of
panels, pins and views. It is kept with the preferences, never in a project or a book.

| Control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Workspace picker / Export workspace | `workspace-export` | Window open | `StudioWindow.CustomWorkspaces`, `Core/Workspace/Custom/CustomWorkspaceFile` | Implemented, #432 |
| Workspace picker / Import workspace | `workspace-import` | Window open | `StudioWindow.CustomWorkspaces`, `Core/Workspace/Custom/CustomWorkspaces` | Implemented, #432 |
| Workspace picker / kept workspace | `workspace-custom:<id>` | Its built-in workspace can open | `StudioWindow.CustomWorkspaces` | Opens the built-in workspace and arrangement, shows only the built-in tabs it names and draws its own tabs with the ribbon's command controls, #432, #431 |

A workspace's own tab places commands by their stable ID in one of three sizes. Each placement is the ribbon's own
control for that command, so it runs the registered handler and follows the command's availability even when the tab
the command first lived in is hidden. A command unknown to this application keeps its place as a disabled control that
names it.

A `.bpworkspace` file names its format and version. Import refuses a malformed, oversized, foreign or newer file, a
duplicate tab, ribbon, group or placement inside one group, and an initial tab the workspace does not show, each as a
whole and with the reason. Commands unknown to this application stay in the definition and are reported as unresolved.
A saved layout written before workspace files is migrated into a workspace over the built-in one it arranged. A
collision with a kept workspace asks whether to replace it or keep both; cancelling leaves the kept list unchanged.

## Compare reference sources

The revision is always in view. The original and the scanned PDF are references that are put in or out of view
independently; a hidden reference stays attached, the comparison still reads the hidden original and the scan keeps
its alignment. A comparison always shows at least one reference. Hiding is not removing: `remove-original-source` and
`remove-pdf-source` remain the only commands that detach a source.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Compare / Sources / Visible reference sources (icon menu) / Original | `reference-original` | Compare workspace; an original is attached; not the only visible reference | `StudioWindow.ReferenceSources` | Implemented, [#433](https://github.com/VasoliChatGPTOrg/BookProof/issues/433) |
| Compare / Sources / Visible reference sources (icon menu) / Scanned PDF | `reference-pdf` | Compare workspace; a scan is attached; not the only visible reference | `StudioWindow.ReferenceSources` | Implemented, #433 |

`two-way` and `three-way` name whole comparisons and show the original again.

## Reading navigation

The reading contents and the bookmarks belong to every workspace. Navigation never edits a draft or a book byte.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Book panel / Contents / filter, breadcrumb, missing-target mark, heading-fallback note | `book-contents` | A book is open | `StudioWindow.BookContents`, `Core/Editing/Contents/ContentsNavigation` | Implemented, [#436](https://github.com/VasoliChatGPTOrg/BookProof/issues/436) |
| Book panel / Contents / Back | `contents-back` | An earlier place was visited through the contents | `StudioWindow.BookContents` | Implemented, #436 |
| Book panel / Contents / Forward | `contents-forward` | Back was used | `StudioWindow.BookContents` | Implemented, #436 |
| Bookmarks panel / filter, state (exact, moved, ambiguous, missing), reading progress | `bookmark-add`, `bookmark-go`, `bookmark-remove` | A book is open | `StudioWindow.Bookmarks`, `Core/Workspace/BookBookmarks`, `Core/Workspace/ReadingProgress` | Implemented, [#437](https://github.com/VasoliChatGPTOrg/BookProof/issues/437) |
| View / Display / Previous source page | `source-page-previous` | A book source is selected; says when the book has no page list and no page markers | `StudioWindow.SourcePages`, `Core/Editing/Contents/SourcePages` | Implemented, [#435](https://github.com/VasoliChatGPTOrg/BookProof/issues/435) |
| View / Display / Next source page | `source-page-next` | As above | `StudioWindow.SourcePages` | Implemented, #435 |
| View / Display / Go to source page (label dialog) | `source-page-go` | As above | `StudioWindow.SourcePages`, `Dialogs/Pages/SourcePageDialog` | Implemented, #435 |
| Break the reading flow at source page markers | — | — | — | Missing; follows the reflow surface, [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434) |
| Bookmarks panel / Rename bookmark | `bookmark-rename` | A bookmark is selected | `StudioWindow.Bookmarks` | Implemented, #437 |

## Annotations

Annotations belong to the project, never to the book's markup: each change is one Undo step and the book's bytes stay as they are.
Their dedicated ribbon is [#441](https://github.com/VasoliChatGPTOrg/BookProof/issues/441); until then the commands are in the shared
registry, Search Everywhere and the annotations tool.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Text marks / Highlight, Underline, Add note (note and color) | `annotate-highlight`, `annotate-underline`, `annotate-note` | Text is selected in an open resource | `StudioWindow.Annotations`, `Core/Workspace/ReadingAnnotations`, `EditingSession.ChangeAnnotations` | Implemented, [#438](https://github.com/VasoliChatGPTOrg/BookProof/issues/438) |
| Annotations tool / search, state (moved, ambiguous, missing), Go to, Edit, Remove, Show | `panel-annotations`, `annotation-go`, `annotation-edit`, `annotation-remove`, `annotations-show` | An annotation is selected | `StudioWindow.Annotations` | Implemented, #438 |
| Margins / none, left, right, both, wider, narrower | `annotation-margin-none`, `annotation-margin-left`, `annotation-margin-right`, `annotation-margin-both`, `annotation-margin-wider`, `annotation-margin-narrower` | Always | `DocumentFlowPanel.Notes` | Implemented, #438 |

## Accessibility

The audit reads the revision's XHTML, including valid drafts, and changes nothing. Its findings name what is missing at an exact
element; they never invent alternative text. Color contrast is not audited because rendered colors are not computed.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| EPUB / Validation / Accessibility audit: book and document language, image alternatives, SVG names, empty, skipped and repeated headings, links without text, tables without headers; Go to the exact element | `accessibility-audit` | A revision is open | `StudioWindow.AccessibilityAudit`, `Core/Review/Accessibility/AccessibilityAudit` | Implemented, [#468](https://github.com/VasoliChatGPTOrg/BookProof/issues/468); contrast not computed |

## Verification

| Evidence | Test |
| --- | --- |
| Catalog invariants, legacy migration and defensive restore | `CoreSuite.Workspaces` |
| Own ribbon tab and arrangement per workspace, draft and book bytes unchanged, picker, reopening a project | `GuiSuite.Workspaces` |
| Mode commands and workspaces stay consistent; unavailable workspaces explain why | `GuiSuite.Workspaces` |
| Reference visibility, at least one reference, hidden is not removed, reopening a project | `GuiSuite.ReferenceSources` |
| Contents filter with ancestors, breadcrumb, missing targets, heading fallback, back and forward history | `CoreSuite.Contents`, `GuiSuite.BookContents` |
| Bookmark states after edits, renaming, filter, reading progress | `CoreSuite.Bookmarks`, `GuiSuite.Bookmarks` |
| Source pages from the page list and markers, Roman and repeated labels, unresolved entries, next, previous and go to | `CoreSuite.Contents`, `GuiSuite.SourcePages` |

## Ribbon editor

`workspace-customize` (workspace picker, command palette) opens **Customize workspace and ribbon** on the open custom
workspace, or on a new definition over the open built-in workspace. Every edit is a named control, so nothing needs
dragging:

| Control | Effect |
| --- | --- |
| `WorkspaceDesignerName` | Workspace name; a name another kept workspace uses is refused. |
| `WorkspaceDesignerTab_<Tab>` | Shows or hides a built-in tab the base workspace offers. |
| `WorkspaceDesignerInitial` | The built-in or own tab the workspace opens with. |
| `WorkspaceDesignerAddTab`, `WorkspaceDesignerAddGroup` | Adds an own tab, or a group in the selected tab. |
| `WorkspaceDesignerSearch`, `WorkspaceDesignerCatalog`, `WorkspaceDesignerAddCommand` | Finds a catalog command and places it in the selected group. |
| `WorkspaceDesignerEntryName`, `WorkspaceDesignerSize` | Renames the selected tab or group; sets a placement to large, small or icon only. |
| `WorkspaceDesignerMoveUp`, `WorkspaceDesignerMoveDown`, `WorkspaceDesignerRemove` | Reorders or removes the selected entry. |
| `WorkspaceDesignerUndo` | Steps back through the edits of this session of the dialog. |
| `WorkspaceDesignerStructure` (drag) | Dragging a row onto another carries it there (`CustomRibbonEditing.Drop`): a placement to a place in its own or another group, a group to another place or tab, a tab to another tab's place. A drop that would repeat a command in a group, or exceed a limit, changes nothing. Move earlier / later remain the keyboard form. |
| `WorkspaceDesignerPreview` | The selected own tab drawn by the ribbon's renderer (`StudioWindow.CustomRibbonStrip`), so sizes, icons and availability are those the header will show. It is display only and its controls leave the command registry when the drawing is replaced or the dialog closes. |

Save is available only while `CustomWorkspaces.Validate` accepts the definition. A saved definition replaces the kept
one with the same identity (otherwise it is added) and opens at once; Cancel keeps the ribbon and the kept workspaces.
Placing a command never moves or copies its handler: the custom tab's control is registered for the same command.
Regression: "The ribbon editor builds a workspace's own tab from the command catalog by buttons alone…" and
`CoreSuite.CustomWorkspaces` "Dragging a ribbon entry carries a placement to another group…".
