# CI distribution and artifact storage

GitHub Actions run [43761885418](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/43761885418)
verified commit `9a41013`: solution compilation, core/native tests, packaging tests
and the generated checklist check passed. All seven runtime publishes and packages
also passed. Every runtime failed at `actions/upload-artifact` with:

> Artifact storage quota has been hit. Unable to upload any new artifacts. Usage is recalculated every 6-12 hours.

Linux and Windows job logs confirm the same delivery failure. The newest complete
older set occupies approximately 442 MB; keeping a new seven-platform set after
every feature for 30 days causes unnecessary storage accumulation.

## Replacement policy

Every push still compiles/tests/publishes/packages supported runtimes. Main builds
replace older Actions archives for their own runtime only after their new archive
has been packaged. Archives use one-day retention; tag artifacts keep 30 days.
Only main push/manual runs from this exact workflow are eligible for rotation.
Release assets, tag archives, other branches/workflows, current-run archives and
newer runs are excluded. No source, book or project content is deleted.

A latest-main check suppresses publication from superseded commits. Per-runtime
job concurrency cancels obsolete competing jobs. Pull requests/ordinary non-main
pushes still build and package but do not store distribution archives; a manual
run can request a non-main distribution. Uploads store the already compressed
archive without redundant compression, and a rerun can replace its same-run upload.

The rotation script defaults to dry-run. CI explicitly supplies `--apply` using
an ephemeral token with Actions write permission confined to distribution jobs.
It paginates artifact/workflow metadata, limits deletion requests to avoid secondary
API limits, and emits only IDs/counts. Tests cover the exact scope, dry-run,
current/newer/tag protection, wrong identity and a main-head race.

## Recovery and verification

The first fixed run must remove accumulated eligible archives and attempt upload.
GitHub's quota calculation can lag behind deletion, as its error states. A remaining
quota rejection is still a delivery failure; do not turn upload errors into success.
If quota remains exhausted after cleanup, the repository/account owner must wait
for GitHub's recalculation or adjust the account's storage allowance/budget.

Read the exact pushed SHA's workflow/jobs through the connected GitHub GET fetch
when direct `gh` networking is blocked. Do not use the commit-workflow wrapper for
main pushes: that wrapper only returns pull-request events. Resume features only
after all required jobs, including distribution, pass. The checkpoint is mandatory
after at most ten completed features and immediately after a known CI failure.
