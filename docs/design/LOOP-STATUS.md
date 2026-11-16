# Feature loop verification checkpoint

The user permits local verification while GitHub runners are unavailable. Keep
focused checks for each feature and run the complete local suite after at most
15 completed features. Fix failures before continuing, and push each commit.

| Item | Current state |
|---|---|
| Last complete local checkpoint | 115 completed features |
| Application commit checked | WORK-07 implementation in this checkpoint commit |
| Core checks | 121 passed |
| Native GUI checks | 184 passed |
| Packaging checks | 4 passed |
| CI policy checks | 7 passed |
| Runner tooling checks | Manifest/parser regression and actionlint passed |
| Next mandatory full checkpoint | 130 completed features, or earlier if a check fails |
| GitHub availability | Latest runs stop before the first prepare step, with no runner allocated; no remote test confirmation for commits after `437b68e` |
| Last remote test checkpoint | `437b68e`: tests, all publishing/packaging and Windows EXE verification passed; artifact uploads failed only on storage quota |

The full checkbox tables in [FEATURES.md](FEATURES.md) and
[CHECKLIST.md](CHECKLIST.md) remain the authoritative completion totals.
Continue independently of unavailable hosted runners; enable self-hosted mode
only after the VM runners are confirmed ready. The user is preparing them using
the [runner script repair](../RUNNER-MANIFEST-REPAIR.md).

The saved workspace layout change received an early complete checkpoint. Native
checks cover valid and invalid drafts, exact Code selections, PDF data/manual
zoom, reset retention, project reopening and minimum-width pinned panels.
GitHub run `43885461967` for `2c3ffaf` failed prepare with zero steps; test,
desktop and release jobs were skipped, so no remote test result is claimed.
