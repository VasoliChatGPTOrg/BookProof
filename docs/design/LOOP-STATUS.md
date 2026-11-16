# Feature loop verification checkpoint

The user permits local verification while GitHub runners are unavailable. Keep
focused checks for each feature and run the complete local suite after at most
15 completed features. Fix failures before continuing, and push each commit.

| Item | Current state |
|---|---|
| Last complete local checkpoint | 110 completed features |
| Application commit checked | CODE-02 implementation in this checkpoint commit |
| Core checks | 116 passed |
| Native GUI checks | 174 passed; 4 layout checks repeated after final linear collapsed-anchor lookup |
| Packaging checks | 4 passed |
| CI policy checks | 7 passed |
| Runner tooling checks | Manifest/parser regression and actionlint passed |
| Next mandatory full checkpoint | 125 completed features, or earlier if a check fails |
| GitHub availability | Latest runs stop before the first prepare step, with no runner allocated; no remote test confirmation for commits after `437b68e` |
| Last remote test checkpoint | `437b68e`: tests, all publishing/packaging and Windows EXE verification passed; artifact uploads failed only on storage quota |

The full checkbox tables in [FEATURES.md](FEATURES.md) and
[CHECKLIST.md](CHECKLIST.md) remain the authoritative completion totals.
Continue independently of unavailable hosted runners; enable self-hosted mode
only after the VM runners are confirmed ready. The user is preparing them using
the [runner script repair](../RUNNER-MANIFEST-REPAIR.md).

The Code/Split layout feature received an early full checkpoint because it
affects every native source editor. Four focused native checks repeated after
the final collapsed-anchor lookup optimization. Three Light/Dark/editor-options
captures were visually inspected; source data and histories remain separate
from folding, guides, wrapping and matching decorations.
