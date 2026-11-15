# Source syntax diagnostics

Source buffers retain the first current strict XHTML/XML syntax error as a
structured diagnostic: rule, message, zero-based UTF-16 offset/length and one-based
line/column. The parser's actual location is mapped with CRLF/CR/LF and Unicode
handling. Mismatched names select the reported token; unexpected characters select
the offending character; end-of-file errors use a zero-length caret range.
A well-formed document with the wrong XHTML root/namespace selects its root tag.

Opening EPUB content inspects its committed source too. Initial invalid content is
not hidden until the first edit. Discard revalidates the baseline, so an already
invalid imported baseline does not incorrectly clear its diagnostic. A valid edit
or valid accepted source clears the error; an invalid draft never replaces the
last valid preview or changes the committed resource.

Validation has a contextual **Source syntax errors** list above the existing
profile Problems. Rows identify Draft versus Committed source, role, full resource,
line/column, rule and error. Profile counters continue to describe their captured
committed check; syntax diagnostics do not claim that pending drafts passed the
profile or EPUBCheck. The list reports one fail-fast syntax error per open content
resource, not a complete schema or semantic diagnostic set. CSS editing/linting and
contextual navigation for general profile/audit Problems remain CODE-09/VALID-03.

Selecting a syntax row opens its actual resource in Code and selects the exact
range without changing the current Current HTML/Entire EPUB scope. The resource's
buffer identity, exact source and diagnostic must still match. Old rows from a
changed source/session cannot jump to a guessed position. Navigation never applies
a draft, edits another resource or writes to an original; read-only sources remain
read-only. Source status distinguishes an invalid committed source from a draft.

Core regression covers CRLF, Unicode, mismatched names, EOF, wrong root and an
invalid imported baseline followed by valid edits/Discard. Native regression covers
two invalid resource drafts, exact cross-file selection, whole/current scope,
keyboard focus, stale-row rejection, real Discard and unchanged book bytes.
