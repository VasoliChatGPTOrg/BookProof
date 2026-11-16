# Completed features

Items move out of the [active TODO list](FEATURES.md) only after verification.

- [x] MODE-01 Model Edit/Compare, Code/Split/Design, Pages/Continuous, and Current HTML/Entire EPUB as independent state axes.
  - Evidence: Workspace axes and source locations stay independent; core test suite passes.

- [x] THEME-01 Offer Light, Dark, and System; System follows OS changes without restarting and remembers the local preference.
  - Evidence: Appearance persists and native System restores OS tracking: headless GUI test passes; clean solution build.

- [x] MODE-02 Allow editing a single revision book without requiring an original or displaying an empty comparison pane.
  - Evidence: Edit-only workspace opens a single revision without a baseline: GUI check; atomic draft/Undo/Redo and markup preservation core checks (33 core, 13 GUI passing).

- [x] MODE-03 Allow comparing an original and revision; switching from Edit preserves content, drafts, Undo history, and location.
  - Evidence: Edit and Compare switches retain the same pending revision draft: real two-book GUI test passes; original applied source remains unchanged.

- [x] MODE-04 Editor controls affect the active EPUB pane; originals remain read-only and PDF has no Code/Design or HTML scope.
  - Evidence: Contextual editor switch changes one source and original stays read only: GUI check. PDF is excluded from BookSide/editor state and has no HTML editor controls.

- [x] FLOW-01 Display a single HTML/XHTML file as paginated sheets or as a continuous document.
  - Evidence: Pages and Continuous are view-only layouts of the same document: GUI regression passes; custom paper panel preserves source and handles oversized nonbreaking blocks without clipping.

- [x] FLOW-02 Display the entire EPUB in spine order as a continuous flow across files without manually opening the next HTML document.
  - Evidence: Entire EPUB renders two spine documents and retains separate source buffers: headless GUI test passes in Continuous and Pages; 17 GUI checks passing.

- [x] CODE-01 Replace the plain source TextBox with an XHTML/CSS editor supporting syntax highlighting and line numbers.
  - Evidence: Native code editor highlights XHTML, numbers lines and updates the shared draft: 18 GUI checks pass; AvaloniaEdit 12.0.0 is pinned and licensed.

- [x] DIFF-04 Highlight changed words and paragraphs without tinting whole documents or source headers red/green.
  - Evidence: Visual differences decorate precise text without serializing review markup: GUI assertions for eror/error strikethrough/underline; 19 GUI checks pass, no draft or source changes.

- [x] REVIEW-04 Correction shows a read-only original and editable revision for the same selected change.
  - Evidence: Correction fields always refer to the same selected change: GUI loops through actual diff results and checks original/read-only and revision/editable correspondence; 20 GUI checks pass.

- [x] REVIEW-06 Mark reviewed changes only review state, not content, and allows returning to Pending.
  - Evidence: Reviewed toggles back to pending without editing either book: GUI checks identical original/revision source, shared draft state, and review progress; 21 GUI checks pass.

- [x] REVIEW-07 Apply & next atomically validates/applies the correction before selecting the next relevant pending change; failure retains the current selection.
  - Evidence: Apply and next is atomic and a blocked draft keeps the current change: GUI check; invalid XML correction leaves revision and history unchanged: core check. 34 core and 22 GUI checks pass.

- [x] FLOW-03 Provide pagination across the entire EPUB, including transitions between spine documents.
  - Evidence: Two-chapter GUI test measures a real DocumentFlowPanel in Pages mode, verifies ordered file boundaries and unchanged buffers; 22 GUI checks pass.

- [x] FLOW-04 Show subtle resource-path and file-boundary labels in Entire EPUB; these are UI metadata, not book content.
  - Evidence: Two-chapter GUI test asserts ordered book.xhtml/second.xhtml boundary labels and checks separate source stays unchanged and parseable.

- [x] FLOW-05 Entire EPUB Code view keeps separate source documents with headers and local line numbers; never save several XML roots as one file.
  - Evidence: Two-chapter GUI test checks two distinct native TextDocuments, parses each XHTML root, and verifies no neighboring document or UI boundary label enters source.

- [x] FLOW-09 View pagination never changes source text, spine order, pagebreak markers, or CSS.
  - Evidence: Pages/Continuous and whole-book scope tests assert original document source and unchanged draft state across layout switches.

- [x] REVIEW-03 Compute counts and review progress from actual results and clearly distinguish filtered totals from whole-project totals.
  - Evidence: Reviewed/Pending GUI test asserts actual filtered/total change counts, a single reviewed item, and exact review progress without modifying either book.

- [x] CODE-15 A valid draft refreshes preview without resetting caret/scroll; coalesce changes and retain a logical Undo transaction.
  - Evidence: Focused Split GUI test updates a valid source draft, observes new rendered text, retains the same code control and caret offset, and keeps applied EPUB unchanged. Core suite: 34 passing checks.

- [x] UI-01 Replace the heavy dark header with a restrained title bar showing the book title, save state, and platform-appropriate window controls.
  - Evidence: Normal startup selects StudioWindow (not preview); --demo populates that same UI with both books and PDF. Dirty close Cancel/Discard checks pass. Clean build and 25 GUI checks pass.

- [x] MODE-07 Code uses continuous source lines; disable or clearly explain Pages and rulers when they do not apply to the current renderer.
  - Evidence: Code-context GUI check disables Pages and Ruler with an explanation, keeps source layout unchanged on direct invocation, and restores controls for Design without creating a draft.

- [x] PDF-01 Offer two-way and three-way layouts; three-way simultaneously shows PDF, original book, and revised EPUB.
  - Evidence: Real three-way GUI check renders a PDF bitmap and original/revised book panes, verifies all three headers, independent PDF controls, unchanged PDF bytes and contextual editor guards. Full suite: 27 GUI checks; focused PDF check repeated after visual corrections.

- [x] PDF-05 Reuse pagebreak markers, offset, and segmented calibration anchors, including Roman-numeral and nonnumeric labels.
  - Evidence: PDF alignment GUI checks follow original markers through offsets and segmented anchors, preserve offset on reset, and require explicit calibration for Roman page labels. All 30 GUI checks pass.

- [x] PDF-03 Keep PDF as a read-only rendered source with its own page entry, previous/next, zoom, fit width/page, and scrolling.
  - Evidence: Focused native GUI test navigates next/previous pages, fits the complete rendered page within its viewport, and verifies the PDF bytes remain unchanged; dedicated page entry, fit width and independent zoom are wired.

- [x] PDF-08 Following PDF to text is optional; unresolved or unreliable locations must remain visibly unresolved instead of implying false precision.
  - Evidence: Core tests pass (35 total), including invalid and overflowing indices. The focused native UI test verifies disabling follow and refusing an invalid offset without moving the PDF to a plausible but invented page.

- [x] UI-03 Keep the ribbon compact: closely grouped icons and labels, clear Sources/Changes/Review groups, and no full-width spacing between commands.
  - Evidence: Rebuilt the ribbon around a bordered compact command surface, task tabs, close icon/label grouping, and persistent Save/Export commands. Improved document tabs, source headers, Inspector field layout, and real change cards. All 32 native UI checks pass, including ribbon initial tab, collapse height, persistent commands, all five view fixtures and live three-way PDF rendering. Inspected Skia captures against M08.

- [x] EDIT-03 Edit named styles through a Word-like dialog with visual/CSS previews. Generate one reusable CSS rule per style for font, size, color, highlight, and paragraph properties; avoid uncontrolled inline-style accumulation.
  - Evidence: Added the Home style gallery and Word-style New/Modify dialog with live visual/CSS previews. Named styles generate one deterministic rule each in a shared registered stylesheet, preserve imported resources, reject unsupported values and externally modified generated sheets, and use atomic draft-safe Undo checkpoints. All 38 core and 33 native GUI checks pass; inspected the dialog and Home Skia captures; icon assets remain consistent.
  - Follow-up: Tag-scoped rules preserve common imported paragraph-style specificity. Supported imported declarations prefill the editor; canonical version 1 catalogs migrate safely to version 2 on save. All 41 core and 37 GUI checks pass, including export/reimport, computed font size, and legacy migration.

- [x] EDIT-01 Apply Body, Heading 1–6, Quote, subtitle, and existing book classes semantically.
  - Evidence: All nine built-in styles and imported book classes apply to actual revision paragraphs from Design clicks, Code caret selection, the Home gallery, and Inspector. Semantic tags, IDs, inline emphasis, links, page markers, list items, and table cells are preserved; originals, PDF focus, stale selections, and invalid drafts are protected. Linked CSS is rendered and inspected. All 40 core and 34 native GUI checks pass, including mouse-driven paragraph selection, style export/reimport and Undo/Redo; solution build has zero warnings/errors.

- [x] UI-02 Organize File, Home, Insert, Compare, Review, EPUB, and View around the current task instead of displaying every command at once.
  - Evidence: File, Home, Insert, Compare, Review, EPUB and View have distinct task groups. Edit/Compare selects the corresponding Home/Compare context. Fixed Fluent default tab minimum heights that hid the ribbon underline, kept every task ribbon the same height, aligned source/side panels, centered document paper, and added native captures to the design catalog. All 35 GUI checks pass; packaging (2) and all 96 generated icon assets pass.

- [x] THEME-04 Control document canvas/paper and text separately: allow dark documents or light paper in a dark app without changing EPUB content.
  - Evidence: View > Theme now switches document paper and ink independently of Light/Dark/System app appearance. Light paper preserves book colors; dark reading colors are view-only, with visible diff decoration and caret. The actual appearance status updates with theme changes. Native tests verify both paper modes, CSS RGBA preview ordering, unchanged EPUB resources/history and unchanged original/PDF bytes. Fresh solution build has zero warnings/errors; 40 core and 36 GUI checks pass. Both dark runtime captures are committed.

- [x] UI-06 Place understated Code/Split/Design text actions in the active document status line below the content, without large pill buttons.
  - Evidence: Code/Split/Design remains a compact text action group beneath the active document. A native geometry test proves the actions are below editor content, above bottom tools, and at most 24 pixels high. Edit opens Home/Book, hides Correction and diff decoration, and Compare restores review context without losing drafts or changing view axes. Validation now lists actual issues rather than book inventory. All 37 GUI checks pass; updated light/dark native captures are committed.

- [x] UI-04 Preserve ribbon collapse and its keyboard shortcut; expanding a ribbon tab must retain the working context.
  - Evidence: Ribbon collapse has a permanent compact toggle, Ctrl/Cmd+F1 tunnel routing from the code editor, active-header expansion and double-click behavior. Native keyboard/mouse checks retain the same editor object, selection, caret, draft revision, active source and ribbon task. All four focused ribbon checks pass.

- [x] QUALITY-11 Capture startup, UI dispatcher, and managed background failures in a local crash report beside the application, with complete exception details and a writable fallback.
  - Evidence: Wrapped the production entry point and registered Avalonia dispatcher, AppDomain, and unobserved-task handlers. Reports include UTC/version/platform/runtime and complete exception chains, flush beside the application, deduplicate the same exception, and fall back to local data/temp directories without masking the original error. Five child-process probes verify real failure paths and fallback. Fresh solution build has zero warnings/errors; all 43 GUI checks and both packaging tests pass.

- [x] MODE-10 Persist modes and focus in the project or local session with versioning and a safe fallback for older projects.
  - Evidence: Project manifest v2 stores workspace schema v1, independent editor/flow/book scopes, source paths/selections, view preferences, ribbon task/collapse and PDF focus. v1 projects remain readable; malformed/future workspace data falls back without losing books/review state. Values and resource locations are sanitized on a copied snapshot. Native reopen checks restore Code selection and PDF page/focus without an initial follow jump. Fresh build has zero warnings/errors; all 44 core and 45 GUI checks pass.

- [x] UI-07 The local status line identifies the active source and file; changing focus updates context without changing another document unintentionally.
  - Evidence: Original/revision retain independent current resource paths, including after project restore. Status shows actual source, complete resource, read-only/editable/draft/error state and human-readable book scope with full-path accessibility/tooltip text. Source focus uses handled pointer events, PDF toolbar focus hides EPUB switches, and programmatic background source synchronization cannot steal focus. Unsupported Design/Split on non-HTML resources is blocked. All 45 core and 47 GUI checks pass; build has zero warnings/errors.

- [x] UI-12 Keep the optional ruler hidden by default; expose it through View and remember the preference.
  - Evidence: The ruler is absent by default and enabled through a checked View > Presentation menu item. A themed CSS-pixel ruler aligns to the actual text area in Design/Split; Code and PDF keep their own controls. Native tests verify draft/content preservation, unavailable Code context, and project save/reopen restoring the preference. Both focused ruler checks pass; inspected and committed the runtime capture.

- [x] MODE-09 Distinguish Current HTML/Entire EPUB view scope from Main text/Footnotes/Main + footnotes comparison content scope.
  - Evidence: Compare > Options > Text content selects Main text, Footnotes/endnotes, or Main text + footnotes, independently of Current HTML/Entire EPUB document scope. The checked menu, correction caption and note locations identify comparison content; project persistence retains both axes. Native tests verify real main/note differences, unchanged editor/book scope and drafts, scope-specific fingerprints and project reopen. All 49 GUI checks pass.

- [x] CODE-10 Show caret line/column, encoding, source type, and read-only/draft state in the local status line.
  - Evidence: A discreet Code/Split status cell shows source type, BOM/declaration-aware encoding and actual source caret line/column; original read-only and revision draft/error state stays in the adjacent source status. Pending edits explicitly report UTF-8 on Apply. Caret/selection navigation updates metadata without background source focus changes, and project reopen focuses the actual TextArea. All 46 core and 50 GUI checks pass, including legacy encoding, BOM detection and status changes.

- [x] SAVE-06 Preserve unchanged resource bytes exactly and document permitted serialization differences for edited resources.
  - Evidence: Unedited standalone HTML/XHTML now exports its original bytes, encoding, BOM and line endings, matching unchanged EPUB-resource preservation. Edited resources retain documented UTF-8/DOM serialization rules. Projects no longer duplicate main HTML as an asset, and v1 loading repairs provably re-encoded untouched originals without overwriting edited payloads. All 49 core checks pass, including Windows-1250/UTF-16 byte-for-byte project round trips, edited HTML and legacy recovery; three focused native project checks pass.

- [x] SAVE-04 Save atomically with clear errors and correct dirty state; failed writes must never display Saved.
  - Evidence: Project Save now gates input/replacement, chooses the destination before applying drafts, waits before closing, restores fresh editor views, and clears dirty state only for the acknowledged change version with no newer drafts. Late buffer updates survive captured-draft commits. Atomic staging/replace failures retain the prior file and clean temp files; UI never shows Saved on failure. Tests cover delayed writes, late edits, simulated IO errors, closing during Save and failed serialization. Fresh build has zero warnings/errors; all 52 core and 53 GUI checks pass.

- [x] UI-10 Provide command search with names, keyboard access, and navigation to the selected command or panel.
  - Evidence: The header opens a local command palette via button, Ctrl/Cmd+Shift+P, or Ctrl+Q on Windows/Linux. Search finds implemented actions, panels and named styles; unavailable actions explain their prerequisites and cannot run. Enter executes the selected action; Escape cancels. Inspector navigation can reveal the panel without losing three-way sources, and its explicit pin persists in projects. Fresh build has zero warnings/errors; all 52 core and 55 GUI checks pass, including real keyboard opening, disabled export, content-scope execution and retained pending drafts.

- [x] SAVE-05 Export a new revision copy, never modify original/PDF, and maintain EPUB mimetype, manifest, spine, and encoding requirements.
  - Evidence: Export selects and validates a separate .epub destination before applying drafts, rejects known original/revision/PDF/project paths and normalized or symlink aliases, validates the revision with the active profile, and stages an atomic output replacement with cleanup. Revision input identity now survives source/style/correction/Undo transactions. Export retains project dirty state. ZIP-level checks prove first stored mimetype with no extra fields, unchanged manifest/spine/resources, UTF-8 edits and successful reopen. Failure/cancellation checks preserve inputs and previous output. Fresh build has zero warnings/errors; all 55 core and 57 GUI checks pass.

- [x] UI-09 Give Save and Export EPUB a clear hierarchy; disabled, busy, and error states must reflect the actual project state.
  - Evidence: Persistent Save/Export buttons keep their outline/primary hierarchy and update from live session changes. Missing inputs, malformed drafts, active writes and committed export validation errors have explicit accessible disabled reasons. Saving/Exporting locks editor/navigation input, serializes commands and defers close; newer drafts survive snapshot export. Failures keep themed Retry actions and actual accessible errors across view refreshes; successful retries clear them without falsely acknowledging project Save. Inspected the native error-state capture. Fresh build has zero warnings/errors; all 55 core and 60 GUI checks pass.

- [x] CODE-11 Split displays source and editable Design side by side for the same document with a resizable divider.
  - Evidence: Linked Split presents the same resource in real source and editable Design views with one SourceBuffer and transaction history. The themed divider has keyboard focus/accessibility, native mouse and arrow-key resizing, minimum pane widths, and Home/double-click balance reset. Per-document ratios survive refresh and project reopen with legacy/default sanitization. Native tests double-click and edit Design, edit source, resize without replacing the editor/caret/draft, apply with shared Undo/Redo, reopen the project, and verify both original halves remain read-only. Inspected the runtime capture. All 55 core and 62 GUI checks pass; build has zero warnings/errors.

- [x] WORK-10 At narrower widths, collapse secondary panels while keeping the central text readable.
  - Evidence: The actual workspace auto-hides Inspector below 1280 client pixels and the navigator below 1080, preserving a usable central area at the 980-pixel minimum. Existing Panels menus and command search reveal tools with project-persisted overrides; Automatic panel layout restores adaptive behavior. Resizing changes column visibility/width without recreating editors, retaining source caret, selection, pending drafts and prior sidebar sizes. Three-way mode retains three full panes over 300 pixels wide at minimum width. Inspected the native minimum-width capture. Fresh build has zero warnings/errors; all 55 core and 65 GUI checks pass.

- [x] EPUB-01 Show spine order, all resources, Text/Styles/Images/Fonts groups, headings, IDs, and read-only original status in the tree.
  - Evidence: Book now lists every resource under Text/Styles/Images/Fonts/Package and navigation/Other, with spine ordering, auxiliary labels, headings/IDs, manifest-aware types and explicit accessible original read-only roles. Expansion and selection survive refresh. Text resources open in their real Code context, including manifest-declared CSS without a typical extension; non-content sources remain read-only. Binary metadata uses Inspector without decoding the asset or replacing the active editor/draft. Decode failures retain the previous context. Inspected the native capture. Fresh build has zero warnings/errors; all 57 core and 67 GUI checks pass.

- [x] EPUB-02 Selecting a heading/ID navigates to the active Code/Design view and its actual location.
  - Evidence: Book heading/ID selections navigate to exact source offsets and visible Design anchors in Code/Design/Split, Pages/Continuous and Current HTML/Entire EPUB. Nested IDs resolve to their containing block and container IDs to the first visible block; unsupported/hidden targets explicitly direct users to Code. Source-revision-aware landmarks re-resolve unique IDs after draft edits; ambiguous headings refresh the outline and require reselection, and invalid Code drafts never receive guessed positions. Context menu/F5/command search refresh only the outline. Tests verify duplicate headings, cross-file/auxiliary anchors, viewport visibility and unchanged originals/drafts. Fresh build has zero warnings/errors; all 58 core and 71 GUI checks pass.

- [x] VALID-04 No issues and counters identify the last validated version/scope; never retain a green success state for stale or failed validation.
  - Evidence: Validation stores the captured committed-revision/project version, profile and original semantic-audit scope. Inspector and the bottom panel immediately label pending/invalid drafts as unvalidated and book/profile changes as stale. Problems now includes semantic export blockers and counts actual diagnostics without duplicate summaries. Failed checks clear old results/counters, expose the failure and disable export; malformed profiles name missing configuration. Review/command search re-runs committed validation without applying drafts, and successful retries restore actual counters. Inspected the native pending-draft capture. Fresh build has zero warnings/errors; all 59 core and 74 GUI checks pass.

- [x] FIND-01 Clearly identify whether search targets the current document, complete revision/EPUB, or changes.
  - Evidence: Find now has explicit Current document, Revision EPUB and Changes targets independent of book presentation scope. Literal source search includes current drafts and all textual revision resources, preserves original read-only roles and reports unreadable resources; Changes uses committed excerpts under the visible review filter. Results show source/file/line/column and navigate to the exact Code range without applying drafts. Source work uses immutable snapshots, debounce/cancellation/generation guards and a labelled 1000-result cap. Ctrl/Cmd+F, query Enter and result navigation are wired; the resized bottom tool leaves readable result rows. Inspected the native capture. Fresh build has zero warnings/errors; all 61 core and 78 GUI checks pass.

- [x] MODE-05 Represent a location with source, resource path, element/text offset, and selection direction rather than only line numbers or pixels.
  - Evidence: Document locations now retain source/resource, optional element ID, block fallback, decoded text offset and exact UTF-16 source offset separately. Directional selections store anchor and active locations in Code, editable Design and read-only originals. Code restores the active endpoint and preserves its anchor during shared-buffer updates; entities/inline tags do not conflate source and text offsets. Project restore copies/sanitizes structured endpoints, bounds offsets, drops stale blocks/IDs and recovers legacy ranges safely. Retired Design controls cannot overwrite newer selection state. Fresh build has zero warnings/errors; all 63 core and 80 GUI checks pass, including reverse-selection project reopen and unchanged book data.

- [x] MODE-06 Changing views preserves the active tab, selection, caret, appropriate zoom, and approximate reading location.
  - Evidence: 65 core and 84 native GUI checks pass. Directional source/Design/Split selection, semantic reading anchors across resource scopes and flows, independent book/PDF zoom, PDF viewport and project restoration, and switching from original Compare to revision Edit are covered. See docs/VIEW-CONTINUITY.md and the native three-source-view-continuity capture.

- [x] SYNC-01 Select any two or all three source panes as a synchronization group: Original/Revision, PDF/Original, PDF/Revision, or all three. Persist the group and leave excluded panes independent.
  - Evidence: 66 core and 85 GUI checks pass. Every pair and all-three membership round-trips through portable projects, survives missing/hidden sources, migrates legacy settings, and leaves live editor identity, focus, draft and excluded PDF page unchanged. Configuration is exposed through the local Sync menu and command search; see docs/SYNCHRONIZATION.md.

- [x] SYNC-02 Provide Locked continuous synchronization and Manual synchronization through an explicit Sync now command from the active source to the selected group. Preserve focus and all excluded positions, prevent feedback loops, and report unresolved anchors without invented alignment.
  - Evidence: 70 core and 91 native GUI checks pass; final menu placement is also verified through the real Sync command and capture. Locked follows Code caret/scroll, Design anchors across both flows and different zoom, and PDF page navigation. Manual moves only on Sync now/shortcut. All pairs and all three, cross-resource targets, leader focus/identity, excluded source positions, invalid drafts, mode persistence and conservative inverse PDF mapping are covered. See docs/SYNCHRONIZATION.md.

- [x] DIFF-06 Connect the selected change, both editors, Correction, and Inspector without stealing typing focus.
  - Evidence: 72 core checks, a full 94-check GUI run, and both additional GUI regressions pass (96 cases total). Selected changes locate exact original/revision source ranges, Design margin markers, active tab and paragraph Inspector, Correction and anchored PDF. Coverage includes inline endpoint affinity, independent footnote projections, both flows/scopes, Code focus across files, excluded/manual positions and retained drafts. Auxiliary notes require explicit Current HTML and report that requirement without false navigation. See docs/CHANGE-NAVIGATION.md and the native selected-change capture.

- [x] FLOW-06 Switching to Current HTML selects the file at the current location; switching back to Entire EPUB retains that location.
  - Evidence: Implemented by the MODE-06 reading-resource controller and independently retained as this scope requirement. The full GUI run includes View continuity retains the visible second resource through flow and scope changes: a two-spine heading beyond the viewport survives Entire EPUB → Current HTML → Entire EPUB and Pages/Continuous without drafts or book changes. Per-source reading resources are bounded and persisted by core workspace checks. See docs/VIEW-CONTINUITY.md.

- [x] DIFF-07 Synchronize scrolling through semantic/structural anchors, with an independent off switch and support for different widths/wrapping.
  - Evidence: Implemented by SYNC-02 and verified by the current core/GUI coverage: matched-token navigation crosses wrapping, markup and chapter splits; Code scrolling retains both editor objects; different-zoom Design anchors align in Pages/Continuous; Manual disables automatic following without changing the group; and target updates suppress feedback. See docs/SYNCHRONIZATION.md. Within-pane Split linkage remains CODE-13.

- [x] DIFF-09 Previous/Next change and existing shortcuts work across files, both scopes, and active filters.
  - Evidence: The complete native GUI suite passes all 97 checks; the solution builds with zero warnings/errors and core coverage remains 72 passing checks. A real Alt+Up/Down regression crosses two resources in Current HTML and Entire EPUB, retains Code focus, confirms unchanged source/no drafts, respects Pending/query filters, handles empty results and first/last boundaries. Explicit change navigation wins over reflow callbacks; bulk view capture does not initiate following. See docs/CHANGE-NAVIGATION.md.

- [x] CODE-12 Source element selection highlights the corresponding Design element; Design selection navigates to source and CSS/DOM inspection.
  - Evidence: 74 core checks pass; the complete 100-case GUI suite passes, followed by all three focused linked-selection checks for final Design-only inspection, duplicate-ID safety and visible source caret geometry. Coverage includes reverse ranges through inline HTML, element outlines distinct from review markers, inline DOM/CSS, both source axes in Entire EPUB, refresh after valid drafts, untouched invalid source and read-only originals. Models are cached by revision; focus, book bytes and restored reading positions remain intact. See docs/LINKED-SELECTION.md and the native linked-element-selection capture.

- [x] CODE-13 Linked scrolling is optional and uses semantic anchors; manual scrolling must not cause recursive jumping.
  - Evidence: 75 core and all 104 native GUI checks pass; the solution builds with zero warnings/errors. Both scroll directions, Pages/Continuous, multi-resource Split focus/presentation, separate source preferences, independent project/view restoration with drafts, invalid-Code pause, nonzero native offsets and feedback suppression are covered. AvaloniaEdit 12 offset stubs are bypassed through the actual viewport, including existing cross-source linkage. See docs/LINKED-SCROLLING.md.

- [x] PDF-02 Give the PDF a full central pane with equal initial importance rather than a thumbnail or hidden tab.
  - Evidence: Verified existing production implementation through the current full 104-check GUI suite: Three-way workspace renders a full PDF pane with independent controls and responsive minimum-width coverage. The central grid has three equal initial source columns, an actual PDF Image, distinct headers/filename and independent controls; PDF is never a thumbnail/tab. See docs/PDF-WORKSPACE.md and docs/design/implementation/three-way.png.

- [x] PDF-11 PDF has no Code/Split/Design or editable diff; EPUB changes and PDF reference highlighting use distinct representations.
  - Evidence: Verified through all 104 GUI checks, including PDF toolbar focus identifies the read-only scan and scopes editor actions, contextual editor switching, unchanged PDF bytes under page/zoom/theme navigation, and three-way source roles. PDF hides/rejects Code/Split/Design, has no source buffer or merge path, and uses a rendered Image rather than editable diff text. See docs/PDF-WORKSPACE.md.

- [x] PDF-07 Clearly display PDF index, printed page label, and active EPUB document/paragraph without conflating their numbering.
  - Evidence: 76 core and all 107 native GUI checks pass; the solution builds with zero warnings/errors. The existing global status distinguishes literal source EPUB labels, editor sheets, physical PDF index/total and source paragraph/path. Roman calibration, ambiguous/unmapped inverse links, Manual mismatches, source scrolling versus caret and immediate invalid-Code clearing are covered. Lookups are cancellable and never reposition or edit sources. See docs/SOURCE-POSITION.md and the native source-position-numbering capture.

- [x] FLOW-07 Distinguish rendered editor page numbers, printed EPUB page labels, and physical PDF page indices in status and navigation.
  - Evidence: Printed-page outline landmarks explicitly name EPUB labels, including roman labels and markers without IDs, while the contextual position status distinguishes paragraph, rendered editor sheet, and physical PDF index. Exact marker offsets preserve navigation in Pages and Continuous without modifying sources. Verified by 77 core and 108 native GUI checks; see docs/SOURCE-POSITION.md.

- [x] PDF-04 Each source has independent zoom and can follow the same semantic location despite different wrapping and geometry.
  - Evidence: Each book and the PDF retains independent zoom while semantic navigation aligns distinct paragraph geometry and calibrated scan pages. Explicit outline navigation now suppresses its own layout/scroll notifications so both Locked follow and Manual Sync now retain the chosen marker. Native regression covers Original 125%, Revision 175%, PDF 200%, both flows/modes, relocated footnote ordering and unchanged source bytes. Build has zero warnings/errors; 77 core and 109 GUI checks pass. See docs/SYNCHRONIZATION.md.

- [x] PDF-06 Set/adjust/remove anchors link a selected EPUB marker/location to a physical PDF page and show the effective mapping and provenance.
  - Evidence: PDF alignment now provides explicit original-marker selection, an existing-anchor list, Set/update, removal including orphan records, and reset retaining the fallback offset. Effective mapping identifies direct calibration, numeric offset/continuation, or ordinal continuation with the actual source anchor. Invalid, ambiguous, missing and out-of-range mappings remain explicit; note-inherited projection markers retain their identity. Native tests verify nonmoving selection even in Locked mode, current-original caret, piecewise updates, persistence, draft/byte preservation and repair. Zero-warning build; 78 core and 111 GUI checks pass. See docs/PDF-ALIGNMENT.md and docs/design/implementation/pdf-anchor-manager.png.

- [x] PDF-12 Hiding/changing modes retains PDF anchors and position; replacing PDF validates and resets/confirms stale mappings.
  - Evidence: PDF bytes, anchors, offset, physical page, zoom/fit and viewport survive two-way/Edit/Compare hiding and project reopening. Invalid replacement bytes are rejected before changing the old scan. Successful replacement explicitly reports calibration reset and now suppresses stale visual viewport capture during the initial render/rebuild, preserving reset or project-restored positions. Native tests reproduce replacement on the same page after panning, verify rejection/retention, and strengthen project-reopen viewport coverage while retaining book drafts/selections/bytes. Zero-warning build; 112 GUI checks pass; the unchanged core retains its 78 passing checks. See docs/PDF-WORKSPACE.md.

- [x] PDF-14 Cache PDF rendering and perform it off the UI thread so navigating a large scan does not block editing.
  - Evidence: Native PDF rasterization/encoding and display-bitmap decoding run on workers. A two-worker, source-epoch LRU coalesces duplicate pending page requests and limits encoded cache storage to four pages/48 MiB. Pending/error UI hides stale scan images and offers page retry; generation guards reject late page/source/closed-window results. Deterministic blocked-worker GUI checks verify responsiveness with real Code editing, LRU byte/count limits, oversize bypass, failures/retry, replacement and disposal; the native PDFium/Skia regression also passes. Zero-warning build; 115 GUI checks pass; unchanged core retains 78 passing checks. See docs/PDF-WORKSPACE.md.

- [x] PDF-13 Allow Inspector collapse in three-column mode and provide usable pane widths through splitters and keyboard layout controls.
  - Evidence: Three-source dividers now expose accessible names, keyboard Left/Right resizing, mouse dragging and Home/double-click balance. Independent two-/three-source weights persist across reflow, modes and projects, with conservative defaults for malformed saved layouts and minimum column widths. Inspector has explicit close/menu controls and a persisted hidden preference; revealing tools clears it. Command search and Panels expose keyboard layout controls with accurate availability. Native tests verify 980-pixel three-source usability, retained editor/buffer/draft/selection, separate layout persistence and unchanged scan/original data. Zero-warning build; 79 core and 117 GUI checks pass. See docs/PDF-WORKSPACE.md and the resizable source-column capture.

- [x] WORK-04 Support multiple editor groups and resizable splitters for two or three simultaneous sources.
  - Evidence: Independent Original and Revision source groups can simultaneously use Code/Design/Split; three-way adds the read-only PDF group. Both outer source dividers and nested Code/Design dividers support keyboard/mouse resizing without crossing their stored proportions or input owner. Added native composite acceptance for Original Code + Revision Split + PDF, actual editor/buffer identity, pending selection/draft, context ownership, two-/three-way transitions and unchanged original/scan bytes. Existing source weight persistence tests cover separate layouts. Zero-warning build; 118 GUI checks pass; unchanged core retains 79 passing checks. See docs/PDF-WORKSPACE.md.

- [x] FLOW-12 Heading, ID, page, and change navigation works in both layouts and both view scopes.
  - Evidence: Heading, ID, printed-page and selected-change navigation now work in Current HTML and Entire EPUB across Code/Design/Split and both paper flows. Visited auxiliary HTML appears as explicitly labeled supplements without changing the spine or forcing scope changes. Direct source block/page lookup also resolves auxiliary content and multiple no-ID labels outside lexical comparison; unavailable cross-source mappings stay unresolved. Whole-book Code reveals the actual caret; explicit navigation retains leadership until real input, and scope changes distinguish caret from user reading. Native matrices cover spine/auxiliary targets, external notes, draft safety, project reopening and real wheel takeover. Zero-warning build; 80 core and 120 GUI checks pass. See docs/CHANGE-NAVIGATION.md and docs/SOURCE-POSITION.md.

- [x] FLOW-11 Prevent unsupported edits across file boundaries; provide a clear explanation or an explicit structural command.
  - Evidence: Native editors and source drafts remain scoped to one HTML resource; boundary labels and source controls now explain that limitation through visible resource metadata, tooltips and accessible help. A GUI regression exercises native Select All, invalid replacement and Code/Split switching with two spine files, confirming the other file and committed book remain unchanged. Solution build passes without warnings; focused boundary GUI check passes. Full CI results are tracked separately.

- [x] CODE-14 Invalid temporary source remains a draft: clearly label the last valid Design view as stale and never overwrite the invalid source.
  - Evidence: Split immediately labels invalid Code with affected resource paths and accessible validation details. A valid newer draft shows Updating Design preview until its revision is rendered. Old Design textboxes are made read-only immediately and retain revision guards so they cannot overwrite malformed or newer Code; the last-valid preview remains visible and view switches never apply a draft. A native regression verifies the pre-debounce interval, attempted stale-editor writes, invalid-draft retention and recovery to the matching valid preview using condition-based UI waits. Zero-warning solution build and focused GUI check pass; full CI is tracked separately.

- [x] FLOW-08 Define page size, margins, zoom, and wrapping as view preferences with a clear reset action.
  - Evidence: Per-source document view dialog exposes nominal paper dimensions, four validated margins, reflow/fixed width, reading zoom and reset through the existing Presentation menu and command search. Geometry and zoom persist in the project, retain reading state/drafts and never modify EPUB CSS or original/PDF bytes. Native checks verify real dialog validation/reset, fixed-width geometry, per-source isolation, project reopen and reset; core checks cover normalization/persistence. Release solution build has zero warnings/errors; 81 core and both focused GUI checks pass. See docs/DOCUMENT-VIEW-PREFERENCES.md.

- [x] CODE-16 Optionally support horizontal/vertical split layouts and independently persisted source font size and zoom.
  - Evidence: Code and Split preferences provide per-resource font size and Code scale, independent of document zoom, plus per-source side-by-side or Code-above-Design orientation. Both divider axes have native drag/keyboard behavior, balance and persisted ratios; settings restore with bounded defaults. Native regression verifies vertical keyboard resizing, selection/draft retention, actual font scaling, project reopen and return to side-by-side. Core regression verifies separate zoom/orientation persistence and numeric fallback. Release build has zero warnings/errors; 82 core and focused stacked GUI checks pass. See docs/LINKED-SCROLLING.md.

- [x] REVIEW-02 Search, All/Pending/Reviewed filters, and grouping by file retain the selected change when it remains visible.
  - Evidence: The Changes queue now optionally groups visible results by source role/full path with real group headings and visible counts. Search also matches both source paths. Filtering, search and group toggles preserve the selected fingerprint while visible, retain live editor/draft ownership, and persist grouping in the project. Removed rows identify the correct original file. Native regression covers two files, search, all three review filters, selection/editor identity, headings and project reopen with unchanged original bytes; core persistence assertion passes. Zero-warning Release build, 82 core checks and focused grouping GUI check pass. See docs/CHANGE-NAVIGATION.md.

- [x] DIFF-13 After revision edits, recompute necessary diff regions, retain selection through stable anchors, and clearly mark stale results.
  - Evidence: ComparisonEngine.Update reuses unchanged hunks or recomputes a middle region bounded by unique 16-token original/revision contexts, conservatively falling back to a full diff for ambiguous repeats, changed baseline or options. Fresh projections retain accurate source endpoints. The UI retains exact fingerprints or a unique original span after Apply, clears resolved/ambiguous selections, labels pending/stale committed results, and keeps explicit correction-next behavior. Core tests compare incremental/full results across edits, Unicode, repeats and options and verify bounded recomputation/cancellation; native test covers Apply, selection/review identity and original preservation. Release build passes without warnings; 84 core and focused GUI checks pass. See docs/COMPARISON-UPDATES.md.

- [x] PDF-09 Highlight a PDF word/paragraph region only when coordinates or a user-selected region exist; a page anchor alone supplies no word bounding box.
  - Evidence: PDF context menu/command search accepts explicit normalized reference-rectangle coordinates only on a successfully rendered physical page. The view-only overlay is source-hash/page bound, follows zoom/pan, persists in projects, ignores invalid/foreign coordinates and resets on scan replacement. Anchors/navigation never create word boxes or review flags. Core tests validate geometry/source identity and persistence; native tests cover dialog bounds, real rendering (captured), page/zoom changes, save/reopen, foreign source metadata, clear/replacement and unchanged PDF/review data. Release build has zero warnings/errors; 85 core and both focused GUI checks pass. See docs/PDF-WORKSPACE.md and the native reference-rectangle capture.

- [x] PDF-10 Verified against PDF requires an explicit user action tied to the change and page/anchor; opening or mapping a PDF is not verification.
  - Evidence: The previously unwired PDF verification action now explicitly records/clears a user statement for the selected committed change and rendered physical page, independently of Reviewed. It rejects pending drafts and mismatched calibrated pages, stores exact ranges/paths/fingerprint, scan hash, mapping context, optional rectangle and UTC time, and exposes the current statement in Inspector. Opening/mapping/regions do not verify; replacement resets records. Core tests cover identity/persistence; native test covers explicit record/clear, wrong-page refusal, unchanged review/PDF data, page navigation and project reopening. Release build has zero warnings/errors; 86 core and focused GUI check pass. See docs/PDF-WORKSPACE.md.

- [x] REVIEW-11 Tie manual PDF verification to change identity and anchor; moved or edited changes must not silently inherit verification.
  - Evidence: Manual verification compares exact change/source ranges, fingerprint, original/revision paths, comparison scope, PDF hash/page, mapping signature and optional reference coordinates. Inspector labels a prior mismatching original-anchor statement as stale. Explicit re-verification supersedes that anchor only within the same comparison scope. A native regression retains a stable original fingerprint while shifting the revision range, then tests recalibration, region changes, hunk edits and project reopening without inheriting verification or mutating original/review data. Core matching test also rejects scope changes. Release build has zero warnings/errors; 86 core and focused stale-identity GUI checks pass. See docs/PDF-WORKSPACE.md.

- [x] CODE-05 Format source is an explicit undoable action and must not change text content or silently discard markup.
  - Evidence: Strict attribute-only formatting preserves text/opaque markup and validates XML event equivalence before changing the active draft. Selection offsets are mapped and the edit has one native Code Undo; unrelated drafts/books remain untouched. Zero-warning Release build, all 87 core checks and the focused native formatting/Undo regression pass. See docs/SOURCE-TRANSFORMATIONS.md.

- [x] CODE-06 Clean HTML previews proposed transformations and their text/structure effects before applying them.
  - Evidence: Clean HTML provides independent explicit options, exact changed ranges and current/proposed source before acceptance, with documented CSS/semantic effects. Lexical edits preserve unknown markup/text; stale previews, malformed drafts and original writes are rejected. Zero-warning Release build, all 88 core checks and native preview/cancel/concurrency/Undo regression pass. See docs/SOURCE-TRANSFORMATIONS.md.

- [x] CODE-07 Wrap/unwrap selection and rename-tag commands check well-formedness while retaining selection and semantics.
  - Evidence: Source context menus and command search offer validated Wrap/Unwrap/Rename helpers with explicit supported structures, directional selection retention and native Undo. Attribute-bearing unwrap, invalid ranges/Unicode/XML, unsafe contexts and foreign/structural renames are rejected without mutation. Zero-warning Release build, all 89 core checks and focused native structural-command regression pass. See docs/SOURCE-TRANSFORMATIONS.md.

- [x] UI-08 The global status line shows validation, local processing, position, and zoom without duplicating editor switches.
  - Evidence: Persistent validation and Local processing cells now coexist with source position, appearance and active-source zoom independently of transient messages. Keyboard-focusable validation action preserves drafts and explains current/stale/failed/committed scope through text and accessible help. Zero-warning Release build and native message/draft/action/theme/minimum-size regression pass; core remains 89 passing checks. See docs/GLOBAL-STATUS.md.

- [x] THEME-07 Use one SVG geometry with currentColor or a vector/alpha mask; Avalonia uses StreamGeometry and a dynamic stroke brush, without duplicate light/dark paths.
  - Evidence: All 92 canonical paths are parsed once as cached StreamGeometry and reused per ID; runtime Path strokes use dynamic theme resources, including primary-icon foreground. A native regression exercises every icon at 16/20/24 px and live Light/Dark recoloring with unchanged geometry identity. Zero-warning Release build, focused native check and 96-asset generator validation pass. See Assets/Icons/README.md.

- [x] THEME-09 Define normal/muted/selected/success/danger/warning/disabled brushes for both themes, using themes.json as the initial specification.
  - Evidence: Both theme dictionaries now supply normal/muted/selected/success/danger/warning/disabled brushes from the initial themes.json specification. Explicit glyph roles, validation warning/error glyphs and disabled semantic command styling use these dynamic brushes. Zero-warning Release build and native all-role/Light/Dark/disabled-to-enabled regression pass. See Assets/Icons/README.md.

- [x] DESIGN-07 Originals allow reading, selection, and copying without any write path to the original book.
  - Evidence: Original Code/Design/Split provide explicit read-only help and Copy/Select context commands with no Design editing textbox. Native regression covers all 12 view/scope/flow combinations, real clipboard selection copies, typing/Backspace/paste and direct-session write rejection, unchanged original bytes and preserved revision drafts. Zero-warning Release build and focused original-reading regression pass; existing core remains 89 passing checks. See docs/ORIGINAL-READING.md.

- [x] SAVE-07 Application theme, zoom, page canvas, rulers, and neutral reading fonts never enter book exports.
  - Evidence: Native export/reopen regression compares every EPUB resource byte before and after theme/dark-paper/ruler/Code-font-and-scale/stacked-Split/canvas/margins/zoom/scope/flow changes. Project save/reopen separately retains preferences with unchanged author CSS/resources and no drafts. Zero-warning Release build and focused export-isolation regression pass; core remains 89 passing checks. See docs/READING-PREFERENCES.md.

- [x] CODE-03 Autocomplete valid elements, attributes, classes, IDs, links, and resource paths from the active EPUB.
  - Evidence: Ctrl/Cmd+Space and source context/search commands show a bounded local XHTML completion list for profile names, contextual tags, classes, IDs/references and escaped relative resource paths. Immutable source/catalog work runs on a worker; insertion preserves unrelated drafts and rejects stale source/book/profile/context. Zero-warning Release build, all 90 core checks and native popup/prefix/Escape/Undo/safety regression pass. Packaging and icon checks also pass. See docs/SOURCE-COMPLETION.md.

- [x] VALID-08 Distinguish internal validation from EPUBCheck; provide integration or a documented external step without claiming full equivalence.
  - Evidence: Validation scope explicitly labels BookProof internal checks and EPUBCheck not run. Linked documentation gives final-export Linux/macOS and Windows commands, distribution/Java requirements, exit/output handling and exact-file result boundaries without claiming external execution. Zero-warning Release build and native scope/draft regression pass. The latest full GUI run passes 140 checks; core passes 90. See docs/EPUBCHECK.md.

- [x] UI-05 Do not add a permanent Mode/Editor/Layout/Scope switchboard; expose these choices through context, menus, and shortcuts.
  - Evidence: Verified the existing M08 workspace contract through the complete 140-check native GUI run: editor switches stay below content, Mode/Presentation choices use menus, compact task ribbon behavior and three sources remain usable at minimum width. No permanent Mode/Editor/Layout/Scope row exists; source headers lead directly into content. This records an already-implemented requirement after acceptance review. See docs/WORKSPACE-HIERARCHY.md.

- [x] FIND-07 Keep search in a compact bottom tool window instead of adding another permanent top toolbar.
  - Evidence: Verified the existing bottom Find tool after the complete 140-check native GUI run: Ctrl/Cmd+F/Home/Panels opens the compact bottom tab, native source-scope regression checks readable result height and actual navigation, and query/draft/filter/PDF cases preserve document state. No permanent top Find toolbar is added. Remaining rendered/replace behavior stays in its own TODOs. See docs/WORKSPACE-HIERARCHY.md.

- [x] CODE-04 Diagnostics identify the actual file, line, column, and error range; selecting a problem navigates to its source.
  - Evidence: Structured source syntax diagnostics carry exact file/UTF-16 range/line/column and draft-versus-committed scope. Validation selection opens the real Code range across resources while preserving scope/drafts and rejecting stale buffer/source identities. Imported invalid baselines remain diagnosed after Discard. Zero-warning Release build, all 91 core checks and focused native range/navigation/Discard regression pass. General profile Problem navigation remains VALID-03. See docs/SOURCE-DIAGNOSTICS.md.

- [x] FIND-02 Separate rendered-text and raw-source searches to avoid surprising matches in tags or hidden content.
  - Evidence: Find independently selects Raw source or Rendered proofreading text. Inline/entity matches map to actual source ranges while tags/attributes/hidden content are excluded in rendered mode; invalid resources, unmapped text and cross-file spans are explicit. Bounded worker snapshots preserve drafts/originals and reject stale results. Corrected shared CR-only source-end mapping. Zero-warning Release build, all 92 core checks and focused native representation/navigation regression pass. See docs/FIND-REPRESENTATIONS.md.

- [x] FIND-03 Expose match case, whole word, regex, and Unicode behavior explicitly; never silently strip diacritics.
  - Evidence: Bottom Find Options exposes case, Unicode whole-word and bounded .NET regex modes with explicit status and unchanged-pattern matching. Invalid/timeout patterns report failure, zero-length matches navigate carets, and Changes retains its separate filter. Zero-warning Release build, all 93 core checks and native live-option/count/error/minimum-size regression pass. See docs/FIND-OPTIONS.md.

- [x] FIND-04 Results include file, excerpt, and actual source/semantic location; Next/Previous and result navigation work in all editors.
  - Evidence: Search rows expose excerpts, role/file, exact source line/column and mapped semantic block/text positions. Rendered Next/Previous retains Code/Design/Split, active Split subview, flow and document scope; raw hits reveal exact Code ranges without collapsing whole-book scope. Snapshot/book guards reject stale navigation, and zero-length inline matches remain carets. Release build has zero warnings/errors; all 93 core and 144 native GUI checks pass, including the 24-combination navigation matrix. See docs/FIND-REPRESENTATIONS.md.

- [x] FIND-05 Replace previews the selection and affects only editable revision content; Replace all has preview and transactional Undo.
  - Evidence: The Find panel previews single/all replacements in a real owned Before/After dialog, validates every target before changing any buffer and applies literal replacement only to editable revision XHTML drafts. Complete-result and stale-source/book guards prevent partial or obsolete batches. Explicit Undo replacement restores the complete multi-file draft batch while retaining unrelated invalid drafts and refusing to overwrite later typing. Committed book bytes remain unchanged until Apply drafts. Zero-warning Release build, all 94 core checks and the focused native cancel/apply/undo/original-protection regression pass. See docs/FIND-REPLACEMENT.md.

- [x] FIND-06 Text replacement across inline tags preserves structure; file boundaries and unsupported regex transformations produce clear errors.
  - Evidence: Rendered matches retain immutable per-text-node source ranges; replacement patches only visible character data and escapes inserted text, preserving inline tags/attributes, IDs, hidden nodes, page markers, notes/backlinks and comments byte for byte. Exact carets support zero-length insertion; file/generated/partial-scalar boundaries and unsupported regex substitutions produce explicit errors without mutation. Supplementary-scalar tokenization fixes an existing emoji normalization crash. Release build has zero warnings/errors; all 97 core checks and native Code/Design/Split preview/apply/batch-Undo regression pass. See docs/FIND-REPLACEMENT.md.

- [x] MODE-08 Split uses one document session, two views, and one dirty/Undo model rather than two divergent document copies.
  - Evidence: Each SourceBuffer owns bounded minimal-patch draft history shared by Code, Design and Split; view recreation does not reset it. Keyboard, ribbon, command search and context menus route to that history while competing native document stacks are disabled. Invalid history states restore their matching last-valid preview, redo branches are resource-local, Apply/Discard form explicit boundaries and concurrent remaining drafts rebase safely. Original keyboard Undo is read-only and unrelated drafts remain intact. Release build has zero warnings/errors; all 100 core and 147 GUI checks pass. See docs/DRAFT-HISTORY.md.

- [x] VALID-09 JSON report export includes scope, version, and locations and excludes view-only comparison decorations.
  - Evidence: Review/command search exports immutable versioned validation JSON with actual app build, captured/current session versions, UTC timestamps, committed revision/original audit scope, captured profile, severity/rule/location/details, incomplete-run failures and explicit stale/unvalidated-draft metadata. Only semantic DTOs are serialized; draft text, controls and view-only decorations are excluded. Atomic writes preserve prior reports on cancellation/failure and protect input/project/PDF paths including aliases. Native command covers cancellation, failed validation, draft preservation, busy exclusion, failure/retry and unchanged Save state. Zero-warning Release build, all 102 core checks and both focused report GUI checks pass. See docs/VALIDATION-REPORT.md.

- [x] THEME-05 Keep original PDF faithful to the scan; optional night rendering is display-only and clearly identified without altering PDF data.
  - Evidence: Original scan colors remain the default regardless of app/EPUB themes. A separate checked PDF context/palette command provides labelled display-only night colors, transforming an image copy without modifying source PDF, original PNG cache, EPUB CSS, calibration or proof data. PDF view persistence retains the preference; legacy/new scans default off. Serialized conversion, stale-request guards and bitmap disposal preserve cache bounds and navigation. Dynamic PDF menu commands are wired and retired correctly. Zero-warning Release build, all 103 core checks and 29 PDF GUI checks pass, including pixel/copy/cache/focus/persistence/menu/late-worker regressions. See docs/PDF-APPEARANCE.md.

- [x] THEME-13 Keep the brand logo as a separate asset with verified contrast rather than masking action icons with branding.
  - Evidence: Separate canonical SVG brand asset loaded into native geometry; independent dynamic Light/Dark palettes with mark contrast 6.49:1/8.13:1 and badge contrast above 3:1. Release build passes with zero warnings/errors; native theme-switch, accessibility, geometry and 16/20/24/26-pixel checks pass; 92-action-icon generator check passes. See docs/BRANDING.md.

- [x] VALID-03 Problems distinguishes errors, warnings, and suggestions with description, rule, location, and source navigation.
  - Evidence: Problems exposes severity filters/counts, rule/description/details and explicit keyboard/button/double-click Code navigation. Exact serialized Unicode ranges distinguish duplicate IDs; semantic removals navigate read-only originals; CSS/package resources use honest resource fallback. Stale snapshots/profiles/source and target drafts block guessed navigation, while unrelated drafts and bytes remain intact. Release build: zero warnings/errors; all 105 core checks, 9 Validation GUI checks and the source-diagnostic navigation GUI check pass. See docs/VALIDATION-PROBLEMS.md.

- [x] EPUB-11 Allow a collapsed PDF source preview in Inspector while retaining the full third-pane workflow.
  - Evidence: Inspector now provides an initially collapsed read-only PDF thumbnail sharing the owned current raster with the full third pane: same page/night colors/reference rectangle, no extra rendering on expand, cleared bindings before disposal, loading/error/retry state and wrapped controls. Edit/two-source page navigation retains EPUB editing context; full three-source synchronization remains intact. Release build: zero warnings/errors; all 31 PDF GUI checks pass, including 2 new Inspector scenarios and existing late-worker/region/night/sync coverage. See docs/PDF-INSPECTOR.md.

