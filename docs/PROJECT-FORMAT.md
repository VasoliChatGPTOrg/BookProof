# Project and workspace persistence

New `.bookproof` projects use manifest version 2. The portable archive still
contains the original/revision books, optional source PDF, comparison options,
validation profile, review state, and page mapping. Manifest version 1 projects
remain readable.

The manifest now includes a separate version 1 workspace object. An explicit
project save records:

- Edit/Compare mode, two/three-way layout, active book source/resource, and PDF
  focus. Each book source retains its own current resource.
- Each document's Code/Split/Design view, directional anchor/active selection,
  semantic/source location, reading anchor, active subview, source horizontal
  offset, source font size, zoom preference, and split ratio.
- Each source's reading resource and PDF zoom/fit/panning preferences.
- Pages/Continuous and Current HTML/Entire EPUB axes independently.
- PDF-follow and linked-scrolling preferences, optional ruler, document paper,
  selected ribbon task, collapsed ribbon state, and explicit navigator/Inspector
  visibility overrides for narrower windows or three-way comparison.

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

Structured selection/location fields are optional for existing schema 1 projects.
See [document locations](DOCUMENT-LOCATIONS.md) for UTF-16 offsets, block/ID
anchors, legacy direction recovery and malformed-location handling.

The optional split ratio defaults to equal widths for existing projects. Invalid
or non-finite ratios use a safe default/range; both halves retain a minimum width.
Resizing changes only the layout, not the shared draft, caret, selection or Undo
history. Home/double-click on the focused divider restores a balanced split.

Workspace restoration does not modify book resources, CSS, or the PDF. Global
Light/Dark/System appearance remains a local machine preference. Floating panel
geometry, complete open-tab state and recovery/autosave remain tracked separately
in the feature backlog. See [view continuity](VIEW-CONTINUITY.md) for reading-anchor
restoration, source zoom and PDF viewport persistence.

Window resizing reflows the current editors without replacing them. Below 1280
client pixels Inspector auto-hides; below 1080 the navigator also auto-hides.
Panels/command-search navigation reveals either tool and records an explicit
visibility override. Automatic panel layout clears these overrides. Wider windows
restore the prior visible pane widths within the running session; full persisted
docking geometry remains separate work. Three-way comparison continues to hide
Inspector automatically unless explicitly revealed.

Comparison content and document-view scope are separate settings. Compare →
Options → Text content chooses Main text, Footnotes/endnotes, or Main text +
footnotes. View → Presentation chooses Current HTML or Entire EPUB. Changing
comparison content recalculates the queue from committed sources without applying
pending drafts or changing the visible editor/book scope. The chosen comparison
content is also stored in the project; reviewed fingerprints remain scope-specific.

Code/Split status includes source type, the actual declared/BOM-detected encoding,
and the source caret line/column. Modified drafts explicitly say UTF-8 on Apply;
unmodified read-only originals keep their original encoding label.

Save chooses its destination before applying drafts, then temporarily disables
document/navigation input and serializes project-changing commands. The archive
is written to a unique temporary file beside the destination and replaces the
previous project only after writing finishes. Failed writes retain the previous
file, clean staging files, restore input, and display Save failed.

The editor tracks a change version. A successful write only clears the matching
version when no newer draft remains. Late updates stay open and the status says
that a snapshot was saved while newer changes remain unsaved. Applying a captured
draft also preserves a newer draft delivered by another buffer notification.
Closing during Save waits for completion before normal close/unsaved handling.
This is explicit Save behavior, not crash recovery or automatic background saving.

Save and Export have separate completion/error states. Their persistent ribbon
buttons reflect missing inputs, invalid drafts, and active writes, and provide
accessible names/help. A known validation error blocks committed-revision export;
valid pending drafts enable an attempt that applies and validates those drafts.
Saving a project is still available for inspecting a well-formed revision with
profile errors. Exporting a copy never acknowledges a project Save.

Both writes temporarily disable editing/navigation input and serialize commands.
Closing waits for export as well as Save, then performs the usual unsaved check.
Failed operations retain the previous output, restore input and show a Retry
action with the actual error across view changes. A successful retry clears that
operation's error. Late drafts remain unsaved after an exported snapshot.

The optional workspace `SyncGroup` stores one of the four supported two/three-source
groups. Hidden or missing inputs retain membership; older `FollowPdf=false` projects
default to Original + Revision. Invalid group flags fall back to legacy preferences.

The optional `SyncMode` is `Locked` or `Manual`. Older `SyncScrolling=false`
workspaces restore Manual. Mode/group changes preserve current positions; manual
alignment is an explicit command, and hidden group members retain their preference.

Split optionally retains independent `CodeReading`/`DesignReading` anchors and
resource dictionaries. `SplitScrollLinks` stores a preference for each source role;
older projects default to linked viewports and their shared reading anchor.
All new locations/fractions/resources are sanitized during restore.


`TwoWayPaneWeights` and `ThreeWayPaneWeights` optionally store separate relative
source-column widths. Positive finite lists of the expected size are normalized;
missing or malformed lists restore equal columns. `InspectorHidden` records an
explicit collapsed Inspector independently of automatic responsive pinning. Older
projects restore the existing automatic behavior and equal source columns.

`Presentations` optionally stores per-book-source paper width/height, four margins
and reflow/fixed-width preference in view pixels. Nonfinite or out-of-range values
are normalized. Missing values retain the legacy responsive reading geometry.

`StackedSplits` optionally stores a per-source Code-above-Design preference.
`DocumentViewState.SourceZoom` is a bounded Code scale factor, separate from
SourceFontSize and document Zoom. Missing settings restore side-by-side and 1x.

`GroupChangesByFile` optionally persists the review queue's role/resource grouping.
The default is false; transient queries and review filters still affect visible
results without changing comparison identities or book content.

Optional `PdfRegions` metadata records explicit normalized reference rectangles,
physical page indices and the exact PDF content hash. It is independent of EPUB
content, page calibration and review flags. Regions are validated against the
loaded scan before display; older projects have no regions.

Optional `PdfVerifications` records explicit user statements with exact change
ranges/paths/fingerprint, PDF hash/page, mapping signature, optional reference
rectangle and UTC timestamp. Display compares the current context; it does not
infer validity from a matching filename or Reviewed flag. Older projects have none.
