# Runner and new-chat handoff

Read AGENTS.md and this file. Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
StudioWindow is the only production UI. Preserve book/PDF bytes, valid/invalid
drafts, ownership, selection and reading positions. Push after every commit.

## Current task

Checkpoint 131 is complete: 131 implemented, 60 remaining, all 191 IDs retained
in FEATURES.md/CHECKLIST.md. Application/documentation cleanup is complete and
passes a clean Release build, 127 core, 218 GUI, 4 packaging, 7 CI checks plus
runner, actionlint, icons, checklist and local Markdown link checks.
See [cleanup measurements](CLEANUP.md) and [checkpoint](design/LOOP-STATUS.md).
[Architecture review](ARCHITECTURE-REVIEW.md) records the remaining ownership,
state and scaling debt; its recommendations have not been implemented.

The separate test refactor is also complete: the same 127 core/218 GUI cases pass
in identical order, with all prior assertions retained. Application boundary:
`671cc85`, src tree `3cd42c597060ea358f727245e17da687375c443a`; the test phase
changes no application files. Both phases pass the complete local suite. The
measurement report records actual reductions and the missed 30% application target.

No feature was taken during cleanup. Next feature checkpoint is 141 completed:
implement one TODO and write tests at a time, commit/push without per-feature
execution, then run/fix the full suite after ten features. Record pending evidence
and the threshold in LOOP-STATUS.md. Resume the backlog when requested; do not redo
completed cleanup or features.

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

Hosted runs have failed prepare before its first step; do not infer remote test
success from a push. Last confirmed remote test commit: 437b68e, with passing
publishing/EXE checks and quota-only artifact upload failure. Inspect current runs
by SHA through connector GET fetch when gh is blocked.

Both Windows and Linux runners must be VMware Pro guests, never host services.
Enable BOOKPROOF_SELF_HOSTED only after both are ready/Idle. See
[guest setup](SELF-HOSTED-RUNNERS.md) and [checksum repair](RUNNER-MANIFEST-REPAIR.md).
The earlier workspace startup failure is resolved; inspect recovered edits normally.

New-chat prompt: "Read AGENTS.md and docs/RUNNER-HANDOFF.md, inspect the working
tree and LOOP-STATUS.md, and continue from the recorded phase without redoing
completed features. Cleanup and the separate test refactor are complete; continue the requested TODO work."
