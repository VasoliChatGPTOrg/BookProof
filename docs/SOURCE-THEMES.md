# Source themes and optional line overview

XML and CSS reuse AvaloniaEdit's bundled grammars with separate cached color
definitions for the resolved application theme. The shared library definitions
remain unchanged. Light/Dark/System recolors live editors without replacing
their documents, selections, carets, pending drafts or shared undo histories.
Retiring an editor removes its theme subscriptions and resource bindings.

Shared theme resources cover the editor background/ink, line numbers, caret,
selection and selection border, search background, native URL/email overlays and
named syntax tokens.
Native checks require at least 4.5:1 for each opaque XML/CSS token against its
actual editor background and selection text against selection background, and
3:1 for the caret. Rendered insert/delete text continues to use the existing
live diff resources, with underline/strikethrough roles and verified text contrast.
Validation glyphs and command hover/focus/disabled states keep their existing
shared theme resources. Disabled code editors dim without changing source data.

The source palette follows application appearance. EPUB reading-paper colors and
PDF night colors remain independent display preferences. Source colors never
become markup, classes or CSS in an exported book.

## Optional source overview

Open **Code and Split preferences** and enable **Show source overview (line map)**.
It is off by default and is saved per resource and source side, including read-only
text resources. Older workspace settings default it off.

The narrow overview shows sampled line density, an outlined caret location and a
distinct cross for the current syntax error. It is a physical source-line map,
not an EPUB printed-page or PDF map. Click to navigate; Up/Down, Page Up/Page Down,
Home and End also select source lines. Navigation focuses the Code caret and uses
the existing source-location and synchronization path without editing text.

The map stays within its resource, draws at most 512 samples per frame, and caps
its height at 320 device-independent pixels. It never builds an image of the
entire document. Light/dark, hover, keyboard focus and disabled brushes come from
the same palette. Accessible descriptions expose file, line count, current caret,
syntax-error line and read-only state. Retired maps cannot navigate reopened
editors. Invalid source remains a draft throughout navigation and theme changes.

The dark [native workspace captures](design/implementation/README.md) include the
readable source palette and an enabled overview in Split. These checks cover the
implemented editor surfaces; full OS high-contrast/DPI and application-wide
contrast certification remain THEME-10/11.
