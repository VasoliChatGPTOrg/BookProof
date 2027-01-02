# Document navigation and synchronization

Locations identify source role, resource path, optional element ID/block and UTF-16
text/source offset. Selections retain anchor and active direction. Code and Design
share semantic selection where mapping is exact; inline context appears in Structure
and CSS. Unsupported/invalid or ambiguous locations explain the limitation rather
than guessing a caret. Book lists text, styles, images, fonts, package/navigation
and other resources; binary selection shows metadata without replacing a draft.
F5/context/Search refreshes its draft-aware heading/ID outline.

View changes retain selections, source ownership, active subview, reading anchors,
font/zoom and source horizontal offset. Reading restoration is approximate after
layout reflow. Entire EPUB retains resource-specific context; auxiliary HTML/CSS
views remain independent. Docking captures context before the outermost layout
mutation and restores after nested moves finish. No layout operation commits text.

Each chapter keeps its page, its selection and its view (Design, Code or Split) over a
visit to another chapter, book or workspace. In Entire EPUB a chosen tab, the commands
for the previous and the next tab, a closed tab and Open in the list of drafts bring
the chapter to the screen at the place where it was read last, or at its beginning.
Undo and Redo show the change they make when the reader has scrolled away from it.

## Linking sources

Sync supports Original + Revision, PDF + Original, PDF + Revision, or all three.
Locked follows navigation; Manual retains independent positions until Sync now
(Ctrl/Cmd+Shift+J). Changing mode/group itself does not align sources. Missing or
hidden members retain their preference. The active source supplies the request;
selection ownership and typing focus remain local. Late requests cannot overwrite
newer navigation, edits, source replacement or a changed synchronization context.
The control in the middle of the divider between compared panes holds Sync now, a
lock that switches Locked and Manual and stays highlighted while locked, and an
options menu with the modes, groups and Split scrolling link. The pane a reader
scrolls or clicks leads. The navigation map of both books is built once in the
background per set of books and drafts; requests wait for that build, report that
synchronization is being prepared, and later scrolls do not restart it.
While the leader keeps scrolling, a waiting locked synchronization takes the
latest reading when its interval ends, so followers move during the scroll. With
Smooth synchronized scrolling (on by default, in the synchronization menu)
followers glide: each frame closes a share of the remaining distance, never more
than a third of the viewport, a target more than three viewports away is
approached from one viewport short, and the target is measured again every frame,
so the follower lands exactly on it. A reader who scrolls a gliding follower takes
it over. Off, followers show their target at once.

Book comparisons diff regions of up to 4,000 tokens exactly. Larger regions are
first split at words that occur once in each book, in their common order, so a
whole-book comparison with many differences stays within seconds. A region without
such a word is diffed exactly while at most 10,000 of its tokens differ. Beyond
that it is one replaced passage: two texts with only common words in common have no
alignment worth reading, and the time of an exact diff grows with the square of
what differs (#63).

Book-to-book alignment uses unique semantic IDs/text context and conservative
range mapping. Code/Design use source-linked blocks and text, not proportional
scroll guesses. Optional per-source Split scrolling links semantic reading anchors;
disabling it retains independent Code and Design viewports. Unresolved positions
stay unresolved. Original, Revision and PDF keep their own zoom and layout.

The scan follows a book through a printed page marker that the page calibration
resolves. Without a marker or calibration it follows the page whose text layer
matches the passage: the scan's text is read once in the background (PDFium's
line-break hyphens rejoin words) and its words are aligned to each book with the
anchored comparison, so running headers, page numbers, OCR errors and other
paragraph or file splits do not prevent a match. A page needs eight matched words
to be located; an unmatched passage is reported instead of guessed.

The matched words also give a passage its place on the page (#740). The lines that
hold the paragraph of the caret, or the original's words of a selected change, are
tinted and underlined on the scan and brought into view; a click on a word of the
scan makes that word the place the books follow. A passage of whose words the scan
has fewer than half, and a page that is damaged or has no text layer, show the page
alone, and the status says that only the page is known.

The PDF toolbar switches between one page at a time and a continuous column of
every page. The column sizes each page from the PDF before rendering, renders only
pages near the viewport and releases distant ones; the page under the upper
quarter of the viewport is the shown page, so scrolling the column leads locked
synchronization and page navigation moves the column. Zoom, fit, night colors and
the reading position carry over between the views; reference rectangles are drawn
in the single-page view.

The selected Changes item links Code/Design ranges, Correction, Inspector and the
calibrated PDF page, honoring Manual/Locked groups. Queries, file grouping and
review filters define the visible queue; Alt+Up/Down moves within it. Unapplied
drafts keep committed comparisons visibly stale, without guessed range selection.
Cancel ends a running comparison. A book that was just opened is shown then, and its
change list stays empty and stale until the next refresh (#63).
Comparison updates reuse unchanged hunks or recompute uniquely bounded regions,
falling back to a full diff when repeats/options/baselines make reuse ambiguous.

## Page identity and PDF alignment

EPUB printed page labels, native editor sheets and physical PDF page indices are
different coordinate systems. Markers identify book/source locations; mapping
uses explicit calibrated anchors and a fallback offset, with bounds/ambiguity
reported. Calibrate/remove/reset and anchor management operate on project metadata.
A page anchor does not imply a word rectangle, review decision or PDF verification.

Status distinguishes physical PDF page, printed source label, editor sheet and
paragraph/source coordinates. Manual positions remain independent; unresolved
calibration never displays an invented match. See [PDF workspace](PDF-WORKSPACE.md)
for regions, explicit verification and background rendering.
