# Build and test tools (#675)

Inventory reviewed at `93159ad81`. Git history contains 37 deleted Python paths under
`scripts/` and 38 under `tests/`. None remain tracked. Third-party submodules
are inventoried by commit. Historical measurement commands in documentation
refer to their original revisions.

## What replaced the scripts

| Work | Current owner | Reason for repository code |
|---|---|---|
| Build, version and release | MSBuild, NuGet and GitHub Actions | Four-part product versions and exact module receipts |
| Browser packaging and bundled notices | `build/Browser.proj`, project targets and BookProof.Packaging | Host assets, license files and supported native payload |
| Code formatting, duplicate detection and size | BookProof.CodeStyle and BookProof.CodeMetrics | Roslyn syntax, repository formatting and separate application and test counts |
| UI text generation and catalog changes | BookProof.Generators and BookProof.Catalogs | Typed keys and localized resources |
| Commands, architecture and package policy | BookProof.Build.Tests, contract projects and module tests | Test registered commands, project structure and real package contents |
| GUI capture and comparison | BookProof.App.Tests | Render through the application and compare approved images |
| Module selection, verification and distribution | BookProof.ModuleBuild and the Actions helpers below | Prove compatibility and origin before reusing binaries |
| Checklist generation, feature completion and build dispatch | GitHub issues and Actions | No custom completion or dispatch script remains |

## What still runs

Under `scripts/`, names without an extension below use Node CommonJS.

| Files | Why they remain |
|---|---|
| `run.sh`, `run.ps1`, `publish.sh`, `publish.ps1` | Local entry points for SDK commands |
| `preflight`, `runners/Setup-RunnerVMs.ps1` | Inspect capabilities and provision the supported guest images |
| `GenerateIcons.cs` | Convert the icon source into the shared Avalonia resource |
| `interface-fonts` | Use HarfBuzz to subset Noto fonts for the localized interface (#521) |
| `cleanup`, `publish-module-cleanup` | Limit cleanup to owned files and publish verified corrections |
| `module-matrix`, `module-plan`, `module-worker`, `module-timings` | Emit the Actions graph, select from one Git snapshot, run package gates and reconcile timings |
| `semantic-impact`, `impact-review` | Check symbol evidence and sample decisions independently for review |
| `dependency-report`, `integrated-inspection`, `scoped-quality` | Reconcile pins and select integration or module inputs for standard analyzers |
| `ios-simulator`, `smoke-ios`, `smoke_android.sh` | Drive platform tools and verify startup, editing, system file pickers and recovery after restart |
| `native-desktop`, `native-desktop.ps1` | Use the program on the desktop of each system with the keyboard (#63) |
| `packaging/macos-launcher.sh`, `packaging/verify-macos` | Launch and verify the distributed macOS bundle |

The two clone allowlists are data. The six composite actions in
`.github/actions/` handle desktop packaging, integration and native tests,
product composition, module restore and verification summaries. The CommonJS
helpers in `verification-summary/` serve these purposes.

* `contracts`, `impact`, `modules`, `ownership`, `packages` and `product` bind verification to package inputs.
* `distribution`, `downloads`, `release`, `retention` and `version` check deliverables and protect retained artifacts.
* `qodana`, `review` and `sarif` interpret quality evidence. `policy-tests` runs Node tests for CI policy.

## Test entry points

Of 80 projects under `tests/`, 71 import `build/test-host/Tests.props` and nine provide
fixtures. Use `dotnet test` for discovery and execution. The twelve workspace
files named `Program.cs` contain xUnit tests. The App test executable handles
captures and probes and delegates test execution to xUnit. The trimmed Reading
executable exercises the published product without shipping the test host.
Its matching contract tests run before publication.

The 28 Actions test files use `node:test`. Under `tests/browser/`, `smoke.mjs`
and the document, print and scan workflows drive a browser with a scan fixture.
`tests/ios-pickers/PickerTests.swift` uses XCUITest to answer native file pickers
in the simulator while the packaged application checks the document workflow.
`tests/runners/Test-ImageManifest.ps1` checks the guest image manifest.
The two scripts in the browser host's `wwwroot` are client code.

## Recheck the inventory

Run from the repository root after adding a script, test project or build entry point.

```sh
git ls-files scripts .github/actions tests/browser tests/runners
git grep -l 'Tests.props' -- 'tests/*/*.csproj'
git grep -L 'Tests.props' -- 'tests/*/*.csproj'
git log --diff-filter=D --format= --name-only -- '*.py' | sort -u
node --test .github/actions/verification-summary/*.test.cjs
```

The [toolchain policy](../.github/actions/verification-summary/toolchain.test.cjs)
checks tracked Python paths, dependency files and invocations in workflow,
script and build files, including MSBuild packaging projects and publish profiles.
It does not inspect untracked files or execute commands extracted from source.

## Verification cost after the migration

The [MOD-01 baseline](design/MODULE-INVENTORY-644.md#8-baseline-metrics)
records 59.1 minutes elapsed and 165.1 runner minutes for build 855.
That included integration and a failed desktop job. The table below covers
only module workers. It cannot establish an end-to-end speedup.

| GitHub checks | Packages reused in preparation | Workers passed / started | Elapsed | Runner minutes | Qodana | CodeQL including tracing | InspectCode | Test execution |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [2518](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7993045442) · two leaves | 59 | 2 / 2 | 11m 17s | 18.82 | 7.01 | 3.91 | 1.87 | 0.25 |
| [2529](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7995472875) · shared contracts and UI | 21 | 38 / 40 | 85m 24s | 411.87 | 152.98 | 84.61 | 43.17 | 4.79 |
| [2606](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8009655508) · SDK update | 0 | 61 / 61 | 125m 25s | 569.70 | 201.58 | 122.30 | 57.24 | 6.52 |
| [2621](https://github.com/VasoliChatGPTOrg/BookProof/issues/670#issuecomment-8014229274) · multiple source changes | 3 | 58 / 58 | 114m 24s | 517.88 | 183.10 | 108.62 | 52.52 | 5.99 |

Use the [timing commands](CI-ARTIFACTS.md#module-timings) with the saved job
list and logs from the same attempt. Elapsed time runs from the first worker
start to the last finish. The last four columns show selected phases in runner
minutes, summed across source and test projects. Job totals include setup and
artifact transfer. Worker success alone does not establish application acceptance.

In 2518 only Reading production code and the Lexicon test changed across the
[accumulated pushes](https://github.com/VasoliChatGPTOrg/BookProof/compare/b6912a360...8e07f2cc1).
Neither had downstream module consumers. No unrelated worker ran. The Lexicon
worker still inspected production code. Later test-only changes reused verified
binaries while running the updated tests. The [Core job](https://github.com/VasoliChatGPTOrg/BookProof/issues/703#issuecomment-8014804110)
took 311 seconds versus 468 for its original build and
[Markup](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8015001040)
took 225 versus 519. Job times include variation in runner performance.
