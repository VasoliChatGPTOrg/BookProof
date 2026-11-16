# Semantic comparison options

Compare → Options and Search commands expose checked switches for Ignore
whitespace, Ignore soft hyphens and Include hidden text. Main text, Footnotes and
Main text + footnotes remain independent of Current HTML / Entire EPUB display
scope. Defaults ignore whitespace and soft hyphens, and exclude hidden text.

Ignore whitespace drops whitespace tokens from semantic comparison. Word
boundaries, punctuation, case and numbers remain significant. Ignore soft hyphens
removes U+00AD only from comparison keys; ordinary hyphens still count. Include
hidden text includes content hidden by the supported CSS/HTML visibility rules;
script/style code stays excluded. No switch changes source characters, executes
content or downloads resources.

The menu marks nondefault normalization as Custom. Tooltips and accessible help
state the precise behavior and summarize all active choices. Changing a switch
recalculates comparison from committed sources, marks project settings unsaved and
preserves current drafts, selections, document flow and view scope. Pending drafts
are not silently applied or treated as compared content. Save project persists the
options. Commands explain unavailable inputs until both book sources are open.

Three native regression checks exercise the real menu click and command path,
actual whitespace/soft-hyphen changes, hidden content and excluded scripts,
independent footnote scope, exact Code selection, unrelated invalid drafts,
read-only original bytes, project reopening and unavailable-input guards. Existing
content-scope and core comparison regressions remain applicable. Source-code diff
presentation is a separate backlog item.
