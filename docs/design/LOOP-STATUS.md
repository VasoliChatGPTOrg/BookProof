# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Completed features | 131 of 191; 60 remain |
| Verified application source | `c55e95b`; later verification notes change documentation only |
| Release build | Zero warnings/errors |
| Tests | 132 core, 222 native GUI, 4 packaging, 8 CI policy passed |
| Other checks | Runner manifest/parser, actionlint, icons, generated checklist and 487 local Markdown links passed |
| Remote CI | Prepare fails before its first step; no remote verification after `437b68e` |
| Active phase | Second architecture-debt round; unmet size/ownership goals recorded; 0/10 new features |

Verified batch: WORK-01, WORK-03, WORK-05, WORK-06, WORK-09, WORK-08,
WORK-02, SAVE-08, DIFF-05, DESIGN-08. Checkpoint repairs covered Inspector
visibility metadata and hidden Find refresh across edits and project replacement.
Logs: `/workspace/work/bookproof-implementation/batch-131-verified-{core,gui}.log`.

The earlier application/docs cleanup and separate test-only refactor are recorded
in [cleanup measurements](../CLEANUP.md). The next architecture round adds cached
background analysis, shared/bounded history, mutation notifications, common command
and operation owners, exact XML indexing and isolated native cases. Read its
[results and open limits](../ARCHITECTURE-REVIEW.md) and [runner handoff](../RUNNER-HANDOFF.md).
The 20% code-reduction goal is not achieved; the document workspace and mutable
compatibility APIs still need further decomposition. Do not mark those goals done.

Final logs: `/workspace/work/bookproof-implementation/debt2-build-final.log` and
`debt2-{core,gui}-final-verified.log`. Next mandatory feature checkpoint:
**141 completed**. No new features were taken; all previous regression cases remain.
GitHub run `44049144527` for `c55e95b` failed prepare with zero steps;
test, desktop and release jobs skipped. Local results do not establish remote
verification. This blockage persists from the previous baseline run.
Preserve all completed/remaining checkbox IDs. When feature work resumes, write
tests with each feature and commit/push without per-feature execution; run the
complete suite after ten features. Enable self-hosted mode only when the user's
VMware guest runners are ready. The last remote tested commit `437b68e` passed
tests/publishing/EXE verification; uploads alone failed on storage quota.
