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

Next is the **separate test-only refactor**: capture the current src tree hash,
reduce fixture duplication/split monolithic suites, preserve assertions/case order,
run the full suite and commit/push. Do not modify src during that phase. No new
feature batch until cleanup finishes. Then implement one TODO and write tests at
a time, commit/push without per-feature execution, and run/fix the complete suite
after ten features; record pending verification and threshold in LOOP-STATUS.md.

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
completed features. Keep the application frozen during the test-only refactor."
