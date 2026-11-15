# Validation scope and freshness

Validation inspects the committed revision under the active profile. When an
original is present, the same Problems list also includes the original/revision
semantic audit, including removed/moved page markers and footnote relationships.
Counters count actual problem rows rather than duplicate class/metadata summaries.

The scope caption records the project change version captured by the check. This
is the editing session's change number, not an EPUB metadata edition. Review/PDF
changes can advance the project without changing the already checked book.
Changing a book or profile invalidates the corresponding result snapshot.

Pending source/Design drafts are explicitly labelled **Drafts not validated** in
both the bottom tool window and Inspector. The caption distinguishes pending and
invalid drafts and identifies the last committed check. Running Validation never
silently applies a draft. After an explicit Apply, the refreshed check covers the
new committed revision and updates the version and problems.

Review → Validation, or command search → Validate committed revision, re-runs the
check and opens its tool window. Failed checks display **Validation failed ·
results unavailable**, clear the old problem counters/list, expose the actual
failure, and disable export until the problem can be validated. An incomplete
profile reports the missing configuration field instead of claiming zero errors.
A successful retry clears the failed/stale state and restores actual counters.

These checks do not change original/revision content, apply pending drafts, or
acknowledge a project Save. Scope/failure messages also have accessible text and
tooltips; stale state uses explicit words and weight, rather than color alone.

The caption explicitly identifies these as **BookProof internal checks** and says
**EPUBCheck not run**. See the [external EPUBCheck workflow](EPUBCHECK.md) for the
separate final-export check and the boundary between conformance and proofreading.
