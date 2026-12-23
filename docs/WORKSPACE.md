# Workspace

BookProof starts on Home with a single EPUB editor. Open an EPUB or an existing
project from the welcome pane. Home contains editing and styles, Insert adds
content, and EPUB exposes structure, language and validation. Compare adds
reference sources, change review and synchronized navigation. Return to editor
resumes work on the editable book with its drafts intact. Normal startup and `--demo` use StudioWindow;
`--mockup compare|edit|split|code|pdf` uses the same shell with fixture data and no
book actions. The [visual catalog](design/README.md) defines the intended design;
[design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+label%3Aepic) track the work in each area.

## Documents and tools

Edit uses Revision; Compare shows Original and Revision; three-way adds the
read-only source PDF. Each book group has its own active resource and editor mode.
Code, Design and Split are discreet contextual actions below the document. Pages
versus Continuous and Current HTML versus Entire EPUB are independent choices.
Code always has continuous source lines. Rulers are optional. Reflow/fixed paper,
margins and reading zoom are view preferences, independent of exported CSS.

Printed page breaks come only from the book's own markers (`doc-pagebreak` or
`epub:type="pagebreak"`); BookProof never invents one, so a book without markers
stays one sheet in Pages. Pages opens a sheet at each flow item that holds a
marker and labels it with that printed page: a page that begins inside a
paragraph opens its sheet with that paragraph, and the exact break is drawn in it.
View > Presentation draws the markers in both flows as zigzag lines (the default),
plain lines or not at all, with the page label in the right margin. Paragraph ends
are shown with Formatting marks. Change types report merged and split paragraphs
under Paragraph structure and missing, added, relabelled or moved printed page
breaks under Printed page breaks; neither joins the editable text changes.

Footnotes are paired by their text, their identity and then similar words, never
by position, so a note moved within its file, to the end of a chapter, into
another file or renumbered is one Footnotes change of kind moved, with any text
change inside it shown on the paired note. A renumbered or moved reference is its
own change, and change types open the note and the reference in each book. A
note without a pair is looked for in the other book's running text, where an
unmarked edition keeps its notes: that running-text change is listed as a moved
footnote instead of missing words.

Tabs show filename, draft state, full-path tooltip, source identity and permissions.
Close via the close button, context menu, Ctrl/Cmd+W or command search. A modified
tab offers Save project / Discard this draft / Cancel; closing the last tab leaves
an empty view without removing the resource. Drag titles, use the context menu or
Ctrl/Cmd+Shift+PageUp/PageDown to reorder. Inactive resource contexts remain cached.

Changes, Book, Inspector, Correction, Validation, Find and PDF alignment can dock
left/right/bottom, float, hide or pin. Context menus, View and command search expose
keyboard alternatives. Floating windows keep the same live controls; closing one
returns it to its original slot. Layout mutations preserve editors, valid/invalid
drafts, directional selection, reading context and command ownership. File writes
lock floating windows as well as docked inputs.

The window of a document or a panel takes the shortcuts of the workspace, and a
command acts on the document in that window. While a dialog of the program asks, all
its windows wait. The answer gives the keyboard back to the window that had it,
also when one question follows another or the project was saved in between. A
window that is floated gets the keyboard, and one that closes leaves it to the
workspace.

Edit/Compare/three-way layout slots store tool placement, visibility, selected tabs,
floating bounds, panel/source widths, ribbon and nested Split proportions. Save
current layout stores a project preset; Reset restores that mode's defaults while
retaining saved slots. Floating windows are kept within current monitor work areas
and DPI bounds after reopening or monitor changes.

A workspace can open with panes of its own. The References workspace shows Notes,
Index and Sources on its first visit and after Reset, where the window has room for
the region beside the text. Every later visit restores what the reader left there.

Inspector auto-hides below 1280 client pixels and the navigator below 1080; the
supported minimum is 980. Explicit reveal/pin overrides automatic hiding until
Automatic panel layout. Three-way normally collapses Inspector. Drag dividers or
use arrows; Home/double-click balances them. Outer source widths and inner Split
ratios are independent. Reflow retains existing live editors.

## Commands, appearance and accessibility

Search commands: Ctrl/Cmd+Shift+P, or Ctrl+Q on Windows/Linux. Search actions,
panels and named styles; Enter runs an available action, Escape closes. Unavailable
actions explain their prerequisites. Panel actions also work while tools float.

Light/Dark/System follows a shared semantic palette; System resumes OS tracking.
Document dark paper, source syntax theme and PDF night colors are independent
reading preferences. Author CSS colors remain book data. Icons share vector paths
and theme brushes. Focus outlines, active/selected/dirty states, source labels,
textual change kinds and strike/underline cues supplement color. Optional source
line numbers and status coordinates never become EPUB page labels.

The footer identifies active source/resource, actual encoding, caret/context,
page/calibration, validation state, zoom and local processing. Original/PDF sources
remain explicitly read-only. No book content is sent to a remote service.
