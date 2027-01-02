# Desktop builds and releases

Every main push runs **BookProof checks** for modules, integration, analyzers,
desktop GUI tests, web and mobile builds and launch checks. A successful run
starts **BookProof applications** with the checked commit and its locked
packages. The second workflow builds the seven desktop downloads, collects the
tested browser, Android and iOS simulator outputs, then validates all ten
manifests together. The applications run is the final result for that commit.
Neither automatic workflow publishes a release. Per branch or tag, the active run finishes and the
newest pending run picks up accumulated pushes. Use the run's SHA when reporting
results. All seven desktop targets run `--verify-distribution` on compatible
[hosts](../.github/actions/verification-summary/distribution.cjs). Windows
x64, x86 and ARM64 run the isolated EXE. Linux and macOS on x64 and ARM64
verify the archive checksum, extract it and run the packaged launcher.

If a bot-triggered Checks run passed but its Applications event never arrived
(#675, build 2946), first check for an active or successful Applications run
with the same build number. Only when missing, run **BookProof applications**
on main with the latest successful Checks number, for example
`gh workflow run applications.yml --ref main -f checks_number=2946`.
The workflow checks GitHub's run identity and repository before downloading
anything from that run. Recovery uses the same checked commit and manifests,
retains the downloads, and cannot publish. A newer successful Checks run
invalidates the old number.
The report must identify the expected executable and version.

## Windows workspace evidence

For #764, match the source commit and version across both workflows.

1. In Checks, open **GUI tests (Windows 1)** and download `gui-tests-windows-1`.
   This headless run uses the locked packages and the xUnit category
   `WindowsAcceptance`. An empty selection or a skipped case fails the run.
   Linux and macOS each run the complete suite in three shards.
   For screenshots taken during the Windows tests, download
   `windows-workspace-evidence` within seven days. Filenames begin with
   `win19-` and the issue number. These frames use synthetic fixtures.
2. In Applications, download `native-desktop-win-x64` within seven days.
   A Windows fallback after an integration failure keeps this evidence in Checks.
   Open `evidence.json` for the executable path, arguments, version, commit,
   SHA-256, OS, check outcomes and screenshot hashes. Match the executable
   digest against the downloaded EXE before reporting a reproduction.
3. Record the relevant TRX cases and screenshots on the ticket. The desktop
   driver checks draft recovery after two book switches in each direction and
   captures all twelve workspaces. A passing test does not grant visual approval.

## Download a build

Open [BookProof applications](https://github.com/VasoliChatGPTOrg/BookProof/actions/workflows/applications.yml)
and choose a successful run with a completed **downloads** job. The summary links
each platform directly. Desktop downloads include their verified manifest. The
build number identifies the upstream checks. The iOS bundle targets the simulator.
Feedback from an incomplete Windows fallback stays in the checks workflow.

Only an explicit publishing integration on main creates a
[GitHub Release](https://github.com/VasoliChatGPTOrg/BookProof/releases). Download the
versioned Windows EXE directly, or the Linux/macOS archive and checksum.
The version is `major.minor.modification.build`. The first three components come
from the app project or version tag. The build number is the workflow run number
and is stable across reruns. The main release tag is `build-<four-part-version>`.

A manual release run with verification-only mode disabled opens a draft after
the tests pass. Each desktop job uploads its
verified package to that draft as soon as packaging passes. The final release
job checks the seven packages and four checksum files and makes the release
public; when any package fails it deletes the incomplete draft instead. A failed
upload in a job that is rerun resumes the same draft.
The release links back to its build and commit. Pull requests and ordinary
branches cannot publish. Follow the final **release** job and the release page
to confirm delivery.

Packages go from the GitHub-hosted job workspace straight to GitHub Releases.
Standard hosted runners are used for the public repository. Release assets do not
consume Actions artifact storage. The separate applications workflow stores
its downloads as Actions artifacts.
The [runner guide](SELF-HOSTED-RUNNERS.md) lists runner labels.

## Keep or delete a build

Applications have a 30-day expiry subject to GitHub storage limits. Cleanup
protects the newest complete download set, its source run and pending handoffs.
An incomplete build or a newer checks run cannot displace that set.

When a run selected for deletion holds the latest verified module composition
or a newer individual package, look in the cleanup run for
`verified-<build>-composition.zip` or `verified-<build>-<module-id>.zip`. The
number identifies the original checks build. Cleanup checks the source ZIP
digest before upload and checks the saved digest before deletion. It skips
copying if the latest evidence remains in a retained run. These copies have
their own 30-day expiry. An individual package cannot replace a complete lock.

**Clean build history and old releases** runs every six hours, after the applications workflow or periodic quality review completes, and previews changes to the retention policy. Scheduled and workflow completion runs apply the policy. Manual runs default to deletion. For each active standalone workflow it retains the newest main success and a newer failure, if present (or the newest branch results when main has none), all active and explicitly marked runs. Full Cleanup review and manual `[verify-only]` integration each have their own retention group. Completed runs of removed/callable-only workflows and confirmed orphan artifacts are removed; published automated releases retain the latest three, independently of run history. Explicit version releases and drafts are preserved.

To keep an existing run, copy the numeric ID at the end of its Actions URL.
In **Settings → Secrets and variables → Actions → Variables**, add that ID to
the repository variable `BOOKPROOF_KEEP_RUNS`. Separate multiple IDs with
commas or spaces. Set the variable before cleanup starts. For a manual build,
select **Keep this run during scheduled cleanup** to add `[keep]` to its title.
An invalid ID stops cleanup before it can delete anything.

For a preview, select **Actions → Clean build history and old releases → Run workflow**
and uncheck deletion. A normal manual run applies the policy immediately.

## Test and analysis results

See the [toolchain inventory](TOOLCHAIN.md) for script ownership, runner entry points and migration checks.

The prepare job runs the GitHub reporting tests with Node's test runner.
The module summary links each package to its job and distinguishes freshly
tested packages, verified cache hits and work that never started.

The architecture and build policy suites use xUnit and VSTest. The registry
marks module suites with `"kind": "test"`. List those projects with
`jq -r '.modules[].tests[] | select(.kind == "test") | .project' build/modules.json`.
Run a single project with
`dotnet test tests/BookProof.Build.Tests -c Release` or
`dotnet test tests/BookProof.Workspaces.Designer.Tests -c Release`.
Use `--list-tests` to discover cases or `--filter` to select them. A filter
that selects no tests fails. Shared settings live in `build/test-host`.
Register that directory as an input of each package using those settings.
The ReviewEngine suite also discovers an optional private EPUB round trip. Set
`BOOKPROOF_KANT_EPUB` to its full path and run
`dotnet test tests/BookProof.ReviewEngine.Tests -c Release --filter FullyQualifiedName~RealBookRoundTrip`.
Without that variable, the report marks the case as skipped.
Before the matrix starts, `dotnet test tests/BookProof.Architecture.Tests -c Release`
checks each package and contract against the registry, including fixtures,
edition imports and test host inputs. The preparation job retains the
`module-boundaries` TRX even when a dependency violates the graph.

Before starting the macOS matrix, one hosted Mac verifies the composition and
compares each suite with successful main-branch cache entries on its runner
image. The exact key includes the architecture, image version, test project
fingerprint and the hashes of the package and its tested dependencies.
The **Select macOS module tests** summary lists every decision. A missing
entry schedules that suite. If GitHub cannot list caches, the workflow
schedules every suite. Up to four suites share a checkout and restore on each
Mac. Three jobs can run in parallel. Each suite checks its own environment
before reuse and saves its own pass marker. A failure leaves later suites
eligible to run on the same Mac. A manual rebuild bypasses both lookups. The quality gate
requires a successful plan even when the matrix has no work.
After a macOS cache miss the workflow runs the same registered project via `dotnet test`.
VSTest results survive test failures in `native-tests-<module ID>`.
A cache hit reuses the previous pass without producing new results.

The Windows x64 desktop job exercises the native credential store against
the locked Zotero packages before publishing the application. Its job summary
records the single passing test. A missing or skipped test blocks packaging.

In Actions, these tests report passed, failed and skipped cases through
GitHubActionsTestLogger. The integration source checks retain their TRX in
`build-policy-tests`. A fresh module package job retains TRX and Cobertura
files in `module-inspections-<module ID>`. ReportGenerator filters the coverage
summary to the tested package's assemblies. Interpret percentages together
with coverable line counts.

InspectCode, Qodana and CodeQL report source and test findings separately.
An absent report means the job lacks evidence for that phase. An invalid
report or unsuccessful invocation also blocks promotion. Every finding,
including a hint, fails the module gate. The separate full-source Qodana
review retains its decreasing threshold.

## Prebuilt modules (MOD-22 / MOD-23)

The BookProof checks workflow plans the dependency graph in `prepare`. The registry
`build/modules.json` maps 21 functional owners to packages. Its workspace table
separates layout packages from the services they use.
An empty registry skips module setup, package cache and module jobs. For registered modules, each entry names its `id` (BookProof.Module.*),
base `version`, `project`, `dependencies` (package IDs), `inputs` (tracked shared paths/globs)
and `tests` (objects with project and kind: test or run). Include all non-module project
references, generators, native assets and shared inputs that affect the package in inputs.
Module source and tests stay in the full source solution for global analysis.

Run `node scripts/module-matrix.cjs --write` after changing the graph.
The planner checks the generated job dependencies. It also compares each module's
production references, test references and shared fixtures with its declared
dependencies. The same check follows edition imports in contract projects.
Include a package used only by a module test in that module's dependencies.
Declare a shared fixture directory in `inputs`. A stale dependency costs builds
on each change to the unnecessary upstream package.

### Rebuild every module

For a clean verification in **BookProof checks**, select `rebuild_modules`
and leave `run_integration` and `verify_only` enabled. This bypasses the saved
package batch, individual package receipts, contract results and macOS test
evidence. Workers still verify dependencies produced in this run. The previous
plan remains available for comparison. Pushes keep normal incremental reuse.
The rebuild option does not change release permissions.

On the first day of each month at 09:41 UTC the scheduled quality review
requests one such build on `main` with `keep` enabled. Manual reviews and
repeat attempts skip that request. The request job only confirms dispatch.
Check **BookProof checks** for the verification result and **BookProof
applications** for the packaged binaries. This path cannot publish a release.

The periodic CodeQL job traces the full solution, the SingleView tests and
their host, and the browser, Android and iOS heads in separate databases.
Each starts from source with a distinct code scanning category. The browser
scan requires the managed assembly from the Compile target. The integration
job publishes the linked WebAssembly site and runs its browser tests. The iOS
target is the unsigned simulator. The platform scans run only as part of
the quality review. Periodic Qodana and InspectCode still target the source
solution, which excludes the platform heads and SingleView projects.

### Adding a capability

1. Add the package project and its executable tests to the source solution.
   Use the same module ID for the consumer reference, registry entry and tests.
   Put runtime assemblies, translations and analyzer files in the expected
   package assets. Choose the existing functional owner or document a new one.
2. Register the module in `src/BookProof.App/Startup/StudioModules.targets`
   with its fully qualified `StudioModule` type. Use `StudioHost` only for
   platform adapters. Include a Reading dependency in `build/editions/Reading.targets`
   and in the Reading contract only when it is needed by that edition.
3. Keep the command ID, required document capabilities and handler together.
   Lexicon's `DictionaryModule` contributes definitions and placements.
   `DictionaryLookupCommand` receives the captured selection and a lifetime
   ticket from Shell. `DictionaryPopupCommand` also answers a click on a word
   (`ITextClickCommand`) and shows its view beside the text. The
   `command-routing` contract exercises both document scopes and omission.
   Follow the [Full host export instructions](design/workspaces-v17/command-matrix.md) to refresh
   the generated command inventory.
4. Push to the branch. The module job publishes an immutable package and
   receipt to the current workflow after cleanup, inspections and component
   tests succeed. A verified cleanup commit starts another run. The original
   SHA remains failed. A source change in Findings also changes Proofing
   because its issue panel uses the shared findings table.

### Source and binary references

Consumers use `<BookProofModuleReference Include="BookProof.Module.Example" ProjectPath="../Example/Example.csproj" />`.
Local and global source inspection builds use its project path; integrated CI resolves it
into an exact-version PackageReference. Direct ProjectReference to a registered module is
rejected in integrated mode. Module package tests must consume the package through the
same reference mechanism. The shared builder rejects undeclared module dependencies
and direct, unlocked PackageReference entries to registered packages. Before scheduling jobs, the standalone verifier checks archived packages from the previous batch
in dependency order. It checks package contents, fingerprints and transitive dependency hashes.
A cache miss or damaged archive schedules that module and affected consumers. Packages needing
fresh test evidence stay in a separate candidate folder until the worker promotes them.

Only scheduled modules appear in the active matrix. Independent jobs run in parallel within each
dependency level. The workflow skips unused levels. Each worker verifies its upstream archives
before consulting its own cache. The composition job checks the full set again before publishing
a lock. A partially successful batch may seed the next cache but cannot publish a composition.
If a wave fails, GitHub lists the available artifacts from this run before each remaining level.
Only workers with all required archives can proceed. Each one still verifies its inputs locally.
An absent dependency blocks its consumers and the original failure still blocks integration.
Healthy waves skip the recovery jobs.
Every new package must pass its own source inspection before Release build, and package tests
have their own inspection before test execution. The Debug bootstrap exists only for analysis;
failed quality checks cannot produce or publish a Release package. Changed dependency versions propagate
to downstream module fingerprints. On a full verified cache hit, each module job skips the SDK and inspection tools, and a final job verifies the complete composition. Receipts and the composition lock record the
source commit, input fingerprint and SHA-256 of the tested package. Cache reuse retains the package's
original source commit.

Edits to tests, shared fixtures and the test host invalidate verification for their declared consumers while keeping package versions stable.
The worker can reuse the binary only after checking the source fingerprint, upstream package hashes,
archive hash, metadata and contents. It then reruns cleanup, InspectCode, Qodana, CodeQL and the tests
against that archive. The summary identifies the earlier source commit. Promotion records the new
verification fingerprint only after the checks pass. Shared production inputs and policy changes still invalidate
the binary and its downstream consumers.

The package must contain each declared runtime or analyzer asset at its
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

Both integrated and periodic Qodana scans start without a shared Rider index.
On 23 December 2026, four snapshots used 9.19 GB of the 9.81 GB stored in GitHub Actions caches.
Keeping these indexes per commit risks evicting module packages, symbol indexes and native test receipts.
The scans still upload reports and enforce the same gates. Module-local analysis reuse remains keyed
to verified compiler inputs and policy (#703).

### Package identity, versions and publication (#663)

* **Identity.** A package is `BookProof.Module.<name>`. `build/modules.json` states its ID, base version and required files.
* **Version.** `<base>-ci.h<hash>`, where the hash covers the source of the module, its production inputs, the shared build
  policy and the exact versions of its dependencies. An unchanged module keeps its version. The shared policy includes
  `Directory.Build.props`, the license, the notices and the package readme, so a change there gives every module a new
  version. Test sources, `docs/` and the four-part version that a build passes as `BuildVersion` do not enter the hash.
* **Compatibility.** A `-ci.` version is a prerelease and promises no API compatibility. Consumers pin it exactly, and the
  contract tests prove the combination in the lock. Its hash has no order, so never pick the "highest" one. A stable
  version, once one is published, follows SemVer: a break of the public API raises the first number of the base version.
  Set `EnablePackageValidation` and `PackageValidationBaselineVersion` of the SDK against the last stable package then.
* **Source.** In binary mode NuGet uses the generated `.bookproof/modules/nuget.config`. Its source mapping lets only the
  verified feed supply `BookProof.Module.*`. An archive with the same name and version on another source is ignored.
  NuGet does not ask any source for a version that it has already unpacked in its global packages folder. The steps that offer a
  package (`lock`, `verify`, `prepare` and `candidate`) therefore remove an unpacked one whose archive has other bytes.
* **Bytes.** Two builds of one version differ, because the assembly names its commit and NuGet writes new archive metadata.
  The first verified archive is the package. A durable feed must therefore be read before a module is built again.
* **Publication.** Nothing is published to a registry yet. The order is the order of the lock, dependencies first, so an
  interrupted publication leaves no installable package without its dependencies. When the registry already holds the
  version, compare its SHA-256 with the lock and stop on a difference. Do not rely on `--skip-duplicate`, which reports
  a conflict as success, or on a flat folder feed, which `dotnet nuget push` overwrites.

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
node scripts/module-timings.cjs jobs.json --logs timings
node scripts/module-timings.cjs jobs.json --logs timings --split-scopes
node scripts/module-timings.cjs jobs.json --owners
```

For a compact matrix, download the `module-evidence-<attempt>` artifact from the
composition job, including after partial failure. Run `node scripts/module-timings.cjs module-evidence.json --owners`.
This self-contained file includes preparation and worker jobs from one attempt.
The report credits preparation only when verification and archive upload passed.
A raw jobs page alone cannot identify the packages verified in preparation.

The two worker cache rows measure runner time for package and semantic restore and save
actions, including misses and failed transfers. Preparation and composition are outside these
rows. An em dash means no timed step. A zero is a measured duration at Actions precision.
The independent scan ratios count only successful source builds with a successful semantic
restore step and one matching decision record for both tools. They exclude whole package and
binary reuse. Raw jobs pages lack those decisions, so the report omits the ratios.

To compare two retained batches, use the module evidence from an attempt that ran all
workers as the baseline. Fetch both commits so the report can verify their module lists.

```sh
node scripts/module-timings.cjs --baseline full/module-evidence.json incremental/module-evidence.json
```

The comparison includes preparation in both totals, even when all packages came from
the cache. It rejects partial inventories, changed module lists and unsuccessful jobs.
It measures the observed difference between runs. Worker execution can include retests
and cached inspections. Inspect the phase logs before attributing the difference to a
specific optimization. For [feed parity](design/SEMANTIC-IMPACT-703.md#compare-the-verified-package-feeds),
add `--feeds` and supply the extracted compositions. The baseline must show
that the batch, worker and semantic caches were bypassed. Integrated checks and application packaging are outside this interval.

The optional `--owners` view reads the manifest from the tested Git commit.
Fetch that revision if it is absent. The report flags missing package jobs
and counts a functional area only when each listed package has a passing
build or verified reuse in that attempt. It cannot establish completion of
the feature or its end-to-end tests.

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

Integration hosts test composition and contracts. The preparation summary
uses the package verifier's platform exclusions and Reading membership.
Shared host changes, removed modules and unknown packages conservatively
affect all products. Test changes can require a retest without changing
a package version or rebuilding consumers. The report never skips final
platform verification. A durable public NuGet registry remains open under #663.

### Verification order

Main pushes and manual runs with integration enabled continue beyond module
verification. Other branch pushes, tag pushes, pull requests and manual runs
with integration disabled stop after the verified composition is uploaded.
Full Cleanup review produces a patch only. A failed module retains its reports. When cleanup
produces a verified patch, that module's publisher immediately pushes it on a trusted
branch. Independent modules continue. Concurrent pushes preserve newer work and defer
changed module inputs to their new revision. The original revision keeps its failure. To run the full pipeline for
a specific revision, select **Run integration checks and distribution after module verification**
in the manual workflow. A module-only result covers the Linux module jobs. The macOS
fixtures, cross-module tests, application checks and distribution run in the full pipeline.

Plan changed modules first. Each missing module version goes through mandatory scoped cleanup, its own quality gates (InspectCode, Qodana and CodeQL), candidate compilation and own tests before the package is promoted. Independent modules may run concurrently. Inter-module contract tests are a separate matrix, keyed by declared input fingerprints and exact dependency versions. Only after they pass does mandatory integrated cleanup run. A changed cleanup patch must be committed to a new SHA; PRs/tags/missing credentials fail closed with a patch. Integrated Qodana, InspectCode and CodeQL analyze the filtered solution with exact binary dependencies, not the module source. Existing monolithic Qodana baseline stays in effect with zero registered modules; once modular, local and integrated scopes use zero findings and the periodic full-source review checks global findings without changing the historical baseline. Candidate test compilation is necessary before tests; final deliverables/releases are gated by successful verification.

Module cleanup publishes only a verified scoped patch to a new immutable commit; the old SHA never passes. The integrated test gate precedes browser and mobile packaging. Platform launch smoke tests run on their candidate binaries, and Android/iOS results are required for release builds (main, explicit version tags or manual builds). The desktop's existing diagnostic Windows preview may still be generated after a failed downstream test, but it is not a passing release.


## Integration and release evidence (#664, #665, #672, #673, #675)

The preparation summary compares the accumulated checkout with the last verified
package composition on main. The summary can be absent on a cold cache. A
matching version still needs a valid package receipt and matching upstream
hashes. Contract tests have separate evidence keys for their own inputs and
the transitive packages they consume.

The BookProof-Reading-contract-linux-x64 artifact records the trimmed contract
executable, not a downloadable Reading application. On a cache hit, the
manifest keeps the original test commit, build version and full lock digest.
The job checks the Reading package set, versions and hashes against the current
feed before uploading the evidence again. Unrelated Full packages may differ.
The job summary identifies which commit actually ran the contract.

Main pushes integrate automatically. Before publishing from main or a version tag,
run `gh workflow run code-quality-review.yml --ref main` at the candidate commit.
The latest main review for that exact SHA must succeed, including the
`release-evidence` job in its current attempt. This requires dependency review,
InspectCode, all CodeQL targets and zero full-source Qodana findings. A periodic
review within its allowance can still skip this job. A missing or skipped result
blocks draft creation. Ordinary pushes and verification-only runs do not need it.

An authorized maintainer can run
the integration and distribution stages for the current main with
`gh workflow run build.yml --ref main -f run_integration=true -f verify_only=false`. The dispatch is
eligible to publish when all gates pass. A newer push can replace a pending
publishing dispatch. Check the event SHA and integration input on the running
workflow. The cleanup review option generates a review patch only.

For a full rehearsal without publishing, use
`gh workflow run build.yml --ref main -f run_integration=true -f verify_only=true -f keep=true`.
The same platform checks, desktop packaging, composition lock verification and
CycloneDX inventory run. Download the packages and the Full composition from
Actions artifacts. No draft, public Windows preview, release or Pages deployment
is created. A failed check still permits the verified Windows x64 fallback artifact.
The verification option alone does not enable integration.

Verification-only integration has a separate queue per ref. Pushes cannot replace
it. A newer verification request can replace a pending verification request.
The active run in each queue finishes on its own SHA. These runs can overlap
and may repeat work for packages that have yet to pass. Verification reads the
branch cache and writes individually verified packages, while the regular queue
owns the batch cache and the comparison baseline.

On main pushes and integration dispatches, `source-checks` verifies repository policy and
duplicated code alongside the module jobs. It checks out submodules and uses
the pinned SDK. It runs once without a package restore and the Linux `test`
result requires it alongside the application checks and all GUI shards.
Packaging tests and the syntax token report remain in `linux-checks`.

The `reading-edition` contract uses the static reader profile. On new contract
inputs it also launches a trimmed Linux x64 test executable. Its reported
duration includes the tests. It opens an EPUB through the independent reader,
checks navigation and bookmarks, and saves an archive containing a Print
workspace, a newer module section and binary data. The GUI suite exercises
the shared renderer with an actual theme. The test executable supplies no
end-user Reading download.
`BookProofIncludePublishing=false`, `BookProofIncludeLexicon=false` and the
References and Zotero switches exercise omitted features in the Studio hosts.
Linux integration also compiles the desktop host with the verified packages
and checks that its runtime manifest omits References, Zotero and Zotero.Desktop.
The References workspace remains independently selectable. To reproduce the
compilation locally without replacing Full outputs, run
`dotnet build src/BookProof.App -c Release --artifacts-path artifacts/desktop-without-references -p:BookProofIncludeReferences=false`.

Each Full target must restore all packages listed under `functional_owners`
and `workspaces` in `build/modules.json`. The registry lists exceptions
under `platform_exclusions`. Browser requires the print engine with bundled
fonts (#567). Android and iOS omit that engine. All three omit the native
Zotero stores and retain PrintSetup and the web provider. Reading uses the dependencies of
the `reading-edition` contract. The analyzer package can appear in the restore
without being part of the runtime. Verification checks each target separately.

A Full release candidate has seven desktop manifests and one each for browser,
Android and the iOS simulator. Each resolves NuGet's SHA-512 against the archive
pinned by SHA-256 in the composition lock. The quality gate checks one source
commit, product version and lock across those targets. The
`BookProof-Full-release-composition` workflow artifact contains the manifests,
a CycloneDX inventory and `SHA256SUMS`. The inventory records each first-party
module's original source commit and archive SHA-256. Other NuGet packages
carry the SHA-512 from the selected restore targets and a `bookproof:restored-on`
property per platform. This includes build tools. It does not establish which
files survived trimming or inventory native files outside NuGet. Third-party notices still
ship with the product. The separate Windows x64 test preview is outside this
release set.

### Restore a retained composition without a module cache

Choose a trusted main **BookProof checks** run with a successful **Verified
module composition** job. Use its numeric ID for `RUN_ID`. The applications
run has a different ID. Confirm that `bookproof-module-composition` is still
available and fetch the commit first. Use Bash from the repository root
with the pinned SDK, Node and GitHub CLI.

```bash
set -eo pipefail
sha=$(gh run view "${RUN_ID:?Set RUN_ID}" --json headSha --jq .headSha)
work=$(mktemp -d)
git worktree add --detach "$work" "$sha"
(
  cd "$work"
  gh run download "$RUN_ID" -n bookproof-module-composition -D .bookproof/incoming
  node scripts/module-plan.cjs | dotnet run --project tools/BookProof.ModuleBuild -c Release -- verify
  cmp .bookproof/incoming/composition.lock.json .bookproof/modules/composition.lock.json
)
```

The verifier checks each archive, its input fingerprint and its tested
dependency hashes before regenerating the local feed and references.
Stop on a mismatch. Keep the original lock for provenance. Remove the temporary
checkout with `git worktree remove "$work"` after diagnosis. Recovery requires
a retained archive. A fresh build cannot guarantee identical bytes.

### Compatibility rollback

For a compatibility regression, identify the last working release and its
manifest. Compare the affected package hashes and original source commits.
Revert the incompatible source change on main, preserving later unrelated
changes. Let the planner reselect all dependents and use the same integration
gates for the replacement build. For an exact archived release, use the
retained binaries and verify their published checksums. A rebuild with a new
run number has a new product version. Never replace a package under an
existing version or downgrade a user's project in place. Check a copy with
the previous reader and retain the original if the newer schema cannot be
opened safely.

An older build treats the data of a newer one as follows (#673):

- It refuses a project with a newer format version, and changes nothing.
- It keeps the settings and files of modules it does not have or whose
  version is newer, and writes them back.
- With newer workspace settings it opens the book, restores safe views and
  asks for a copy under another name. It does not overwrite the original.
- It leaves out a single note, bookmark, ink stroke or proofing decision that
  it cannot read, and writes the entry back unchanged when the project is saved.
