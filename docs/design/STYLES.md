# Named style editing

The Home ribbon follows the Word model: named style previews, an all-styles
selector, Modify, and New. The style dialog edits typography, color, highlight,
alignment, indentation, and paragraph spacing with simultaneous visual and CSS
previews. Closing the dialog without saving does not alter the book.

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
