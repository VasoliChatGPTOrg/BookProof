# Feature loop verification checkpoint

The user permits local verification while GitHub runners are unavailable. Keep
focused checks for each feature and run the complete local suite after at most
15 completed features. Fix failures before continuing, and push each commit.

| Item | Current state |
|---|---|
| Last complete local checkpoint | 106 completed features |
| Application commit checked | `0517f6d` |
| Core checks | 106 passed |
| Native GUI checks | 163 passed; three source-theme/overview checks repeated after final URL/automation-peer refinements |
| Packaging checks | 4 passed |
| CI policy checks | 7 passed |
| Runner tooling checks | Manifest/parser regression and actionlint passed |
| Next mandatory full checkpoint | 121 completed features, or earlier if a check fails |
| GitHub availability | Latest runs stop before the first prepare step, with no runner allocated; no remote test confirmation for commits after `437b68e` |
| Last remote test checkpoint | `437b68e`: tests, all publishing/packaging and Windows EXE verification passed; artifact uploads failed only on storage quota |

The full checkbox tables in [FEATURES.md](FEATURES.md) and
[CHECKLIST.md](CHECKLIST.md) remain the authoritative completion totals.
Continue independently of unavailable hosted runners; enable self-hosted mode
only after the VM runners are confirmed ready. The user is preparing them using
the [runner script repair](../RUNNER-MANIFEST-REPAIR.md).

The theme/editor change received an early full checkpoint because it affects all
Code/Split surfaces. Five native dark captures were also regenerated, checked for
unchanged sample bytes and visually inspected after the final URI-color fix.
