# Document tab closing

Document tabs use the document strip, independent of tool tabs. Their existing
filename, draft dot, full-path/source tooltip and accessible identity remain.
Each now has a named vector close button and a Close document context command;
Ctrl/Cmd+W and Search commands close the active book document. PDF focus does not
close an arbitrary EPUB resource.

Clean tabs close directly. A draft prompts Save project, then close / Discard this
draft / Cancel. Save includes all drafts and honors the existing project picker,
validation and atomic save behavior; canceled or failed Save keeps the tab open.
Discard affects only the selected draft. A changed session/book/draft while the
prompt is open cancels closing. Other drafts, including invalid ones, remain.

Closing changes the view, not the archive resource. Inactive editor context stays
available for reopening. The last tab can close into a Choose a document state;
explicit empty per-source lists survive the next project Save. An explicit Book
or change navigation opens the resource again. Closing a tab does not itself
persist view preferences; Save captures the current tab list as other view state.
Closed auxiliary resources leave the whole-EPUB auxiliary stack while spine
content remains part of the book. Synchronization explains unavailable closed
sources instead of silently selecting a document.

Tests added: actual close-button automation identity and inactive closure, exact
active draft/selection retention, cancel/discard/save and invalid sibling guards,
stale dialog context, Ctrl/Cmd+W, last-tab empty state, Save/reopen, and core empty
list/resource/context persistence. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
under the user's ten-feature cadence; no per-feature checks were run.
