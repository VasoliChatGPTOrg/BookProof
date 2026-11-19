# CI distribution and artifact storage

## Build batching and identity

The workflow concurrency group is scoped to the workflow and Git ref, with
`cancel-in-progress: false`. One active run finishes while GitHub keeps one pending
run; a newer arrival replaces the pending run. The next run therefore contains the
accumulated commits. Every job checks out the run's immutable SHA. Incoming pushes
do not cancel the active distribution or replace its sources halfway through.

The prepare job generates `major.minor.modification.build`. The first three
components come from the app project (or a `vM.m.p` tag); the final component is
`github.run_number`. Reruns retain their version, and skipped pending runs can leave
gaps. All components must fit .NET's 0–65534 version range. The full version appears
in assembly, informational and Windows file metadata and every download filename.
macOS uses its three-component short version and numeric build component, with
the complete version retained separately in the bundle manifest.

## Distributions and checks

Windows packages are a single self-contained versioned EXE. The .NET runtime,
managed/native libraries, demo books, font and license notices are bundled. Native
libraries self-extract into a runtime cache; users need no adjacent files. The
command palette's Licenses action displays embedded legal notices. Packaging
rejects external DLL/runtime dependency files instead of silently omitting them.

Windows x64/x86 CI copies only the EXE to an empty directory, launches it from a
separate working directory, and checks its four-part version, PDFium/Skia/font
loading, embedded samples/licenses, and crash-report location. Windows ARM64 is
cross-published without claiming execution on an ARM64 host. Linux x64 also runs
the dependency verification. Linux/macOS retain complete archives and checksums.
GitHub Actions adds its own ZIP transport wrapper to artifact downloads; tagged
GitHub Releases provide direct Windows EXE assets.

## Artifact replacement and manual cleanup

Main push/manual runs replace older eligible archives for their own runtime only
after packaging succeeds. Main artifacts have one-day retention; tag artifacts
keep 30 days. Rotation is restricted to this exact workflow's main push/manual
runs and known runtime names. Release assets, tags, other branches/workflows,
current-run artifacts and newer runs are excluded. An older rerun cannot replace
a newer published runtime distribution. Ordinary branch/PR runs test and package
without retaining uploads; non-main manual dispatch can retain a distribution.

To clean up manually, open an Actions run and delete its artifacts using the trash
control in the Artifacts section. Deleting the workflow run also deletes its
associated artifacts. Deleting a workflow YAML file alone does not delete stored
runs/artifacts. Release assets are separate and need not be deleted for Actions
artifact cleanup. No source or book content is involved in this cleanup.

`scripts/rotate_ci_artifacts.py` defaults to dry-run. CI supplies `--apply` using
an ephemeral token with Actions write permission confined to distribution jobs.
Deletion is paginated, scoped and throttled. Tests cover scope, dry-run, current/
newer/tag protection, run identity, and incoming pushes during a current build.

## Storage quota recovery and checkpoints

Run [43761885418](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/43761885418)
passed compilation, core/native tests, packaging/checklist tests and all seven
runtime publishes/packages. Uploads failed with:

> Artifact storage quota has been hit. Unable to upload any new artifacts. Usage is recalculated every 6-12 hours.

The cleanup run removed 21 eligible old artifacts, but retries still received the
quota response. GitHub recalculates quota asynchronously after deletion; deleting
more runs cannot force immediate recalculation. Account storage allowance/budget
settings are another owner-controlled recovery option.

The user explicitly permits continuing features while this storage quota alone
blocks delivery, provided tests pass. Keep the failed delivery visible; do not
ignore upload errors or label a quota-blocked distribution successful. Pause and
fix compilation/test/publish/package failures and unrelated upload failures. After
at most ten completed features, verify the pushed test job and inspect platform
jobs before continuing.

Read the exact pushed SHA's jobs/logs through the connected GitHub GET fetch when
direct CLI networking is blocked. The commit-workflow wrapper lists pull-request
events and must not be used to infer main push results.

## Optional self-hosted VM mode

[VMware runner setup](SELF-HOSTED-RUNNERS.md) provisions both Windows and Linux
inside guests. Unless `BOOKPROOF_SELF_HOSTED=false`, the workflow selects their custom labels for trusted
main/tag runs, uses preinstalled tools and preserves versioned downloads on guest
disks. In this explicit mode Actions artifact upload/rotation and automatic tag
release are disabled, so artifact storage quota does not block local build output.
Job summaries identify the local download path. Hosted mode retains the strict
upload failure behavior described above.
