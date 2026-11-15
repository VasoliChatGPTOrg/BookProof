# Find representations

The compact bottom Find tool independently selects its target and representation.
**Raw source** remains the default. It searches exact source characters, including
tags, attributes, comments, hidden content and malformed drafts. **Rendered text**
searches the native proofreading text projection. Both default to case-insensitive literal matching; the
[Options menu](FIND-OPTIONS.md) configures case, Unicode whole-word boundaries and
bounded .NET regex matching independently.

Rendered proofreading text joins inline text and decodes entities. It excludes
head/script/style/template content, hidden/display-none/visibility-hidden content,
page marker labels and footnote reference/backlink labels, as the semantic
projection does. Footnote bodies are included. This is the application's proofing
projection, not unrestricted browser layout, CSS generated content or PDF OCR.
Current document searches its selected HTML resource; Revision EPUB includes all
HTML content resources, including auxiliary documents. CSS/package source requires
Raw source. Changes always searches committed change excerpts under the review
filter; the representation choice is disabled and retained while Changes is active.

Valid drafts contribute their actual current text. Invalid XHTML resources are
skipped with visible counts and detailed help; their last-valid preview never
silently substitutes for the draft. Legacy original HTML retains its existing
reader parsing policy and remains read-only. Local stylesheet snapshots supply the
same supported hidden-content filtering as the navigation/proofing projection.

Results show visible excerpts, actual source file/line/column and semantic
block/text positions. Selecting a rendered hit retains Code/Design/Split, Split's
active subview, page/continuous flow and Current HTML/Entire EPUB presentation.
The exact source range can include entities and intervening markup or hidden
inline source; Design selects the mapped visible text. Zero-length hits retain a
caret instead of expanding to the enclosing inline element. The snapshot and book
identity must still match. This navigation does not perform replacement. Cross-resource matches and text
without a reliable source range are counted explicitly instead of receiving a
fabricated selection. Original resources and unrelated drafts stay untouched.

Source parsing/CSS/projection work runs on a worker with cancellation and stale
result guards. One rendered-search worker per window bounds simultaneous model
construction; cancelled queued work does not start. Parsing already inside a
single document can finish before cancellation is observed. Results retain the
existing 1000-match cap. Source line mapping handles CRLF, CR and LF consistently;
the shared Design/navigation source-end mapper was corrected for CR-only input.

Core regression covers inline/entity ranges, attributes/comments/head/scripts,
CSS/attribute-hidden content, footnotes, original roles, invalid snapshots,
cancellation/caps, unmapped/cross-file text and CR line positions. Native regression
covers the representation selector, real draft navigation, Raw/Rendered differences,
invalid-preview exclusion and the Changes scope boundary. The prior complete GUI
run passes 141 checks; focused new behavior and all 92 core checks pass.

The navigation regression covers all 24 role/editor/flow/scope combinations, two
HTML resources, Next/Previous, precise Code/Design selections, focus, retained
drafts and original bytes, plus zero-length inline hits. Release compilation has
zero warnings/errors; the complete suite passes 93 core and 144 native GUI checks.
