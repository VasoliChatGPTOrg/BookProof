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

The initial implementation is literal, case-insensitive raw-source search. It
preserves diacritics and does not normalize composed/decomposed Unicode. Source
results may match markup; the scope caption says so explicitly. Rendered-text
search, configurable case/word/regex options and replacement remain separate
backlog features. Replacement controls remain disabled.

Each source result includes its role, actual file, line/column and read-only
status. Selecting it opens Current HTML/Code and selects the exact source range.
Previous/Next, F3/Shift+F3 and Enter from the query navigate results. A changed
source cannot receive an obsolete match range; run Find again to refresh it.
Changes results select the corresponding review-queue item.

Searching does not apply drafts, edit books, acknowledge Save, or search PDF scan
pixels. Current document explains PDF focus; Revision EPUB remains independently
searchable. Source work uses immutable snapshots off the UI thread, with debounce,
cancellation and generation guards. Results are limited to 1000 with an explicit
truncation indicator. Search remains local and needs no network service.
