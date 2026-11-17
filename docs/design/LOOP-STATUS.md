# Verification and cleanup checkpoint

| Item | Current state |
|---|---|
| Completed features | 131 of 191; 60 remain |
| Verified application commit | `671cc85` (src unchanged by subsequent test refactor) |
| Release build | Zero warnings/errors |
| Tests | 127 core, 218 native GUI, 4 packaging, 7 CI policy passed |
| Other checks | Runner manifest/parser, actionlint, icons and generated checklist passed |
| Remote CI | Prepare fails before its first step; no remote verification after `437b68e` |
| Active phase | Application/docs and separate test refactor complete; 0/10 new features |

Verified batch: WORK-01, WORK-03, WORK-05, WORK-06, WORK-09, WORK-08,
WORK-02, SAVE-08, DIFF-05, DESIGN-08. Checkpoint repairs covered Inspector
visibility metadata and hidden Find refresh across edits and project replacement.
Logs: `/workspace/work/bookproof-implementation/batch-131-verified-{core,gui}.log`.

Application/docs cleanup and the separate test refactor pass the complete checks.
All 127 core and 218 GUI case names/order are retained; src tree
`3cd42c597060ea358f727245e17da687375c443a` is unchanged in the test phase.
See [measurements](../CLEANUP.md) and [runner handoff](../RUNNER-HANDOFF.md).
Next mandatory feature checkpoint: **141 completed**. No new features were taken.
GitHub run `43991835122` for `671cc85` failed prepare with zero steps; downstream
jobs skipped. Local results do not establish remote verification.
Preserve all completed/remaining checkbox IDs. When feature work resumes, write
tests with each feature and commit/push without per-feature execution; run the
complete suite after ten features. Enable self-hosted mode only when the user's
VMware guest runners are ready. The last remote tested commit `437b68e` passed
tests/publishing/EXE verification; uploads alone failed on storage quota.
