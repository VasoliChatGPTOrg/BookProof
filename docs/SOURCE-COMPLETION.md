# Local XHTML completion

In writable revision Code/Split, Ctrl/Cmd+Space, the source context menu or command
search opens a native completion list. Enter/Tab inserts; Escape leaves the source
unchanged. Suggestions replace the complete token around the caret, including its
remaining suffix, as one shared document Undo edit. Typing more while the list is open
narrows the prefix. Completion does not apply the draft or modify another resource.

The local catalog includes:

- Element names from the active profile, narrowed for common body/phrasing,
  list, table and document contexts; closing tags use the current source stack.
- Profile-approved attribute names, excluding existing attributes, event handlers
  and undeclared prefixes. Namespace scope is tracked through the source prefix.
- Classes from the profile, committed book, active draft and parsed local CSS
  style rules, including nested rules and inline styles. Comments, declaration
  URLs and strings inside selectors are not class names. Escaped CSS selectors
  are conservatively skipped; actual class names in document content remain usable.
- Local resource paths and href fragment targets from committed EPUB resources
  plus current-resource draft IDs. Paths are relative and URL-escaped; attribute
  insertion is XML-escaped. ARIA ID references stay in the current resource.
- Unused candidate ID values in the active draft, rather than duplicate existing IDs.

This is an editing aid, not full HTML/schema validation or automatic tag repair.
Names/values can be completed in malformed or unfinished source; the normal draft
validation and Apply boundary remain authoritative. Comments, CDATA, processing
instructions, plain text and unsupported value contexts offer no suggestions.
Other resources contribute committed metadata; their unapplied drafts are not
presented as committed link targets. The list is capped at 200 entries with a
visible total and an instruction to type more.

Catalog collection is local. Source scanning, active draft parsing and CSS work run
on a worker using captured arrays/strings. Results cannot replace a changed source,
caret, editor, book, profile, session or active resource. At insertion, edits typed
inside the completion range are allowed; changes outside it or a changed
book/profile/context reject the stale item. Original, PDF, Design-only and
non-content resources cannot use this command.

Core regression covers profile/catalog inputs, common parent contexts, closing
names, namespaces, exact replacement suffixes, Unicode fragments, escaped paths,
class token lists, ID references, duplicate IDs, opaque sections and the result cap.
Native regression covers Ctrl/Cmd+Space, actual list insertion, prefix typing,
Escape, document Undo, malformed drafts, stale source/profile rejection and
original/committed/unrelated-draft preservation.

Code, Design and Split share [document draft history](DRAFT-HISTORY.md).
