# Project format and preservation

A `.bookproof` file is a portable ZIP with `project.json`, optional before/after
book payloads, loaded standalone assets and source PDF. It retains comparison
options, validation profile, review fingerprints, PDF mapping/regions/verification
and workspace state. Either book or PDF can be absent; a single revision restores
Edit. Projects can move after input files are removed. Remote/unimported assets
are not automatically embedded. Exported EPUB is a separate output.

## Versions and recovery

The reader supports manifest 1/2; writers use 2. Workspace, layout presets and
docking have independent version 1 schemas. Core JSON uses strict field/duplicate
validation; unsupported manifest versions, missing review state, malformed JSON,
unsafe/duplicate archive entries and unknown core/profile fields fail explicitly.
The candidate archive/books/PDF are validated before the current session's
Save/Discard/Cancel prompt. Failure or Cancel preserves live controls and all drafts.
PDF replacement also validates before its scoped prompt and preserves unrelated
book drafts when replacing without Save. Tab Discard affects only that tab.

The optional `references.json` entry holds the reference schemes and textual coordinates
in its own format version 2 ([reference coordinates](design/reference-coordinates.md)), which adds
the provenance of captured coordinates (#607); a version 1 entry of #606 is read and migrated. It is
written only when the project defines one, and a newer or invalid entry fails loading.

Missing legacy views use defaults. Invalid/future workspace or docking settings
recover readable books/review data with warnings and require a compatibility copy.
Save suggests a different filename; the original remains protected against Save,
EPUB export and report output, including aliases and after saving a copy. Core
checks destination protection before staging and again before replacement; UI
checks before applying drafts. Unknown top-level optional JSON and canonical
unconsumed attachments are retained, not interpreted/executed. Attachment conflicts
block Save. Unknown core review/profile data is rejected rather than reset.

## Workspace state

Explicit Save stores:

- Mode, two-/three-way, focused source/PDF, independent current resources and
  ordered open HTML/CSS tabs. An explicit empty tab list restores an empty view.
- Per-resource Code/Design/Split, active subview, directional semantic/source
  selection, reading anchors, source horizontal offset, document zoom, Code font/
  scale/wrap/indentation/folding/guides/matching/overview and nested Split ratio.
- Pages/Continuous and Current HTML/Entire EPUB; per-source paper/reflow/margins;
  independent Code/Design reading anchors and linked-scrolling preference.
- Sync group/mode, legacy follow flags, PDF page/zoom/fit/viewport/night colors,
  optional ruler, document dark paper and Changes file grouping.
- Ribbon task/collapse, responsive panel overrides, separate two-/three-way source
  weights, live tool placement/order/visibility/pins/selections/floating geometry,
  and saved Edit/Compare/PDF workspace slots.

Restoration reconnects session/UI to the same normalized workspace. Missing paths/
IDs are removed, offsets bounded, invalid enums/nonfinite geometry defaulted and
monitor/DPI bounds fitted. Legacy directions and shared reading anchors remain
readable. PDF restores its saved page/viewport before automatic following. Saving
copies/sanitizes views instead of moving the live selection. Transient queries and
review filters are not comparison identities. Global app appearance stays local.
These are explicit-save views, not autosave/crash recovery.

## Writes and byte boundaries

Save applies valid captured drafts as a transaction, stages an archive beside the
destination and replaces it atomically. EPUB/report writers share the same staging,
flush, revalidation and cleanup path. Busy commands serialize writes and lock input;
close waits. Failures retain previous output, restore input and show Retry with the
actual error. A successful matching-version Save acknowledges that snapshot only;
newer drafts remain unsaved. Export never acknowledges project Save.

Known original/revision/PDF/project paths, normalized and symlink-resolved, are
protected from export/report overwrite. Portable archives do not retain external
source paths, so this protection covers identities known in the current session.
Choosing/canceling the destination precedes draft application.

A recovery version is a project archive with `drafts.json` and `version.json` beside it. Its
`source.pdf` is missing: all versions of a workspace share the scan as one file in their folder, which
`version.json` names (#63). A version that names none holds its scan in the archive, as earlier releases wrote it.

Unedited EPUB resources retain their bytes; ZIP compression/timestamps/layout may
change. EPUB mimetype stays first and uncompressed. Unedited standalone HTML retains
its original encoding/BOM/declaration/line endings. A plain text reference is stored
as its file holds it, and its paragraphs are derived again at every opening: empty
lines and form feeds separate them, or line ends when it has no empty line. Edited
documents use UTF-8 with
normalized declarations; DOM edits can change quoting/markup whitespace/empty-tag
spelling. Empty non-void elements have explicit closing tags. Unrelated resources
remain untouched. Exact lexical commands preserve bytes outside their listed edits.

Version 2 stores standalone main content only in its book payload and linked assets
separately, preventing stale asset copies from overriding edits. Version 1 recovery
restores an original main asset only when the payload is demonstrably its UTF-8
re-encoding; edited payloads remain authoritative. PDF data remains unchanged by
rendering, appearance, calibration, regions or manual verification metadata.
