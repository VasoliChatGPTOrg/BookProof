# Source position and page numbering

The existing global status line identifies the active source's supported paragraph
and printed EPUB label. In three-way mode it also shows the selected physical PDF
index and total. A paginated Design view adds **Editor sheet N/total**; Continuous
has no sheet number. Source Code retains its separate line/column and encoding
status in the local document context.

These numbers describe different things:

- **EPUB p.** is the literal printed label of that source's page marker. Roman and
  other nonnumeric labels stay intact. Original and Revision can have different
  labels; revision status does not substitute the original PDF mapping label.
- **PDF page N/total** is the selected physical scan index. It can differ from the
  book's label and remain independent in Manual mode.
- **Editor sheet N/total** is view-only Design pagination and changes with width,
  zoom and flow. It never changes printed markers or exported markup.
- **Paragraph (¶)** counts supported rendered blocks in the identified resource,
  consistently with the paragraph Inspector. Heading paragraphs are included.

Reading navigation is labeled **Reading** and does not move or reinterpret the
stored caret. When its resource differs from the active input file, the status
includes the reading filename. Accessible help and a tooltip expose the complete
source path, marker key and numbering meaning without a new permanent toolbar.

With PDF focused, inverse calibration must identify one original marker before a
printed label/document/paragraph is claimed. Missing or ambiguous inverse mappings
remain explicit. A page link supplies no word coordinates or automatic verification.
Invalid Code immediately clears a formerly known printed position; its last-valid
preview is not treated as an offset into the invalid draft.

Book lookup uses cancellable, debounced navigation snapshots off the UI thread.
Changing source, resource or physical page discards obsolete results. Position
updates read model/view state and never apply a draft, mark a review decision or
reposition another pane.

## Numbering in navigation (FLOW-07)

Book outline landmarks now identify pagebreak entries as **EPUB page label**.
Numeric, roman and other printed labels are preserved, even when a marker has no
ID. The stored source offset still targets the exact marker, rather than searching
for its label text. Accessible help explains that this is neither an editor sheet
nor a physical PDF index. Ordinary headings and ID landmarks retain their existing
labels and source navigation.

PDF page controls select physical indices. Rendered Design sheet numbers belong to
view-only pagination and appear only in Pages; Continuous and Code do not acquire
synthetic physical-page numbering. The status and navigation therefore name the
numbering system instead of silently substituting one kind of page for another.


Source-local position lookup also covers auxiliary HTML outside the comparison
projection. Its own DOM page markers provide literal printed labels (including
multiple no-ID markers); inherited note/reference labels remain a fallback. This
source-local label has no physical scan-page claim without the separate original
PDF calibration and cross-source navigation mapping.
