# Validation problems and source navigation

The Validation panel separates errors, warnings, and suggestions with text,
distinct icons, counts, and a severity filter. Each finding shows its description,
rule, location, and expandable details when available. Informational findings
use the suggestion presentation; the application does not invent suggestions
when the checker supplies none. Failed validation shows unavailable results
instead of successful zero-error counters.

Arrow keys browse the list without moving editor focus. Enter, double-click, or
**Open source** opens the selected finding in Code. Draft syntax diagnostics
remain separately labeled and navigate their own exact draft version.

Element findings retain UTF-16 ranges and line/column coordinates from the exact
serialized committed text. Mapping checks the parsed tree against the inspected
DOM and excludes injected preview styles. It does not search for an ID or guess
between duplicate IDs. A mismatched or generated tree falls back to an explicitly
labeled resource location. Inline CSS findings point to their style element;
external CSS and package metadata findings open their resource without claiming
an exact rule range. Book-wide findings explain that no single location exists.

Semantic findings navigate the affected source: removed page markers open the
read-only original, while added/changed markers and footnote references open the
revision. Ambiguous marker identities use resource-level navigation. This action
does not change review decisions or PDF verification.

Navigation rejects replaced validation snapshots, changed books/profiles, and
changed committed source. A pending draft in the target resource blocks navigation
to a committed offset and explains how to proceed. Unrelated drafts, source
bytes, and original read-only protection remain intact. Captured source text is
excluded from JSON serialization; exported validation reports still contain only
the explicitly defined report fields.

Verification includes Unicode/CRLF and duplicate-ID ranges, serialized dirty DOMs,
injected styles, CSS resource fallback, semantic source sides, severity filtering,
keyboard/button activation, read-only originals, and stale/pending draft guards.
