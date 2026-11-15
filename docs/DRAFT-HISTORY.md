# Shared Code and Design draft history

A resource has one SourceBuffer, baseline, draft, validation state, dirty flag and
Undo/Redo history. Code, Design and both Split subviews edit this same buffer.
Changing view, flow, scope, theme or layout does not create an independent document
or reset its history. Recreating controls restores their content from that buffer.

Ctrl/Cmd+Z, Ctrl/Cmd+Shift+Z, Ctrl/Cmd+Y, the History ribbon, command search and
Code/Design context menus use document history. The Code editor and Design text
boxes do not maintain competing native typing stacks. Search queries and other
non-document fields retain their own text-control behavior. AltGr combinations
are not treated as document Undo shortcuts. A keyboard Undo in an original source
is explicitly read-only and cannot undo a revision behind it.

The active resource's draft history takes priority. An Undo can therefore reverse
a Design edit from Code, or reverse a Code/structural/formatting/completion edit
from Design, even after leaving Split and returning. Code controls stay live when
undoing from Code. Undoing while typing in Design restores its paragraph editing
focus after rebuilding that view. Unrelated resource drafts are never applied or
discarded. Ribbon/command help distinguishes an available document edit from a
committed book transaction, and context-menu document actions cannot fall through
to another scope if their draft history becomes unavailable.

Invalid source is also undoable. Each invalid history state retains its matching
last-valid preview rather than showing a future valid state after Undo. A new edit
drops only the active resource's redo branch; assigning identical source does not
create a history entry or dirty the session. History stores minimal text patches,
not a complete valid XHTML snapshot per keystroke. It retains up to 256 transitions
and an 8 MiB changed-text/invalid-preview budget, keeping the latest edit even when
that one edit exceeds the budget. History is in-memory, not serialized in projects.

Apply commits drafts through EditingSession's book transaction history and starts
a new document-history boundary. A concurrently typed remaining draft is rebased
as one transition from the newly committed source. Discard and book transaction
restoration reset document history. Once no applicable document edit remains,
Undo/Redo can use the existing committed book transactions; unresolved drafts
still block that book-level operation. The explicit multi-file Undo replacement
continues to restore its batch atomically and refuses to erase subsequent typing;
full unified cross-resource operation history remains EDIT-16/REVIEW-12.

Core checks cover invalid-preview restoration, redo branching, no-op assignments,
read-only/foreign buffers, discard/commit boundaries, concurrent Apply and bounded
retention. Native checks alternate Code/Design edits and keyboard/ribbon Undo/Redo,
switch through Code/Design/Split, repair an invalid draft through Undo, preserve
other drafts and committed bytes, and retain the existing Apply/book Undo policy.
