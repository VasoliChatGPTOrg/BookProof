# Dependencies

Every version BookProof builds with is named once: NuGet packages and the C# language version in
`Directory.Build.props`, the SDK in `global.json`, actions and toolchains in `.github/workflows`, and the browser
check packages in `tests/browser/package.json` with its committed lockfile. This page records which version is
selected, what is available and why a newer release is not taken.

Last checked on 3 December 2026. The SDK and bundled runtime, NuGet and npm were checked again on 2 January 2027.

## Keeping it current

- `node scripts/dependency-report.cjs` lists every restored NuGet package, direct and transitive, with its latest
  stable version, NuGet's vulnerability and deprecation findings, the pins, the workflow actions and toolchains, and the
  browser check packages. `--offline` skips the lookups of actions and npm packages; `--fail-on-findings` exits with 1
  for a vulnerable or deprecated package.
- The monthly **Open code quality review** workflow runs the report with `--fail-on-findings`, adds it to the job
  summary and keeps it as the `dependency-report` artifact.
- Dependabot (`.github/dependabot.yml`) proposes monthly grouped updates for actions, NuGet packages, the SDK and the
  browser check packages. Its pull requests run the normal build and never publish: releases come only from `main` and
  version tags. Nothing merges them automatically, and a major release arrives in its own pull request.

## Selected versions

| Dependency | Selected | Latest stable | License | Source |
|---|---|---|---|---|
| .NET SDK / runtime | 11.0.101 / 11.0.1 | 11.0.101 / 11.0.1 | MIT | [dotnet/core release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json) |
| Avalonia family | 12.2.2 | 12.2.2 | MIT | NuGet `Avalonia` |
| AvaloniaEdit | 12.0.0 | 12.0.0 | MIT | NuGet `Avalonia.AvaloniaEdit` |
| AngleSharp | 1.11.0 | 1.11.4 | MIT | NuGet `AngleSharp` |
| AngleSharp.Css | 1.6.0 | 1.6.2 | MIT | NuGet `AngleSharp.Css` |
| DiffPlex | 1.9.0 | 1.9.0 | Apache-2.0 | NuGet `DiffPlex` |
| Microsoft.Extensions configuration, DI, options | 11.0.1 | 11.0.1 | MIT | NuGet |
| Microsoft.CodeAnalysis.CSharp (generators, tests) | 5.12.0 | 5.13.0 | MIT | NuGet; the compiler of SDK 11.0.101 |
| SkiaSharp and its native assets | 4.159.0 | 4.159.0 | MIT | NuGet `SkiaSharp` |
| HarfBuzzSharp and its native assets | 15.0.0.100 | 15.0.0.100 | MIT | NuGet `HarfBuzzSharp` |
| Svg.Skia | 5.2.5 | 6.0.0 | MIT | NuGet `Svg.Skia` |
| PDFtoImage | 5.4.0 | 6.1.0 | MIT | NuGet `PDFtoImage` |
| PDFium (Linux, Windows, macOS) | 160.0.8193 | 162.0.8244 | Apache-2.0 packaging; PDFium BSD-style | NuGet `bblanchon.PDFium.*` |
| PDFium (browser WebAssembly archive) | 160.0.8193 | 160.0.8193 | Apache-2.0 packaging; PDFium BSD-style | NuGet `Sungaila.PDFium.BlazorWebAssembly` |
| MimeKit.Core, PeachImage, System.Security.Cryptography.Pkcs (print engine) | 5.0.0, 0.8.1, 11.0.0 | 5.2.1, 0.8.1, 11.0.1 | MIT | NuGet |
| xunit.v3 family, xunit.runner.visualstudio (tests) | 3.2.2, 4.0.2 | 4.0.4, 4.0.2 | Apache-2.0 | NuGet |
| Microsoft.NET.Test.Sdk, Microsoft.Testing.Platform (tests) | 18.13.0, 2.5.3 | 18.13.0, 2.5.3 | MIT | NuGet |
| YamlDotNet (repository tests) | 18.1.2 | 18.1.2 | MIT | NuGet |
| Workload set for Android, iOS and WebAssembly | 11.0.101.2 | not checked | MIT | `BOOKPROOF_WORKLOAD_VERSION` in `build.yml` |
| actions/checkout, setup-dotnet, upload-artifact | v7, v6, v7 | v7.0.1, v6.1.0, v7.0.2 | MIT | github.com/actions |
| actions/setup-java, setup-node | v6, v7 | v6.3.0, v7.2.0 | MIT | github.com/actions |
| JetBrains/qodana-action and the `jetbrains/qodana-dotnet` linter image (CI inspection only, not distributed) | v2026.3, 2026.3 | v2026.3.2 | Apache-2.0 action; the linter is a licensed JetBrains product that needs the `QODANA_TOKEN` secret | github.com/JetBrains/qodana-action |
| JetBrains.ReSharper.GlobalTools (CI InspectCode only) | 2026.3.0.2 | 2026.3.0.2 | JetBrains CLI license; not distributed | nuget.org/packages/JetBrains.ReSharper.GlobalTools |
| github/codeql-action (CI only) | v4 | v4 | MIT action; CodeQL CLI license applies | github.com/github/codeql-action |
| Node.js (browser checks) | 26 | 26.14.0 LTS | MIT | nodejs.org |
| Java (Android build) | 21 (Microsoft OpenJDK) | 25 LTS | GPL-2.0 with Classpath Exception | setup-java |
| Playwright | 1.66.1 | 1.66.1 | Apache-2.0 | npm |
| fflate | 0.8.4 | 0.8.4 | MIT | npm |

The licenses of distributed components are listed in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md); the
packages' own license files ship under `licenses/` in every desktop package.

## Exceptions

- **The bundled .NET runtime.** The self-contained desktop packages carry the runtime that the SDK chooses. It is 11.0.1 since d9937a252.
  The [release notes of 11.0.1](https://github.com/dotnet/core/blob/main/release-notes/11.0/11.0.1/11.0.1.md) of 8 December 2026
  list security corrections, among them the reading of ZIP archives (CVE-2026-133285), the container of every EPUB and project.
  The dependency report lists NuGet packages and not the runtime, so compare the runtime by hand.
- **The graphics group of January 2027** ([proposal 719](https://github.com/VasoliChatGPTOrg/BookProof/pull/719)) cannot be taken as it is.
  - PDFtoImage 6.0 and 6.1 require SkiaSharp 4.159.0. The Windows x86 application stays on 4.151.1, as described below.
  - PDFium 162 has no package for the browser. The newest one there is 160.0.8193, and every platform carries the same release.
  - The proposal raises `SkiaSharpApiVersion` to 4.159.0. Modules compiled against it do not load on Windows x86.
  - Svg.Skia 6.0.0 has the same minimums as 5.2.5, SkiaSharp 4.151.1 and HarfBuzzSharp 14.4.0. It has not been tried.
- **Browser tests** use Playwright 1.66.1 with the matching Noble image pinned by its OCI index digest in `build.yml` and fflate 0.8.4.
  Update the lock and image together so all three engines match the client.
- **Other newer releases** in the table above have not been tried. xunit.v3 4 is a new major version.

- **Defects of Avalonia 12.2 that the application avoids.** Try the test that each entry names without its class after an upgrade,
  and remove the class when the test passes.
  - `SeparateSpaceFormatter` in `BookProof.UI`: a selection over several spaces at which a line of Arabic, Hebrew or other
    right-to-left text wraps ended the program ("Covered length must be greater than zero"). 12.2.2 still has the defect.
    Test: `ShellChecks.MixedDirectionsCanBeSelected` (#521).
  - `RemovedViewboxes` in `BookProof.UI`: a replaced page stayed in memory through the styles of its icons until the window closed.
    12.2.2 still has the defect. Test: `SharedControlTests.RemovedViewboxReleasesStyles` (#63).
- **Matched Skia and HarfBuzz packages.** Avalonia 12.2.2 renders its browser head with SkiaSharp 4.151.2 and
  HarfBuzzSharp 14.2.1.200 while its desktop packages still list SkiaSharp 3.119.4 and HarfBuzzSharp 8.3.1.3 as
  minimum versions. Svg.Skia 5.2.5 requires SkiaSharp 4.151.1 and HarfBuzzSharp 14.4.0, and PDFtoImage 5.4.0 requires
  SkiaSharp 4.150.1. The default pins are SkiaSharp 4.159.0 and HarfBuzzSharp 15.0.0.100. Windows x86
  selects SkiaSharp 4.151.1 for both the managed package and its native assets after
  [build 764](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47407316233/job/145321485677)
  recorded a 4.159.0 access violation in the font stream API used by Avalonia. Portable PdfEvidence and
  DocumentSurfaces packages compile against 4.151.1 so the same packages restore on x86 and hosts with newer pins.
  Native verification exercises that API with the packaged executable.
- **Two Linux Skia native packages.** Avalonia lists `SkiaSharp.NativeAssets.Linux` and PDFtoImage the
  fontconfig-free `SkiaSharp.NativeAssets.Linux.NoDependencies`; both are pinned to 4.159.0 and both contain
  `libSkiaSharp.so`. The published `linux-x64` application carries the fontconfig build, identical to the file in
  `SkiaSharp.NativeAssets.Linux` 4.159.0, which is why Linux packages need fontconfig.
  The PdfEvidence test project lists the fontconfig-free package at 4.151.1, the release its module compiles against:
  PDFtoImage alone brings the 4.150.1 library, which SkiaSharp 4.151.1 refuses to load, so the module's own tests
  could not render a page on Linux (#686). That reference reaches no distributed package.
- **Transitive packages owned by their parents.** Tmds.DBus.Protocol (Avalonia.FreeDesktop) and the
  `System.*` and `Microsoft.CodeAnalysis.Analyzers` packages of the netstandard2.0 generators resolve to the versions
  their parents were built and tested with. The report lists their newer releases for review.
- **Mobile PDFium.** Android and iOS pin PDFium 160.0.8193. The iOS app directly links the PDFium framework,
  whose device and simulator binaries declare iOS 17. The older 152.0.7961 binaries declare iOS 26.
  [Mobile build 59](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47449034924) published the inspected
  artifacts. Mobile runtime verification remains in #518.
- **Browser PDFium.** PDFtoImage 5.4.0 lists `Sungaila.PDFium.BlazorWebAssembly` 158.0.8125 for the browser, whose
  archive was built for the .NET 10 Emscripten toolchain. The browser build pins 160.0.8193, which carries an archive
  for `net11.0-browser` and matches the desktop and mobile PDFium; it links with Emscripten 6.0.2 of SDK 11.0.100 (#572).
- **Java 21.** The Android job stays on JDK 21, the version the .NET for Android workload is documented with; JDK 25
  is not validated for it here.
- **Microsoft.CodeAnalysis.CSharp** moves only with the SDK in `global.json`, because the generators load into that
  compiler, so Dependabot does not propose it separately.

## Evidence

The versions were compared again on 23 December 2026. The results below were not repeated then. Checked on 3 December 2026 on Linux x64 with SDK 11.0.100:

- NuGet reports no vulnerable or deprecated package (`dotnet list package --vulnerable` and `--deprecated`, transitive).
- `npm ci` in `tests/browser` installs the locked Playwright 1.65.2 and fflate 0.8.3 and reports no vulnerabilities.
- The Release build, Core, GUI and single-view suites, the GUI capture baselines and the CI script tests pass for the
  upgraded stack. The Windows and macOS native launches, the mobile heads and the browser site still need their GitHub
  jobs.
