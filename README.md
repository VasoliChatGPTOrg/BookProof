# BookProof

BookProof is a desktop EPUB editor for Windows, Linux and macOS. Its primary
workspace is a complete book editor: edit text and markup in Design, Code or
Split view; work across an EPUB's chapters as a continuous document; manage
styles, book structure, resources and metadata; navigate and search; validate
the result; and save projects or export edited EPUBs. All book processing
stays on your computer. Comparison and OCR proofing are integrated features
of the editor, not prerequisites for using it.

**[Open BookProof in the browser](https://vasolichatgptorg.github.io/BookProof/app/?demo)** — the same
workspace as a WebAssembly site, verified live on 2 December 2026. It runs entirely in the browser
tab; PDF scans are not available there yet (see [platforms](docs/PLATFORMS.md)).

## OCR-to-EPUB reconstruction and verification

One supported use case is a human-reviewed pipeline from scanned books to
finished digital editions. An original scan/PDF is processed with OCR, producing
HTML text. A first correction pass addresses uncertain OCR recognition, but
the intermediate HTML can still contain serious errors, including confidently
recognized words that make no sense in context. An AI-assisted reconstruction
then produces the intended final EPUB, correcting such passages from context
and rebuilding the book's structure: headings, page breaks, index and other
semantic markup.

The EPUB is the **editable target edition**, not presumed infallible merely
because it is the intended final result. BookProof's Compare workspace lets a
human audit changes against the OCR-corrected HTML and consult the original
scanned PDF as evidence of what was printed. This includes both textual
corrections and structural changes. The reviewer can inspect differences,
navigate corresponding locations, verify them against printed pages and correct
the EPUB; the intermediate HTML and PDF remain read-only. Difference detection,
human verification and acceptance of a correction are distinct operations.
Internal XHTML file boundaries must not obscure whole-book reading or semantic
comparison. Comparing earlier OCR stages is also useful, but is not the
application's only comparison workflow.

## Run

Build with the .NET 11 SDK pinned in global.json (C# 15); the application targets
the .NET 11 runtime. [`.editorconfig`](.editorconfig) at the repository root supplies
formatting, naming and inspection settings for Visual Studio and Rider/ReSharper.
Open BookProof.slnx with EditorConfig support enabled; no separate IDE settings
file is required. The style command enforces the remaining brace exceptions.
The single-view projects, which compile the desktop sources a second time for
the browser and mobile heads, stay out of the solution; build them by path with
`dotnet build tests/BookProof.SingleView.Tests -c Release`.

```sh
dotnet run --project src/BookProof.App
dotnet run --project src/BookProof.App -- --demo
```

GitHub checks C# formatting with `dotnet run --project tools/BookProof.CodeStyle -c Release -- --root . --check` (replace `--check` with `--write` to apply fixes).
Short array/collection initializers may stay inline; prefer `List<int> lines = [ 0 ];`
when the target type is clear. Executable blocks retain the repository brace policy.
Measure cleanup with `dotnet run --project tools/BookProof.CodeMetrics -c Release -- report --baseline 9c505b3`;
syntax tokens and line density are primary, identifier length is not a size penalty.
The measurement includes localization RESX and configuration JSON, including generated
resource accessors; moving text out of C# receives no size-reduction credit.

Application services use .NET dependency injection and validated options. The
[default settings](src/BookProof.App/Configuration/appsettings.json) are embedded,
so the standalone EXE needs no adjacent configuration file. An optional
`appsettings.json` beside the executable overrides individual `Studio` settings
on startup. These control window geometry, operation debounces and PDF cache/rendering
limits; invalid values fail startup and produce the normal crash report.
UI text lives in [English resources](src/BookProof.App/Localization/UiText.resx);
domain errors and recovery warnings use [Core resources](src/BookProof.Core/Localization/ErrorText.resx).
The build generates the typed accessors of either catalog from its RESX file.
Shared-control geometry and the defaults of the application's own dialogs live in
[theme metrics](src/BookProof.UI/Themes/StudioLayout.axaml); a module keeps those of its
controls and dialogs in its own `Themes` folder. Theme definitions can
override `Studio.Layout.*` resources without changing constructors. Constraints and
control metrics update through DynamicResource; actual user/saved window sizes take
priority. Light/Dark appearance remains independent of those dimensions.

The editor opens EPUB files. Compare accepts a reference EPUB, HTML/XHTML or
UTF-8 text and an optional scanned PDF. A text or an HTML file that is opened as
the revision becomes a new EPUB; the file itself stays unchanged. The bundled demo opens a synthetic EPUB with
references available on Compare. `--mockup compare|edit|split|code|pdf` is a
visual development fixture using the same shell, without book actions.

## Use

- File opens an EPUB or project. Home provides editing and styles. The EPUB tab
  contains book structure, language and validation. Compare brings together
  two- and three-way views, change navigation, corrections and synchronization.
- The contextual Code / Split / Design switch affects the active book source.
  Pages/Continuous and Current HTML/Entire EPUB are separate view choices.
- Revision Design paragraphs and Code share drafts and Undo. Ctrl/Cmd+Enter applies
  valid drafts; invalid source retains its last valid preview. Originals/PDF stay
  read-only. Home styles generate reusable clean CSS.
- Save writes a portable project. Export EPUB validates and writes a separate
  edited copy. Replacement/close prompts protect
  unsaved work. View changes never commit edits.
- Search commands: Ctrl/Cmd+Shift+P, or Ctrl+Q on Windows/Linux. Ctrl/Cmd+F opens
  Find; Alt+Up/Down navigates Changes. Tools can dock, float, hide and pin.
- Sync supports any two/all three sources with Locked following or Manual Sync now.
  Themes are Light/Dark/System, with independent book paper and PDF night colors.

See [workspace](docs/WORKSPACE.md), [editing/search/styles](docs/EDITING.md),
[navigation/synchronization](docs/NAVIGATION.md), [PDF](docs/PDF-WORKSPACE.md),
[review/validation](docs/VALIDATION.md) and [projects](docs/PROJECT-FORMAT.md).
Browse the [design epics](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+label%3Aepic), [open tasks](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign) and [completed work with verification](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aclosed+label%3Adesign).
[Mockups](docs/design/README.md) define the visual direction; M08 is the latest
preferred reference. [Icons](src/BookProof.UI/Assets/Icons/README.md) share themeable
paths. External [EPUBCheck](docs/EPUBCHECK.md) is separate from internal validation.

Unhandled managed errors write a crash report beside the executable, with writable
local-data/temp fallbacks: see [crash reports](docs/CRASH-REPORTS.md).

## Downloads and builds

| Platform | Architectures | Self-contained package |
|---|---|---|
| Windows | x64, ARM64, x86 | One versioned EXE |
| Linux (glibc) | x64, ARM64 | tar.gz with BookProof/BookProof.sh |
| macOS | x64, ARM64 | ZIP with BookProof.app/BookProof.sh |

No .NET installation is needed. The bundled .NET 11 runtime requires an x86-64-v2 processor
(SSE4.2 and POPCNT) on x64 and x86, and LSE atomics on Windows ARM64; see
[runtime requirements](docs/PLATFORMS.md#runtime-requirements). Windows filenames use
`BookProof-major.minor.modification.build-win-architecture.exe`; native dependencies
extract to the runtime bundle cache. Linux needs X11/XWayland, fontconfig and X11
libraries. Extract the whole Linux/macOS archive. For the unsigned, unnotarized
macOS package, first run `BookProof.sh` in Terminal. It checks the packaged app files and
asks before allowing that downloaded copy of `BookProof.app`; after approval,
the app can be opened normally. The launcher accepts `--demo` for the samples.

Download the verified packages from [GitHub Releases](https://github.com/VasoliChatGPTOrg/BookProof/releases/latest).
Each successful main build publishes direct Windows EXEs and Linux/macOS archives.
GitHub finishes the active build and coalesces subsequent pushes into the newest
pending run. The release links to the exact build and commit.
See [CI/packages/versioning/quota](docs/CI-ARTIFACTS.md), [dependencies](docs/DEPENDENCIES.md) and
[VMware guest runners](docs/SELF-HOSTED-RUNNERS.md).

```sh
sh scripts/publish.sh linux-x64
dotnet run --project tools/BookProof.Packaging -c Release -- linux-x64 0.3.0.0 artifacts/linux-x64 artifacts/downloads
```

Windows: `./scripts/publish.ps1 -Runtime win-arm64`, then run the packaging command above with `win-arm64` in both places.
Use the four-part publish version. Windows x64/x86 EXEs receive native execution
checks; ARM64 is cross-published without claiming native execution coverage.

## Local spelling dictionaries

Review → Spelling checks text using installed `.bookproofdict` files. If a
dictionary is missing, the results name the language and show the installation
folder. Put the dictionary file in that folder and run Spelling again. You can
create a portable file with Review → Export Dictionary. Installed dictionaries
provide the base vocabulary. Project and personal dictionaries add accepted
terms for their respective scopes.

## Development

Copyright © 2026 BookProof contributors. BookProof is licensed under the GNU Affero General Public License, version 3 only (SPDX `AGPL-3.0-only`). [License](LICENSE) · [Component and attribution notices](THIRD-PARTY-NOTICES.md)

[Architecture assessment](docs/ARCHITECTURE-REVIEW.md) documents remaining design debt and priorities.

Core owns parsing, DOM-linked projections, comparison, edits, validation, navigation
and project storage. App owns native controls, AvaloniaEdit and PDFium/Skia rendering.
Book resources expose immutable byte arrays; replace a resource explicitly instead
of modifying returned bytes. Resource snapshots share a persistent immutable map.
There is no web-server/Electron wrapper. Dependencies and bundled font licenses are
listed in [third-party notices](THIRD-PARTY-NOTICES.md).

Read [AGENTS.md](AGENTS.md), [new-chat/runner handoff](docs/RUNNER-HANDOFF.md) and
[current verification checkpoint](docs/design/LOOP-STATUS.md). The handoff describes
the GitHub verification and release workflow. Run the optional private book test with
`BOOKPROOF_KANT_EPUB=/path/to/Kant.epub dotnet test tests/BookProof.Core.Tests`.
The book is supplied locally. Native GUI tests use Avalonia Headless with real Skia drawing and fonts.
