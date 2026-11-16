# Saved workspace layouts

View → Workspace → Layouts and Search commands provide Edit, Compare and PDF
3-way slots. Loading an empty slot uses its defaults. Save current layout replaces
the current mode's slot in memory and marks the project unsaved; Save project
persists it in the portable `.bookproof` file. Slots belong to the project.

Each slot remembers navigator/inspector pins and visibility, panel dimensions,
selected tool tabs, ribbon tab/collapse, independent two/three-source widths, and
the current resource's Code/Design/Split choice, split direction and ratio for
each book source. Applying a slot uses those source settings on the currently
open resource. Non-HTML resources remain Code-only.

Edit defaults to the revision, Home ribbon and Book navigation, with bottom tools
hidden. Compare defaults to two books and Correction. PDF 3-way requires all
three sources and initially hides the inspector to leave room for documents.
Reset current restores defaults without deleting any saved slot. Find, Validation
and Correction commands can reveal bottom tools again after an Edit reset.

Layouts do not contain book text, draft snapshots, reading locations, selections,
PDF mappings/page preferences, scope, flow or theme. Switching layouts captures
and restores the existing reading state without applying valid or invalid drafts.
Automatic responsive visibility still applies unless a panel is pinned; pinned
panels share a bounded width budget at the minimum window size.

Sizes and tab indices are normalized on restore. Unsupported saved layout
versions use defaults, explain recovery and require a compatibility copy instead
of overwriting the original project. This feature saves the current fixed-panel
workspace; unrestricted docking and floating integration remain separate TODOs.

Verification covers malformed sizes, independent cloned slots, portable project
round trips, future-version recovery, real native command dispatch, Code
selection, valid and invalid sibling drafts, read-only originals, PDF bytes and
manual zoom, reset retention, bottom-tool reopening and constrained pinned panels.
