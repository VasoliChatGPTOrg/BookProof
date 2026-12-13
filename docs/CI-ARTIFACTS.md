# Desktop builds and releases

The single Build BookProof workflow runs the desktop/browser and Android/iOS build, Core and headless GUI tests, style and CI checks
and packaging for Windows x64/ARM64/x86, Linux x64/ARM64 and macOS x64/ARM64.
All jobs use the same commit. Per branch or tag, the active run finishes and the
newest pending run picks up accumulated pushes. Use the run's SHA when reporting
results. Windows x64/x86 execute the single EXE in isolation. Linux x64 also
checks native dependencies. The other architectures are cross-published.

## Download a build

Every successful main build and explicit `vM.m.p` build publishes a
[GitHub Release](https://github.com/VasoliChatGPTOrg/BookProof/releases). Download the
versioned Windows EXE directly, or the Linux/macOS archive and checksum.
The version is `major.minor.modification.build`. The first three components come
from the app project or version tag. The build number is the workflow run number
and is stable across reruns. The main release tag is `build-<four-part-version>`.

The workflow opens a draft after the tests pass. Each desktop job uploads its
verified package to that draft as soon as packaging passes. The final release
job checks the seven packages and four checksum files and makes the release
public; when any package fails it deletes the incomplete draft instead. A failed
upload in a job that is rerun resumes the same draft.
The release links back to its build and commit. Pull requests and ordinary
branches cannot publish. Follow the final **release** job and the release page
to confirm delivery.

Packages go from the GitHub-hosted job workspace straight to GitHub Releases.
Standard hosted runners are used for the public repository. Release assets do not
consume Actions artifact storage. Only a manual run on a
branch without a release uploads its packages as one-day Actions artifacts.
The [runner guide](SELF-HOSTED-RUNNERS.md) lists runner labels.

## Keep or delete a build

**Clean build history and old releases** runs every six hours, after the build or periodic quality review completes, and on retention-policy changes. Deletion is the default. For each active standalone workflow it retains the newest main success and a newer failure, if present (or the newest branch results when main has none), all active and explicitly marked runs. Full Cleanup review has its own retention group. Completed runs of removed/callable-only workflows and confirmed orphan artifacts are removed; published automated releases retain the latest three, independently of run history. Explicit version releases and drafts are preserved.

To keep an existing run, copy the numeric ID at the end of its Actions URL.
In **Settings → Secrets and variables → Actions → Variables**, add that ID to
the repository variable `BOOKPROOF_KEEP_RUNS`. Separate multiple IDs with
commas or spaces. Set the variable before cleanup starts. For a manual build,
select **Keep this run during scheduled cleanup** to add `[keep]` to its title.
An invalid ID stops cleanup before it can delete anything.

For a preview, select **Actions → Clean build history and old releases → Run workflow**
and uncheck deletion. A normal manual run applies the policy immediately.

## Prebuilt modules (MOD-22 / MOD-23)

The one Build BookProof workflow plans the dependency graph in `prepare`. The registry
`build/modules.json` includes the composition pilot `BookProof.Module.Composition`.
An empty registry skips module setup, package cache and module jobs. For registered modules, each entry names its `id` (BookProof.Module.*),
base `version`, `project`, `dependencies` (package IDs), `inputs` (tracked shared paths/globs)
and `tests` (objects with project and kind: test or run). Include all non-module project
references, generators, native assets and shared inputs that affect the package in inputs.
Module source and tests stay in the full source solution for global analysis.

A workspace service can live in its package. For example, Findings declares
Core and Composition as build dependencies. The shared
`src/BookProof.App/Startup/StudioModules.targets` reference names its
`StudioModule` type. Both desktop and SingleView generate a direct constructor
call from that reference. Their containers each own one registry and analysis
worker. A change to the registration in Findings rebuilds Findings alone.
A change to the underlying Composition contract also rebuilds Findings.

Consumers use `<BookProofModuleReference Include="BookProof.Module.Example" ProjectPath="../Example/Example.csproj" />`.
Local and global source inspection builds use its project path; integrated CI resolves it
into an exact-version PackageReference. Direct ProjectReference to a registered module is
rejected in integrated mode. Module package tests must consume the package through the
same reference mechanism. The shared builder rejects undeclared module dependencies
and direct, unlocked PackageReference entries to registered packages. The planner builds only unavailable fingerprints, in topological
order. Each module has a named Actions matrix job using the same reusable workflow.
Only modules with identical prerequisites can share a matrix, and producers get their own
job so consumers can start as soon as their inputs are ready. Each worker verifies the
upstream packages from this run before consulting its own cache. After changing the module
registry, run `python3 scripts/module_matrix.py workflow --write`; the planning job checks
that the committed job graph matches the registry.
Every new package must pass its own source inspection before Release build, and package tests
have their own inspection before test execution. The Debug bootstrap exists only for analysis;
failed quality checks cannot produce or publish a Release package. Changed dependency versions propagate
to downstream module fingerprints. On a full verified cache hit, each module job skips the SDK and inspection tools, and a final job verifies the complete composition. Receipts and the composition lock record the
source commit, input fingerprint and SHA-256 of the tested package. Cache reuse retains the package's
original source commit. The package must contain each declared runtime or analyzer asset at its
expected NuGet path. Each package must also carry exactly one root copy of the module README,
license and third-party notices. Package promotion, cache reuse and platform restore compare
their bytes with the checkout and check the NuGet readme and license expression. The three
source files use LF on every platform. Missing or invalid receipts require the normal inspection,
build and test path.
The current build's composition lock, exact packages, generated
MSBuild references and filtered solution are passed to all platform jobs as one verified artifact.
No platform job rebuilds a registered module from source. The integrated InspectCode gate
uses the filtered integration solution and the locked binary modules. Qodana and CodeQL use the same scoped source composition and gate platform builds.
Periodic full-source review remains a separate regression check under #670.

### Module timings

Open a module job's summary to distinguish a verified cache hit from a fresh run.
Fresh runs report cleanup and the Debug build, InspectCode, Qodana, the CodeQL traced build,
CodeQL analysis, Release builds, package verification and test execution. Test project
numbers follow the order in `build/modules.json`. A failed phase keeps its elapsed time.
Parent timers remain in the log for diagnosis and are excluded from the table to avoid double counting.

A phase occupies one runner. Sum its runner minutes across jobs to estimate work,
and use the jobs' start and finish times to measure elapsed time across parallel branches.
The phase totals exclude checkout, tool setup, caches and artifact transfer.

To measure a run, save the GitHub Actions jobs response and optionally the raw log
of each fresh or failing module job. The example uses the first page of up to 100 jobs.
Pass additional pages as separate JSON files when the response reports more jobs.

```sh
gh api "repos/{owner}/{repo}/actions/runs/$RUN_ID/jobs?per_page=100" > jobs.json
mkdir -p timings
gh api "repos/{owner}/{repo}/actions/jobs/$JOB_ID/logs" > "timings/$JOB_ID.log"
python3 scripts/module_timings.py jobs.json --logs timings
python3 scripts/module_timings.py jobs.json --logs timings --split-scopes
```

The matrix span includes gaps between completed module jobs. Runner minutes count
each job separately, including setup and cache transfer. They measure work and do
not include billing adjustments. A phase's active seconds count overlapping work
once and exclude gaps. Different phases can overlap, so adding the rows will not
give the matrix span. The report distinguishes reuse, failures and unfinished jobs.
Without logs it still reports job durations. Keep raw logs outside version control.

The module table links to completed jobs in descending order of duration.
Its longest recorded phase identifies the scope and includes failed attempts.
A dash indicates unavailable phase data or a verified cache hit.
Partial logs can omit a longer step. Use `--split-scopes` to separate inspections
of production code from inspections of test code and execution of each test
project. The default phase table combines those scopes across the matrix.

Integration test hosts are not module test hosts; they test composition and contracts. A persistent public NuGet
registry and graph-aware per-platform/edition impact selection remain follow-up work under
#663/#665/#666; no paid services or new secrets are needed for this initial infrastructure.

### Verification order

During modularization, pushes, pull requests, tags and ordinary manual runs end after
the verified composition is uploaded. A failed module retains its reports. When cleanup
produces a verified patch, that module's publisher immediately pushes it on a trusted
branch. Independent modules continue. Concurrent pushes preserve newer work and defer
changed module inputs to their new revision. The original revision keeps its failure. To run the full pipeline for
a specific revision, select **Run integration checks and distribution after module verification**
in the manual workflow. A module-only result covers the Linux module jobs. The macOS
fixtures, cross-module tests, application checks and distribution run in the full pipeline.

Plan changed modules first. Each missing module version goes through mandatory scoped cleanup, its own quality gates (InspectCode, Qodana and CodeQL), candidate compilation and own tests before the package is promoted. Independent modules may run concurrently. Inter-module contract tests are a separate matrix, keyed by declared input fingerprints and exact dependency versions. Only after they pass does mandatory integrated cleanup run. A changed cleanup patch must be committed to a new SHA; PRs/tags/missing credentials fail closed with a patch. Integrated Qodana, InspectCode and CodeQL analyze the filtered solution with exact binary dependencies, not the module source. Existing monolithic Qodana baseline stays in effect with zero registered modules; once modular, local and integrated scopes use zero findings and the periodic full-source review checks global findings without changing the historical baseline. Candidate test compilation is necessary before tests; final deliverables/releases are gated by successful verification.

Module cleanup publishes only a verified scoped patch to a new immutable commit; the old SHA never passes. The integrated test gate precedes browser and mobile packaging. Platform launch smoke tests run on their candidate binaries, and Android/iOS results are required for release builds (main, explicit version tags or manual builds). The desktop's existing diagnostic Windows preview may still be generated after a failed downstream test, but it is not a passing release.
