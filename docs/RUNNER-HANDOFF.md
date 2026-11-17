# Runner and new-chat handoff

Read AGENTS.md and this file. Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
StudioWindow is the only production UI. Preserve book/PDF bytes, valid/invalid
drafts, ownership, selection and reading positions. Push after every commit.

## Current task

Checkpoint 131 is complete: 131 implemented, 60 remaining, all 191 IDs retained
in FEATURES.md/CHECKLIST.md. The earlier cleanup and separate test-only refactor
are recorded in [cleanup measurements](CLEANUP.md).

The second architecture-debt round (`c55e95b`, against `949257d`) passes a clean Release build,
132 Core, 222 GUI, 4 packaging and 8 CI policy checks plus the supporting checks. Read
[its report](ARCHITECTURE-REVIEW.md) and [checkpoint](design/LOOP-STATUS.md) for verified
results and remaining work. It adds cached background analysis over private inputs,
bounded/shared committed history, session notifications, common command/operation
owners, shared exact XML indexing and isolated native fixtures. The requested 20%
code reduction and complete workspace/mutation-boundary redesign remain unmet;
do not describe the round as satisfying those goals or restart completed changes.

No feature was taken during cleanup. Next feature checkpoint is 141 completed:
implement one TODO and write tests at a time, commit/push without per-feature
execution, then run/fix the full suite after ten features. Record pending evidence
and the threshold in LOOP-STATUS.md. Resume the backlog when requested; do not redo
completed cleanup or features. No feature ID is completed by architecture work.

## Verification

Installed tools: /workspace/work/dotnet/dotnet,
/workspace/work/powershell-check/pwsh, /workspace/work/actionlint/actionlint.
Use these absolute paths if not on PATH; restore dependencies when needed.

```bash
dotnet build BookProof.slnx -c Release -m:1 --no-restore --nologo
dotnet run --project tests/BookProof.Tests -c Release --no-build --no-restore
dotnet run --project tests/BookProof.App.Tests -c Release --no-build --no-restore
python3 -m unittest discover -s tests/packaging -v
python3 -m unittest discover -s tests/ci -v
python3 scripts/build_feature_checklist.py --check
pwsh -NoProfile -File tests/runners/Test-ImageManifest.ps1
actionlint -shellcheck= .github/workflows/build.yml
python3 scripts/generate_icons.py --check
```

Never build concurrently or run stale binaries after a failed build. GUI filtering:
BOOKPROOF_TEST_FILTER (one substring). Logs: /workspace/work/bookproof-implementation.

## GitHub and VMware runners

Hosted run `44049144527` for `c55e95b` failed prepare with zero steps; downstream
jobs skipped. Do not infer remote test success from a push. Last confirmed remote test commit: 437b68e, with passing
publishing/EXE checks and quota-only artifact upload failure. Inspect current runs
by SHA through connector GET fetch when gh is blocked.

Both Windows and Linux runners must be VMware Pro guests, never host services.
Enable BOOKPROOF_SELF_HOSTED only after both are ready/Idle. See
[guest setup](SELF-HOSTED-RUNNERS.md) and [checksum repair](RUNNER-MANIFEST-REPAIR.md).
The earlier workspace startup failure is resolved; inspect recovered edits normally.

New-chat prompt: "Read AGENTS.md, docs/RUNNER-HANDOFF.md, docs/ARCHITECTURE-REVIEW.md and
LOOP-STATUS.md. Inspect the working tree and continue the requested phase without
redoing completed work. Keep the unmet size goal and remaining ownership/mutation
debt explicit; preserve all feature IDs and push after every commit."
