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
Ctrl/Cmd+Z reverses the operation as one [shared document draft edit](DRAFT-HISTORY.md)
from Code, Design or Split. Full cross-resource transaction history remains EDIT-16.

Core regression covers CRLF, Unicode, entities, mixed text, quoted tag characters,
opaque sections, idempotence and offset mapping. Native regression covers selected
text, document Undo, malformed input, unchanged committed resources and an unrelated
pending draft.

## Clean HTML

**Clean HTML** opens an explicit preview with independent options to remove empty
class attributes, deduplicate class tokens, and convert XHTML `b`/`i` to semantic
`strong`/`em`. Only the first option is enabled initially. The dialog lists every
exact changed range and shows current/proposed source side by side. It explains
that class attribute selectors, tag selectors, accessibility semantics and visual
appearance can change; this is not a promise of equivalent browser rendering.

Lexical edits preserve all source outside the listed ranges. Foreign-namespace
elements, comments, CDATA, IDs, links, unknown attributes and text stay intact.
Strict XHTML validation and an XML text-event comparison precede mutation. Cancel
leaves the draft unchanged. A changed resource revision/session/context invalidates
the preview rather than overwriting newer work. Accepted changes enter only the
active draft as one shared document Undo step with mapped selection. They require the
normal Apply drafts operation before becoming committed book content.

Core regression covers option independence, exact edit enumeration, CRLF/Unicode,
foreign namespaces, prefixed XHTML, opaque sections and idempotence. Native checks
exercise the actual narrow preview dialog, cancellation, selection, document Undo,
concurrent draft invalidation, original protection and unrelated pending resources.

## Wrap, Unwrap and Rename tag

Code/Split source context menus and command search provide structural commands for
the active writable revision resource. **Wrap** uses a supported inline tag around
complete phrasing content inside a compatible XHTML body container. It rejects
partial XML/entity/Unicode boundaries, block descendants and unsupported contexts
such as raw style content or direct list children. **Unwrap** removes a containing
supported inline element only when it has no attributes; IDs, language, classes
and references must never disappear as a side effect. **Rename** stays within
inline tags or within paragraph/heading tags, retains prefixes and every attribute,
and rejects foreign/structural containers or unsupported descendants. These are
conservative helpers; other structures remain available through explicit Code
editing rather than guessed conversions.

Commands validate the complete candidate before changing the source and preserve
all text and markup outside the deliberate tag edits. They retain directional
selections and use one shared document Undo step. A changed selection, resource,
session or source revision invalidates an open tag dialog. Each operation affects
only the current shared draft, never the original, committed book or other drafts.
Tags can intentionally change meaning and CSS matching; the dialog explains this.

Core regression covers mixed inline content, IDs, quoted tag characters, UTF-16,
foreign/prefixed namespaces, paragraph/heading conversion and rejected boundaries.
Native regression covers reverse selection through Wrap/Rename/Unwrap, Undo,
selection invalidation, malformed drafts and original/unrelated-resource protection.
