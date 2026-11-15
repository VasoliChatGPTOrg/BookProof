# Validation JSON reports

Review → Report JSON and command search's Export validation JSON report save a
standalone `.json` file. The report describes the last captured committed-content
validation snapshot, not the current proofing decoration or uncommitted Code text.
Open a revision first; Validation refreshes the snapshot. Cancelling the picker
leaves the workspace intact. A failed validation can also be exported for diagnosis
and is explicitly marked incomplete with its failure message.

The versioned schema includes:

- `schemaVersion`: JSON report format version, currently 1.
- `applicationVersion`: actual BookProof build/informational version.
- `capturedProjectVersion`: session change counter at validation time.
- `validatedAtUtc` and `generatedAtUtc`: validation and export-snapshot timestamps.
- `scope`: committed revision, optionally plus the original semantic audit.
- `revisionName`, `originalName` and the captured `profile` configuration.
- `validationCompleted`, `failure`, error/warning counts and semantic `findings`.
- Findings retain category, rule name, severity, message, actual inspection location
  and details. Legitimate book markup in details is data, not rendered decoration.
- `atExport`: current session counter, changed book/profile flags and unvalidated
  revision draft paths/revisions/syntax-error flags. Draft source text is excluded.

The profile uses its existing portable JSON field names. The application version,
report schema version and session counters are separate concepts. BookProof internal
checks are identified explicitly; `epubCheckRun` remains false. A completed internal
check does not claim external EPUBCheck validation. Zero issue counts on an
incomplete run do not mean validation succeeded.

Captured findings/profile cannot change when the live profile, books, draft text
or controls subsequently change. The report identifies stale committed results and
excluded drafts instead of silently applying them or claiming they were checked.
Display-only diff colors, strike-throughs, review badges, active selections and
other Avalonia controls are never serialized. Export does not mark the project
saved, clear draft history, change review state or modify original/PDF/EPUB bytes.

Output is UTF-8 JSON written to a temporary sibling before atomic replacement.
Cancellation/failure retains an existing report and cleans the temporary file.
Only `.json` output is accepted. Known input book, source PDF and project paths,
including symbolic-link aliases, cannot be overwritten. Other file operations and
book replacement are blocked during report writing; a later draft remains unsaved
and cannot mutate the already captured export document. Failed writes restore the
controls, expose failure/retry help and allow another export attempt.

Core checks cover immutable findings/profile/draft metadata, scope and all versions,
Unicode/content detail preservation, omission of draft text/decorations, incomplete
validation, protected paths/aliases, cancellation and atomic replacement. Native
checks exercise the real report command, picker cancellation, excluded invalid
drafts, changed profiles, failed validation export, write failure/retry, concurrent
editing and file-operation exclusion. Release compilation has zero warnings/errors;
all 102 core checks and both focused native report checks pass.
