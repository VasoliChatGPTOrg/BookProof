# Selected change navigation

Selecting a Changes row, or using Previous/Next, updates Correction and the
Inspector's committed-change summary. Locked mode locates the change in the
active source and visible selected group. Manual mode locates only the active
pane; Sync now remains the explicit way to align peers. An excluded pane retains
its own position and selection. PDF linkage resolves the original printed-page
marker to a physical page and never invents word coordinates.

Both book sides use their own exact comparison range, including insertions and
removals. Navigation translates projection text/segment positions to semantic
blocks and source endpoints through inline markup. The comparison's content scope
is explicit: a footnotes-only offset is resolved within that projection rather
than treated as an offset into the main text. A range crossing source boundaries
selects the first resource's portion and reports the truncation.

Code selects the actual source range. Design selects supported text and marks its
block with a theme-aware margin indicator; comparison decorations remain view-only.
The active paragraph's existing Text/Structure/CSS Inspector also follows. No focus
is taken from Correction, the queue or other controls. A typing editor retains
focus in the same resource; crossing a resource boundary restores the equivalent
input context. Unvisited target resources inherit the source pane's Code/Design
preference while existing document preferences remain authoritative. The active
file tab follows without rebuilding unrelated sources.

The comparison describes committed book data. Pending revision drafts remain
verbatim and are never applied by navigation; locating a committed revision range
is suspended while revision drafts exist, with an explicit explanation. The
original and resolved PDF can still be located according to the group/mode.
Selecting a new change, changing source, editing content or starting a file write
cancels obsolete asynchronous navigation. Diff recomputation and stable selection
through arbitrary edits remain tracked separately as DIFF-13.

Entire EPUB currently renders the spine. A change in an auxiliary note file
reports that Current HTML is required and retains both panes rather than recording
a false visible location. Switching explicitly to Current HTML permits navigation
to that auxiliary resource. Full auxiliary navigation in every scope remains FLOW-12.
