# Explicit source transformations

## Format source

The EPUB ribbon and command search expose **Format source** for writable revision
XHTML. It formats tag attributes into consistent spacing, putting multiple
attributes on indented lines. It preserves text nodes and mixed-content whitespace
exactly, including whitespace around inline elements. It does not indent body text:
that would introduce or change XML text nodes. Comments, CDATA, processing
instructions, declarations, namespaced markup, attribute values and attribute order
remain intact. A strict XML event comparison rejects semantic changes before any
editor mutation. Malformed drafts are retained and cannot be formatted.

Formatting updates only the active shared source draft. It never applies other
resources or alters the committed EPUB automatically. Code or Split keeps the
selection direction and maps its endpoints through the changed tag spacing.
Ctrl/Cmd+Z in the current Code editor reverses the operation as one native edit;
application-wide cross-view history is tracked separately by EDIT-16.

Core regression covers CRLF, Unicode, entities, mixed text, quoted tag characters,
opaque sections, idempotence and offset mapping. Native regression covers selected
text, native Undo, malformed input, unchanged committed resources and an unrelated
pending draft.
