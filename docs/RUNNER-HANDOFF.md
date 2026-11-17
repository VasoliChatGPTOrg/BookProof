# Runner and new-chat handoff

Read this file and AGENTS.md before continuing. Repository: `VasoliChatGPTOrg/BookProof`,
branch `main`; previous checkout: `/workspace/BookProof`.

## Current state

The ten-feature checkpoint is complete. Application commit `1472660` passed:
zero-warning Release build, 127 core, 218 native GUI, 4 packaging and 7 CI policy
checks; runner manifest/parser, actionlint, icon and checklist checks also passed.
Checkpoint evidence was pushed in `9c505b3`. There are 131 completed features and
60 remaining. FEATURES.md and CHECKLIST.md retain all 191 checkbox IDs.

Batch: WORK-01, WORK-03, WORK-05, WORK-06, WORK-09, WORK-08, WORK-02, SAVE-08,
DIFF-05, DESIGN-08. Repairs covered Inspector visibility and stale hidden Find
results after edits or same-path project replacement.

**Cleanup is unfinished.** The execution environment failed to start with
`failed to read executor configuration`. Shell access is unavailable despite the
provider status saying running; no retained diagnostic capture was available.
Before failure, only two unused helper prototypes were added locally:
`src/BookProof.Core/SourceText.cs` and `OutputFile.cs`. They were not integrated,
built, committed or pushed. Inspect any recovered working tree before editing;
these prototypes do not represent a completed refactor.

## Next work, in order

1. Refactor application code and consolidate documentation before taking another
   feature. Remove actual duplication, dead code and redundant comments. Aim for
   at least 30% less application code if feasible; do not minify or move code
   outside the measured scope to manufacture a reduction.
2. Baseline at `9c505b3`: 133 handwritten `.cs`/`.axaml` files under `src`,
   excluding Assets/bin/obj; 10,537 nonblank lines, 789,923 bytes. Recheck this
   baseline and measure the same scope afterward. Shared XML line mapping/readers,
   atomic output handling, source-selection operations and dialog plumbing are
   candidates, not completed changes. Retain necessary setup, requirements and
   verification evidence while shortening docs; preserve full checkbox history.
3. Run the complete suite, fix failures, then commit and push application/docs
   cleanup. Record the application commit/tree as the phase boundary.
4. Refactor tests separately, preserving behavior/regression coverage and changing
   **no application files** in that phase. Run the complete suite and push.

## Persistent instructions

- Speak Serbian; code, comments, commit messages and Markdown are English.
  Preserve book/localized data in its original language.
- StudioWindow is the only production UI. Preserve original/PDF bytes, valid and
  invalid drafts, source ownership, selections and reading positions.
- Commit and push every completed change to main.
- When feature work resumes: implement one TODO and write its tests at a time,
  without per-feature builds/tests/checks. After ten features run the complete
  suite and fix all failures. Record pending verification and the next threshold
  in `docs/design/LOOP-STATUS.md`.

## Local verification

Previously installed tools:

- SDK: `/workspace/work/dotnet/dotnet`
- PowerShell: `/workspace/work/powershell-check/pwsh`
- Actionlint: `/workspace/work/actionlint/actionlint`

Restore dependencies if needed, then build once before running current binaries:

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

Use the recorded absolute tool paths if they are not on PATH. Never build
concurrently or test stale binaries after a failed build. GUI filtering:
`BOOKPROOF_TEST_FILTER` (one substring). Previous logs:
`/workspace/work/bookproof-implementation/batch-131-verified-{core,gui}.log`.

## GitHub and VM runners

Hosted runs fail prepare before its first step; later jobs are skipped. No remote
verification after `437b68e` is confirmed. That commit passed tests/publishing/EXE
verification; artifact uploads alone failed on storage quota. Use the GitHub
connector GET fetch for Actions details when direct gh access is blocked.

Both Windows and Linux runners must run inside VMware Pro guests, never on the
host. Do not enable BOOKPROOF_SELF_HOSTED until those guests are confirmed ready.
See [runner setup](SELF-HOSTED-RUNNERS.md) and
[Ubuntu checksum repair](RUNNER-MANIFEST-REPAIR.md).

New-chat prompt: “Read AGENTS.md and docs/RUNNER-HANDOFF.md, inspect the working
tree and LOOP-STATUS.md, then continue the application/documentation cleanup.
The ten-feature checkpoint is already green. Validate and push cleanup before
the separate test-only refactor. Do not redo completed features.”
