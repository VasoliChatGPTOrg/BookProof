# Replacement previews and draft transactions

Expand Replacement tools in the bottom Find panel. Replacement text is literal.
When Find uses regex, capture/context substitution syntax such as `$1`, `${name}`,
`$&`, `$$`, or related .NET substitutions is rejected with an explicit error rather
than silently interpreting it. A literal search can insert those strings as text.
Raw source replacement can edit markup but its complete resulting XHTML must
validate. Rendered replacement escapes inserted text and edits only the matched
visible text-node contributions. Inline elements/attributes, IDs, hidden text,
page markers, noterefs/backlinks and comments remain byte-identical. Replacement
text takes the first matched text node's inline context; emptied inline elements
remain intact so semantic IDs and references are retained.

Matches crossing file boundaries, generated block separators, partial encoded
characters or otherwise unreliable text ranges are navigation-only or rejected
with a clear replacement error. Zero-length matches insert at exact source carets;
no replacement may split a Unicode scalar. Supplementary characters such as emoji
remain complete tokens in the comparison/navigation projection instead of causing
an NFC-normalization exception.

Select a result and choose Preview replace, or choose Preview replace all. The
owned dialog shows the affected file tabs, match counts, and Before/After sources.
It never edits data merely by opening. Cancel leaves everything intact. The
complete source is available in each scrollable preview, initially positioned at
its first difference; the proposed source receives validation. Apply to drafts
rechecks every expected source and book identity before changing any buffer.
Stale previews fail as a whole.

Only editable revision HTML/XHTML is eligible. Originals, CSS/package resources,
PDF scans, and Changes excerpts cannot be replaced. Replace all requires complete
results: capped, skipped or unmapped searches must be narrowed first. A draft
syntax error can be repaired by raw replacement if the resulting file validates.

A replacement batch changes source drafts, not the committed/exported book.
Existing edits in the affected drafts form the exact starting state; unrelated
drafts, including invalid ones, remain intact. **Undo replacement** restores the
entire latest batch across all affected files, including its preceding draft
state. If any affected source has subsequently changed, Undo refuses the entire
operation rather than erasing typing. A book/session replacement also invalidates
that operation. This explicit batch Undo is independent of a single Code editor's
native typing history. Apply drafts subsequently commits through the existing
transactional book history. One replacement batch is retained for this Undo.

Core checks cover adjacent multi-file matches, Unicode, preview-only behavior,
all-file validation, stale-preview atomicity, original rejection, invalid draft
repair/restoration, unrelated invalid drafts, subsequent-typing protection, and
unchanged committed bytes. Native regression opens/cancels/confirms the real
dialog, applies across files, undoes the batch, and checks original rejection.

Structured replacement checks cover nested inline tags, exact markup preservation,
hidden content, entities, note references/backlinks, page markers, repeated adjacent
matches, CRLF/numeric CR, scalar boundaries, encoded emoji carets, generated/file
boundaries and unsupported regex substitutions. Native regression applies and
undoes through Code, Design and Split while preserving editor ownership, unrelated
invalid drafts and committed resources. Release compilation has zero warnings/errors;
all 97 core checks and the focused native regression pass.
