# StudioWindow V8.2 command coverage

This matrix records each V8.2 ribbon placement as it is migrated in the native shell ([#354](https://github.com/VasoliChatGPTOrg/BookProof/issues/354)).
Tabs that are not listed yet still follow the [V7.1 matrix](../ribbon-v7.1/command-coverage.md). Every placement runs a command:
startup verification refuses a control without one, so no placement is missing its behavior.

| Tab | Migrated | Implemented placements | Missing placements |
| --- | --- | ---: | ---: |
| Header | Workspace layout picker | 13 | 0 |
| Home | Groups and commands; quick style gallery pending #374 | 43 | 0 |
| Styles | Groups and commands; gallery behavior pending #374 | 12 | 0 |
| Design | Groups and commands; Apply and Preview stay until #375 | 13 | 0 |
| Insert | Complete | 11 | 0 |
| EPUB | Drafts, Structure and Package as icon grids; Source and Validation as V7.1 | 15 | 0 |
| Review | Dictionaries and Text cleanup as icon grids; other groups as V7.1 | 19 | 0 |
| References | Complete | 26 | 0 |

## Header

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Workspace layout picker / Editing, Reading, Source editing, Proofreading, Full comparison, PDF 3-way, Validation | `layout-edit`, `layout-reading`, `layout-source`, `layout-proofreading`, `layout-compare`, `layout-pdf`, `layout-validation` | Window open; comparison layouts need their sources | `LayoutCommands`, `StudioWindow.WorkspaceLayout`, `StudioWindow.WorkspaceRibbon` | Implemented; named reusable presets tracked in #363 |
| Workspace layout picker / Maximize editor | `maximize-editor` | Window open | `PanelLayoutCommands` | Implemented |
| Workspace layout picker / Save layout, Reset layout, Manage layouts | `layout-save`, `layout-reset`, `tool-docking` | Window open | `LayoutCommands`, `StudioWindow.WorkspaceLayout`, `StudioWindow.WorkspaceRibbon` | Implemented |
| Workspace layout picker / Automatic panel layout, Resize and Balance source columns | `auto-panels`, `focus-source-divider`, `balance-source-columns` | Window open | `StudioWindow.WorkspaceRibbon` | Implemented |

The picker shows the active layout's name and reduces to its icon in a narrow header. The Workspace group left the View tab.
The other header controls are unchanged from the V7.1 matrix.

## Compare (contextual) and its entry points

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| View / Document / Start comparison | `mode-compare` | Window open, prompts for a missing original | `LayoutCommands`, `StudioWindow.WorkspaceLayout`, `StudioWindow.WorkspaceRibbon` | Implemented |
| Header / Workspace layout picker / Full comparison, PDF 3-way | `layout-compare`, `layout-pdf` | Sources attached | `LayoutCommands`, `StudioWindow.WorkspaceLayout`, `StudioWindow.WorkspaceRibbon` | Implemented |
| Compare / Batch / Return to editor | `mode-edit` | Revision | `LayoutCommands`, `StudioWindow.WorkspaceLayout`, `StudioWindow.WorkspaceRibbon` | Implemented |

| Compare / Comparison / Swap text panes | `swap-text-panes` | Comparison | `ComparisonTools` | Implemented |

Compare panes are titled by role (Original OCR or Original EPUB, Current EPUB) with the book's file name and the open
resource; swapping changes their order only.

The Compare tab is in the header only while the comparison workspace is open; selecting another tab keeps it, and the
explicit return to the editor removes it. Its groups still follow the V7.1 matrix. The Compare button in the editor
header, source identity in the pane headers and the divider controls are tracked in #359, #360 and #361.

## Pane header

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Textual pane header / Code, Split, Design | `view-code`, `view-split`, `view-design` for that pane | A resource is open in the pane; Split and Design need an HTML document | `StudioWindow.DocumentIdentity`, `DocumentViewCommands` | Implemented |

Each textual pane carries its own three toggles; a choice activates that pane first and never changes another pane. A
scanned PDF pane has none. The status bar no longer repeats them; View keeps its three commands.

## Document tabs

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Tab menu / Close, Move left, Move right | `close-document`, tab move | Open tab for Close, adjacent unpinned positions for Move | `DocumentTabCommands`, `StudioWindow.DocumentTabs` | Implemented |
| Tab menu / Close others | tab action | More than one tab | `StudioWindow.DocumentTabs` | Implemented |
| Tab menu / Maximize editor | `maximize-editor` | Window open | `PanelLayoutCommands` | Implemented |
| Tab menu / Reveal in Resources | `focus-book` for that tab | Tab open | `StudioWindow.DocumentTabs` | Implemented |
| Tab menu / Pin tab | `pin-document-tab` | Book | `DocumentTabCommands`, `StudioWindow.DocumentTabs` | Implemented, #422 |
| Tab menu / Split right, Split down | `split-document-right`, `split-document-down` | An open book document in Edit | `StudioWindow.DocumentSplit`, `WorkspaceState.DocumentSplit` | Implemented, [#578](https://github.com/VasoliChatGPTOrg/BookProof/issues/578) (#423): a second Code view of the same draft and history, its own caret and scroll, saved with the workspace; `DocumentSplitViews` (ShellChecks.DocumentSplit.cs). The second view is Code only; one document is split at a time, in the current-HTML scope |
| Second view header / Close second view | `close-document-split` | A document is split | `StudioWindow.DocumentSplit` | Implemented, #578; closing the document also ends its split |
| Tab menu / Float | `float-document` | An open book document in Edit | `StudioWindow.FloatingDocument`, `WorkspaceState.FloatingDocument` | Implemented, [#579](https://github.com/VasoliChatGPTOrg/BookProof/issues/579) (#424): the document moves into its own window owned by the workspace, which edits the same draft and history; the pane says where it is; bounds saved and kept within the monitors' work areas; an in-app panel on single-view platforms; `FloatingDocumentWindow` (ShellChecks.DocumentSplit.cs). The window's view is Code; redocking by dragging is not implemented |
| Floating window header, document pane / Redock | `redock-document` | A document floats | `StudioWindow.FloatingDocument` | Implemented, #579; closing the window also redocks |

## Difference list

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Difference menu / Confirm, Restore original, Edit manually, Skip, Mark unresolved | `accept`, `restore`, `focus-correction`, `skip-change`, `mark-unresolved` | The command's own state, read when the menu opens | `ReviewCommands`, `ChangeQueueCommands`, `StudioWindow.ChangeMenu` | Implemented, #367 |
| Difference menu / Selected changes | `batch-selected` | Selected differences | `ReviewCommands`, `ChangeQueueCommands`, `StudioWindow.ChangeMenu` | Implemented, #367 |

## Resource and finding menus

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Resource menu / Add, Rename, Remove, Move earlier, Move later | `file-add-document`, `file-rename`, `file-remove`, `file-move-up`, `file-move-down` | EPUB Revision; a selected file except for Add | `EpubFileCommands`, `StudioWindow.Files` | Implemented |
| Resource menu / Find references | `file-references` | A Revision file selected in Book | `EpubFileCommands`, `StudioWindow.Files` | Implemented, #367 |
| Finding menu / Go to, Replace, Ignore once, Ignore all, Project dictionary, Personal dictionary | `proof-issue-reveal`, `replace-proof-issue`, `ignore-once`, `ignore-all`, `add-project-word`, `add-personal-word` | The command's own state for the selected finding | `StudioWindow.RibbonPanels`, `ProofingCorrectionCommands` (Replace and Ignore) | Implemented, #367 |

Find references searches the raw source of the whole Revision for the file's name and lists the matches in Find; it
does not resolve relative paths, so a file with the same name in another folder is listed too.

## Home

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Clipboard / Paste (split: paste, plain text, special) | `paste`, `paste-plain` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |
| Clipboard / Cut, Copy | `cut`, `copy` | Selection | `StudioWindow.AuthoringRibbon` | Implemented |
| Clipboard / Format painter (icon menu) | `copy-formatting`, `apply-formatting` | Selection | `StudioWindow.AuthoringRibbon` | Implemented |
| Font / Family, Size | `font-family:*`, `font-size:*` | Selection | `StudioWindow.FormatCommands` | Implemented |
| Font / Increase, Decrease size | `font-size-increase`, `font-size-decrease` | Selection | `StudioWindow.Fonts`, `FontSizeSteps` | Implemented |
| Font / Bold, Italic, Underline, Strikethrough, Superscript, Subscript | `bold`, `italic`, `underline`, `strikethrough`, `script-super`, `script-sub` | Selection | `StudioWindow.FormatCommands` | Implemented |
| Font / Text color, Highlight | `text-color`, `highlight` and their value menus | Selection | `StudioWindow.FormatCommands` | Implemented |
| Font / Clear formatting | `clear-formatting` | Selection | `StudioWindow.FormatCommands` | Implemented |
| Font / Small caps | `small-caps` | Selection | `StudioWindow.Fonts` | Implemented |
| Paragraph / Alignment, line spacing, lists, indentation, spacing | `align-left`, `align-center`, `align-right`, `justify`, `line-spacing`, `list`, `ordered-list`, `outdent-list`, `indent-list`, `paragraph-properties` | Editable | `StudioWindow.FormatCommands` | Implemented |
| Structure / Block selector | `paragraph-tag:*` | Editable | `StudioWindow.Galleries` | Implemented |
| Structure / Block properties | `element-attributes` | Editable | `SourceAttributeEditor` | Implemented |
| Active style / Style selector | `select-style:*` | Editable | `StudioWindow.Galleries` | Implemented; quick gallery tracked in #374 |
| Active style / Style actions (Update from selection, Create style) | `update-style-from-selection`, `style-from-selection` | Selection | `StudioWindow.AuthoringRibbon` | Implemented |
| Typography / Change case | `case-sentence`, `case-lower`, `case-upper` | Selection | `TypographyCommands`, `StudioWindow.AuthoringRibbon` | Implemented |
| Typography / Quotes: corrections | `typography` | Editable | `TypographyCommands`, `StudioWindow.AuthoringRibbon` | Implemented |
| Typography / Quotes: quotation mark pairs | `quote-pairs` | Editable | `TypographyCommands`, `StudioWindow.Typography`, `SourceQuotes` | Implemented |
| Typography / Dash: insert | `insert-dash` | Editable | `TypographyCommands`, `StudioWindow.AuthoringRibbon` | Implemented |
| Typography / Dash: variants | `dash-variants` | Editable | `TypographyCommands`, `StudioWindow.Typography`, `SourceDashes` | Implemented |
| Typography / Symbol, Ligatures | `insert-symbol`, `expand-ligatures` | Editable | `TypographyCommands`, `StudioWindow.AuthoringRibbon` | Implemented |

The heading menu left the Home ribbon; headings remain in the block selector and the Inspector.

## Styles

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Style gallery / Cards, paging, expand | `select-style:*` | Editable | `StudioWindow.Galleries` | Implemented |
| Definitions / New style, Duplicate, Rename | `new-style`, `duplicate-style`, `rename-style` | Book | `StudioWindow.AuthoringRibbon` | Implemented |
| Definitions / Modify, Find instances, Delete | `modify-style`, `find-style-instances`, `delete-style` | Book | `StudioWindow.AuthoringRibbon` | Implemented |
| Definitions / Style actions menu: Class inventory (V17 Styles catalog), a docked pane that follows the drafts | `style-inventory`, `toggle-panel:module-style-inventory` | Book | `StyleInventoryPanel` in Formatting | Implemented [#466](https://github.com/VasoliChatGPTOrg/BookProof/issues/466), [#599](https://github.com/VasoliChatGPTOrg/BookProof/issues/599) |
| Optimization / Optimize styles, Merge similar, Replace, Remove unused, Style usage | `optimize-styles`, `merge-styles`, `replace-style`, `remove-unused-styles`, `style-usage` | Book | `StudioWindow.AuthoringRibbon` | Implemented |
| Library / Import, Export | `import-styles`, `export-styles` | Book | `StudioWindow.AuthoringRibbon` | Implemented |

Update from selection and Create style moved to the Style actions menu on Home. The stylesheet opens from EPUB (Edit CSS)
and the theme list from Design (Theme properties); the former Manage styles menu is gone.

## Design

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Book theme gallery / Cards, paging, expand | `select-book-design:*` | Book | `StudioWindow.DesignGallery` | Implemented; previews tracked in #375 |
| Colors / Palette gallery | `book-colors` | Revision | `StudioWindow.BookColors` | Implemented; remaining scope in #255 |
| Colors / Customize colors, Use design colors | `edit-book-palette`, `use-design-colors` | Revision | `StudioWindow.BookColors` | Implemented; remaining scope in #256, #257 |
| Apply / Apply theme, Preview | `apply-book-design`, `preview-book-design` | Revision | `StudioWindow.DesignGallery` | Implemented; they leave the ribbon when gallery click and hover cover them (#375) |
| Original / Restore original | `restore-book-design` | Revision | `StudioWindow.DesignGallery` | Implemented; remaining scope in #258 |
| Theme definitions / New, Duplicate, Delete, Edit, Rename, Properties | `new-book-design`, `duplicate-book-design`, `delete-book-design`, `edit-book-design`, `rename-book-design`, `book-themes` | Book | `StudioWindow.DesignGallery` | Implemented |
| Library / Import, Export | `import-book-design`, `export-book-design` | Book | `StudioWindow.DesignGallery` | Implemented |

## Insert

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Content / Image | `insert-image` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |
| Content / Table (split: insert, from clipboard) | `insert-table`, `table-from-clipboard` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |
| Content / Symbol | `insert-symbol` | Editable | `TypographyCommands`, `StudioWindow.AuthoringRibbon` | Implemented |
| Structure / Page marker (split: insert, auto-increment, from PDF page) | `insert-page`, `page-auto-increment`, `page-from-pdf` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |
| Structure / Section break, Page break, Thematic break | `insert-section-break`, `insert-page-break`, `insert-thematic-break` | Editable | `EpubFileCommands`, `StudioWindow.FormatCommands` | Implemented |
| Links / Hyperlink, Anchor | `insert-link`, `insert-anchor` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |

## EPUB (migrated groups)

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Drafts / Apply drafts (split: selected, all) | `apply-drafts`, `apply-selected-drafts` | Drafts exist | `StudioWindow.WorkspaceRibbon` | Implemented |
| Drafts / Drafts, Discard draft | `drafts`, `discard-draft` | Drafts exist | `StudioWindow.WorkspaceRibbon` | Implemented |
| Structure / Edit TOC, Generate TOC, Page list | `toc`, `generate-toc`, `page-list` | Book | `StudioWindow.WorkspaceRibbon` | Implemented |
| Structure / Spine order | `file-move-up`, `file-move-down` | Document selected | `EpubFileCommands`, `StudioWindow.WorkspaceRibbon` | Implemented |
| Package / Metadata, Book language, Identifiers | `metadata` | Book | `StudioWindow.WorkspaceRibbon` | Implemented |
| Package / Cover, Manifest, Resources | `book-cover`, `edit-manifest`, `focus-book` | Book | `StudioWindow.WorkspaceRibbon` | Implemented |
| Validation / Accessibility audit | `accessibility-audit` | Revision | `StudioWindow.AccessibilityAudit` | Implemented, #468 |

## Review (migrated groups)

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Dictionaries / Add word | `add-project-word`, `add-personal-word` | Finding selected | `StudioWindow.WorkspaceRibbon` | Implemented |
| Dictionaries / Ignore | `ignore-once`, `ignore-all`, `manage-ignore` | Finding selected | `StudioWindow.WorkspaceRibbon` | Implemented |
| Dictionaries / Dictionaries | `manage-dictionaries`, `import-dictionary`, `export-dictionary` | Book | `StudioWindow.WorkspaceRibbon` | Implemented |
| Dictionaries / Autocorrect | `autocorrect-list`, `autocorrect-options` | Book | `StudioWindow.WorkspaceRibbon` | Implemented |
| Text cleanup / Fix OCR errors, Normalize typography | `typography` | Editable | `TypographyCommands`, `StudioWindow.WorkspaceRibbon` | Implemented; typography checks tracked in #287 |
| Text cleanup / Dehyphenate | `dehyphenate` | Editable | `StudioWindow.WorkspaceRibbon` | Implemented |
| Text cleanup / Transliterate | `transliterate-to-cyrillic`, `transliterate-to-latin`, `transliterate` | Editable | `StudioWindow.WorkspaceRibbon` | Implemented |
| Text cleanup / Cleanup | `cleanup-unicode`, `cleanup-whitespace`, `cleanup-ligatures`, `cleanup-mixed`, `cleanup-repeated`, `cleanup-confusables` | Editable | `StudioWindow.WorkspaceRibbon`, `ProofingScanCommands` (scoped ligatures) | Implemented |

Icon-only commands keep their full label as accessible name and tooltip.

## References

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Notes / Footnote | `insert-footnote` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |
| Notes / Endnote | `insert-endnote` | Editable | `StudioWindow.AuthoringRibbon` | Implemented; remaining scope in #264 |
| Notes / Next note, Previous note | `next-note`, `previous-note` | Book | `StudioWindow.NoteNavigation` | Implemented |
| Notes / Show notes | `show-notes` | Book | `BookNavigationCommands` | Implemented, #382 |
| Citations / Add citation | `add-citation` | Editable, project library | `ReferenceCommandBindings`, `CitationCommands`, `CitationInsertDialog` | Implemented, #388 |
| Citations / Zotero library | `citation-library` | Book, Zotero Desktop or the web API connected | `ZoteroCommandState`, `StudioWindow.ZoteroConnection`, `ZoteroLibraryDialog`, `ReferenceProviders` | Implemented |
| Search Everywhere / Import bibliographic library | `import-references` | Desktop | `ReferenceCommandBindings`, `CitationCommands` | Implemented, #386 |
| Citations / Edit citation | `edit-citation` | Editable | `ReferenceCommandBindings`, `CitationCommands`, `BookProof.References/Citations/CitationEditing` | Implemented, #389. Covered by `ReferenceSuite.CitationEditing`. |
| Citations / Link existing | `link-citation` | Editable | `ReferenceCommandBindings`, `CitationCommands` | Implemented, #390 |
| Bibliography / Bibliography | `insert-bibliography` | Editable at the caret; Revision for the end of the book or its own document | `ReferenceCommandBindings`, `CitationCommands`, `BibliographyDialog`, `BibliographyGeneration` | Implemented, #393 (cited and explicitly included records in the project style; #392 supplies heading, level and placement, #394 refreshes existing generated content) |
| Bibliography / Citation style | `citation-style` | Revision | `ReferenceCommandBindings`, `CitationCommands`, `CitationStyleDialog`, `CitationStylePreview` | Implemented, #392 (style and locale setting with preview; Refresh #394 applies it to generated citation text) |
| Bibliography / Refresh | `refresh-citations` | Editable revision, with citations or a generated bibliography | `ReferenceCommandBindings`, `CitationCommands`, `CitationRefreshDialog`, `CitationRefresh` | Implemented, #394 (per-change preview of generated citations and bibliography in the project style) |
| Bibliography / Settings | `bibliography-settings` | Revision | `ReferenceCommandBindings`, `CitationCommands`, `BibliographySettingsDialog`, `BibliographySettings` | Implemented, #392 and #393 (project heading, level, placement, explicitly included records and the project's citation format) |
| Navigation / Contents | `generate-toc` | Book | `StudioWindow.AuthoringRibbon` | Implemented |
| Navigation / TOC entry | `toc` | Book | `StudioWindow.AuthoringRibbon` | Implemented |
| Navigation / Cross-reference | `insert-cross-reference` | Editable | `StudioWindow.AuthoringRibbon` | Implemented; remaining scope in #265 |
| Captions & index / Caption | `insert-caption` | Editable | `StudioWindow.AuthoringRibbon` | Implemented |
| Captions & index / Mark index entry | `insert-index-entry` | Editable | `StudioWindow.AuthoringRibbon` | Implemented; remaining scope in #266 |
| Captions & index / List of figures | `list-of-figures` | Editable | `StudioWindow.TableEditing`, `FigureList` | Implemented; figures without a unique identifier are listed without a link |
| Captions & index / Insert index | `insert-index` | Editable | `StudioWindow.Footnotes`, `SourceIndex` | Implemented; subentries and printed-page locators are not generated |
| Captions & index: Index pane, a docked list of the marked terms with their places | `toggle-panel:module-index` | Revision | `IndexPanel` in RichContent | Implemented [#467](https://github.com/VasoliChatGPTOrg/BookProof/issues/467); opens with the References workspace |
| Zotero / Update records | `zotero-update-records` | Open revision with a connected Zotero library | `ZoteroCommandState`, `ZoteroMetadataDialog` | #687. Compare current provider metadata with saved records and apply confirmed changes in one undo step. |
| Zotero / Connect | `zotero-connect` | Desktop | `ZoteroCommandState`, `StudioWindow.ZoteroConnection` | Implemented |
| Zotero / Web API | `zotero-web-connect` | Desktop application with no active connection | `ZoteroCommandState`, `StudioWindow.ZoteroConnection`, `ZoteroWebConnectionDialog` | Implemented, #385 and #603. Session by default, optional protected device storage. |
| Zotero / Refresh web API (icon) | `zotero-web-refresh` | An active or remembered key that the API has not refused | `ZoteroCommandState`, `StudioWindow.ZoteroConnection`, `ZoteroWebConnection` | Implemented, #385 |
| Zotero / Disconnect web API (icon) | `zotero-web-disconnect` | An active or remembered key, including a refused connection | `ZoteroCommandState`, `StudioWindow.ZoteroConnection`, `ZoteroWebConnection` | Implemented, #385 |
| Zotero / Unlink citations | `unlink-citations` | Editable | `ReferenceCommandBindings`, `StudioWindow.CitationUnlinking`, `BookProof.References/Citations/CitationUnlinking` | Implemented, #395. Covered by `ReferenceSuite.CitationEditing`. |

### Availability by edition

The full edition includes References and Zotero. Set `BookProofIncludeZotero=false`
to keep offline bibliographic imports and citation editing while omitting the
provider. Set `BookProofIncludeReferences=false` to omit both features. Existing
workspaces retain the command IDs and show a localized explanation for disabled
commands. Saving a book in either edition preserves its library, citation anchors
and style settings. The two editions are exercised by
`tests/BookProof.Build.Tests/DesktopEditionTests.cs` and `tests/BookProof.SingleView.Tests` (#659).

### Zotero Web connection (#385, #603, #659)

Opening a book or switching workspaces never reads the saved key. After a
restart, **Refresh** explicitly retrieves the key from the platform store.
Cancelling that read keeps the choice available for a later retry.
**Disconnect** immediately prevents further use of the key, even while the
platform is still removing it. A delayed read cannot restore a disconnected
key or replace a newer connection. A late validation response cannot start
a new library listing for a disconnected account. These operations leave the
project's references and Undo history intact.

### Offline bibliographic import

On desktop, open **Search Everywhere** and choose **Import bibliographic library**. Pick a UTF-8 BibTeX (`.bib`), RIS (`.ris`) or CSL JSON (`.json`) file and choose a destination to preview the result. The project library requires an open revision and adds an undoable metadata change. The local library is stored beside Studio settings and is available without an open book. Both destinations store complete supported snapshots for offline use. Cancel keeps both libraries as they were before the preview.

The preview counts new records, duplicates, conflicts and invalid records for the selected destination. Import adds only unambiguous new records. A key combines the format, a digest of the normalized absolute source path, and the BibTeX citation key, CSL ID, or RIS ID. RIS without an ID uses its DOI, or a digest of the original tagged record when the DOI is also absent. The saved source identity contains no path in plain text. Copies at different paths have independent identities. Same-key records with differing mapped metadata appear as conflicts, and the existing records are preserved.

The importer maps type, title, creators, date, edition, DOI, ISBN, ISSN, language and container title. BibTeX supports grouping, string definitions and declared month abbreviations. TeX commands are retained as text, with no TeX evaluation. RIS preserves the written date and maps its author and editor tags. CSL JSON accepts an array of items with string or numeric IDs and supports ordered authors, editors and translators, including institutional names and date ranges. The snapshots omit fields outside this mapping, including attachments, URLs, abstracts, formatting hints and provider-specific extensions. Missing metadata stays empty.

## Application palettes

The theme commands (`theme-light`, `theme-dark`, `theme-graphite`, `theme-warm-light`, `theme-system`) choose a local
preference; no author CSS changes ([#379](https://github.com/VasoliChatGPTOrg/BookProof/issues/379)).

| Concern | Production owner | Status |
| --- | --- | --- |
| Miniature workspace preview of each theme with the theme in use marked | `StudioWindow.RibbonAppearance` | Implemented, #379 |
| Default Fluent controls (slider, tree and list selection, check marks, focus borders) take the palette accent in every palette, in dialogs and floating windows | `Shell/FluentAccent` | Implemented, #379 |
| Active (accent) and success colors differ in hue in every standard palette | `Themes/StudioStyles.axaml` | Implemented, #379 |

Verified by `ShellChecks.PaletteAccents` and the contrast checks of `StyleChecks.Contrast`.

## Known presentation gaps

- A collapsed group shows its whole caption on up to two lines.
- New commands reuse existing glyphs until their own are drawn ([#356](https://github.com/VasoliChatGPTOrg/BookProof/issues/356)).
