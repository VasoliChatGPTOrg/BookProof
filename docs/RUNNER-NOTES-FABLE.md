# Runner notes: fable

The single place where the `runner: fable` runner records evidence, findings and open points, instead of issue comments.
Issues taken by this runner carry the `runner: fable` label and no assignee. Newest entries first.

## Standing limitations

- GitHub Actions is disabled for the account this runner pushes with, so its pushes start no workflow and it cannot
  dispatch one. Verification below is therefore local (same commands as CI). CI evidence for these commits arrives only
  with the next push from another account; nobody should close an issue on the local runs alone.
- Pushes are batched: at most one push per 90 minutes unless the owner asks for one.
- `native-desktop` and `avalonia-devtools` are unavailable in the cloud container (`scripts/preflight.py --task gui`);
  GUI evidence is the headless suite and `scripts/capture_gui.py`.

## Closure list for the owner (updated 2026-12-05)

This runner closes nothing: its pushes start no CI run. The list says what a person (or a runner with CI evidence) can
close, and what should stay open, judged against each issue's own acceptance text. Details and open points are in the
dated sections below. All commits are on `main`.

**A. Can be closed once a CI run on `main` passes** (the issue's scope is implemented and locally verified):

| Issue | Commits | Note |
| --- | --- | --- |
| #577 Pin a document tab | `b55679b` | Was already implemented; only the evidence was missing. |
| #455 CSS transform rules | `5f1efff`, `8ea386a` | Core and native rule editor. |
| #456 HTML/DOM transform rules | `8ea386a` | Core and native rule editor. |
| #450 Print-only CSS cascade | `6e7271f` | Core policy and engine; its settings UI is #442/#443 (opus). |
| #448 Paragraph metrics | `f1a51a9` | As above. |
| #449 Hyphenation and keeps | `0853093` | As above. |
| #458 Contents detection, printed contents, PDF outline | `aa8b440` | |
| #459 Running headers, footers, page numbering | `54079bd`, `69cc279` | |
| #446 Native print preview | `9ba7a40`, `3f59a5c` | A person approves the look (captures in the section below). |

**B. Implemented in part; close only if the remaining points are split into their own issues** (each section below
lists them under "Open points" / "Not done"):

| Issue | Commits | Main remainder |
| --- | --- | --- |
| #447 Fonts | `5aefb14` | Licensed embedding checks beyond the engine's subset embedding. |
| #457 Output-only cover and metadata | `7281397` | Parts of the cover modes; see section. |
| #460 Print footnotes, endnotes, index | `b8a6e95` | Printed index is not implemented. |
| #461 PDF options, preflight, diagnostics | `cc62d49`, `f9d4f88` | Stage inspection; several PDF options are reported as not applied. |
| #462 Sheet imposition (with Core of #419) | `de8ee24` | Printer calibration; imposition is not reachable from the ribbon yet. |
| #418 Print/export (parent of the print output work) | `f9d4f88` | Export PDF is done; `print-document` (send to a printer), range and copies are not. |
| #469 Automation pipeline | `1c594c9` | Core only; the Automation workspace UI is missing. |
| #466 Style catalog | `833969a` | Class inventory added; stylesheet drafts are not inventoried. |
| #465 Publication dashboard | `3145f88` | Dialog only; no ribbon placement, no dashboard pane in the Publishing workspace. |

**C. Implemented in part after the list was first written:** #463 Structure surface — read-only overview (Core
`BookStructure` and the structure overview dialog); belongs to group B: the editing operations and a docked pane remain. #471 Regression — command matrix,
its CI ratchet and the refused-command check; group B as well: most of the audit remains. #440 Dictionary — Core (StarDict reader and lookup) and the look-up command with its dialog and the list of
imported dictionaries; group B: the Reading popup, ribbon/context-menu placement and online lookup remain. #467 Research layout —
read-only Used sources overview (Core `ReferenceUsage`, command and dialog); group B: the docked Research pane, catalog
search, item details and exact text selection remain. #439 Ink — Core model only (anchored strokes, hit testing, undo,
persistence); group B: all pointer input, rendering and ribbon tools remain.

**Labels to release if nobody continues:** `runner: fable` is on all issues above; #578 and #579 were released earlier.

## 2026-12-05 — #439 Ink: anchored stroke model, eraser hit testing and undo (Core)

State: Core slice implemented and verified locally; **not closed** (no CI run; no input or rendering yet, see below).
#439 labelled `runner: fable`.

- `src/BookProof.Core/Workspace/Ink/ReadingInk.cs`: `InkStroke` (tool pen/pencil/marker, `#RRGGBB` color, width, block
  anchor as source range plus excerpt, points as fractions of the block's box with pressure; margin ink is a point
  outside 0..1 within `MarginReach`), `ReadingInk.Create/Resolve/In/Orphans/Hits/Hit/Erase/Rename/Restore`. Anchoring
  reuses `BookBookmarks.ResolveText`, so a stroke follows its block after edits and an orphan is reported, never moved
  onto other text. Named limits: width 0.5–48, 2048 points per stroke (longer strokes are thinned evenly).
- `EditingSession.ChangeInk` (`Workspace/Ink/EditingSession.Ink.cs`): each drawn or erased stroke is one Undo step that
  restores only the ink; `WorkspaceState.Ink` is saved with the project, follows renamed resources and drops invalid
  saved strokes.
- Test `CoreSuite.ReadingInk.cs`: brush limits and refusals, thinning, undo/redo, stale change refused, eraser hit
  testing at three block sizes (zoom/reflow) including margin ink and crossing strokes, moved and orphaned blocks,
  rename, JSON save and restore, book bytes unchanged. Core suite 603 passed; `check_clones.py` exit 0.

Not done from #439:

- Native mouse/touch/stylus capture with pressure, the draw mode and its separation from selection, scrolling and
  look-up; rendering strokes over text and in the margin; the Annotations ribbon tools (brush presets, color, width,
  eraser); the orphaned-strokes list in the UI; zoom/rotation and tablet device evidence. No command exists yet.

## 2026-12-05 — #467 Research layout: used sources and their citing places

State: a first, read-only slice implemented and verified locally; **not closed** (no CI run; most of #467 remains, see
below). #467 labelled `runner: fable`.

- `src/BookProof.Core/References/ReferenceUsage.cs`: `ReferenceUsage.Read( library, revision )` lists every record of
  the project's own `CitationLibrary`, used or not, with the places that cite it. It reuses `CitationReadingOrder` and
  `CitationAnchors`, so order and found/lost state are those of the citation commands. Each place keeps its own
  locator; a lost place states `Missing`, `Ambiguous` or `TextChanged` and keeps its saved anchor.
- Command `reference-usage` (catalog group References, `StudioWindow.ReferenceUsage.cs`): unavailable without a revision
  or with an empty library (same reason as Link citation — nothing is made up, no provider is contacted);
  `ReferenceUsageDialog` shows records with citation counts and the places of the chosen record; Go to citation opens a
  found place at its anchor element in the real editor while book and library are still the ones that were read.
- Shared dialog helpers `WrappedList`, `Place` and `HeadedPanes` moved into `StudioDialog` (used by this dialog and the
  dictionary look-up) to keep the clone check at zero new blocks.
- Tests: `CoreSuite.ReferenceUsage.cs` (reading order, multiple locators, missing and ambiguous places, empty library,
  no mutation); `GuiSuite.ReferenceUsage.cs` (disabled without a library, request content, opening a found place,
  refusing a lost one, native dialog rows and enabled state, no change to session, library, draft or book). Capture
  `reference-usage-dialog.png` inspected: both lists readable, nothing clipped.
- Run locally: Core suite 602 passed; the two new GUI checks passed; `check_clones.py` exit 0; command matrix
  regenerated; `tests/ci` see the run list below.

Not done from #467:

- The docked Research workspace layout (catalog, details and notes side by side) and its ribbon placement; the command
  is reachable through command search only.
- Catalog search and item details, notes/index/bibliography lists in the same surface.
- Selecting the exact cited text range after navigation (the anchor element is opened), and following the caret.
- Citation editing/Undo/export from the overview (the existing commands own these and are unchanged).

## 2026-12-05 — #440 Dictionary: offline lexical dictionaries and language-aware lookup (Core)

State: Core slice implemented and verified locally; **not closed** (no CI run; there is no UI yet: no Reading popup,
no dictionary settings, no command). #440 labelled `runner: fable`.

Format evaluated: StarDict (versions 2.4.2 and 3.0.0). It is an open, documented container that most freely licensed
dictionaries are distributed in; the licence belongs to each dictionary, not to the format. BookProof bundles none: the
user imports their own files, and the reader shows the name, author and description the dictionary states.

What this adds (`src/BookProof.Core/Lexicon/`):

- `ILexicalDictionary` with `LexicalDictionaryInfo` (attribution, the language the user assigns, source file),
  `LexicalEntry` and typed article parts (plain, HTML, phonetic, other markup). It is separate from the spelling
  dictionaries: it answers what a word means, and a missing word is not a mistake.
- `StarDictDictionary.LoadAsync( ifoPath, language )`: `.ifo`, `.idx` with 32- or 64-bit offsets, `.dict` or the
  gzip-compatible `.dict.dz`, and `.syn` (other forms that lead to a headword, which is how StarDict carries inflected
  forms). Articles with and without a type sequence; binary parts are skipped. Homographs are all returned. Files are
  only read; wrong, unsupported, incomplete, damaged and oversized files are refused with a localized reason
  (`ErrorText.StarDict*`). Index and forms are in memory, limits are named constants.
- `LexicalLookup`: `WordAt( text, offset )` (Unicode letters, marks and digits with inner apostrophes and hyphens),
  `Nearest( dictionaries, language )` (the word's primary language, else dictionaries without a language) and
  `Find(...)` with the statuses Found, NotFound, NoDictionary and NoWord. Matches are ordered exact, case-folded,
  inflected, transliterated. A Serbian word is also looked up in the other script through the existing
  `SerbianScript` (new `OtherScript`); other languages are never transliterated.
- Privacy: the lookup reads only the dictionaries it is given. There is no online provider and no network code.

Tests: `CoreSuite.LexicalDictionaries.cs` (2 checks). The dictionaries are real StarDict files written by the test in
the documented binary layout (plain and compressed, narrow and wide offsets, typed parts, type sequences, forms), not
mocks; no third-party dictionary file is in the repository, so a published dictionary has not been read by a test.
Core suite: 601 passed, 0 failed.

Not done from #440:

- The Reading popup (click or tap a word, anchored, keyboard and touch), the language dropdown, mark or note from the
  popup, and respecting drawing/link/selection/drag modes.
- A ribbon or context-menu entry for the look-up (it is reachable through command search only) and a provider
  selection UI beyond StarDict.
- Lemmatisation beyond the dictionary's own form list (no morphological analyser for Serbian or English).
- The optional explicit online lookup.
- Rendering of HTML and other markup parts (they are returned typed, a view must sanitise them).

### #440 second slice — look-up command, dialog and imported dictionaries (App)

State: implemented and verified locally; **not closed** (no CI run; the points above remain).

- `LexicalLookup.WordInMarkup` (Core): the word at a caret outside a tag, or the first word of a selection; tag and
  attribute names are never words. Covered in `CoreSuite.LexicalDictionaries.cs`.
- `src/BookProof.App/Lexicon/LexicalDictionaryLibrary.cs`: remembers the information file and language of each imported
  dictionary in `lexical-dictionaries.json` next to the other preferences; dictionary files are only read, never copied
  or changed; an unreadable one is listed with its reason. Registered in `StudioRuntime` as `Lexicon`.
- Command `dictionary-lookup` (`StudioWindow.DictionaryLookup.cs`, catalog group Review): word and language at the
  caret, `DictionaryLookupDialog` with word and language fields, articles with dictionary name and match kind,
  the imported dictionaries with attribution, Add dictionary… (StarDict `.ifo`, assigned the language in the field) and
  Remove dictionary; the dialog reopens on the same word after either. Markup in an article is shown as text only.
- GUI check `GuiSuite.DictionaryLookup.cs` (1 check, passed): caret word and language, add, refused damaged file,
  Serbian Cyrillic word found in a Latin dictionary, native dialog states (found, not found, no dictionary, no word),
  unreadable dictionary after restart, remove keeps files, no change to session, draft or book. Capture
  `dictionary-lookup-dialog.png` inspected: both lists readable, nothing clipped.
- Also run: Core suite 601 passed; `check_clones.py` exit 0; `tests/ci` 89 OK; command matrix regenerated.

## 2026-12-05 — #471 Command matrix and the refused-command invariant

State: a first, automated slice implemented and verified locally; **not closed** (no CI run; most of #471 remains, see
below). #471 labelled `runner: fable`.

What this adds:

- `scripts/command_matrix.py` derives the matrix of every catalog command from the sources: the file that registers its
  handler (by literal or constant; for table-registered commands the window files that name it), the ribbon, menu or
  workspace files that place it, the test files that name it and the coverage documents that describe it. It writes
  `docs/design/workspaces-v17/command-matrix.md` (a snapshot; `--check` says whether it is current). Naming a command is
  where to look, not proof of behaviour; the document says so.
- `tests/ci/test_command_matrix.py`: every catalog definition is a row (the parser cannot silently drop a shape), every
  row has a category, the rendered matrix lists each command once, and the commands named by no test may not grow
  beyond the limit (28 when the matrix was introduced, 27 since `file-move-down` is tested; it may only be lowered).
- `GuiSuite.CommandMatrix.cs`: every catalog command is offered by the command search under its own title; every
  command that states a reason for being unavailable changes nothing when invoked anyway, in an empty session and with
  a revision that has a draft (book bytes, draft, history and change version).
- `command-coverage.md` (V17) lists the two dialog commands of #465 and #463 and links the matrix.

Findings of the first matrix (snapshot in the document): 324 commands; 263 registered by literal or constant, 52 from
tables, 9 with identifiers composed at run time; 81 in no ribbon, menu or workspace file; 28 named by no test; 51
described by no coverage document. The 28 untested and the undescribed ones are listed by name at the top of the matrix.

Not done from #471 (kept open, no narrow issues created yet to keep GitHub activity low; they are the candidates):

- Tests for the 28 commands that no test names (several are probably covered through loops that compose identifiers;
  each needs a look before a test is written).
- Coverage rows for the 51 commands no coverage document describes (mostly source editor, PDF view and tab commands
  that predate the V17 documents).
- Screenshot fixtures per workspace at width/scale/theme/locale, keyboard and touch passes, V8.2 visual parity,
  custom workspace round-trip and Reading/Print independent state beyond the existing suites, the unsupported-platform
  list, and the audit of the ten migrated V8.2 issues (#378, #384, #385, #387, #388, #391, #392, #393, #394, #396 —
  several are labelled `runner: opus`).

## 2026-12-05 — #463 Structure: linked contents, spine and manifest overview

State: a read-only overview slice implemented and verified locally; **not closed** (no CI run; a person approves the
dialog; the points below are open). #463 labelled `runner: fable`.

What already existed and was not rebuilt: the Contents pane, the Resources explorer with spine order commands
(`file-move-up`, `file-move-down`), the contents editor (`toc`, `generate-toc`), the manifest editor (`edit-manifest`),
the DOM structure panel and the resource inspection.

What this adds:

- Core `BookStructure` (`src/BookProof.Core/Editing/Structure/`): `Read( book )` returns the table of contents, the
  spine and the manifest as three lists of `StructureNode` in their own order. A node has a stable identifier
  (`manifest:<id>`, `spine:<idref>` with `#n` for a repeated item, `toc:<href>` with `#n` for a repeated target,
  `file:<path>` for a file the manifest does not name), the file and anchor it leads to, and the problem of its own
  reference: an unknown, repeated, missing or non-document spine item, a manifest item without its file, a file the
  manifest does not list, and for contents entries the problem the contents editor already states (`TableOfContents.Rows`).
  `Linked( node )` gives the nodes of the other structures that lead to the same file; `Find( kind, path )` the node of
  the active document. It reads the committed book and changes nothing.
- `TableOfContents.TryRead` now owns "the table of contents, if the book has one"; `BookContents` uses it (behaviour
  unchanged, its checks pass).
- App: command `structure-overview` ("Structure overview", EPUB category of the command catalog) opens
  `StructureOverviewDialog` on the active document: three lists side by side, one selection followed across them, the
  problem of the chosen node, Go to (opens the document, at the anchor when the reference is sound), and "Edit the
  table of contents" / "Edit manifest", which run the existing commands after the overview closed. A node is opened
  only while the book it was read from is still the revision.

Tests: `CoreSuite.BookStructure.cs` (order, anchors, depth, every kind of broken reference, links across structures,
identifiers after a spine reorder, book unchanged) and `GuiSuite.StructureOverview.cs` (request from the open revision,
opening contents and spine nodes, missing anchor and missing file, hand-over to the manifest editor, selection followed
in the native dialog, draft and book preserved). Capture `structure-overview-dialog.png` inspected twice: problem rows
were clipped in the first capture; rows now wrap inside their column.

Open points:

- No ribbon button (same reason as #465: the V17 ribbon geometry is fixed; placement is a design decision).
- Read-only: reorder, split, merge, rename and reparent stay with the existing commands; none was added. A second
  GUI check covers the existing spine move against the structure: `file-move-down` is one undoable step, node
  identifiers and the contents stay, the overview shows the new order, Undo restores it and the order survives save
  and reopen. Moving content across chapters, split and merge are not covered here.
- DOM nodes are not a fourth list; Go to opens the document, where the existing DOM structure panel follows.
- The overview reads the committed revision and is refused while the package has a draft (the Metadata rule); a
  navigation draft is not reflected.
- It is a modal dialog, not a docked pane of the Structure workspace, and it does not refresh after a follow-up command.

## 2026-12-05 — #465 Publication dashboard and export readiness

State: the dashboard slice implemented and verified locally; **not closed** (no CI run; a person approves the dialog;
the points below are open). #465 labelled `runner: fable`.

What already existed and was not rebuilt: the Metadata form, the cover choice, the contents editor, validation with its
profile and report, Apply drafts and the EPUB export with its refusals (`FileCommandRules`).

What this adds:

- Core `PublicationReadiness` (`src/BookProof.Core/Publishing/`): `Read( revision, validationState, profile )` returns
  one check each for the revision format, drafts, title, language, identifier, creator, cover, contents and validation,
  with the value found or the count concerned. A check is **blocking exactly where the export refuses**: no EPUB
  revision, an invalid draft, and (only while no draft is pending) a failed validation or errors the profile blocks on.
  Missing metadata, cover or contents, pending drafts, a validation that was not run, is stale, has warnings or errors
  the profile lets through are attention. Reading changes nothing and runs no validation.
- App: command `publication-readiness` ("Publication readiness", File category of the command catalog, so the command
  search offers it) opens `PublicationReadinessDialog`: the checks as rows, the first unsettled one selected,
  "Settle selected" and "Export EPUB". The dialog closes with the identifier of an existing command (`metadata`,
  `book-cover`, `toc`, `validation`, `apply-drafts`, `drafts`, `export`), which then runs after the dashboard's own
  command returned (commands do not nest). There is no second export path: every refusal, confirmation and draft rule
  of those commands applies unchanged.

Tests: `CoreSuite.PublicationReadiness.cs` (2 checks: values and missing parts; blocking mirrors the export rules for
errors, profile, failure, drafts) and `GuiSuite.PublicationReadiness.cs` (no revision; the sample's missing author
settled through Metadata as one undoable edit; pending and invalid drafts against `CommandUnavailable( "export" )`;
the native dialog; export to a file). Capture `publication-readiness-dialog.png` inspected: nine rows, the blocked
summary, Export disabled; the last row was clipped at 520 px height, the dialog is now 580 px (not re-captured).

Open points:

- The command has no ribbon button. The EPUB tab's Package group is full and the V17 reference fixes ribbon geometry,
  so the placement (Publishing workspace home, or a Package/Validation menu) is a design decision left to a person.
- The dashboard reads the committed revision: metadata typed into a package draft counts only after Apply (the Drafts
  row says that drafts are pending).
- The dialog is modal and static; it does not refresh after the follow-up command. Reopen it to see the new state.
- Not done from #465: a dashboard pane inside the Publishing workspace, print/PDF readiness in the same list (the print
  preflight of #461 is its own dialog), cover preview, and target-specific checks (store profiles).

## 2026-12-05 — #466 Style catalog: class inventory with rules, uses and effect

State: the missing parts of the catalog implemented and verified locally; **not closed** (no CI run; a person approves
the dialog; the points below are open). #466 labelled `runner: fable`.

What already existed and was not rebuilt: the Styles panel and gallery over the real document with live hover preview,
style usage and Find instances, rename/replace/merge/remove unused through the session's transactions, and the
Inspector's CSS cascade for the selected element (`CssInspection`).

What this adds:

- Core `StyleInventory` (`src/BookProof.Core/Editing/StyleInventory/`): `Read( book, sourceOf )` lists every class of
  the book once, as named style (a style the user named here), generated (direct formatting, `bp-d-…`), author
  (defined by the book's CSS) or undefined (carried by elements, defined nowhere), with the catalog style where the
  catalog offers one, every rule that names the class (selector, stylesheet or document, offset, line, the condition
  of an enclosing group such as `@media print`, declarations), its use count and the documents that use it.
  `Effect( book, className, sourceOf )` is the cascade at the class's first use: computed value, winning declaration,
  overridden ones and the ancestor of an inherited value. Both follow valid drafts and change nothing. They read the
  book's stylesheets and documents only, so print-profile CSS and display styles never appear.
- `CssRules.Located` now owns finding a rule's place in stylesheet text; `CssInspection` uses it (behaviour unchanged).
- App: command `style-inventory` ("Class inventory", in the Styles ribbon's style actions menu and the command search)
  opens `StyleInventoryDialog`: classes with origin and uses, the rules of the chosen class, its effect, Open rule and
  Go to first use. A place is opened only in the source it was found in; a changed document, or a stylesheet with a
  draft, is refused with the existing "context changed" status.

Tests: `CoreSuite.StyleInventory.cs` (2 checks: two stylesheets, an embedded style element, a media group, an
attribute selector that names no class, an unparsable declaration, drafts, a saved named style, a generated class, a
print profile with extra CSS; Core suite 596 passed) and `GuiSuite.StyleInventory.cs` (request from the live draft,
rule and use navigation, stale place refused, native dialog with capture `style-inventory-dialog`, book, draft and
history unchanged). GUI checks with "style" in the name: 42 passed.

Open points:

- The catalog reads the author's class rules as catalog styles, so "named" here means a style the user created in the
  application; an author class keeps the origin "Book CSS" even though the gallery offers it as a style.
- Rules inside a conditional group are listed at the group's line, not their own.
- Stylesheets are read as committed; a stylesheet draft is not inventoried and blocks navigation into that stylesheet.
- No editing from the inventory (the existing style commands do that) and no separate Styles workspace surface: the
  dialog is reached from the Styles ribbon. Whether V17 wants it docked as a panel is a design decision.

## 2026-12-05 — #418 Export PDF, with the preflight and report of #461

State: Export PDF, Preflight and Conversion report implemented and verified locally; **not closed** (no CI run; native
printer output, print ranges and the platform adapters of #418 are not built). #418 labelled `runner: fable`.

What exists:

- Core `PrintOutputFiles` (`src/BookProof.Core/Print/Pdf/`): the PDF and the text report of a print are written to a
  temporary file and moved into place, only under `.pdf` / `.txt`, never over a file the project reads, and an empty
  print is refused. `OutputFile.WriteBytesAsync` owns that write; `WriteTextAsync` now goes through it.
- `PrintRibbonAction.Output` with `PrintOutputCommand` (`ExportPdf`, `Preflight`, `Report`): `print-export-pdf` (#418),
  `print-preflight` and `print-conversion-report` (#461) work. `PrintRibbonPrerequisite.Engine` is gone: `print-document`
  waits for `Printer`, and `print-compare`, `print-compare-changes` and `print-inspect-changes` wait for `Comparison`.
- App `Studio/Print/StudioWindow.PrintOutput.cs`: the output uses the print the preview shows when that is current,
  otherwise lays one out in the background (cancelled on close or by a newer request). Export PDF writes the surface the
  preview shows: the pages of the book, or the imposed sheet sides. The written bytes are the previewed bytes.
- `Print/PrintPreflightReport`: summary (profile, pages, sheets, sides), what Export PDF would write, and items as
  blocking, warning or note: no pages; sheets that cannot be imposed (blocking for the sheet output, a note for pages);
  impossible page boxes; every layout finding (`PrintFinding`, including settings this version does not apply).
  `Dialogs/Output/PrintPreflightDialog` lists it and can save it; the report file is the same text.
- A print with a blocking item is refused with its reasons and the destination file keeps its content.

Tests:

- `CoreSuite.PrintPreview.cs`: write whole, refuse empty, foreign extension and protected path, destination kept
  (Core suite 594 passed).
- `GuiSuite.PrintOutput.cs` (`PrintOutputChecks`): the command asks for a `.pdf`, the file equals the previewed PDF
  byte for byte and has its page count; a draft is printed and stays a draft; a foreign extension and unimposable
  sheets are refused and leave the earlier file; Preflight blocks sheets and notes pages; the report file equals the
  report; the native dialog lists the same lines. Capture `print-preflight-dialog` inspected. Print GUI checks: 14 passed.
- Traceable test changes: the waiting lists of `CoreSuite.PrintRibbons.cs` and `GuiSuite.PrintRibbons.cs` drop
  `print-export-pdf`, `print-preflight` and `print-conversion-report` (they work now) and use `print-document` as the
  Print Output example of a waiting command; the waiting-command invariant is unchanged.

Found and fixed on the way:

- `UiText.Close` is the format "Close {0}" for document tabs, but the comparison details and ribbon notice dialogs used
  it as a button label and showed "Close {0}". New key `CloseDialog`; all three dialogs use it.
- The complete GUI run after `3f59a5c` (#446) failed one check, "Generated application configuration binding gives every
  embedded setting to its option" (TD-52, #499): the new `Print` option group made five groups, and its
  `DisplayCalibration` of 1 became invalid when that check lowers every value by one. The option is now
  `DisplayCalibrationPercent` (100, valid from 25 to 400), so the check still overrides every setting with a different
  valid value; its group count is five with the #446 provenance next to it.
- The print inspector said "No print engine applies these settings yet (issue #417)", which stopped being true with
  the engine; it now says that the print of the revision is laid out with these settings. The same statement in
  `docs/design/workspaces-v17/command-coverage.md` is corrected.

Not done / open points:

- `print-document` (native printer, copies, duplex capabilities) and the mobile/browser adapters of #418.
- `range` (`all-pages`, `current-page`, `selection`) and `copies` are stored but not applied to the export; the export
  always writes the whole print. Preflight does not yet say so; this needs the range semantics decided.
- Export follows the preview's surface (pages or sheets). The alternative, always asking which to write, was not chosen
  because the Print Output ribbon already has the Logical pages / Sheet preview pair next to Export PDF.
- No progress bar: the status line says that the print is being laid out; cancellation is by closing or a newer request.
- No PDF/A validation against an external validator; `pdfFormat` is applied as #461 implemented it.

## 2026-12-05 — #446 Native print preview (pages, sheet sides, zoom and guides)

State: implemented and verified locally; **not closed** (no CI run; before/after comparison, print range and export are
not part of this slice). Captures were rendered and inspected by the runner; a person still approves the design.

What exists:

- Core model, `src/BookProof.Core/Print/Preview/`: `PrintPreviewView` (arrangement single/facing/multiple, surface
  pages/sheets, zoom fit/actual/custom, guides, place), `PrintPreviewScale` (10–800 %, steps, 96/72 px per point),
  `PrintPreviewPlan` (spreads by binding side, groups of eight for Multiple, stepping, sheet sides) and
  `PrintPreviewGuides` (bleed, text area and trim per page; printable area and placed pages per sheet side; problems).
- `EditingSession.CaptureRevisionWithDraftsAsync`: the snapshot the preview prints, including valid and invalid drafts,
  without changing the session, its drafts or history.
- App, `src/BookProof.App/Print/`: `PrintEngine` (one render of the logical PDF and of the imposed sheets PDF through
  `BookPrintService` and `PrintImposer`), `PrintArtifacts`, `PrintPreviewPanel` (thumbnails, viewport, status, problems)
  and `PrintPreviewUnit` (page image with a separate guide overlay). The preview shows the same PDF bytes that export
  will write; there is no second layout.
- `Studio/Print/StudioWindow.PrintPreview.cs`: the pane in the Print / Typesetting workspace, refreshed after a debounce
  (`Print:RefreshMilliseconds`) on edits, profile changes and session changes; a newer request cancels the older, a
  finished render of an older source is dropped, and the previous print stays visible marked as updating.
- Ribbon: `print-view-single`, `print-view-facing`, `print-view-multiple`, `print-fit-page`, `print-actual-size`,
  `print-previous-page`, `print-next-page`, `print-margin-guides`, `print-view-logical` and `print-view-sheet` work in
  every workspace tab that places them; `print-compare` alone still waits (`PrintRibbonPrerequisite.Comparison`).
- Only the desktop App references `BookProof.Print`. The single-view heads (Android, iOS, browser) compile
  `Print/PrintEngine.SingleView.cs`, which reports that the preview needs the desktop application.
- Options `Print` in `appsettings.json` (`PrintPreviewOptions`): refresh delay, cached pages and bytes, preview DPI,
  concurrent renders and display calibration. Geometry in `Themes/StudioLayout.axaml` (`Studio.Layout.PrintPreview.*`).

Tests:

- `tests/BookProof.Tests/CoreSuite.PrintPreview.cs`: scale, plan, guides and the draft snapshot (Core suite 593 passed).
- `tests/BookProof.App.Tests/GuiSuite.PrintPreview.cs` (`PrintPreviewChecks`): thumbnails for every page, fitted single,
  facing and multiple arrangements inside the viewport, guide boxes at the page scale, stepping with status and checked
  commands, actual size, sheet sides of an imposed profile, stale prints replaced, state preserved. Print GUI checks: 13
  passed. Captures `print-preview-page-guides`, `-facing`, `-multiple` and `-sheet-side` (via `BOOKPROOF_CAPTURE_DIR`)
  were inspected: pages, guides and sheet sides are whole and unclipped at 1440×960.
- Traceable test changes: the "waiting command" example of `GuiSuite.PrintRibbons.cs` and the waiting list of
  `CoreSuite.PrintRibbons.cs` moved from the preview commands to `print-compare`, because #446 makes those commands work;
  the invariant (a waiting command is unavailable and names its issue) is still asserted on the command that waits.

Also fixed here: `OrderedRulesDialog` (#455/#456) assigned `Window.Title` outside an initializer, which the single-view
`Window` stand-in did not allow, so both `BookProof.SingleView` targets failed to build since `8ea386a`. The stand-in's
`Title` is now settable; `net11.0` and `net11.0-browser` build with 0 warnings. `BookProof.SingleView` is not in
`BookProof.slnx`, so the solution build does not catch this.

Not done for #446 / open points:

- `print-compare` (before and after of two prints), print range and export commands.
- Text-area guides come from the profile's margins. A book whose own CSS sets page margins is reported in the problem
  line, not measured from the rendered page.
- Page images are rasterized at one DPI (`Print:PreviewDpi`) and scaled; high zoom is not re-rendered sharper.
- The preview pane shares the two-way pane weights with Compare instead of keeping its own.
- With the default profile the problem line says that the pages do not fit the sheet's printable area, so sheet sides
  are not offered; this is the profile's truth, but the wording deserves the owner's review.

## 2026-12-05 — #469 Automation: ordered stages, dry run and transactional apply (Core)

State: Core slice implemented and verified locally; **not closed** (no CI run, and the Automation workspace UI is not
built). No command row was added to the V17 command coverage, because no command reaches this code yet.

What exists, `src/BookProof.Core/Preparation/Automation/`:

- `AutomationPlan` / `AutomationStage`: an ordered list of named stages (at most 64), each one set of the existing bounded
  rules (text #454, CSS #455 or HTML #456), an enabled flag and an optional scope of content documents. Plans are values:
  `Moved( from, to )` reorders, `With( index, change )` enables, disables or limits a stage.
- `AutomationPipeline.Preview` / `EditingSession.PreviewAutomationAsync`: the dry run. Stages run in order over copies of
  the sources, each reading what the earlier ones wrote; progress is reported per stage and cancellation is honoured
  between stages and inside each stage's own pipeline. A stage that cannot run (invalid rule, scope that names no content
  document, too many stages) stops the plan; `AutomationPreview.Refusal` says why and nothing of that plan can be applied.
- `AutomationPreview`: per stage whether it ran, the number of changes and the changed documents; per changed document
  the source before the first stage and after the last, with the per-rule steps of the stage pipelines for a diff.
  `Accept( stageNumbers )` reruns the plan with only the chosen stages, since a later stage depends on earlier output.
- `EditingSession.ApplyAutomationAsync`: writes the plan, or its chosen stages, through the same guarded path as the
  other transforms: one undoable step, refused for a preview of another session or of a Revision that has changed since.
- `AutomationPlanFile` (format `bookproof-automation-plan`, version 1): export and import. Each stage embeds the rules
  file of its kind, so rule limits and refusals are the ones the rule editors already have; a foreign, newer, overlong or
  damaged file is refused whole. `TransformRuleFile.TryReadHeader` now owns the format/version header check for both.

Tests (`tests/BookProof.Tests/CoreSuite.Automation.cs`, 4 checks; Core suite 588 passed, 0 failed):

- order, reorder, disable, scope, unknown scope, invalid rule and the stage limit;
- session dry run and a run canceled between stages change neither book nor history; apply of chosen stages is one
  undoable step; foreign and stale previews are refused; a plan with a refused stage writes nothing; undo restores bytes;
- plan file round trip and ten refusals;
- a book of 400 chapters through three stages, and cancellation between stages.

The shared closing assertions of the #455 session test moved unchanged into `StyledApplyWasOneUndoableStep`, which the
#469 session test also uses (clone check requires one owner); no #455 assertion was removed or weakened.

Not done for #469:

- The Automation workspace UI (batch queue, stage list, rule editor per stage, Before/After, progress and cancel),
  screenshots, and GUI checks.
- Selecting single changes inside a stage across stages: the unit of choice in a plan is the stage. Per-change accept
  and reject exists inside each rule editor (#454–#456); carrying it through a chained plan needs a decision on how a
  rejected change in stage N should invalidate dependent changes in later stages.
- Stages for the structure operations of #185/#421 (only the three rule kinds are stages).

## 2026-12-05 — #462 Sheet imposition (with the Core of #419)

State: sheet plan and imposed PDF implemented in Core and the print library; verified locally; **not closed** (no CI
run; not reachable from the UI yet). #419, which #462 extends, had no implementation; this is its first.

What exists:

- Core, `src/BookProof.Core/Print/Sheets/`: `PrintImpositionSettings.Read( profile )` (`imposition`, `duplex`,
  `sheetPaper`, `sheetOrientation`, `hardMargin`, `bleed`, `creep`, `cropMarks`) and `PrintImpositionPlan.Create`,
  which says which page stands where on which side of which sheet: sequential, 2-up, saddle-stitched booklet and
  signatures of 16 or 32 pages, with blank padding, the back turned for the duplex edge, manual duplex order, creep
  and the fit of the pages on the printable sheet.
- Print, `src/BookProof.Print/Sheets/PrintImposer.cs`: `PrintImposer.ImposeAsync( output, profile )` reads the PDF of
  a finished print and writes a second PDF with one page for each sheet side, every book page at its own size, with
  optional crop marks. The print and the profile are not changed.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintSheets.cs` (4 checks), annotated with the #462 and #419 criteria: every
  imposition with 0 to 70 pages places each page exactly once; the imposed PDF is read back for sheet size, the half
  each page stands on, unscaled text and no duplicated or missing page.

Decisions a reviewer should know:

- Nothing is ever scaled. Pages that do not fit the printable sheet, and folded sheets with duplex off, are problems
  of the plan, and then no PDF is written.
- The back is turned by half a turn where the sheet is turned over its upper edge (long-edge on a landscape sheet,
  short-edge on a portrait one). Manual duplex lists every front, then every back, without turning.
- Creep grows evenly from zero on the outermost sheet of a booklet to the stated length on the innermost.
- The sheet orientation setting orients the sheet; `PrintPageSizes.Sheet` alone returns it as the catalog has it.

Not done for #462 / #419:

- Any UI: preview of sheet sides, export of the imposed PDF, the problems shown as findings.
- User-defined signature sizes, N-up beyond two, fold marks, bleed drawn outside the trim (pages are clipped to their
  trim), printer offset calibration, output range and copies, right-to-left binding.
- Screenshots; a real printer was not used.

Local verification:

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors. Core suite: 584 passed, 0 failed.
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.

## 2026-12-05 — #461 PDF options: links, compression, PDF/A and the not-applied report

State: first slice implemented in Core and the print service; verified locally; **not closed** (no CI run; most of the
issue remains, see below).

What exists:

- Core, `src/BookProof.Core/Print/Pdf/PrintPdfSettings.cs`: `PrintPdfSettings.Read( profile )` gives the format
  (`pdfFormat`), whether links are written (`pdfLinks`), whether page contents are compressed (`pdfCompress`,
  `debugUncompressed`) and `NotApplied`, the keys of the settings this version cannot apply as stated.
- Print, `BookPrintService`: the book's links are written into the PDF (internal links with the page and place of
  their target, web links with their address), page contents are written uncompressed on request, PDF/A-2b and
  PDF/A-2u are written as the engine's conformance levels, and each not-applied setting is a finding
  (`PdfSettingNotApplied`).
- Tests: `tests/BookProof.Tests/CoreSuite.PrintPdf.cs` (3 checks), annotated with the #461 criteria; links,
  conformance and text are read back from the PDF bytes.

Decisions a reviewer should know:

- The PDFs now carry link annotations by default (`pdfLinks` is on in the registry); they had none before.
- A PDF/A file must state a creation date. To keep the same book and profile giving the same bytes, it is the book's
  publication date, or the Unix epoch for a book without one. The owner may prefer the real time of the print.
- "Validate PDF/A conformance rather than label": the level is read back from the written file, and the engine
  enforces its own preconditions when writing it, but no independent validator (such as veraPDF) runs here. That
  validation is still owed.
- PDF/UA-1 and `pdfTagged` need the engine's tag recorder wired to the layout; until then they are reported, and the
  file is written without the claim.

Not done for #461:

- Tagged PDF and PDF/UA-1, image resolution (`pdfImageDpi`), `pdfPretty`, `debugLinks`, `debugStages`, `verbose`.
- Preflight of trim/media/bleed, stage snapshots, downloadable diagnostics, output range and copies.
- Native controls beyond the existing inspector settings; screenshots.

Local verification:

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors. Core suite: 577 passed, 0 failed.
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.

## 2026-12-05 — #458 Contents detection, printed contents and PDF outline

State: implemented in Core and the print flow; verified locally; **not closed** (no CI run; points below remain).

What exists:

- Core, `src/BookProof.Core/Print/Matter/`: `PrintContentsSettings.Read( profile )` (`tocMode`, `tocLevel1`–`3`,
  `tocFilter`, `tocAutoChapters`, `chapterXpath`, `tocPlacement`, `tocTitle`, `pdfOutline`) and
  `PrintContents.Read( snapshot, settings )`: entries from the navigation document, from headings `h1`–`h6` or from the
  level expressions (through the structure detection of #453), filtered, nested one level at a time. Equal labels stay
  separate entries. `BookSnapshot.NavigationPath` names the navigation document; nothing in the book changes.
- Print: `PrintContentsPages` builds the printed contents (beginning: before the first document, behind a printed
  cover and the title page; end: behind everything) and locates every entry in the final layout.
  `PrintLayout.Contents` holds label, level, page and top of each entry; the PDF outline is written from the same
  entries with `PdfComposer.AddBookmarks`, independent of the printed contents.
- Page numbers of the printed contents come from the engine's `target-counter( attr( href ), page )`, which lays the
  flow out again until the numbers stand, so contents that push the chapters back still name the final pages.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintContents.cs` (4 checks), annotated with the #458 criteria; the PDF
  outline is read back from the PDF bytes.

Decisions a reviewer should know:

- `pdfOutline` is on by default in the registry, so every print now has an outline (it had none before).
- A source without entries (no navigation document, no headings) lists the chapter starts of `chapterXpath` at level 1
  when `tocAutoChapters` is on.
- A label taken from an element is the structure detection's excerpt (at most 80 characters).
- An entry that leads nowhere is listed without a page, left out of the outline and reported; an entry that leads to
  the cover page the output omits is dropped without a finding.
- The page number is the physical page number; page labels wait for #459.

Not done for #458:

- NCX (EPUB 2) as an existing source; fallback links (`tocMaxLinks`, `tocThreshold`) and `tocDuplicate`.
- Clickable links in the PDF (the engine's `PaintLinks` is not called yet; belongs with `pdfLinks`, #461).
- Leader dots in the printed contents; UI beyond the existing inspector settings; screenshots.

Local verification:

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors. Core suite: 574 passed, 0 failed.
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.
- Print GUI checks (filter `print`): 12 passed, 0 failed.

## 2026-12-05 — #460 Footnote placement in print

State: placement implemented in Core and the print flow; verified locally; **not closed** (no CI run; printed index and
several acceptance points remain, see below).

What exists:

- Core, `src/BookProof.Core/Print/Matter/PrintNotePlacement.cs`: `PrintNotePlacement` (unstated, at source, bottom of
  page, end of chapter, end of book) and `PrintNotePlacements.Read( profile )` for the setting `footnotePlacement`.
- Print, `PrintFootnotes`: the existing page-foot placement of #522 plus `Collect`/`Collected`, which take the called
  footnotes of a document out of its flow in the order of their first calls. `PrintFlow` appends them to their
  section (end of chapter) or to one final document (end of book); at source nothing moves.
- Only what #522 already treats as a footnote moves (`epub:type="footnote"` / `role="doc-footnote"` with a call).
  Endnotes, uncalled notes and all other text stay in place. Moved nodes keep their source anchors, IDs and links; the
  book itself is never changed.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintNotes.cs` (3 checks), annotated with the #460 criteria.

Decision needed from the owner:

- The setting registry gives `footnotePlacement` the default `at-source`, but #522 and its tests print footnotes at
  the foot of the page for a profile that states nothing. Both cannot hold. This runner kept #522: an unstated
  profile behaves as `bottom-of-page`, and `at-source` applies only when stated. No existing test was changed. If the
  registry default should win, the #522 tests need an authorised specification change.

Not done for #460:

- Printed index (`printIndex`), back-links from collected notes to their calls, a heading for the collected notes,
  renumbering per chapter, and warnings for unresolved or duplicate note targets.
- Notes at the foot of the page are not in the layout's text runs (engine limitation recorded under #459), so a long
  note there is checked only through the text around it.
- No UI beyond the existing inspector setting; no screenshots.

Local verification:

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors. Core suite: 570 passed, 0 failed.
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.
- Print GUI checks (filter `print`): 12 passed, 0 failed.

## 2026-12-05 — #459 Running headers, footers and page numbering

State: implemented in Core and the print service; verified locally; **not closed** (no CI run; points below remain).
The label was released earlier the same day after the finding kept below, and taken again once a way to verify the
output was found: the text of every PDF page and the PDF page labels can be read back from the PDF bytes.

What exists:

- Core, `src/BookProof.Core/Print/Running/`: `PrintRunningSettings.Read( profile )` (`header`, `footer`, `headerText`,
  `footerText`, `numberStart`, `skipNumber`, `frontRoman`, `headerOffset`, `footerOffset`, `pageMap`) and
  `PrintRunningMatter`, which gives every physical page its label, header and footer from the settings and the page
  count alone. Templates are plain text with `{page}`, `{pages}`, `{title}`, `{author}`, `{section}`; nothing is run.
- Print, `src/BookProof.Print/Matter/PrintRunningLayer.cs` and `PrintRunningOverlay.cs`: the headers and footers are
  a layer of their own, laid out by the engine and painted over each page of the book, so they take no part in the
  book's pagination. `PrintPage.Running` states label, header and footer of each page; the PDF page labels follow the
  numbering.
- `{section}` is the label of the last first-level entry of the output's contents (#458) that starts on the page or
  before it.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintRunning.cs` (3 checks), annotated with the #459 criteria.

Decisions a reviewer should know:

- The registry defaults apply: every print now has the book title as header and the page number as footer.
- `skipNumber` is read as the count of leading pages outside the numbering. They carry no number and no running
  matter, unless `frontRoman` numbers them i, ii, iii; `numberStart` is the number of the first page after them.
- A header or footer without room in its margin at its offset is left out and reported; one wider than the text area
  is cut off at the text area and reported. Running text is set in 9 pt on one line.
- The printed contents of #458 still show physical page numbers; they equal the labels only with the default
  numbering.

Not done for #459:

- `pageMap` (it has no defined form; a profile that states one gets a finding), first/odd/even and per-section
  variants, mirrored positions, blank pages inserted by recto/verso chapter starts (#453 marks are not in the print
  flow yet).
- UI beyond the existing inspector settings; screenshots.

Earlier finding, still true: the engine's own `@page` margin boxes are painted but are not part of
`HtmlDocument.GetTextRuns`, and it has no `:nth()` page selector, which is why the running matter is a separate layer
rather than margin-box CSS.

Local verification:

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors. Core suite: 580 passed, 0 failed.
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.
- Print GUI checks (filter `print`): 12 passed, 0 failed.

## 2026-12-05 — #457 Output-only cover and metadata overrides

State: a Core and engine slice implemented and verified locally (Core suite 567 passed, 0 failed; print GUI checks 12
passed; clone check exit 0; `tests/ci` 85 OK). Not closed: no CI run, and the points below are open.

What exists
- `src/BookProof.Core/Print/Matter/PrintOutputMetadata.cs`: each output field is the profile's `meta*` override or the
  book's metadata (title, creators, publisher, language, ISBN identifier, collection and position, subjects, date,
  description). `PrintFrontMatter.cs`: `coverMode`, `metaPage`, the lines of the generated title page and the
  structural test for a cover page (a first document that shows one image and no text).
- Engine: the PDF document information carries title, author, subject (description), keywords (tags), language and a
  stated producer; `omit` and `generated-title-page` leave the book's cover page out when more than that page would
  be printed; the title page is a generated document of the flow, after the cover page where that stays.
- Findings: `OutputLanguageNotValid`, `ReplacementCoverNotUsed`.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintMatter.cs` (three checks with #457 provenance).

Decisions to review
- The title page prints values only (ISBN with its prefix), not "Publisher:" labels as the mockup does: the labels
  would be in the application's language, not the book's.
- With `metaPage` and the cover kept, the page order is cover, title page, text; the mockup puts the generated block
  before everything.
- A language override names the output (PDF `/Lang`) only; layout and hyphenation use the book's own language.
- `metaAuthorSort`, `metaTitleSort`, `metaRating` have no PDF field and are not carried; `metaPublicationDate` is on
  no page and in no PDF field yet (the PDF stays deterministic without dates).

Open acceptance points
- `coverFile`, `coverAspect`, `preferSourceCover`: no replacement cover is read; a named file is reported. Reading a
  local image needs a decision on asset ownership (copy into the project or reference).
- No GUI check or capture; reset/cancel/profile round-trip of these fields is the inspector's existing behaviour and
  was not retested.

Correction
- The #450 documentation pass had appended its sentence about style attributes to ten unrelated rows of
  `command-coverage.md` that share the wording "shown checked"; those rows are restored in this commit.

## 2026-12-05 — #447 Font rescaling, family mapping and embedding settings

State: a Core and engine slice implemented and verified locally (Core suite 564 passed, 0 failed; print GUI checks 12
passed; clone check exit 0; `tests/ci` 85 OK). Not closed: no CI run, and several acceptance points are open below.

What exists
- `PrintFontScale` and `PrintFontStyle` in `src/BookProof.Core/Print/Styles/`; `PrintStylePolicy.WithFontScale`
  rewrites only the values of absolute `font-size` declarations (lengths and the keywords `xx-small` to `xxx-large`)
  as `rem`, in stylesheets, style elements and kept style attributes.
- Engine: a stated `size` is the root font size; unless `preserveSize` is on, the flow is built a second time with the
  scale, because the scale needs the book's own body size from the first reading. `font` with `fallback`, `monoSize`,
  `fontLigatures` are user-stylesheet declarations; `serif`/`sans`/`mono` remap the generic keywords where the family
  is installed; with `keepLigatures` off the flow copy prints the letters of U+FB00 to U+FB06.
- Findings: `FontNotAvailable` (a stated family or `embedFamily` that is not installed), `FontSizeScaleNotValid`,
  `FontEmbeddingNotAdjustable`.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintFonts.cs` (five checks with #447 provenance); sizes are measured on the
  page through a leading of two.

Decisions to review
- Unstated defaults are normal declarations on `html` (`"Georgia", serif`, 11pt) and on `pre, code, kbd, samp, tt`
  (10pt); a book that states its own wins. The default print of a book without sizes is therefore 11pt, not the
  engine's 12pt.
- The source base for rescaling is the book's root/body size where `PrintAuthorStyle` can read it, else 12pt.
- The `font` shorthand is not rescaled; legacy `<font size>` is ignored.
- The engine always embeds subsets of the fonts a PDF uses and exposes no switch, so `embedAll`/`subsetFonts` off is
  reported instead of applied. `embedFamily` is only checked for presence.

Open acceptance points
- "Real installed font selector": the registry still offers fixed family names; no installed-font enumeration or UI.
- License-aware embedding (OS/2 `fsType`) is not read anywhere.
- Generic family remapping is not covered by an engine test, because no family is installed on every platform; only
  the Core mapping and the missing-family finding are tested.
- "Searchable PDF": the page model text is tested, the text layer of the PDF bytes is not extracted.
- No GUI check or capture was added.

Observed while testing
- `Structure detection leaves the book and its valid and invalid drafts unchanged ...`
  (`tests/BookProof.Tests/CoreSuite.StructureDetection.cs`, #453, other runner) failed once in three otherwise
  identical Core runs with "Detection changed the book or a draft"; it compares two `ExportBytesAsync` results. Not
  investigated here.

## 2026-12-05 — #449 Hyphenation, line breaking and keep constraints

State: Core mapping and the engine hook implemented and verified locally (Core suite 559 passed, 0 failed; print GUI
checks 12 passed; clone check exit 0; `tests/ci` 85 OK). Not closed: no CI run, and the points below are open.

What exists
- `src/BookProof.Core/Print/Styles/PrintBreakStyle.cs` turns `hyphenation`, `longWords`, `widows`, `orphans`,
  `keepNext`, `keepTogether`, `linearizeTables` into user-stylesheet CSS; `PrintUserCss` is the shared owner of the
  override/default rule writing for it and for `PrintParagraphStyle` (#448).
- The PeachPDF fork already hyphenates by language with TeX patterns (Serbian Latin and Cyrillic, English and about
  seventy others), honours widows, orphans, `break-after`, `break-inside` and `overflow-wrap`; the settings only had
  no way to reach it. Nothing in the fork was changed.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintBreaks.cs` (five checks with #449 provenance): hyphenation in
  sr-Latn, sr-Cyrl, sr and en with every source letter kept in order, long words inside the page, counted lines per
  page for widows, orphans, heading keep and paragraph keep, a paragraph taller than two pages, layout tables.

Decisions to review
- `hyphenation` stated on is `hyphens: auto`, stated off is `hyphens: manual` (soft hyphens of the text still break);
  unstated, the book's CSS decides. A book without `dc:language` with hyphenation on yields the finding
  `HyphenationLanguageUnknown`. A language without patterns is not detected: the engine does not expose that.
- The engine keeps headings with the next block by itself. `keepNext` unstated therefore declares nothing; stated on
  is an important `break-after: avoid`; stated off is a normal `break-after: auto`, which removes the engine's keep
  but not one the book states.
- `linearizeTables` only reaches `table[role=presentation]` and `table[role=none]`, by child selectors, so a data
  table (also one nested in a layout cell) is never flattened. There is no per-table "explicit selection" UI.
- Fixing the line height below the font size (`exactLine` 12pt with 13pt text) makes the engine report `ClippedText`;
  that is the engine's honest report, not a defect of these settings.

Open acceptance points
- Columns were not tested here (`columns`/`columnGap` have no engine mapping yet; they belong to page setup).
- "Exact source text/anchor coverage" is tested as letters in order; anchors of hyphenated runs were not examined.
- No GUI check or capture was added; the ribbon and inspector commands for these settings already existed.

## 2026-12-05 — #448 Paragraph metrics, line height and spacing precedence

State: Core mapping and the engine hook implemented and verified locally (Core suite 554 passed, 0 failed; print GUI
checks 12 passed; clone check exit 0; `tests/ci` 85 OK). Not closed: no CI run, and the GUI points below are open.

What exists
- `src/BookProof.Core/Print/Styles/PrintParagraphStyle.cs` turns `leading`, `minLeading`, `exactLine`, `align`,
  `indent`, `spaceBefore`, `spaceAfter`, `noParaSpace`, `blankLine`, `blankLineSize` into user-stylesheet CSS through
  `PrintSettingResolver`, so the inspector's effective value and the engine agree. `BookPrintService` adds it to the
  engine's user stylesheet; before this commit the engine applied page geometry only and no paragraph setting.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintParagraphs.cs` (four checks with #448 provenance). The engine checks
  measure baseline distances, paragraph gaps and the indent on the laid-out page in points.

Decisions to review
- Precedence: `exactLine` above zero wins (points); otherwise `leading`, raised to `minLeading` percent of the font
  size. A line height the book states is raised only when the profile states `minLeading` itself; the default 120 %
  never changes a book.
- Stated values are `!important` user declarations: line height on `body, p`; alignment, indent and margins on `p`
  only. Elements with their own line height in the book (headings, classes) keep it. Unstated leading is a normal
  declaration on `html` (1.45) and unstated margins a normal declaration on `p` (0 / 0.55em), which any declaration of
  the book wins over. This changes the default print of a book that states no line height or paragraph margins from the
  engine's defaults to the registry defaults the inspector already showed.
- Unstated alignment and indent are not declared: `left` would turn a right-to-left book around.
- `noParaSpace` and `blankLine` exclude each other; either wins over `spaceBefore`/`spaceAfter`. Both on applies
  neither and yields the layout finding `ParagraphSpacingModesConflict`.
- A profile's important user declarations also win over `extraCss` (#450), which is author-level CSS.

Open acceptance points
- The inspector does not switch one spacing mode off when the other is switched on, and does not show the conflict; the
  ribbon has no commands for `minLeading`, `exactLine`, `noParaSpace`, `blankLine`, `blankLineSize` (inspector fields
  only). No GUI check or capture was added.
- The minimum cannot see a lower line height on an individual element or class of the book.

## 2026-12-05 — #450 Print-only CSS cascade, filters and extra stylesheet

State: Core policy and print-engine hooks implemented and verified locally (Core suite 550 passed, 0 failed; clone check
exit 0; `tests/ci` 85 OK). Not closed: no CI run exists for this account, and the inspector diagnostics below are open.

What exists
- `src/BookProof.Core/Print/Styles/`: `CssSource` (source-preserving scanner), `CssShorthands`, `PrintStylePolicy`
  (`sourceCss`, `filterFonts/Margins/Padding/Floats/Colors`, `otherCss`, `expandCss`) and `PrintExtraCss` (`extraCss`).
- `src/BookProof.Print/PrintStyles.cs` applies the policy to style attributes, style elements, linked stylesheets and
  stylesheets served to the renderer, appends the print-only CSS last and turns problems into layout findings
  (`StyleFilterNameIgnored`, `PrintOnlyCssNotUsed`, `ShorthandNotExpanded`). The book's resources are never written.
- Tests: `tests/BookProof.Tests/CoreSuite.PrintStyles.cs` (seven checks, each with its #450 provenance comment). Engine
  expectations are the layout of a book whose CSS was filtered by hand, so they do not depend on absolute metrics.

Decisions to review
- Style attributes are dropped from a print unless `sourceCss` is on. This follows the registry default
  (`sourceCss = false`, V17 label "Preserve source inline styles"). It changes the default print of books that rely on
  style attributes; if that is not wanted, flip the registry default rather than the policy.
- Filtering edits the CSS text and keeps every other character. AngleSharp.Css re-serialization was rejected after a
  probe: it empties `font` longhands, emits non-standard `background-repeat-x` and rewrites colours.
- Shorthand expansion covers `margin`, `padding`, `border`, `border-width/style/color`, `border-top/right/bottom/left`
  and `outline`. `font`, `background` and others stay as written; the Fonts filter still removes `font` as a whole, but
  the Colors filter does not take a colour out of `background`. A value with `var()`, an escape or an ambiguous part is
  kept and reported once per stylesheet.
- Descriptors of `@font-face` and `@page` are never filtered. A property written with a CSS escape in the book's own CSS
  (`m\61rgin`) is not matched by a filter; in print-only CSS every escape outside a string is refused.
- Print-only CSS allows style rules, `@media`, `@supports`, `@page` and margin boxes. `@import`, other at-rules
  (including `@font-face`) and declarations with `url()`, `image-set()`, `src()`, `expression()`, `javascript:`,
  `behavior`, `-moz-binding` are removed and reported with their line; CSS that does not close is not used at all.

Open acceptance points
- The Print inspector does not yet show these findings next to the `extraCss`/`otherCss` fields, and no GUI check or
  capture covers them; findings reach the layout only.
- Specificity is covered through "print-only CSS wins as a later stylesheet does"; there is no separate `!important`
  engine check.
- #417 (print engine, other runner) owns the surrounding engine; the hooks here are confined to `PrintStyles`,
  `PrintFlow.Build`, `PrintFlowHead` and `BookRenderContext`.

## 2026-12-05 — #456 HTML/DOM transform rules

State: implemented in Core and in the native rule editor; verified locally; **not closed** (no CI run, see above).

What exists:

- Core, `src/BookProof.Core/Preparation/Elements/`: `HtmlElementOperation` (rename, wrap, unwrap, remove, set attribute,
  remove attribute) with a one-line text form; `HtmlTransformRule`/`HtmlTransformRuleSet` (a CSS selector, or an XPath
  expression when the selector starts with `/` or `(`); `HtmlTransformPipeline` (dry run; selects in the body of each
  document as the source holds it); `HtmlElementEdit` (rewrites only the changed tags); `HtmlTransformPreview` and
  `HtmlTransformSelection`; `HtmlTransformRuleFile` (kind `html` in the shared rules format);
  `EditingSession.PreviewHtmlTransformsAsync` / `ApplyHtmlTransformsAsync` (one undoable step).
- Shared by the CSS and HTML kinds, `Preparation/Transforms/ElementTransforms.cs`: `IElementTransformRule`,
  `ElementTransformRuleSet<TRule>`, `ElementTransformRun` (enabled rules, selection counts, numbering),
  `ElementTransformPreview<TRules, TFinding>`, and one `ElementTransformRuleSummary`/`ElementTransformResource` instead
  of a pair per kind. The public types `CssTransformRuleSummary` and `CssTransformResource` of the unpushed #455 commit
  were replaced by these before the first push.
- App: `print-html-rules` opens `Dialogs/Transforms/HtmlRulesDialog`, a third thin subclass of `OrderedRulesDialog`.
  No print command waits for a rule editor any more, so `PrintRibbonPrerequisite.RuleEditor` and the text
  `PrintCommandNeedsRuleEditor` were removed.
- Tests: `tests/BookProof.Tests/CoreSuite.HtmlTransforms.cs` (7 checks) and
  `tests/BookProof.App.Tests/GuiSuite.HtmlRuleEditor.cs` (1 check), each annotated with the #456 criterion it protects.

Decisions a reviewer should know:

- Source integrity: only the start and end tags a change touches are rewritten; attribute quoting, spacing, comments,
  entities and every untouched element stay byte-identical. Renaming keeps ids and all attributes.
- Safety: an operation never creates `script`, `iframe`, `object`, `embed`, `style`, `link`, `meta`, `base`, `form` or
  frame elements, never writes `on*`, `xmlns`, `style` or `srcdoc` attributes, and never points a reference attribute at
  a scheme or protocol-relative address. Inline styles stay the business of the CSS rules.
- Link protection: unwrapping or removing an element (or rewriting its `id`) whose id a link in any content document
  points to is listed as blocked and cannot be accepted; a removal also protects the ids inside it. Links from the
  navigation document or the NCX are **not** read yet (only XHTML content documents are given to the pipeline).
- An element an earlier rule removed or unwrapped is not changed again; a later change of the same element depends on
  the earlier ones and can only be accepted with them.
- The written document is parsed again before it is returned; a result that is not well-formed (for example an
  attribute with an undeclared prefix) is refused whole.

Spec-driven test changes (authorised by #456 itself, which replaces the "waits for #456" state #454/#455 recorded):

- `CoreSuite.PrintRibbons`: `print-html-rules` is asserted to open the rule editor (issue 456) and left the waiting list.
- `GuiSuite.TransformRuleEditor`: the four rule commands are asserted enabled in one loop; no rule command waits.
- `GuiSuite.PrintRibbons`: the Preparation-ribbon example of a waiting command is now `print-compare-changes`.
- Mechanics only, assertions unchanged: Core helpers `BookSnapshots`, `WrittenBody`, `RefusesForeignRuleFiles`; GUI helpers
  `OpenElementRuleEditor`, `CheckNewElementRule`, `EnterRuleField`, `DryRunLists`, `RejectSecondChange`, used by the CSS
  and HTML editor checks (and `BookSnapshots` by one #454 check).

Not done for #456 (remaining acceptance points): the same list as #455 below (import/export buttons, per-rule test,
persistence, the V17 tab strip, screenshots and baselines), plus links from navigation documents in link protection and
moving or reordering elements, which the issue's operation list does not name.

Local verification of the combined #455 UI and #456 tree:

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors.
- Core suite: 543 passed, 0 failed. Rule editor GUI checks (filter `rule`): 18 passed, 0 failed.
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.
- Full GUI suite: see "Full GUI suite runs" at the end of this file.

## 2026-12-05 — #455 CSS transform rules

State: implemented in Core and in the native rule editor; verified locally; **not closed** (no CI run, see above).

What exists:

- Core, `src/BookProof.Core/Preparation/Styles/`: typed operations (`CssStyleOperation`: set, remove, rename property,
  replace value) with a one-line text form; `CssTransformRule`/`CssTransformRuleSet` with deterministic diagnostics;
  `CssTransformPipeline` (dry run, cascade before and after from the book's own stylesheets); `CssTransformPreview` and
  `CssTransformSelection` (accept/reject with dependencies, tag comparison); `CssTransformRuleFile` (kind `css` in the
  shared rules format); `EditingSession.PreviewCssTransformsAsync` / `ApplyCssTransformsAsync` (one undoable step).
- App: `print-css-rules` opens `Dialogs/Transforms/CssRulesDialog`. The text rule editor of #454 and the CSS editor now
  share `OrderedRulesDialog<TRule, TSelection>` (rule list, scope, dry run, accept/reject, compare, Apply); each kind
  only states its own fields and how its changes read. #456 can add the HTML kind the same way.
- Tests: `tests/BookProof.Tests/CoreSuite.CssTransforms.cs` (8 checks) and
  `tests/BookProof.App.Tests/GuiSuite.CssRuleEditor.cs` (1 check), each annotated with the #455 criterion it protects.

Decisions a reviewer should know:

- A rule changes only the `style` attribute of the elements its selector chooses. No stylesheet is edited, so no
  element outside the selection can change. Pseudo-element selectors are refused (they select no element).
- A changed element's style attribute is rewritten in normalized form (`property: value; …`); attributes of untouched
  elements keep their exact text, including malformed ones.
- Values that would load a remote resource or leave the declaration (`url(http…)`, `url(//…)`, `expression(`,
  `@import`, braces, angle brackets, `;`) are refused. Local relative `url(...)` values are allowed.
- The existing edit-conformance policy applies: with a validation profile that forbids inline styles (the default),
  Apply is refused whole with the profile's message, and the rules are kept. This is intended, not a defect; the owner
  may prefer a clearer hint in the editor before Apply (not done).
- Effective values come from AngleSharp's cascade and are shown as it serializes them (colours as `rgba(...)`).

Spec-driven test changes (authorised by #455 itself, which replaces the "waits for #455" state #454 recorded):

- `CoreSuite.PrintRibbons`: `print-css-rules` is asserted to open the rule editor (issue 455) and left the waiting list.
- `GuiSuite.TransformRuleEditor`, `GuiSuite.PrintRibbons`: the waiting example became `print-html-rules` (#456), until
  #456 above removed that wait too.
- Mechanics only, assertions unchanged: shared helpers `SameBooks`, `ShowPreparationRibbon`, `Compares`, and rule editor
  helpers typed to `Window` so both dialogs use them.

Not done for #455 (remaining acceptance points):

- Import/export buttons in the editor (Core supports both kinds of file; the text editor has no buttons either).
- "Test each rule" as a per-rule dry run; today the dry run runs all enabled rules and reports per rule.
- Persisting rules in the project/print profile (`PrintProfiles.WithRules` stores rules, the editors keep theirs in
  the window, as #454 left it).
- The V17 Text/CSS/HTML tab strip inside one panel; today each kind opens from its own ribbon command.
- Screenshots per #399 and approved baselines for the CSS dialog.

Local verification (commit recorded in the git log entry that adds this section):

- `dotnet build BookProof.slnx -c Release`: 0 warnings, 0 errors.
- Core suite: 536 passed, 0 failed (before #456 was added; see the #456 entry for the combined tree).
- `scripts/check_clones.py`: exit 0. `python3 -m unittest discover -s tests/ci`: 85 tests OK.

## Earlier findings

- #577 (pin a document tab) is already implemented by `b55679b`, with its GUI check in `GuiSuite.BookContents.cs`; it
  only needs its evidence recorded and closing by someone with CI evidence.
- #578 (split a document) and #579 (float a document) need more than one view per document: `DocumentViews` and
  `BookPaneViews` keep one editor per side and path. That is a refactor of its own; the label was released.
- #443, #444: this runner's parts landed as `4216094`, `0a2df8c`, `88af440`, `e29e9d9`; the issues were then finished
  by the `runner: opus` runner. #445 was implemented upstream first; this runner's version was discarded.
- A fresh checkout needs `git submodule update --init` (PeachPDF) before `BookProof.Print` builds; `preflight.py` does
  not report a missing submodule.

## Full GUI suite runs

- 2026-12-05, #455 UI tree before #456: stopped by this runner at its time limit after 336 checks, all passed. Not a
  complete run.
- 2026-12-05, commit `8ea386a` (#455 and #456 UI): complete run, 679 GUI checks passed, 0 failed.
- 2026-12-05, commits for #450, #448, #449, #447 and #457: only the print GUI checks were rerun (filter `print`, 12 passed); the changes
  are confined to Core print styles and the print engine.
- 2026-12-05, commit `5aefb14` (#450, #448, #449, #447): complete run, 679 GUI checks passed, 0 failed. Later commits
  (#457, #460): print GUI checks only (12 passed).
- 2026-12-05, commit `aa8b440` (#460 and #458 included): complete run, 679 GUI checks passed, 0 failed. Later commits
  (#461, #459): print GUI checks only (12 passed).
- 2026-12-05, commit `69cc279` (#461 and #459 included): complete run, 679 GUI checks passed, 0 failed. Later commits
  (#462, #469) are Core and print-engine only and were verified with the Core suite.
- 2026-12-05, commit `3f59a5c` (#462, #469 and #446 included): complete run, 679 GUI checks passed, 1 failed: "Generated
  application configuration binding gives every embedded setting to its option", caused by the new `Print` option
  group of #446 and fixed in the next commit (see the #418 entry); that check and the 14 print checks pass there.
- 2026-12-05, commit `f9d4f88` (#418 and #461 output included): complete run, 681 GUI checks passed, 0 failed. The #466
  commit after it was verified with the Core suite and the 42 style GUI checks.
- 2026-12-05, commit `833969a` (#466): complete run, 682 GUI checks passed, 0 failed.
- 2026-12-05, commit `3145f88` (#465): the dashboard check plus the `catalog` (5) and `command` (51) filters, all passed;
  the complete run is the next one recorded here.
- 2026-12-05, commit `2c2a4b0` (#463): complete run, 684 GUI checks passed, 0 failed. Later commits (#471, #463 spine
  move, #440 Core): the new and changed GUI checks only, all passed; Core suite 601 passed.
- 2026-12-05, commit `8c60a4f` (#440 look-up, #467 used sources): complete run, 688 GUI checks passed, 0 failed. The
  later commit (#439 ink, Core only) was verified with the Core suite (603 passed), `tests/ci` (89 OK) and the clone
  check; it changes no App code.
