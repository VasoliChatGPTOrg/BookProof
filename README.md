# BookProof

A C#/.NET desktop application for reviewing AI-processed OCR books. The native
Avalonia UI runs on Windows, Linux, and macOS. Book and PDF processing stays local;
the application does not call an LLM or upload books to a server.

## Current interface and implementation status

**The new workspace is the default application UI.** Normal startup opens it;
`--demo` loads the included books and PDF into that same workspace. Ribbon,
editors, tabs, Inspector, and bottom panels are developed in this interface.
The first UI commit established the controls; their actions are implemented
incrementally through feature commits.

The [mockup catalog](docs/design/README.md) defines the visual direction.
[FEATURES.md](docs/design/FEATURES.md) tracks remaining requirements; verified
items move to [COMPLETED.md](docs/design/COMPLETED.md) with their IDs and evidence.
The presence of a control does not imply that its feature is complete.

[BookProof Outline](src/BookProof.App/Assets/Icons/README.md) provides 92 SVG icons,
Avalonia geometries, and light/dark contact sheets using shared paths.
`--mockup compare|edit|split|code|pdf` is an isolated development fixture without
book actions. No special flag is needed to use the new production UI.
The previous MainWindow implementation and its styles have been removed.

## Crash reports

Unhandled managed errors produce `BookProof-crash-*.txt` beside the application
before it exits. The report includes the version, runtime/platform information,
and complete exception/inner-exception stack traces. If that directory is not
writable, a local application-data or temporary fallback is used. See
[crash report locations and coverage](docs/CRASH-REPORTS.md).

An explicit project save also stores editor modes, active source, selections,
ribbon preferences, and PDF focus. See [project/workspace persistence](docs/PROJECT-FORMAT.md).
Unedited resources retain their bytes; [serialization and encoding rules](docs/SERIALIZATION.md)
describe the permitted changes after an explicit edit.

## Inputs

1. **Original:** EPUB or HTML/XHTML exported by FineReader or another baseline.
2. **Revision:** the processed EPUB to inspect and correct.
3. **Source PDF:** an optional scan of the printed source.

The included `samples/` are synthetic examples. `--demo` loads all three files;
user-supplied books are not included in distributions.

## Run from source

Install the .NET 10 SDK and open `BookProof.slnx` in Rider/Visual Studio, or run:

```sh
dotnet run --project src/BookProof.App
dotnet run --project src/BookProof.App -- --demo
```

## Downloads and builds

The **Build desktop apps** GitHub Actions workflow validates the solution on
push, pull request, and manual dispatch, then builds these distributions:

| Platform | Architectures | Package |
|---|---|---|
| Windows | x64, ARM64, x86 | One versioned self-contained EXE |
| Linux (glibc) | x64, ARM64 | tar.gz with BookProof and BookProof.sh |
| macOS | Intel x64, Apple Silicon ARM64 | ZIP with BookProof.app and BookProof.sh |

Users do not need the .NET Runtime or SDK. Windows downloads contain only
`BookProof-major.minor.modification.build-win-architecture.exe`; run it directly.
The EXE bundles native libraries, demo books, a font, and licenses. Native libraries
extract automatically into the runtime's temporary bundle cache. Open **Licenses**
in the command palette to read bundled notices. Linux/macOS archives include
launchers, samples, notices, START-HERE.txt, and SHA-256 checksums; extract the whole
archive before launching.

The new GUI starts at version **0.3.0**. CI appends its workflow run number, for
example `BookProof-0.3.0.123-win-x64.exe`. The same four-part version is embedded in
.NET/Windows metadata. Reruns keep their original number; coalesced runs can leave
gaps. Tags such as `v0.3.1` select the first three components for that release.

Open **Actions → Build desktop apps → successful main run → Artifacts** and select
your platform. GitHub wraps Actions artifacts in ZIP during download, even when
the artifact contains one EXE; this is GitHub's transport format. Tagged **Releases**
provide direct EXE downloads. Ordinary branch pushes do not change older releases.
Main artifacts replace older eligible runtime archives and have one-day retention;
tag artifacts keep 30 days. See [CI distribution](docs/CI-ARTIFACTS.md) for cleanup,
quota recovery, and the test-only exception while GitHub recalculates storage.

One workflow runs at a time per branch/ref. New pushes wait; the newest pending
run contains the accumulated commits. The active run finishes, and each job checks
out the same immutable commit. Windows x64/x86 distributions are executed from an
otherwise empty directory to verify version metadata, native PDF/image/font
loading, bundled books/notices, and the crash-report directory. ARM64 is
cross-published, without claiming a native execution check.

Run the EXE on Windows, ./BookProof.sh on Linux, or BookProof.app/./BookProof.sh on
macOS. Add `--demo` to load samples. Linux needs X11/XWayland, glibc, fontconfig,
and X11 libraries. macOS bundles are unsigned and not notarized.

Local distribution build:

```sh
sh scripts/publish.sh linux-x64
python3 scripts/package.py --runtime linux-x64 --publish-dir artifacts/linux-x64
```

On Windows use `./scripts/publish.ps1 -Runtime win-arm64`, then package that publish
directory with `scripts/package.py`. Python 3.11+ is needed for packaging only.

For two isolated VMware Workstation Pro runners and the optional self-hosted
workflow mode, see [VM runner setup](docs/SELF-HOSTED-RUNNERS.md).

## Working in the new interface

**File** opens originals, revisions, and projects. A single revision can be edited
without a baseline. **View → Mode** switches Edit/Compare. The local
**Code / Split / Design** actions below the document affect the active EPUB
source. **View → Presentation** selects Pages/Continuous and Current HTML/Entire
EPUB. Rulers are optional rather than a permanent toolbar.

**Book** lists every stored resource under Text, Styles, Images, Fonts, Package and
navigation, and Other. Text files show reading order, auxiliary content, headings
and IDs. Resource types use manifest declarations as well as file extensions.
Originals have explicit read-only labels. Text resources open in the appropriate
source view; non-content resources remain read-only. Binary selections show
type/path/size metadata in Inspector without changing the active document or draft.
Binary preview/replacement and controlled CSS/resource editing remain in the backlog.

Selecting a heading or ID navigates to its actual Code/Design location, including
the Design half of Split, both page flows, and cross-file Entire EPUB views.
Nested IDs navigate to their containing visible block. Elements without a visible
Design block explain that Code inspection is required. Unique anchors are resolved
again after draft edits; ambiguous headings refresh the outline before another
selection, and invalid source drafts never receive a guessed caret location.
Book's context menu, F5 while focused, and command search can refresh the outline
without replacing the current editor.

Ctrl/Cmd+F opens Find with explicit **Current document**, **Revision EPUB**, and
**Changes** targets. Literal source results include drafts and navigate to the
actual file/range in Code; Changes uses the visible review filter. Searching keeps
originals and pending drafts intact. See [Find targets and current capabilities](docs/FIND.md).

Split shows source and editable Design beside each other with one shared draft
and transaction history. Drag its divider, or focus it and use Left/Right arrow
keys. Home or a double-click restores equal widths. The divider ratio survives
view changes and project save/reopen; originals remain read-only in both halves.

View changes retain directional selections and approximate reading anchors.
The footer zoom affects the active source without changing EPUB styles; PDF keeps
its own zoom/fit and page viewport. See [view continuity](docs/VIEW-CONTINUITY.md).

Double-click a paragraph in Design to edit it. Source and Design share drafts;
`Ctrl+Enter`/`Cmd+Enter` applies valid drafts. Invalid source remains intact and
keeps the last valid preview. **Save** stores a project; **Export EPUB** writes a
new revision under the active validation profile. **View → Theme** selects
Light/Dark/System.

Export EPUB requires a separate `.epub` destination and protects known input and
project paths, including symbolic-link aliases. Cancelling its file picker leaves
drafts unapplied; a successful export does not mark the project as saved.
Save and Export explain missing inputs and invalid drafts through their disabled
state and accessible help. During a write they show Saving/Exporting and lock
document input. Failed writes keep a visible Retry action and the last error until
a successful retry or a new input/project replaces that context.

The header's **Search commands** button opens a keyboard-searchable command list
(`Ctrl/Cmd+Shift+P`, or `Ctrl+Q` on Windows/Linux). Search by action, panel, or named
style; unavailable commands explain which input or selection is needed. Enter
runs the selected available action, and Escape closes the list. Searching for
Inspector can reveal it while retaining all three comparison sources.

Changes and Correction follow the selected difference. Mark reviewed/Mark pending
changes only review state. Apply & next applies a correction before advancing.
Read-only originals and unchanged EPUB resources remain preserved. Closing or
replacing inputs offers save/discard/cancel when changes exist.

Validation identifies its captured project version and committed-revision scope.
Pending drafts, stale profile/book results, and failed validation have explicit
states in both Inspector and the Validation tool window. Review → Validation
re-runs the check without applying drafts. See [validation scope and freshness](docs/VALIDATION-SCOPE.md).

Three-way comparison displays the rendered original PDF, original book, and
revised EPUB simultaneously. PDF page navigation and zoom are independent of
EPUB editor modes. The Inspector collapses to make room for the three panes.

Narrower windows automatically hide Inspector below 1280 pixels and the navigator
below 1080 pixels, keeping the document area usable down to the supported 980-pixel
minimum. **Panels** or command search reveals a tool and keeps it visible until
**Panels → Automatic panel layout** restores automatic behavior. Explicitly
revealed panels are remembered in the project; resizing preserves the existing
editors, drafts, caret and panel widths.

The [active backlog](docs/design/FEATURES.md) remains authoritative for unfinished
features, including further docking, PDF alignment, formatting, and inspection.
[Historical workflows](docs/LEGACY-WORKFLOWS.md) document the retired interface and
existing core semantics during migration; they are not a second production UI.

## Verification and architecture

```sh
dotnet build BookProof.slnx -m:1
dotnet run --project tests/BookProof.Tests
dotnet run --project tests/BookProof.App.Tests
python3 -m unittest discover -s tests/packaging -v
python3 scripts/generate_icons.py --check
dotnet run --project tests/BookProof.Tests -- "/path/to/Kant.epub"
```

Core checks cover markup-independent comparison, Unicode, inline word boundaries,
hyphens, footnotes/relocation, links, hidden content, corrections, archive paths,
project round trips, PDF calibration, and content preservation. The optional
external Kant fixture checks 80 references, 80 note bodies, and 393 page markers;
it is not bundled. Native GUI checks use Avalonia Headless with real Skia drawing
and embedded fonts, including an assertion that the legacy GUI is absent.

`BookProof.Core` contains parsing, DOM-linked text projection, the DiffPlex adapter,
editing, inspection, mapping, and portable project storage. `BookProof.App`
contains the native workspace, AvaloniaEdit source editor, and PDFium/Skia
rendering. Application code is C#/XAML, without Electron or a web-server wrapper.

## Dependencies

Avalonia 12.1.5, AvaloniaEdit 12.0.0, AngleSharp 1.10.0, AngleSharp.Css 1.4.0,
DiffPlex 1.9.0, PDFtoImage 5.2.0, PDFium 152.0.7961, and transitive SkiaSharp/
HarfBuzz libraries. PDFtoImage uses the compatible SkiaSharp 3 ABI. DejaVu Serif
is embedded for book text. See [third-party notices](THIRD-PARTY-NOTICES.md).

The local **Sync** menu supports Locked following or Manual **Sync now** for any
two or all three sources. See [synchronization](docs/SYNCHRONIZATION.md) for semantic
book linkage, conservative PDF page anchors and unresolved-position behavior.

[Selected change navigation](docs/CHANGE-NAVIGATION.md) links the queue, Code/Design
ranges, Correction, Inspector and calibrated PDF page while preserving typing focus
and respecting Manual/Locked groups and pending drafts.

[Linked Code/Design selection](docs/LINKED-SELECTION.md) keeps directional ranges
and focus, highlights inline context, and exposes the actual element in Structure
and CSS without applying a draft or changing an original.

[Optional Split scrolling](docs/LINKED-SCROLLING.md) links Code and Design through
semantic anchors or retains independent reading viewports, with separate source
preferences and project persistence.

[Source position status](docs/SOURCE-POSITION.md) distinguishes printed EPUB labels,
physical PDF indices, editor sheets and paragraph context, including independent
Manual positions and unresolved calibration.

External EPUB conformance checking is a separate step: see the
[EPUBCheck workflow](docs/EPUBCHECK.md). BookProof Validation and a successful export
do not imply an EPUBCheck result.

Validation snapshots can be saved through **Review → Report JSON**, including
explicit scope/version, stale state and excluded drafts. See
[validation JSON reports](docs/VALIDATION-REPORT.md).
