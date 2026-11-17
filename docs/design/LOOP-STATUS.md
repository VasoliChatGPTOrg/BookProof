# Feature loop verification checkpoint

The user now requests ten-feature implementation batches. Write tests with each
feature and commit/push it without per-feature verification. After every ten
features, run the complete build/test/check suite and fix failures before starting
the next batch. Record pending verification explicitly.

| Item | Current state |
|---|---|
| Last complete local checkpoint | 121 completed features |
| Application commit checked | SAVE-02 implementation in this checkpoint commit |
| Core checks | 123 passed |
| Native GUI checks | 195 passed |
| Packaging checks | 4 passed |
| CI policy checks | 7 passed |
| Runner tooling checks | Manifest/parser regression and actionlint passed |
| Next mandatory full checkpoint | 131 completed features (10 after the current checkpoint) |
| GitHub availability | Latest runs stop before the first prepare step, with no runner allocated; no remote test confirmation for commits after `437b68e` |
| Last remote test checkpoint | `437b68e`: tests, all publishing/packaging and Windows EXE verification passed; artifact uploads failed only on storage quota |

The full checkbox tables in [FEATURES.md](FEATURES.md) and
[CHECKLIST.md](CHECKLIST.md) remain the authoritative completion totals.
Continue independently of unavailable hosted runners; enable self-hosted mode
only after the VM runners are confirmed ready. The user is preparing them using
the [runner script repair](../RUNNER-MANIFEST-REPAIR.md).

The project-state change completed the already-running verification checkpoint
before the new cadence took effect: combined review/PDF/profile state, independent
HTML/CSS tab lists, inactive selections, replaced-input cleanup and malformed core
state rejection passed. GitHub run `43894638159` for `8061871` failed prepare with
zero steps; test, desktop and release jobs were skipped.

## Current implementation batch

**10 / 10 features since the verified checkpoint.**

| Feature | Implementation | Verification |
|---|---|---|
| WORK-01 | Document tab closing, scoped draft prompts and empty view persistence | Pending checkpoint 131 |
| WORK-03 | Title drag, context and keyboard tab ordering; cached resource opening | Pending checkpoint 131 |
| WORK-05 | Production docking, floating, hiding and pinning of live tools | Pending checkpoint 131 |
| WORK-06 | Floating command/input locks and live hidden/docked tool updates | Pending checkpoint 131 |
| WORK-09 | Original-slot redocking and per-pane keyboard/Search actions | Pending checkpoint 131 |
| WORK-08 | Portable dock groups/presets and monitor/DPI-safe floating placement | Pending checkpoint 131 |
| WORK-02 | Nested docking transactions preserving HTML/CSS reading and drafts | Pending checkpoint 131 |
| SAVE-08 | Validate replacement candidates before guarded draft decisions | Pending checkpoint 131 |
| DIFF-05 | Noncolor difference shapes and contextual accessible legend | Pending checkpoint 131 |
| DESIGN-08 | Clipboard, invalid-preview and export review-mark isolation | Pending checkpoint 131 |
The batch is implemented and pushed. Run the complete checkpoint now and fix all
failures before beginning the requested cleanup phases. No more features should
be taken from the backlog until that cleanup is complete.

After this batch and all fixes, pause feature work for the requested application
refactor and documentation reduction, then refactor tests without changing the
application. See [RUNNER-HANDOFF.md](../RUNNER-HANDOFF.md).
