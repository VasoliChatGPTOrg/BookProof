# Tool command and update continuity

DockWorkspace reuses pane content and stable tab identities. Production selection
callbacks now ignore bubbled child selection events; floating activation updates
the selected pane identity. Find tracks its real pane across regions and floating
windows rather than a hardcoded bottom-tab index. Hiding does not dispose its
controls or source buffers; revealing refreshes the current search context.

Detached windows forward unhandled Save, Apply, Find, command-search and shared
Undo/Redo shortcuts to StudioWindow. Handled textbox shortcuts stay local. Existing
file-write locks disable detached inputs and reject docking/hiding/window-close
mutations until the snapshot finishes. Validation continues to use the same
profile/findings controls after moving. Pane menus opened from Search have an
attached fallback anchor even when the View ribbon is not currently rendered.

Three native regression tests cover draft search after moving/hiding/floating,
live profile findings, native detached-window Save shortcuts, preserved control
identity and file-write/close locks. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
