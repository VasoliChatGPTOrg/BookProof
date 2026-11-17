# BookProof runner handoff for a new chat

Read this file and AGENTS.md, then continue the existing task. This is an agent
handoff, not an instruction to restart the project or install a runner on the host.

## User requirements

- Speak Serbian to the user. All code, comments and Markdown are English. Preserve
  book/localized data in its original language.
- StudioWindow is the only production UI. Preserve source/PDF bytes, read-only
  originals, valid and invalid drafts, selections and reading positions.
- Implement one TODO at a time; add meaningful tests, commit and push main after
  each implementation. Do not run per-feature builds/tests/checks. After every ten
  features, run the complete suite and fix failures before another batch.
- Finish the current ten-feature batch and its fixes first. Then stop feature
  implementation for the requested technical-debt work below.

## Next phases after the current batch

1. Refactor application code and reduce duplication, dead code and redundant
   comments. Prefer clearer organization with genuinely less code, not minification
   or moving code out of the measured tree. Aim for at least 30% less handwritten
   application code if feasible without removing behavior. Record an honest baseline
   after the feature batch, scope exclusions and the final reduction. Tests must pass.
2. Consolidate and shorten documentation; remove repeated narratives and obsolete
   detail while retaining necessary setup, current requirements and evidence. Keep
   this handoff concise and current. Preserve the complete TODO checkbox history.
3. Validate the application refactor and commit/push it. Record the application-tree
   commit/hash as the boundary before the next phase.
4. Refactor tests separately, reducing repeated fixtures and test plumbing while
   retaining meaningful behavior and regression coverage. Do not change application
   files during this phase. Run all tests and push the separate changes.

Do not begin these cleanup phases before the current batch's ten items and fixes
are complete. Do not claim a 30% reduction unless measurements demonstrate it.

## Current execution state

Repository: `/workspace/BookProof`, branch `main`.
The authoritative current batch and verification checkpoint are in
`docs/design/LOOP-STATUS.md`; the generated tables in FEATURES.md and CHECKLIST.md
include all completed and remaining IDs. Implemented items may be marked pending
verification until the ten-feature checkpoint.

Current batch: all ten items are implemented/pushed (WORK-01, WORK-03, WORK-05,
WORK-06, WORK-09, WORK-08, WORK-02, SAVE-08, DIFF-05, DESIGN-08). There are now 131
implemented features. The mandatory checkpoint is in progress. Build is clean and 127 core checks
pass. Initial GUI checks found Inspector-hidden metadata regressions; those and
two production-docking checks now pass after repair. A full GUI pass reached
216 passing checks and found one hidden-Find cache bug. That is fixed, with two
focused checks including same-version project replacement passing. A final full
GUI/core pass is still required. After all checks pass, begin the requested cleanup phases
instead of taking another TODO. See LOOP-STATUS.md and the live working tree.

The verified baseline is SAVE-02 commit `51f56cb`: 123 core, 195 native GUI,
4 packaging and 7 CI checks, manifest/parser, actionlint and icon generation passed.
Subsequent batch changes have tests written but have not been built/run by design.

## Tools and verification

SDK: `/workspace/work/dotnet/dotnet`.
PowerShell: `/workspace/work/powershell-check/pwsh`.
Actionlint: `/workspace/work/actionlint/actionlint`.

At the batch checkpoint, build sequentially before running the current binaries:

```bash
/workspace/work/dotnet/dotnet build BookProof.slnx -c Release -m:1 --no-restore --nologo
/workspace/work/dotnet/dotnet run --project tests/BookProof.Tests -c Release --no-build --no-restore
/workspace/work/dotnet/dotnet run --project tests/BookProof.App.Tests -c Release --no-build --no-restore
python3 -m unittest discover -s tests/packaging -v
python3 -m unittest discover -s tests/ci -v
python3 scripts/build_feature_checklist.py --check
/workspace/work/powershell-check/pwsh -NoProfile -File tests/runners/Test-ImageManifest.ps1
/workspace/work/actionlint/actionlint -shellcheck= .github/workflows/build.yml
python3 scripts/generate_icons.py --check
```

Restore dependencies if the environment changed or the recorded NuGet cache path
is unavailable. Do not build concurrently or run stale binaries after a failed
build. Native tests support BOOKPROOF_TEST_FILTER for targeted repair. Complete the
full suite after fixes. Logs/captures are under `/workspace/work/bookproof-implementation`.

## GitHub and VM runners

Push after every commit. Latest GitHub runs fail prepare before the first step;
subsequent test/publish jobs are skipped. No remote verification after `437b68e` is
confirmed. Use the GitHub connector GET fetch for run/job details when gh is blocked.
Do not enable BOOKPROOF_SELF_HOSTED until the user's VMware guest runners are ready.
Both Windows and Linux runners belong in VMware Pro guests, not on the host.
The Ubuntu checksum repair is documented in `docs/RUNNER-MANIFEST-REPAIR.md`.

Suggested first message in the new chat: “Read AGENTS.md and
`docs/RUNNER-HANDOFF.md`, inspect LOOP-STATUS.md and the working tree, then continue
from the recorded step. Finish the current batch and fixes before the application,
documentation and test cleanup phases. Do not redo completed work.”
