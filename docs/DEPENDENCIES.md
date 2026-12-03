# Dependencies

Every version BookProof builds with is named once: NuGet packages and the C# language version in
`Directory.Build.props`, the SDK in `global.json`, actions and toolchains in `.github/workflows`, and the browser
check packages in `tests/browser/package.json` with its committed lockfile. This page records which version is
selected, what is available and why a newer release is not taken.

Last checked: 3 December 2026.

## Keeping it current

- `python3 scripts/dependency_report.py` lists every restored NuGet package, direct and transitive, with its latest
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
| .NET SDK / runtime | 11.0.100 / 11.0.0 | 11.0.100 / 11.0.0 | MIT | [dotnet/core release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json) |
| Avalonia family | 12.2.1 | 12.2.1 | MIT | NuGet `Avalonia` |
| AvaloniaEdit | 12.0.0 | 12.0.0 | MIT | NuGet `Avalonia.AvaloniaEdit` |
| AngleSharp | 1.11.0 | 1.11.0 | MIT | NuGet `AngleSharp` |
| AngleSharp.Css | 1.6.0 | 1.6.0 | MIT | NuGet `AngleSharp.Css` |
| DiffPlex | 1.9.0 | 1.9.0 | Apache-2.0 | NuGet `DiffPlex` |
| Microsoft.Extensions configuration, DI, options | 11.0.0 | 11.0.0 | MIT | NuGet |
| Microsoft.CodeAnalysis.CSharp (generators, tests) | 5.12.0 | 5.12.0 | MIT | NuGet; the compiler of SDK 11.0.100 |
| SkiaSharp (through Avalonia.Skia) | 3.119.4 | 4.159.0 | MIT | NuGet `SkiaSharp` |
| HarfBuzzSharp (through Avalonia.HarfBuzz) | 8.3.1.3 | 15.0.0.100 | MIT | NuGet `HarfBuzzSharp` |
| Svg.Skia | 4.9.1 | 5.2.5 | MIT | NuGet `Svg.Skia` |
| PDFtoImage | 5.2.1 | 5.4.0 | MIT | NuGet `PDFtoImage` |
| PDFium (Linux, Windows, macOS) | 160.0.8193 | 160.0.8193 | Apache-2.0 packaging; PDFium BSD-style | NuGet `bblanchon.PDFium.*` |
| actions/checkout, setup-dotnet, setup-python, upload-artifact | v7, v6, v7, v7 | v7.0.1, v6.1.0, v7.1.0, v7.0.2 | MIT | github.com/actions |
| actions/setup-java, setup-node | v6, v7 | v6.3.0, v7.2.0 | MIT | github.com/actions |
| Node.js (browser checks) | 26 | 26.14.0 LTS | MIT | nodejs.org |
| Python (Windows packaging) | 3.15 | 3.15.2 | PSF-2.0 | actions/python-versions |
| Java (Android build) | 21 (Microsoft OpenJDK) | 25 LTS | GPL-2.0 with Classpath Exception | setup-java |
| Playwright | 1.65.2 | 1.65.2 | Apache-2.0 | npm |
| fflate | 0.8.3 | 0.8.3 | MIT | npm |

The licenses of distributed components are listed in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md); the
packages' own license files ship under `licenses/` in every desktop package.

## Exceptions

- **SkiaSharp 4, Svg.Skia 5 and PDFtoImage 5.3 and later.** Avalonia.Skia 12.2.1, the newest Avalonia, requires
  SkiaSharp 3.119.4 and HarfBuzzSharp 8.3.1.3. Svg.Skia 5.2.5 requires SkiaSharp 4.151.1 and HarfBuzzSharp 14.4.0;
  PDFtoImage 5.3 and later require SkiaSharp 4.150.1. Taking either would load a second native Skia ABI next to
  Avalonia's renderer, so Svg.Skia stays on 4.9.1 and PDFtoImage on 5.2.1, their last SkiaSharp 3 releases, until
  Avalonia moves to SkiaSharp 4. Dependabot ignores those majors.
- **Two Linux Skia native packages.** Avalonia brings `SkiaSharp.NativeAssets.Linux` 3.119.4 and PDFtoImage
  `SkiaSharp.NativeAssets.Linux.NoDependencies` 3.119.2. Both contain `libSkiaSharp.so`; the published `linux-x64`
  application carries the 3.119.4 file, identical to Avalonia's package, so the managed and native Skia versions match.
- **Transitive packages owned by their parents.** ExCSS (Svg.Skia), Tmds.DBus.Protocol (Avalonia.FreeDesktop) and the
  `System.*` and `Microsoft.CodeAnalysis.Analyzers` packages of the netstandard2.0 generators resolve to the versions
  their parents were built and tested with. The report lists their newer releases for review.
- **Mobile PDFium.** The Android and iOS PDFium packages target only their platform frameworks. Until the mobile heads
  pin them (#518), those heads receive PDFtoImage's PDFium 147.0.7690.
- **Java 21.** The Android job stays on JDK 21, the version the .NET for Android workload is documented with; JDK 25
  is not validated for it here.
- **Microsoft.CodeAnalysis.CSharp** moves only with the SDK in `global.json`, because the generators load into that
  compiler, so Dependabot does not propose it separately.

## Evidence

Checked on 3 December 2026 on Linux x64 with SDK 11.0.100:

- NuGet reports no vulnerable or deprecated package (`dotnet list package --vulnerable` and `--deprecated`, transitive).
- `npm ci` in `tests/browser` installs the locked Playwright 1.65.2 and fflate 0.8.3 and reports no vulnerabilities.
- The Release build, Core, GUI and single-view suites, the GUI capture baselines and the CI script tests pass for the
  upgraded stack. The Windows and macOS native launches, the mobile heads and the browser site still need their GitHub
  jobs.
