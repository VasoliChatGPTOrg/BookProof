# Original PDF workspace

The production three-way Compare workspace gives the original PDF a full central
source column alongside Original and Revision. Its header identifies the read-only
scan and filename. It has independent physical-page input/navigation, fit controls
and zoom. The PDF is not a thumbnail or a hidden tab.

The three columns start with equal star widths. Inspector automatically collapses
at narrower widths to retain readable central sources; explicit panel commands can
restore it. Two-way hides the PDF column without removing the loaded scan or its
calibration. Source column resizing and keyboard controls are described below. General tool
docking remains separate backlog work.

PDF-02 acceptance is covered by the native full three-way capture and GUI checks
for three distinct source headers, equal initial columns, an actual rendered Image,
independent controls and unchanged PDF bytes. Minimum-width coverage checks the
same three full sources with secondary panels collapsed.

## Reference-only boundary (PDF-11)

Focusing PDF identifies the source as read-only, including its physical page. The
local Code/Split/Design controls disappear, and their commands reject PDF context
with an explicit request to select a book source. PDF has its own page/fit/zoom
controls and never becomes a third XHTML merge target.

Code/Design selection, source buffers and corrections remain book operations. EPUB
insertions/deletions retain their own text decorations; the scan is a rendered
reference image. Page alignment supplies no automatic word/paragraph rectangle or
editing overlay. Navigation, zoom and view changes preserve the PDF input bytes.

The GUI checks exercise actual PDF toolbar focus, command availability, attempted
editor commands, both book contexts and unchanged scan/source data. Pending book
drafts retain their input owner when the PDF context is activated.

## Retention and replacement (PDF-12)

Two-way/Edit hides the scan while retaining the PDF bytes, calibration anchors,
numeric offset, physical page, zoom/fit and normalized viewport. Showing three-way
again restores those values. Project reopening also restores the actual physical
viewport, rather than inheriting the visible rectangle from the previously open
project or scan.

A replacement is checked for input size and a readable, nonempty page count off
the UI thread before any current scan state is replaced. Failure retains the old
PDF, name, calibration and view. A successful replacement resets explicit anchors,
fallback offset, page and fit/viewport preferences, with a visible calibration-reset
message. Existing Locked navigation may then follow the current book location;
Manual remains independent. The replacement's initial render/rebuild suppresses
PDF viewport capture so the old visual controls cannot overwrite the new/reset
or project-restored position. Book drafts, selections and original bytes survive.

Native regression covers calibration retention through two-way/Edit/Compare,
rejection of invalid PDF bytes, replacement on the same physical index after
panning the previous scan, and project reopening after changing the old view.

## Background page rendering (PDF-14)

PDFium rasterization/PNG encoding and display-bitmap decoding run on workers.
The UI owns cache metadata and controls. At most two native page conversions run
at once, and repeated in-flight requests for the same source/page share a task.
A least-recently-used cache retains at most four encoded pages or 48 MiB of PNG
data. An individual result above that byte budget is displayed without caching;
the current decoded display bitmap and input PDF have separate lifetimes.

A requested page shows **Rendering PDF page N…** while its old image is hidden.
Book editing and selection remain available. A failed page remains explicitly
unavailable and offers **Retry page**, also exposed through command search. Failed
renders are not cached. Retrying preserves the current page's normalized viewport;
moving to a different physical page starts at its own initial position.

Display generations reject late page results. Replacing/opening a source retires
its cache epoch; late workers cannot cache data in the new scan or replace its
image. Closing disposes cache/display state and ignores outstanding results.
Native conversions already in progress finish on workers; no unsafe native-thread
abort is attempted. Source bytes remain unchanged by rendering, zoom or retry.

Regression checks use blocked workers and distinct generated page images to verify
UI responsiveness, real Code editing during a pending page, request coalescing,
LRU count/byte limits, oversize bypass, failure/retry, old-page ordering, source
replacement and closing. The full native Skia GUI suite also exercises the actual
PDFium sample pipeline, fits/zoom, calibration and persisted viewport restoration.

## Source column layout (PDF-13)

The dividers between PDF, Original and Revision are focusable. Drag to resize, or
use Left/Right arrows in 24-pixel steps. Home or double-click balances all visible
source columns. **Panels → Resize source columns** focuses the first divider;
**Balance source columns** and both commands are also in command search. They are
unavailable with only one visible source. Width constraints retain a usable minimum
as the window changes size. Two-way and three-way star weights are stored separately
and survive reflow, mode changes and project reopening.

Inspector's close control and **Panels → Hide Inspector** explicitly collapse it;
its preference is persisted. **Panels → Inspector**, command search or selecting
binary resource metadata reveals it again. Automatic panel layout clears explicit
hiding/pinning and restores responsive behavior. At minimum width, secondary panels
collapse automatically unless pinned. Resizing/hiding operates on the existing
layout and preserves live book editor instances, drafts and selection; it does not
replace a source or change PDF calibration.

## Independent editor groups (WORK-04)

Compare provides an Original group and a Revision group; three-way adds the
reference-only PDF group. Each book retains its own active resource, zoom and
Code/Design/Split choice. Split creates a nested Code/Design divider inside that
book's group. Resizing/balancing the source groups does not change this nested
ratio, and resizing a nested Split does not change the surrounding source weights.
Source focus selects the correct contextual commands and read-only/editable role.
Switching two-/three-way retains the book buffers and each group's presentation.

Native acceptance composes Original Code, Revision Split and PDF at the same time,
changes both levels of dividers by keyboard, checks actual editor identity and
pending draft/selection, changes input ownership between the groups, and hides the
PDF while retaining the book session. Free tool-window docking, arbitrary tab
rearrangement and floating remain separate WORK requirements.

## Coordinate-backed reference regions (PDF-09)

Right-click the scan or use command search → Set PDF reference rectangle. Enter
X/Y/width/height as percentages of the actual scanned image from its top-left.
Only an explicit valid nonempty rectangle creates a highlight; a page anchor,
selected text change, PDF opening or synchronization never invents a word box.
These are manually supplied coordinates, not OCR output or automatic word matching.

The view-only overlay follows the image during zoom/pan and appears only on its
recorded physical page. It is bound to the SHA-256 identity of the exact PDF bytes.
Its project metadata survives hide/show and reopening; replacing a scan resets the
regions. Invalid, missing or different-source coordinates are not displayed.
Clear reference rectangle removes the current page's annotation. Selecting a
rectangle never marks a review decision or PDF verification and never changes
EPUB markup, original resources or the input PDF bytes.

## Explicit PDF verification (PDF-10)

PDF alignment → Verify selected change against PDF records the user's explicit
manual comparison of a committed change with the successfully rendered scan page.
It is independent of Accept/Reviewed. Opening a scan, linking pages, scrolling and
reference rectangles never create this statement. Pending revision drafts must be
applied/discarded first. If a calibrated source marker resolves to another page,
show that physical page or correct its calibration before recording verification.
An unresolved marker can use the explicitly selected scan page as manual context.

The record binds the change fingerprint and exact original/revision ranges and
paths to PDF content identity, physical page, mapping provenance, optional reference
rectangle and a UTC timestamp. Inspector labels it as manual verification. The
same action clears an existing current record. Verification remains associated
with its recorded page when the viewer moves elsewhere, and survives project
reopening. Changed context never becomes an automatic new verification; replacing
the scan resets these statements. EPUB/PDF bytes and Reviewed status are untouched.

## Verification identity and staleness (REVIEW-11)

A prior statement is current only when change identity, exact source ranges/paths,
comparison scope, PDF content/page, mapping provenance and reference rectangle
still match. Inserting unrelated revision text before a hunk can retain its stable
original fingerprint for navigation, while moving its revision range invalidates
PDF verification. Editing the hunk, recalibrating its page or changing the manual
reference rectangle likewise prevents that statement from being inherited.

Inspector explicitly labels prior verification as stale when its original anchor
is still identifiable. Re-verifying supersedes the previous statement for that
original anchor within the same comparison scope. The timestamp is never refreshed
by navigation or reopening. Restoring the exact recorded context can make its old
statement applicable again; it remains the original timestamp, not a new decision.
