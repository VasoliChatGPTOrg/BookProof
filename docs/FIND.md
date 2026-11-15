# Find targets

Ctrl/Cmd+F opens the bottom Find in EPUB tool window and focuses its query. The
target selector is independent of Current HTML/Entire EPUB document presentation:

- **Current document:** the active original/revision file, including its current
  source draft. An original remains read-only.
- **Revision EPUB:** all textual revision resources, including XHTML, auxiliary
  content, CSS and package/navigation sources. Open drafts take precedence over
  committed source. Binary resources are excluded, and unreadable text resources
  are counted with details rather than hiding otherwise valid results.
- **Changes:** committed comparison excerpts under the active All/Pending/Reviewed
  filter and comparison content scope. The Changes search and Find query stay in
  sync while this target is selected; clearing the query clears that text filter.

Raw source searches exact source characters, including markup and malformed drafts.
Rendered text searches visible proofreading text across inline markup. The
[Options menu](FIND-OPTIONS.md) exposes case, Unicode whole-word boundaries and
bounded .NET regex matching without accent stripping or normalization.
[Replacement tools](FIND-REPLACEMENT.md) preview changes to editable revision drafts
and provide explicit batch Undo. Rendered replacement preserves intervening inline
markup and skips hidden/reference text rather than replacing the whole source span.

Each source result includes its role, actual file, line/column and read-only
status. Rendered results also identify their semantic block/text position. Raw
results open Code; rendered results retain the target's Code/Design/Split editor,
including Split's active subview. Both retain page/continuous flow and Current
HTML/Entire EPUB scope, reveal the actual range and focus its editor. A resource
without a stored editor inherits its source's prior editor. Previous/Next,
F3/Shift+F3 and Enter navigate results. Changed source snapshots and replaced books
cannot receive an obsolete rendered location; run Find again to refresh it.
Changes results select the corresponding review-queue item.

Searching does not apply drafts, edit books, acknowledge Save, or search PDF scan
pixels. Current document explains PDF focus; Revision EPUB remains independently
searchable. Source work uses immutable snapshots off the UI thread, with debounce,
cancellation and generation guards. Results are limited to 1000 with an explicit
truncation indicator. Search remains local and needs no network service.
