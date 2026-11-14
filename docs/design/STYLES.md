# Named style editing

The Home ribbon follows the Word model: named style previews, an all-styles
selector, Modify, and New. The style dialog edits typography, color, highlight,
alignment, indentation, and paragraph spacing with simultaneous visual and CSS
previews. Closing the dialog without saving does not alter the book.

Click a paragraph in Design or place the Code caret inside it, then choose a
style in the gallery or Inspector. Body, Heading 1–6, Quote, Subtitle, and imported
book classes are available. Built-in styles use semantic paragraph/heading tags.
List items, table cells, and captions retain their containers; their content gets
a styled paragraph. Existing IDs, classes, inline emphasis, and links are kept.
Original/PDF sources are read only, and stale selections cannot edit a different
paragraph. Existing styles keep their tag; a new style may choose another tag.

Imported paragraph classes are listed with supported declarations from simple
class/tag rules. A consistent paragraph tag is inferred when the class has one.
Generated rules include that tag, for example `p.bp-body` or `h1.bp-heading-1`, so
ordinary imported `p.class` rules do not unintentionally defeat style edits.
Original stylesheets remain unchanged; more specific/important rules and inline
styles still require explicit cascade review. Character-only classes remain in
the book and are not offered as paragraph styles.

Each saved style owns a stable class and exactly one deterministic CSS rule in
a shared, manifest-registered stylesheet. Repeated modifications update that
rule. The editor does not add inline declarations or a fresh class on each edit.
Imported stylesheets and unrelated resources are preserved. If the default
generated filename already exists, a new unused filename is chosen.

The stylesheet contains a JSON metadata comment so names and semantic paragraph
tags survive export/reimport. Values are validated before mutation. Unsupported
declarations are rejected rather than silently rewritten. An externally changed
generated sheet is preserved and reported for review rather than overwritten.

Style changes are staged and validated as complete EPUB transactions. Valid
pending text drafts form a separate Undo checkpoint; undoing a style retains the
preceding text edits. Invalid or conflicting drafts block the entire transaction
and remain available for correction.

Existing class styles may retain their paragraph tag. Existing inline styles,
more specific selectors, and important declarations still participate in the CSS
cascade. A named style does not silently strip them. Full computed CSS inspection
and advanced cascade editing remain tracked in the feature backlog.

The native Design renderer uses the linked/local CSS cascade for its supported
font, weight, color, highlight, alignment, and line-height preview. It is not yet
a complete browser layout engine: exact margin collapsing, first-line indentation,
all installed font matching, and full rule-source/inheritance inspection remain
tracked separately. Generated CSS retains these properties for EPUB readers.

Dark document paper is a reading preference, separate from named styles. It
overrides text/highlight colors in the native reading view without modifying
style definitions. The style dialog's light preview and generated CSS retain the
actual book colors, including CSS RGBA hex alpha ordering.

Generated stylesheet metadata is now version 2. Version 1 catalogs remain
readable and migrate in place when saved, preserving style names, IDs, classes,
properties, resource links, and the original imported CSS.
