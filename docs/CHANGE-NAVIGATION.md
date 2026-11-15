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
cancels obsolete asynchronous navigation. Committed comparison updates and conservative original-anchor selection continuity
are described in [comparison updates](COMPARISON-UPDATES.md).

Entire EPUB retains spine order and includes previously opened auxiliary HTML as
labeled supplements outside the spine. Heading/ID/page navigation and selected
changes can reveal those resources without changing scope. An unvisited auxiliary
target is added to that source pane; unrelated source panes remain intact. Current
HTML still shows the one selected resource, and auxiliary content exports as its
own resource. Visiting a supplement never inserts it into the EPUB spine.

Direct source navigation resolves supported blocks and literal printed labels even
outside the lexical comparison projection, including repeated no-ID page markers.
Cross-book/PDF linkage still requires a real matching text/page anchor. A label in
an auxiliary source alone does not invent a scan mapping. Notes can retain their
existing reference-page linkage.

Explicit outline navigation records its semantic reading anchor and reveals the
actual caret horizontally/vertically in whole-book Code. Scroll notifications from
that reveal do not take over reading/sync leadership. A real pointer, wheel or
keyboard action releases the guard. Switching to Current HTML follows the reading
resource after user scrolling, or the explicitly active file after navigation.
Visited auxiliary views and active resources survive project reopening.

## Previous/Next (DIFF-09)

Previous and Next traverse only the visible change queue, including the active
text query and All/Pending/Reviewed filter. Alt+Up and Alt+Down invoke those commands
from the editor without moving source lines or altering a draft. A focused native
ComboBox retains its own Alt+arrow behavior. F3 remains scoped to Find results.

From an unselected queue, Next selects the first visible result and Previous the
last. At either end navigation stops with an explicit boundary message. Empty
results disable both buttons and explain their unavailability in command search.
The command waits for source navigation before accepting another command. Both
Current HTML and Entire EPUB retain the focused Code context across resources.

Viewport events caused by reflow or automatic caret visibility do not replace an
explicit change-navigation request. Actual text/caret or pointer navigation can
cancel it. Capturing view state for a scope change/save does not itself initiate
linked scrolling.

## Resource editing boundaries (FLOW-11)

Whole-book flow retains independent HTML editors and drafts. File-boundary labels
expose accessible help and a tooltip explaining that selection, typing, paste and
paragraph editing stay in one resource. Source editors expose the same help in
Current HTML. Joining/splitting EPUB resources requires a separate structural
command; the reading surface never silently performs that operation. A malformed
replacement remains a draft in its own file and cannot modify another resource.

## Review filtering and file groups (REVIEW-02)

Compare → Options → Group changes by file groups the visible queue by source role
and full resource path, with a count for each visible group. Removed text belongs
to its original resource; inserted/changed text belongs to the revision resource.
Groups are ordered by role/path and retain comparison order within a file. Previous
and Next continue traversing the visible queue. Group headings are explanatory
metadata, not selectable fake changes.

Search matches excerpts, kinds and original/revision paths. All/Pending/Reviewed,
search and grouping retain the selected fingerprint whenever it is still visible;
otherwise the first visible result is selected. Changing the group preference does
not recreate book editors or apply drafts. The preference persists in the project;
older workspaces retain the ungrouped comparison order. Queue rows expose full-path
source context through accessible names and tooltips.
