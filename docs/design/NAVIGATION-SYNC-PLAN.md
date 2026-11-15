# Navigation and three-source synchronization priority

The user prioritized navigation and synchronization of the original PDF, original
book and revision on 14 November 2026. Finish the current FIND-01 feature, then
implement this work before unrelated editor, formatting or search features.
Keep the normal verified-feature/commit/push loop.

The user additionally requires configurable synchronization membership and modes:

| Group | Locked | Manual |
|---|---|---|
| Original + Revision | Continuous semantic linkage | Explicit Sync now |
| PDF + Original | Continuous page-anchor linkage | Explicit Sync now |
| PDF + Revision | Semantic comparison plus page anchors | Explicit Sync now |
| PDF + Original + Revision | All selected sources follow | Explicit Sync now |

SYNC-01 and SYNC-02 make these requirements explicit. The active pane initiates
manual alignment; manual navigation/scrolling otherwise retains each pane's own
position. A pane outside the selected group must never be repositioned. Persist
the group/mode, retain settings while panes are hidden, and expose the choices
through the existing discreet Sync context rather than a new permanent toolbar.
PDF linkage is page-based unless actual region coordinates exist.

1. **Locations and view continuity:** MODE-05 and MODE-06; FLOW-06. Keep source,
   resource, semantic/source offsets, directional selections and approximate
   reading positions across Code/Design/Split, scopes and mode changes.
2. **Selected change navigation:** DIFF-06, DIFF-09, DIFF-13 and FLOW-12. Connect
   the queue, both book editors, Inspector, Correction and anchored PDF page;
   cross file boundaries and retain valid selection after edits/filters.
3. **Linked scrolling and selection:** SYNC-01, SYNC-02, DIFF-07, CODE-12, CODE-13 and PDF-07. Use semantic
   anchors across different wrapping and file splits, preserve the input focus,
   and prevent recursive scrolling. Provide an explicit independent off switch.
4. **PDF page linkage:** PDF-06, PDF-07 and PDF-12. Manage calibrated anchors,
   show mapping provenance and unresolved locations, distinguish physical PDF
   indices from printed labels, and retain/reset mappings appropriately. Manual
   PDF page navigation needs a conservative inverse link to book locations.
5. **Independent presentation and usable navigation:** PDF-04, FLOW-07, FLOW-08,
   PDF-13 and WORK-04. Keep zoom independent, preserve location on reflow, and
   retain usable pane sizes and keyboard controls for all three sources.
6. **Reference boundaries and responsiveness:** verify PDF-09, PDF-11 and PDF-14
   while completing this group. A page anchor supplies no word bounding box or
   automatic verification; PDF remains read-only and rendering stays off the UI
   thread with stale-result protection.

Acceptance uses different chapter splits and wrapping, two spine files, numeric
and nonnumeric printed labels, invalid drafts, independent PDF navigation, both
page flows/scopes, and switching views with pending edits. Missing or ambiguous
anchors must remain explicit rather than jumping to an invented location.

The active backlog remains authoritative. This plan orders the work and does not
mark any listed feature as implemented.

## Verified progress

- Completed: MODE-05, MODE-06, FLOW-06, FLOW-07, FLOW-08, FLOW-12, SYNC-01, SYNC-02, DIFF-06, DIFF-07, DIFF-09, DIFF-13, CODE-12, CODE-13, CODE-16, PDF-02, PDF-04, PDF-06, PDF-07, PDF-09, PDF-10, PDF-11, PDF-12, PDF-13, PDF-14 and WORK-04.
- Every feature named in this navigation/synchronization priority group is now
  verified, including conservative diff selection/updates (DIFF-13), explicit PDF
  coordinate rectangles (PDF-09), manual verification (PDF-10), and stale
  verification identity/scope (REVIEW-11).

Use COMPLETED.md for exact verification evidence. This progress record does not
claim completion of the broader backlog.
