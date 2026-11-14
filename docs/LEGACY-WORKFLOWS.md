# Historical interface and existing core semantics

The original MainWindow and its styles have been removed from the application.
This document preserves the previous interface's workflow descriptions and core
semantics. StudioWindow is the only production UI. [COMPLETED.md](design/COMPLETED.md)
tracks migrated behavior; [FEATURES.md](design/FEATURES.md) tracks remaining work.
A historical description is not a claim that every command is already connected
in the new workspace.

## Workspace, ribbon, and tabs

The previous File ribbon opened books, PDF, and projects. Review contained
comparison filters; View reopened hidden panels/reset the layout. Ctrl+F1
collapsed the ribbon, and selecting its tab expanded it.

Differences, EPUB files, Original, Revision, HTML editor, Inspection, PDF source,
and Corrections were tabbed panels. Dragging titles moved/reordered panels across
left, center, right, and bottom groups. Dragging outside floated a native window;
the tab menu also exposed dock/float/hide commands. Closing a floating window
redocked it. Splitters resized groups and the layout persisted locally. The
initial layout displayed original/revision side by side with PDF as another tab
in the right group.

## HTML editing and EPUB structure

The resource tree listed spine order, archive paths, headings, and IDs. Searching
filtered files/headings. Selecting a file opened source; selecting a heading/ID
navigated to its source offset. Multiple documents retained drafts. Originals and
noncontent resources such as OPF/CSS/images were read-only; revision XHTML was
editable.

Edit change in HTML opened the selected change's resource; inspection could also
navigate to source. An asterisk marked unapplied drafts. Apply all HTML drafts or
Ctrl+Enter/Cmd+Enter validated every draft before changing the revision. Invalid
XHTML retained the unchanged book and identified the failing file. Successful
application refreshed comparison/validation, reset review markers, and supported
Undo. Discard current draft affected only that buffer.

Save project and Export EPUB first applied HTML drafts. Pending drafts could be
viewed, but correction and Undo required application/discard first. Replacing a
revision, opening another project, or closing offered save/discard/cancel.
The old source editor was plain text, not a WYSIWYG browser. Export remained
subject to the active validation profile.

## Text comparison

The reader used neutral typography with headings, italic, and bold. It did not
reconstruct arbitrary source CSS as a browser would. Original deletions and
revision additions were distinguished visually. The Changes list, search, and
Previous/Next or Alt+Up/Down navigated to corresponding blocks.

Comparison projected complete books in spine order, independent of matching
resource names/counts/splits. Tags, CSS classes, and technical source formatting
were excluded from lexical comparison. Unicode NFC normalization equated
canonically equivalent spelling, while diacritics, punctuation, numbers, and case
remained significant. Whitespace/soft hyphens were configurable; line-break
hyphenation was not removed automatically.

Text projection respected display:none, hidden visibility, and hidden attributes;
Include hidden exposed them for inspection. Scripts never executed. Generated
CSS content/counters were reported separately rather than treated as source text.
Complex tables, formulas, SVG, and images required separate structural inspection.

Correction showed the selected hunk. Mark reviewed changed only review state.
Restore source text restored the baseline hunk; Apply correction changed revision
text nodes and recalculated differences. Inline elements remained intact rather
than converting the whole EPUB to plain text. Undo restored session snapshots.
Edits crossing XHTML resource boundaries were rejected. Empty elements left by
text deletion were not automatically removed.

## Footnotes

The engine recognizes epub:type noteref/footnote/endnote and equivalent ARIA
roles. It checks targets, backlinks, duplicate identifiers, and unreferenced notes.

Main text excludes footnote bodies and reference labels. Footnotes compares only
note bodies, excluding backlink labels. Main + footnotes compares main text first,
then note bodies in first-reference order. Relocating a note body therefore does
not create a large false deletion/insertion in the main text. Semantic inspection
still reports changes to labels, counts, links, text, and reference context.

Preserved IDs are the preferred association. If missing/changed, reference order
is a fallback rather than proof of identity; reordering requires manual review.
Note chips open associated content. Unmarked notes represented as ordinary
paragraphs cannot be reliably identified automatically.

## Page markers and PDF mapping

The engine recognizes epub:type pagebreak and role doc-pagebreak. Labels come
from aria-label, title, data-page, then marker text. Identity includes resource
path and ID, so repeated labels remain separate markers.

A marker inside a word neither inserts a space nor splits the lexical word.
Semantic inspection reports added/removed markers, label changes, and surrounding
text changes. Context changes may be valid OCR corrections; they request review
rather than automatically proving an incorrect move.

The previous selected-change navigation used the latest preceding original page
marker. Numeric mapping is PDF index = printed page + Offset, with physical PDF
indices starting at one. Page chips and original page inventory could navigate
through the same mapping.

Offset accounts for covers/front matter. Calibration links a selected EPUB marker
to the currently displayed physical PDF page; multiple anchors define segments
for inserted/missing sheets. Roman/nonnumeric labels require an anchor. Reset
anchors retains the global offset. No PDF OCR or automatic proof of page-text
equivalence is implied.

## Structure, styles, and validation

Original and revision have separate structure/heading, element, class, attribute,
CSS selector/declaration, footnote, page-marker, and metadata inventories.
Semantic comparison reports page, note, and metadata changes. Inspection reports
can be exported as JSON.

The JSON validation profile controls allowed elements, attributes, classes, CSS
properties, and metadata. Adopting original classes makes baseline classes
permitted while new revision classes remain visible. Inline styles are reported
separately. Scripts, executable URLs, event handlers, external resources, and
broken note links are errors. Unapproved classes and most aesthetic choices are
warnings.

BlockExportOnErrors defaults to blocking revision/semantic errors, including
removed page markers and changed footnote counts. Users can explicitly change
the profile. Internal checks are not a complete EPUBCheck implementation.

## Persistence

Portable .bookproof ZIP projects contain both books, optional PDF, review state,
validation profile, and page mapping. HTML assets travel with the project. EPUB
export writes a revision copy; review state remains in the project.

Unchanged resource bytes remain intact. Only edited XHTML is replaced. Applied
source drafts preserve source layout with UTF-8 declarations; later text-node
corrections serialize XHTML and can change technical attribute/XML formatting.
ZIP container/compression bytes are regenerated. Review never changes the original.
