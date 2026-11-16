# Feature loop verification checkpoint

The user permits local verification while GitHub runners are unavailable. Keep
focused checks for each feature and run the complete local suite after at most
15 completed features. Fix failures before continuing, and push each commit.

| Item | Current state |
|---|---|
| Last complete local checkpoint | 108 completed features |
| Application commit checked | SAVE-10 implementation in this checkpoint commit |
| Core checks | 112 passed; repeated after final recovered-input output guards |
| Native GUI checks | 168 passed; 3 compatibility checks repeated after final Export/JSON protection |
| Packaging checks | 4 passed |
| CI policy checks | 7 passed |
| Runner tooling checks | Manifest/parser regression and actionlint passed |
| Next mandatory full checkpoint | 123 completed features, or earlier if a check fails |
| GitHub availability | Latest runs stop before the first prepare step, with no runner allocated; no remote test confirmation for commits after `437b68e` |
| Last remote test checkpoint | `437b68e`: tests, all publishing/packaging and Windows EXE verification passed; artifact uploads failed only on storage quota |

The full checkbox tables in [FEATURES.md](FEATURES.md) and
[CHECKLIST.md](CHECKLIST.md) remain the authoritative completion totals.
Continue independently of unavailable hosted runners; enable self-hosted mode
only after the VM runners are confirmed ready. The user is preparing them using
the [runner script repair](../RUNNER-MANIFEST-REPAIR.md).

The project-compatibility change received an early complete checkpoint. A
keyboard regression exposed a test synchronization race; waiting for the full
command task passed three focused repetitions and then all 168 GUI checks.
Final recovered-input protection for Export/JSON received another zero-warning
build, all 112 core checks, and all three compatibility GUI checks.
