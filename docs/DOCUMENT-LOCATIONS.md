# Document locations and directional selections

A book location records its original/revision source, resource path, optional
element ID, text offset and optional source offset. A block index supplies a
semantic fallback for paragraphs without IDs. Offsets use .NET UTF-16 code units,
not encoded byte counts or screen coordinates.

Source and semantic offsets are separate. XHTML entities and inline tags occupy
source characters that differ from the element's decoded text. Code captures both
when the caret is inside a supported block. Invalid drafts and positions outside
such a block retain their exact source position without inventing a semantic text
location.

A selection stores separate **anchor** and **active** locations. Their direction
is retained rather than inferred from a sorted range on reopen. Code preserves
both ends and the active caret during shared-buffer updates. Editable Design and
selectable read-only originals capture semantic text ranges without changing book
content. Retired Design controls cannot overwrite a newer selection.

Workspace schema 1 accepts these optional fields. Existing projects without
structured selections retain their legacy ranges, using a known caret endpoint
to recover direction where possible. Restore bounds offsets, removes stale IDs
and invalid block indices, rejects foreign-source selection endpoints and never
mutates the live state while saving.

PDF position remains a physical page reference in the project, rather than a
third editable XHTML location. This model provides the basis for navigation,
view continuity and configurable source synchronization; the corresponding
features remain tracked independently in the active backlog.
