# Document synchronization

The discreet Sync menu below document content selects a persistent source group:
Original + Revision, PDF + Original, PDF + Revision, or all three. Command search
exposes the same choices. Hidden or unloaded sources retain their preference;
only visible, loaded members take part. Excluded sources never initiate alignment
or move as a target. Selecting a group or mode does not immediately jump.

**Locked** follows subsequent caret/paragraph navigation and vertical scrolling
in a selected book, and physical page navigation in the PDF. **Manual** keeps
independent positions until **Sync now** (Ctrl/Cmd+Shift+J). The active pane leads
alignment from its most recent caret/paragraph or reading viewport. An excluded
active pane or fewer than two visible members produces an explicit reason.

Books link through lexical matches in a navigation-only snapshot of their valid
text, including notes independently of the current comparison filter. Compact
matched-token runs retain mappings across different whitespace, inline markup,
resource names and chapter splits. Changed text maps to a nearby matched boundary
and reports that approximation. Missing text and ambiguous IDs remain unresolved.
Reading views retain a block anchor with an approximate fraction within the block;
they do not use the same pixel offset or whole-book scrollbar ratio.

A cross-file target replaces only that target's pane. Same-file linkage scrolls
existing controls. The initiating editor retains focus, selection, draft and
identity; excluded editor objects and their positions remain intact. Scrolling
keeps the target selection separate from its reading viewport. Feedback guards,
a short debounce, cancellation and snapshot generation checks prevent recursive
navigation and late background work from moving a newly active source.

Navigation snapshots are parsed/compared off the UI thread and reused while their
source strings and resources remain unchanged. Valid drafts participate without
being applied. Invalid Code/Split source cannot initiate or receive guessed source
positions and is retained verbatim; its last-valid Design preview remains usable.
Changing source, group/mode, project, or starting a file write cancels pending work.

PDF links through the original book's page markers and existing calibration.
PDF + Revision can use the loaded original as a mapping reference while leaving
its excluded pane untouched. Printed labels and physical PDF indices remain
distinct. Inverse navigation requires exactly one original marker resolving to
the physical page. Absent, ambiguous or out-of-range mappings retain the target
and report why. A page anchor provides no paragraph/word coordinates inside the
scan; PDF panning does not invent text positions or mark a change verified.

The group and Locked/Manual preference round-trip through the project. Older
`SyncScrolling=false` workspaces migrate to Manual; older `FollowPdf=false`
workspaces default to Original + Revision. The PDF-alignment checkbox updates the
same group rather than creating an independent, competing following mode.

## Continuous linkage off (DIFF-07)

Manual is the independent off switch for automatic book/PDF following. It retains
the chosen group, each pane's presentation and PDF calibration. Switching back to
Locked does not jump immediately; the next navigation in a selected source leads.
Sync now is available in either mode. Code and Design scroll through semantic
anchors across different wrapping and chapter splits; source/Design linkage inside
one Split pane remains the separate CODE-13 requirement.

Regression evidence includes matched text across different resource splits and
inline markup, Locked Code scrolling with no editor replacement, Manual movement
leaving peers fixed, and Design scrolling through both paper flows with an
independently zoomed original. Target updates suppress their own scroll/selection
callbacks rather than feeding a second navigation request back into the leader.
