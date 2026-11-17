# Document context through tool layout changes

DockWorkspace now brackets layout mutations with nested transactions. Studio
captures all rendered source reading/selection state before the first mutation,
suppresses intermediate reflow/scroll captures and restores reading after the
final mutation. Direct engine calls, drag/context actions and pane reveal share
the same lifecycle, including group-pin visibility changes. Project/preset restore
uses its existing guarded restoration instead of capturing obsolete intermediate
positions.

Tool moves do not rebuild source panes. Multiple cached HTML/CSS views retain
renderer/zoom/selection state, read-only permissions and drafts independently;
invalid sibling drafts are never applied by moving a panel. CSS and inactive HTML
reopen through their own cached context.

Two native tests were added for direct-engine docking with live HTML/CSS selection
and scroll context, original resource bytes, invalid sibling drafts, view axes and
nested transaction notification counts. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
