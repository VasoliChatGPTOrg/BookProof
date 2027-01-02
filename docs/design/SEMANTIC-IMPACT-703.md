# Incremental inspection evidence (#703)

After one verified main result the module worker may reuse source InspectCode and Qodana independently. A green package
receipt takes the existing fast path. The package scheduler, exact dependency verification, integration and application
publishing decisions are unchanged.

## Evidence and boundaries

1. The existing Debug cleanup build records its Csc arguments and compiler-generated source. A cleanup patch stops
   the worker before cache lookup can authorize any result. No extra MSBuild invocation is required.
2. BookProof.ModuleBuild replays the Roslyn front end without emitting code. It records declarations, accessibility,
   declaration and body hashes, resolved symbol IDs, overload candidates, extension origins, overridden methods
   and dependencies from attributes, base types and generic constraints. Reverse traversal uses both snapshots so
   removals and cycles are visible. Type-level hashes conservatively include nested implementations.
3. The source key includes the existing production inputs and policy files without resolved package versions.
   The compiler context adds the compiler identity, options, source, analyzer and configuration bytes, references
   and aliases. A reference can use SDK reference metadata only when the implementation in the verified upstream
   archive matches both the producer output and the resolved compiler input by SHA-256. Other references use exact
   content hashes. This includes unsupported package layouts. After binding against every current reference without
   warnings or errors, Roslyn's `GetUsedAssemblyReferences` distinguishes unused verified assemblies. Their identity,
   file name and aliases stay in the inspection key. A change from unused to used (including a better extension
   overload) replaces that marker with the full contract hash. Older receipts have no unused marker, so they cannot
   provide an unused hit. When replay restores both reports but the worker builds a different package,
   promotion refreshes the cached binary and the upstream contracts together. A later private edit can then
   use the new proof without another compiler replay. A further contract change still requires a new decision.
   The indexer pin preserves existing package identities. This optimization applies only
   after compiler replay and does not authorize binary reuse, skip runtime tests or change any package receipt.
4. Only the analysis fingerprint normalizes the reference MVID and the SDK informational version's exact Git suffix.
   Files, assembly versions, NuGet provenance and verification receipts retain their original values. Missing compiler
   inputs, failed binding, detected reflection or dynamic dispatch, XAML and unrecognized generated or additional files prevent reuse.
   Local RESX files require the verified catalog generator and exactly one expected accessor per catalog.
   The only permitted companion output is RegexGenerator.g.cs under the SDK generator directory. The compiler
   must reference exactly one matching analyzer from the current .NET reference pack. The context includes
   the analyzer, RESX and generated source bytes. A missing accessor, extra generator output or an analyzer
   with the same filename outside that pack forces fresh inspection. Runs 2596 and 2606 recorded fallback for
   this combination. Those records cannot supply a hit. The first new index requires fresh analysis.
   The syntax graph alone cannot authorize a hit. Only the current module is loaded for analysis.
5. The trusted main worker saves an index and a zero-finding SARIF result after successful package promotion. The
   Actions key binds the exact record bytes to the module. A restored record needs the matched key, the expected owner,
   a main source revision, verified archive hash, successful status, supported model and valid zero-finding SARIF.
   A miss or invalid record runs inspection. The first restore prefix selects the latest result for the owner and its
   local production inputs, including after a revert. The owner-only fallback supports older records and comparison
   against changed source. Neither prefix proves compiler context, tool or dependency compatibility.
   A clean rebuild bypasses both read and write paths.

Print in [2802](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52198355555/job/161427123229)
restored both source scans. Rebuilding its package still took about ten minutes before test checks.
The package includes six renderer DLLs alongside BookProof.Print.dll. When a module has multiple
top-level net11.0 DLLs, only library and notice assets and no other module consumes it, the worker can
retain that verified archive as a unit. A new receipt must match the original commit, package hash,
binary key and module fingerprint. Reuse requires the same local inputs (including the external
renderer revision), the entire upstream assembly and contract set unchanged, the same inspection
tools and policy, and the exact archive bytes. A new downstream module disables this path.
The package verifier rewrites only dependency and version metadata, then verifies the candidate.
The test project is inspected, built and run against the new lock before promotion.
This path supplies no single-assembly proof to any consumer. Old records require a fresh package first.

The separate source InspectCode key excludes the repository `qodana.yaml` and the text of the three
archive documents verified by `PackageVerifier` (the module README, license and third-party notices).
It retains their presence, file modes and any content explicitly selected as production input.
An edit to these documents or the scanner policy can reuse a clean InspectCode report only after
compiler replay proves identical context, declarations, other local inputs and tool bytes.
Old records without this key still require the original full key. Qodana can also reuse a clean source scan after archive-only text edits if the pinned image,
repository policy, generated scope and replayed compiler model still match. Binary binding,
test receipts, package fingerprints and the batch key keep all their original inputs.

An internal edit changes the local inspection key. Scoped Qodana also requires an identical generated policy and
an immutable digest for the scanner image. Missing registry evidence forces a scan. Only main pushes may restore results.
Every twentieth run forces fresh analysis on selected workers. Manual clean rebuilds on main bypass all restores and save fresh verified indexes for later pushes. Runtime tests,
cleanup, compilation, CodeQL, integration and package verification keep their existing scope.

### Additions to an existing namespace

The worker can rebind an unchanged consumer when the only upstream contract changes are
new files declaring standalone types in namespaces already present in the producer.
Eligible types include classes, enums, interfaces, sealed positional record classes and
readonly positional record structs. Static helpers may contain only fields, properties and ordinary methods.
Extension blocks, receiver parameters and attributes exclude a static helper from reuse. Records need a parameter list and a terminating
semicolon. Base lists, partial declarations, parse errors, record bodies and attributes
on an enum, interface, record or their members require fresh analysis. The persisted
Classes map retains its original name. Older producers simply omit the new shapes
and consumers then run the full checks.
The producer still builds. A consumer that mentions the new name anywhere in its compiler
inputs cannot use this shortcut, even through an unchanged intermediate package.
Existing files, configuration, tool checks, archive verification and package tests
keep their usual requirements.

## Which checks run

The composition summary and the module evidence JSON count source checks separately.
Each row describes a successful worker or a verified archive. Missing decisions remain unknown.

| Evidence | Cleanup and Debug build | InspectCode and Qodana | Source CodeQL and Release build | NuGet archive | Test checks and execution |
| --- | --- | --- | --- | --- | --- |
| Verified package and exact tested dependencies | Reuse | Reuse both | Reuse | Copy | Reuse |
| Same verified binary, different test inputs | Reuse | Reuse both | Reuse | Copy | Run |
| Unchanged consumed contracts with a new dependency lock | Reuse | Reuse both | Reuse | Rewrite dependencies | Run |
| Fresh source build with supported compiler replay | Run | Decide separately for each scanner | Run | Create | Run |
| Forced rebuild or unsupported compiler model | Run | Run both | Run | Create | Run |

The API check for binding uses the SDK reference contract and the complete upstream set.
A source scanner hit cannot authorize a binary. CodeQL traces a fresh build whenever
source work is required, including when both scoped scanners restore reports.
The test suite verifies the resulting lock even if the only packaging work rewrote metadata.
Package verification itself is mandatory in every row. Integration has its own checks
after composition, including the whole-program inspections and platform tests.

## Advisory review

After module jobs finish, the composition step randomly samples up to three decisions including both reused
and fresh checks when possible. On public main pushes GitHub Models receives a bounded public diff, the
owner and dependency paths. It predicts which inspections to run without seeing the recorded decisions.
For fresh checks without an index base, use the last earlier main composition when available. A push can supersede
a pending check without building it. Restored packages keep their own producer base. If the listing is unavailable,
the push comparison may cover only the latest commit.
Review mismatches in the job summary and the impactReview field of module-evidence.json. Compare the complete
diff and the compiler input evidence before changing an invalidation rule. A model disagreement cannot promote
a package or change a gate. Missing model access leaves the sample for manual review.

For a second opinion after an outage, extract the public push's module evidence and run
`node scripts/impact-review.cjs batch/module-evidence.json`. Give the reviewer only the resulting
owner names and comparison ranges. The command keeps the original sample and sorts it by name
because the sampler normally picks a reuse first. Check out both revisions and review each
`git diff <range>` with the owner's registered inputs and dependencies. Record separate InspectCode
and Qodana predictions before reading the actual decisions. A missing comparison range or a
manual run without a sample cannot support this review. The command does not contact a provider.

## Reproducible planner experiment

Run `node --test .github/actions/verification-summary/semantic-impact.test.cjs` from the root. The test applies
synthetic changes to the real registry graph, with a synthetic compiler context for every consumer. The result below
is an upper bound on eligible source inspections before unsupported models, cache availability or tool differences.
No GitHub jobs were skipped in this experiment.

| Scenario | Changed or forced packages | Unchanged packages | Possible matching inspections |
| --- | ---: | ---: | ---: |
| No change | 0 | 61 | 0 |
| Print workspace leaf | 1 | 60 | 0 |
| Core private implementation | 57 | 4 | 56 |
| Core contract affecting all consumers | 57 | 4 | 0 |
| Global editor configuration | 61 | 0 | 0 |
| Forced full verification | 61 | 0 | 0 |

Node 24 took roughly 10–18 ms per synthetic scenario on the development runner. This measures planner and key
decisions only. It excludes Roslyn, cache transfers, analyzers and package work.

## Reading a cache miss

The impact receipt counts changed declarations and their consumers in the current module.
A zero count does not establish that its compiler inputs are identical. The job summary distinguishes
local inputs, the inspection tool, compiler context and declarations. When the worker compared
verified upstream receipts, `changedReferences` lists changed, added or removed contracts in the
dependency graph. An empty list means no contract changed. An absent list means no comparison was
available. A contract can change without invalidating a consumer, for example when a producer adds
an unrelated class. The list explains the inputs and never authorizes a cache hit.

When both replays supply diagnostic hashes, a compiler context miss also names the changed parts.

- `options` covers the Roslyn assembly identity and non-reference command line.
- `analyzers` covers analyzer configuration, analyzer binaries and additional files.
- `references` covers resolved metadata, aliases and the verified contract or unused marker.
- `sources` covers the source paths and contents, including generated files.

The hashes describe consecutive segments of the existing compiler context. The complete key still
decides reuse. An older record without all four hashes leaves the reason at `compiler context`.
For example, six workers in run 2829 reported zero changed declarations and a changed WorkspaceModel
contract. Those records cannot identify which part caused the miss.

## Server validation

* Compare cold and warm successful runs on main. Record the run and job URLs, revisions, number of affected packages,
  source InspectCode decisions and actual zero-finding outcomes. Check the semantic index phase and the separate
  Actions restore and save steps for time and space overhead. Correlate matches with the measured fresh InspectCode
  durations. Treat these as potential savings until a controlled run actually skips work.
* Exercise each scenario above and a test-only edit. Verify overload, attribute, default, nullable, extension, internal,
  configuration and SDK changes invalidate their relevant inputs. Inspect actual fallback rates, especially projects
  using generators and XAML. Validate actual SDK reference metadata stability for a private change and ensure an added
  public candidate misses even when no caller was previously bound to that member.
* Repeat on identical inputs with `rebuild_modules=true`, integration enabled, verification only and no release.
  Compare zero findings, test counts, package contents, provenance and application checks. Any discrepancy blocks reuse.
* Keep #703 open for measured speedup, downstream use of persisted cross-module edges, broader per-tool policies and
  automated full-pipeline equivalence and timing reports. Additional checks need production evidence before adoption.

### Replay package inputs after an advisory review

Use the module evidence and verified composition artifacts from one successful module batch.
Extract `module-evidence.json`, `composition.lock.json` and `feed/` into the same directory. From a
checkout containing the batch and producer commits, run the following command.

```sh
node scripts/module-timings.cjs --replay batch/module-evidence.json
```

The report checks the batch inventory, lock, archive bytes and tested dependency hashes before
comparing each module with its recorded source revision. A missing producer or a change to local
production inputs fails the replay. The report separates packages from the current revision,
identical earlier plans, test input changes and dependency changes. A source revision can predate
a successful retest or a dependency rebind. For those cases, review the worker receipts separately.
Replay does not grant cache hits, substitute for a model verdict or prove clean-build equivalence.

### Compare the verified package feeds

For a controlled comparison, use two manual integration verifications on the same main
commit with `verify_only=true` and `keep=true`. Run the full rebuild first. Once the
composition is locked, its package archives and receipts are cached under
`bookproof-parity-v1-<sha>-<run>-<attempt>`. After a successful run, repeat with
`rebuild_modules=false` and check the restore log for that key. A cache miss falls
back to normal verified archives. Check the producer hashes before claiming parity.
Neither rehearsal replaces the main batch or plan. Pushes ignore the rehearsal key.
This measures reuse on identical inputs. It cannot demonstrate correct invalidation
after edits, which requires the separate scenarios above.

To compare on GitHub, run **Open code quality review** on main with only
`parity_runs` set to four space-separated numeric Actions run IDs in this order:
full Checks, full Applications, warm Checks, warm Applications. Use IDs from the
URLs, not the shorter workflow numbers. The read-only job uses the pinned SDK
and the combined comparison below. It neither schedules builds nor grants
release approval. Results appear in the job summary. A failed comparison
requires investigation even if all four source runs were green.

To collect both sets of reports with GitHub CLI and unzip, use the numeric IDs from
the four Actions URLs. Run from a checkout containing both commits. Each output
directory must be new. Both workflows must pass on main with verification and retention enabled.
Applications must pass on its first attempt. Checks may repeat a failed simulator launch with the
original iOS build or a GUI upload after passing tests. The collector verifies the repeated launch
nor both GUI test results and a unique artifact created during the successful upload. Each additional
attempt must account for an unallocated iOS build or simulator job with no runner and no steps,
followed by a single successful execution. Failed dependent gates must then pass. Other comparison producers cannot repeat.
The collector verifies the Applications origin against Checks and requires first-attempt module evidence.

```sh
node scripts/collect-verification.cjs "$FULL_CHECKS" "$FULL_APPS" full
node scripts/collect-verification.cjs "$WARM_CHECKS" "$WARM_APPS" incremental
```

Use the combined comparison below to validate all four evidence types. A successful
download alone does not establish parity. If collecting manually, extract each run's module evidence and verified composition into its own directory with
`module-evidence.json`, `composition.lock.json` and `feed/` side by side. Use a checkout containing
both commits and run the following from the repository root.

```sh
node scripts/module-timings.cjs --feeds --baseline full/module-evidence.json incremental/module-evidence.json
```

The feed baseline requires `rebuild_modules=true` and a successful worker for every module. The report checks
that preparation skipped the batch restore and each worker skipped both archive and semantic restores. A successful
binary retest is eligible only on the incremental side. Use distinct run attempts. The incremental
batch must actually reuse at least one verified package, binary or scoped inspection. An inspection
hit requires a successful restore and one decision matching the worker and revision. A module with
multiple hits counts once. Two fresh builds can still be compared for timing without `--feeds`.
Each lock must match its recorded Git
plan, archive bytes and transitive tested dependency hashes. The comparison rejects any package
difference, including a different producer commit. Use plain `--baseline` for timing across
different inputs. Matching feeds establish package parity only. Adding any of `--sarif`, `--trx` or
`--applications` requires the same Checks commit on both sides because host code and
integration inputs can change independently of the module packages. Check the separate SARIF, TRX
and application results before concluding that the entire pipeline was equivalent.

Add `--sarif` to the feed comparison to check integrated analyzer results. Beside each
lock place `inspectcode.sarif` from `inspectcode-sarif`, `csharp.sarif` from
`codeql-sarif` and the root `qodana.sarif.json` from the nested `qodana-report.zip`.
Use artifacts from the corresponding run. Both sides must have zero results and matching
driver and extension versions and reported rule IDs, independent of order and run date.
This checks the reports provided. It cannot establish which rules an analyzer omitted
from both reports or replace the TRX and application comparisons.

To compare application inputs, add `--applications` to the `--feeds` comparison.
For each side, extract the associated Applications artifact into
`BookProof-Full-release-composition/` beside its lock. The checker verifies SHA256SUMS,
the source revision, the lock digest and the modules for each runtime. It reconstructs
the CycloneDX inventory from the manifests before comparing SDKs, targets, package
versions, hashes and provenance across builds. Product versions may differ. The checksummed `checks-origin.json` must identify the same Checks
run, attempt and commit as preparation, with a run number matching the product version.
Older inventories lack that evidence and cannot establish application parity.
Matching inputs do not establish identical application binaries or device behavior.

Add `--trx` to compare the integration test reports in the same invocation. Extract
each TRX artifact into a directory named after the artifact beside its lock. Use
separate directories for the two runs and the repository's pinned .NET SDK.

```sh
node scripts/module-timings.cjs --feeds --trx --sarif --applications --baseline full/module-evidence.json incremental/module-evidence.json
```

The expected set for Checks 2742 has 23 reports. It includes module boundaries,
build policy, the native release check, the five contracts from the registry,
document design on macOS, two catalog suites, six GUI shards and SingleView with
and without each optional module tested by CI. The command rejects missing or
extra TRX directories and changed contract input keys before running the existing .NET comparison. Keep isolated
worker reports outside these directories because a reused package may have no
fresh worker. These checks cover the supplied evidence. Verify the green platform
jobs and the matching product source separately.

From c7446eefb onward, include the Windows acceptance report as well (#764).
Use the collector from the corresponding revision for historical evidence.
Compare runs with the same suite inventory. For a focused comparison of the
complete Linux and macOS GUI suites, Windows acceptance and both catalogs, use

```sh
dotnet run --project tools/BookProof.CodeMetrics -c Release -- compare-trx full incremental \
  gui-tests-{linux,macos}-{1,2,3} gui-tests-windows-1 BookProof.Tests-{linux,macos}-checks
```

Each named directory must have one completed TRX with at least one passing test.
The comparison preserves test IDs, names, repeated results and individual skipped
outcomes. Runner names, timestamps and execution order do not affect the result.
Include additional suites by name when checking their coverage. A match applies
only to the requested artifacts, not to the whole workflow.
