# Build and test tools (#675)

Inventory at `445bd037e`. Git history contains 37 deleted Python paths under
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
| `cleanup`, `publish-module-cleanup` | Limit cleanup to owned files and publish verified corrections |
| `module-matrix`, `module-plan`, `module-worker`, `module-timings` | Emit the Actions graph, select from one Git snapshot, run package gates and reconcile timings |
| `semantic-impact`, `impact-review` | Check symbol evidence and sample decisions independently for review |
| `dependency-report`, `integrated-inspection`, `scoped-quality` | Reconcile pins and select integration or module inputs for standard analyzers |
| `ios-simulator`, `smoke-ios`, `smoke_android.sh` | Drive platform tools and check application startup |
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

Of 77 test projects, 71 import `build/test-host/Tests.props` and six provide
fixtures. Use `dotnet test` for discovery and execution. The twelve workspace
files named `Program.cs` contain xUnit tests. The App test executable handles
captures and probes and delegates test execution to xUnit. The trimmed Reading
executable exercises the published product without shipping the test host.
Its matching contract tests run before publication.

The 28 Actions test files use `node:test`. Under `tests/browser/`, `smoke.mjs`
and the document, print and scan workflows drive a browser with a scan fixture.
`tests/runners/Test-ImageManifest.ps1` checks the guest image manifest.
The two scripts in the browser host's `wwwroot` are client code.

## Recheck the inventory

Run from the repository root after adding a script, test project or build entry point.

```sh
git ls-files scripts .github/actions tests/browser tests/runners
git grep -l 'Tests.props' -- 'tests/*/*.csproj'
git log --diff-filter=D --format= --name-only -- '*.py' | sort -u
node --test .github/actions/verification-summary/*.test.cjs
```

The [toolchain policy](../.github/actions/verification-summary/toolchain.test.cjs)
checks tracked Python paths, dependency files and invocations in workflow,
script and build files, including MSBuild packaging projects and publish profiles.
It does not inspect untracked files or execute commands extracted from source.
