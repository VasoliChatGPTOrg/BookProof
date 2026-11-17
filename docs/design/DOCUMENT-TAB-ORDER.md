# Document tab order and opening

Drag a document title within its strip to change order. A small opacity cue marks
the dragged tab; dropping outside the strip cancels. Close buttons remain separate
from the drag handle. Context menus and Search commands provide Move tab left /
right; Ctrl/Cmd+Shift+PageUp/PageDown moves the active tab. Edge moves do nothing.
Groups remain source-specific and order is captured in the project's versioned
open-document lists.

Reordering rebuilds only tab headers, retaining live editor instances, keyboard
focus, selections, drafts and original bytes. It does not trigger a Save/Discard
prompt. Opening a cached resource captures the previous reading state and retains
all other drafts; closing still uses the scoped Save/Discard/Cancel flow described
in DOCUMENT-TAB-CLOSING.md. File operations temporarily block tab mutations.

Three native regression tests were added for command/context/keyboard reorder,
actual title dragging, source editor identity and focus, mixed valid/invalid
drafts, cached reopening/selection and independent source order after Save/reopen.
**Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
