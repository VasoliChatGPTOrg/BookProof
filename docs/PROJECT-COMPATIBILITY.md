# Project compatibility

BookProof reads project formats 1 and 2 and writes format 2. A project is a
portable ZIP container with `project.json`, optional book payloads/assets, and an
optional original PDF. The workspace has its own version, currently 1.

## Opening a project

The candidate manifest, archive and embedded PDF are checked before asking
whether to Save/Discard/Cancel the current session. An unsupported format reports
the actual version and supported versions. Malformed JSON reports the manifest
path. Missing core review state, duplicate manifest fields/archive entries,
unsafe archive paths and unknown core-state fields produce explicit errors.
Failure leaves the candidate file, current session, pending drafts, selections
and editor controls unchanged. Cancel on a valid candidate also keeps the session.

Version 1 without workspace settings opens using safe default views. Existing
legacy HTML encoding recovery remains active. A readable book with invalid,
unknown-version or unsupported workspace settings opens with default views and
explicit warnings. Its review state, books, PDF and supported settings are kept.

## Recovering view settings

When workspace settings cannot be restored completely, the title status and Save
help explain compatibility-copy behavior. The first Save suggests
`review-compatibility-copy.bookproof`. The original project is protected from
being overwritten, including relative-path and symbolic-link aliases.

This protection is enforced by the core writer before creating a temporary file
and again before atomic replacement. The UI checks it before applying drafts.
Export and validation-report output also keep this input protected, including
after a compatibility copy has been saved. Choosing the protected input cannot
apply pending edits, acknowledge Save, or
change the input. Save to a different filename creates an ordinary current-format
copy with the recovered views and selected edits. The original remains available
for a compatible BookProof version. Reopening the copy needs no recovery.

Warnings concern view recovery; they do not mean BookProof has interpreted newer
workspace fields. Core review/profile data with unknown fields is rejected rather
than silently reset.

## Unknown optional data

Unknown top-level manifest properties are retained as JSON extension data.
Unconsumed, canonically named archive attachments are retained byte for byte on
subsequent saves. Neither is executed or interpreted as book content. A retained
attachment that conflicts with a newly written entry blocks Save instead of
silently choosing one. Unknown fields inside the core review/profile schema are
not treated as safe optional extensions.

## Verification

Core regressions cover format-1 migration, format-2 round trips, unsupported and
missing versions, malformed/ambiguous manifests, unknown core fields, duplicate
and unsafe archive entries, extension/attachment retention over repeated saves,
workspace recovery, protected-input aliases and explicit copies. Native checks
exercise candidate validation before prompts, invalid PDFs, Cancel/Discard,
retained editor identity/selections/drafts, and protected-input Save before Apply.
