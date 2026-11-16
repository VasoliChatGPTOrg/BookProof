# Returning floating tools

Closing a detached tool window redocks the same content at its remembered group
position instead of appending it or disposing controls. Repeating Float on an
already detached pane activates its existing window. File-write locks continue to
cancel close until the snapshot finishes. Owner closing intent is tracked so a
canceled project/window close leaves normal tool redocking enabled.

Every production pane has Search entries for Show, Dock left/right/bottom, Float,
Pin and Hide. Ctrl/Cmd+Q or Ctrl/Cmd+Shift+P therefore provides a keyboard route to
all operations without dragging; tab context menus remain available as well.

Two native regression tests were added for repeated float/close/return order,
control and source draft/selection identity, canceled owner closing, action search
coverage and direct command dispatch. **Verification pending checkpoint 131;
no per-feature build, test or verification run.**
