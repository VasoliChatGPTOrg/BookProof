# Whole-source review, December 2026 (second pass)

A requested whole-code-base pass over `src`, `tests`, `tools`, `scripts` and the
workflows, following the checklist of the monthly
[code quality review](../../.github/ISSUE_TEMPLATE/code-quality-review.md).
It follows the [December review](2026-12-review.md), which covered snapshot
`96d6f4ca` and build 706 and is unchanged by this pass.

**Reviewed SHA:** `a7bb1594`, 29 commits after `96d6f4ca` ·
**Previous review:** [#400](https://github.com/VasoliChatGPTOrg/BookProof/issues/400)

**Verification state at the time of the review.** The newest `main` SHA with a
passing test job is `3a2fcd0b`, the reviewed SHA's parent, in
[run 726](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47074317638);
its `prepare-release` and `browser` jobs failed. The test job of
[run 725](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47071402623)
at `86cc3037` also passed, with the same `browser` failure. Run 728 for
`a7bb1594` was still executing while this review was written, so no passing test
job is claimed for the reviewed SHA. The reviewed SHA differs from `3a2fcd0b`
only by `3600945` and `a7bb159`, which change `tests/browser`, `tests/ci`,
`docs`, `scripts/clean_build_runs.py` and `.github/workflows/clean-builds.yml`,
and no application source.

## Measurements

Measured with `scripts/measure_codebase.py --baseline 96d6f4ca`; the clone
report is from `scripts/check_clones.py`.

| Metric | `96d6f4ca` | `a7bb1594` |
| --- | ---: | ---: |
| Application syntax tokens | 612,162 | 620,503 |
| Application nonblank lines | 80,420 | 81,512 |
| Application token density | 7.6121 | 7.6124 |
| Application p95 tokens per line | 26 | 26 |
| Test syntax tokens | 359,196 | 369,676 |
| Test nonblank lines | 34,354 | 35,361 |
| Test token density | 10.4557 | 10.4543 |
| Test p95 tokens per line | 32 | 32 |

Growth of 8,341 application and 10,480 test tokens is explained by the features
in that range: persisted citation libraries and revision anchors, browser
storage streams and the browser Code pane, embedded CSS and XML highlighting,
the reading contents panel, cross-document note placement and the Kant corpus
workflows. Density and p95 are unchanged, so the growth is new behavior rather
than denser or more repetitive lines.

Clone scopes are unchanged from December: four source regions / 206 tokens and
562 test regions / 33,988 tokens. No new clone appeared in either scope.

## Findings

Fifteen debt findings are sub-issues of the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200).
The last row is a defect and is tracked as a bug. TD-38 to TD-42 come from the
analyzer pass below.

| ID | Finding |
| --- | --- |
| [TD-28](https://github.com/VasoliChatGPTOrg/BookProof/issues/473) | `StudioWindow` is one class across 127 partial files and 18,881 nonblank lines, 53% of `BookProof.App`, with 117 instance fields of which 89 are mutable, and seven members exceed the 66-line limit TD-01 recorded, the largest being `AttachDesignRange` at 138 lines. |
| [TD-29](https://github.com/VasoliChatGPTOrg/BookProof/issues/474) | The suppress-while-updating guard is hand-written 41 times with no owner; `_restoringLocations` is entered at twelve scopes under two incompatible disciplines and read in nineteen guards, although `DockWorkspace.BeginLayoutChange` already implements the counted scope this needs. |
| [TD-30](https://github.com/VasoliChatGPTOrg/BookProof/issues/475) | Style classes are applied from code as 173 bare literals with no typed owner and no reachability check; 26 names are dead and `studio-error` in `ParagraphFormattingDialog` leaves that dialog's validation error without the error role that `TextBlock.studio-file-error` defines. |
| [TD-31](https://github.com/VasoliChatGPTOrg/BookProof/issues/476) | Five preference stores repeat one load, lock and write policy with three concurrency disciplines and different caught exceptions, and two read their file synchronously in an initializer that the composition root resolves on the UI thread. |
| [TD-32](https://github.com/VasoliChatGPTOrg/BookProof/issues/477) | Forty-six `UiText` entries and one `ErrorText` entry are unreachable, their Serbian translations are kept current by the parity check, and nothing checks reachability. |
| [TD-33](https://github.com/VasoliChatGPTOrg/BookProof/issues/478) | The design drag-selection autoscroll keeps an unnamed 40 ms interval and ±20 px step inline in a 138-line window closure, beside `SyncScrollAnimator`, which already owns frame-paced scrolling with a named interval. |
| [TD-34](https://github.com/VasoliChatGPTOrg/BookProof/issues/479) | The `--mockup` fixture flag is threaded through production availability, status and construction code in thirteen files, including five `IsEnabled = Mockup \|\| …` rules. |
| [TD-35](https://github.com/VasoliChatGPTOrg/BookProof/issues/480) | The three `bblanchon.PDFium.*` native packages keep copied literal versions outside the shared pin properties that TD-26 established. |
| [TD-36](https://github.com/VasoliChatGPTOrg/BookProof/issues/481) | The iOS head hard-codes `ApplicationDisplayVersion`, so its build reports `0.3.0` although the workflow passes a four-part `BuildVersion`, unlike the Android head. |
| [TD-37](https://github.com/VasoliChatGPTOrg/BookProof/issues/482) | Three recorded test clones now have an owner: the `NavigationBook` fixture is duplicated inline, the footnote and page-marker suites repeat one scenario, and the bytes-preserved assertions are copied in `GuiSuite.PdfNavigation`. |
| [TD-38](https://github.com/VasoliChatGPTOrg/BookProof/issues/484) | `StudioWindow` owns 22 disposable fields, disposes nine and never disposes thirteen, among them `_scan` and `_livePdfContinuous`, which hold rendered PDF state. |
| [TD-39](https://github.com/VasoliChatGPTOrg/BookProof/issues/485) | The build runs only the SDK's default analyzer subset: no `AnalysisMode`, no trim, single-file or AOT analyzer, although warnings are already errors. Enabling them reports 402 warnings, four of which are TD-38, TD-40, TD-41 and the trim blockers for the mobile heads. |
| [TD-40](https://github.com/VasoliChatGPTOrg/BookProof/issues/486) | Four palette and gallery captions call `ResourceManager.GetString( key )` without a culture while every other catalog read names one, in an application that switches interface language at runtime. |
| [TD-41](https://github.com/VasoliChatGPTOrg/BookProof/issues/487) | `CancelSynchronization` does not stop the scroll animations it cancels: `SyncScrollAnimator.MoveAsync` takes no token, the motions are abandoned on the cancel path, and only `DisposeSynchronization` calls `StopAll`. |
| [TD-42](https://github.com/VasoliChatGPTOrg/BookProof/issues/488) | The EPUB and project archive paths are asynchronous but open every ZIP entry synchronously, at seven sites. The desktop absorbs it in `Task.Run`; the browser head has no second thread, which is the likely mechanism behind the export defect below. |
| [#483](https://github.com/VasoliChatGPTOrg/BookProof/issues/483) | Exporting a large EPUB from the browser head never produces the download in Chromium. It failed identically in runs 725 and 726, and commit `3600945` removed the assertion that covered it instead of fixing it, so browser export is now covered only for a 1,340-byte book. |

The last entry is the most urgent: `main` is green on that path only because the
failing check was dropped, against the rules to preserve regression coverage and
to fix a regression as soon as its failure is available.

## Analyzer pass

The repository's own checks were run, and then the analyzers the build does not
enable, to see what a compiler could have found. `BookProof.App` built with

```
-p:AnalysisMode=All -p:EnforceCodeStyleInBuild=true -p:TreatWarningsAsErrors=false
-p:EnableTrimAnalyzer=true -p:EnableSingleFileAnalyzer=true -p:EnableAotAnalyzer=true
```

reports 402 warnings. Most are noise for this project and TD-39 records which
rules to enable and which to turn off with their reason. The signal was
`CA1001`/`CA2000` (TD-38), `CA1304` (TD-40), `CA2025` (TD-41) and four
`IL2026`/`IL3050` trim and AOT warnings naming the two `JsonSerializer`
reflection sites that keep the mobile and browser heads untrimmed.

`BookProof.Core` is not covered by that run: MSBuild treated it as up to date,
so its analyzers never ran. Rebuilding Core alone with the same flags reports
**1,064 warnings**. Most of that is noise and had to be read before it meant
anything:

- `CA1062` (586) asks for argument validation that nullable analysis already
  states.
- The culture rules look alarming at 182 but are not: `CA1307`'s 96 are
  `IndexOf( char )`, `Contains( char )` and `Replace( string, string )`, which
  are ordinal by definition, and `CA1308`'s 44 ask for `ToUpperInvariant` where
  lowercase is the canonical form for markup. Core already uses
  `ToLowerInvariant` 31 times and `ToLower()` never. Only `CA1310`'s two sites
  are genuinely locale-dependent, `Books/Book.cs:179` and
  `Review/Persistence/ReviewProject.Archive.cs:172`, both minor.
- `CA2227` (54) with `CA1002` and `CA1819` (60) report settable collection
  properties, exposed `List<T>` and array-returning properties on the public
  surface, which is worth weighing against the recorded aim of immutable data at
  concurrency boundaries.
- `CA2007` (90) shows Core using `ConfigureAwait( false )` in places such as
  `OutputFile.WriteAsync` and not in these, so the library is inconsistent with
  itself.
- `CA1849` (14 warnings over seven sites) is the real finding: synchronous ZIP
  work inside asynchronous methods, which TD-42 records. The desktop project is clean of vulnerable and deprecated
packages (`dotnet list package --vulnerable --include-transitive`,
`--deprecated`).

Outside C#: `ruff check` over `scripts` and `tests` reports one unused import
(`scripts/preflight.py:21`), one placeholder-free f-string
(`scripts/generate_icons.py:76`) and otherwise style preferences; its twelve
`subprocess-run-without-check` hits are all deliberate, because every one of
those call sites inspects `returncode` itself. `mypy --ignore-missing-imports`
reports one real typing defect: `scripts/package.py:67` adds `".0"` to the
`str | None` that `findtext(".//Version")` returns, so removing or moving that
csproj `Version` element would crash the packaging script with a `TypeError`
instead of a named error — worth keeping in mind for TD-36, which moves version
ownership. `node --check` passes for both browser suites; ESLint needs a repo
config before it says anything useful, since the repository has none.

## Boundaries checked and found sound

- **Core independence.** `BookProof.Core.csproj` references only AngleSharp,
  AngleSharp.Css, DiffPlex and the generators as an analyzer. No Core source
  mentions Avalonia, SkiaSharp, PDFium or PDFtoImage, and
  `tests/ci/test_architecture.py` enforces the direction.
- **Silenced diagnostics.** No `#pragma warning disable`, `NoWarn`,
  `SuppressMessage` or `UnconditionalSuppressMessage` exists in `src`, `tests`,
  `tools` or the shared props, and `Directory.Build.props` keeps C# 15,
  `net10.0`, nullable analysis and warnings as errors for every project.
- **Swallowed exceptions.** Every bare `catch` in `src` rethrows after cleanup
  (`DocumentViews`, `App.axaml.cs`, `SyncScrollAnimator`,
  `DockWorkspace.ProjectState`, `StudioRuntime`). The unfiltered catches in
  `CrashReporting` each carry the reason they continue, and the handler installs
  `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` and
  `Dispatcher.UIThread.UnhandledException`, so none of the six discarded tasks
  in `src` can hide a failure.
- **Composition root.** `StudioRuntime` builds the provider with
  `ValidateOnBuild` and `ValidateScopes`, every store is registered there, and
  no `*Override` delegate or service locator remains. Static state is limited to
  the crash handler and the input gate.
- **Platform heads.** One `#if` (`BROWSER` in `AssemblyInfo.cs`) and two
  `OperatingSystem.IsBrowser()` checks carry all platform divergence; the
  browser, Android and iOS heads each host the shared single-view build.
- **Localization contracts.** `UiText` and `ErrorText` are generated from the
  catalogs at build time, their 2,501 and 521 entries each have a Serbian
  translation with matching placeholders, and `CoreSuite.MarkupAndErrors` proves
  that every `InspectionRule` member has the entry `InspectionRow` composes.
- **Saved formats.** `ReviewProject.ParseManifest` accepts only versions 1 and 2
  and refuses anything else with a localized message; the citation library
  refuses a foreign `SchemaVersion` the same way, and the compatibility copy
  covers unsupported workspace and docking settings rather than format versions.
- **Threads.** All 49 `Task.Run` bodies in `BookProof.App` call Core functions
  rather than controls, there is no synchronous `Dispatcher.UIThread.Invoke`, and
  the only blocking wait is `DistributionVerification` in `Program.cs`, before
  any window exists.
- **Commands.** `StudioCommandCatalog.PendingPlacements` is empty and every
  command keeps one catalog definition.

## Observations without an issue

Recorded for the owner rather than filed, because the fix is a policy decision
or the cost outweighs the gain.

- Ten directories sit exactly at the twelve-file cap that
  `test_architecture.py` enforces, six of them under `Studio`. The next file in
  any of them forces a new directory whether or not that is the right grouping,
  and `StudioWindow` already spreads over 25 directories, so the rule now shapes
  the layout rather than measuring it. Worth revisiting together with TD-28.
- The temporary-file-then-`File.Move` write policy exists twice, in
  `Core/Infrastructure/OutputFile.WriteAsync` and
  `App/Infrastructure/PreferenceFile.WriteJson`, with the same temporary-name
  convention. One owner would need `OutputFile` to become public Core API.
- `_sourcePanelEditor` sets `MinHeight = 160` as a literal in
  `StudioWindow.SourcePanel.cs:11`, while every comparable dimension comes from
  `StudioLayout` through its 60 `Number` and `Thickness` lookups.
- The null-forgiving operator appears on 75 lines, mostly stating an invariant
  the compiler cannot see. The one repeated shape is
  `HasCurrentAnalysis && _analysis!.…` in `SourceEditorFeatures`, which a
  pattern-matching accessor would state instead of asserting.
- `CoreSuite.MarkupAndErrors` reaches the internal `InspectionRule` enum through
  a reflected type name, so a typo there surfaces as a reflection failure rather
  than a compile error.
- `prepare-release` failed in run 726 at the "Open a draft for this tested
  build" step while it succeeded in run 725. Release drafting has been refused
  before (HTTP 403 in run 296), so this is recorded rather than filed; it needs
  the next run's result to tell a transient refusal from a regression.
