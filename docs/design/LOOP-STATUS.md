# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Completed features | 131 of 191; 60 remain |
| Verified application source | Cleanup continuation from `d474f6f`, in this checkpoint's source commit |
| Release build | Zero warnings/errors |
| Tests | 132 core, 223 native GUI, 4 packaging, 15 CI policy/measurement/style checks passed |
| Other checks | Runner manifest/parser, actionlint, icons, generated checklist and 488 local Markdown links passed |
| Remote CI | Prepare fails before its first step; no remote verification after `437b68e` |
| Active phase | Tool panels, syntax metrics, C# 15 policy and modern comparison/collection/property cleanup; 0/10 new features |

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

This continuation starts from `d474f6f`. Find and Problems own their controls,
selection guards and rendering; 31 descriptions share accessibility helpers and
54 unused imports are removed after semantic compiler verification. FindControl
sites fell from 137 to 102. Application bytes fell from 789,955 to 788,266 (0.21%);
all source files, including the extracted components, remain in the measurement.
That byte comparison predates the requested style pass and is secondary evidence.

Primary syntax-token comparison now starts at `9c505b3`: 162,485 originally versus
163,444 after required braces/layout and modern simplification (0.59% growth,
no overall reduction). The latest step removes 44 tokens from styled `e9e62d5`.
The 95th percentile fell from 46 to 24 tokens/code line; lines above 40 fell from
769 to 228.
Identifier length has no weight. The SDK 11.0.100/C# 15 policy, IDE settings and
`scripts/format_code.py` check are applied to source/tests/tools; literal data is
preserved. CI and guest provisioning install SDK 11 alongside the net10 toolchain.

Current logs: `/workspace/work/bookproof-implementation/debt3-build-final.log` and
`debt3-{core,gui}.log`. Next mandatory feature checkpoint:
**141 completed**. No new features were taken; all previous regression cases remain.
Styled-source verification: `styled-build.log`, `styled-{core,gui,ci,packaging}.log`
and `style-verified.log` in the same log folder. All local checks pass.
The subsequent modernized source also passes `modern-build.log`,
`modern-{core,gui,ci}.log` and `modern-collection-style.log`; collection layout changes
preserve the verified syntax tokens.
GitHub run `44086957492` for `e9e62d5` failed prepare with zero steps;
test, desktop and release jobs skipped. Local results do not establish remote
verification. This blockage persists from the previous baseline run.
Preserve all completed/remaining checkbox IDs. When feature work resumes, write
tests with each feature and commit/push without per-feature execution; run the
complete suite after ten features. Enable self-hosted mode only when the user's
VMware guest runners are ready. The last remote tested commit `437b68e` passed
tests/publishing/EXE verification; uploads alone failed on storage quota.
