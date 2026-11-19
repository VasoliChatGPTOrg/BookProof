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
lock floating tools as well as docked inputs.

Edit/Compare/three-way layout slots store tool placement, visibility, selected tabs,
floating bounds, panel/source widths, ribbon and nested Split proportions. Save
current layout stores a project preset; Reset restores that mode's defaults while
retaining saved slots. Floating windows are kept within current monitor work areas
and DPI bounds after reopening or monitor changes.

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
