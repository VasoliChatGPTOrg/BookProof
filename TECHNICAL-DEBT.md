# BookProof technical debt register

## Current status

Verified source `d91f737`. This register lists only open debt. Resolved items
and findings are removed; their history remains in git and in the
[verification checkpoint](docs/design/LOOP-STATUS.md), which also records test
counts, packages and GitHub Actions status.

One item remains: the size target TD-13 is open. TD-01 through TD-12 and
TD-14 through TD-16 are resolved; TD-12 is accepted as resolved with its
visual sign-off left to a later review by a person.

| ID | Status | Remaining work |
| --- | --- | --- |
| TD-13 | Open | 227,853 application syntax tokens at `f781f5f` against the target of at most 173,474, so 54,379 must be removed. |

## Open findings

### TD-13 Size target

The target was redefined at `b83bfb6` to at most 173,474 application syntax
tokens, 20% below the 216,843 measured then. Generated accessors and RESX/JSON
count. Measure actual removal of duplicated behavior, simpler branches and
methods split along responsibility boundaries; identifier length, moving data
to resources and minification do not count. Reproduce with
`python3 scripts/measure_codebase.py --baseline b83bfb6`.
