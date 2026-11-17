# Verification and cleanup checkpoint

| Item | Current state |
|---|---|
| Completed features | 131 of 191; 60 remain |
| Verified application commit | Application/documentation cleanup commit (this checkpoint) |
| Release build | Zero warnings/errors |
| Tests | 127 core, 218 native GUI, 4 packaging, 7 CI policy passed |
| Other checks | Runner manifest/parser, actionlint, icons and generated checklist passed |
| Remote CI | Prepare fails before its first step; no remote verification after `437b68e` |
| Active phase | Separate test-only refactor; application frozen |

Verified batch: WORK-01, WORK-03, WORK-05, WORK-06, WORK-09, WORK-08,
WORK-02, SAVE-08, DIFF-05, DESIGN-08. Checkpoint repairs covered Inspector
visibility metadata and hidden Find refresh across edits and project replacement.
Logs: `/workspace/work/bookproof-implementation/batch-131-verified-{core,gui}.log`.

Application/docs cleanup passes the same complete checks. See [measurements](../CLEANUP.md).
Next: capture its commit/src tree boundary, refactor tests without changing the
application, validate and push. See [runner handoff](../RUNNER-HANDOFF.md).
Preserve all completed/remaining checkbox IDs. When feature work resumes, write
tests with each feature and commit/push without per-feature execution; run the
complete suite after ten features. Enable self-hosted mode only when the user's
VMware guest runners are ready. The last remote tested commit `437b68e` passed
tests/publishing/EXE verification; uploads alone failed on storage quota.
