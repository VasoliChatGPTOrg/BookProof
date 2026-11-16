# Feature loop verification checkpoint

The user permits local verification while GitHub runners are unavailable. Keep
focused checks for each feature and run the complete local suite after at most
15 completed features. Fix failures before continuing, and push each commit.

| Item | Current state |
|---|---|
| Last complete local checkpoint | 119 completed features |
| Application commit checked | UI-11 implementation in this checkpoint commit |
| Core checks | 121 passed |
| Native GUI checks | 192 passed |
| Packaging checks | 4 passed |
| CI policy checks | 7 passed |
| Runner tooling checks | Manifest/parser regression and actionlint passed |
| Next mandatory full checkpoint | 134 completed features, or earlier if a check fails |
| GitHub availability | Latest runs stop before the first prepare step, with no runner allocated; no remote test confirmation for commits after `437b68e` |
| Last remote test checkpoint | `437b68e`: tests, all publishing/packaging and Windows EXE verification passed; artifact uploads failed only on storage quota |

The full checkbox tables in [FEATURES.md](FEATURES.md) and
[CHECKLIST.md](CHECKLIST.md) remain the authoritative completion totals.
Continue independently of unavailable hosted runners; enable self-hosted mode
only after the VM runners are confirmed ready. The user is preparing them using
the [runner script repair](../RUNNER-MANIFEST-REPAIR.md).

The document-state change received an early complete checkpoint because it
updates shared tab templates and focus styles. Native checks cover selected versus
focused versus hovered tabs, active Original/Revision/PDF headers, unapplied and
invalid drafts, exact selection, shared Undo and retained read-only inputs.
The paper-ink assertion and complete headless repaint capture were rerun after
the full suite; Light/Dark captures were visually inspected.
GitHub run `43890895305` for `2cdf9eb` failed prepare with zero steps; test,
desktop and release jobs were skipped, so no remote test result is claimed.
