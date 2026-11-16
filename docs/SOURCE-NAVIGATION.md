# Source navigation

Code and Split expose source navigation through the editor context menu and
command search. No permanent navigation toolbar is added above the document.

| Command | Shortcut | Behavior |
|---|---|---|
| Go to line and column | Ctrl/Cmd+G | Choose a 1-based line and UTF-16 column in the current draft. |
| Go to matching XML tag | Ctrl/Cmd+Shift+M | Select the paired opening/closing tag, or identify a self-closing tag. |
| Open local reference | F12 | Open the loaded book resource under the caret, optionally selecting its fragment ID. |
| Find in current source | Ctrl/Cmd+F | Open bottom Find with Current document and Raw source selected. |
| Replace in current source | Ctrl/Cmd+H | Open the same Find panel and expand/focus its replacement tools. |

Shortcuts apply while a source editor has focus. The regular Find shortcut in
Design retains its existing behavior. Original source supports navigation and
Find; replacement stays unavailable for read-only resources. Replacement uses
the existing preview, writable-target validation, and transactional Undo policy.

## Coordinates and tags

Line navigation recognizes CRLF, LF and CR line endings and refuses coordinates
outside the current source. A coordinate inside a surrogate pair moves to the
start of that Unicode scalar. Cancel leaves selection and source unchanged.
Changing the editor, source, session, caret or selection while the dialog is open
invalidates the pending jump.

Matching tags parses the current XML/XHTML, including namespaced and nested
names, quoted attributes, comments and CDATA. Invoking it again on its selected
tag returns to the paired tag. From element text it finds the innermost enclosing
element. Malformed XML produces an explicit message, never a guessed match.
Loose imported HTML can use reference navigation; matching XML tags still
requires well-formed XML.

## Local references

Place the caret inside an `href`, `src`, `poster`, or `data` attribute value.
XML entities and percent-encoded paths/fragments are decoded for lookup while
selection offsets refer to the exact source text. Imported HTML permits HTML
attribute syntax. CSS supports complete `url(...)` and quoted `@import` values,
excluding comment/string lookalikes. CSS escape decoding is deliberately rejected
with an explicit message rather than guessed.

Resolution uses only the current book's resource catalog. Absolute URLs,
protocol-relative URLs, executable/data/file URIs, escaping archive paths, and
missing resources cannot initiate a browser, filesystem read or network request.
Documents declaring a base URI require explicit Book navigation. A fragment
must identify exactly one element in the target's current draft. Invalid target
drafts, missing/duplicate IDs and duplicated HTML reference attributes produce
clear errors. Text resources open in Code on the same Original/Revision side;
binary resources open existing read-only Inspector metadata.

Source/target snapshots and editor identities are checked around worker parsing
and navigation. Pending typing is retained, unrelated drafts are not applied,
and read-only originals and committed book bytes remain unchanged.

## Verification

Core regressions exercise Unicode and all line endings, exact paired tag ranges,
XML/HTML/CSS parsing, excluded lookalikes, local resolution, missing/duplicate IDs,
archive traversal and URI rejection. Native regressions exercise real keyboard
routing, dialog cancellation/staleness/bounds, paired selections, Find/Replace
focus, cross-tab draft fragment offsets, invalid/ambiguous targets, and
read-only Original navigation with byte-for-byte preservation.
