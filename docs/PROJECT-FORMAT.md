# Project and workspace persistence

New `.bookproof` projects use manifest version 2. The portable archive still
contains the original/revision books, optional source PDF, comparison options,
validation profile, review state, and page mapping. Manifest version 1 projects
remain readable.

The manifest now includes a separate version 1 workspace object. An explicit
project save records:

- Edit/Compare mode, two/three-way layout, active book source/resource, and PDF
  focus. Each book source retains its own current resource.
- Each document's Code/Split/Design view, source selection, semantic/source
  location, source font size, and zoom preference.
- Pages/Continuous and Current HTML/Entire EPUB axes independently.
- PDF-follow and linked-scrolling preferences, optional ruler, document paper,
  selected ribbon task, and collapsed ribbon state.

Opening a project reconnects the UI and editing session to the same workspace
object. A saved PDF page is restored before automatic following resumes, so the
initial load does not jump to an unrelated default change. The restored active
source determines which local editor commands are available.

Legacy projects use sensible defaults derived from their books. Unknown or
malformed workspace versions fall back to default views with a load message;
books and review data remain available. Missing resources/IDs are discarded from
view locations, offsets are bounded, invalid enums use supported defaults, and
non-finite font sizes/zoom values cannot enter controls. Restoring/saving copies
preferences rather than mutating the live selection while saving.

Workspace restoration does not modify book resources, CSS, or the PDF. Global
Light/Dark/System appearance remains a local machine preference. Floating panel
geometry, complete open-tab state, recovery/autosave, and full semantic scroll
restoration remain tracked separately in the feature backlog.

Comparison content and document-view scope are separate settings. Compare →
Options → Text content chooses Main text, Footnotes/endnotes, or Main text +
footnotes. View → Presentation chooses Current HTML or Entire EPUB. Changing
comparison content recalculates the queue from committed sources without applying
pending drafts or changing the visible editor/book scope. The chosen comparison
content is also stored in the project; reviewed fingerprints remain scope-specific.

Code/Split status includes source type, the actual declared/BOM-detected encoding,
and the source caret line/column. Modified drafts explicitly say UTF-8 on Apply;
unmodified read-only originals keep their original encoding label.
