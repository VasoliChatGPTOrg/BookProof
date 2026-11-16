# Source editing options

Code and Split preferences now include resource-local word wrap, indentation
columns (2–8), spaces/tabs, folding, indentation guides and paired-tag/bracket
highlighting. Font/scale, Split orientation and the optional source overview
remain in the same dialog. Apply/Cancel stay visible while its fields scroll.
No permanent toolbar or view switchboard is added above the document.

Preferences are independent for each Original/Revision resource and survive
project save/reopen. Older workspaces default to four-column spaces, no wrap,
folding/guides off, and matching highlights on. Changing preferences retains
source drafts, shared history, selection, document scope and page/continuous flow.
These settings never produce book markup or CSS.

## Indentation and wrapping

Native Tab and Shift+Tab use the current resource's indentation settings through
the shared draft/history model. They edit source whitespace and can be undone
with the regular Undo command. Read-only originals and CSS/resources retain
their write protection. Preferences do not convert existing tabs or reindent the
book automatically.

Word wrap operates in both a single source and the whole-EPUB Code stack. It is
independent of Design line breaks, document paper, page flow and comparison.
Optional guide lines follow native monospace metrics, indentation columns and
scroll offsets; only visible lines are drawn.

## Folding and matching

Enable folding for a resource, then use the native gutter markers, editor
Folding submenu, or command search. Toggle current fold also has
Ctrl/Cmd+Shift+F. Collapse/Expand source folds affect the current resource only.
A caret on an XML start tag targets its own content, including multiline opening
attributes. A caret in content targets the smallest containing fold.

Complete multiline XML elements and CSS brace blocks can fold. XML parsing
respects namespaces, quoted attributes, comments and CDATA, with DTD loading and
external resolution disabled. CSS lexical analysis excludes comments, strings,
escapes and URL payloads; it does not claim to validate CSS. Mismatched/incomplete
regions are never invented. Folded offsets track consecutive edits before the
region. Explicit source navigation expands containing folds to reveal its target.
Collapsed regions belong to the current live editor; folding preferences are the
persisted state.

Matching XML names and CSS delimiters receive outline decorations in the current
theme. Ctrl/Cmd+Shift+M retains full XML tag navigation; Ctrl/Cmd+Shift+B selects
the paired CSS delimiter or XML tag. Read-only CSS supports this inspection.
Decorations, folding and themes do not change the document or draft history.

## Analysis and limits

Debounced immutable snapshots run on at most two analysis workers. Typing
cancels older requests. Source generations, editor ownership, view cleanup and
window lifetime guard all results; retired editors cannot apply late output.
Changing source immediately removes stale folding regions and decorations.
Invalid XML keeps the draft and last-valid Design preview; its folding/matching
status explains the failure without inventing source structure.

Each snapshot stores at most 6,000 folds and 6,000 pairs. Reaching the limit is
identified in the source status and tooltip. Explicit full XML tag navigation
remains available. CSS bracket commands report an indexing-limit failure when
no mapped pair is available. Source layout analysis is separate from book
validation and does not Apply or Save drafts.

## Verification

Core regressions cover exact UTF-16/CRLF ranges, namespaces, quote/comment/CDATA
lookalikes, CSS escapes/URL payloads/mismatches, cancellation, bounded region
storage, legacy defaults, clamping and project persistence.

Native regressions cover independent Original/Revision/CSS preferences, real
Tab/Shift+Tab and shared Undo, current-tag folding, tracked offsets during burst
edits, hidden-target line navigation, actual Light/Dark decorations and gutter
brushes, invalid drafts/last-valid preview, retired-editor safety, keyboard CSS
pair navigation, whole-EPUB wrapping and reachable dialog actions.

Native captures: [preferences](design/implementation/source-preferences.png),
[Light editor](design/implementation/source-options-theme-light.png), and
[Dark editor](design/implementation/source-options-theme-dark.png).
