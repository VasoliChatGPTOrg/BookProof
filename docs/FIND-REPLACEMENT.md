# Replacement previews and draft transactions

Expand Replacement tools in the bottom Find panel. Replacement text is literal,
even when Find uses a regular expression: `$1` is text, not a capture substitution.
Raw source replacement can edit markup but its complete resulting XHTML must
validate. Rendered replacement escapes inserted text. Matches crossing inline
markup/entities currently explain that structured replacement is required rather
than deleting the enclosing structure; that capability remains FIND-06.

Select a result and choose Preview replace, or choose Preview replace all. The
owned dialog shows the affected file tabs, match counts, and Before/After sources.
It never edits data merely by opening. Cancel leaves everything intact. The complete source is available in each scrollable preview, initially positioned
at its first difference; the proposed source receives validation. Apply to drafts rechecks every expected source
and book identity before changing any buffer. Stale previews fail as a whole.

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
