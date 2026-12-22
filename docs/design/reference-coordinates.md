# Reference schemes and textual coordinates

Issue [#606](https://github.com/VasoliChatGPTOrg/BookProof/issues/606) under the scholarly reference epic
[#605](https://github.com/VasoliChatGPTOrg/BookProof/issues/605) and the vision
[#428](https://github.com/VasoliChatGPTOrg/BookProof/issues/428). This is the shared model that capture and verification
(#607), navigation and export (#608) and edition comparison (#609) build on. Core owns persistence and history. The optional
`BookProof.References` package owns scan capture, lookup, quotation, marker export and comparison (#659).
Disabling the package keeps the stored coordinates, provenance and confirmed correspondences intact.

`ReviewProject.References` holds a `ReferenceSystemLibrary` (`Core/References/Coordinates`): works, sources, reference
schemes and the coordinates that place the schemes' labels in the revision. It reuses the stable anchors of the citation
model ([#383](citation-model.md)) and is otherwise independent of the citation library.

## Model

- **Work** (`ReferenceWork`): what is cited independently of any edition, such as the *Critique of Pure Reason* or the
  *Republic*. Optional `Identifiers` are portable names of the same work elsewhere, for example a Canonical Text Services
  URN; BookProof stores them and never resolves them.
- **Source** (`ReferenceSource`): one edition, printing, manuscript or translation of a work: Kant's 1781 and 1787
  editions, a modern edition, the printed book an EPUB digitizes. `Edition`, `Date` and an optional `Record` that names the
  same source in the citation library (provider/library/item key) identify it. A record missing from the citation library
  does not invalidate the source.
- **Scheme** (`ReferenceScheme`): a named system of structured labels for one work, with a stable `Id` and a `Revision`
  that counts changes of its definition. A scheme that names a `Source` is that edition's own system (Kant's A and B
  pagination, a printed edition's page labels); a scheme without a source is canonical for every edition of the work
  (Stephanus, Bekker, a versification). An edition with another versification is another scheme, never a reinterpretation
  of the same labels.
- **Levels** (`ReferenceLevel`): the ordered parts of a label, each with a name, a kind and the literal prefix written
  before its value. `Number` is a decimal number without leading zero, ordered by value; `Enumeration` is one of the
  level's listed values, ordered as listed; `Text` is free text such as a printed page label (xii, 47a), whose different
  values have no order. A scheme has one to eight levels.
- **Label** (`ReferenceLabel`): the values of a label from the outermost level, without prefixes. A label may stop after
  any level: Stephanus 514 is a page and contains 514a. Values are NFC text; reading a label normalizes it to NFC, and a
  library that stores another form is refused, so equal labels are equal strings.
- **Locator** (`ReferenceLocator`): a point or a range in one scheme, independent of any document position. A range's
  end has the depth of its start, differs from it and does not precede it when the two can be ordered.
- **Coordinate** (`ReferenceCoordinate`): a labelled unit of one scheme in the revision text, with its own GUID.
  `Anchor` is a #383 `CitationAnchor` (resource path, element ID, the unit's first characters and their UTF-16 offset in
  the element's text). Without `End` the coordinate is a milestone: the unit starts at the anchor and runs to the next
  coordinate of the same scheme in reading order, as page breaks and TEI milestones do. With `End`, which anchors the
  unit's last characters, it is an explicit range. A coordinate without an anchor records a label known to exist whose
  place is not known yet. `Alternatives` are other readings of an uncertain label (an OCR marker that reads A51 or A57).
  `Side` (#609) names the project text the anchors belong to: the revision (the default, and the only side before version 3) or the
  read-only original, whose coordinates are anchored without changing a byte of it.

Several schemes coexist without knowing each other: the same passage carries A19, B33 and the page of the edition being
digitized as three coordinates with the same anchor, while a passage only in the first edition has only an A coordinate.
Boundaries of different schemes need not coincide, and a coordinate is not a paragraph, heading or page break of another
scheme.

### Writing and reading labels

`Format` writes each level's prefix and value: `A51`, `514a`, `1094a1`, `Јн 1:14`. `Parse` reads the same form. A range is
two labels separated by an en dash (a hyphen is also read); `Format` leaves out of the end the levels it shares with the
start, as scholars write ranges (`A51–53`, `514a–c`, `1094a1–b3`, `Јн 1:14–18`, `Јн 1:14–2:3`), and writes the full end
when the short form would read back differently. Reading tries the deepest abbreviation first, then the full label, and
accepts only an end of the start's depth, which makes `1094a1–5` the line range it means. A free-text level cannot contain
the en dash, so `xii–xv` is a range of source pages. A scheme definition is refused when its labels could not be read back
unambiguously: duplicate level names or enumeration values, a number directly followed by a number, free text not followed
by a prefix that ends it, or a non-NFC prefix.

The motivating systems are fixtures, not built-in schemas:

| System | Scheme definition |
|---|---|
| Kant A / B | two schemes of the 1781 and 1787 sources; one `Number` level with prefix `A` or `B` |
| Source edition pages | scheme of that source; one `Text` level |
| Plato, Stephanus | canonical; `Number` page, `Enumeration` section a–e |
| Aristotle, Bekker | canonical; `Number` page, `Enumeration` column a/b, `Number` line |
| Bible | canonical per versification; `Enumeration` book, `Number` chapter after a space, `Number` verse after a colon |
| Aquinas (user-defined) | `Enumeration` part I, I-II, II-II, III after `ST `, question after ` q. `, article after ` a. ` |

### States and lookup

`ReferenceSystemLibrary.Resolve` places every coordinate in the revision through `CitationAnchors.Resolve` and reports,
without changing the book or the library:

- `Resolved`, `Unplaced` (no anchor), `Missing` (the element ID is in no spine document), `TextChanged` (the anchored text
  was edited away) or `Ambiguous` (the ID or text occurs more than once); a range takes the state of its first anchor that
  does not resolve;
- `Duplicate` when another coordinate of the same scheme has the same label (a repeated page number in a source, a copied
  marker);
- `Uncertain` when the coordinate has alternative readings.

`Find( locator )` returns every coordinate whose label or alternative lies in the locator: a label matches itself and its
subdivisions, a range everything from its start to its end. More than one result is reported, never narrowed to one; a
range of free-text labels matches only its bounds, since such labels have no order of their own (#608 orders them by their
places in the text).

## Editing, history and structure

`EditingSession.ChangeReferences( expected, updated )` is the one entry point. It refuses a stale snapshot, an invalid
library, and a new or moved anchor that targets a document with a pending draft or does not resolve exactly where it is
saved. It is one Undo step that keeps pending drafts; an identical replacement records nothing. Rename and split
transactions move the start and end anchors with the same relocation as citations (`CitationAnchors.Relocation`) and Undo
restores them. Content moved into another document by hand is found by the anchor's unique element ID, as for citations,
until a command records the new path. Replacing or removing the revision keeps works, sources, schemes and labels but
unplaces every coordinate: the anchors described the previous text and are not reinterpreted.

## Persistence

The library is stored in the project archive (and therefore in the recovery copy) as `references.json`, written with a
source-generated `System.Text.Json` context: camelCase members, enums as names, indented, null members left out, arrays in
library order. The same library always writes the same bytes. Format version 1 is the first (#606); version 2 (#607) adds the
optional `provenance` member of a coordinate; version 3 (#609) adds the `side` of every coordinate and the `correspondences`;
version 4 (#686) adds the optional `identifier` of a source. A version 3 entry is read as version 4 without identifiers, and a version 1,
2 or 3 entry that writes an `identifier` is refused as invalid rather than adopted.
Version 5 (#686) adds the optional `region` of a provenance: the scan rectangle of a label as `left`, `top`, `width` and `height`,
fractions of the page. A version 4 entry is read as version 5 without rectangles, an earlier entry that writes a `region` is refused,
and so is a rectangle that is empty, reaches outside the page or stands in a provenance without a physical page.
A version 1 or 2 entry is read as version 3, every coordinate on the revision (the only text an anchor could name then) and no
correspondence, and written as version 3; a version 1 entry with a `provenance` member, and a version 1 or 2 entry with a `side` or
`correspondences` member, is refused as invalid rather than adopted. `schemaVersion` is read first,
so a newer format fails loading with a localized message naming both versions instead of being reported as malformed. A
malformed entry, an unknown or duplicate member and an invalid library also fail loading with a localized error; nothing is
dropped or repaired.

Migration: a project without the entry, which includes every project written before #606, opens with an empty library,
and a project whose library is empty writes no entry, so its archive keeps its earlier layout. An earlier BookProof keeps an
unknown entry as an unconsumed attachment and writes it back unchanged, so opening a project there loses nothing, but it
does not relocate anchors after a rename or split; a later reopen finds them by their unique element ID or reports them.
A future format change raises the version and adds a reader for the previous one.

## Design decisions and portability trade-offs

- **A separate library, not citation library version 2.** Coordinates describe the text, citations describe sources cited
  by the text; keeping both in one record would raise the citation schema for every project and make each change of one
  invalidate history and stale checks of the other. Both share the anchor type, its resolution and relocation, history,
  the draft rule and the archive. The cost is a second snapshot kind and a second archive entry.
- **Its own archive entry, not a manifest member.** It is read and written by its own source-generated context without
  depending on the reflection-based project manifest, its size does not affect manifest parsing, and older readers retain
  it byte for byte. The trade-off is one more documented entry name.
- **Reused #383 anchors instead of new markup or EPUB CFI.** Anchoring by element ID, quoted text and offset changes no
  XHTML byte, works under any validation profile and survives edits that move or shift text; an edited quote becomes
  `TextChanged` rather than a silently wrong place. CFI paths break under ordinary structural edits. Milestone elements in
  the XHTML (`epub:type="pagebreak"`, TEI-like milestones) are readable by other tools but alter the book and can carry
  only one standard page list; whether and how to write them is an export decision for #608. Quote anchors need an element
  ID; a capture command (#607) can assign one in the same Undo step, as `LinkExistingCitationAsync` does for citations.
- **Structured labels with declared levels instead of free strings or regular expressions.** Ordering, containment,
  ranges and abbreviated ends follow from the definition, so a new author's scheme needs no application code. TEI
  `refsDecl` patterns and CTS passage components map onto levels and prefixes, but neither is required; CTS URNs remain
  optional identifiers. Systems that cannot be described as prefixed levels (for example labels whose order is not the
  order of their parts) use a `Text` level and rely on document order.
- **Milestones by default, explicit ranges when known.** Page and section markers in printed sources are points; deriving
  their extent from the next marker avoids storing information the source does not give. An explicit end records a known
  extent, such as a verse whose end is marked.
- **Explicit uncertainty instead of repair.** Unplaced, duplicate, ambiguous and uncertain coordinates are valid data and
  are reported; a library with a dangling identity or an unreadable label is refused as a whole.
- **No mandatory external service.** Everything is stored in the project and works offline; no identifier is resolved.
- **Project-only.** Like citation metadata, the library is not written into an exported EPUB, which reads as before. #608 added a
  separate, explicit export with visible labels, the standard page list for at most one source pagination and two documented data
  attributes (see *Export decision*).

## Capture and verification against a scan (#607)

Issue [#607](https://github.com/VasoliChatGPTOrg/BookProof/issues/607) captures coordinates from a scanned edition and records
where each label comes from. It reuses the scan's PDFium text layer (`PdfTextLayer`, read for #224 synchronization), the scan
identity of the PDF rectangles and verifications (#189: the SHA-256 of the exact bytes) and the #383 anchors; the scan bytes are only
read.

- **Provenance** (`ReferenceProvenance`, optional on a coordinate): `Certainty` is `Observed` (read from the text layer or OCR, not
  confirmed), `Inferred` (derived from neighbouring observed labels, never read) or `Verified` (confirmed, corrected or assigned by a
  person). `Source` names the edition the evidence was read in, which may differ from the scheme's own source (A markers in the
  margin of a modern edition). `Scan` and `PdfPage` give the exact scan and its physical page; `PrintedPage` the page number printed
  on that page as read, kept apart from the physical page and absent when none was read; `Evidence` the exact text read (`A 34l`),
  retained after a correction. `Misread` compares the evidence with the label; `ScanOf` tells evidence of the loaded scan from that
  of a replaced or removed scan, which is kept and reported, not reinterpreted. A coordinate without provenance (defined before
  #607 or by another tool) is reported as such.
- **Reading** (`ScanMarkerReader`): a scheme whose first level has a prefix (Kant A/B) is read inline wherever the prefix starts a
  word, allowing one space after the prefix and the common OCR confusions in numbers (`l`, `I`, `|` for 1; `O` for 0; `S` for 5 or 8;
  `B` for 8 or 3; and others); a value needs one real digit, so prose after A or B is not a marker. A single unprefixed level is the
  page number printed as the first or last line or as the outer number of a running head; a header and footer that print different
  numbers keep both readings, a footnote line is not a page number. Readings with several digits stay `Alternatives`; the one that
  alone lies between the nearest certain markers before and after it is put first. A page that prints no number gets an `Inferred`
  label only between two certain decimal numbers that advance exactly as the physical pages do; a plate, a missing page or any
  other nonconsecutive gap stays without a label. Unprefixed multi-level schemes (Stephanus 514a) cannot be told apart from
  ordinary numbers and are assigned by hand.
- **Placement** (`ScanMarkerPlacements`): a marker is anchored by the first six words after it (at least three; markers directly
  following it, such as B33 after A19, are skipped), matched in order ignoring case, punctuation and line breaks in the innermost
  elements with an ID. Text that is not found, occurs more than once or lies in no named element leaves the coordinate unplaced
  and the reason is reported; capture does not add IDs. An import reads the revision once (`ScanMarkerIndex`, #686): each document's
  text, body text and named elements with their named ancestors, so a document without the words is skipped and the innermost named
  elements are found without comparing every pair. The index counts the texts it holds (`TextsIndexed`) and the texts a marker's words
  were tried against (`TextsCompared`): a marker costs one comparison per document and one per named element of the document that
  holds its words, so a book twice as long adds only its documents to a marker's work.
- **Import** (`ReferenceCapture.Import`): each marker becomes a coordinate with its provenance unless a coordinate already records
  the same scan page and evidence (`AlreadyCaptured`), or a coordinate of the scheme already stands at the same place: with the same
  reading it is `Confirmed` (as after a replacement scan of the same edition), with another it is a `Conflict` left for a person;
  nothing is overwritten. An import of many markers is one `ChangeReferences` step.
- **Verification and correction**: `Verify` makes a coordinate verified and dismisses its alternatives; `Correct` replaces its label
  with one the scheme accepts and makes it verified; `Assign` adds a verified label by hand on a scan page, unplaced or at an anchor.
  Each is one Undo step through `ChangeReferences`; the evidence that was read always stays.
- **Caret and page markers (#686)**: `ReferenceCaretAnchors.At` anchors a place of a committed source (the editor caret) by the first
  words of the visible text after it in the innermost element with an ID, at their offset in that element's text; a caret inside a tag,
  without following text, outside named elements or in a repeated ID is reported, and a pending draft is refused. `ReferenceBookMarkers
  .Capture` turns the page-break markers and page-list targets a book already carries (#435 `SourcePages`) into observed coordinates of
  a chosen scheme on the revision or the original, anchored after each marker, with the label as written as evidence; it adds nothing
  twice, confirms or reports a conflict at an occupied place, keeps unplaceable pages unplaced and reports labels the scheme cannot read.
  The same capture reads the reference markers an export wrote back into coordinates (below, "Reading the markers back").
  `SourceCoordinateWorkbench.AssignAtCaret` (either side, on the shown scan page) and `ImportPageMarkersAsync` commit them as one Undo
  step. The dialog offers both: the host gives the workbench the caret of the active document as its editor shows it when the command
  runs (`ReferenceCaret`, Code or Design, either side), "Add at the caret" adds the written label there, and one import button for each
  side whose text is loaded (`TextSides`) captures that side's page markers. Without a caret the status says where to place it. The
  list shows the revision's labels and then the original's, marked "in the original", and "Show in scan and text" reveals a label in
  the text of its own side.
- **GUI**: the `source-coordinates` command (command search, a revision with a loaded scan) opens the Source coordinates dialog. It
  defines a scheme for the scan's edition (a prefix such as A or B, or no prefix for printed page numbers), imports the chosen
  scheme's markers off the UI thread, lists each coordinate with its certainty, other readings, PDF and printed page, misread
  evidence and place, verifies, corrects and adds labels (on the scan page shown or at the editor caret), captures the page markers
  the books carry, and opens a coordinate on its scan page with its anchored text selected in Code.


### OCR for image-only scans (#686)

The owner chose Tesseract (2026-12-18). `TesseractOcr` runs the `tesseract` command-line program found only in a system location
(`/usr/bin`, `/usr/local/bin`, `/opt/homebrew/bin`, or `Program Files\Tesseract-OCR` on Windows; never through PATH) with the page image on
standard input and hOCR on standard output, under a two-minute limit per page. `HocrReader` reads the hOCR without resolving its DTD into
the page text and every word with its box as fractions of the page image and its confidence: the scan rectangle evidence of an image-only
page. `ScanOcrFallback.CompleteAsync` reads only pages without a text layer and lists the pages it could not read; a page with text keeps
it. `SourceCoordinateWorkbench.Ocr` gives scan import the engine, a page renderer and the Tesseract languages (`deu+lat`); its status says
how many pages OCR read, and without Tesseract an image-only scan is refused with that reason.

The host gives every source coordinates dialog that source: the engine the References module registers (`IScanOcr`, the installed
Tesseract), `PdfRasterizer.PageImage` as the renderer (the scan's own bytes, one page as PNG at `ScanOcrFallback.PageImageDpi`, off the UI
thread; a page PDFium cannot render is null and is listed as unread) and `ScanOcrFallback.LanguagesFor` of the revision's declared
language as the languages to start from (`de` → `deu`, `sr` → `srp+srp_latn`, `sr-Latn` → `srp_latn`, `zh-TW` → `chi_tra`; nothing for
a tag that names no language). The dialog shows the language field only while import would read a page by OCR
(`SourceCoordinateWorkbench.ReadsByOcr`: the engine can run and a page has no text). What the reader writes there is what the pages
are read in: a list that is not Tesseract codes refuses the import before anything is read, and an empty field leaves those pages
unread, which the status states next to what the text layer gave.

A language without trained data is named before any page is read. Tesseract reads on in the languages it could load when another of the
list is missing (`-l deu+xyz` reads in German and only writes the failure to its error output), so the reader would otherwise only see
worse text. `IScanOcr.InstalledLanguagesAsync` states the engine's languages (`tesseract --list-langs`, read by
`TesseractOcr.ListedLanguages`; null when the engine cannot say, which refuses nothing), `ScanOcrFallback.MissingLanguages` gives the
ones of the request that are not among them, and the import is refused with their names and changes nothing; the reader installs the
data, changes the list or clears it. Where Tesseract is installed, a test runs the real program: it lists its languages and reads a
fixture page image from standard input into words with their boxes. The CI job of the References module installs Tesseract with
English and German data for that test (`module.yml`); the test is skipped wherever the program is absent, including the integration jobs.

### Scan rectangle evidence (#686)

A label read from a scan records where it stands on the page. `ScanMarkerRegions.Locate` gives each marker of a page OCR read the
rectangle of its evidence: the boxes of the words the exact text read stands in, joined, as fractions of the page to four decimals
(`ReferenceScanRegion`). It is recorded only when that text stands at exactly one place on the page, bounded by characters that are
neither letters nor digits; evidence that is repeated or not found gets no rectangle rather than a guessed one, and an inferred label
has no evidence to locate. Import copies the rectangle into the label's provenance (`ReferenceProvenance.Region`, stored from
version 5), where a correction keeps it with the evidence.

A page with a text layer of its own has no word boxes; its labels are measured in the scan itself. `ScanMarkerRegions.LocateInTextAsync`
finds, under the same rule of one place, where the evidence of a marker without a rectangle starts in its page's own text and asks the
workbench's `TextRegions` (`ScanTextMeasure`: the page, the start and the text of each run) for the rectangle; a run the reader does
not measure, or an answer that is not one rectangle for each run, records nothing, and without a reader such labels have no
rectangle. The application gives `PdfTextReader.Rectangles`, which opens the scan's own bytes once and joins PDFium's character boxes
of the run, skipping the spaces between words. It first checks that the page's text holds the run at that start and answers nothing
when it does not, when a character up to the run's end lies outside the Basic Multilingual Plane (PDFium then counts text and
characters differently), when a character has no box, or when the run lies outside the displayed page. The corners are mapped the way
PDFium renders the page, so a rotated or cropped page is measured as it is shown, exact to a ten-thousandth of the page.

The dialog's row of such a label says that its rectangle is recorded. Showing the label opens its scan page with the rectangle marked:
`SourceCoordinateWorkbench.ShowAsync` gives the page and the rectangle to the host, and `PdfPagePresenter.ShowLabelEvidenceAsync`
draws it on the single-page scan image as a dashed outline just outside the words, described in the image's help text. The mark is
only shown: it is no Undo step, it does not touch the manual reference rectangle of #189 or the scan bytes, and it goes when another
page or scan is displayed. The continuous scan view and the inspector preview do not draw it. Not yet covered: drawing or correcting
a rectangle by hand, bringing the rectangle into view when the page is zoomed in, and measuring labels that were imported before their
scan's reader could (importing the scan again leaves a label that is already captured as it is).

## Navigation and export (#608)

Issue [#608](https://github.com/VasoliChatGPTOrg/BookProof/issues/608) finds locators in the revision, cites selections by them and
writes them into an exported EPUB (`BookProof.References/Coordinates/Navigation`). Nothing here changes the revision or the library.

- **Three numberings, kept apart.** *Source pages* are the page-break markers and page list a book already carries (#435,
  `SourcePages`): the pagination of the printed book an EPUB reproduces. *Canonical references* are the coordinates of this library.
  *Generated print page numbers* are the labels a print profile gives the pages BookProof lays out (#590, `PrintPageNumbering`). A
  locator never reads either of the others: `ReferenceMap` is built from the committed revision source and the library alone, so
  reflow, fonts, zoom, the reading view, the reading position and the print profile cannot change it, and the status bar shows the
  three side by side.
- **Places and extents** (`ReferenceMap`): a placed coordinate's start is a `ReferencePlace` (spine index, path, offset in the
  committed XHTML source), found through the #383 anchor (`CitationAnchors.SourcePlace`, which reads each document once); when the
  anchored text is not written in the source as it reads (an entity or markup inside it), the whole element is the place and the
  extent is marked inexact. A milestone runs to the next coordinate of its scheme in reading order, across documents, and the last
  one to the end of the book; an explicit end anchor ends a range, which leaves a gap before the next coordinate (an A-only passage
  after a B range has no B locator). Free-text labels are thereby ordered by their places, as #606 deferred.
- **Lookup** (`ReferenceNavigation.Search`, `ReferenceMap.Locate`): the text is read by every scheme that accepts it (A51 by the A
  pagination, a free-text page label by every page scheme) or by the chosen one, and each answers `Found` (with the span from the first
  match to the end of the last), `Ambiguous` (a matched label, or a range bound, is a duplicate or has other readings: every place is
  offered and none chosen), `Incomplete` (a range bound has no placed coordinate), `Unresolved` (only unplaced or lost coordinates
  have the label) or `Missing`.
- **Quotation** (`ReferenceNavigation.Quote`): the selected text as it reads (markup left out, character references decoded, white
  space collapsed), with, per chosen scheme, the label of the coordinate holding its first character and that of the one holding its
  last, as a range at their shared depth (A19–20, 514a–b). A repeated or uncertain label is cited but flagged; a scheme with no
  coordinate before the selection, or a gap, is reported, never invented. A selection inside a tag, outside the reading order or in a
  pending draft (whose offsets are not those of the committed text) is refused. The application writes it as `“text” (A19; B33)`
  through a localized template.

### Export decision

The library stays project-only: Export EPUB writes the book as before. A separate, explicit export (`ReferenceExport.ExportAsync`,
"Export EPUB with references") writes a copy for one chosen scheme; the revision, the project, Undo history and drafts are untouched.
Standards assessed:

| Representation | Standard | Used for |
|---|---|---|
| `epub:type="pagebreak"` with `role="doc-pagebreak"` and the label as `aria-label` | EPUB 3 Structural Semantics, DPUB-ARIA 1.0 | the markers of a scheme that is one source edition's pagination, when the page list is written |
| `<nav epub:type="page-list">` linking to those markers | EPUB 3 navigation document | the same scheme; written through the existing `PageList` writer |
| `pageBreakSource` (or the older `dc:source` refined by `source-of pagination`) | EPUB Accessibility 1.1 / Page Source Identification (W3C CG report) | `a11y:pageBreakSource`, written with the page list when the scheme's source states an identifier (#686, below); `dc:source` is not written |
| visible bracketed text before the passage (`[A51]`) | none needed: plain readable XHTML | every exported marker |
| `data-reference-scheme`, `data-reference-label` | HTML custom data attributes, ignored by other readers | reading the markers back into BookProof; not interoperable metadata |

- EPUB has one page list, and its page breaks mean the pagination of one source. Only a scheme that names a source edition (Kant A,
  Kant B, a printed edition's page labels) can be written as the page list, and only when the book has neither a page list nor
  page-break markers of its own (`ExistingPagination`: the book's pagination is kept and the scheme's markers stay readable only).
  A canonical scheme (Stephanus, Bekker, a versification) is never a page list (`NotAPagination`); a book without a navigation
  document gets markers only (`NoNavigation`). Repeated or uncertain labels are written as readable markers without page semantics,
  an uncertain one showing every reading (`[B76 / B78]`), and coordinates that do not resolve are left out and counted.
- **Page break source (#686, runner decision of 2026-12-18).** A source may state an `identifier`: a URN of the form `urn:isbn:`
  (an ISBN-10 or ISBN-13 with a valid check digit, stored as ISBN-13 digits), `urn:oclc:` or `urn:uuid:` (`ReferenceSourceIdentifier`);
  free text is refused. A reference export that writes the page list of a scheme whose source states one, into an EPUB 3 package, adds
  `<meta property="a11y:pageBreakSource">` with that URN and the `schema:accessibilityFeature` values `pageNavigation` and
  `pageBreakMarkers` (EPUB Accessibility 1.1), each once and before the end of the package metadata, leaving the rest of the package as
  written. Without a page list, an identifier or an EPUB 3 package nothing of it is written, so no page source is claimed that the
  library cannot back; `ReferenceExportReport.PageBreakSource` says which identifier was written.
- Other schemes have no standard EPUB representation; TEI `milestone`/`refsDecl` and CTS URNs are not EPUB vocabulary. The visible
  bracketed label is the portable part; the two data attributes are BookProof's own, documented here, and only used to read the
  markers back. A marker's `title` names its scheme for readers that show titles.
- Nothing private is written: no coordinate ID, provenance, evidence, scan hash, source or work ID, citation record or reading
  annotation; only the scheme ID, the labels and the scheme name. Marker IDs are new `bookproof-reference-N` IDs unused in the book.
- `ReferenceExport.Read` reads the markers of an exported (or any) EPUB back in reading order with their page-break state; the page
  list reads back through `SourcePages` like any other.
- **Range ends (#686).** An explicit range whose end anchor is written in the source as it reads gets an empty end marker right after
  its last characters: a span with `data-reference-scheme` and `data-reference-end` (the label it ends), written as a tag pair, with no
  visible text, label attribute or page-break semantics, since printed editions mark where a passage starts, not where it stops. The
  report counts them (`RangeEnds`); a milestone gets none, because its end is the next marker. `Read` pairs each end marker with the
  nearest earlier start of its scheme and label that has no end yet (`EndPath`, `EndId`), so the gap after a range survives a reopen;
  an end marker without such a start is ignored.
- **Reading the markers back (#686).** `ReferenceBookMarkers.Capture`, behind the source coordinates dialog's import button of each
  side, turns the reference markers of the chosen scheme into observed coordinates of that side: anchored by the words after the
  marker, with the label as written as evidence and no scan, as for a page of the book. A marker is taken only when its
  `data-reference-scheme` is the chosen scheme's ID; markers of other schemes are counted and named by scheme ID, and nothing is
  guessed for them (a scheme defined by hand has a project-local ID, so its markers return only where that scheme is defined). An end
  marker anchors the last words before it, quoted from the text after the previous marker so that an end never quotes a label, and
  the range returns as a range; a range whose end has no named place returns as a milestone and is counted. The readings an
  uncertain marker shows (`[B76 / B78]`) return as the label and its alternatives. Reference markers directly after a marker are
  passed over, so a label is anchored by the book's text. A page break that is also a reference marker of the scheme is taken once.
  The anchors belong to the copy's text, markers included, and the copy is only read; nothing private returns, since none was
  written. A coordinate already at a marker's place is confirmed or reported as a conflict, never overwritten.
- **Exporting a book that carries markers (#686).** A copy that was opened and read back is exported without a second set of
  markers: `ReferenceExport.ExportAsync` counts the markers of the scheme the book already carries for each label in each document
  and writes a marker only for the coordinates beyond them. The kept markers stay as the book has them, with their IDs, page-break
  semantics and end markers, and the report counts them (`Carried`); `Markers`, the repeated or uncertain labels and the approximate
  places count only what this export wrote. A book whose markers are page breaks already has a pagination, so its page list is
  kept as it is (`ExistingPagination`) and a coordinate added since gets a readable marker. A marker is recognized by its scheme,
  label and document, not by its place: a coordinate moved within its document since the copy was written keeps the old marker.

### Application

The `reference-locators` command (command search; a revision with at least one scheme) opens the Reference locators dialog: choose a
scheme or all, find a label or range, see found, ambiguous, incomplete, unplaced and missing results, show a found locator selected in
Code, read the references at the selection, copy the selected quotation with its locators, turn on the canonical references at the
caret in the status bar (beside the source page and the rendered sheet; off by default), turn on the labels beside the text in Code
and Design (off by default; see below), and export the copy with
or without the page list through the same checks as Export EPUB. Where the application saves to no path, as in the browser build,
the copy goes into the file the save picker gives (a download where the browser has no picker), as Export EPUB does there (#686);
a cancelled save, or one chosen after the references changed, writes nothing.
`ReferenceLocatorRequest.OpenAsync` (and `ReferenceLocatorWorkbench.PrepareAsync`) places every scheme's coordinates off the UI thread
once (#686); the quotation, the references at the selection and searches then read those maps. `Open` and the synchronous operations
remain and build their maps per operation.

`ReferencePositionStatus`, which the status bar and the inline labels read, builds the maps of a book and its references once for
everyone who asks while they are built (#686): the build belongs to no caller, so a caret that moves on before a large book's maps
are ready neither ends it nor starts it over, and it is abandoned only when the book or the references are replaced. `MapBuilds`
counts the builds.

The status bar choice and the inline label choice are kept in the project and saved with it (#686). `ReferenceViewChoices` reads
and writes them as the module section `References.View` of the project manifest, version 1, `{ "status": true, "inline": true }`;
recording one keeps the other, and a section written before the inline choice existed reads it as off. They are view state like the
displayed scan page: choosing adds no Undo step and does not count as a change of the book, and each project has its own choices.
A section of a later version, or one of an unfamiliar shape, is left as it is: the status bar and the views then show no references,
and a choice made in the dialog is reported as not kept.

### Inline labels in Code and Design (#686)

With the inline choice on, the revision's canonical labels are drawn beside its text. They are view decoration only: the text, the
caret, the selection, the line layout of Code and the block layout of Design stay as they are, and nothing is written to the book.

- **Model.** `ReferencePositionStatus` owns one set of reference maps per committed revision and reference library, shared with the
  status bar. `ReferenceInlineMarker` is one label of a document: the source offset where its text begins, its scheme, the formatted
  label and whether the place is uncertain (a repeated or ambiguous label). An unplaced coordinate gives no label. Drawing cannot
  wait, so `TryPreparedMarkers` answers at once and `PrepareAsync` builds missing maps off the UI thread; the views draw again when
  they are ready. A draft typed in one document does not discard the labels of the others. Maps that cannot be built (for example
  a committed document that is not well-formed XML) are reported once to the request that built them; drawing then has no labels
  and nothing to wait for, and the book is read again only when it or the references change.
- **Currency.** Labels describe the committed revision. A document with a pending or invalid draft shows none, because the draft's
  offsets are not the committed text; they return when the draft is undone or applied. Applied text, edited references, Undo and
  Redo replace the maps, and labels of an earlier state are never handed to drawing. The original shows none.
- **Contracts.** The editors do not know References. `SourceMark( Offset, Label, Uncertain )` in `BookProof.DocumentModel` is the
  neutral value, and `ICodeSurfaceHost.SourceMarks` and `IDesignSurfaceHost.SourceMarks` are optional host members that default to
  none. The application answers both from `StudioWindow.ReferenceMarks` and redraws on session changes, always after the frame
  that asked and never from inside it. An edition built without References (`BookProofIncludeReferences=false`) leaves the host
  members at their defaults.
- **Code.** `SourceMarkLabels` is a layer above the editor's text: a tick at each place and the labels of a text line after its
  end, or at the right edge of the view on the editor's background when the line runs past it, so the labels of a long line stay in
  sight (they then cover the last characters shown of that line until it is scrolled). The labels of one line take at most two
  fifths of the view's width and end in an ellipsis beyond that, and a line's end is its right extent, also where its last
  character is written right to left.
- **Design.** `DocumentFlowPanel` draws a tick at the place and the labels of the line in the left margin, like the marginal
  numbers of a printed edition; parallel labels the margin cannot hold side by side stand one above the other. The labels keep to
  the free strip left of their column — the paper's margin, or in reading columns the gap after the column before — and a label
  longer than the strip ends in an ellipsis. A place between blocks, such as the start of a section's content, stands before the
  block that follows it. A flow rendered from another text than the committed one (a draft's preview, text edited in place) shows
  no labels until it is rendered again.
- **Appearance.** Ticks and labels use the theme's accent brush. An uncertain label ends in `?` and has a dashed tick.

## Edition comparison (#609)

Issue [#609](https://github.com/VasoliChatGPTOrg/BookProof/issues/609) compares editions and translations by canonical references
and by correspondences a person confirmed (`BookProof.References/Coordinates/ReferenceComparison.cs`). It coordinates with the unified Compare workspace (#413):
its sources are the panes that workspace shows, each keeps its own role and state, and no arbitrary-N diff is involved.

- **Sources (witnesses).** A comparison reads one to three `ReferenceWitness`es: the committed revision, the read-only original and
  the loaded scan (by its SHA-256 identity). A text witness places the coordinates of its own `Side` through a `ReferenceMap` of that
  book; a scan witness holds the labels whose provenance was read on that scan (`PdfPage`), on either side. A source's matches do not
  depend on which other sources are compared, so adding or removing the original or the scan changes no other pane's answer.
- **Equal canonical coordinates.** The compared locator is looked up in each witness by the labels of its own scheme, as #608 does:
  1094a1 in a Greek original and in a translation, both carrying Bekker coordinates. The same label on two sides is two texts, not a
  repetition: duplicates are counted per side.
- **Correspondences** (`ReferenceCorrespondence`): a symmetric pair of locators of two different schemes of the same work (A19 and B33,
  A19–21 and B33–36, a verse in two versifications), with verified `ReferenceProvenance` whose `Source` may name the edition consulted
  and whose `Evidence` records the person's stated basis (a concordance entry). They refer to locators, never to places, so they hold in
  every text that carries either scheme and survive edits; they are recorded only by `ReferenceCorrespondences.Confirm` and removed by
  `Remove`, each one `ChangeReferences` step with Undo. A pair within one scheme, across works, with a label its scheme does not accept
  or already recorded in either direction is refused.
- **Matching** (`ReferenceComparisons.Compare`): the equivalents of a locator are the locator itself and, in library order, the opposite
  locator of every correspondence whose locator in the compared scheme shares a label with it. Correspondences are never chained (A19 to
  B33 to a Meiner page is not followed), never inferred from co-located labels and never derived from textual similarity. Each equivalent
  is matched in each witness and reported as `Exact` (one span or one run of scan pages), `Ambiguous` (repeated or uncertain labels: every
  place offered), `Incomplete` (a range bound not placed), `Unresolved` (only unplaced coordinates), `Missing` (a partial edition, a
  passage only in another edition, no match) or `Conflicting` (the witness places the compared locator and the corresponding one apart:
  the text or scan contradicts the confirmation; both places are kept for a person). A correspondence whose locator covers more or less
  than the compared one is marked `Partial` and its opposite is shown as recorded, never narrowed. Several correspondences into one scheme
  are `OneToMany`, as when the second edition split a passage.
- **Exact navigation and pane state.** `ReferenceComparison.Target` is the one place to show in a witness: the locator's own exact match,
  otherwise the only exact correspondence match (several starting at one place count once); a one-to-many or conflicting case chooses
  nothing. Showing a match selects its span in that side's Code (and Design block) or turns the scan to its first page, with
  synchronization held back, so no other pane follows and every pane keeps its own position, selection, zoom and mode. A source that
  changed since the comparison, a hidden pane or a document with a pending draft is reported and left as it is.

- **Co-located labels (#686).** `ReferenceCorrespondences.Colocated` offers, for a locator, the certain labels of other schemes of the
  same work anchored at the same place of the same text (A19 and B33 at one paragraph start); `EditionComparisonWorkbench.ConfirmColocated`
  records an offered pair as a correspondence in one Undo step, with the reader's basis or the stated basis that both labels stand at one
  place. Nothing is recorded without that confirmation, so the decision below stands. The edition comparison dialog offers the pairs of
  the compared locator in a choice under its results, the first one chosen, and "Confirm the selected pair" records it with the basis
  written in the form; without an offer the choice says that no other label stands at the place and the button is disabled.


### Parallels between works (#686)

A correspondence relates two schemes of **one** work (#609); a correspondence between works is still refused. A *parallel* (owner left
the design to the runner, decision of 2026-12-18) is the separate relation for two works: a commentary passage and the text it explains,
a translation of another work. `ReferenceCorrespondences.ConfirmParallel` records it with `Relation = Parallel`, its verified provenance
and stated basis, only on an explicit confirmation; nothing infers it, and a parallel within one work is refused. It never maps one work's
locators into the other: `ReferenceComparisons.Compare` lists it in `ReferenceComparison.Parallels`, apart from the equivalents, so it is
neither matched in the witnesses nor counted as one-to-many. The `relation` member is part of version 4 of the entry; an earlier entry
that states it is refused.

In the edition comparison dialog the reader records a parallel with the form that confirms a correspondence: when the chosen target
scheme belongs to another work than the compared locator's (`EditionComparisonWorkbench.IsParallel`), the button reads "Confirm parallel
between works" and `Confirm` records the parallel with the stated basis as one Undo step. A scheme of the same work still records a
correspondence, so neither refusal above can be reached by a slip of the form. The parallels of the compared locator
(`EditionComparisonWorkbench.Parallels`) are listed after the equivalents, one line each with the other work's locator and scheme, the
locator the parallel was recorded for, the other work's title and the basis. A parallel line leads to no place, so it cannot be shown
in a pane; selecting it turns the remove button into "Remove parallel", which removes it as one Undo step.
### Design decisions

- **Correspondences are their own data referring to locators**, as reserved by #606, not coordinates and not a crosswalk table: a
  correspondence states what a person checked, so it can be one-to-many, partial or contradicted by a text, and each of these is
  reported rather than repaired.
- **Coordinates gained a side instead of a second library for the original.** Anchors, resolution, history, validation and persistence
  stay in one model; the original is read-only, so its anchors are never relocated by revision renames or splits, and replacing or
  removing the original unplaces only its coordinates. The alternative, a library per book, would have duplicated the scheme definitions
  that make two texts comparable.
- **No co-location inference.** A19 and B33 at one anchor of the revision are observations of that text; turning them into a
  correspondence for other texts would be an invented crosswalk. They are shown side by side by #608, and a person can confirm them here.
- **A scan is a witness by its evidence**, not by page mapping or OCR alignment: it answers only for labels read on that exact scan.

### Application

The `compare-editions` command (command search; a revision with at least one scheme) opens the Compare editions dialog: choose a scheme
or all schemes, the sources to compare (revision, original when loaded, scan when loaded), and a locator; each equivalent locator is
listed per source with its status, place or scan page and, for a correspondence, its basis and whether it is partial, with a summary of
exact, ambiguous, incomplete, unplaced, missing and conflicting matches and of one-to-many schemes. The reader confirms a correspondence
for the selected row's locator with a locator of another scheme and its basis, or removes the selected correspondence (each one Undo
step), and shows the selected match in its own pane or each source's target in its pane. A coordinate is placed on the original through
`ReferenceCapture.Assign` in References or a direct library edit in Core. The dialog does not capture coordinates yet.

## Follow-ups

- **#607** (above) captures from the text layer and records provenance. Not yet covered: a docked panel instead of the dialog.
  The caret, the page-break markers already in the book, OCR of a scan without a text layer and the rectangle of a label read by
  OCR or from the scan's text layer, shown as evidence in the scan view, are covered under #686 (above).
- **#608** (above). The page
  break source of a source with an identifier, the end marker of an explicit range, reading exported markers back into coordinates,
  the labels drawn beside the text in Code and Design and the export from the browser build are covered under #686 (above).
- **#609** (above). Not yet covered: a docked comparison pane instead of the dialog, and comparing more than the three project
  sources. Placing coordinates on the original from the GUI (page markers and the caret), confirming a co-located label pair with one
  action and parallels between works are covered under #686 (above).

## Verification

The References package tests use the same books and archived library fixtures as the Core tests.
The export test also covers a navigation document in the spine. Its page list must point to a marker
in that same document after reopening the copy. The original source must remain unchanged.

`ReferenceSuite.Comparison` (#609) covers Bekker matching across a Greek original and a partial translation with missing, repeated,
uncertain, unplaced and incomplete cases and exact spans; Kant A/B matching through correspondences in both directions with one-to-many,
partial, conflicting (text and scan), unchained and no-match cases and evidence from another scan; identical per-source answers for two
and three sources and refused source sets; confirmation and removal as Undo steps with provenance that keep drafts and the original's
bytes, refused pairs and original anchors, and unplacing on removing the original; version 3 persistence and the migration of versions 1
and 2 with refused later members. `ReferenceChecks.EditionComparison` drives the native dialog, the source choice, confirmation and removal
with Undo, the offer and one-button confirmation of a label standing at the same place (#686), a parallel with another work's
scheme recorded, listed apart and removed (#686), and the command showing a match in one pane and each source's match in its pane;
`edition-comparison-<theme>` captures render the dialog. `ReferenceSuite.Parallels` (#686) covers the confirmation of a parallel and
its refusals, its listing apart in a comparison, version 4 persistence, and the workbench recording, listing and removing one as Undo
steps.

`ReferenceSuite.Navigation` (#608) covers lookups of A51/B75, abbreviated and full ranges, milestones across documents, explicit
ends, missing, unplaced, duplicate, uncertain and incomplete locators in several schemes; exact quotations across paragraphs and through
markup and entities with ambiguous, gap and before-first cases and refused selections; independence from views, zoom, fonts, reading
position and print profile, apart from the book's page markers and print page labels; and the export with page list, readable-only,
canonical, existing-pagination and navigation-less outcomes, reopened offline, without private data and without touching the
revision. `ReferenceSuite.BookMarkers` (#686) covers reading an export's markers back: ranges with their ends, uncertain readings,
the returned places, repeated capture, another scheme's markers, an occupied place, exported page breaks taken once, edited
markers without an anchorable place, ID or readable label, reported and committed as one Undo step, and a second export of a read-back
copy, with and without a page list, that keeps the carried markers and writes only a coordinate added since. `ReferenceChecks.ReferenceLocators` drives the native dialog, the command, the status bar and the export;
`reference-locators-<theme>` captures render the dialog. `ReferenceSuite.InlineMarkers` (#686) covers the labels of a document with
their offsets, scheme order, uncertain and unplaced cases, their currency across edited references, Undo, drafts and stale maps, and
the saved choice beside the status bar choice; `ReferenceChecks.ReferenceInlineMarkers` draws them in Code and Design through the dialog's
option, with the feature off, unchanged layout and selection, drafts, the preview of a withdrawn draft, applied text, Undo, edited
references and a reopened project, and checks that a crowded Code line, the Design margin, a section's label and reading columns
keep the labels in free space,
and `reference-inline-labels-<theme>` captures render both views. `ReferenceChecks.ReferenceLocators` also drives the export where there
is no path (#686): the copy written once into the save picker's file with its markers and page list, a cancelled save, a save chosen
after the references changed, the released file and Export EPUB through the same picker; `tests/browser/document-workflow.mjs`
downloads an EPUB through that picker in each installed browser engine. `ReferenceSuite.LargeBook` (#686) states the work for a
generated book of 4,800 paragraphs in counts, not in time: the comparisons of placing 480 markers and their growth when the book
doubles, and one map build shared by the status bar and both views, kept across drafts and a reader who stops waiting, and repeated
only for changed references, and that a book whose maps cannot be built is read once.

`ReferenceSuite.Capture` (#607) covers inline and printed-page reading with misreads, ambiguous and conflicting readings,
inferred and nonconsecutive pages, placement and its refusals, import with parallel A/B, repeats, agreement, conflicts and a
replacement scan, navigation targets, verification, correction and manual assignment as Undo steps that keep the scan bytes and
drafts, version 2 persistence, version 1 migration and refused provenance. `ReferenceChecks.SourceCoordinates` reads a real PDF text layer
through PDFium and drives the native dialog and the command; `source-coordinates-<theme>` captures render the dialog.

`ReferenceSuite.ScanRegions` (#686) covers the rectangle from OCR's word boxes and the one measured in a text layer, each only at one
place, their import, display and persistence. `PdfEvidenceSuite.TextRectangles` reads a real PDF and holds the measured rectangle
against the page's stated layout and, on a rotated and cropped page, against the ink PDFium renders;
`ReferenceChecks.SourceCoordinatesOcr` marks both kinds of rectangle on the scan page in the studio.


`CoreSuite.ReferenceCoordinates` covers label reading, writing and ordering for every fixture, the user-defined scheme and
refused definitions, coexisting A/B with A-only and B-only passages and every reported state, library validation, save and
reopen with identical bytes, Unicode and the untouched original, revision, PDF and exported EPUB, refused future and damaged
entries, the editing contract with drafts and Undo/Redo, and split, rename, manual move, Undo and revision replacement.
