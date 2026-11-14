# Resource and encoding preservation

Unedited EPUB resources export with the same bytes stored in the input book.
The ZIP container itself may be recompressed and its timestamps/layout are not
promised to be byte-identical. The required EPUB `mimetype` remains the first,
uncompressed entry.

Export EPUB writes a separate `.epub` copy. The destination cannot be a known
original, revision input, source PDF, or open project path; path normalization and
symbolic-link resolution also reject aliases to those inputs. Revision input
identity survives edits, styles, corrections, and Undo/Redo. Portable projects do
not retain external source paths, so this protection applies to inputs known in
the current session.

Choosing or cancelling the export destination occurs before applying drafts.
The destination is checked before any draft is applied. Valid drafts are applied
as one transaction, the active validation profile gates export, and the output
is staged beside its destination before an atomic replacement. Invalid drafts,
cancelled writes, and failed replacements retain existing output and inputs;
temporary staging files are cleaned. Export never marks the project as saved.

An unedited standalone HTML/XHTML document also exports its original bytes,
including its encoding, byte-order mark, line endings, and declaration. Reading,
view switching, source inspection, themes, and project persistence do not
implicitly re-encode that original.

Edited content documents use UTF-8. Their encoding declarations are normalized;
DOM serialization can change quoting, whitespace in markup, attribute layout,
or empty-element spelling. Inline/structural identities and text are preserved
by the relevant editing operation. Empty non-void elements use explicit closing
tags so page-marker spans cannot absorb following text when reloaded. Unrelated
binary, CSS, and metadata resources remain unchanged unless explicitly edited.

Portable project version 2 stores the standalone main document only in its book
payload; linked assets are stored separately. This avoids an obsolete duplicate
asset overriding edited main content. Version 1 projects are still readable.
When an old main payload is demonstrably only a UTF-8 re-encoding of its preserved
original asset, the reader restores that original asset before decoding it.
Edited payloads remain authoritative and are not replaced by old asset copies.
