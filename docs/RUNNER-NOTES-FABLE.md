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

## Earlier entries

The owner archived this file's entries up to commit `2b6cf27` in the tracked issues under #429 and cleared the file
(commit `ec38fbd`). Only work pushed after that is recorded here.

## Closure list for the owner (updated 2026-12-05)

This runner closes nothing: its pushes start no CI run. All five issues below are implemented **in part**; close one
only if the remaining points ("Not done" in its section) are split into their own issues. All commits are on `main`.

| Issue | Commits | Done | Main remainder |
| --- | --- | --- | --- |
| #463 Structure surface | `2c2a4b0`, `ed19c85` | Read-only overview of linked contents, spine and manifest; spine move checked against it. | Editing operations from the overview, a docked pane. |
| #471 Regression | `266c131` | Command matrix, its CI ratchet, the refused-command check. | Most of the audit. |
| #440 Dictionary | `08b2af5`, `5933ff5`, third and fourth slices below | StarDict reader, language-aware look-up, look-up command with dialog and imported dictionaries. | Anchored Reading popup, look-up on click. |
| #467 Research layout | `8c60a4f`, second slice below | Read-only Used sources overview with citing places, search of the records, origin and identifiers of the chosen record, cited text selected on opening. | Docked Research pane, online catalog. |
| #586 Nav/NCX link protection | section below | Ids that the EPUB nav, the NCX and documents outside a stage's scope point to are protected in HTML rules and automation stages, also inside a removed subtree. | Protecting the navigation document's own structure from rules; move/reorder operations (evaluation below). |
| #599 Styles inventory | section below | Inventory reads valid stylesheet drafts; nested conditional rules at their own place with all conditions; navigation into drafts, refused for changed or invalid sources. | Draft-aware effect cascade, author vs user-named review, docked Styles surface, edits through style commands, capture approval. |
| #580 TD-28 flaky GUI checks | section below | Cause per check traced to fixes already on main (`68a6a9d` TD-66/#520, `53233bf` #523); 16 loaded runs of each check, 0 failures. No code change. | Owner decision: close as fixed by those commits, or keep open for CI evidence over more builds. |
| (no issue) Technical debt, epic #200 | `bafa4f0`, `1cbde2d`, `0a5f81f`, `d2a8207` | Four findings fixed without a `TD-NN` issue: one owner for synchronous text-change reactions; shared capture helpers, case-owned studio closing and a named draft step in GUI checks. | Owner may file TD issues after the fact and close them with these commits, or leave them as recorded here. |
| #582 Preflight submodule | section below | Required `submodules` capability: a declared submodule that is absent or empty is reported with `git submodule update --init --recursive`, the build is reported blocked by it, nothing is downloaded. Four regression checks. | Nothing known; closable once CI passes. |
| #558 TD-58 redundant code | `dce3373`, `8612319` | Slice: 98 unused using directives removed (50 src, 48 tests). | Every other inspection of the issue (static qualifiers, name qualifiers, parentheses, casts, default arguments, ...) needs Rider or `jb inspectcode`, which this workspace does not have. Keep open. |
| #439 Ink | `1d9c032`, `93bf7e9`, `be021e0` | Core model; drawing and erasing on Design blocks with pen, pencil, marker and eraser tools. | Ribbon placement, custom color and width, margin canvas, touch/stylus and tablet evidence, orphan list. |

## 2026-12-06 — #558 TD-58 slice: unused using directives; single-view build repair

- `dce3373` (src, 50 directives) and `8612319` (tests, 48 directives): found with IDE0005 in a command-line
  build (`EnforceCodeStyleInBuild`, documentation mode on, severity raised in a temporary, uncommitted
  `.editorconfig` change). Application syntax tokens 933067 -> 932719, test tokens 552888 -> 552562.
  `HeadlessApplication.cs` keeps its directive because the single-view test project compiles that file.
- `75640fd`: while checking the single-view build, `453ca20` (#440 online look-up, already pushed) turned out
  not to compile there: it passed the studio as a `TopLevel`. `IExternalLinks.OpenAsync` now takes a `Visual`.
  The CI single-view and mobile jobs for `453ca20`..`2563687` were most likely red for this reason; not
  checked on GitHub.
- Local evidence: solution and `tests/BookProof.SingleView.Tests` build with 0 warnings; Core suite 604 passed;
  `tests/ci` 93 OK; GUI filter "ictionar" 10 passed.

## 2026-12-06 — #582 Preflight detects an uninitialized submodule

- `scripts/preflight.py`: `declared_submodules()` reads the paths from `.gitmodules` (no working git needed);
  the `submodules` probe reports a path that is absent or empty as misconfigured, with the command to run. The
  `build` probe depends on it, so a build is reported as blocked rather than attempted. The preflight runs no
  fetching command.
- `.agents/capabilities.json`: required baseline capability `submodules` with purpose, request and cost.
- `tests/ci/test_preflight.py`: `SubmodulePreflightTests` runs a copy of the script in a scratch workspace
  (absent directory, empty directory, initialized, no `.gitmodules`) and checks that the fake `git` was never
  asked for anything but its version. The fake-toolchain helpers moved to a shared base class; the existing
  assertions are unchanged.
- Local evidence: `python3 -m unittest discover -s tests/ci` 93 tests OK; the real workspace reports
  `submodules` working (`external/PeachPDF`).

## 2026-12-06 — Technical debt without an issue: text-change subscriptions and capture blocks

Requested by the owner after the feature slices. No `TD-NN` issue was created
(GitHub writes are kept minimal); both findings are recorded here instead.

**`bafa4f0` One owner for synchronous text-change reactions.** Fifteen dialogs
and panels each subscribed to `PropertyChanged`, filtered on
`TextBox.TextProperty` and called their handler, because `TextChanged` is raised
deferred. `StudioControls.WhenTextChanges( this TextBox, Action )` now owns that
contract. Behaviour is unchanged. Application syntax tokens 933264 -> 933049,
nonblank lines 123248 -> 123190, p95 tokens per line 26 unchanged.

**`1cbde2d` Shared capture helpers in GUI checks (test-only, src unchanged).**
Twenty-three checks carried their own copy of the `BOOKPROOF_CAPTURE_DIR` block.
They call `SaveCapture( studio, file )` (as rendered),
`SaveLaidOutCapture( studio, file )` or `SaveCapture( dialog, file )` (after a
layout pass). No assertion, fixture or capture file name changed. Test syntax
tokens 556260 -> 555064, nonblank lines 48678 -> 48580; duplicated test blocks
453 -> 428 (25773 -> 24045 tokens). Seven irregular capture blocks stay as written.

**`0a5f81f` The GUI case closes the studio its check opened (test-only).**
`GuiCase.Dispose` already calls `CloseTestSession` on every tracked
`StudioWindow` straight after the check body; 333 checks repeated the call as
their last statement. Removed only in `Test( name, () => { ... } )` bodies with
exactly one studio and no other close. Mid-check closes, checks with several
studios and 14 places where the removal would have produced a new duplicated
block stay as written. Test syntax tokens 555064 -> 553066, nonblank lines
48580 -> 48247; duplicated test blocks 428 -> 402.

**`d2a8207` `AppendToDraft( studio, path, suffix )` (test-only).** Twelve checks
and `ArrangeCodeDraft` opened a revision source and appended to its draft in two
copied statements. Test syntax tokens 553066 -> 552888, lines 48247 -> 48241;
duplicated test blocks 402 -> 394.

Local evidence: build 0 warnings; clone check exit 0; five of the touched checks
run with a capture directory passed and wrote their PNG files. A full GUI run on
the final tree is listed under "Full GUI suite runs" once it completes.

## 2026-12-06 — #580 TD-28: four GUI checks that failed intermittently under load

- Labelled `runner: fable`. No code or test was changed for this issue.
- Finding: the failures were reported on 2026-12-03; two fixes landed on main on 2026-12-04 that remove the causes.
  - `68a6a9d` (TD-66, #520): automatic synchronization, which starts an interval after a caret or text change,
    wrote its result to the global status and could replace the message of a command that had just finished.
  - `53233bf` (#523, TD-67): a late layout pass reported the revealed Code viewport as the reader's own scroll and
    replaced the caret as the synchronization leader.
- Cause per check:
  1. "Source structural commands retain reverse selections native Undo and unrelated drafts": it moves the caret and
     then asserts the command's status ("selection changed", "invalid"); the automatic synchronization the caret
     started could overwrite that status. Removed by `68a6a9d`.
  2. "Previous Next change shortcuts cross files and scopes respect filters and never edit Code": the recorded failure
     text is the synchronization result itself in place of "Last visible change". Removed by `68a6a9d`. The command
     already awaits the change navigation it starts (`MoveLiveChangeAsync` awaits `SelectedChangeTask`).
  3. "Manual synchronization aligns across resources only on demand and preserves leader focus": the stale viewport
     reading replaced the caret target of the manual synchronization, as the message of `53233bf` states.
  4. "Table commands protect Original invalid drafts and profile restrictions and discard changed dialog contexts":
     named in the message of `68a6a9d` as failing intermittently for the status overwrite.
- Evidence: each check run alone 16 times while three other copies and a complete GUI run loaded the machine:
  16/16 passed for all four. The complete local runs recorded below since 2026-12-05 (684 to 689 checks) had no
  failure of these checks. The cause attribution for checks 1 and 3 is from reading the test and the fix, not from
  reproducing the failure with the fix reverted.
- The issue asked for explicit waits; the fixes instead made the product's behaviour independent of the timing, so
  no wait was added and no check was skipped or weakened.

## 2026-12-06 — #599 Draft-aware class inventory and exact nested rule places

- Labelled `runner: fable`; follow-up to #466.
- `StyleInventory.Read`: the source provider is now asked for stylesheets too, so rules and places come from a valid
  stylesheet draft. Rules are located in written order with one cursor; a rule inside conditional groups stands at
  its own selector and states every condition around it, outermost first (`CssRules.SelectorPlace`, `LineAt` shared
  with `CssRules.Located`).
- App: the inventory command reads live stylesheet drafts and opens a rule inside a draft. A place is refused when
  the resource reads differently than when it was listed, or when its draft is invalid (before: any stylesheet with
  a draft was refused, and an invalid document draft was not checked).
- Test changes with provenance: the #466 Core check expected a nested rule at its group's condition line (5); #599
  requires the exact place, so it now expects line 6 and the offset of the nested selector. Two #466 fixtures passed
  a source provider that threw for stylesheets; they now answer null there, assertions unchanged.
- New: Core checks for nested groups and a stylesheet draft; GUI test "The class inventory reads stylesheet drafts,
  opens a nested rule in the draft and does not navigate a changed or invalid source" (two CSS drafts, changed
  draft, invalid XHTML draft, history and bytes unchanged).
- Local evidence: Core suite 604 passed; GUI filter "class inventory" 2 passed; clones 0; tests/ci 89 OK.
- Not done: `StyleInventory.Effect` still computes the cascade from committed stylesheets (documents follow drafts);
  author vs user-named distinction review; docked Styles surface; edits through the style commands; no new capture.

## 2026-12-06 — #586 Protect navigation and NCX references in DOM transforms (Core)

- Labelled `runner: fable`; follow-up to #456.
- Finding: the EPUB navigation document was already read (it is an auxiliary content document of the Revision), so
  its nested links were protected; the NCX was not read at all, and an automation stage with a scope ignored links
  from documents outside that scope.
- `HtmlTransformPipeline.Preview/Run` take `references`: sources that are never changed but whose `href`,
  `xlink:href` and NCX `content@src` references are honoured. The session passes the Revision's `.ncx` resources;
  an automation HTML stage passes the documents outside its scope and the NCX. Percent-encoded fragments and ids
  inside a removed subtree are covered. The NCX stays byte-identical.
- Test: `CoreSuite.HtmlTransforms` "An id that the navigation document, the NCX or a document outside the scope
  points to cannot be taken away, also inside a removed subtree" (nested nav entry, nested navPoint, pageTarget,
  cross-document link, scoped stage, session with a real NCX resource, and the negative case without the NCX).
- Local evidence: Core suite 604 passed; clones 0; tests/ci 89 OK. No App code changed; the existing dialog already
  shows a blocked change with its target and the referring file.
- Evaluation of move/reorder (asked by the issue, not implemented): both need a destination selector and a position,
  change two places of one document at once, and must re-anchor ids, notes and reading positions (#185/#421). They do
  not fit the present one-element edit model; they should be a separate operation kind with its own preview rows, as
  a separate issue under #429.
- Not done: rules still run over the navigation document itself like over any content document (an `ol` rule can
  restructure it); excluding or guarding it is an open decision for the owner.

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

### #439 second slice — drawing and erasing on Design blocks (App)

State: implemented and verified locally; **not closed** (no CI run; the points below remain).

- `DesignDocument.BlockSourceRange` (Core) gives the source range a stroke is anchored to.
- `Documents/Guides/InkMark.cs` and `DesignTextBlock.Strokes`: strokes are drawn in the block's own box from their
  normalized points, the marker translucent behind the text, pen and pencil over it (pencil thinner at light
  pressure); width follows the view zoom. While a tool is on the whole box takes pointer input (`TakesInk`), so a
  stroke can start beside or below the letters.
- `Studio/Ink/StudioWindow.Ink.cs`: commands `ink-pen`, `ink-pencil`, `ink-marker`, `ink-eraser` toggle the mode (the
  same command again turns it off). While a mode is on, a drag on a Design block draws one stroke with the tool's
  preset (pressure from pen or touch, full pressure from a mouse) and selects or edits nothing; the eraser removes the
  whole stroke drawn last under the pointer. Each is one Undo step through `EditingSession.ChangeInk`. Orphaned
  strokes are kept in the project and not drawn.
- The Annotations panel offers the four tools as icon buttons and shows the active one pressed (capture
  `reading-ink-tools.png` inspected; pen and pencil share the same icon and differ by tooltip only).
- GUI check `GuiSuite.ReadingInk.cs` with real headless pointer input: no ink without a tool, pen and marker drags,
  per-block rendering, eraser miss and hit, undo, save and reopen, orphan after a rewritten block, book bytes unchanged.
  Capture `reading-ink.png` inspected: blue pen line under the first paragraph, yellow marker behind the second.
- Test helper `RewriteDraft` replaces three copies of open-and-replace in the GUI suite; the clone allowlist shrank.

Not done from #439:

- Ribbon placement of the tools (they are in the Annotations panel and command search), distinct pen and pencil
  icons, custom color and width, brush presets the user can edit.
- Ink in the margin between blocks or outside a block's box (points are clipped to the block's reach when stored, and
  drawing outside the block's bounds is not shown), ink on images and in paged or PDF views.
- Touch and stylus evidence on a real device, pressure curves, palm rejection, draw versus scroll on touch.
- A list of orphaned strokes with a way to remove them; rotation.
- Turning a tool on while a paragraph is being edited does not close that editor.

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

### #467 second slice — catalog search and record details (2026-12-06)

- `ReferenceUsage.Matching( filter )` (Core) narrows the records by creators, title, date, container, edition,
  DOI/ISBN/ISSN and key, case-insensitively; an empty filter matches all.
- The dialog has a search field (`ReferenceUsageFilter`) and a details line (`ReferenceUsageDetails`) with the
  chosen record's kind, container, identifiers, language and import origin. Still read-only.
- Local evidence: Core suite 603 passed; GUI filter "Used sources" 1 passed; capture `reference-usage-dialog.png`
  inspected (search field, origin line, both lists); clones 0; tests/ci 89 OK.
- Not done: docked Research pane, selecting the exact cited text after opening, online catalog search.

### #467 third slice — exact cited text selected on opening (2026-12-06)

- `CitationAnchors.SourceRange( revision, anchor )` (Core) gives the source range of a resolved citation: the cited
  text itself (the right one of several equal texts), or the whole anchor element when markup or an entity splits it.
- "Go to citation" now opens the place in Code with that range selected, like annotations and accessibility findings.
- Local evidence: Core suite 603 passed; GUI filter "Used sources" 1 passed; clones 0; tests/ci 89 OK.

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

### #440 third slice — ribbon and context-menu placement (2026-12-06)

- `dictionary-lookup` is the first entry of the Review ribbon's Dictionaries menu and an entry of the Design text
  menu beside the language command, so the clicked word is looked up without the command search.
- Local evidence: GUI filter "Design text menu" 1 passed (the #367 check now also requires the look-up entry);
  clones 0. Not done: Reading popup, online look-up.

### #440 fourth slice — explicit online look-up (2026-12-06)

- `OnlineLexicalLookup.Address( word, language )` (Core) builds the word's Wiktionary page in the edition of its
  language (escaped word; default edition for an unusable tag; null without a word). Building it sends nothing.
- The dialog's "Open in Wiktionary" button is the only thing that opens it, through the new `IExternalLinks` service
  (`ExternalLinks` uses the system launcher; the suite records addresses with `ScriptedLinks`). The look-up reopens
  on the same word and the status says whether the browser opened.
- Local evidence: Core suite 603 passed; GUI filter "Looking a word up" 1 passed (no address opened by ordinary
  look-ups, exactly one per explicit request, failure stated); capture `dictionary-lookup-dialog.png` inspected;
  clones 0; tests/ci 89 OK. The real system launcher was not exercised (headless container).
- Not done: anchored Reading popup, look-up on click.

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

## Full GUI suite runs

- 2026-12-05, commit `2c2a4b0` (#463): complete run, 684 GUI checks passed, 0 failed. Later commits (#471, #463 spine
  move, #440 Core): the new and changed GUI checks only, all passed; Core suite 601 passed.
- 2026-12-05, commit `8c60a4f` (#440 look-up, #467 used sources): complete run, 688 GUI checks passed, 0 failed. The
  later commit (#439 ink, Core only) was verified with the Core suite (603 passed), `tests/ci` (89 OK) and the clone
  check; it changes no App code.
- 2026-12-06, commit `6abbf4b` (#439 ink on Design blocks and in the Annotations panel, #467 search and details):
  complete run, 689 GUI checks passed, 0 failed. `adc85d5` (#440 placement): GUI filter "ibbon" 45 passed and
  "Design text menu" 1 passed.
- 2026-12-06, commit `aaccee7` (#440 placement, #467 cited text selected): complete run, 689 GUI checks passed,
  0 failed. `453ca20` (#440 online look-up): GUI filter "ictionar" 10 passed; Core suite 603 passed.
- 2026-12-06, commit `453ca20` (#440 online look-up): complete run, 689 GUI checks passed, 0 failed.
- 2026-12-06, commit `5ab1c3a` (#586 Core protection, #599 draft-aware inventory): complete run, 690 GUI checks
  passed, 0 failed; Core suite 604 passed.
- 2026-12-06, tree of `d2a8207` (technical-debt test refactors `1cbde2d`, `0a5f81f`, `d2a8207` and `bafa4f0`): run not complete when the session stopped,
  534 GUI checks passed, 0 failed at the time of writing. Later commits (`a896798`, `75640fd`, `dce3373`,
  `8612319`) have no full GUI run; only the filters named in their sections.
