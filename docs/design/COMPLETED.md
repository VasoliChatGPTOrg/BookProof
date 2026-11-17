# Completed features

Implemented feature history. Full-suite evidence and the current checkpoint are in [LOOP-STATUS.md](LOOP-STATUS.md).

- [x] MODE-01 Model Edit/Compare, Code/Split/Design, Pages/Continuous, and Current HTML/Entire EPUB as independent state axes.
  - Evidence: Workspace axes and source locations stay independent; core test suite passes.

- [x] THEME-01 Offer Light, Dark, and System; System follows OS changes without restarting and remembers the local preference.
  - Evidence: Appearance persists and native System restores OS tracking: headless GUI test passes; clean solution build.

- [x] MODE-02 Allow editing a single revision book without requiring an original or displaying an empty comparison pane.
  - Evidence: Edit-only workspace opens a single revision without a baseline: GUI check; atomic draft/Undo/Redo and markup preservation core checks (33 core, 13 GUI passing).

- [x] MODE-03 Allow comparing an original and revision; switching from Edit preserves content, drafts, Undo history, and location.
  - Evidence: Edit and Compare switches retain the same pending revision draft: real two-book GUI test passes; original applied source remains unchanged.

- [x] MODE-04 Editor controls affect the active EPUB pane; originals remain read-only and PDF has no Code/Design or HTML scope.
  - Evidence: Contextual editor switch changes one source and original stays read only: GUI check.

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
  - Evidence: Focused Split GUI test updates a valid source draft, observes new rendered text, retains the same code control and caret offset, and keeps applied EPUB unchanged.

- [x] UI-01 Replace the heavy dark header with a restrained title bar showing the book title, save state, and platform-appropriate window controls.
  - Evidence: Normal startup selects StudioWindow (not preview); --demo populates that same UI with both books and PDF.

- [x] MODE-07 Code uses continuous source lines; disable or clearly explain Pages and rulers when they do not apply to the current renderer.
  - Evidence: Code-context GUI check disables Pages and Ruler with an explanation, keeps source layout unchanged on direct invocation, and restores controls for Design without creating a draft.

- [x] PDF-01 Offer two-way and three-way layouts; three-way simultaneously shows PDF, original book, and revised EPUB.
  - Evidence: Real three-way GUI check renders a PDF bitmap and original/revised book panes, verifies all three headers, independent PDF controls, unchanged PDF bytes and contextual editor guards.

- [x] PDF-05 Reuse pagebreak markers, offset, and segmented calibration anchors, including Roman-numeral and nonnumeric labels.
  - Evidence: PDF alignment GUI checks follow original markers through offsets and segmented anchors, preserve offset on reset, and require explicit calibration for Roman page labels.

- [x] PDF-03 Keep PDF as a read-only rendered source with its own page entry, previous/next, zoom, fit width/page, and scrolling.
  - Evidence: Focused native GUI test navigates next/previous pages, fits the complete rendered page within its viewport, and verifies the PDF bytes remain unchanged; dedicated page entry, fit width and independent zoom are wired.

- [x] PDF-08 Following PDF to text is optional; unresolved or unreliable locations must remain visibly unresolved instead of implying false precision.
  - Evidence: Core tests pass (35 total), including invalid and overflowing indices.

- [x] UI-03 Keep the ribbon compact: closely grouped icons and labels, clear Sources/Changes/Review groups, and no full-width spacing between commands.
  - Evidence: Rebuilt the ribbon around a bordered compact command surface, task tabs, close icon/label grouping, and persistent Save/Export commands.

- [x] EDIT-03 Edit named styles through a Word-like dialog with visual/CSS previews. Generate one reusable CSS rule per style for font, size, color, highlight, and paragraph properties; avoid uncontrolled inline-style accumulation.
  - Evidence: Added the Home style gallery and Word-style New/Modify dialog with live visual/CSS previews.
  - Follow-up: Tag-scoped rules preserve common imported paragraph-style specificity. Supported imported declarations prefill the editor; canonical version 1 catalogs migrate safely to version 2 on save. All 41 core and 37 GUI checks pass, including export/reimport, computed font size, and legacy migration.

- [x] EDIT-01 Apply Body, Heading 1–6, Quote, subtitle, and existing book classes semantically.
  - Evidence: All nine built-in styles and imported book classes apply to actual revision paragraphs from Design clicks, Code caret selection, the Home gallery, and Inspector.

- [x] UI-02 Organize File, Home, Insert, Compare, Review, EPUB, and View around the current task instead of displaying every command at once.
  - Evidence: File, Home, Insert, Compare, Review, EPUB and View have distinct task groups.

- [x] THEME-04 Control document canvas/paper and text separately: allow dark documents or light paper in a dark app without changing EPUB content.
  - Evidence: View > Theme now switches document paper and ink independently of Light/Dark/System app appearance.

- [x] UI-06 Place understated Code/Split/Design text actions in the active document status line below the content, without large pill buttons.
  - Evidence: Code/Split/Design remains a compact text action group beneath the active document.

- [x] UI-04 Preserve ribbon collapse and its keyboard shortcut; expanding a ribbon tab must retain the working context.
  - Evidence: Ribbon collapse has a permanent compact toggle, Ctrl/Cmd+F1 tunnel routing from the code editor, active-header expansion and double-click behavior.

- [x] QUALITY-11 Capture startup, UI dispatcher, and managed background failures in a local crash report beside the application, with complete exception details and a writable fallback.
  - Evidence: Wrapped the production entry point and registered Avalonia dispatcher, AppDomain, and unobserved-task handlers.

- [x] MODE-10 Persist modes and focus in the project or local session with versioning and a safe fallback for older projects.
  - Evidence: Project manifest v2 stores workspace schema v1, independent editor/flow/book scopes, source paths/selections, view preferences, ribbon task/collapse and PDF focus. v1 projects remain readable; malformed/future workspace data falls back without losing books/review state.

- [x] UI-07 The local status line identifies the active source and file; changing focus updates context without changing another document unintentionally.
  - Evidence: Original/revision retain independent current resource paths, including after project restore.

- [x] UI-12 Keep the optional ruler hidden by default; expose it through View and remember the preference.
  - Evidence: The ruler is absent by default and enabled through a checked View > Presentation menu item.

- [x] MODE-09 Distinguish Current HTML/Entire EPUB view scope from Main text/Footnotes/Main + footnotes comparison content scope.
  - Evidence: Compare > Options > Text content selects Main text, Footnotes/endnotes, or Main text + footnotes, independently of Current HTML/Entire EPUB document scope.

- [x] CODE-10 Show caret line/column, encoding, source type, and read-only/draft state in the local status line.
  - Evidence: A discreet Code/Split status cell shows source type, BOM/declaration-aware encoding and actual source caret line/column; original read-only and revision draft/error state stays in the adjacent source status.

- [x] SAVE-06 Preserve unchanged resource bytes exactly and document permitted serialization differences for edited resources.
  - Evidence: Unedited standalone HTML/XHTML now exports its original bytes, encoding, BOM and line endings, matching unchanged EPUB-resource preservation.

- [x] SAVE-04 Save atomically with clear errors and correct dirty state; failed writes must never display Saved.
  - Evidence: Project Save now gates input/replacement, chooses the destination before applying drafts, waits before closing, restores fresh editor views, and clears dirty state only for the acknowledged change version with no newer drafts.

- [x] UI-10 Provide command search with names, keyboard access, and navigation to the selected command or panel.
  - Evidence: The header opens a local command palette via button, Ctrl/Cmd+Shift+P, or Ctrl+Q on Windows/Linux.

- [x] SAVE-05 Export a new revision copy, never modify original/PDF, and maintain EPUB mimetype, manifest, spine, and encoding requirements.
  - Evidence: Export selects and validates a separate .epub destination before applying drafts, rejects known original/revision/PDF/project paths and normalized or symlink aliases, validates the revision with the active profile, and stages an atomic output replacement with cleanup.

- [x] UI-09 Give Save and Export EPUB a clear hierarchy; disabled, busy, and error states must reflect the actual project state.
  - Evidence: Persistent Save/Export buttons keep their outline/primary hierarchy and update from live session changes.

- [x] CODE-11 Split displays source and editable Design side by side for the same document with a resizable divider.
  - Evidence: Linked Split presents the same resource in real source and editable Design views with one SourceBuffer and transaction history.

- [x] WORK-10 At narrower widths, collapse secondary panels while keeping the central text readable.
  - Evidence: The actual workspace auto-hides Inspector below 1280 client pixels and the navigator below 1080, preserving a usable central area at the 980-pixel minimum.

- [x] EPUB-01 Show spine order, all resources, Text/Styles/Images/Fonts groups, headings, IDs, and read-only original status in the tree.
  - Evidence: Book now lists every resource under Text/Styles/Images/Fonts/Package and navigation/Other, with spine ordering, auxiliary labels, headings/IDs, manifest-aware types and explicit accessible original read-only roles.

- [x] EPUB-02 Selecting a heading/ID navigates to the active Code/Design view and its actual location.
  - Evidence: Book heading/ID selections navigate to exact source offsets and visible Design anchors in Code/Design/Split, Pages/Continuous and Current HTML/Entire EPUB.

- [x] VALID-04 No issues and counters identify the last validated version/scope; never retain a green success state for stale or failed validation.
  - Evidence: Validation stores the captured committed-revision/project version, profile and original semantic-audit scope.

- [x] FIND-01 Clearly identify whether search targets the current document, complete revision/EPUB, or changes.
  - Evidence: Find now has explicit Current document, Revision EPUB and Changes targets independent of book presentation scope.

- [x] MODE-05 Represent a location with source, resource path, element/text offset, and selection direction rather than only line numbers or pixels.
  - Evidence: Document locations now retain source/resource, optional element ID, block fallback, decoded text offset and exact UTF-16 source offset separately.

- [x] MODE-06 Changing views preserves the active tab, selection, caret, appropriate zoom, and approximate reading location.
  - Evidence: 65 core and 84 native GUI checks pass.

- [x] SYNC-01 Select any two or all three source panes as a synchronization group: Original/Revision, PDF/Original, PDF/Revision, or all three. Persist the group and leave excluded panes independent.
  - Evidence: 66 core and 85 GUI checks pass.

- [x] SYNC-02 Provide Locked continuous synchronization and Manual synchronization through an explicit Sync now command from the active source to the selected group. Preserve focus and all excluded positions, prevent feedback loops, and report unresolved anchors without invented alignment.
  - Evidence: 70 core and 91 native GUI checks pass; final menu placement is also verified through the real Sync command and capture.

- [x] DIFF-06 Connect the selected change, both editors, Correction, and Inspector without stealing typing focus.
  - Evidence: 72 core checks, a full 94-check GUI run, and both additional GUI regressions pass (96 cases total).

- [x] FLOW-06 Switching to Current HTML selects the file at the current location; switching back to Entire EPUB retains that location.
  - Evidence: Implemented by the MODE-06 reading-resource controller and independently retained as this scope requirement.

- [x] DIFF-07 Synchronize scrolling through semantic/structural anchors, with an independent off switch and support for different widths/wrapping.
  - Evidence: Implemented by SYNC-02 and verified by the current core/GUI coverage: matched-token navigation crosses wrapping, markup and chapter splits; Code scrolling retains both editor objects; different-zoom Design anchors align in Pages/Continuous; Manual disables automatic following without changing the group; and target updates suppress feedback.

- [x] DIFF-09 Previous/Next change and existing shortcuts work across files, both scopes, and active filters.
  - Evidence: The complete native GUI suite passes all 97 checks; the solution builds with zero warnings/errors and core coverage remains 72 passing checks.

- [x] CODE-12 Source element selection highlights the corresponding Design element; Design selection navigates to source and CSS/DOM inspection.
  - Evidence: 74 core checks pass; the complete 100-case GUI suite passes, followed by all three focused linked-selection checks for final Design-only inspection, duplicate-ID safety and visible source caret geometry.

- [x] CODE-13 Linked scrolling is optional and uses semantic anchors; manual scrolling must not cause recursive jumping.
  - Evidence: 75 core and all 104 native GUI checks pass; the solution builds with zero warnings/errors.

- [x] PDF-02 Give the PDF a full central pane with equal initial importance rather than a thumbnail or hidden tab.
  - Evidence: Verified existing production implementation through the current full 104-check GUI suite: Three-way workspace renders a full PDF pane with independent controls and responsive minimum-width coverage.

- [x] PDF-11 PDF has no Code/Split/Design or editable diff; EPUB changes and PDF reference highlighting use distinct representations.
  - Evidence: Verified through all 104 GUI checks, including PDF toolbar focus identifies the read-only scan and scopes editor actions, contextual editor switching, unchanged PDF bytes under page/zoom/theme navigation, and three-way source roles.

- [x] PDF-07 Clearly display PDF index, printed page label, and active EPUB document/paragraph without conflating their numbering.
  - Evidence: 76 core and all 107 native GUI checks pass; the solution builds with zero warnings/errors.

- [x] FLOW-07 Distinguish rendered editor page numbers, printed EPUB page labels, and physical PDF page indices in status and navigation.
  - Evidence: Printed-page outline landmarks explicitly name EPUB labels, including roman labels and markers without IDs, while the contextual position status distinguishes paragraph, rendered editor sheet, and physical PDF index.

- [x] PDF-04 Each source has independent zoom and can follow the same semantic location despite different wrapping and geometry.
  - Evidence: Each book and the PDF retains independent zoom while semantic navigation aligns distinct paragraph geometry and calibrated scan pages.

- [x] PDF-06 Set/adjust/remove anchors link a selected EPUB marker/location to a physical PDF page and show the effective mapping and provenance.
  - Evidence: PDF alignment now provides explicit original-marker selection, an existing-anchor list, Set/update, removal including orphan records, and reset retaining the fallback offset.

- [x] PDF-12 Hiding/changing modes retains PDF anchors and position; replacing PDF validates and resets/confirms stale mappings.
  - Evidence: PDF bytes, anchors, offset, physical page, zoom/fit and viewport survive two-way/Edit/Compare hiding and project reopening.

- [x] PDF-14 Cache PDF rendering and perform it off the UI thread so navigating a large scan does not block editing.
  - Evidence: Native PDF rasterization/encoding and display-bitmap decoding run on workers.

- [x] PDF-13 Allow Inspector collapse in three-column mode and provide usable pane widths through splitters and keyboard layout controls.
  - Evidence: Three-source dividers now expose accessible names, keyboard Left/Right resizing, mouse dragging and Home/double-click balance.

- [x] WORK-04 Support multiple editor groups and resizable splitters for two or three simultaneous sources.
  - Evidence: Independent Original and Revision source groups can simultaneously use Code/Design/Split; three-way adds the read-only PDF group.

- [x] FLOW-12 Heading, ID, page, and change navigation works in both layouts and both view scopes.
  - Evidence: Heading, ID, printed-page and selected-change navigation now work in Current HTML and Entire EPUB across Code/Design/Split and both paper flows.

- [x] FLOW-11 Prevent unsupported edits across file boundaries; provide a clear explanation or an explicit structural command.
  - Evidence: Native editors and source drafts remain scoped to one HTML resource; boundary labels and source controls now explain that limitation through visible resource metadata, tooltips and accessible help.

- [x] CODE-14 Invalid temporary source remains a draft: clearly label the last valid Design view as stale and never overwrite the invalid source.
  - Evidence: Split immediately labels invalid Code with affected resource paths and accessible validation details.

- [x] FLOW-08 Define page size, margins, zoom, and wrapping as view preferences with a clear reset action.
  - Evidence: Per-source document view dialog exposes nominal paper dimensions, four validated margins, reflow/fixed width, reading zoom and reset through the existing Presentation menu and command search.

- [x] CODE-16 Optionally support horizontal/vertical split layouts and independently persisted source font size and zoom.
  - Evidence: Code and Split preferences provide per-resource font size and Code scale, independent of document zoom, plus per-source side-by-side or Code-above-Design orientation.

- [x] REVIEW-02 Search, All/Pending/Reviewed filters, and grouping by file retain the selected change when it remains visible.
  - Evidence: The Changes queue now optionally groups visible results by source role/full path with real group headings and visible counts.

- [x] DIFF-13 After revision edits, recompute necessary diff regions, retain selection through stable anchors, and clearly mark stale results.
  - Evidence: ComparisonEngine.Update reuses unchanged hunks or recomputes a middle region bounded by unique 16-token original/revision contexts, conservatively falling back to a full diff for ambiguous repeats, changed baseline or options.

- [x] PDF-09 Highlight a PDF word/paragraph region only when coordinates or a user-selected region exist; a page anchor alone supplies no word bounding box.
  - Evidence: PDF context menu/command search accepts explicit normalized reference-rectangle coordinates only on a successfully rendered physical page.

- [x] PDF-10 Verified against PDF requires an explicit user action tied to the change and page/anchor; opening or mapping a PDF is not verification.
  - Evidence: The previously unwired PDF verification action now explicitly records/clears a user statement for the selected committed change and rendered physical page, independently of Reviewed.

- [x] REVIEW-11 Tie manual PDF verification to change identity and anchor; moved or edited changes must not silently inherit verification.
  - Evidence: Manual verification compares exact change/source ranges, fingerprint, original/revision paths, comparison scope, PDF hash/page, mapping signature and optional reference coordinates.

- [x] CODE-05 Format source is an explicit undoable action and must not change text content or silently discard markup.
  - Evidence: Strict attribute-only formatting preserves text/opaque markup and validates XML event equivalence before changing the active draft.

- [x] CODE-06 Clean HTML previews proposed transformations and their text/structure effects before applying them.
  - Evidence: Clean HTML provides independent explicit options, exact changed ranges and current/proposed source before acceptance, with documented CSS/semantic effects.

- [x] CODE-07 Wrap/unwrap selection and rename-tag commands check well-formedness while retaining selection and semantics.
  - Evidence: Source context menus and command search offer validated Wrap/Unwrap/Rename helpers with explicit supported structures, directional selection retention and native Undo.

- [x] UI-08 The global status line shows validation, local processing, position, and zoom without duplicating editor switches.
  - Evidence: Persistent validation and Local processing cells now coexist with source position, appearance and active-source zoom independently of transient messages.

- [x] THEME-07 Use one SVG geometry with currentColor or a vector/alpha mask; Avalonia uses StreamGeometry and a dynamic stroke brush, without duplicate light/dark paths.
  - Evidence: All 92 canonical paths are parsed once as cached StreamGeometry and reused per ID; runtime Path strokes use dynamic theme resources, including primary-icon foreground.

- [x] THEME-09 Define normal/muted/selected/success/danger/warning/disabled brushes for both themes, using themes.json as the initial specification.
  - Evidence: Both theme dictionaries now supply normal/muted/selected/success/danger/warning/disabled brushes from the initial themes.json specification.

- [x] DESIGN-07 Originals allow reading, selection, and copying without any write path to the original book.
  - Evidence: Original Code/Design/Split provide explicit read-only help and Copy/Select context commands with no Design editing textbox.

- [x] SAVE-07 Application theme, zoom, page canvas, rulers, and neutral reading fonts never enter book exports.
  - Evidence: Native export/reopen regression compares every EPUB resource byte before and after theme/dark-paper/ruler/Code-font-and-scale/stacked-Split/canvas/margins/zoom/scope/flow changes.

- [x] CODE-03 Autocomplete valid elements, attributes, classes, IDs, links, and resource paths from the active EPUB.
  - Evidence: Ctrl/Cmd+Space and source context/search commands show a bounded local XHTML completion list for profile names, contextual tags, classes, IDs/references and escaped relative resource paths.

- [x] VALID-08 Distinguish internal validation from EPUBCheck; provide integration or a documented external step without claiming full equivalence.
  - Evidence: Validation scope explicitly labels BookProof internal checks and EPUBCheck not run.

- [x] UI-05 Do not add a permanent Mode/Editor/Layout/Scope switchboard; expose these choices through context, menus, and shortcuts.
  - Evidence: Verified the existing M08 workspace contract through the complete 140-check native GUI run: editor switches stay below content, Mode/Presentation choices use menus, compact task ribbon behavior and three sources remain usable at minimum width.

- [x] FIND-07 Keep search in a compact bottom tool window instead of adding another permanent top toolbar.
  - Evidence: Verified the existing bottom Find tool after the complete 140-check native GUI run: Ctrl/Cmd+F/Home/Panels opens the compact bottom tab, native source-scope regression checks readable result height and actual navigation, and query/draft/filter/PDF cases preserve document state.

- [x] CODE-04 Diagnostics identify the actual file, line, column, and error range; selecting a problem navigates to its source.
  - Evidence: Structured source syntax diagnostics carry exact file/UTF-16 range/line/column and draft-versus-committed scope.

- [x] FIND-02 Separate rendered-text and raw-source searches to avoid surprising matches in tags or hidden content.
  - Evidence: Find independently selects Raw source or Rendered proofreading text.

- [x] FIND-03 Expose match case, whole word, regex, and Unicode behavior explicitly; never silently strip diacritics.
  - Evidence: Bottom Find Options exposes case, Unicode whole-word and bounded .NET regex modes with explicit status and unchanged-pattern matching.

- [x] FIND-04 Results include file, excerpt, and actual source/semantic location; Next/Previous and result navigation work in all editors.
  - Evidence: Search rows expose excerpts, role/file, exact source line/column and mapped semantic block/text positions.

- [x] FIND-05 Replace previews the selection and affects only editable revision content; Replace all has preview and transactional Undo.
  - Evidence: The Find panel previews single/all replacements in a real owned Before/After dialog, validates every target before changing any buffer and applies literal replacement only to editable revision XHTML drafts.

- [x] FIND-06 Text replacement across inline tags preserves structure; file boundaries and unsupported regex transformations produce clear errors.
  - Evidence: Rendered matches retain immutable per-text-node source ranges; replacement patches only visible character data and escapes inserted text, preserving inline tags/attributes, IDs, hidden nodes, page markers, notes/backlinks and comments byte for byte.

- [x] MODE-08 Split uses one document session, two views, and one dirty/Undo model rather than two divergent document copies.
  - Evidence: Each SourceBuffer owns bounded minimal-patch draft history shared by Code, Design and Split; view recreation does not reset it.

- [x] VALID-09 JSON report export includes scope, version, and locations and excludes view-only comparison decorations.
  - Evidence: Review/command search exports immutable versioned validation JSON with actual app build, captured/current session versions, UTC timestamps, committed revision/original audit scope, captured profile, severity/rule/location/details, incomplete-run failures and explicit stale/unvalidated-draft metadata.

- [x] THEME-05 Keep original PDF faithful to the scan; optional night rendering is display-only and clearly identified without altering PDF data.
  - Evidence: Original scan colors remain the default regardless of app/EPUB themes.

- [x] THEME-13 Keep the brand logo as a separate asset with verified contrast rather than masking action icons with branding.
  - Evidence: Separate canonical SVG brand asset loaded into native geometry; independent dynamic Light/Dark palettes with mark contrast 6.49:1/8.13:1 and badge contrast above 3:1.

- [x] VALID-03 Problems distinguishes errors, warnings, and suggestions with description, rule, location, and source navigation.
  - Evidence: Problems exposes severity filters/counts, rule/description/details and explicit keyboard/button/double-click Code navigation.

- [x] EPUB-11 Allow a collapsed PDF source preview in Inspector while retaining the full third-pane workflow.
  - Evidence: Inspector now provides an initially collapsed read-only PDF thumbnail sharing the owned current raster with the full third pane: same page/night colors/reference rectangle, no extra rendering on expand, cleared bindings before disposal, loading/error/retry state and wrapped controls.

- [x] VALID-06 Invalid drafts never overwrite the valid book; Save/Export explains blocking errors and navigates to them.
  - Evidence: Blocked Ctrl/Cmd+S and Export open Validation and the exact inactive invalid draft range; command search exposes Go to blocking Save or Export error.

- [x] QUALITY-06 Long paths/titles truncate with full accessible labels and never stretch the ribbon or overlap document content.
  - Evidence: Project titles now use bounded star space between brand/save/search; single-line ellipsis, full live tooltips/accessibility and tab captions cover source filenames, resource boundaries, status messages and sidebar-depth-aware Book headers.

- [x] THEME-14 Add dark equivalents of key application mockups after theme integration; existing dark icon sheets are not proof of a dark runtime UI.
  - Evidence: Five 1480x960 native Skia captures now document dark Edit, Code/Design Split, Compare, three full sources, and independent PDF night colors.

- [x] THEME-03 Theme syntax highlighting, selection, caret, diff text/backgrounds, minimap, validation, and hover/focus/disabled states.
  - Evidence: Live XML/CSS palettes reuse bundled grammars without mutating shared definitions; editor/line-number/caret/selection/search and native URL overlays use shared theme resources.

- [x] CODE-08 Provide Go to line, find/replace, matching-tag navigation, and navigation to referenced resources across tabs.
  - Evidence: Code/Split context menus, command search and native shortcuts provide bounded Go to line/column, exact paired XML tag selections, local XML/HTML/CSS reference and fragment navigation, and current raw-source Find/Replace with expanded replacement focus.

- [x] SAVE-10 Open older projects or explain incompatibility without silently losing state.
  - Evidence: Project versions 1 and 2 load with explicit manifest/version/path errors for incompatible core state; duplicate fields/entries and unsafe archive paths cannot select an ambiguous payload.

- [x] SAVE-01 Portable projects support original, revision, optional PDF, and a single-book Edit-only session.
  - Evidence: Verified the existing portable project container through a seven-session matrix: HTML/EPUB baselines, revision, optional real PDF, Original-only and single-book Edit.

- [x] CODE-02 Provide folding, indentation guides, matching tags/brackets, indentation controls, and independently configurable word wrap.
  - Evidence: Resource-local Code/Split preferences now persist word wrap, 2–8-column spaces/tabs, folding, indentation guides and paired outlines with reachable dialog actions.

- [x] THEME-08 External SVG/Image controls need a renderer/mask or native geometry; never assume parent foreground automatically recolors them.
  - Evidence: Accepted the existing production renderer from THEME-07: Glyph creates cached native StreamGeometry paths, while Studio styles explicitly assign dynamic Path.Stroke brushes instead of assuming an external SVG/Image inherits Foreground.

- [x] QUALITY-10 Keep basic book operations local; command search, icons, preview, and validation must not require network access.
  - Evidence: Accepted the existing local runtime boundary with a new end-to-end native recording-probe regression.

- [x] EDIT-14 Document/element language supports sr-Latn, sr-Cyrl, and other BCP 47 tags without silently changing the entire book language.
  - Evidence: Review/command search/Code context menus provide explicit selected-element and current-HTML language scopes.

- [x] THEME-02 Replace hardcoded UI colors in shell, panels, menus, editor status, popups, and floating windows with shared theme resources.
  - Evidence: Remaining literal UI brushes now resolve shared palette resources: primary actions/foreground, style-error messages and preview borders, faithful scan canvas, detached docking headers and the real unsaved-project modal.

- [x] WORK-07 Provide saved Edit, Compare, and PDF three-way layouts plus Reset layout.
  - Evidence: Project-scoped Edit, Compare and PDF 3-way slots save panel dimensions/pins/visibility/tool tabs, ribbon and per-source Code/Design/Split settings; Reset retains saved slots.

- [x] DIFF-01 Two simultaneous panes clearly identify original/revision, file names, and read-only/editable roles.
  - Evidence: Live Original/Revision pane headers now show independent current resource paths and persistent Read-only/Editable text with matching lock/pencil icons.

- [x] DIFF-10 Keep ignore spacing/soft hyphens/include hidden and footnote scope explicit and explained.
  - Evidence: Wired checked semantic comparison switches for whitespace, U+00AD soft hyphens and hidden text, with precise help, accessible settings summary, Custom indicator, command-search entries and unavailable-input guards.

- [x] DIFF-14 Keep visual decorations, source formatting, and semantic formatting distinct; never serialize comparison decorations as book markup.
  - Evidence: Verified the existing view-only Avalonia Run decoration architecture end to end.

- [x] UI-11 Distinguish active, hover, focus, dirty, and read-only states and expose them to keyboard users and screen readers.
  - Evidence: Added distinct keyboard focus outlines for custom tabs/buttons, active Original/Revision/PDF source borders, unapplied-draft dots/italic tabs and accessible active/read-only/draft/invalid-draft descriptions.

- [x] QUALITY-02 Icons have meaningful accessible names; tooltips are not the only explanation. Code/Split/Design announces the active view.
  - Evidence: Code/Design/Split automation names now identify the active view and explain view-only changes independently of tooltips; empty workspaces and active PDF report no active HTML view.

- [x] SAVE-02 Version persisted review decisions, PDF anchors/verification, validation profile, open documents, and editor locations.
  - Evidence: Project/workspace version layers now persist explicit independent open-document paths and order, including inactive auxiliary HTML and read-only CSS tabs.

- [x] WORK-01 Separate document tabs from tool-window tabs; show file name, dirty marker, close action, and an accessible full-path/source tooltip.
  - Evidence: Implemented independent document-strip close buttons, context command, Ctrl/Cmd+W and command-search closure while retaining filename/draft/full-path/source identity.

- [x] WORK-03 Tab reordering, opening, and closing respect save/discard/cancel behavior for pending drafts.
  - Evidence: Added title drag reordering, context/Search move commands and Ctrl/Cmd+Shift+PageUp/PageDown, retaining live editor instances and source-specific persisted order.

- [x] WORK-05 Allow Changes/Book, Inspector/Structure, Correction, Validation, and Find in EPUB to dock, hide, pin, and float.
  - Evidence: Connected existing DockWorkspace to the production region controls and stable live Changes/Book/Inspector/Correction/Validation/Find/PDF-alignment panes.

- [x] WORK-06 Extend docking without disconnecting commands, selections, or document updates when a panel hides or floats.
  - Evidence: Preserved live tool content and stable IDs across hidden/docked/floating states; filtered child-selection bubbling and linked floating activation to current pane identity.

- [x] WORK-09 Closing a floating window redocks its panel; menus and keyboard commands provide alternatives to drag and drop.
  - Evidence: Floating tools now retain their return slot, redock the same control on close and activate an existing window on repeated Float.

- [x] WORK-08 Remember groups, sizes, and visibility; floating windows must remain reachable after monitor configuration changes.
  - Evidence: Added portable versioned dock regions/order/visibility/pins/selection and floating bounds to projects and layout presets; factory Reset keeps saved slots.

- [x] WORK-02 Keep drafts, selections, scroll positions, and context for multiple open HTML/CSS documents when panels move between docking regions.
  - Evidence: Added nested docking mutation transactions covering engine, drag/context and pane-reveal paths.

- [x] SAVE-08 Opening another project, replacing inputs, closing tabs/windows, and exiting honor save/discard/cancel for every pending draft.
  - Evidence: Book candidates and revision EPUB type now validate before guarded Save/Discard/Cancel; picker cancellation, stale session/version and canceled Save cannot discard current work.

- [x] DIFF-05 Distinguish deletions and insertions through text/shape decorations as well as color, with theme-appropriate contrast.
  - Evidence: Retained existing strike-through deletions and underlined insertions with shared Light/Dark semantic palette roles and text change kinds.

- [x] DESIGN-08 Diff and reviewed decorations are view-only and must never become strike/underline tags, classes, or styles in serialized EPUB content.
  - Evidence: Verified by implementation boundary and added native acceptance that diff marks remain Avalonia view state and Reviewed fingerprints remain project metadata.

