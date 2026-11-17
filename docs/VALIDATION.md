# Comparison, review and validation

Comparison reads committed book projections independently of markup, with explicit
Main text / Footnotes/endnotes / All content and whitespace, soft-hyphen and hidden
text options. These choices are separate from the document's Current HTML/Entire
EPUB view. Changes retain text kinds and accessible strike-through/underline cues;
Code shows author source without inserting display decorations. Modified/invalid
preview panes explain why committed diff marks cannot be applied there.

Correction shows the selected original read-only and the corresponding editable
revision. Restore applies source text; Apply & next commits before advancing.
Accept/Reviewed and Pending change project metadata only. Stable fingerprints
support review/navigation; PDF verification additionally binds exact source ranges
and scan context. See [PDF workspace](PDF-WORKSPACE.md).

Validation checks the committed revision under the active profile and optionally
compares original semantics. It records captured version/profile/scope and labels
pending drafts as unvalidated, changed books/profiles as stale and failed runs as
failed. Inspector and Validation show the same actual diagnostics, with source or
semantic locations and navigation where exact. A new check does not apply drafts.
Profile configuration errors name the missing/invalid setting.

Save and Export have separate availability, busy/error/retry states. Save can retain
well-formed content with profile errors; invalid drafts must be fixed/discarded.
EPUB export applies valid drafts, validates and blocks profile errors when configured.
Report JSON exports a frozen internal-validation snapshot, engine/scope/timestamps,
profile, counts/findings and current stale/unvalidated-draft metadata. It does not
claim pending drafts were checked or that EPUBCheck ran. Output paths protect
original/revision/PDF/project inputs and use atomic replacement.

External EPUB conformance is separate: see [EPUBCheck](EPUBCHECK.md). A successful
internal validation, project save or EPUB export is not an EPUBCheck result.
