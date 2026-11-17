# Original PDF workspace

Three-way Compare shows the read-only scan as a full source column alongside
Original and Revision. PDF has independent physical page, fit width/page, zoom and
pan. It never becomes an XHTML merge target; local Code/Design/Split actions belong
to books. Two-way/Edit hides the scan while retaining bytes, calibration and view.
Project reopen restores its physical viewport before following resumes.

Replacement validates size, readability and nonempty page count before prompting
or replacing current state. Failure retains the old scan. Success resets anchors,
offset, regions, verification and fit/page/viewport, with an explicit message.
Unrelated book drafts survive an unsaved PDF replacement. Locked following can
then use the current book location; Manual remains independent.

## Rendering and appearance

PDFium rasterization/PNG encoding and display decoding run on workers. At most two
conversions run concurrently; identical in-flight source/page requests coalesce.
The LRU retains four encoded pages or 48 MiB; oversize results display uncached.
The decoded display bitmap and input bytes have separate lifetimes. Rendering hides
the stale page, reports progress and leaves book editing available. Failed pages
remain unavailable and offer Retry, retaining the page's normalized viewport.
Generation/source-epoch guards reject late results after navigation/replacement or
close. Native workers finish without unsafe aborts; disposed views ignore results.

PDF night colors transforms a display copy, independent of app theme and EPUB
paper. Original raster input/cache and PDF bytes remain intact; turn it off when
checking actual scan colors. The preference persists in the project.

## Reference rectangles and verification

Set PDF reference rectangle (scan context menu/Search) accepts X/Y/width/height
percentages from the actual image's top-left. Only valid explicit coordinates show
an overlay; opening, scrolling, calibration and change selection never invent one.
The overlay follows zoom/pan and is bound to the exact PDF SHA-256 and physical page.
It is project metadata, not OCR, automatic word matching or proof of equivalence.
Clear removes that page's annotation; replacing a scan resets regions.

Verify selected change against PDF records an explicit manual user statement for
a committed change and successfully rendered page. It is independent of Reviewed.
Pending revision drafts must be resolved. If calibration resolves another page,
show that page or fix calibration first; unresolved mapping can use manual page
context. The action also clears a current statement.

Records bind fingerprint, exact paths/ranges, comparison scope, PDF identity/page,
mapping provenance, optional rectangle and UTC time. Reopening/navigation never
refreshes the timestamp. Changed ranges, mapping, scope or rectangles invalidate
applicability; Inspector labels an identifiable old statement stale. Re-verifying
supersedes the statement for that original anchor/scope. Restoring the exact old
context can make the original record applicable again. EPUB/PDF bytes are untouched.

Source dividers and nested book Split dividers retain independent proportions;
see [workspace](WORKSPACE.md) and [navigation](NAVIGATION.md).
