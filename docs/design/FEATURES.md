# BookProof feature implementation backlog

<!-- checklist-summary:start -->
**93 completed · 98 remaining · 191 total**

[All completed and remaining features](#all-features-completed-and-remaining) · [Standalone table](CHECKLIST.md) · ☑ completed · ☐ remaining

| Done | Area | Completed | Remaining |
|:---:|---|---:|---:|
| ☐ | Application shell | 11 | 1 |
| ☐ | Workspace state | 9 | 1 |
| ☐ | Tabs and docking | 2 | 8 |
| ☐ | WYSIWYG and rendering | 1 | 9 |
| ☐ | Pages and EPUB flow | 11 | 1 |
| ☐ | Source editor | 13 | 3 |
| ☐ | Content editing | 2 | 15 |
| ☐ | Comparison | 5 | 9 |
| ☑ | PDF reference | 14 | 0 |
| ☑ | Synchronization | 2 | 0 |
| ☐ | Review queue | 6 | 6 |
| ☐ | Book structure and resources | 2 | 9 |
| ☐ | Find and replace | 4 | 3 |
| ☐ | Validation | 2 | 7 |
| ☐ | Projects and export | 4 | 6 |
| ☐ | Themes and icons | 4 | 10 |
| ☐ | Accessibility and performance | 1 | 10 |
<!-- checklist-summary:end -->

Updated: 2026-11-15. Requirements come from the conversation and the
[mockup catalog](README.md). **M08 governs interface hierarchy**; M02–M06 define
additional workflows rather than requiring their superseded crowded controls.
Completed items move to [COMPLETED.md](COMPLETED.md), preserving IDs and evidence.

This is a backlog, not a claim that the mockups are finished software. Keep items
unchecked until implementation and acceptance checks pass. Extend existing
foundations instead of implementing the same engine behavior twice.

Priority: **P0** = data/state/safe persistence; **P1** = primary workflows and
accessibility/themes; **P2** = advanced shown or implied capabilities. IDs remain
stable for issues, commits, and dependency tracking.

The [navigation and three-source synchronization priority group](NAVIGATION-SYNC-PLAN.md)
is verified. Continue the remaining backlog one verified feature/commit/push at a time.

## Existing foundations to preserve

| Area | Existing foundation | Remaining design work |
|---|---|---|
| UI | StudioWindow is the only production UI; the legacy MainWindow and its styles have been removed. | Complete action wiring, flexible docking, layout persistence, and remaining inspector tools. |
| EPUB source | Resource/heading inspection, strict XHTML application, portable projects, and unchanged-resource preservation. | Advanced source editing, editable CSS/resources, structural commands, and complete linked editing. |
| Text comparison | Spine-wide projection, Unicode-aware comparison, footnotes/page markers, correction, review status, and Undo. | Separate source comparison, advanced merging, and remaining comparison presentation. |
| PDF | Bounded background rendering, a full source column, semantic page links and a calibration manager with mapping provenance. | Remaining general editor/review integration; coordinate regions and context-bound manual verification are implemented. |
| Validation | Structure/CSS/footnote/page/metadata inspection and configurable export gating. | Contextual problem navigation and unified editor feedback. |
| Assets | Eight mockups and 92 themeable SVG/Avalonia geometries with light/dark contact sheets. | Remaining command integration and complete runtime appearance coverage. |

## 1. Application shell, ribbon, and hierarchy — P1 — M08

- [ ] UI-11 Distinguish active, hover, focus, dirty, and read-only states and expose them to keyboard users and screen readers.

Acceptance: The default application uses M08 hierarchy, with no discarded switchboard rows. Document content starts directly beneath tabs/source headers, and controls remain reachable at the supported minimum window size.

## 2. Workspace state and document locations — P0 — All screens

- [ ] MODE-08 Split uses one document session, two views, and one dirty/Undo model rather than two divergent document copies.

Acceptance: Open the same edited paragraph in every supported editor/work mode without losing content. Unsupported combinations never pretend to render a valid alternative view.

## 3. Document tabs and dockable workspace — P1 — M03/M04/M06/M08

- [ ] WORK-01 Separate document tabs from tool-window tabs; show file name, dirty marker, close action, and an accessible full-path/source tooltip.
- [ ] WORK-02 Keep drafts, selections, scroll positions, and context for multiple open HTML/CSS documents when panels move between docking regions.
- [ ] WORK-03 Tab reordering, opening, and closing respect save/discard/cancel behavior for pending drafts.
- [ ] WORK-05 Allow Changes/Book, Inspector/Structure, Correction, Validation, and Find in EPUB to dock, hide, pin, and float.
- [ ] WORK-06 Extend docking without disconnecting commands, selections, or document updates when a panel hides or floats.
- [ ] WORK-07 Provide saved Edit, Compare, and PDF three-way layouts plus Reset layout.
- [ ] WORK-08 Remember groups, sizes, and visibility; floating windows must remain reachable after monitor configuration changes.
- [ ] WORK-09 Closing a floating window redocks its panel; menus and keyboard commands provide alternatives to drag and drop.

Acceptance: Moving, floating, hiding, or restoring a panel retains document content, pending drafts, selection, and accessible navigation.

## 4. WYSIWYG editing and book rendering — P0/P1 — M02/M03/M08

- [ ] DESIGN-01 Implement an editable rich-text revision view rather than only a read-only text projection.
- [ ] DESIGN-02 Read and write semantic XHTML while preserving IDs, references, inline boundaries, footnotes, page markers, and unknown permitted structures.
- [ ] DESIGN-03 Render headings, paragraphs, lists, quotations, emphasis, images, tables, and footnotes without silently discarding unsupported content.
- [ ] DESIGN-04 Define the supported CSS subset and a clear fallback; do not present the renderer as an unrestricted browser with complete CSS/JavaScript execution.
- [ ] DESIGN-05 Support caret placement, selection across inline elements, copy/cut/paste, IME, and Unicode input including Serbian Latin and Cyrillic.
- [ ] DESIGN-06 Separate neutral proofing typography, EPUB styles, and reading preferences; zoom, dark paper, and reading fonts must not alter exports.
- [ ] DESIGN-08 Diff and reviewed decorations are view-only and must never become strike/underline tags, classes, or styles in serialized EPUB content.
- [ ] DESIGN-09 WYSIWYG changes update the shared source model, validation, and comparison with debouncing and reliable transactions.
- [ ] DESIGN-10 Keep unsupported elements intact, visibly identifiable, and accessible through Code/Structure editing.

Acceptance: Edits survive Code/Design switching and export/reopen while retaining inline markup and structural identities. Unsupported rendering never silently deletes book content.

## 5. Pages, continuous flow, and EPUB scope — P0/P1 — M02/M03/M05

- [ ] FLOW-10 Use lazy loading/virtualization for large books while retaining selections and accurate locations as visible blocks are recycled.

Acceptance: Use at least two spine documents in each layout/scope. Boundaries remain visible metadata and each source resource exports independently.

## 6. Advanced source editor and linked split — P1/P2 — M04

- [ ] CODE-02 Provide folding, indentation guides, matching tags/brackets, indentation controls, and independently configurable word wrap.
- [ ] CODE-08 Provide Go to line, find/replace, matching-tag navigation, and navigation to referenced resources across tabs.
- [ ] CODE-09 Allow controlled editing of CSS and required textual EPUB resources currently read-only, with appropriate validation.

Acceptance: Source and Design share one draft; malformed source remains intact and cannot overwrite a valid book or be silently replaced by stale preview content.

## 7. Advanced content editing — P1/P2 — M03/M04

- [ ] EDIT-02 Provide consistent bold, italic, underline, and strikethrough behavior for mixed selections.
- [ ] EDIT-04 Alignment, indentation, before/after spacing, and line spacing show actual values for the current selection.
- [ ] EDIT-05 Edit ordered/unordered lists while preserving valid XHTML structure and nesting.
- [ ] EDIT-06 Insert/edit/remove links using existing IDs and validate internal targets; block executable URLs under the active profile.
- [ ] EDIT-07 Image insertion updates manifest resources and edits alternative text, dimensions, and descriptions using safe archive paths.
- [ ] EDIT-08 Table commands cover rows, columns, headers, and captions while preserving table semantics rather than rasterizing content.
- [ ] EDIT-09 Footnote commands create/edit noteref links, bodies, and backlinks with unique IDs.
- [ ] EDIT-10 Edit pagebreak markers, labels, and IDs without inserting spaces inside words.
- [ ] EDIT-11 Paste offers plain text, supported formatting, or matching the target style; sanitize unsupported clipboard content without executing scripts.
- [ ] EDIT-12 Clear formatting and format painter affect the selection without unintentionally removing links, footnotes, or semantic IDs.
- [ ] EDIT-13 Smart quotes, nonbreaking spaces, soft hyphens, and diacritic/OCR substitutions are explicit, language-aware, configurable, and undoable.
- [ ] EDIT-14 Document/element language supports sr-Latn, sr-Cyrl, and other BCP 47 tags without silently changing the entire book language.
- [ ] EDIT-15 Optional formatting marks, rulers, and whitespace display assist editing without changing exported content.
- [ ] EDIT-16 Provide transactional Undo/Redo shared by source, Design, corrections, replacement, and structural commands.
- [ ] EDIT-17 Dirty state, history, and Apply draft behavior have consistent meanings across editors and tabs.

Acceptance: Formatting and structural edits are semantic, undoable, validated, and limited to the intended revision content.

## 8. Visual and source comparison — P0/P1 — M02/M05/M08

- [ ] DIFF-01 Two simultaneous panes clearly identify original/revision, file names, and read-only/editable roles.
- [ ] DIFF-02 Keep semantic text comparison independent of file splits and markup; offer separate XHTML/CSS source comparison.
- [ ] DIFF-03 Source comparison supports side-by-side and inline views with accurate line numbers for each side.
- [ ] DIFF-05 Distinguish deletions and insertions through text/shape decorations as well as color, with theme-appropriate contrast.
- [ ] DIFF-08 Provide a change overview/minimap showing hunks and location with keyboard and mouse navigation.
- [ ] DIFF-10 Keep ignore spacing/soft hyphens/include hidden and footnote scope explicit and explained.
- [ ] DIFF-11 Distinguish text, punctuation, missing words, paragraph, style, and semantic changes without presenting uncertain automatic classification as fact.
- [ ] DIFF-12 Source comparison groups results by file and supports Next file; differing names/spine splits must not break semantic comparison.
- [ ] DIFF-14 Keep visual decorations, source formatting, and semantic formatting distinct; never serialize comparison decorations as book markup.

Acceptance: Comparison remains correct across different wrapping/file splits, and view decorations never become exported markup.

## 9. Three-way comparison and original PDF — P0/P1 — M06


Acceptance: Show all three sources with independent controls. Calibration and unresolved mappings remain explicit; verification requires an actual user decision.

PDF OCR and automatic proof of textual equivalence are not promised by these mockups. They require a separate specification and reliability evidence if introduced. A PDF reference never becomes a third mergeable XHTML source.

## 10. Review queue and corrections — P0/P1 — M02/M05/M06/M08

- [ ] REVIEW-01 Each Changes entry shows a concise excerpt, type, path, paragraph/line, and page when known.
- [ ] REVIEW-05 Accept retains the revision and records the decision; Reject/Restore original restores the exact baseline hunk. Use consistent command semantics.
- [ ] REVIEW-08 Accept all in file and batch commands have an explicit scope, preview counts, and transactional Undo; never silently include hidden files.
- [ ] REVIEW-09 Merge buttons/gutter arrows clearly show direction and accessible names; never overwrite the original.
- [ ] REVIEW-10 Track review decisions by stable identity/content and conservatively invalidate them when corresponding text changes.
- [ ] REVIEW-12 Correction, source drafts, and Undo follow one policy for unresolved drafts and conflict messages.

Acceptance: Review-only actions leave book bytes unchanged. Corrections apply atomically before selection advances and preserve the current change on failure.

## 11. Explorer, DOM/CSS, and metadata — P1/P2 — M03/M04/M08

- [ ] EPUB-03 Add/rename/remove/reorder files through explicit operations that atomically update manifest, spine, and internal references.
- [ ] EPUB-04 The Text inspector displays and edits style, font, paragraph settings, language, and semantic tag for the current selection.
- [ ] EPUB-05 Structure shows the DOM and breadcrumb, with linked DOM/source/Design selection.
- [ ] EPUB-06 CSS inspection distinguishes specified/computed values, inheritance, selector, and source rule location.
- [ ] EPUB-07 Safely edit class, ID, and permitted attributes while validating references and uniqueness.
- [ ] EPUB-08 The table-of-contents editor shows hierarchy, targets, and spine order and validates every applied change.
- [ ] EPUB-09 Metadata editing covers title, author, language, identifier, and existing metadata without deleting unknown fields.
- [ ] EPUB-10 Images, fonts, and other binary resources have inspection/preview and safe replacement; not every resource is a source editor.
- [ ] EPUB-11 Allow a collapsed PDF source preview in Inspector while retaining the full third-pane workflow.

Acceptance: Resource/DOM/CSS commands update the actual model and all affected references atomically, without dropping unknown permitted data.

## 12. Find and replace — P1/P2 — M03/M04/M05

- [ ] FIND-04 Results include file, excerpt, and actual source/semantic location; Next/Previous and result navigation work in all editors.
- [ ] FIND-05 Replace previews the selection and affects only editable revision content; Replace all has preview and transactional Undo.
- [ ] FIND-06 Text replacement across inline tags preserves structure; file boundaries and unsupported regex transformations produce clear errors.

Acceptance: Search scope is explicit; replacement preserves markup, respects resource boundaries, and is reversible.

## 13. Validation and content safety — P0/P1 — All screens

- [ ] VALID-01 Validate well-formed XHTML, archive paths, internal links, IDs, footnote/backlink integrity, and pagebreak markers before applying edits.
- [ ] VALID-02 Apply the existing element/attribute/class/CSS/metadata profile to WYSIWYG, source, and batch changes.
- [ ] VALID-03 Problems distinguishes errors, warnings, and suggestions with description, rule, location, and source navigation.
- [ ] VALID-05 Preview never executes scripts, event handlers, executable URLs, or external resources; preserve local processing.
- [ ] VALID-06 Invalid drafts never overwrite the valid book; Save/Export explains blocking errors and navigates to them.
- [ ] VALID-07 Export uses the active profile and semantic errors; profile changes are explicit and persisted.
- [ ] VALID-09 JSON report export includes scope, version, and locations and excludes view-only comparison decorations.

Acceptance: Validation identifies its source version/scope and blocks unsafe application/export without destroying drafts.

## 14. Projects, saving, and export — P0 — All screens

- [ ] SAVE-01 Portable projects support original, revision, optional PDF, and a single-book Edit-only session.
- [ ] SAVE-02 Version persisted review decisions, PDF anchors/verification, validation profile, open documents, and editor locations.
- [ ] SAVE-03 Apply/Save/Export treat all open drafts consistently, including CSS and inactive document tabs.
- [ ] SAVE-08 Opening another project, replacing inputs, closing tabs/windows, and exiting honor save/discard/cancel for every pending draft.
- [ ] SAVE-09 Provide crash recovery with explicit version selection; recovery is not the same as a user Save.
- [ ] SAVE-10 Open older projects or explain incompatibility without silently losing state.

Acceptance: Save/reopen retains project content and supported state; failures/cancellation never claim success or lose drafts.

## 15. Light/Dark/System and icons — P1 — Additional user requirement

- [ ] THEME-02 Replace hardcoded UI colors in shell, panels, menus, editor status, popups, and floating windows with shared theme resources.
- [ ] THEME-03 Theme syntax highlighting, selection, caret, diff text/backgrounds, minimap, validation, and hover/focus/disabled states.
- [ ] THEME-05 Keep original PDF faithful to the scan; optional night rendering is display-only and clearly identified without altering PDF data.
- [ ] THEME-06 Connect the 92 supplied geometries to actual commands; never use the generated PNG reference sheet as a production sprite.
- [ ] THEME-08 External SVG/Image controls need a renderer/mask or native geometry; never assume parent foreground automatically recolors them.
- [ ] THEME-10 Check both contact sheets and actual controls at 16/20/24 pixels, different DPI settings, and OS high contrast.
- [ ] THEME-11 Provide at least 4.5:1 for ordinary UI text and 3:1 for relevant icons/focus against actual backgrounds; treat disabled states separately.
- [ ] THEME-12 Every status uses shape/text as well as color; themes must preserve Accept/Reject/Reviewed/Warning meanings.
- [ ] THEME-13 Keep the brand logo as a separate asset with verified contrast rather than masking action icons with branding.
- [ ] THEME-14 Add dark equivalents of key application mockups after theme integration; existing dark icon sheets are not proof of a dark runtime UI.

Acceptance: Check Light/Dark/System, shared icon paths, readable text/diff/caret, floating windows, and unchanged exported content.

## 16. Accessibility, localization, and performance — P1/P2 — All screens

- [ ] QUALITY-01 Ribbon, menus, document tabs, status actions, and panels support keyboard navigation with visible focus and logical ordering.
- [ ] QUALITY-02 Icons have meaningful accessible names; tooltips are not the only explanation. Code/Split/Design announces the active view.
- [ ] QUALITY-03 Selection, problem, and save announcements do not flood screen readers on every scroll or keystroke.
- [ ] QUALITY-04 Support font/DPI scaling without clipping small status actions; discreet artwork still has usable hit targets.
- [ ] QUALITY-05 Centralize UI strings for English/Serbian localization and respect Ctrl/Cmd conventions without changing the book language.
- [ ] QUALITY-06 Long paths/titles truncate with full accessible labels and never stretch the ribbon or overlap document content.
- [ ] QUALITY-07 Loading, pagination, PDF rendering, comparison, and validation support progress/cancellation; stale work never overwrites newer results.
- [ ] QUALITY-08 Test large EPUBs/scans for responsive scrolling, memory use, and saving, with measured budgets before acceptance.
- [ ] QUALITY-09 Provide equivalent core workflows, native file dialogs, and floating-window behavior on Windows, Linux, and macOS.
- [ ] QUALITY-10 Keep basic book operations local; command search, icons, preview, and validation must not require network access.

Acceptance: Exercise core workflows with keyboard, scaling, supported platforms, and representative large local documents.

## Delivery order and acceptance matrix

1. **Foundations:** independent modes/locations, transactions/history, saving, and validation. Prove safe round trips on sample books with footnotes/page markers.
2. **Shell/themes:** M08 hierarchy, workspace behavior, appearance, and icons. Check both appearances and keyboard access before multiplying controls.
3. **Editors:** Design/flow and linked source editing, followed by advanced formatting, structure, and search.
4. **Comparison:** review/merge and PDF three-way workflows with accurate anchors and explicit verification.
5. **Final checks:** supported combinations below, measured performance, and platform smoke tests. Close each item only with evidence.

| Workflow | Required acceptance evidence |
|---|---|
| Edit · Design · Current HTML | Type/format/add a footnote, switch to Code, save/reopen/export, and retain structure plus Undo/Redo. |
| Edit · Design · Entire EPUB | Pages and Continuous cross at least two spine files; visible boundaries do not enter exported content. |
| Edit · Split | Selection/editing works in both directions; temporary invalid XHTML does not destroy the valid model. |
| Compare · Design | Original/revision align semantically despite different wrapping; Reviewed never changes text. |
| Compare · Code | Inline/side-by-side and cross-file navigation; merging changes only revision content and never exports decorations. |
| PDF three-way | Three full panes, independent zoom, numeric/nonnumeric calibration, unresolved mapping, and explicit manual verification. |
| Mode changes | Retain dirty drafts, selection, active document, and history across every supported transition. |
| Appearance | Light/Dark/System, shared icon geometry, readable text/diff/caret, floating windows, and unchanged exports. |
| Persistence/errors | Old/new project round trips, cancelled dialogs, invalid drafts, failed export, and recovery without data loss. |

Tests should protect these outcomes and content preservation. Review visual alignment
against M08 rather than tests that merely repeat the control hierarchy.

<!-- full-checklist:start -->
## All features: completed and remaining

**93 completed · 98 remaining · 191 total**

☑ completed · ☐ remaining

| Done | ID | Area | Feature |
|:---:|---|---|---|
| ☑ | [UI-01](COMPLETED.md) | Application shell | Replace the heavy dark header with a restrained title bar showing the book title, save state, and platform-appropriate window controls. |
| ☑ | [UI-02](COMPLETED.md) | Application shell | Organize File, Home, Insert, Compare, Review, EPUB, and View around the current task instead of displaying every command at once. |
| ☑ | [UI-03](COMPLETED.md) | Application shell | Keep the ribbon compact: closely grouped icons and labels, clear Sources/Changes/Review groups, and no full-width spacing between commands. |
| ☑ | [UI-04](COMPLETED.md) | Application shell | Preserve ribbon collapse and its keyboard shortcut; expanding a ribbon tab must retain the working context. |
| ☑ | [UI-05](COMPLETED.md) | Application shell | Do not add a permanent Mode/Editor/Layout/Scope switchboard; expose these choices through context, menus, and shortcuts. |
| ☑ | [UI-06](COMPLETED.md) | Application shell | Place understated Code/Split/Design text actions in the active document status line below the content, without large pill buttons. |
| ☑ | [UI-07](COMPLETED.md) | Application shell | The local status line identifies the active source and file; changing focus updates context without changing another document unintentionally. |
| ☑ | [UI-08](COMPLETED.md) | Application shell | The global status line shows validation, local processing, position, and zoom without duplicating editor switches. |
| ☑ | [UI-09](COMPLETED.md) | Application shell | Give Save and Export EPUB a clear hierarchy; disabled, busy, and error states must reflect the actual project state. |
| ☑ | [UI-10](COMPLETED.md) | Application shell | Provide command search with names, keyboard access, and navigation to the selected command or panel. |
| ☐ | [UI-11](FEATURES.md) | Application shell | Distinguish active, hover, focus, dirty, and read-only states and expose them to keyboard users and screen readers. |
| ☑ | [UI-12](COMPLETED.md) | Application shell | Keep the optional ruler hidden by default; expose it through View and remember the preference. |
| ☑ | [MODE-01](COMPLETED.md) | Workspace state | Model Edit/Compare, Code/Split/Design, Pages/Continuous, and Current HTML/Entire EPUB as independent state axes. |
| ☑ | [MODE-02](COMPLETED.md) | Workspace state | Allow editing a single revision book without requiring an original or displaying an empty comparison pane. |
| ☑ | [MODE-03](COMPLETED.md) | Workspace state | Allow comparing an original and revision; switching from Edit preserves content, drafts, Undo history, and location. |
| ☑ | [MODE-04](COMPLETED.md) | Workspace state | Editor controls affect the active EPUB pane; originals remain read-only and PDF has no Code/Design or HTML scope. |
| ☑ | [MODE-05](COMPLETED.md) | Workspace state | Represent a location with source, resource path, element/text offset, and selection direction rather than only line numbers or pixels. |
| ☑ | [MODE-06](COMPLETED.md) | Workspace state | Changing views preserves the active tab, selection, caret, appropriate zoom, and approximate reading location. |
| ☑ | [MODE-07](COMPLETED.md) | Workspace state | Code uses continuous source lines; disable or clearly explain Pages and rulers when they do not apply to the current renderer. |
| ☐ | [MODE-08](FEATURES.md) | Workspace state | Split uses one document session, two views, and one dirty/Undo model rather than two divergent document copies. |
| ☑ | [MODE-09](COMPLETED.md) | Workspace state | Distinguish Current HTML/Entire EPUB view scope from Main text/Footnotes/Main + footnotes comparison content scope. |
| ☑ | [MODE-10](COMPLETED.md) | Workspace state | Persist modes and focus in the project or local session with versioning and a safe fallback for older projects. |
| ☐ | [WORK-01](FEATURES.md) | Tabs and docking | Separate document tabs from tool-window tabs; show file name, dirty marker, close action, and an accessible full-path/source tooltip. |
| ☐ | [WORK-02](FEATURES.md) | Tabs and docking | Keep drafts, selections, scroll positions, and context for multiple open HTML/CSS documents when panels move between docking regions. |
| ☐ | [WORK-03](FEATURES.md) | Tabs and docking | Tab reordering, opening, and closing respect save/discard/cancel behavior for pending drafts. |
| ☑ | [WORK-04](COMPLETED.md) | Tabs and docking | Support multiple editor groups and resizable splitters for two or three simultaneous sources. |
| ☐ | [WORK-05](FEATURES.md) | Tabs and docking | Allow Changes/Book, Inspector/Structure, Correction, Validation, and Find in EPUB to dock, hide, pin, and float. |
| ☐ | [WORK-06](FEATURES.md) | Tabs and docking | Extend docking without disconnecting commands, selections, or document updates when a panel hides or floats. |
| ☐ | [WORK-07](FEATURES.md) | Tabs and docking | Provide saved Edit, Compare, and PDF three-way layouts plus Reset layout. |
| ☐ | [WORK-08](FEATURES.md) | Tabs and docking | Remember groups, sizes, and visibility; floating windows must remain reachable after monitor configuration changes. |
| ☐ | [WORK-09](FEATURES.md) | Tabs and docking | Closing a floating window redocks its panel; menus and keyboard commands provide alternatives to drag and drop. |
| ☑ | [WORK-10](COMPLETED.md) | Tabs and docking | At narrower widths, collapse secondary panels while keeping the central text readable. |
| ☐ | [DESIGN-01](FEATURES.md) | WYSIWYG and rendering | Implement an editable rich-text revision view rather than only a read-only text projection. |
| ☐ | [DESIGN-02](FEATURES.md) | WYSIWYG and rendering | Read and write semantic XHTML while preserving IDs, references, inline boundaries, footnotes, page markers, and unknown permitted structures. |
| ☐ | [DESIGN-03](FEATURES.md) | WYSIWYG and rendering | Render headings, paragraphs, lists, quotations, emphasis, images, tables, and footnotes without silently discarding unsupported content. |
| ☐ | [DESIGN-04](FEATURES.md) | WYSIWYG and rendering | Define the supported CSS subset and a clear fallback; do not present the renderer as an unrestricted browser with complete CSS/JavaScript execution. |
| ☐ | [DESIGN-05](FEATURES.md) | WYSIWYG and rendering | Support caret placement, selection across inline elements, copy/cut/paste, IME, and Unicode input including Serbian Latin and Cyrillic. |
| ☐ | [DESIGN-06](FEATURES.md) | WYSIWYG and rendering | Separate neutral proofing typography, EPUB styles, and reading preferences; zoom, dark paper, and reading fonts must not alter exports. |
| ☑ | [DESIGN-07](COMPLETED.md) | WYSIWYG and rendering | Originals allow reading, selection, and copying without any write path to the original book. |
| ☐ | [DESIGN-08](FEATURES.md) | WYSIWYG and rendering | Diff and reviewed decorations are view-only and must never become strike/underline tags, classes, or styles in serialized EPUB content. |
| ☐ | [DESIGN-09](FEATURES.md) | WYSIWYG and rendering | WYSIWYG changes update the shared source model, validation, and comparison with debouncing and reliable transactions. |
| ☐ | [DESIGN-10](FEATURES.md) | WYSIWYG and rendering | Keep unsupported elements intact, visibly identifiable, and accessible through Code/Structure editing. |
| ☑ | [FLOW-01](COMPLETED.md) | Pages and EPUB flow | Display a single HTML/XHTML file as paginated sheets or as a continuous document. |
| ☑ | [FLOW-02](COMPLETED.md) | Pages and EPUB flow | Display the entire EPUB in spine order as a continuous flow across files without manually opening the next HTML document. |
| ☑ | [FLOW-03](COMPLETED.md) | Pages and EPUB flow | Provide pagination across the entire EPUB, including transitions between spine documents. |
| ☑ | [FLOW-04](COMPLETED.md) | Pages and EPUB flow | Show subtle resource-path and file-boundary labels in Entire EPUB; these are UI metadata, not book content. |
| ☑ | [FLOW-05](COMPLETED.md) | Pages and EPUB flow | Entire EPUB Code view keeps separate source documents with headers and local line numbers; never save several XML roots as one file. |
| ☑ | [FLOW-06](COMPLETED.md) | Pages and EPUB flow | Switching to Current HTML selects the file at the current location; switching back to Entire EPUB retains that location. |
| ☑ | [FLOW-07](COMPLETED.md) | Pages and EPUB flow | Distinguish rendered editor page numbers, printed EPUB page labels, and physical PDF page indices in status and navigation. |
| ☑ | [FLOW-08](COMPLETED.md) | Pages and EPUB flow | Define page size, margins, zoom, and wrapping as view preferences with a clear reset action. |
| ☑ | [FLOW-09](COMPLETED.md) | Pages and EPUB flow | View pagination never changes source text, spine order, pagebreak markers, or CSS. |
| ☐ | [FLOW-10](FEATURES.md) | Pages and EPUB flow | Use lazy loading/virtualization for large books while retaining selections and accurate locations as visible blocks are recycled. |
| ☑ | [FLOW-11](COMPLETED.md) | Pages and EPUB flow | Prevent unsupported edits across file boundaries; provide a clear explanation or an explicit structural command. |
| ☑ | [FLOW-12](COMPLETED.md) | Pages and EPUB flow | Heading, ID, page, and change navigation works in both layouts and both view scopes. |
| ☑ | [CODE-01](COMPLETED.md) | Source editor | Replace the plain source TextBox with an XHTML/CSS editor supporting syntax highlighting and line numbers. |
| ☐ | [CODE-02](FEATURES.md) | Source editor | Provide folding, indentation guides, matching tags/brackets, indentation controls, and independently configurable word wrap. |
| ☑ | [CODE-03](COMPLETED.md) | Source editor | Autocomplete valid elements, attributes, classes, IDs, links, and resource paths from the active EPUB. |
| ☑ | [CODE-04](COMPLETED.md) | Source editor | Diagnostics identify the actual file, line, column, and error range; selecting a problem navigates to its source. |
| ☑ | [CODE-05](COMPLETED.md) | Source editor | Format source is an explicit undoable action and must not change text content or silently discard markup. |
| ☑ | [CODE-06](COMPLETED.md) | Source editor | Clean HTML previews proposed transformations and their text/structure effects before applying them. |
| ☑ | [CODE-07](COMPLETED.md) | Source editor | Wrap/unwrap selection and rename-tag commands check well-formedness while retaining selection and semantics. |
| ☐ | [CODE-08](FEATURES.md) | Source editor | Provide Go to line, find/replace, matching-tag navigation, and navigation to referenced resources across tabs. |
| ☐ | [CODE-09](FEATURES.md) | Source editor | Allow controlled editing of CSS and required textual EPUB resources currently read-only, with appropriate validation. |
| ☑ | [CODE-10](COMPLETED.md) | Source editor | Show caret line/column, encoding, source type, and read-only/draft state in the local status line. |
| ☑ | [CODE-11](COMPLETED.md) | Source editor | Split displays source and editable Design side by side for the same document with a resizable divider. |
| ☑ | [CODE-12](COMPLETED.md) | Source editor | Source element selection highlights the corresponding Design element; Design selection navigates to source and CSS/DOM inspection. |
| ☑ | [CODE-13](COMPLETED.md) | Source editor | Linked scrolling is optional and uses semantic anchors; manual scrolling must not cause recursive jumping. |
| ☑ | [CODE-14](COMPLETED.md) | Source editor | Invalid temporary source remains a draft: clearly label the last valid Design view as stale and never overwrite the invalid source. |
| ☑ | [CODE-15](COMPLETED.md) | Source editor | A valid draft refreshes preview without resetting caret/scroll; coalesce changes and retain a logical Undo transaction. |
| ☑ | [CODE-16](COMPLETED.md) | Source editor | Optionally support horizontal/vertical split layouts and independently persisted source font size and zoom. |
| ☑ | [EDIT-01](COMPLETED.md) | Content editing | Apply Body, Heading 1–6, Quote, subtitle, and existing book classes semantically. |
| ☐ | [EDIT-02](FEATURES.md) | Content editing | Provide consistent bold, italic, underline, and strikethrough behavior for mixed selections. |
| ☑ | [EDIT-03](COMPLETED.md) | Content editing | Edit named styles through a Word-like dialog with visual/CSS previews. Generate one reusable CSS rule per style for font, size, color, highlight, and paragraph properties; avoid uncontrolled inline-style accumulation. |
| ☐ | [EDIT-04](FEATURES.md) | Content editing | Alignment, indentation, before/after spacing, and line spacing show actual values for the current selection. |
| ☐ | [EDIT-05](FEATURES.md) | Content editing | Edit ordered/unordered lists while preserving valid XHTML structure and nesting. |
| ☐ | [EDIT-06](FEATURES.md) | Content editing | Insert/edit/remove links using existing IDs and validate internal targets; block executable URLs under the active profile. |
| ☐ | [EDIT-07](FEATURES.md) | Content editing | Image insertion updates manifest resources and edits alternative text, dimensions, and descriptions using safe archive paths. |
| ☐ | [EDIT-08](FEATURES.md) | Content editing | Table commands cover rows, columns, headers, and captions while preserving table semantics rather than rasterizing content. |
| ☐ | [EDIT-09](FEATURES.md) | Content editing | Footnote commands create/edit noteref links, bodies, and backlinks with unique IDs. |
| ☐ | [EDIT-10](FEATURES.md) | Content editing | Edit pagebreak markers, labels, and IDs without inserting spaces inside words. |
| ☐ | [EDIT-11](FEATURES.md) | Content editing | Paste offers plain text, supported formatting, or matching the target style; sanitize unsupported clipboard content without executing scripts. |
| ☐ | [EDIT-12](FEATURES.md) | Content editing | Clear formatting and format painter affect the selection without unintentionally removing links, footnotes, or semantic IDs. |
| ☐ | [EDIT-13](FEATURES.md) | Content editing | Smart quotes, nonbreaking spaces, soft hyphens, and diacritic/OCR substitutions are explicit, language-aware, configurable, and undoable. |
| ☐ | [EDIT-14](FEATURES.md) | Content editing | Document/element language supports sr-Latn, sr-Cyrl, and other BCP 47 tags without silently changing the entire book language. |
| ☐ | [EDIT-15](FEATURES.md) | Content editing | Optional formatting marks, rulers, and whitespace display assist editing without changing exported content. |
| ☐ | [EDIT-16](FEATURES.md) | Content editing | Provide transactional Undo/Redo shared by source, Design, corrections, replacement, and structural commands. |
| ☐ | [EDIT-17](FEATURES.md) | Content editing | Dirty state, history, and Apply draft behavior have consistent meanings across editors and tabs. |
| ☐ | [DIFF-01](FEATURES.md) | Comparison | Two simultaneous panes clearly identify original/revision, file names, and read-only/editable roles. |
| ☐ | [DIFF-02](FEATURES.md) | Comparison | Keep semantic text comparison independent of file splits and markup; offer separate XHTML/CSS source comparison. |
| ☐ | [DIFF-03](FEATURES.md) | Comparison | Source comparison supports side-by-side and inline views with accurate line numbers for each side. |
| ☑ | [DIFF-04](COMPLETED.md) | Comparison | Highlight changed words and paragraphs without tinting whole documents or source headers red/green. |
| ☐ | [DIFF-05](FEATURES.md) | Comparison | Distinguish deletions and insertions through text/shape decorations as well as color, with theme-appropriate contrast. |
| ☑ | [DIFF-06](COMPLETED.md) | Comparison | Connect the selected change, both editors, Correction, and Inspector without stealing typing focus. |
| ☑ | [DIFF-07](COMPLETED.md) | Comparison | Synchronize scrolling through semantic/structural anchors, with an independent off switch and support for different widths/wrapping. |
| ☐ | [DIFF-08](FEATURES.md) | Comparison | Provide a change overview/minimap showing hunks and location with keyboard and mouse navigation. |
| ☑ | [DIFF-09](COMPLETED.md) | Comparison | Previous/Next change and existing shortcuts work across files, both scopes, and active filters. |
| ☐ | [DIFF-10](FEATURES.md) | Comparison | Keep ignore spacing/soft hyphens/include hidden and footnote scope explicit and explained. |
| ☐ | [DIFF-11](FEATURES.md) | Comparison | Distinguish text, punctuation, missing words, paragraph, style, and semantic changes without presenting uncertain automatic classification as fact. |
| ☐ | [DIFF-12](FEATURES.md) | Comparison | Source comparison groups results by file and supports Next file; differing names/spine splits must not break semantic comparison. |
| ☑ | [DIFF-13](COMPLETED.md) | Comparison | After revision edits, recompute necessary diff regions, retain selection through stable anchors, and clearly mark stale results. |
| ☐ | [DIFF-14](FEATURES.md) | Comparison | Keep visual decorations, source formatting, and semantic formatting distinct; never serialize comparison decorations as book markup. |
| ☑ | [PDF-01](COMPLETED.md) | PDF reference | Offer two-way and three-way layouts; three-way simultaneously shows PDF, original book, and revised EPUB. |
| ☑ | [PDF-02](COMPLETED.md) | PDF reference | Give the PDF a full central pane with equal initial importance rather than a thumbnail or hidden tab. |
| ☑ | [PDF-03](COMPLETED.md) | PDF reference | Keep PDF as a read-only rendered source with its own page entry, previous/next, zoom, fit width/page, and scrolling. |
| ☑ | [PDF-04](COMPLETED.md) | PDF reference | Each source has independent zoom and can follow the same semantic location despite different wrapping and geometry. |
| ☑ | [PDF-05](COMPLETED.md) | PDF reference | Reuse pagebreak markers, offset, and segmented calibration anchors, including Roman-numeral and nonnumeric labels. |
| ☑ | [PDF-06](COMPLETED.md) | PDF reference | Set/adjust/remove anchors link a selected EPUB marker/location to a physical PDF page and show the effective mapping and provenance. |
| ☑ | [PDF-07](COMPLETED.md) | PDF reference | Clearly display PDF index, printed page label, and active EPUB document/paragraph without conflating their numbering. |
| ☑ | [PDF-08](COMPLETED.md) | PDF reference | Following PDF to text is optional; unresolved or unreliable locations must remain visibly unresolved instead of implying false precision. |
| ☑ | [PDF-09](COMPLETED.md) | PDF reference | Highlight a PDF word/paragraph region only when coordinates or a user-selected region exist; a page anchor alone supplies no word bounding box. |
| ☑ | [PDF-10](COMPLETED.md) | PDF reference | Verified against PDF requires an explicit user action tied to the change and page/anchor; opening or mapping a PDF is not verification. |
| ☑ | [PDF-11](COMPLETED.md) | PDF reference | PDF has no Code/Split/Design or editable diff; EPUB changes and PDF reference highlighting use distinct representations. |
| ☑ | [PDF-12](COMPLETED.md) | PDF reference | Hiding/changing modes retains PDF anchors and position; replacing PDF validates and resets/confirms stale mappings. |
| ☑ | [PDF-13](COMPLETED.md) | PDF reference | Allow Inspector collapse in three-column mode and provide usable pane widths through splitters and keyboard layout controls. |
| ☑ | [PDF-14](COMPLETED.md) | PDF reference | Cache PDF rendering and perform it off the UI thread so navigating a large scan does not block editing. |
| ☑ | [SYNC-01](COMPLETED.md) | Synchronization | Select any two or all three source panes as a synchronization group: Original/Revision, PDF/Original, PDF/Revision, or all three. Persist the group and leave excluded panes independent. |
| ☑ | [SYNC-02](COMPLETED.md) | Synchronization | Provide Locked continuous synchronization and Manual synchronization through an explicit Sync now command from the active source to the selected group. Preserve focus and all excluded positions, prevent feedback loops, and report unresolved anchors without invented alignment. |
| ☐ | [REVIEW-01](FEATURES.md) | Review queue | Each Changes entry shows a concise excerpt, type, path, paragraph/line, and page when known. |
| ☑ | [REVIEW-02](COMPLETED.md) | Review queue | Search, All/Pending/Reviewed filters, and grouping by file retain the selected change when it remains visible. |
| ☑ | [REVIEW-03](COMPLETED.md) | Review queue | Compute counts and review progress from actual results and clearly distinguish filtered totals from whole-project totals. |
| ☑ | [REVIEW-04](COMPLETED.md) | Review queue | Correction shows a read-only original and editable revision for the same selected change. |
| ☐ | [REVIEW-05](FEATURES.md) | Review queue | Accept retains the revision and records the decision; Reject/Restore original restores the exact baseline hunk. Use consistent command semantics. |
| ☑ | [REVIEW-06](COMPLETED.md) | Review queue | Mark reviewed changes only review state, not content, and allows returning to Pending. |
| ☑ | [REVIEW-07](COMPLETED.md) | Review queue | Apply & next atomically validates/applies the correction before selecting the next relevant pending change; failure retains the current selection. |
| ☐ | [REVIEW-08](FEATURES.md) | Review queue | Accept all in file and batch commands have an explicit scope, preview counts, and transactional Undo; never silently include hidden files. |
| ☐ | [REVIEW-09](FEATURES.md) | Review queue | Merge buttons/gutter arrows clearly show direction and accessible names; never overwrite the original. |
| ☐ | [REVIEW-10](FEATURES.md) | Review queue | Track review decisions by stable identity/content and conservatively invalidate them when corresponding text changes. |
| ☑ | [REVIEW-11](COMPLETED.md) | Review queue | Tie manual PDF verification to change identity and anchor; moved or edited changes must not silently inherit verification. |
| ☐ | [REVIEW-12](FEATURES.md) | Review queue | Correction, source drafts, and Undo follow one policy for unresolved drafts and conflict messages. |
| ☑ | [EPUB-01](COMPLETED.md) | Book structure and resources | Show spine order, all resources, Text/Styles/Images/Fonts groups, headings, IDs, and read-only original status in the tree. |
| ☑ | [EPUB-02](COMPLETED.md) | Book structure and resources | Selecting a heading/ID navigates to the active Code/Design view and its actual location. |
| ☐ | [EPUB-03](FEATURES.md) | Book structure and resources | Add/rename/remove/reorder files through explicit operations that atomically update manifest, spine, and internal references. |
| ☐ | [EPUB-04](FEATURES.md) | Book structure and resources | The Text inspector displays and edits style, font, paragraph settings, language, and semantic tag for the current selection. |
| ☐ | [EPUB-05](FEATURES.md) | Book structure and resources | Structure shows the DOM and breadcrumb, with linked DOM/source/Design selection. |
| ☐ | [EPUB-06](FEATURES.md) | Book structure and resources | CSS inspection distinguishes specified/computed values, inheritance, selector, and source rule location. |
| ☐ | [EPUB-07](FEATURES.md) | Book structure and resources | Safely edit class, ID, and permitted attributes while validating references and uniqueness. |
| ☐ | [EPUB-08](FEATURES.md) | Book structure and resources | The table-of-contents editor shows hierarchy, targets, and spine order and validates every applied change. |
| ☐ | [EPUB-09](FEATURES.md) | Book structure and resources | Metadata editing covers title, author, language, identifier, and existing metadata without deleting unknown fields. |
| ☐ | [EPUB-10](FEATURES.md) | Book structure and resources | Images, fonts, and other binary resources have inspection/preview and safe replacement; not every resource is a source editor. |
| ☐ | [EPUB-11](FEATURES.md) | Book structure and resources | Allow a collapsed PDF source preview in Inspector while retaining the full third-pane workflow. |
| ☑ | [FIND-01](COMPLETED.md) | Find and replace | Clearly identify whether search targets the current document, complete revision/EPUB, or changes. |
| ☑ | [FIND-02](COMPLETED.md) | Find and replace | Separate rendered-text and raw-source searches to avoid surprising matches in tags or hidden content. |
| ☑ | [FIND-03](COMPLETED.md) | Find and replace | Expose match case, whole word, regex, and Unicode behavior explicitly; never silently strip diacritics. |
| ☐ | [FIND-04](FEATURES.md) | Find and replace | Results include file, excerpt, and actual source/semantic location; Next/Previous and result navigation work in all editors. |
| ☐ | [FIND-05](FEATURES.md) | Find and replace | Replace previews the selection and affects only editable revision content; Replace all has preview and transactional Undo. |
| ☐ | [FIND-06](FEATURES.md) | Find and replace | Text replacement across inline tags preserves structure; file boundaries and unsupported regex transformations produce clear errors. |
| ☑ | [FIND-07](COMPLETED.md) | Find and replace | Keep search in a compact bottom tool window instead of adding another permanent top toolbar. |
| ☐ | [VALID-01](FEATURES.md) | Validation | Validate well-formed XHTML, archive paths, internal links, IDs, footnote/backlink integrity, and pagebreak markers before applying edits. |
| ☐ | [VALID-02](FEATURES.md) | Validation | Apply the existing element/attribute/class/CSS/metadata profile to WYSIWYG, source, and batch changes. |
| ☐ | [VALID-03](FEATURES.md) | Validation | Problems distinguishes errors, warnings, and suggestions with description, rule, location, and source navigation. |
| ☑ | [VALID-04](COMPLETED.md) | Validation | No issues and counters identify the last validated version/scope; never retain a green success state for stale or failed validation. |
| ☐ | [VALID-05](FEATURES.md) | Validation | Preview never executes scripts, event handlers, executable URLs, or external resources; preserve local processing. |
| ☐ | [VALID-06](FEATURES.md) | Validation | Invalid drafts never overwrite the valid book; Save/Export explains blocking errors and navigates to them. |
| ☐ | [VALID-07](FEATURES.md) | Validation | Export uses the active profile and semantic errors; profile changes are explicit and persisted. |
| ☑ | [VALID-08](COMPLETED.md) | Validation | Distinguish internal validation from EPUBCheck; provide integration or a documented external step without claiming full equivalence. |
| ☐ | [VALID-09](FEATURES.md) | Validation | JSON report export includes scope, version, and locations and excludes view-only comparison decorations. |
| ☐ | [SAVE-01](FEATURES.md) | Projects and export | Portable projects support original, revision, optional PDF, and a single-book Edit-only session. |
| ☐ | [SAVE-02](FEATURES.md) | Projects and export | Version persisted review decisions, PDF anchors/verification, validation profile, open documents, and editor locations. |
| ☐ | [SAVE-03](FEATURES.md) | Projects and export | Apply/Save/Export treat all open drafts consistently, including CSS and inactive document tabs. |
| ☑ | [SAVE-04](COMPLETED.md) | Projects and export | Save atomically with clear errors and correct dirty state; failed writes must never display Saved. |
| ☑ | [SAVE-05](COMPLETED.md) | Projects and export | Export a new revision copy, never modify original/PDF, and maintain EPUB mimetype, manifest, spine, and encoding requirements. |
| ☑ | [SAVE-06](COMPLETED.md) | Projects and export | Preserve unchanged resource bytes exactly and document permitted serialization differences for edited resources. |
| ☑ | [SAVE-07](COMPLETED.md) | Projects and export | Application theme, zoom, page canvas, rulers, and neutral reading fonts never enter book exports. |
| ☐ | [SAVE-08](FEATURES.md) | Projects and export | Opening another project, replacing inputs, closing tabs/windows, and exiting honor save/discard/cancel for every pending draft. |
| ☐ | [SAVE-09](FEATURES.md) | Projects and export | Provide crash recovery with explicit version selection; recovery is not the same as a user Save. |
| ☐ | [SAVE-10](FEATURES.md) | Projects and export | Open older projects or explain incompatibility without silently losing state. |
| ☑ | [THEME-01](COMPLETED.md) | Themes and icons | Offer Light, Dark, and System; System follows OS changes without restarting and remembers the local preference. |
| ☐ | [THEME-02](FEATURES.md) | Themes and icons | Replace hardcoded UI colors in shell, panels, menus, editor status, popups, and floating windows with shared theme resources. |
| ☐ | [THEME-03](FEATURES.md) | Themes and icons | Theme syntax highlighting, selection, caret, diff text/backgrounds, minimap, validation, and hover/focus/disabled states. |
| ☑ | [THEME-04](COMPLETED.md) | Themes and icons | Control document canvas/paper and text separately: allow dark documents or light paper in a dark app without changing EPUB content. |
| ☐ | [THEME-05](FEATURES.md) | Themes and icons | Keep original PDF faithful to the scan; optional night rendering is display-only and clearly identified without altering PDF data. |
| ☐ | [THEME-06](FEATURES.md) | Themes and icons | Connect the 92 supplied geometries to actual commands; never use the generated PNG reference sheet as a production sprite. |
| ☑ | [THEME-07](COMPLETED.md) | Themes and icons | Use one SVG geometry with currentColor or a vector/alpha mask; Avalonia uses StreamGeometry and a dynamic stroke brush, without duplicate light/dark paths. |
| ☐ | [THEME-08](FEATURES.md) | Themes and icons | External SVG/Image controls need a renderer/mask or native geometry; never assume parent foreground automatically recolors them. |
| ☑ | [THEME-09](COMPLETED.md) | Themes and icons | Define normal/muted/selected/success/danger/warning/disabled brushes for both themes, using themes.json as the initial specification. |
| ☐ | [THEME-10](FEATURES.md) | Themes and icons | Check both contact sheets and actual controls at 16/20/24 pixels, different DPI settings, and OS high contrast. |
| ☐ | [THEME-11](FEATURES.md) | Themes and icons | Provide at least 4.5:1 for ordinary UI text and 3:1 for relevant icons/focus against actual backgrounds; treat disabled states separately. |
| ☐ | [THEME-12](FEATURES.md) | Themes and icons | Every status uses shape/text as well as color; themes must preserve Accept/Reject/Reviewed/Warning meanings. |
| ☐ | [THEME-13](FEATURES.md) | Themes and icons | Keep the brand logo as a separate asset with verified contrast rather than masking action icons with branding. |
| ☐ | [THEME-14](FEATURES.md) | Themes and icons | Add dark equivalents of key application mockups after theme integration; existing dark icon sheets are not proof of a dark runtime UI. |
| ☐ | [QUALITY-01](FEATURES.md) | Accessibility and performance | Ribbon, menus, document tabs, status actions, and panels support keyboard navigation with visible focus and logical ordering. |
| ☐ | [QUALITY-02](FEATURES.md) | Accessibility and performance | Icons have meaningful accessible names; tooltips are not the only explanation. Code/Split/Design announces the active view. |
| ☐ | [QUALITY-03](FEATURES.md) | Accessibility and performance | Selection, problem, and save announcements do not flood screen readers on every scroll or keystroke. |
| ☐ | [QUALITY-04](FEATURES.md) | Accessibility and performance | Support font/DPI scaling without clipping small status actions; discreet artwork still has usable hit targets. |
| ☐ | [QUALITY-05](FEATURES.md) | Accessibility and performance | Centralize UI strings for English/Serbian localization and respect Ctrl/Cmd conventions without changing the book language. |
| ☐ | [QUALITY-06](FEATURES.md) | Accessibility and performance | Long paths/titles truncate with full accessible labels and never stretch the ribbon or overlap document content. |
| ☐ | [QUALITY-07](FEATURES.md) | Accessibility and performance | Loading, pagination, PDF rendering, comparison, and validation support progress/cancellation; stale work never overwrites newer results. |
| ☐ | [QUALITY-08](FEATURES.md) | Accessibility and performance | Test large EPUBs/scans for responsive scrolling, memory use, and saving, with measured budgets before acceptance. |
| ☐ | [QUALITY-09](FEATURES.md) | Accessibility and performance | Provide equivalent core workflows, native file dialogs, and floating-window behavior on Windows, Linux, and macOS. |
| ☐ | [QUALITY-10](FEATURES.md) | Accessibility and performance | Keep basic book operations local; command search, icons, preview, and validation must not require network access. |
| ☑ | [QUALITY-11](COMPLETED.md) | Accessibility and performance | Capture startup, UI dispatcher, and managed background failures in a local crash report beside the application, with complete exception details and a writable fallback. |
<!-- full-checklist:end -->
