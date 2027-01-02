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
| Custom workspace definitions and the visual ribbon editor | `BookProof.Shell/Dialogs/Layouts/WorkspaceDesignerDialog`, `BookProof.Ribbon.Contracts/Customization/CustomRibbonEditing` | Implemented, [#431](https://github.com/VasoliChatGPTOrg/BookProof/issues/431), [#412](https://github.com/VasoliChatGPTOrg/BookProof/issues/412) |
| Versioned import and export of custom workspaces | `BookProof.Ribbon.Contracts/Customization/CustomWorkspaceFile` | Implemented, [#432](https://github.com/VasoliChatGPTOrg/BookProof/issues/432) |

## Workspace commands

Every workspace command is in the shared registry and in Search Everywhere. A workspace that cannot open is listed
with its reason and does nothing when chosen. Opening a workspace changes no draft, history, selection or book byte.

| Workspace | Stable ID | Eligibility | Header ribbons (optional ribbons) | Dedicated surface |
| --- | --- | --- | --- | --- |
| Edit | `workspace-edit` | A revision is open | Home, Styles, Design, Insert, References, EPUB, Review, View | Implemented (editor) |
| Compare | `workspace-compare` | A book source is open; asks for the original when only the revision is | Home, Review, Compare, View (Styles, Design, Insert, References, EPUB, Validation) | Implemented (comparison); source selector [#433](https://github.com/VasoliChatGPTOrg/BookProof/issues/433) |
| Reading | `workspace-reading` | A revision is open | Reading, Annotations, View | Reading arrangement of the editor; reflow surface and ribbons [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434), [#441](https://github.com/VasoliChatGPTOrg/BookProof/issues/441) |
| Print / Typesetting | `workspace-print` | A revision is open | Page Layout, Typography, Preparation, Book Matter, Print Output, View (Validation) | Editor; print ribbons built from the setting groups with compact fields ([#442](https://github.com/VasoliChatGPTOrg/BookProof/issues/442)), preview [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Structure | `workspace-structure` | A revision is open | EPUB, Validation, View (Home, Insert, References, Review) | Validation arrangement of the editor; opens with the Structure pane below the text ([#463](https://github.com/VasoliChatGPTOrg/BookProof/issues/463)) |
| Review / Proofing | `workspace-review` | A revision is open | Review, Validation, View (Home, Styles, References, EPUB) | Proofreading arrangement of the editor; opens with Contents, the annotations with *Add note*, and the proofing findings in front ([#420](https://github.com/VasoliChatGPTOrg/BookProof/issues/420)) |
| Publishing | `workspace-publishing` | A revision is open | Publishing, EPUB, Validation, View (Review) | Editor; opens on the Publishing ribbon ([#600](https://github.com/VasoliChatGPTOrg/BookProof/issues/600)): Publication (`metadata`, `book-cover`, `manage-languages`), Preflight (`validation-epubcheck`, `optimize-styles`, `accessibility-audit`), Export (`export` as the primary action, `publication-readiness`; the way to the Print workspace is on Home, [#746](https://github.com/VasoliChatGPTOrg/BookProof/issues/746)). It opens with the Publication pane, which stands for the V17 publishing surface ([#420](https://github.com/VasoliChatGPTOrg/BookProof/issues/420)); the owner took store profiles out of scope (#600) |
| Styles / Typography | `workspace-styles` | A revision is open | Styles, Design, View (Home) | Editor with the panes `styles` (gallery), `module-style-inventory` (classes with usage and effect) and, in front, `inspector`, whose CSS tab explains the cascade and the inherited and computed values, [#421](https://github.com/VasoliChatGPTOrg/BookProof/issues/421) |
| References / Research | `workspace-references` | A revision is open | References, View (Home, Insert) | Editor with the panes `notes`, `module-index` and, in front, `module-sources`, [#421](https://github.com/VasoliChatGPTOrg/BookProof/issues/421), [#467](https://github.com/VasoliChatGPTOrg/BookProof/issues/467) |
| Accessibility | `workspace-accessibility` | A revision is open | Validation (first), Review, EPUB, View | Validation arrangement of the editor with the panes `module-structure` (reading order, elements) and, in front, `validation`, whose Problems list the audit, [#421](https://github.com/VasoliChatGPTOrg/BookProof/issues/421) |
| Automation | `workspace-automation` | A revision is open | Automation, Validation, View (EPUB) | Editor; opens on the Automation ribbon ([#598](https://github.com/VasoliChatGPTOrg/BookProof/issues/598)): Plan (`panel-automation`, `automation-import`, `automation-export`), Run (`automation-dry-run` as the primary action, `automation-apply`, `automation-report`); the Automation panel edits, reorders and turns stages on or off. The workspace opens with it (`automation`, [#421](https://github.com/VasoliChatGPTOrg/BookProof/issues/421)) |
| Workspace Designer | `workspace-designer` | A revision is open | View | Editor; ribbon editor `workspace-customize`, #431 |

The table follows the ribbon matrix of [#411](https://github.com/VasoliChatGPTOrg/BookProof/issues/411) with these departures. There is no
separate Structure tab: the EPUB ribbon and the Structure pane carry its commands (#420), so Structure and Accessibility show EPUB in
its place. Edit has the Validation group of the EPUB ribbon instead of the Validation tab. Print follows the later V16 and V17 decision (#427): its own five
ribbons, View and optional Validation, without the ribbons that change the book.

Contextual ribbons (Table, Image, Footnote, Link, Source) follow the selection in every workspace. The header picker
names the open workspace, lists the built-in ones above the layouts and marks the open one; Edit and Compare keep
showing their layout's name.

## Custom workspaces

A custom workspace is a definition over a built-in workspace: the built-in tabs it shows and offers, its own ribbon
tabs with groups of command placements (stable command ID and size), the tab it opens with, and its arrangement of
panels, pins and views. It is kept with the preferences, never in a project or a book.

The header follows the open custom workspace: first the tabs it shows, in its order, then those it offers under More
tabs, then its own ribbon tabs. A built-in workspace shows the tabs in the header's own order (#470). Choosing the
built-in workspace in the picker leaves the custom one that is based on it, with the panels and views as they are.

| Control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Workspace picker / Export workspace | `workspace-export` | Window open | `StudioWindow.CustomWorkspaces`, `BookProof.Ribbon.Contracts/Customization/CustomWorkspaceFile` | Implemented, #432 |
| Workspace picker / Import workspace | `workspace-import` | Window open | `BookProof.Shell/WorkspaceLibrary`, `BookProof.Ribbon.Contracts/Customization/CustomWorkspaces` | Implemented, #432 |
| Workspace picker / Manage workspaces | `workspace-manage` | Window open | `BookProof.Shell/WorkspaceLibrary`, `ManageWorkspacesDialog` | Renames, copies and deletes kept workspaces. The confirmed list is written once, unless another window changed the kept workspaces meanwhile. The open workspace takes its new name; a deleted one gives way to its built-in workspace, #412 |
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
| Book panel / Contents / filter, breadcrumb, missing-target mark, heading-fallback note; levels that fold, Expand all, Collapse all, Reveal current section | `book-contents` | A book is open; the folding stands beside the filter when the contents have levels | `BookProof.Navigation/Contents` (`ReadingContents`, `ContentsList`, `BookContentsPanel`) | Implemented, [#436](https://github.com/VasoliChatGPTOrg/BookProof/issues/436); #414: the entry being read is marked while the text scrolls, the arrow keys go from entry to entry and fold the branches |
| Book panel / Contents / Back | `contents-back` | The reader left an earlier place by a jump: an entry of the contents, a heading, a chapter, a source page, a bookmark, a note or a link | `BookProof.Navigation/Contents/ReadingHistory` | Implemented, #436; #414: it brings back the very lines that were left |
| Book panel / Contents / Forward | `contents-forward` | Back was used | `BookProof.Navigation/Contents/ReadingHistory` | Implemented, #436 |
| Previous heading, Next heading, through every chapter in reading order | `read-previous-heading`, `read-next-heading` | A book source is selected; before the first and after the last heading it says so | `BookProof.Navigation/Contents/HeadingNavigator` | Implemented, [#414](https://github.com/VasoliChatGPTOrg/BookProof/issues/414) |
| Bookmarks panel / filter, state (exact, moved, ambiguous, missing), reading progress | `bookmark-add`, `bookmark-go`, `bookmark-remove` | A book is open | `StudioWindow.Bookmarks`, `Core/Workspace/BookBookmarks`, `Core/Workspace/ReadingProgress` | Implemented, [#437](https://github.com/VasoliChatGPTOrg/BookProof/issues/437) |
| View / Display / Previous source page | `source-page-previous` | A book source is selected; says when the book has no page list and no page markers | `StudioWindow.SourcePages`, `Core/Editing/Contents/SourcePages` | Implemented, [#435](https://github.com/VasoliChatGPTOrg/BookProof/issues/435) |
| View / Display / Next source page | `source-page-next` | As above | `StudioWindow.SourcePages` | Implemented, #435 |
| View / Display / Go to source page (label dialog) | `source-page-go` | As above | `StudioWindow.SourcePages`, `Dialogs/Pages/SourcePageDialog` | Implemented, #435 |
| Break the reading flow at source page markers | `reading-break-at-pages` | Several or automatic reading columns; with one column it asks for columns first | `ReadingFields`, `ReadingColumns`, `DocumentFlowPanel` | Implemented, [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434): off unless the reader chooses it, kept with the reading preferences |
| Bookmarks panel / Rename bookmark | `bookmark-rename` | A bookmark is selected | `StudioWindow.Bookmarks` | Implemented, #437 |

### Reading ribbon

The Reading workspace opens on its Reading ribbon, with Annotations and View; the header keeps its tab order, so both follow View.
The ribbon places the existing commands above and gives the reading preferences direct fields; it renders nothing of its own
([#441](https://github.com/VasoliChatGPTOrg/BookProof/issues/441)).

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Navigation / Clean screen: hides the ribbon, panels, tools and status bar; the top edge reveals the ribbon over the book; Escape restores. A bar in the corner keeps the contents, the previous and next screen, the marks, a note, the drawing tools and Undo, and the page keys turn the screens | `reading-clean` | Always | `StudioWindow.CleanReading`, `BookProof.Reading/Panels/CleanReadingBar` | Implemented, [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434); the bar is part of #439; #414: its contents open in a drawer at the left edge and close with the choice, with Escape and with a press on the page |
| Navigation / Contents | `toggle-panel:book` | As its owner | `StudioWindow.ReadingRibbons` | Implemented, #441; Find in EPUB is on Home ([#746](https://github.com/VasoliChatGPTOrg/BookProof/issues/746)) |
| Navigation / Beginning, End of book | `read-first`, `read-last` | The reading side has spine documents | `ReadingNavigationCommands`, `StudioWindow.ReadingRibbons` | Implemented, #441 |
| Navigation / Previous, Next screen | `read-previous-screen`, `read-next-screen` | As above; says so when no reading view is open | `ReadingNavigationCommands`, `ReadingFields`, `ReadingScreens` | Implemented, #441; #434: a turn begins with a whole band of columns or a whole line, no line is passed over, and it goes on into the neighbouring chapter |
| Navigation / Previous, Next chapter | `read-previous-chapter`, `read-next-chapter` | As above; at either end of the spine it says so and stays | `ReadingNavigationCommands`, `StudioWindow.ReadingRibbons` | Implemented, #441 |
| Chapters / Previous heading, the section being read, Next heading | `read-previous-heading`, `read-next-heading` (field `ReadingContents`) | As their owners; the field names the section and opens the contents in front of the text | `StudioWindow.Explorer`, `BookProof.Navigation/Contents/ContentsFlyout` | Implemented, [#414](https://github.com/VasoliChatGPTOrg/BookProof/issues/414) |
| Chapters / Back, Forward, Add bookmark, Bookmarks | `contents-back`, `contents-forward`, `bookmark-add`, `toggle-panel:bookmarks` | As their owners | `StudioWindow.ReadingRibbons` | Implemented, #441 |
| Typography / Reading style, Font, Zoom, Line spacing, Justify, Reading settings | `reading-justify`, `reading-settings` (fields `ReadingFontField`, `ReadingScaleField`, `ReadingLeadingField`) | Always; local reading preferences | `ReadingNavigationCommands`, `StudioWindow.ReadingRibbons`, `ReadingPreferences` | Implemented, #441 |
| Flow / Text width, Columns (automatic, one to six), Fit width | `reading-fit-width` (fields `ReadingWidthField`, `ReadingColumnsField`) | Always; columns show the continuous flow | `StudioWindow.ReadingRibbons`, `ReadingColumns`, `DocumentFlowPanel` | Implemented, #441; columns [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434): bands of the viewport's height read column by column, a fixed count yields to a narrow pane, a resize keeps the block at the top |
| Source pages / Page markers, Previous, Go to, Next, Break columns at source pages | `toggle-page-markers`, `source-page-previous`, `source-page-go`, `source-page-next`, `reading-break-at-pages` | As above | `DocumentFlowCommands`, `SourcePageCommands`, `ReadingNavigationCommands` | Implemented, #435, placed by #441; the break is part of #434 |
| Dictionary / Look up word | `dictionary-popup` (F4) | An XHTML source without an invalid draft | `BookProof.Lexicon/Reading` (`DictionaryPopupCommand`, `DictionaryPopupView`), `AnchoredView` | Implemented, #440: the word at the caret, or the first word of the selection, in a popup beside it. The popup takes the focus for typing another word, and Escape returns it to the text. *Highlight* and *Add note* mark the selection or the word as annotations of the project |
| Dictionary / On click | `dictionary-on-click` | Always; kept for the next start | `DictionaryClickChoice`, `DictionaryPopupCommand.AnswerClickAsync` | Implemented, #440: a click or a tap on a word of the Reading workspace shows it without taking the focus. Links, selections, drawing, an open paragraph and the other workspaces keep their clicks, and so does a reader without a dictionary |
| Dictionary / Dictionary settings | `dictionary-lookup` | As Look up word | `DictionaryLookupCommand`, `DictionaryLookupDialog` | Implemented, #440, placed by #441: the dialog that adds and removes dictionaries |
| Dictionary / Language | `dictionary-language:<language>` | Always; `auto` and the languages of the imported dictionaries; kept for the next start | `DictionaryLanguageChoice` | Implemented, #440: *Auto* follows the nearest `lang` or `xml:lang` of the word |

## Annotations

Annotations belong to the project, never to the book's markup: each change is one Undo step and the book's bytes stay as they are.
The Annotations ribbon of the Reading workspace ([#441](https://github.com/VasoliChatGPTOrg/BookProof/issues/441)) places these
commands beside the shared registry, Search Everywhere and the annotations tool.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Text marks / Highlight, Underline, Add note (note and color) | `annotate-highlight`, `annotate-underline`, `annotate-note` | Text is selected in an open resource | `StudioWindow.Annotations`, `Core/Workspace/ReadingAnnotations`, `EditingSession.ChangeAnnotations` | Implemented, [#438](https://github.com/VasoliChatGPTOrg/BookProof/issues/438) |
| Annotations tool / search, state (moved, ambiguous, missing), Go to, Edit, Remove, Show | `panel-annotations`, `annotation-go`, `annotation-edit`, `annotation-remove`, `annotations-show` | An annotation is selected; Go to and Remove also take the ink of a block | `AnnotationDisplayCommands`, `StudioWindow.Annotations`, `BookProof.Reading/Panels/ReadingTools.Annotations` | Implemented, #438; the ink of every block, also of a text that is gone, is part of #439 |
| Margins / none, left, right, both, wider, narrower | `annotation-margin-none`, `annotation-margin-left`, `annotation-margin-right`, `annotation-margin-both`, `annotation-margin-wider`, `annotation-margin-narrower` | Always | `AnnotationDisplayCommands`, `DocumentFlowPanel.Notes` | Implemented, #438 |
| Annotations ribbon / Color swatches: the color of the next highlight, underline or note | `annotation-color:yellow`, `annotation-color:green`, `annotation-color:blue`, `annotation-color:pink` | Always; saved with the project's annotation display | `AnnotationDisplayCommands`, `StudioWindow.ReadingRibbons`, `AnnotationDisplay.Color` | Implemented, #441 |
| Annotations ribbon / Margins: side and width fields | fields `AnnotationMarginSideField`, `AnnotationMarginWidthField` | Always | `StudioWindow.ReadingRibbons` | Implemented, #441 |
| Annotations ribbon / Ink: color swatches, line width, settings of every tool | `ink-color:amber`, `ink-color:red`, `ink-color:blue`, `ink-color:green`, field `InkWidthField`, `ink-settings` | An XHTML document is open in Design | `BookProof.Reading/Ink` (`InkBrushCommands`, `InkBrushStore`), `InkBrushDialog`, `ReadingFields` | Implemented, #439: each tool has its own brush, which the reader keeps for the next start |
| Annotations ribbon / Draw, Review: pen, pencil, marker, eraser, Show, Undo, bookmarks | `ink-pen`, `ink-pencil`, `ink-marker`, `ink-eraser`, `annotations-show`, `undo`, `bookmark-add`, `toggle-panel:bookmarks` | As their owners | `AnnotationDisplayCommands`, `StudioWindow.ReadingRibbons` | Implemented, #441 |

## Accessibility

The audit reads the revision's XHTML, including valid drafts, and changes nothing. Its findings name what is missing at an exact
element; they never invent alternative text. Contrast (WCAG 2, 1.4.3) is audited for the colors that stylesheets and style attributes state. Text over an
image or in a see-through color has no finding, and the audit says so. Neither has a document with a remote, missing or importing
stylesheet. Rules under a condition such as `@media` are not read.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| EPUB / Validation / Accessibility audit: book and document language, image alternatives, SVG names, empty, skipped and repeated headings, links without text, tables without headers, text with too little contrast; Go to the exact element | `accessibility-audit` | A revision is open | `StudioWindow.AccessibilityAudit`, `Core/Review/Accessibility/AccessibilityAudit` | Implemented, [#468](https://github.com/VasoliChatGPTOrg/BookProof/issues/468); contrast [#421](https://github.com/VasoliChatGPTOrg/BookProof/issues/421) |

## Validation ribbon

One Validation ribbon ([#470](https://github.com/VasoliChatGPTOrg/BookProof/issues/470)) is shown in Structure, Review,
Publishing, Accessibility (where it opens first) and Automation, and offered in Print and Compare. Edit keeps the
Validation group of its EPUB ribbon. Every control is the registered command, so each workspace reaches the same
validation result, Problems list, severity and category filters and report. Each kind of check stays a separate command with its own
result; none of them stands in for another.

The Problems table also lists the latest accessibility audit from the same registry (#602). The severity filter applies
to both sources. The search field filters the displayed text, severity, category, status and location (#464). A validation
category or the Previous and Next commands scope navigation to validation problems.
Audit rows have a separate count and show when their input is stale. Open source selects the audited range while its
result and draft are current.

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Checks / Validate EPUB (internal checks of the committed revision) | `validation` | A revision is open | `StudioWindow.Review`, `Core/Review/ReviewAnalysis` | Implemented |
| Checks / Cancel (the running validation; the last completed result stays with its own state; the same command is placed in Edit's EPUB ribbon Validation group) | `validation-cancel` | A validation is running | `StudioWindow.ValidationRibbon`, `Status/WorkProgress` | Implemented, #470 |
| Checks / Validate source (syntax of the active source) | `validate-active-source` | A source is active | `SourceNavigator` | Implemented, [#409](https://github.com/VasoliChatGPTOrg/BookProof/issues/409) |
| Checks / Accessibility audit | `accessibility-audit` | A revision is open | `StudioWindow.AccessibilityAudit`, `Review/ProblemsPanel` | Findings appear in both the audit dialog and Problems ([#468](https://github.com/VasoliChatGPTOrg/BookProof/issues/468), [#602](https://github.com/VasoliChatGPTOrg/BookProof/issues/602)) |
| Checks / EPUBCheck | `validation-epubcheck` | Never: EPUBCheck is not included, and the command says so instead of reporting a result | `StudioWindow.ValidationRibbon` | Explicitly unavailable, [#151](https://github.com/VasoliChatGPTOrg/BookProof/issues/151) |
| Checks / Preflight | `print-preflight` | A revision is open | `PrintModel/PrintRibbons`, `StudioWindow.PrintOutput`, `Print/PrintPreflightReport` | Implemented: lists what the current print holds and what could not be printed as stated, [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Findings / Problems | `focus-validation` | Always | `StudioWindow` docking | Implemented |
| Findings / Previous and next problem | `problem-previous`, `problem-next` | Listed validation problems, or listed current audit findings when the Problems table is filtered to the Accessibility Audit category. A stale audit keeps its rows and disables stepping. | `StudioWindow.Problems`, `Review/ProblemsPanel` | Implemented, #470 |
| Findings / Severity (all, errors, warnings, suggestions) | `problem-filter-all`, `problem-filter-errors`, `problem-filter-warnings`, `problem-filter-suggestions` | A revision is open | `StudioWindow.ValidationRibbon`, `Review/ProblemsPanel` | Implemented, #470 |
| Findings / Category (all, links and IDs, CSS, notes, pages, package, markup, original audit); combines with the severity filter | `problem-category-all`, `problem-category-links-ids`, `problem-category-css`, `problem-category-notes`, `problem-category-pages`, `problem-category-package`, `problem-category-markup`, `problem-category-original-audit` | A revision is open | `BookProof.Findings/ValidationCategoryCommands`, `Commands/ValidationCategoryMenu`, `Review/ProblemsPanel`, `Core/Review/Inspection/ValidationRuleFamily` | Implemented, #470 |
| Findings / counter: committed severity totals from the same published validation as Problems, stale while drafts or changes are not validated | `StudioValidationCounter` | Always | `StudioWindow.Validation` | Implemented, #470 and #602 |
| Findings / category counter: findings of the same validation by rule family, stale with the severity counter | `StudioValidationCategoryCounter` | A completed validation lists findings | `StudioWindow.ValidationRibbon` | Implemented, #470 |
| Profiles / Validation profile (EPUB 3, EPUB 2, Custom) | `validation-epub3`, `validation-epub2`, `validation-profile` | A revision is open | `StudioWindow.Review` | Implemented |
| Profiles / Export report (HTML, JSON, text) | `report-html`, `report`, `report-text` | A validation result exists | `StudioWindow.FileOperations`, `Core/Review/ValidationReport` | Implemented |

## Verification

| Evidence | Test |
| --- | --- |
| Catalog invariants, legacy migration and defensive restore | `CoreSuite.Workspaces` |
| Own ribbon tab and arrangement per workspace, draft and book bytes unchanged, picker, reopening a project | `ShellChecks.Workspaces` |
| Mode commands and workspaces stay consistent; unavailable workspaces explain why | `ShellChecks.Workspaces` |
| Panes of Styles, References, Accessibility and Automation; what the reader closes stays closed in the project, another window and the exported workspace; a read-only book is refused | `ShellChecks.PurposeWorkspaces`, on small screens `SingleViewTests.PurposeWorkspace` |
| Reference visibility, at least one reference, hidden is not removed, reopening a project | `ReferenceChecks.ReferenceSources` |
| Contents filter with ancestors, breadcrumb, missing targets, heading fallback, back and forward history | `CoreSuite.Contents`, `NavigationChecks.BookContents` |
| Bookmark states after edits, renaming, filter, reading progress | `CoreSuite.Bookmarks`, `NavigationChecks.Bookmarks` |
| Source pages from the page list and markers, Roman and repeated labels, unresolved entries, next, previous and go to | `CoreSuite.Contents`, `SynchronizationChecks.SourcePages` |

## All twelve workspaces together (#471)

| Requirement | Evidence |
| --- | --- |
| Every command with its handler, owner, placements, tests, documents, document states and editions | [Command matrix](command-matrix.md), held by `ShellChecks.CommandMatrix` and `CommandMatrixTests`; no command is without a test or a description (#604) |
| Ribbon, menu, search and shortcut agree for EPUB, Code and PDF | `ShellChecks.CommandMatrix`: “Content commands follow both books, PDF focus and the return to editing” and “The states of the command matrix tell an empty project, Design, Code and a scan apart”; every surface asks the same router |
| A refused command changes nothing | `ShellChecks.CommandMatrix`: “Every catalog command is found by the command search under its title, and a command that is unavailable changes nothing when it is invoked” |
| No control cut off, unnamed or covered by another | `ShellChecks.WorkspaceMatrix`: every workspace with every ribbon it shows at 480, 800, 1040, 1440 and 1920 DIP in English, both Serbian scripts and Hebrew, which mirrors the window; the four themes and the scales of 100, 150 and 200 percent take turns |
| Session transitions keep drafts and books | The same walk with a valid and an invalid draft; `ShellChecks.Workspaces`; `ProofingChecks.PurposeWorkspaces` for one session through Structure, Review and Publishing up to the exported book |
| Custom workspace round trip | `ShellChecks.CustomWorkspaces`, [Custom workspaces](#custom-workspaces) |
| Reading and Print keep their own state, and neither reaches the book | `ShellChecks.WorkspaceMatrix`: “Reading settings and print settings do not reach each other, and neither reaches the exported book” |
| Keyboard, high contrast, icon scale | `ShellChecks`: the keyboard route through document and ribbon tabs, high contrast tokens, icons at 100, 150 and 200 percent |
| Touch, phone and tablet | `SingleViewTests` ([platforms](../../PLATFORMS.md#browser-android-and-ios)) |
| Pictures for a person's review | `--capture-gui` writes `workspace-<name>-<theme>-<size>` for all twelve: the normal width in four themes and the narrow one in the light theme |

At the smallest window of 480 DIP the document tabs scroll in one row and the chosen one stays in view, the title of a pane shortens
before its buttons leave the pane, and the actions of a correction stand under its two texts. The status bar takes more rows while its
parts do not fit (#61, #573). Where a pane is half of a phone, its header keeps Code, Split and Design; the comparison and the
maximized editor stay on the ribbon.

One fault is known and waits for the owner's word on the pictures that it changes: on the Home tab the lists are 3 DIP too high, so
the second row of commands reaches into the captions Font and Structure (#399).

Not covered by an automated check, by platform:

| Platform | What stays open |
| --- | --- |
| Windows | Printing on a real printer; the tests check the job and not the paper ([printing](../../PLATFORMS.md#printing-418)) |
| macOS | The native open and save panels, and the report beside an installed, signed bundle (#63) |
| Linux | Printing on a real printer; CUPS is checked with stand-ins |
| Browser | [What differs from the desktop](../../PLATFORMS.md#what-differs-from-the-desktop) |
| Android, iOS | No print engine, so no print preview and no PDF; print settings can be edited ([editions](../EDITION-MATRIX-671.md)) |
| All | A screen reader that a person listens to: the checks read names, roles and focus order only |

## Overview dialogs outside the ribbons

These commands are in the command catalog and the command search; they have no ribbon button yet (placement is an open
design decision). The complete list of commands with handlers, placements and tests is the generated
[command matrix](command-matrix.md) ([#471](https://github.com/VasoliChatGPTOrg/BookProof/issues/471)).

| Command | Title | Availability | Owner | State |
| --- | --- | --- | --- | --- |
| `publication-readiness` | Publication readiness | Always; states a missing EPUB revision | `Core/Publishing/PublicationReadiness`, `StudioWindow.Publication`, `PublicationReadinessDialog` | Implemented: checks that block exactly where the export refuses; settles a check or exports through the existing commands, [#465](https://github.com/VasoliChatGPTOrg/BookProof/issues/465); placed in the Publishing ribbon's Export group (#600) |
| `automation-dry-run` | Dry run plan | A revision with a plan of at least one stage, while no dry run runs | `Core/Preparation/Automation` (`AutomationPipeline`), `StudioWindow.AutomationPanel` | Implemented (#598, UI of #469): runs the enabled stages over copies of the Revision with per-stage progress and Cancel; lists what each stage did, the changed documents and each one's exact changed lines; changes nothing |
| `automation-apply` | Apply chosen stages | A current dry run without a refused stage and with a chosen stage that ran | `EditingSession.ApplyAutomationAsync`, `StudioWindow.AutomationPanel` | Implemented (#598): writes the chosen stages as one undoable step; a stale or foreign preview is refused unwritten; single changes can be chosen across chained stages |
| `automation-import`, `automation-export` | Import plan, Export plan | Import always; export with at least one stage | `AutomationPlanFile` (`.bpautomation`), `StudioWindow.AutomationPanel` | Implemented (#598): a versioned plan file written atomically away from protected inputs; an unusable file changes nothing and is explained |
| `automation-report` | Export report | A dry run is shown and none runs | `AutomationRunReports` (`.json`), `AutomationSession.ExportReportAsync`, `StudioWindow.AutomationPanel` | Implemented ([#429](https://github.com/VasoliChatGPTOrg/BookProof/issues/429)): every stage with its result or its refusal, every proposed change with its rule, its text before and after and whether it is written, rejected or builds on a rejected one, and the documents Apply would write. The book is named without its folder; nothing changes |
| `automation-add-text`, `automation-add-css`, `automation-add-html`, `automation-add-move` | Add text rules, Add CSS rules, Add HTML rules, Add a declaration move | A revision, while no dry run runs and the plan has room for a stage | `AutomationStageCommands`, `AutomationPanel` | Implemented ([#709](https://github.com/VasoliChatGPTOrg/BookProof/issues/709)): "New stage" of the Automation ribbon and the buttons of the panel run the same command |
| `automation-edit`, `automation-move-up`, `automation-move-down`, `automation-toggle`, `automation-remove` | Edit, move, switch on or off and remove a stage | A stage is chosen in the panel and no dry run runs | `AutomationStageCommands`, `AutomationPanel` | Implemented (#709): the same commands on the Automation ribbon and in the panel |
| `automation-cancel` | Cancel run | A dry run runs | `AutomationStageCommands`, `AutomationPanel` | Implemented (#709): stops the dry run; the plan stays |
| `find-keep`, `find-kept` | Save this search, Saved searches | A search is entered; a search is saved | `KeptSearchCommands`, `FindSession`, `FindPanel` | Implemented (#709): a saved search keeps its text, target and options while the project is open and searches the book as it is then. Its menu also removes it |
| `workspace-choose` | Workspaces | Always | `WorkspaceLayoutPicker` | Implemented (#709): opens the gallery of the header, as Alt+W does; on the Home ribbon and in command search |
| `assistant-connect`, `assistant-permissions`, `assistant-activity` | Connect AI, AI permissions, AI activity | Book in focus | `AssistantCommands` | Desktop connects to a local MCP client only with consent. Permissions and activity remain available offline. A hidden book refuses a new connection (#725). |
| `metadata`, `metadata-language`, `metadata-identifier` | Edit book metadata, Book language, Identifiers | An EPUB revision without a draft of its package document | `PackageCommands`, `EpubStructureEditor.EditMetadataAsync`, `MetadataDialog` | Implemented ([#746](https://github.com/VasoliChatGPTOrg/BookProof/issues/746)): one form, opened at the title, the language or the identifier |
| `insert-symbol`, `insert-code-point` | Special character, Unicode code point | An editable revision | `TypographyCommands`, `TypographyWorkflows.InsertSymbolAsync`, `UnicodeInsertionDialog` | Implemented (#746): one dialog, opened at the search of its characters or at the field for a code point |
| `image-replace`, `image-alt`, `image-size` | Replace image, Alternative text, Size | An editable revision with an image at the selection | `ImageCommands.Selected`, `RichContentWorkflow.EditImageAsync`, `SourceImageDialog` | Implemented ([#748](https://github.com/VasoliChatGPTOrg/BookProof/issues/748)): one dialog, opened at the file, at the alternative text or at the size |
| `table-properties` | Table properties | An editable revision with the selection in a table | `TableCommands.Selected`, `RichContentWorkflow.EditTableAsync`, `SourceTableDialog` | Implemented (#748): the operations on the selected table, as `insert-table` shows them inside a table |
| `edit-link`, `footnote-edit` | Edit link, Edit reference | An editable revision with the selection in a link or at a note | `LinkCommands.Selected`, `ApparatusCommands.Selected`, `RichContentWorkflow` | Implemented (#748): the dialog of the link or of the note at the selection; neither command inserts a new one |
| `mini-toolbar` | Mini toolbar | Always | `SelectionToolbar`, `AnchoredView`, `StudioWindow.SelectionToolbar` | Implemented (#748): turns the commands over text selected with the mouse or a pen on and off; the choice is saved with the project |
| `structure-overview` | Structure overview | An EPUB revision | `ContentsCommands`, `BookProof.EpubStructure/Structure` (`StructurePanel`, `BookStructure`, `StructureReading`), `StudioWindow.Metadata` | Implemented ([#463](https://github.com/VasoliChatGPTOrg/BookProof/issues/463)): shows the docked Structure pane (`module-structure`), which the Structure workspace opens with. The pane links the table of contents, the reading order, the files of the manifest, the blocks of the chosen document and the links of its file. It reads valid drafts, names broken references, follows the caret in Code and Design, opens the exact place of what is chosen and starts the commands below for it. Contents entries and manifest items are edited with `toc` and `edit-manifest`, which the pane offers too. Covered by `EpubStructureSuite.StructurePane`, `EpubStructureSuite.BookStructure` and `NavigationChecks.StructurePane`. |
| `file-merge-next` | Merge the selected document with the next one | A file of the revision is selected in Book | `EpubFileCommands`, `EpubStructureEditor.ChangeFileAsync`, `BookProof.EpubNavigation/Files` (`BookFiles.Chapters`, `ContentMove`) | Implemented (#463): the next document of the reading order joins the selected one in one undoable step. Contents, guide, page list, links, notes, citations, bookmarks and other marks follow their text; IDs that both documents use get a new one. Covered by `EpubNavigationSuite.Chapters` and `EpubStructureSuite.FileCommands`. |
| `move-blocks-previous`, `move-blocks-next` | Move the selected blocks to the previous document, Move the selected blocks to the next document | An editable text selection | `EpubFileCommands`, `EpubStructureEditor.MoveBlocksAsync`, `BookFiles.Chapters` | Implemented (#463): the selected blocks go to the end of the previous document or to the beginning of the next one, with everything that points at them, in one undoable step. Covered by `EpubNavigationSuite.Chapters`, `EpubStructureSuite.FileCommands` and `NavigationChecks.StructurePane`. |
| `file-add-document:<path>`, `file-rename:<path>`, `file-remove:<path>`, `file-move-up:<path>`, `file-move-down:<path>`, `file-merge-next:<path>` | The titles of the commands for the selected file | An EPUB revision | `EpubFileCommands.RegisterChange` | Implemented (#463): the commands of the Structure pane for the file they name, whatever is selected in Book. Covered by `EpubStructureSuite.StructurePane` and `EpubStructureSuite.FileCommands`. |
| `dictionary-lookup` | Look up word in dictionary | An XHTML source without an invalid draft | `BookProof.Lexicon` (`LexicalLookup`, `StarDictDictionary`, `LexicalDictionaryLibrary`, `DictionaryLookupCommand`, `DictionaryLookupDialog`) | Implemented read-only (#440): word and language at the caret, imported StarDict dictionaries with attribution, missing word/dictionary/unreadable file states; in the Reading ribbon (#441), the Design context menu and command search |
| `reference-usage` | Used sources | References enabled and a revision with a project bibliographic library | `ReferenceCommandBindings`, `BookProof.References/Usage` (`SourcesPanel`, `ReferenceUsage`, `ReferenceUsageNavigation`), `StudioWindow.ReferenceCommands` | Implemented (#467): shows the docked Sources pane (`module-sources`) with its search. The pane lists the records of the library, the places that cite the chosen one in reading order with their locators, lost places and the generated bibliography. It follows the caret in Code and Design and starts the citation commands for what is chosen. Covered by `ReferenceSuite.SourcesPanel`, `ReferenceSuite.Usage` and `ReferenceChecks.ReferenceUsage`. |
| `reference-usage:<citation>`, `add-citation:<record>`, `edit-citation:<citation>`, `unlink-citations:<citation>` | Used sources, Add citation, Edit citation, Unlink citations | A citation or a record of the project's library | `ReferenceCommandBindings.RegisterPlaces`, `CitationCommands` | Implemented (#467): the commands of the Sources pane for the citation or the record they name, wherever the caret is. Each change is one undoable step, and unlinking keeps the text. Covered by `ReferenceSuite.PlaceCommands`. |
| `source-coordinates` | Source coordinates | A revision with a loaded scan | `ReferenceCommandBindings`, `BookProof.References/Coordinates/Capture` (`ScanMarkerReader`, `ScanMarkerPlacements`, `ReferenceCapture`), `ReferenceNavigationCommands`, `SourceCoordinatesDialog` | Implemented (#607): defines A/B or printed-page schemes for the scan's edition, imports markers from the scan's text layer with provenance (PDF and printed page, exact evidence, observed/inferred/verified), verifies, corrects and adds labels as single Undo steps, and opens a coordinate on its scan page and at its anchored text; command search only |
| `reference-locators` | Reference locators | A revision whose project defines a reference scheme | `ReferenceCommandBindings`, `BookProof.References/Coordinates/Navigation` (`ReferenceMap`, `ReferenceNavigation`, `ReferenceExport`), `ReferenceNavigationCommands`, `ReferenceLocatorDialog` | Implemented (#608): finds labels and ranges such as A51, B75, 514a or A51–53 in one or every scheme and reports found, ambiguous, incomplete, unplaced and missing locators; shows a found locator in Code; copies the selected quotation with its locators; optionally shows the canonical references at the caret in the status bar beside the source and print pages; exports a separate EPUB copy with readable markers and, for one source pagination, the page list; command search only |
| `compare-editions` | Compare editions | A revision whose project defines a reference scheme | `ReferenceCommandBindings`, `BookProof.References/Coordinates` (`ReferenceComparisons`), `BookProof.Core/References/Comparison` (`ReferenceCorrespondences`), `ReferenceNavigationCommands`, `EditionComparisonDialog` | Implemented (#609): compares a locator across the revision, the read-only original and the loaded scan by equal labels and confirmed correspondences only; lists exact, ambiguous, incomplete, unplaced, missing, one-to-many and conflicting matches; confirms and removes correspondences with their basis as single Undo steps; shows a match in its own pane, or each source's match in its pane, without synchronizing the others; command search only |
| `ink-pen`, `ink-pencil`, `ink-marker`, `ink-eraser` | Draw with pen / pencil / marker, Erase ink strokes | An XHTML document is selected | `BookProof.WorkspaceModel/Ink`, `BookProof.DocumentSurfaces/Ink` (`InkLayer`, `InkContacts`, `InkPlacement`, `DesignInkController`), `StudioWindow.Ink` | Implemented (#439): strokes of the mouse, a pen with its pressure and one finger over the whole Design page, in its margins and on its pictures, anchored to the nearest words or picture; two fingers scroll and zoom; whole-stroke eraser, one Undo step each, saved with the project; offered in the Annotations ribbon (#441), the panel, the clean screen and command search |

## Names that differ from the reference

[#429](https://github.com/VasoliChatGPTOrg/BookProof/issues/429), 23 December 2026: every tab of the twelve workspaces of `BookProof-v17.html` was
opened in a browser and its 702 labels were compared with the interface catalogs. 467 are there word for word, and all 124 print fields have
their key in `PrintSettings.json`. The other labels are values, sample content, window and pane controls of the page itself, or a function
under another name. These are the names that are not obvious:

| Reference | Here |
| --- | --- |
| Structure / Add, Split, Merge chapter(s) | `file-add-document`, `insert-section-break`, `file-merge-next` |
| Structure / Regenerate TOC; IDs & links | `generate-toc`; `validation` with `problem-category-links-ids` |
| Review / Replace all; Exit comparison | `replace-all-proof`; `workspace-edit` |
| Reading / Column flow, Continuous scroll, Break at source markers | the columns field, `continuous`, `reading-break-at-pages` |
| Reading / Look up word on click | `dictionary-on-click` |
| Annotations / Undo annotation | `undo`: a mark is a step of the project's history |
| Compare / Synchronize now, Lock scrolling | `sync-now`, `sync-locked` |
| Publishing / Optimize; Run preflight | `optimize-styles`; `publication-readiness` |
| Publishing / Output profile, Embed fonts, Optimize images | Not planned: the owner left store and output profiles out on 10 December 2026 ([#600](https://github.com/VasoliChatGPTOrg/BookProof/issues/600)) |
| Print / Download conversion report | `print-preflight`, which offers the report, and `print-diagnostics` |
| Accessibility / Run audit | `accessibility-audit` |
| Automation / New rule, Rule library, Regex / script | the stage and rule editors of the Automation panel; regular expressions are bounded and scripts never run ([#469](https://github.com/VasoliChatGPTOrg/BookProof/issues/469)) |
| Automation / Run history | `history`: an applied plan is one step |
| Automation / Export report | `automation-report` |
| Workspace Designer / Save, Import preset, Export preset | `layout-save-as`, `workspace-import`, `workspace-export` |
| Context preview, Design tokens | Tools of the reference page, not of the program |

## Ribbon editor

`workspace-customize` (workspace picker, command palette) opens **Customize workspace and ribbon** on the open custom
workspace, or on a new definition over the open built-in workspace. The name, the opening tab and Undo serve both pages,
Built-in tabs and Own tabs. Every edit is a named control, so nothing needs dragging:

| Control | Effect |
| --- | --- |
| `WorkspaceDesignerName` | Workspace name; a name another kept workspace uses is refused. |
| `WorkspaceDesignerInitial` | The built-in or own tab the workspace opens with. |
| `WorkspaceDesignerBuiltInTabs` | The built-in tabs in the order of the header, then those under More tabs, then the hidden ones the base workspace has. |
| `WorkspaceDesignerTabPlace` | Shows the selected built-in tab in the header, offers it under More tabs, or hides it. |
| `WorkspaceDesignerTabEarlier`, `WorkspaceDesignerTabLater` | Moves the selected built-in tab among the header's tabs or among those under More tabs. |
| `WorkspaceDesignerBlank`, `WorkspaceDesignerReset` | Starts again without any tab, or with the tabs of the built-in workspace. Both remove the own tabs too; the name and the arrangement stay. |
| `WorkspaceDesignerAddTab`, `WorkspaceDesignerAddGroup` | Adds an own tab, or a group in the selected tab. |
| `WorkspaceDesignerSearch`, `WorkspaceDesignerCatalog`, `WorkspaceDesignerAddCommand` | Finds a catalog command and places it in the selected group. |
| `WorkspaceDesignerEntryName`, `WorkspaceDesignerSize` | Renames the selected tab or group; sets a placement to large, small or icon only. |
| `WorkspaceDesignerMoveUp`, `WorkspaceDesignerMoveDown`, `WorkspaceDesignerRemove` | Reorders or removes the selected entry. |
| `WorkspaceDesignerUndo` | Steps back through the edits of this session of the dialog. |
| `WorkspaceDesignerStructure` (drag) | Dragging a row onto another carries it there (`CustomRibbonEditing.Drop`): a placement to a place in its own or another group, a group to another place or tab, a tab to another tab's place. A drop that would repeat a command in a group, or exceed a limit, changes nothing. Move earlier / later remain the keyboard form. |
| `WorkspaceDesignerPreview` | The selected own tab drawn by the ribbon's renderer (`CustomRibbonTabs`), so sizes, icons and availability are those the header will show. It is display only and its controls leave the command registry when the drawing is replaced or the dialog closes. |

Save is available only while `CustomWorkspaces.Validate` accepts the definition. A saved definition replaces the kept
one with the same identity (otherwise it is added) and opens at once; Cancel keeps the ribbon and the kept workspaces.
Placing a command never moves or copies its handler: the custom tab's control is registered for the same command.
Regression: "The ribbon editor builds a workspace's own tab from the command catalog by buttons alone…" and
`CustomWorkspaceSuite` "Dragging a ribbon entry carries a placement to another group…" and "A built-in tab moves between
the header, More tabs and hidden…"; `ShellSuite` "The workspace designer orders and places built-in tabs…"; and the GUI check "A
workspace of one's own orders the header, offers tabs under More tabs…".

## Print ribbons

The Print workspace shows five ribbons of its own before View: Page Layout, Typography (`StudioRibbonTab.Typesetting`),
Preparation, Book Matter and Print Output ([#442](https://github.com/VasoliChatGPTOrg/BookProof/issues/442)), one for
each `PrintSettingGroup` and named after it. Their layout is the print model table `PrintModel/PrintRibbons`: each command's
stable ID, owning issue and binding (`PrintRibbonBinding`: the registry setting it edits, states, flips or reveals, the
or the category it opens), and each visual group's large commands and fixed grid of at most two rows of
small commands, icons and compact fields. `Commands/Print/PrintRibbonCommands` adds the title, short label and icon;
`Studio/Ribbon/Print/StudioWindow.PrintRibbon` draws the tabs with the ribbon's renderer and its adaptive group sizes,
and `StudioWindow.PrintRibbonFields` the compact fields. The settings inspector follows the open print ribbon to the
categories of its group. No workspace other than Print offers them.

**The print engine reads the profile** ([#417](https://github.com/VasoliChatGPTOrg/BookProof/issues/417)): the preview
([#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446)), Export PDF
([#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418)) and Preflight
([#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461)) show and write one print of the revision with its
drafts. A command bound to the profile changes only the project's print profile, as one step of the settings
inspector's undo history (`PrintProfileHistory`), so Undo and Redo in the inspector take back a ribbon edit exactly
like an inspector edit; successive values of one field are one step, as in the inspector. No command changes a book or
a draft. No command waits for a missing part any more: Print, the last one, works since
[#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418) reaches the printers of the platform.

The settings the V17 reference edits in the ribbon itself are compact fields (orientation, binding edge, gutter,
columns, column gap, font, size, first-line indent, line height, space before and after, punctuation, transliteration,
cover mode, contents placement, header, footer, PDF format, imposition, duplex, sheet orientation, range, copies): the
command's glyph, a number box with the setting's range and step or a choice of its translated values, and the setting's
unit. Each shows the value the inspector resolves with the book's CSS and says in its tooltip where that value comes
from. Run from elsewhere, such as the command search, the same command reveals the setting in the inspector. Advanced
settings stay in the inspector. Print offers the shared [Validation ribbon](#validation-ribbon) as an optional ribbon.

| Ribbon / group | Stable ID | Title | Status | Owner |
| --- | --- | --- | --- | --- |
| Page Layout / Profile | `print-profile` | Print profile | Offers the kept presets, a profile file import, the metadata of an OPF file and a cover to embed | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Page Layout / Profile | `print-profile-save` | Save print profile | Works on the project print profile | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Page Layout / Profile | `print-profile-new` | New print profile | Works on the project print profile | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Page Layout / Profile | `print-profile-duplicate` | Duplicate print profile | Works on the project print profile | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Page Layout / Profile | `print-profile-export` | Export print profile | Works on the project print profile | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Page Layout / Page setup | `print-paper` | Paper size | Opens the V17 paper menu: the favorites, the sizes used last and the common formats with their exact dimensions, the current one marked, each one undoable edit of the profile. More paper sizes and Custom dimensions open the paper catalog; the command search reveals the paper picker in the Print inspector | [#415](https://github.com/VasoliChatGPTOrg/BookProof/issues/415), [#445](https://github.com/VasoliChatGPTOrg/BookProof/issues/445) |
| Page Layout / Page setup | `print-margins` | Margins | Opens the V17 margin menu: every preset with its sketch and exact edges, the current one marked, each one undoable edit of the profile. Custom margins, and the command search, reveal the editable edges in the Print inspector | [#416](https://github.com/VasoliChatGPTOrg/BookProof/issues/416) |
| Page Layout / Page setup | `print-orientation` | Orientation | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Page Layout / Page setup | `print-page-setup` | Advanced page setup | Opens the category in the Print inspector | [#443](https://github.com/VasoliChatGPTOrg/BookProof/issues/443) |
| Page Layout / Page setup | `print-sections` | Chapter and section breaks | Reveals and focuses the chapter separator in the Print inspector; the print marks detected chapter starts with its break and rule in the output copy ([#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#453](https://github.com/VasoliChatGPTOrg/BookProof/issues/453) |
| Page Layout / Binding | `print-binding-edge` | Binding edge | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#416](https://github.com/VasoliChatGPTOrg/BookProof/issues/416) |
| Page Layout / Binding | `print-gutter` | Gutter | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#416](https://github.com/VasoliChatGPTOrg/BookProof/issues/416) |
| Page Layout / Columns | `print-columns` | Columns | Compact field: shows the resolved value and edits it in the project print profile. A stated count lays every document of the book out in that many columns, which continue from page to page, and takes the book's own body columns away; the pages the print generates outside the book's documents (title page, contents, collected notes, an index without a section of its own) stay in one column (`PrintColumnStyle`) | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444), [#588](https://github.com/VasoliChatGPTOrg/BookProof/issues/588) |
| Page Layout / Columns | `print-column-gap` | Column gap | Compact field: shows the resolved value with its unit and edits it in the project print profile. It is the gap of the stated columns, or replaces the gap of the book's own body columns where the profile states no count (`PrintColumnStyle`) | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444), [#588](https://github.com/VasoliChatGPTOrg/BookProof/issues/588) |
| Page Layout / Preview | `print-view-single` | Single page | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-view-facing` | Facing pages | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-view-multiple` | Multiple pages | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-fit-page` | Fit page | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-previous-page` | Previous printed page | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-next-page` | Next printed page | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-actual-size` | Actual size | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Preview | `print-margin-guides` | Margin guides | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Page Layout / Settings | `print-page-offsets` | Page offsets | Reveals and focuses the setting in the Print inspector; the print moves odd and even pages by it (`PrintMargins`) | [#416](https://github.com/VasoliChatGPTOrg/BookProof/issues/416) |
| Page Layout / Settings | `print-inspector` | Print settings inspector | Shows the Print inspector at the category it lists, which follows the open ribbon | [#443](https://github.com/VasoliChatGPTOrg/BookProof/issues/443) |
| Typography / Fonts | `print-font-family` | Print font | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print engine sets a stated font over the book's, followed by the default generic family | [#447](https://github.com/VasoliChatGPTOrg/BookProof/issues/447) |
| Typography / Fonts | `print-font-size` | Print font size | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print engine uses a stated size as the base size and rescales the book's absolute sizes to it unless source sizes are preserved | [#447](https://github.com/VasoliChatGPTOrg/BookProof/issues/447) |
| Typography / Fonts | `print-font-grow` | Increase print font size | Works on the project print profile | [#447](https://github.com/VasoliChatGPTOrg/BookProof/issues/447) |
| Typography / Fonts | `print-font-shrink` | Decrease print font size | Works on the project print profile | [#447](https://github.com/VasoliChatGPTOrg/BookProof/issues/447) |
| Typography / Fonts | `print-font-options` | Font scale, families and embedding | Opens the category in the Print inspector; the print engine applies the size scale, monospace size, generic families and ligature settings and reports a missing family and embedding it cannot switch off. The font fields offer the families the engine finds installed and warn at the field about a missing family or one whose license (OS/2 fsType) forbids the PDF's subset embedding; a book font file with such a license is left out with a finding, an installed one is reported; the font shorthand and legacy `<font size>` follow the size mapping | [#447](https://github.com/VasoliChatGPTOrg/BookProof/issues/447), [#592](https://github.com/VasoliChatGPTOrg/BookProof/issues/592) |
| Typography / Alignment | `print-align-left` | Print alignment: left | Stores the choice in the project print profile; shown checked. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Alignment | `print-align-center` | Print alignment: center | Stores the choice in the project print profile; shown checked. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Alignment | `print-align-right` | Print alignment: right | Stores the choice in the project print profile; shown checked. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Alignment | `print-align-justify` | Print alignment: justify | Stores the choice in the project print profile; shown checked. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Alignment | `print-first-line-indent` | Print first-line indent | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Alignment | `print-paragraph-settings` | Print paragraph settings | Opens the category in the Print inspector | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Spacing | `print-line-height` | Print line height | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Spacing | `print-space-before` | Print space before | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Spacing | `print-space-after` | Print space after | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print engine applies the resolved value: a stated value overrides the book, an unstated one leaves the book its own | [#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448) |
| Typography / Text flow | `print-hyphenation` | Hyphenation | Stores the toggle in the project print profile; shown checked. The print engine applies it as a break rule of the laid-out page and never changes the text; each language of the text the engine has no hyphenation patterns for is a finding of the print | [#449](https://github.com/VasoliChatGPTOrg/BookProof/issues/449), [#588](https://github.com/VasoliChatGPTOrg/BookProof/issues/588) |
| Typography / Text flow | `print-keep-with-next` | Keep with next | Stores the toggle in the project print profile; shown checked. The print engine applies it as a break rule of the laid-out page and never changes the text | [#449](https://github.com/VasoliChatGPTOrg/BookProof/issues/449) |
| Typography / Text flow | `print-keep-together` | Keep together | Stores the toggle in the project print profile; shown checked. The print engine applies it as a break rule of the laid-out page and never changes the text | [#449](https://github.com/VasoliChatGPTOrg/BookProof/issues/449) |
| Typography / Text flow | `print-break-long-words` | Break long words | Stores the toggle in the project print profile; shown checked. The print engine applies it as a break rule of the laid-out page and never changes the text | [#449](https://github.com/VasoliChatGPTOrg/BookProof/issues/449) |
| Typography / Text flow | `print-widows-orphans` | Widow and orphan control | Reveals and focuses the setting in the Print inspector; the print engine applies stated widow and orphan line counts | [#449](https://github.com/VasoliChatGPTOrg/BookProof/issues/449) |
| Typography / CSS and styles | `print-css` | Print CSS | Reveals and focuses the setting in the Print inspector; the print applies the CSS after the book's stylesheets without anything that loads or runs, and reports each refused part with its line | [#450](https://github.com/VasoliChatGPTOrg/BookProof/issues/450) |
| Typography / CSS and styles | `print-source-styles` | Preserve source styles | Stores the toggle in the project print profile; shown checked. The print keeps or drops style attributes accordingly and never changes the book | [#450](https://github.com/VasoliChatGPTOrg/BookProof/issues/450) |
| Typography / CSS and styles | `print-filter-styles` | Filter styles | Reveals and focuses the setting in the Print inspector; the print lays the book out without the filtered property families and listed properties, optionally after expanding box shorthands | [#450](https://github.com/VasoliChatGPTOrg/BookProof/issues/450) |
| Typography / CSS and styles | `print-css-rules` | CSS transform rules | Opens the ordered CSS rule editor with dry run, the cascade before and after each change and explicit apply | [#455](https://github.com/VasoliChatGPTOrg/BookProof/issues/455) |
| Typography / Preview | `print-compare` | Before and after | Toggles the comparison in the native print preview: the print of the Original with the same profile, or, without an Original, the Revision with the profile before its last change, laid out by the same engine and shown before the print of the Revision at one scale and place; the status counts the pages that differ, and a frame marks them, or the sheet sides that hold them, in both prints and among the thumbnails; unavailable with its reason while there is nothing to compare with | [#591](https://github.com/VasoliChatGPTOrg/BookProof/issues/591), [#688](https://github.com/VasoliChatGPTOrg/BookProof/issues/688) |
| Typography / Preview | `print-inspector` | Print settings inspector | placed again | #443 |
| Typography / Preview | `print-fit-page` | Fit page | placed again | #446 |
| Typography / Preview | `print-margin-guides` | Margin guides | placed again | #446 |
| Preparation / Text | `print-punctuation` | Punctuation normalization | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print applies it to its output copy (`PrintPreparation`, [#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#451](https://github.com/VasoliChatGPTOrg/BookProof/issues/451) |
| Preparation / Text | `print-input-encoding` | Input encoding | Reveals and focuses the setting in the Print inspector; the print reads documents that are not already Unicode in the chosen encoding and reports the documents it keeps ([#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#451](https://github.com/VasoliChatGPTOrg/BookProof/issues/451) |
| Preparation / Text | `print-transliterate` | Transliteration | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print applies it to its output copy (`PrintPreparation`, [#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#451](https://github.com/VasoliChatGPTOrg/BookProof/issues/451) |
| Preparation / Text | `print-normalize-text` | Normalize book text | Opens the text normalization review: Serbian Latin/Cyrillic, smart or plain punctuation or opt-in ASCII spelling previewed over the Revision with warnings and words left as written, accepted change by change and applied as one undoable step | [#451](https://github.com/VasoliChatGPTOrg/BookProof/issues/451) |
| Preparation / Heuristics | `print-heuristics` | Heuristic processing | Opens the OCR heuristics review: unwrap, dehyphenation, blank paragraphs, scene breaks and headings switched on and tuned one by one, each proposal previewed over the Revision with its rule, confidence, evidence and the count per rule, accepted one by one and applied as one undoable step | [#452](https://github.com/VasoliChatGPTOrg/BookProof/issues/452) |
| Preparation / Heuristics | `print-heuristics-enable` | Enable heuristic processing | Stores the toggle in the project print profile; shown checked. The print applies the enabled heuristics whose evidence is strong to its output copy and counts the others for the Heuristics review (`PrintPreparation`, [#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#452](https://github.com/VasoliChatGPTOrg/BookProof/issues/452) |
| Preparation / Heuristics | `print-unwrap-lines` | Unwrap lines | Stores the toggle in the project print profile; shown checked. Part of the heuristics the print applies while they are enabled | [#452](https://github.com/VasoliChatGPTOrg/BookProof/issues/452) |
| Preparation / Heuristics | `print-dehyphenate` | Remove line-end hyphens | Stores the toggle in the project print profile; shown checked. Part of the heuristics the print applies while they are enabled | [#452](https://github.com/VasoliChatGPTOrg/BookProof/issues/452) |
| Preparation / Heuristics | `print-detect-headings` | Detect headings | Stores the toggle in the project print profile; shown checked. Part of the heuristics the print applies while they are enabled | [#452](https://github.com/VasoliChatGPTOrg/BookProof/issues/452) |
| Preparation / Structure | `print-detect-chapters` | Detect chapters | Opens the structure detection review: the profile's chapter expression, chapter separator, break-before expression, initial reading location, first-image removal and contents level expressions previewed over the Revision as a list of matches in reading order with their source anchors (document, line and column, element, fragment) and output marks; refuses an invalid or over-limit expression with its reason; Store settings keeps them in the project print profile as one inspector Undo step and never changes the book | [#453](https://github.com/VasoliChatGPTOrg/BookProof/issues/453) |
| Preparation / Structure | `print-page-break-rules` | Page break rules | Opens the same structure detection review; the print starts a page before each element the break expression selects in the output copy ([#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#453](https://github.com/VasoliChatGPTOrg/BookProof/issues/453) |
| Preparation / Structure | `print-toc-detection` | Contents detection | Reveals and focuses the setting in the Print inspector; the print reads its contents from the navigation, the headings or the XPath levels | [#458](https://github.com/VasoliChatGPTOrg/BookProof/issues/458) |
| Preparation / Structure | `print-first-image` | First image and alternative text | Stores the toggle in the project print profile; shown checked; the print leaves the first image out of the output copy ([#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#453](https://github.com/VasoliChatGPTOrg/BookProof/issues/453) |
| Preparation / Structure | `print-fake-margins` | Remove fake margins | Stores the toggle in the project print profile; shown checked; the print sets the left or right stylesheet margin most paragraphs share to zero in the output copy ([#690](https://github.com/VasoliChatGPTOrg/BookProof/issues/690)) | [#453](https://github.com/VasoliChatGPTOrg/BookProof/issues/453) |
| Preparation / Transform | `print-text-rules` | Text transform rules | Opens the ordered text rule editor with dry run, comparison and explicit apply | [#454](https://github.com/VasoliChatGPTOrg/BookProof/issues/454) |
| Preparation / Transform | `print-css-rules` | CSS transform rules | placed again | #455 |
| Preparation / Transform | `print-html-rules` | HTML transform rules | Opens the ordered HTML rule editor with dry run, the start tag before and after each change, link protection and explicit apply | [#456](https://github.com/VasoliChatGPTOrg/BookProof/issues/456) |
| Preparation / Transform | `print-add-rule` | Add transform rule | Opens the same editor with a new text rule | [#454](https://github.com/VasoliChatGPTOrg/BookProof/issues/454) |
| Preparation / Transform | `print-all-rules` | All transform rules | Opens the category in the Print inspector | [#454](https://github.com/VasoliChatGPTOrg/BookProof/issues/454) |
| Preparation / Review | `print-compare-changes` | Compare preparation changes | Toggles the list of what preparing the print changed in the book, below the pages of the print preview: the kind and page of each changed block, its text in the book and in the print, and the words that differ. Selecting a change shows its page, Enter or a double click opens its block in the Revision; unavailable with its reason while there is no print to show | [#427](https://github.com/VasoliChatGPTOrg/BookProof/issues/427) |
| Preparation / Review | `print-inspect-changes` | Inspect preparation changes | Opens the same list in a dialog for the print of the current Revision, from any workspace, and goes on to the list beside the pages at the selected change. Neither command changes the book or the profile | [#427](https://github.com/VasoliChatGPTOrg/BookProof/issues/427) |
| Preparation / Review | `print-reset-preparation` | Reset conversion options | Works on the project print profile | [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444) |
| Preparation / Review | `print-inspector` | Print settings inspector | placed again | #443 |
| Preparation / Review | `print-diagnostics` | Conversion diagnostics | Opens the category in the Print inspector | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Book Matter / Cover | `print-cover` | Print cover | Opens the category in the Print inspector | [#457](https://github.com/VasoliChatGPTOrg/BookProof/issues/457) |
| Book Matter / Cover | `print-cover-mode` | Cover mode | Compact field: shows the resolved value with its unit and edits it in the project print profile. The print shows the book's cover page, a generated title page in its place, or neither | [#457](https://github.com/VasoliChatGPTOrg/BookProof/issues/457) |
| Book Matter / Cover | `print-metadata-overrides` | Metadata overrides | Reveals and focuses the setting in the Print inspector; overrides reach the title page and the PDF document information and never the book's metadata | [#457](https://github.com/VasoliChatGPTOrg/BookProof/issues/457) |
| Book Matter / Cover | `print-metadata-page` | Metadata page | Stores the toggle in the project print profile; shown checked. The print adds a generated title page with the output metadata after the book's cover page | [#457](https://github.com/VasoliChatGPTOrg/BookProof/issues/457) |
| Book Matter / Contents and index | `print-contents` | Printed contents | Opens the category in the Print inspector | [#458](https://github.com/VasoliChatGPTOrg/BookProof/issues/458) |
| Book Matter / Contents and index | `print-toc-placement` | Contents placement | Compact field: shows the resolved value with its unit and edits it in the project print profile; the print lists the contents at the beginning or the end with final pages, and writes the PDF outline | [#458](https://github.com/VasoliChatGPTOrg/BookProof/issues/458) |
| Book Matter / Contents and index | `print-toc-detection` | Contents detection | placed again | #458 |
| Book Matter / Contents and index | `print-index` | Printed index | Stores the toggle in the project print profile; shown checked; the print replaces the entry list of the book's index section (or adds one behind the last document) with the terms of the book's semantic index under a heading for each letter of their alphabet (Serbian Dž, Lj and Nj one letter each) and the final page labels of their occurrences, each a link to its occurrence, and reports unresolved and duplicate entries. Either section is `epub:type="index"`, `role="doc-index"` and an Index element of a tagged PDF; a document of its own stands under `indexTitle` (default "Index", none when empty, the rule of the notes heading by the owner's decision of 2026-12-09) and is an entry of the PDF outline and the printed contents ([#595](https://github.com/VasoliChatGPTOrg/BookProof/issues/595)) | [#460](https://github.com/VasoliChatGPTOrg/BookProof/issues/460) |
| Book Matter / Running matter | `print-header` | Running header | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#459](https://github.com/VasoliChatGPTOrg/BookProof/issues/459) |
| Book Matter / Running matter | `print-running-templates` | Header and footer templates | Reveals and focuses the setting in the Print inspector; the print paints the templates with page, pages, title, author and section tokens in the margins | [#459](https://github.com/VasoliChatGPTOrg/BookProof/issues/459) |
| Book Matter / Running matter | `print-footer` | Running footer | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#459](https://github.com/VasoliChatGPTOrg/BookProof/issues/459) |
| Book Matter / Running matter | `print-page-numbering` | Page numbering | Reveals and focuses the setting in the Print inspector; the print numbers pages by start, skipped pages and Roman front matter, and writes the PDF page labels | [#459](https://github.com/VasoliChatGPTOrg/BookProof/issues/459) |
| Book Matter / Running matter | `print-footnotes` | Print footnotes | Reveals and focuses the setting in the Print inspector; the print places footnotes at the foot of the page by default, at source, behind the chapter or behind the book, numbers them as the book does, per chapter or continuously, and sets collected notes under a heading with backlinks; see [Footnote placement policy](#footnote-placement-policy) ([#594](https://github.com/VasoliChatGPTOrg/BookProof/issues/594)) | [#460](https://github.com/VasoliChatGPTOrg/BookProof/issues/460) |
| Book Matter / Preview | `print-previous-page` | Previous printed page | placed again | #446 |
| Book Matter / Preview | `print-next-page` | Next printed page | placed again | #446 |
| Book Matter / Preview | `print-fit-page` | Fit page | placed again | #446 |
| Book Matter / Preview | `print-inspector` | Print settings inspector | placed again | #443 |
| Book Matter / Preview | `print-compare` | Before and after | placed again | #591 |
| Print Output / Output | `print-document` | Print | Asks for the printer, copies, paper, scaling and sides the chosen printer offers, and sends it the PDF that Export PDF would write; without a printer the dialog leads to Export PDF ([how each platform prints](../../PLATFORMS.md#printing-418)) | [#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418) |
| Print Output / Output | `print-export-pdf` | Export PDF | Writes the PDF the preview shows (pages or sheet sides) with the drafts, whole or not at all; refuses with the reason what cannot be written | [#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418) |
| Print Output / Output | `print-pdf-format` | PDF format | Compact field: shows the resolved value with its unit and edits it in the project print profile; the print writes PDF, PDF/A-2b or PDF/A-2u and reports PDF/UA-1 as not applied | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Print Output / Output | `print-pdf-options` | PDF options | Opens the category in the Print inspector; the print applies links and compression and reports the settings it cannot apply | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Print Output / Output | `print-profile-export` | Export print profile | placed again | #444 |
| Print Output / Sheet and binding | `print-sheet-size` | Sheet size | Opens the same paper menu and catalog for the sheet; the command search reveals the setting in the Print inspector | [#415](https://github.com/VasoliChatGPTOrg/BookProof/issues/415), [#445](https://github.com/VasoliChatGPTOrg/BookProof/issues/445) |
| Print Output / Sheet and binding | `print-imposition` | Imposition | Compact field: shows the resolved value with its unit and edits it in the project print profile; Core plans the sheets (sequential, 2-up, booklet, signatures) and `PrintImposer` writes the imposed PDF that the preview, Export PDF and Preflight use; #597 adds an N-up grid, custom signatures, right-edge binding, bleed beyond the trim, fold marks and a finishing simulation | [#462](https://github.com/VasoliChatGPTOrg/BookProof/issues/462), [#597](https://github.com/VasoliChatGPTOrg/BookProof/issues/597) |
| Print Output / Sheet and binding | `print-duplex` | Duplex | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#462](https://github.com/VasoliChatGPTOrg/BookProof/issues/462) |
| Print Output / Sheet and binding | `print-sheet-orientation` | Sheet orientation | Compact field: shows the resolved value with its unit and edits it in the project print profile | [#462](https://github.com/VasoliChatGPTOrg/BookProof/issues/462) |
| Print Output / Sheet and binding | `print-sheet-settings` | Sheet settings | Opens the category in the Print inspector | [#462](https://github.com/VasoliChatGPTOrg/BookProof/issues/462) |
| Print Output / Output range | `print-page-range` | Page range | Compact field: shows the resolved value and edits it in the project print profile; Selection leads to its pages in the Print inspector until they are stated. Export PDF, Preflight and the report take only the named pages, or the sheets that carry them; see [Output range](#output-range) | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461), [#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418) |
| Print Output / Output range | `print-copies` | Copies | Compact field: shows the resolved value with its unit and edits it in the project print profile; the print dialog starts with it | [#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418) |
| Print Output / Output range | `print-crop-marks` | Crop marks | Stores the toggle in the project print profile; shown checked | [#462](https://github.com/VasoliChatGPTOrg/BookProof/issues/462) |
| Print Output / Output range | `print-bleed` | Bleed and printer margins | Reveals and focuses the setting in the Print inspector | [#462](https://github.com/VasoliChatGPTOrg/BookProof/issues/462) |
| Print Output / Sheet and binding | `print-printer-offsets` | Printer calibration | Reveals and focuses the front offset in the Print inspector, beside the back offsets; the imposed sheets move each side by its offset and report offsets that reach the printer margin | [#597](https://github.com/VasoliChatGPTOrg/BookProof/issues/597) |
| Print Output / Preview | `print-view-logical` | Logical pages | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Print Output / Preview | `print-view-sheet` | Sheet preview | Works on the native print preview of the Revision; unavailable with its reason while there is no print to show | [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Print Output / Preview | `print-fit-page` | Fit page | placed again | #446 |
| Print Output / Preview | `print-previous-page` | Previous printed page | placed again | #446 |
| Print Output / Preview | `print-next-page` | Next printed page | placed again | #446 |
| Print Output / Preview | `print-inspector` | Print settings inspector | placed again | #443 |
| Print Output / Preflight | `print-preflight` | Preflight | Lists what the current print holds and what could not be printed as stated; offers the report | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Print Output / Preflight | `print-diagnostics` | Conversion diagnostics | placed again | #461 |
| Print Output / Preflight | `print-conversion-report` | Conversion report | Saves the preflight of the current print as a text report | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Print Output / Preflight | `print-mark-links` | Mark PDF links | Stores the toggle in the project print profile; shown checked; the print outlines every link on the pages of the preview and the PDF without moving their text ([#596](https://github.com/VasoliChatGPTOrg/BookProof/issues/596)) | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |
| Print Output / Preflight | `print-advanced-pdf` | Advanced PDF settings | Opens the category in the Print inspector | [#461](https://github.com/VasoliChatGPTOrg/BookProof/issues/461) |

New icons for these ribbons are in the icon manifest (group `print`): `print`, `pdf-export`, `print-profile`,
`print-paper`, `print-margins`, `print-orientation`, `print-gutter`, `print-columns`, `print-single`, `print-spread`,
`print-grid`, `print-sheet`, `print-space-before`, `print-space-after`, `print-header`, `print-footer`,
`print-preflight`, `crop-marks`, `page-number` and `fit-page`.

Regression: `CoreSuite.PrintRibbons` "The print ribbons are one per setting group…" (every command placed, two-row
grids, bindings of the right registry kind, every category of a group reachable from its ribbon); `PrintChecks.PrintRibbons`
"The Print workspace shows the five print ribbons from the setting groups…" (tabs per workspace and group, catalog and
placement agree, accessible names and tooltips, distinct neighbouring glyphs, no group past the ribbon at 480, 800,
1024 and 1440 DIP, waiting commands disabled with their reason, book and drafts unchanged) and "Each print ribbon's
fields and commands edit the inspector's profile in one undoable step each…" (a field of each ribbon, toggles, choices
and size steps through the history with undo and redo, inspector edits shown in the field). `CoreSuite.PrintInspector`
checks the registry marks against the engine mappings, the spacing-mode exclusion and dependencies, and the field
problems; `PrintChecks.PrintSettings` "…say the same of a setting in the field, the tooltip and the status", "…switches off the excluded
spacing mode…" and "…lists the print-only CSS and property name problems…" check them in the inspector and the ribbons. `CoreSuite.PrintLineHeights` checks the minimum for the book's own line heights (on the page and in the PDF), escaped names, colour shorthands and the computed status; `PrintChecks.PrintSettingPreview` "…shows the print's computed line height…" checks the computed lines through the inspector and ribbon fields.

### Output range

`range` and `rangeCustom` say what an output writes ([#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418); `PrintOutputRange`
and `PrintOutputPart` in PrintModel). All pages writes the finished PDF as it is. Current page writes the page or the
sheet the preview shows, and from a workspace without the preview the page with the reader's place in the Revision.
Selection writes the pages that the custom range names, counted from 1 as the preview counts them: `5-9, 12`, `20-` to the
last page, `-4` from the first. A text that names no page of the print refuses the output with its reason, and a range past the
last page ends there with a warning. In the sheet view an output holds both sides of every sheet that carries one of
the pages.

A part is taken out of the finished print (`PrintPdfPart`), so its pages look and read as in the whole print and a viewer
numbers them the same way. A link or a bookmark leads to its page where that page is taken and is left out where it is not;
the headings above a kept bookmark stay. The part states the document information, the PDF/A level and the sheet options
of the whole print. It holds no structure tree, so a part of a tagged print is not tagged and claims no PDF/UA, which
Preflight says.

The layout does not read the range. Changing it lays nothing out again, leaves the preview current and is no earlier
profile for the comparison of prints. The preview's status line names what is written, and the pages that are not are
listed pale and called "not in the output" to assistive technology. An export whose range, profile or source changed
before the file was written writes nothing.

Regression: `PrintModelSuite.PrintOutputRange` (what a range names on pages and sheets), `CoreSuite.PrintOutputRange` (the
part against the whole print), `PrintOutputRangeTests` of PrintSetup (preview, export, current page, changes in between,
preflight and ribbon) and `PrintChecks.PrintOutputRange` (the application with the real engine).

### Print settings inspector

The Inspector's Print tab (`InspectorTab.Print`, `Shell/Panels/Print/PrintSettingsPanel`) lists the settings of the
Core registry (the 138 of the V17 reference, the footnote numbering and the notes heading of #594, the index heading of #595, the settings #596 and #597 added, the page size on the sheet of #419 and the gutter position of #416) by the fourteen V17 categories; the tab is offered in the Print workspace ([#443](https://github.com/VasoliChatGPTOrg/BookProof/issues/443)). It
searches labels, help, category names and keys, filters to settings that differ from their default, says for each
field whether it is inherited, stated or changed, and resets one field or the listed category. It follows the print
ribbon that is opened (Page Layout: page setup; Typography: fonts, paragraphs, CSS; Preparation: normalization,
heuristics, structure, rules; Book Matter: cover, contents, running matter; Print Output: PDF, sheet, diagnostics)
unless one of that ribbon's categories is listed already or the category is pinned. Edits are kept in the
project's workspace state as a `.bpprint` profile file (`WorkspaceState.PrintProfile`); no book, draft or output
changes, and the panel says that the print of the revision is laid out with these settings
([#417](https://github.com/VasoliChatGPTOrg/BookProof/issues/417)) except those whose field says otherwise.

The print applies every setting of the registry except the measurement unit
([#443](https://github.com/VasoliChatGPTOrg/BookProof/issues/443)). Its row is marked `interfaceOnly`, because it changes only
how the interface shows lengths, and its field says so. `excludes` makes no paragraph spacing and the
blank line between paragraphs mutually exclusive ([#448](https://github.com/VasoliChatGPTOrg/BookProof/issues/448)):
switching one on switches the other off in the same undo step (`PrintProfiles.Edit`, used by the inspector and the
ribbon), and
a profile file stating both reports the conflict at both fields. `appliesWhen` notes that a field takes effect only
while its toggle is on (the blank line size, the heuristic options) or, with `appliesWhenChoice`, while that field has
one choice (the custom page range), and a field whose value another field decides,
such as the paper of a device-sized document, shows its new value at once with the focus kept. The print-only CSS and
the further property names list what the print takes no part of under their fields, as they are typed
([#450](https://github.com/VasoliChatGPTOrg/BookProof/issues/450)). Below its status, each line-height and paragraph-spacing field shows
what the print computes from all of them: the body text's line height and whether the book, the leading, the minimum or
the exact height decides it, the space between paragraphs, and that a spacing mode replaces the stated space before and
after. A stated minimum line height also raises the book's own lower line heights of every element and class, in their
unit and with their importance (`PrintLineHeightFloor`, applied to the print's copies of the stylesheets and kept style
attributes); its field counts the line heights it raises and those it cannot compare (absolute lengths, `normal`,
functions, the `font` shorthand). The colour filter counts the shorthands that keep their colour, the inline styles toggle
the style attributes of the text its default leaves out (a drawing keeps its own), and filters match escaped property names as the engine reads them; the book is
never edited ([#587](https://github.com/VasoliChatGPTOrg/BookProof/issues/587)).

Ribbon commands bound to a setting in `PrintRibbons` edit it in a compact field, reveal and focus it, open its
category, or store a toggle or choice and show it checked. `print-profile-save` keeps the profile with the person's presets
(`print-profiles.json` beside the other preferences), `print-profile-new` and `print-profile-duplicate` start the
project on another profile, `print-profile-export` writes the portable file, and `print-profile` offers the kept
presets, a profile file import that keeps settings of a newer application, an import of the metadata of an OPF file
([output metadata](#output-metadata)) and an image to embed as the cover. The trim and sheet papers are chosen
in a paper picker ([#445](https://github.com/VasoliChatGPTOrg/BookProof/issues/445)): it searches the versioned paper
catalog by name, alias, standard and typed size in millimeters or inches, lists the person's favorites first
(`paper-favorites.json` beside the other preferences), labels formats of withdrawn standards as historical, and takes a
custom size in the profile's unit, stored portrait in whole micrometers. The Size and Sheet size buttons of the ribbon
offer at most twelve sizes ([#415](https://github.com/VasoliChatGPTOrg/BookProof/issues/415)): the person's
favorites, the sizes used last that are not common ones (`paper-recents.json` beside the other preferences) and the seven
common formats. The paper catalog behind that menu lists every format under the heading of its standard, region or trade.
Its search also takes the family names of the interface language. It sketches the paper as it lies beside the outline of an
A4 page and says which standard or trade convention defines it. Dimensions are typed as printed, so a width that is the
longer edge makes the paper landscape, and the size and its orientation are stated in one undoable step. The menu and the
catalog are the same whatever printer is installed. The catalog lists every size until an installed printer is chosen in
it. Then it lists and searches only that printer's papers, while the shown size and typed dimensions can still be used.
The print dialog ([#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418)) offers the papers that a printer holds.
The input and output device pickers offer
the devices of their role from the device profile catalog. A device sets the trim only while `profileSize` asks for a
device-sized document, and never changes the sheet or the image resolution. The margins are chosen in a margin picker
([#416](https://github.com/VasoliChatGPTOrg/BookProof/issues/416)): it lists the presets with a sketch of the profile's
page, among them the classical ninths, which are proportions of that page, and its four edges are typed in the profile's
unit. An edited edge states `custom:` margins, or the preset that has
exactly those edges, and the edges left alone keep their whole micrometers. Text closer to the edge of the page than the
printer can print is a warning of the preview and of the preflight of the pages. The text rule editor can reorder literal
and regex rules, scope them to documents, and preview exact changes with accept and reject controls. Apply commits accepted changes
to the current revision in one undoable step. The CSS rule editor (#455) is the same editor for another kind of rule: a
selector and typed style operations (`color: red; remove margin; rename margin-left to margin-inline-start; replace
color: red with green`) that change only the style attribute of the selected elements, each change listed with the value
the cascade gives before and after and compared in its start tag. It never edits a stylesheet, loads or runs nothing, and
a validation profile that forbids inline styles refuses its apply whole. The HTML rule editor (#456) is the third kind: a
CSS selector or an XPath expression (one that starts with `/` or `(`, with the `h:` prefix for XHTML) and one structural
operation written as a line (`h2` or `rename to h2`, `wrap in div`, `unwrap`, `remove`, `set class=note`, `unset lang`).
It rewrites only the tags it changes, so every other character of the source stays as written; it never creates a script,
an event handler, embedded content or a remote reference; a change that would take away an id a link in any content
document points to is listed as one that cannot be accepted; and a result that is not well-formed is refused whole. All
three editors keep their rules in the project and in the user data settings, from which a project without rules starts, and
import and export rules files (#585, `PreparationReviews`, `PreparationChecks.RuleFiles`).

### Footnote placement policy

Decision of [#594](https://github.com/VasoliChatGPTOrg/BookProof/issues/594), which resolves the conflict #460 left
open: the registry named `at-source` as the default of `footnotePlacement`, while the print of #522 and its tests set
the footnotes of a profile that states nothing at the foot of the page of their call. The print keeps the behaviour
#522 specified: the registry's default is now `bottom-of-page`, an unstated profile reads as that placement, and
`at-source` applies only where a profile states it. The V17 footnote options list Bottom of page first as well; the
V17 field list named At source, which only the inspector showed.

- **What moves.** A footnote is a note the book marks as one (`epub:type="footnote"` or `role="doc-footnote"`) that a
  note reference of its own document calls. Endnotes, uncalled notes and notes in another document stay where the
  author put them in every placement: an endnote is already where its author collected it. Nothing is moved in the book;
  the print changes only its copy (`PrintFootnotes`).
- **At the foot of the page.** The note follows its first call as a `float: footnote` without the engine's numbers; the
  call keeps an invisible box of no size, so the engine sets the note on the page the call lands on. The engine does not
  split a note taller than the foot of a page and leaves it out; the print reads its PDF's text and reports each such
  note (`FootnoteNotPrinted`).
- **Collected.** Behind the chapter or behind the book the notes leave the text in the order of their first calls and
  stand in a collection of endnotes (`epub:type="endnotes"`, `role="doc-endnotes"`) under `footnoteTitle` (default
  "Notes", none when empty); behind the book each chapter's notes follow the title of its first heading. A note without a
  link back to its call starts with one (`doc-backlink`) that shows the call's label without brackets.
- **Numbering.** `footnoteNumbering` keeps the book's labels (`source`, default), counts from one in each chapter
  (`per-chapter`) or on through the book (`continuous`). As `FootnoteNumbering` does for the book, only the first run of
  digits of a call changes, a note called several times keeps one number, its backlinks to the call show the same number,
  and a call without digits keeps its symbol.
- **IDs and links.** Each document keeps its IDs and source anchors. An ID that an earlier document already uses, or
  that an element of the same document repeats, gets a flow ID of its own, and the links of its document follow
  (`PrintRepeatedIds`), so calls, notes and backlinks of chapters that number their notes alike lead to their own chapter.
- **Warnings.** A note reference that leads to nothing in the printed book (`NoteReferenceUnresolved`) and one whose ID
  several elements of its document carry (`NoteTargetDuplicated`) are findings that name the call and its document.

`CoreSuite.PrintNotes` reads the layout, the PDF's text, links and backlinks; `PrintChecks.PrintSettings` "The print
footnotes command reveals the footnote placement…" checks the inspector fields.

## Print profile model

The settings behind the print ribbons and the inspector are one typed model in `Core/Print`
([#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444)):

| Concern | Owner | Status |
| --- | --- | --- |
| The 138 settings of the V17 reference, with `footnoteNumbering` and `footnoteTitle` (#594), `indexTitle` (#595), `sheetScale` (#419) and `gutterPosition` (#416), in 13 categories (the 14th, Transform rules, is the profile's rule list): stable key, kind, default, range and step, choices, unit | `PrintSettingRegistry`, `PrintSettingDefinition` | Implemented |
| A profile states only what it is told; an explicit zero or empty text is stated, an absent setting inherits; values outside a setting's kind, range, choices or length are refused | `PrintProfile`, `PrintProfiles` | Implemented |
| Typed groups of the categories, one per print ribbon: page layout, typography, preparation (normalization, heuristics, structure detection, transform rules), book matter (cover and metadata, contents, running matter) and output (sheet, PDF, diagnostics) | `PrintSettingGroup`, `PrintSettingGroups`, `PrintSettingRegistry.In( group )`, `PrintRibbons.Of( group )` | Implemented; the print ribbons are built from it (#442) |
| Reset of one setting, one category or one group; ordered text, CSS and HTML transform rules | `PrintProfiles.Reset`, `PrintProfiles.WithRules` | Implemented; the print runs the enabled rules in their order on its output copy (`PrintProfileTransforms`) |
| What the preparation of the output copy changed (rules, normalization, heuristics, structure marks), block by block, each with its place in the book's source and the page of the print it is on | `PrintPreparationChanges`, `PrintPreparationChange`, `PrintChangesTable` | Implemented (#427); read from the print the preview, the export and the preflight share |
| Field-level precedence: profile, then the book's CSS where the setting can come from there, then the output device, then the default; `docMargins` and `profileSize` hand the decision to the document or device | `PrintSettingResolver` | The inspector resolves the book's CSS and displays its origin (#443). The print uses the same resolved values (#417, #427) |
| The book's author CSS as the document step: `size` of `@page` rules for every page (paper and orientation), and font, size, leading, alignment, indent, hyphenation, widows, orphans, columns and column gap from document-level `html`, `:root` and `body` rules, by the cascade, for print media, only where a value converts exactly | `PrintAuthorStyle`, `PrintPageSizes.Trim( profile, author )` | Implemented in Core; margins, paragraph spacing and per-element styles are read by the engine (#416, #417, #448) |
| The binding edge of a book whose spine states `page-progression-direction="rtl"` is the right one until the profile states an edge. Facing pages, margins, running texts and sheets follow it, and the PDF tells its viewer to show two pages from the right. The pages the print writes itself read in the direction of the output language; a document of the book keeps the direction it states | `PrintMargins.ForBook`, `PrintAuthorStyle` (`PrintAuthorSource.PageProgression`), `TextDirection`, `PrintPdfSettings.ReadsRightToLeft` | Implemented ([#618](https://github.com/VasoliChatGPTOrg/BookProof/issues/618)). The book's own `@page :left`, `@page :right` and `break-before: left` or `right` still name the sides of a book bound on the left |
| Versioned `.bpprint` file with a validated envelope. Unknown fields and invalid known values are preserved as raw JSON. A refused value inherits until it is corrected or reset explicitly | `PrintProfileFile.Findings`, `PrintProfileFindings` | The inspector shows each finding and lets the user reveal, repair or reset a refused known setting |
| Kept presets with replace / keep both, duplicate and remove; a project keeps its own copy | `PrintProfileLibrary`, `WorkspaceState.PrintProfile` | Implemented |
| View state (previewed page, page count, zoom, actual size, sheet view and index, guides) | workspace state, never the profile | By construction; no such key is a setting |

Choice values are invariant tokens (`portrait`, `long-edge`, `pdf-a-2b`); font families are data. A valid paper value is a
catalog identifier (`A5`, `JIS-B5`, `Trade-6x9`) or `custom:<width>x<height>` in whole micrometers between 10 mm and
5 m, and a device value is a device profile identifier (`kindle_pw`); other values inherit on import and are reported in the inspector. The paper
catalog (`PrintModel/Paper/PaperFormats.json`, version 2, 154 formats in 13 groups) records each format's standard, aliases and
whether its standard was withdrawn, and each group's source and license; the device profiles (`DeviceProfiles.json`, 40 profiles) record their source.
`PaperUnits` converts exactly between micrometers and millimeters, centimeters, inches, points, picas, Didot points
and ciceros. `PrintPageSizes` resolves the trim (profile, then the book's CSS, then the device only for a
device-sized document) and the sheet, which never follows a device. The
mockup's `meta_*` keys are `metaTitle`, `metaAuthorSort` and so on. Regression: `CoreSuite.PrintProfiles`,
`CoreSuite.PrintPrecedence`, `CoreSuite.PaperCatalog`, `PrintChecks.PrintSettings` and `PrintChecks.PrintProfileFindings`.

### Output metadata

Each metadata field of a print is what the profile states, or else what the book's package document states
(`PrintOutputMetadata`, [#457](https://github.com/VasoliChatGPTOrg/BookProof/issues/457),
[#593](https://github.com/VasoliChatGPTOrg/BookProof/issues/593)). The print profile menu also reads an OPF file, such as the
`metadata.opf` Calibre keeps beside a book, and states its fields in the profile
([#701](https://github.com/VasoliChatGPTOrg/BookProof/issues/701), `PrintMetadataImport`). The file is read once: a later change
of it has no effect. A book and a file are read by the same rules (`PrintPackageMetadata`):

| Setting | Taken from | Notes |
| --- | --- | --- |
| `metaTitle` | The first `dc:title` | A book without one prints its file name |
| `metaAuthor` | Every `dc:creator`, separated by commas | |
| `metaTitleSort` | `file-as` of the first title, or `calibre:title_sort` | |
| `metaAuthorSort` | `file-as` of every creator, separated by `&` | Only when every creator has one; equal ones count once, since Calibre gives each creator the sort names of all |
| `metaPublisher` | The first `dc:publisher` | |
| `metaLanguage` | The first `dc:language` | A three-letter code becomes the two-letter one where the language has it; `und` states nothing |
| `metaISBN` | The `dc:identifier` with a `urn:isbn:` value or an ISBN scheme | |
| `metaSeries`, `metaSeriesIndex` | `belongs-to-collection` and `group-position`, or `calibre:series` and `calibre:series_index` | An index without a series states nothing |
| `metaTags` | Every `dc:subject`, separated by commas | |
| `metaPublicationDate` | The `dc:date` with the event `publication`, or the first whose event is not `creation` or `modification` | The date in the year 101 that Calibre writes for an unknown one states nothing |
| `metaDescription` | The first `dc:description` | HTML becomes its text, one line for each block |
| `metaRating` | `calibre:rating` | It counts half stars; 0 is no rating |
| `metaProducer` | — | No package document states it |

In an import, a field the file states replaces the value of the profile. A field it does not state stays as the profile has it,
and what neither states still comes from the book. A language that is no language tag, or a text longer than a setting takes, is
left out and the status line names the field. A date that is no date is taken as text, and the inspector reports it as it does a
typed one. A file that is not well-formed, is no package document or states none of these fields is refused as a whole. The
import is one step to undo; the book, its own metadata and its drafts are only read. Regression:
`PrintModelSuite.PrintMetadataImport` and `PrintChecks.PrintMetadata`.

## Commands outside the workspace tables

Commands of the shared registry that the V17 tables above do not place ([#604](https://github.com/VasoliChatGPTOrg/BookProof/issues/604)).
Each row names the handler and the GUI test that runs the command by its identifier and checks its effect; the
[command matrix](command-matrix.md) lists every test file that names it.

| Category | Stable ID | Handler | Test |
| --- | --- | --- | --- |
| Edit | `insert-nbsp` | `TypographyCommands.cs`, `StudioWindow.ContentEditing.cs` | `ProofingChecks.Typography.cs`: “Typography protects Original invalid drafts and newer source while keeping cancellation free of history” |
| Edit | `insert-soft-hyphen` | `TypographyCommands.cs`, `StudioWindow.ContentEditing.cs` | `ProofingChecks.Typography.cs`: “Typography protects Original invalid drafts and newer source while keeping cancellation free of history” |
| Edit | `history` | `StudioWindow.History.cs` | `ShellChecks.SkinMetrics.cs`: “Source, insertion and preview dialogs share the dialog shell with right-aligned actions around scrolling fields or a preview”; checks the History dialog's shell; its undo and redo steps are TransactionalHistory's |
| Source | `source-toggle-fold` | `SourceCommands.cs` | `ShellChecks.LanguageAndSource.cs`: “Source layout folding wrapping indentation and matching stay view-local and reveal targets without applying drafts” |
| Source | `source-collapse-folds` | `SourceCommands.cs` | `ShellChecks.LanguageAndSource.cs`: “Source layout folding wrapping indentation and matching stay view-local and reveal targets without applying drafts” |
| Source | `source-expand-folds` | `SourceCommands.cs` | `ShellChecks.LanguageAndSource.cs`: “Source layout folding wrapping indentation and matching stay view-local and reveal targets without applying drafts” |
| Source | `source-match-bracket` | `SourceCommands.cs` | `ShellChecks.LanguageAndSource.cs`: “Code context menu orders history, copy, navigation, folding and transforms and runs commands on the activated surface” |
| Source | `source-match-tag` | `SourceCommands.cs` | `ShellChecks.LanguageAndSource.cs`: “Source navigation keyboard line dialog tag pairing and raw Find retain exact drafts and reject stale carets” |
| Source | `source-open-reference` | `SourceCommands.cs` | `EditingChecks.InertPreview.cs`: “Design, Split and Entire EPUB previews keep frames, media, srcset, SVG, refresh, base, handler and executable-URL content inert and local, and validation reports it” |
| Source | `source-replace` | `SourceCommands.cs` | `ShellChecks.LanguageAndSource.cs`: “Source layout CSS folds and keyboard bracket navigation retain editable resource preferences”; checks its availability with and without a valid draft; the replacement itself is in the Find tests |
| Documents | `previous-document-tab` | `DocumentTabCommands.cs` | `ShellChecks.DocumentTabCommands.cs`: “Document tab commands select adjacent tabs with wrap-around, reorder and close the active tab and explain why one tab cannot switch” |
| Documents | `next-document-tab` | `DocumentTabCommands.cs` | `ShellChecks.DocumentTabCommands.cs`: “Document tab commands select adjacent tabs with wrap-around, reorder and close the active tab and explain why one tab cannot switch” |
| Documents | `move-tab-left` | `DocumentTabCommands.cs` | `ShellChecks.DocumentTabCommands.cs`: “Document tab commands select adjacent tabs with wrap-around, reorder and close the active tab and explain why one tab cannot switch” |
| Documents | `move-tab-right` | `DocumentTabCommands.cs` | `ShellChecks.DocumentTabCommands.cs`: “Document tab commands select adjacent tabs with wrap-around, reorder and close the active tab and explain why one tab cannot switch” |
| File | `save-project-copy` | `ProjectLifecycleCommands.cs` | `ShellChecks.FileCommands.cs`: “Save a Copy preserves the working project and draft history while Save As redirects the next keyboard save” ([#744](https://github.com/VasoliChatGPTOrg/BookProof/issues/744)) |
| File | `export-xhtml` | `ProjectFileCommands.cs` | `ShellChecks.FileCommands.cs`: “Project copies and XHTML exports protect the current project, both books and the source PDF” ([#733](https://github.com/VasoliChatGPTOrg/BookProof/issues/733)) |
| Validation | `show-blocking-error` | `StudioWindow.FileOperations.cs` | `ShellChecks.FileCommands.cs`: “Blocked Save and Export navigate inactive invalid drafts without applying any source or writing files” |
| PDF | `pdf-night-colors` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `SynchronizationChecks.ThemeAndPdf.cs`: “Inspector PDF preview shares the current raster retains collapsed state and leaves Edit source drafts intact” |
| PDF | `pdf-reference-region` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `EditingChecks.Editing.cs`: “PDF reference rectangles require explicit coordinates follow zoom and never imply verification” |
| PDF | `pdf-clear-region` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `EditingChecks.Editing.cs`: “PDF reference rectangles require explicit coordinates follow zoom and never imply verification” |
| PDF | `pdf-previous` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `EditingChecks.Editing.cs`: “PDF reference rectangles require explicit coordinates follow zoom and never imply verification” |
| PDF | `pdf-next` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `EditingChecks.Editing.cs`: “PDF reference rectangles require explicit coordinates follow zoom and never imply verification” |
| PDF | `pdf-fit` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `EditingChecks.Editing.cs`: “PDF reference rectangles require explicit coordinates follow zoom and never imply verification” |
| PDF | `pdf-fit-page` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `ReviewChecks.ReviewAndPresentation.cs`: “PDF page controls navigate and fit the source without changing its bytes” |
| PDF | `pdf-continuous` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `SynchronizationChecks.KantCorpus.cs`: “Kant corpus: the final EPUB opens a sheet at each printed page marker and its break changes against the intermediate HTML are their own kinds” |
| PDF | `pdf-zoom-in` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `ReferenceChecks.CitationInsertion.cs`: “Add citation refuses the Original, the PDF and an invalid draft and discards a dialog whose caret moved, keeping the Original bytes”; also stepped in and out with pdf-zoom-out in “Three-way workspace renders a full PDF pane with independent controls” |
| PDF | `pdf-zoom-out` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `ReviewChecks.ReviewAndPresentation.cs`: “Three-way workspace renders a full PDF pane with independent controls” |
| PDF | `pdf-retry` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `SynchronizationChecks.PdfNavigation.cs`: “Slow PDF rendering keeps Code editable rejects stale pages and offers a page-specific retry” |
| PDF | `set-anchor` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `SynchronizationChecks.PdfNavigation.cs`: “Position status distinguishes printed labels editor sheets physical PDF and paragraph context” |
| PDF | `remove-anchor` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `SynchronizationChecks.PdfNavigation.cs`: “PDF anchor manager selects adjusts removes and reopens piecewise calibration without moving source views” |
| PDF | `reset-anchors` | `PdfCommands.cs`, `StudioWindow.Pdf.cs` | `ReviewChecks.ReviewAndPresentation.cs`: “PDF alignment follows page markers, offsets and calibrated anchors” |
| Help | `licenses` | `StudioWindow.Actions.cs` | `ShellChecks.ShellCommandCoverage.cs`: “Licenses, tool docking, refresh outline and the Workspace Designer run from the command registry without changing the book” |
| EPUB | `source-wrap` | `StudioWindow.SourceEditing.cs` | `EditingChecks.Editing.cs`: “Source structural commands retain reverse selections native Undo and unrelated drafts” |
| EPUB | `source-unwrap` | `StudioWindow.SourceEditing.cs` | `EditingChecks.Editing.cs`: “Source structural commands retain reverse selections native Undo and unrelated drafts” |
| EPUB | `source-rename` | `StudioWindow.SourceEditing.cs` | `EditingChecks.Editing.cs`: “Source structural commands retain reverse selections native Undo and unrelated drafts” |
| EPUB | `replace-resource` | `EpubStructureEditor.Resources.cs` | `NavigationChecks.ResourceReplacement.cs`: “The inspector previews committed images and fonts, and Replace swaps a revision image or font for a file of its format in one undoable step while Original resources stay read-only” |
| Compare | `group-changes-file` | `StudioWindow.Review.cs` | `EditingChecks.Editing.cs`: “File grouping and review filters retain a visible change and search full resource paths” |
| View | `reset-document-view` | `StudioWindow.ViewPreferences.cs` | `EditingChecks.DesignStructure.cs`: “Neutral proofing and reading fonts preserve the book typography and draft” |
| View | `page-breaks-zigzag` | `StudioWindow.ViewPreferences.cs` | `EditingChecks.PageBreaks.cs`: “Pages open a sheet at each of the book's printed page markers, which continuous flows draw as zigzag or plain lines” |
| View | `page-breaks-line` | `StudioWindow.ViewPreferences.cs` | `EditingChecks.PageBreaks.cs`: “Pages open a sheet at each of the book's printed page markers, which continuous flows draw as zigzag or plain lines” |
| View | `page-breaks-hidden` | `StudioWindow.ViewPreferences.cs` | `EditingChecks.PageBreaks.cs`: “Pages open a sheet at each of the book's printed page markers, which continuous flows draw as zigzag or plain lines” |
| View | `current-html` | `StudioWindow.ViewPreferences.cs` | `NavigationChecks.ContextMenus.cs`: “Dragging a tool panel shades the edge or tab group it would dock into, names it, and a release docks there without changing a draft” |
| View | `entire-epub` | `StudioWindow.ViewPreferences.cs` | `EditingChecks.DesignVirtualization.cs`: “Large Design books recycle paragraphs and retain selections in both flows and resource scopes” |
| View | `ruler` | `StudioWindow.ViewPreferences.cs` | `EditingChecks.Editing.cs`: “EPUB export excludes theme paper ruler source fonts and all document presentation preferences” |
| Panels | `hide-inspector` | `StudioWindow.WorkspaceLayout.cs` | `NavigationChecks.BookContents.cs`: “Named layouts are saved with the preferences, listed in the picker, applied without touching drafts, protected from built-in names and managed” |
| Panels | `focus-changes` | — | `ShellChecks.Docking.cs`: “View panel toggles follow each panel's visibility, hide visible panels where they are docked and show hidden ones”; checks that no window control is named after it; the command focuses the Changes panel |
| Panels | `refresh-outline` | `StudioWindow.WorkspaceLayout.cs` | `ShellChecks.ShellCommandCoverage.cs`: “Licenses, tool docking, refresh outline and the Workspace Designer run from the command registry without changing the book” |
| Panels | `focus-inspector` | — | `ShellChecks.Docking.cs`: “Inspector content renders in the single pane dock before and after redocking” |
| Panels | `focus-pdf-alignment` | — | `ShellChecks.DropDownChoices.cs`: “Picking from an open drop-down whose choice rebuilds the box's own items closes the popup before the rebuild and keeps the choice” |
| Synchronization | `split-scroll-link` | `LinkedEditors.cs` | `SynchronizationChecks.DividerSync.cs`: “The sync control in the middle of the divider syncs now, shows and switches the lock and opens the synchronization options” |
| Workspace | `layout-save-as` | `StudioWindow.NamedLayouts.cs` | `NavigationChecks.BookContents.cs`: “Named layouts are saved with the preferences, listed in the picker, applied without touching drafts, protected from built-in names and managed” |
| Workspace | `layout-manage` | `StudioWindow.NamedLayouts.cs` | `NavigationChecks.BookContents.cs`: “Named layouts are saved with the preferences, listed in the picker, applied without touching drafts, protected from built-in names and managed” |
| Appearance | `paper-theme` | `StudioWindow.WorkspaceLayout.cs` | `EditingChecks.Editing.cs`: “EPUB export excludes theme paper ruler source fonts and all document presentation preferences” |
