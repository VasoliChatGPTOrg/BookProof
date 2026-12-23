# Module boundaries and dependency inventory (MOD-01, #644)

This document is the boundary inventory for the modular architecture epic
[#643](https://github.com/VasoliChatGPTOrg/BookProof/issues/643). It maps the
current projects, functional units, shared state and CI cost, proposes module
owners with their required and optional edges, names the contracts that cross
those boundaries and orders the migration. The last part is the architecture
decision record (ADR) for the boundaries.

It builds on the [#527 audit](ARCHITECTURE-AUDIT-527.md) and on the
technical-debt findings TD-79 to TD-87 (#632–#640) and TD-28 (#581). It does not
repeat their findings; it measures what they mean for module boundaries. It
changes no source code, tests or workflows.

## Proofing settings and source exclusions (#680)

Proofing owns the ten settings editors, their dialog workflows and the
matching rules for dictionary terms, ignored diagnostics and disabled
checks. It merges and splits source exclusions and checks fingerprints
before using them. WorkspaceModel retains the persisted proofing records so an edition
without Proofing can still reopen the project.

The window provides live source snapshots, the cancellable edit queue,
dialog presentation and protected file access through IProofingSettingsHost.
Proofing checks the project again after an editor or file picker returns.
The personal dictionary stays independent of the project dictionary.
Changing the active revision must discard a pending project edit.

ProofingReview runs manual checks, live draft checks and OCR inspection.
It owns the published queue, its filters, next and previous navigation,
and the scope and confirmation of ignore rules. A superseded scan cannot
replace the current results. The host provides the active editor snapshot,
window lifetime, dialog presentation and the final Code or Design selection.
Proofing handles typed boundaries and language fallback. The host supplies
editor access and detects input method composition.

## Full and Reading ownership decisions (#644, #671, #699)

At `76caf97c` the edition selects the dependency set. Both Full hosts import
[StudioModules.targets](../../src/BookProof.App/Startup/StudioModules.targets).
Keep PrintModel there for print setup, preparation and the Print workspace.
The [Reading manifest](../../build/editions/Reading.targets) selects twelve
runtime packages including Ribbon. Its dependency closure excludes PrintModel,
Print, Preparation and PdfEvidence. A platform that builds PdfEvidence need
not install it in Reading. Platform support for a native renderer still
requires a check on that platform.

Keep `PrintRibbonPlacement` and its group layout in PrintModel. Workspaces.Print
adapts the placement to the generic control in Ribbon.Contracts. The Full host
renders it. Adding print types to the shared contract would expose print
semantics to every reader. Keep the renderer migration under #658.
[EditionBoundaryTests](../../tests/BookProof.Build.Tests/EditionBoundaryTests.cs)
checks the reader list and every runtime edge against the registry. Package
omission in published artifacts remains a separate check under #671.

| Concern from the handoff | Owner and integration point |
| --- | --- |
| Language editing | SourceEditing owns its dialogs and SourceContextMenu. Proofing owns its language preferences and publishes through Findings. |
| Book preparation | Preparation owns headless operations. UI consumers supply progress and present the results. |
| Shared typography | DocumentSurfaces owns StylePresentation and FontCatalog. PrintModel owns font handling for printed output. |
| Review search | Review owns CorrectionPanel and ChangeDescriptions. The Full host wires the change label and ReviewAnalysis into DocumentPlaceSearch so Navigation can stay independent of Review. |
| Layout | Each package declares the looks and geometry of its own controls and dialogs in its theme, with their touch and phone values (#649). Shared controls, host dialogs and what several packages use stay in StudioStyles.axaml and StudioLayout.axaml. The host adds StudioStates.axaml last, so a focused, chosen or disabled control looks the same in every package. Saved sizes take precedence over defaults. |

## Stable dependencies and optional behavior (#643, #645–#652)

Core supplies document locations, selections and a small set of shared value
helpers. Its project has no module, package or generator references. The
Core suite checks this boundary and rejects embedded resources. A new
feature puts its messages and policy in its own package.

The original Core document services row spans several technical packages.
The [registry](../../build/modules.json) tracks the direct dependencies and
the functional owner of each package. The following boundaries supersede the
original folder inventory for these responsibilities.

| Package | Responsibility |
| --- | --- |
| PortableStorage | Protected output paths, atomic file writes and JSON collection converters |
| Markup | HTML, EPUB and CSS vocabulary and grammar |
| BookModel | Book resources, EPUB loading and export, document sources and snapshots |
| Projection | Text projections, anchor resolution and page mapping |
| TextComparison | Read-only text alignment, token differences and change fingerprints for navigation and review |
| ReviewEngine | Review decisions, replacement commands and revision matching for editing sessions |
| SourceModel | Source transformations, text offsets, inline formatting and language tags |
| Validation | Inspections, profiles, edit conformance and validation reports |
| WorkspaceModel | Layout state, preferences, annotations and reading positions |
| Projects | Editing sessions, undo, draft transactions and the project envelope |

A feature prepares a change and the session validates and commits it as one
operation. Unknown project data must survive when the feature is absent
(#650, #671). The host registers optional document style policy and review
matching. Composition owns module discovery, session lifetime and command
dispatch. It uses the Generators analyzer and has no Core dependency.

| Requirement | Existing extension point | Owner |
| --- | --- | --- |
| Open and retire session state (#634, #648) | `ISessionParticipant<TSession>` | Feature module, disposed with its session |
| Supply a workspace, menu, panel or ribbon (#411, #429, #647) | `WorkspaceDescriptor`, `MenuPlacement`, `PanelDefinition`, `WorkspaceRibbonFactory` | Installed workspace or feature |
| Route by selection or document (#440, #636, #652) | `IStudioContentCommand`, `DocumentCommand<TContext,TInput>` | Provider for the supported capability |
| Add view actions (#434, #655, #671) | `IPresentationCommands` in DocumentSurfaces | Surface and Reading providers, bound per window |
| Add references, proofing or print settings (#415, #605, #680) | Feature-owned stores, scoped participants and versioned project extensions | Owning feature, with round-trip coverage when omitted |

For example, `ReadingModule` contributes settings and schemes while
`DocumentSurfacesModule` contributes fit width. Each window resolves all
installed providers and supplies current presentation callbacks. A provider
must not capture a window in a singleton. A duplicate handler fails during
registration. Removing Reading leaves the surface action available.
This works in a statically linked, trimmed edition. Loading external desktop
assemblies remains a separate decision under #674.

After the Core extraction the registry contains 61 technical packages.
Removing 17 direct production references, including all 12 workspace
projects, leaves 41 direct Core dependencies in the combined test and
production graph. Publishing still tests with shared document fixtures.
Following reverse dependencies including tests reaches 57 packages from
Core, 35 from Composition, 16 from TextComparison, 7 from StyleEngine and 6 from ReviewEngine,
counting each owner. The review-transactions contract tests revision identity
and undo after EPUB moves, search replacements, style changes, page markers
and review corrections against the combined packages.
Changing review commands invalidates the contract while
leaving the EPUB navigation and style engine builds reusable.
These counts describe the potential impact of a change. Cache hits and
parallel scheduling determine the actual elapsed time.

The document-design contract owns four Design scenarios using shared EPUB
fixtures, draft application, projection and export. Seven document-only cases
run in DocumentModel. Both sets retain Linux and macOS coverage. With a cold
cache DocumentModel can start in wave 5 instead of 7. The longest dependency
chain spans 10 packages instead of 11 (#667).

## Edition and editor dependencies (#651, #654, #656, #671)

The generated Reading composition includes Core, Composition, UI, Preferences,
Shell, DocumentSurfaces, DocumentNavigation, EpubNavigation, Ribbon.Contracts, Ribbon.Session,
Ribbon, Reading and Workspaces.Reading. It also includes PortableStorage,
BookModel, SourceModel, Projects, WorkspaceModel, Markup, Validation,
Projection, TextComparison and DocumentModel. The reader uses
text alignment without ReviewEngine and displays documents without the
StyleEngine editing package. Its contract checks the package list,
output assemblies, profile paths, opening, search and bookmarks. The edition
manifest selects the profile directory. Shell applies that directory to
appearance, language and recent files. Feature packages use IWorkspacePreferences
to locate their own files without depending on the Shell implementation.

DocumentSurfaces supplies book tabs, shared view state and flowing text.
EditorSurfaces adds linked Code and Design panes, the split preview and the
synchronization followers. It owns the AvaloniaEdit dependency for those panes.
Formatting uses that package. Reading omits it and SourceEditing.

In the editing composition, `ActiveDocument` changes the active side, resource
and editor together. `DocumentColumns` determines visible source order and
which dividers separate two books. `ReadingPositions` restores reading anchors
before linked selections. A structural edit captures positions before the
rebuild. A draft edit uses the latest caret already recorded by the editor.

Shell composes navigator and bottom tool tabs by their persisted IDs.
It also manages the reading snapshot during dock moves, ribbon selection
and expansion, and command button lifetimes. Studio supplies the installed
controls, the active session and the native window events. Desktop and
SingleView still compile the Studio adapters separately.

## Host boundary for Full and Reading (#645, #647, #651, #671)

The Full edition manifest generates 17 common module registrations, 12 workspace
layout registrations and three feature registrations. All 32 constructors
belong to packages. Only the host adapters for live tabs, dialogs and credentials
are wired by Studio. Modules contribute menus and tool panels through
Ribbon.Contracts. Shell uses the installed pane IDs to construct toggle aliases
and register docking commands. Ribbon renders standard controls from the
catalog supplied at startup. The Reading contract fixes the allowed panels to
history, bookmarks and annotations and checks the three available tabs.

## Command and session ownership after extraction (#646, #648, #651, #655)

The host binds installed commands to one router. The declaration, validation
and action live with the owning package. App still contributes native window
actions and the remaining literal rows in `StudioCommandCatalog`. Use the
[command matrix](workspaces-v17/command-matrix.md) for the current mapping.
The original counts later in this inventory describe the migration baseline.

Formatting, RichContent, SourceEditing, DocumentSurfaces and Review implement
`IEditorCommandSource`. The host collects the installed providers once and
refreshes their placements when the editor changes. This includes controls
outside the searchable palette. The router separately tracks commands that
follow book, draft and selection changes. The Full GUI suite compares the
editor IDs with the pre-extraction set and rejects duplicate contributions.

| Interaction | Package responsibility | Adapter responsibility |
| --- | --- | --- |
| Open, save, replace or close a project | Shell checks the active session, pending writes and the revision after confirmation | File pickers, storage access and window handover |
| Export a validation report (#681) | Findings rechecks availability after the picker, protects inputs, captures the report and confirms a successful write only for the same session | Supply the native picker, current input paths, shared write gate, storage and status display |
| Navigate a book | Navigation owns contents history and note traversal. Reading follows page markers and clean view | Open the target and report the current reading position |
| Split, float or annotate a pane | DocumentSurfaces owns pane transitions and ink mode. EditorSurfaces supplies linked editor selections | Place native windows and relay the active document |
| Change type or check spelling | Formatting owns font actions. Proofing publishes only current results | Present the selection and refresh command availability on publication |
| Review differences (#656) | Review owns status filter choices and the ordered decision menu. Ribbon renders shared list menus and reads availability on opening | Supply the active changes panel, refusal reason and window lifetime |

The session replacement test follows the original 22 background operations.
Six fields remain in StudioWindow. Seven operations receive explicit reset
calls in their packages. The session scope disposes the Find and draft review
participants. Seven operations belong to longer-lived owners, including
recovery, print output and account access. Completion has its own operation,
independent of the source-changing command slot.

## Optional publishing dashboard (#662, #683)

Full includes the dashboard by default. Setting `BookProofIncludePublishing=false`
excludes both Publishing and Workspaces.Publishing from the two Studio hosts.
The readiness dialog, its command and the contributed panel leave the composition.
An old panel shortcut receives the normal missing-panel reason. EPUB export still
uses the file host. The single-view integration check opens the demo with those
assemblies and the dashboard translations absent. The independent
`BookProofIncludePublishingWorkspace=false` switch removes only the layout.

## Block editing (#678, #650, #667)

`BookProof.BlockEditing` is the headless XHTML engine shared by Design
and the rich content commands. Both a break in an empty nested list item
and the Outdent command use the same list implementation. The block and
list tests run with it. EditorSurfaces keeps the live range controller
and RichContent owns the list command bindings. Neither needs the other
package's user interface.

## Notes and indexes (#678, #650, #667)

Rich content has a headless `BookProof.Notes` package for editing reciprocal
footnotes, endnotes and indexes. It uses Core's revision transactions and
XHTML selection mapping. Print reads the same index targets, dropped locators
and collation without bringing in the RichContent dialogs. The note editor,
removal, numbering, endnote and index suites belong to `BookProof.Notes.Tests`.
Navigation lists notes and broken references from the committed book. It also
owns the resource tree, contents filter, breadcrumbs and history (#581).

## Typography domain (#677, #650, #667)

The Formatting area has a headless package, `BookProof.Typography`, and a
presentation package, `BookProof.Formatting`. The headless package owns
author-character insertion, quote pairing, punctuation, text transformations,
transliteration, OCR diagnostics and their previews. It depends on Core for
text ranges, shared script and language primitives, preferences and change
records. Preparation, Proofing, Automation and Formatting use the same rules.
Document-only tests run in `BookProof.Typography.Tests` without Projects,
Validation or the session fixtures. `BookProof.Formatting.Tests` exercises
draft undo, export and preference persistence with a live session. The workspace layout is optional.

## Reviewed state

| Item | Value |
| --- | --- |
| Reviewed SHA | `3022b5cc` (main, 9 December 2026). The measurements started at `29c11849` and were repeated after rebasing onto `3022b5cc`, which adds TD-79/TD-84 (`ba74504d`), the TD-75 analyzer change (`de587c3b`) and touch layout (#573). |
| CI at the reviewed SHA | Not run when measured. Build 868 for `29c11849` (the first run with GUI shards, #676) was still pending behind build 858. The CI baseline below uses builds 855, 856, 858 and 776 and mobile runs 92 and 104. |
| Technical-debt status on main | TD-80 (#633) at `b0ff9ccf`; TD-79 (#632) and TD-84 (#637) at `ba74504d`. All three issues were still open, waiting for CI evidence. TD-81, TD-82, TD-83, TD-85, TD-86 and TD-87 are not implemented. |
| Scope | `src/*` (all eight projects), `tests/BookProof.App.Tests`, `tests/BookProof.Tests`, `tests/ci`, `.github/workflows/build.yml` and `mobile.yml`, and GitHub Actions run and job data |
| Not built or run | No application build and no test suite was run for the inventory. Only `scripts/format_code.py` and `python3 -m unittest discover -s tests/ci` were run, as required for a documentation change. The source numbers come from scripts over the source text at `3022b5cc`. The CI numbers come from the GitHub API. |
| Not consulted | The FR17-TEST proof of concept that #643 mentions. This session had no read access to that repository. |

### Method

1. **Projects and packages.** Every `ProjectReference` and `PackageReference`
   in `src/*/*.csproj`, `tests/*/*.csproj` and `tools/*/*.csproj`, plus the
   conditional `Compile Remove` items of `BookProof.SingleView`, and the two
   PeachPDF projects that `BookProof.Print` references.
2. **Functional units.** Each of the 479 C# files in `src/BookProof.App` is
   assigned to one of 17 inventory units by an ordered list of path rules (the
   appendix lists them). The rules follow the `Studio/` folder structure and the
   slices of #643. Where a folder mixes families, a file-name rule wins. For
   example, `Studio/Editing/Typography/StudioWindow.Proofing*.cs` is assigned to
   proofing, and `StudioWindow.Typography.cs` to formatting.
3. **Commands.** `scripts/command_matrix.py` (#471) supplies the 352 literal
   catalog IDs. A command belongs to the unit of the partial that declares its
   handler method, as named in the `Register( id, handler, … )` statement.
   Without such a statement, it belongs to the unit of the file that registers
   it. With this rule, the References block registered inline in
   `Shell/Commands/StudioWindow.Actions.cs` counts as references, not shell.
4. **Coupling.** This step uses the #527 cross-partial heuristic over the 174
   `partial class StudioWindow` files. A member declared in exactly one partial
   gets an edge from each other partial that references it unqualified. File
   edges are aggregated to unit edges, and Tarjan's algorithm finds the
   strongly connected components. A mutable member is a non-readonly,
   non-static, non-const field or an auto-property with a setter.
5. **Change context.** Representative handler closures (depths 1–3) are
   computed as in #527. Commit spread uses `git log --no-merges --name-only`
   over files that exist at the reviewed SHA.
6. **Tokens.** The token counts use a regular-expression lexer over C#, with
   comments removed. Over all of `src/` it counts 851,496 tokens, while the
   repository's Roslyn tool (`tools/BookProof.CodeMetrics`) counts 853,913
   C# syntax tokens: within 0.3%. The per-unit token numbers are that
   approximation.
7. **CI.** The run data comes from
   `gh api repos/VasoliChatGPTOrg/BookProof/actions/runs?branch=main` and each
   run's `jobs` endpoint. Job time is `completed_at − started_at` and
   step time is computed the same way. Runner minutes are unweighted wall-clock
   job minutes. The repository is public, so GitHub-hosted minutes are not
   billed, and no macOS multiplier is applied.

The scripts were throwaway measurement scripts and are not committed: a
committed, tested inventory tool belongs to MOD-31 (#675) once the module
manifests of MOD-02 exist. The appendix gives enough to reproduce every number.
Like the #527 numbers, these are heuristics. They show where coupling is, not
exact member counts, and are context rather than targets.

## 1. Current projects and dependency graph

### Projects

| Project | Target | Kind | Project references | Notable packages | Nonblank lines / tokens ≈ |
| --- | --- | --- | --- | --- | ---: |
| `BookProof.Generators` | netstandard2.0 | Roslyn source generators (localization accessors, styled properties) | none | Microsoft.CodeAnalysis.CSharp 5.12 (private) | 156 / 1.6k |
| `BookProof.Core` | net11.0 | Domain: books, markup, source, editing session, review, references, print model, preparation, workspace state | Generators (analyzer only) | AngleSharp, AngleSharp.Css, DiffPlex | 53,627 / 428.6k |
| `BookProof.Print` | net11.0 | Print engine (layout, PDF writing) | Core; `external/PeachPDF` PeachBrackets and PeachDrawing.PDF (which pull in PeachDrawing, .Core, .Text and PeachPDF.SourceGenerators) | via PeachPDF: MimeKit.Core, PeachImage, System.Security.Cryptography.Pkcs | 2,675 / 19.1k |
| `BookProof.App` | net11.0 WinExe | Desktop head **and** the whole Studio UI (shell and every feature) | Core, Print, Generators (analyzer) | Avalonia.Desktop, Themes.Fluent, Fonts.Inter, AvaloniaEdit, PDFtoImage, Svg.Skia, SkiaSharp, HarfBuzzSharp, Microsoft.Extensions.* | 53,060 / 399.5k |
| `BookProof.SingleView` | net11.0; net11.0-browser | Recompiles all `BookProof.App` sources as linked items, minus `Program.cs`, `App.Desktop.cs`, `Startup/DistributionVerification.cs`, `Startup/Credentials/**` and `Print/PrintEngine.cs`, and adds single-view replacements | Core, Generators (analyzer); **not** Print | Same UI packages as App; PDFium per target | 385 / 2.3k |
| `BookProof.Browser` | net11.0-browser | Browser head, `TrimMode=full` | SingleView | Avalonia.Browser | 18 |
| `BookProof.Android` | net11.0-android | Android head (arm64, x64), `TrimMode=partial` | SingleView | Avalonia.Android | 25 |
| `BookProof.iOS` | net11.0-ios | iOS head (simulator only) | SingleView | Avalonia.iOS | 20 |
| `tests/BookProof.Tests` | net11.0 | Core and Print suite (144 files, 27.7k lines) | Core, Print, Generators | Microsoft.CodeAnalysis.CSharp | — |
| `tests/BookProof.App.Tests` | net11.0 | Headless GUI suite (209 files, 34.9k lines) | App | Avalonia.Headless | — |
| `tests/BookProof.SingleView.Tests` | net11.0 | Single-view checks | SingleView (and two linked App test files) | Avalonia.Headless, Avalonia.Skia | — |
| `tools/BookProof.Catalogs`, `tools/BookProof.CodeMetrics`, `tools/BookProof.CodeStyle` | net11.0 | Localization catalogs, metrics and formatting | Core / none / none | — | — |

`BookProof.slnx` contains Core, App, Generators, Print and the two main test
projects. The single-view projects are built by path (TD-45).
`ProjectPolicyTests` enforces the following rules. Core references
no UI or native rendering package, every generator edge is analyzer-only, and
no source folder has more than 12 files.

```mermaid
graph LR
  Gen[Generators<br/>analyzer] -.-> Core
  Gen -.-> App
  Gen -.-> SV[SingleView]
  Core --> Print
  Peach[external/PeachPDF] --> Print
  Core --> App
  Print --> App
  Core --> SV
  AppSrc[App sources<br/>linked items] -.-> SV
  SV --> Browser
  SV --> Android
  SV --> iOS
```

### Native assets per platform head

| Head | Skia / HarfBuzz | PDFium | Print engine | OS credential store | Notes |
| --- | --- | --- | --- | --- | --- |
| Desktop (`BookProof.App`, 7 RIDs) | NativeAssets Linux (+ NoDependencies), Win32, macOS and WebAssembly (listed for Avalonia.Skia) | bblanchon.PDFium Linux, Win32, macOS 160.0.8193 | BookProof.Print + PeachPDF | Windows advapi32 and macOS Security via P/Invoke; Linux `secret-tool` | Windows is a compressed single file. win-x86 pins SkiaSharp 4.151.1 (build 764). |
| Browser | WebAssembly assets | Sungaila.PDFium.BlazorWebAssembly, relinked into `dotnet.native.wasm` | none (`PrintEngine.SingleView.cs` stub) | none (`UnavailableCredentialStore`) | Fully trimmed, 41.1 MB site (#576). Scans are limited to 256 MiB (#572). |
| Android | SkiaSharp and HarfBuzz Android | bblanchon.PDFium.Android | none (stub) | none | Partial trimming, ReadyToRun |
| iOS | SkiaSharp and HarfBuzz iOS | bblanchon.PDFium.iOS (needs iOS 17) | none (stub) | none | Simulator build only |

**Observation.** Today a platform loses a capability in two ways. Either the
file is substituted at compile time, as for the print engine and the
credential stores, or 13 `OperatingSystem.IsBrowser()` checks in 8 files decide
at run time (Zotero, reference import, PDF open, input limits). The UI of a
missing capability is still compiled in. For example, the Print workspace,
its ribbons and its 103 commands ship on every single-view head, and the
preview explains that it needs the desktop. #643 asks the opposite: "omit
unneeded implementations and native assets rather than hide buttons".

## 2. Current Full behavior

| Surface | Count | Source |
| --- | ---: | --- |
| Built-in workspaces | 12 (Edit, Compare, Reading, Print, Structure, Review, Publishing, Styles, References, Accessibility, Automation, Designer), plus user-defined custom workspaces | `BookProof.Workspaces.*` and `Core/Workspace/Surfaces/WorkspaceCatalog.cs` |
| Ribbon tabs | 26 (`StudioRibbonTab`) | `Core/Workspace/WorkspaceTabs.cs` |
| Catalog commands, literal | 352 IDs. 83 have no placement, 6 are composed at run time from a prefix, and every one is named by a test | `scripts/command_matrix.py` |
| Catalog commands from tables | 12 table-editing and 8 validation-category definitions, including the reset command (`TableCommands.Actions`, `ValidationCategoryCommands`) | included in the 372 IDs in the command matrix (#646) |
| Print ribbon commands | 103 IDs registered from Core `PrintRibbons.Commands`, outside the catalog | `Core/Print/PrintRibbons.cs`, `Studio/Print/StudioWindow.PrintSettings.cs` |
| Command prefixes | 21 `RegisterPrefix` families (fonts, styles, colors, layouts, recent files and others) | `rg RegisterPrefix` |
| Router IDs in total | about 475 (352 + 20 + 103), plus prefix families | derived; **unverified at run time** |
| GUI checks | 773 top-level checks, partitioned across shards | #676, local shard run |
| Persisted project parts | `project.json` (manifest 2), books, `source.pdf`, `references.json` (format 2), retained unknown settings and entries, recovery `drafts.json` and `version.json` | `docs/PROJECT-FORMAT.md`, `Core/Review/Persistence` |

A feature's ribbon tab appears in several workspaces:

| Tab | Workspaces that offer it (`*` = optional) |
| --- | --- |
| View | all 12 |
| Epub | Edit, Structure, Publishing, Accessibility, Compare\*, Review\*, Automation\* |
| Validation | Structure, Review, Publishing, Accessibility, Automation, Compare\*, Print\* |
| Home | Edit, Compare, Structure\*, Review\*, Styles\*, References\* |
| Proofing | Edit, Compare, Review, Accessibility, Structure\*, Publishing\* |
| References | Edit, References, Compare\*, Structure\*, Review\* |
| Styles / Insert / Design | 4 / 4 / 3 workspaces |
| Compare, Reading, Annotations, the five print tabs, Publishing, Automation | 1 each |

A workspace is therefore a composition of feature contributions, not an owner
of features. This is the evidence for the MOD-04 (#647) contribution model and
against packaging by workspace.

## 3. Inventory of functional units

Each unit is a candidate owner and an inventory bucket. Section 4 groups the
units into modules and packages. The App columns count only
`src/BookProof.App`. Core domain code is listed separately, because Core
stays a vertical contract.

### Size, commands, resources and tests

| Unit | Partials (nonblank lines) | Other App files (lines) | App tokens ≈ | Dialogs / panels | Catalog commands | UiText keys used only here | GUI suites (lines) | Core suites (lines) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `shell` | 30 (5,328) | 72 (6,675) | 89,554 | 6 / 4 | 67 | 654 | 21 (4,632) | 6 (733) |
| `session` | 9 (2,060) | 11 (517) | 18,886 | 2 / 0 | 14 | 149 | 7 (1,184) | 6 (1,227) |
| `surfaces` | 19 (3,611) | 44 (4,623) | 62,751 | 11 / 1 | 42 | 269 | 18 (3,634) | 9 (2,713) |
| `reading` | 6 (1,362) | 6 (435) | 13,677 | 3 / 1 | 27 | 69 | 7 (685) | 3 (280) |
| `compare` | 16 (2,311) | 14 (1,320) | 27,428 | 3 / 3 | 36 | 268 | 21 (3,366) | 9 (991) |
| `pdf` | 5 (1,149) | 11 (930) | 13,745 | 1 / 2 | 17 | 100 | 4 (1,381) | 1 (243) |
| `print` | 5 (916) | 14 (2,190) | 22,045 | 1 / 2 | 0 + 103 print ribbon | 244 | 13 (2,012) | 26 (5,195) |
| `references` | 13 (990) | 30 (2,994) | 30,764 | 18 / 0 | 18 | 385 | 18 (3,184) | 20 (5,610) |
| `lexicon` | 1 (60) | 2 (194) | 2,118 | 0 / 0 | 1 | 28 | 1 (164) | 1 (235) |
| `formatting` | 17 (1,958) | 26 (2,187) | 34,439 | 22 / 0 | 40 | 314 | 16 (2,611) | 15 (2,220) |
| `richcontent` | 8 (848) | 13 (570) | 11,511 | 12 / 0 | 23 | 121 | 13 (1,661) | 14 (1,376) |
| `structure` | 9 (1,269) | 8 (616) | 12,920 | 8 / 0 | 18 | 141 | 10 (1,338) | 8 (1,065) |
| `proofing` | 18 (1,316) | 25 (1,209) | 20,820 | 21 / 2 | 26 | 135 | 11 (1,734) | 1 (84) |
| `findings` | 6 (384) | 8 (852) | 8,188 | 2 / 2 | 8 | 93 | 6 (1,370) | 5 (1,284) |
| `automation` | 4 (801) | 13 (1,804) | 18,484 | 11 / 0 | 4 | 238 | 11 (1,753) | 12 (3,443) |
| `publishing` | 3 (177) | 2 (135) | 2,332 | 2 / 0 | 2 | 41 | 2 (222) | 1 (92) |
| `navigation` | 5 (818) | 6 (451) | 9,843 | 0 / 2 | 3 | 113 | 4 (1,006) | 1 (541) |
| **Total** | 174 (25,358) | 305 (27,702) | 399,505 | 123 / 19 | 346 + 6 prefix | 3,362 of 4,038 | 183 (31,937) | 138 (27,332) |

How to read the table:

- **Command counts follow the declaring partial.** They therefore show where
  handlers live today, not where they belong. Examples:
  - `validation` is declared with the file and session commands, and
    `validation-profile` in `Review/StudioWindow.Review.cs`.
  - `current-html`, `entire-epub` and `focus-find` are handled in the Reading
    partials.
  - The file and project commands (`save`, `new-project`, `export`) are in the
    shell's application-menu partials.
  - The proofing commands are registered from
    `Editing/Typography/StudioWindow.Typography.cs` (`RegisterTypographyCommands`).

  This is the largest horizontal edge below (formatting → proofing, 34
  members). MOD-03 (#646) moves each registration to the family that owns the
  handler.
- **UiText keys.** The `UiText` catalog has 4,038 keys. Of these, 3,362 are
  referenced by exactly one unit, 397 by several, and 279 are not referenced as
  `UiText.Key` (format templates and generated names). Most text can therefore
  move with its module (MOD-06, #649). The shared 397 form the contract
  vocabulary of the shell and the UI.
- **Test suites are assigned by suite name.** The rules are in the appendix.
  Six suites are cross-cutting corpora: `BookFixtures`, `KantCorpus`,
  `KantWorkflows`, `PinnedTabAcceptance`, `LargeBooks` and `LargeWork`. They
  belong to integration, not to a module.

### Composition of each unit

| Unit | App sources (main folders) | Command families (catalog categories) | Workspaces and tabs | Services and persistence | Core domain it uses (top folders) | Native and platform |
| --- | --- | --- | --- | --- | --- | --- |
| `shell` | `Studio/Shell/**`, generic `Studio/Ribbon/*`, `Commands/*`, `Shell/*` (panels host, ribbon strip, themes), `Workspace/DockWorkspace*`, `Startup`, `Status`, `Diagnostics`, `Infrastructure`, `Themes`, `Localization`, dialog seam `Dialogs/Services`, layout dialogs | Workspace (24), Panels (11, including the explicit `focus-*` commands of TD-79), File (8), View, Appearance, interface language, licenses, command search | Hosts all 12 workspaces, the Designer and custom workspaces, the ribbon header, docking and named layouts | `StudioRuntime` composition root, `CommandRouter`, `IStudioDialogs` (82 members), `PreferenceStore`, `NamedLayoutStore`, `CustomWorkspaceStore`, crash reporting; persists layout, docking, ribbon and workspace surfaces in `WorkspaceState` | Workspace, Editing, Source | Windowing (desktop multi-window or single view), clipboard, preference storage, touch and form factor (#573) |
| `session` | `Studio/Files/*` (except publication), `Documents/StudioWindow.Live.cs`, `DocumentIdentity`, Drafts, History, `SourceSnapshots`, `Files/*` storage | Open, save, close, undo, redo, drafts, history, recovery, report | All | `EditingSession` host, `WorkspaceFiles`, `WorkspaceStorage`, `RecoveryLocation`, file-write lock; `project.json`, recovery files | Editing (transactions), Review/Persistence, Books | Storage pickers, recovery directory; browser input-size limit |
| `surfaces` | `Studio/Documents/*` (views, tabs, split, floating, guides), `Studio/Editing/*` (source editor, content editing, clipboard, design range and keys), `Documents/*`, `Editing/*` | Source (11), View (11), document tabs and split, paste, language, view preferences | Edit; the document area of every workspace | `DocumentViews` registry, `WorkspaceClipboard`, source editor features; per-document view state | Workspace, Source, Editing, Markup, Rendering | AvaloniaEdit (17 files, including the `DocumentViews` registry), Svg.Skia, SkiaSharp |
| `reading` | `Documents/StudioWindow.Reading.cs`, `Ribbon/Reading/*`, `Ink`, `Review/Annotations`, `Navigation/Bookmarks`, `Documents/Flow`, `Shell/ReadingPreferences` | RibbonAnnotations (13), RibbonReading (7), ink, bookmarks | Reading (Reading and Annotations tabs) | Persists `Bookmarks`, `Annotations`, `Ink`, `AnnotationDisplay` and the reading positions in `WorkspaceState`; annotation and ink edits go through `EditingSession` for Undo | Workspace (ReadingAnnotations, ReadingInk, BookBookmarks) | `StudioWindow.Reading.cs` references the AvaloniaEdit `TextEditor` |
| `compare` | `Studio/Review/*` (comparison, decisions, classification, report, uniform comparison), `Navigation/` Sync, Split, linked scrolling and selection, change navigation, `Review/*` panels, `Workspace/Sync*` | Compare (26), Synchronization (8) | Compare (two- and three-way) | `ReviewAnalysis`; persists `CompareOptions`, reviewed fingerprints, sync settings, skipped and restored changes | Review (Comparison, Classification), Navigation, Rendering | none beyond Avalonia |
| `pdf` | `Studio/Pdf/*`, `Pdf/*` (rasterizer, page cache, text reader), PDF panels | PDF (14), anchors, verification | Compare (three-way); PDF pane in Print and References tools | `PdfRasterizer`, `PdfPageCache`, `LivePdfScan`; persists scan bytes, page mapping, regions, verifications and the PDF viewport | Review (PdfVerification), Navigation (PdfTextAlignment) | PDFium and PDFtoImage (desktop, browser, Android and iOS packages), SkiaSharp |
| `print` | `Studio/Print/*` (output, preview, settings), `Ribbon/Print/*`, `Print/*`, `Commands/Print`, print panels, `PrintProfileStore` | 103 print ribbon commands (profile, paper, fonts, flow, matter, output) | Print (PageLayout, Typesetting, BookMatter, PrintOutput) | `PrintEngine` (desktop) or stub (single view); persists `PrintProfile` and preview weights; user presets | Print (55 files, 62.5k tokens) | BookProof.Print + PeachPDF, installed fonts; desktop only |
| `references` | `Studio/References/*`, citation, reference-import and Zotero partials in `Studio/Structure`, `References/*`, `Dialogs/References`, `Dialogs/Coordinates`, `Startup/Credentials` | RibbonReferences (18): citations, bibliography, Zotero, coordinates, locators, edition comparison | References; References tab in 5 workspaces | `ReferenceProviders`, Zotero local and web connections, credential stores; persists `Citations` and the `references.json` entry | References (62 files, 74.7k tokens: CSL, import, providers, coordinates) | HTTP to local and web Zotero, OS credential stores; desktop-only commands |
| `lexicon` | `BookProof.Lexicon/*` | `dictionary-lookup`, `dictionary-popup`, `dictionary-on-click`, `dictionary-language:<language>` | Edit and Reading (context command), the Dictionary group of the Reading page | `LexicalDictionaryLibrary` (StarDict), `DictionaryReading` (language and click choice) | Lexicon | StarDict file import; opens an online look-up address when the reader asks |
| `formatting` | `Documents/Formatting/*`, styles, fonts, paragraph commands, `Editing/Formatting/*`, inline formatting, typography, design gallery, book colors, style and typography dialogs | Font (9), Styles (7), Design (6), Edit (6), Typography (5) | Edit, Styles (Home, Styles and Design tabs) | `DraftStyleOptimizer`, style optimization (background), style galleries; persists `TypographyCorrections` | Editing (Styles, Optimization, DirectFormatting), Source/Typography | none |
| `richcontent` | Table, image, link, list and footnote editing, page markers, notes panel and navigation; anchor, note, table, image and page dialogs | Insert (8), Paragraph (4), Edit (4), Footnote, Image, Table (12 from a table) | Edit (Insert, Table, Image, Footnote and Link tabs) | — | Source/Structure (tables, notes, pages), Markup | Clipboard tables |
| `structure` | `Studio/Structure/*` (attributes, contents, CSS cascade, DOM, files, metadata, resources), book contents, explorer, publication-structure dialogs | EPUB (14) | Structure (Epub tab, offered in 7 workspaces) | — | Editing (Contents, Metadata, Files, Resources, Attributes) | none |
| `proofing` | `Editing/Proofing/*`, `Editing/Typography/Proofing*` and language partials, proofing and language dialogs, installed and personal dictionaries | Review (24): spelling, grammar, OCR, typography checks, live proofing, dictionaries | Review (Proofing tab, offered in 6 workspaces) | Live proofing (background), dictionary files; persists `Proofing`, ignore rules, exclusions, disabled rules and languages, `ProjectDictionary`, autocorrect | Review/Proofing, Source/Typography/Review | Installed spelling dictionaries |
| `findings` | Validation, problems, findings, accessibility audit, draft review, validation ribbon, findings table | Validation (6), problem navigation and filters | Accessibility, Review (Validation tab, offered in 7 workspaces) | `FindingsRegistry` UI; persists `ValidationProfile`. Export gating calls validation, which stays mandatory in Core | Review (Inspection, Findings, Accessibility) | none (EPUBCheck is external, `docs/EPUBCHECK.md`) |
| `automation` | Automation panel and ribbon, transform rules, preparation reviews, transform and preparation dialogs | Automation (4: apply, dry run, import, export) and transform-rule actions; the Preparation tab sits in the Print workspace | Automation; Print (Preparation tab) | Rule files; persists `TextTransformRules`, `CssTransformRules`, `HtmlTransformRules`, `AutomationPlan` | Preparation (52 files, 46.8k tokens) | Rule-file storage |
| `publishing` | Publication and publication panel, publishing ribbon, readiness dialog | `publication-readiness`; `workspace-print` is also registered from the publishing ribbon partial | Publishing | Readiness dashboard | Publishing (`PublicationReadiness`) | none |
| `navigation` | Find, navigation, locations, position status, source pages, `Search/*` | View (3) plus find and search, owned by shell and surfaces | All | `DocumentSearch`, `SearchEverywhere` | Source/Search, Navigation | none |

### Core domain inventory

`BookProof.Core` uses one namespace, `Vipl.BookProof.Core`, in 459 of its 475 files,
on purpose (`docs/ARCHITECTURE-REVIEW.md`). Its folders already follow the
units above. Feature-specific domain code, in tokens:

- References: 74.7k
- Print: 62.5k
- Preparation (automation): 46.8k
- Review/Proofing: 7.8k
- Lexicon: 3.4k
- Publishing: 0.8k

The shared document core is Books, Markup, Source, Editing, Rendering,
Navigation and Workspace.

The transaction owner is one class, `EditingSession`, spread over **43
partials**. Feature-specific partials sit in Preparation (Automation,
HtmlMoves, HtmlTransforms, CssTransforms, TextTransforms, PreparationReview),
References (Citations, References), Workspace (Annotations, Ink) and
Editing/Review (Review decisions and batches). The session raises one untyped
`Changed` event (`Editing/EditingSession.cs:17`).

`WorkspaceState` has 89 public settable properties. Besides view state, it
holds the persisted data of proofing, print, automation and reading. That data
is the concrete set of extension sections that MOD-07 (#650) must keep
round-trippable when a module is absent. `ReviewProject` already keeps unknown
top-level settings and archive entries (`_additionalSettings`,
`_additionalEntries`) and writes them back unchanged. That is the existing
mechanism for preserving extension data.

## 4. Coupling measured against the proposed boundaries

### Unit-level graph

The 1,639 file-to-file edges among the 174 partials collapse to 1,266
cross-unit file edges in 140 directed unit pairs (unit pairs out of 272
possible).

| Edge class | File edges | Distinct members | Meaning |
| --- | ---: | ---: | --- |
| Feature → base (`shell`, `session`, `surfaces`) | 580 | 492 | Vertical: wanted, but today through private members instead of contracts |
| Base → feature (upward) | 294 | 382 | Accidental hubs. The shell names 229 feature members (registration calls, availability lists, ribbon fields), and the session names 76 (reset and refresh fan-out). |
| Base ↔ base | 216 | 237 | Shell, session and surfaces are interwoven |
| Feature → feature (horizontal) | 176 | 207 | Mostly real capability dependencies, plus misplaced registrations |

- **Strongly connected components.**
  - All 17 units form a single component, the module-level form of the #527
    finding that 170 of 171 partials form one component.
  - Without the three base units, the 14 feature units still form one
    component.
  - Counting only horizontal edges that name at least 3 members, a component
    of six remains: compare, formatting, navigation, pdf, reading and
    structure. The other eight feature units are acyclic at that threshold:
    automation, findings, lexicon, print, proofing, publishing, references and
    richcontent.
- **The largest horizontal edges** carry real or accidental dependencies:

| Edge | File edges | Members | Members named | Classification |
| --- | ---: | ---: | --- | --- |
| formatting → proofing | 17 | 34 | The proofing command handlers and availability predicates (`RunProofingAsync`, `ProofingOptionsUnavailable` and others) | Accidental: `RegisterTypographyCommands` registers the proofing family (MOD-03) |
| compare → pdf | 8 | 12 | `_scan`, `_pdfText`, `PdfFocused`, `ActivateBookSource`, `RenderLivePdfAsync` | Real optional capability (three-way evidence). It needs a PDF document contract (MOD-09, MOD-14). `ActivateBookSource` is the general active-document owner placed in the PDF partial (TD-83). |
| pdf → compare | 6 | 10 | `CancelSynchronization`, `_syncScroll`, `SetWorkMode`, `UpdateSelectedChangeDetails` | Accidental cycle. Synchronization must become a notification or capability that PDF does not know about. |
| navigation → compare | 10 | 10 | `GetNavigationMapAsync`, `LinkDesignSelection`, `_syncReading` | Real: the navigation map and linked selection are document services that today live in compare |
| compare → findings | 7 | 6 | `_analysis`, `_problems`, `CurrentDraftReview` | Shared analysis owner. #681 keeps comparison decisions apart from generic findings. |

- **Shared mutable members.** 43 of 214 mutable members are referenced from
  another unit, and 18 of them from two or more. The widest are
  `Session` (15 other units), `State` (`WorkspaceState`, 14),
  `StyleSelection` (5), `_liveChange`, `_activeText`, `_livePdfContinuous`,
  `_focusRestoredDocument` and `_actionsAttached` (3 each), and
  `_livePdfImage`, `_livePdfViewport`, `_pdfText`, `_sourceScope`,
  `BackgroundStyleTask`, `FindTask`, `ProblemNavigationTask`,
  `ActiveSourceCompletion`, `ToolDock` and `_liveBaselinePages` (2 each).
  `Session` and `State` are the intended vertical contracts (#527). The others
  are what a module boundary must replace with a narrow contract or a
  notification.

### Representative change context

The member closure of a handler and its availability predicate is measured as
members / files / units / nonblank lines / tokens ≈. The method is #527's, but
the extraction differs, so the numbers are not comparable with #527 row by row.

| Change (sample) | Depth 1 | Depth 2 | Depth 3 | Units at depth 2 |
| --- | --- | --- | --- | --- |
| `dictionary-lookup` (MOD-10 pilot) | 2/2/2/33/308 | 16/7/5/81/741 | 27/8/5/93/851 | lexicon, pdf, session, shell, surfaces |
| `insert-thematic-break` (rich content) | 2/2/2/13/64 | 9/5/4/62/474 | 24/10/5/155/1,260 | pdf, richcontent, shell, surfaces |
| `print-font-grow` (print setting) | 2/2/2/7/88 | 5/3/3/24/212 | 8/4/3/40/306 | print, session, shell |
| `bookmark-add` (reading) | 2/1/1/15/167 | 9/5/4/30/292 | 15/6/4/161/848 | reading, session, shell, surfaces |
| `metadata` (EPUB structure) | 2/1/1/49/250 | 7/4/3/65/367 | 13/5/3/98/569 | session, shell, structure |
| `set-anchor` (PDF evidence) | 2/2/1/44/240 | 9/6/4/89/607 | 22/8/5/148/1,067 | compare, pdf, session, shell |
| `refresh-citations` (references) | 2/1/1/33/247 | 12/8/5/157/701 | 42/23/13/389/2,546 | pdf, references, session, shell, surfaces |

The dictionary look-up and thematic-break samples reach `pdf` at depth 2. The
reason is that their availability predicates (`ContentSelectionUnavailable`,
`ContentEditingUnavailable`) test `PdfFocused`. A text command therefore
depends on the PDF unit to decide that it does not apply. That is the
document-capability problem MOD-09 (#652) solves. At depth 3, citation refresh
reaches 13 of 17 units. Print settings stay within three units: the domain is
in Core, and the UI binds through a table (`PrintRibbons.Commands`).

### Commit spread and recent feature changes

Commits from 4 December 2026 (after the `Studio/` folder moves) to the
reviewed SHA, counting only files that exist at the reviewed SHA:

- **Spread.** 132 commits changed App C# files. 63 (48%) stayed within one
  unit, 26 touched two, 22 three, 7 four and 14 five or more.
- **Hub files.** 46 (35%) touched a hub file:
  - `StudioDialogs.cs` 20
  - `Actions.cs` 18
  - `IStudioDialogs.cs` 17
  - `StudioCommandCatalog.cs` 15
  - `Live.cs` 10
  - `StudioWindow.cs` 9
  - `FileOperations.cs` 8
  - `ContentEditing.cs` 7
- **Features.** 104 commits touched a feature unit, and 59 (57%) of them also
  touched `shell`, `session` or `surfaces`.

Seven recent feature commits:

| Commit | Home unit | Files | In home | Other App units | RESX | Core | Tests | Docs |
| --- | --- | ---: | ---: | --- | ---: | ---: | ---: | ---: |
| `cc615f44` edition comparison (#609) | references | 35 | 5 | shell 4 | 2 | 11 | 8 | 3 |
| `9db97e3e` canonical locators (#608) | references | 35 | 3 | shell 4, surfaces 2, navigation 1 | 2 | 10 | 8 | 3 |
| `5d2cdbfe` source coordinates (#607) | references | 31 | 3 | shell 4 | 2 | 9 | 7 | 4 |
| `c94a2e70` bibliography settings (#392) | references | 30 | 5 | shell 3 | 2 | 10 | 7 | 3 |
| `3a186129` Automation workspace (#598) | automation | 36 | 7 | shell 6, session 3, surfaces, publishing, print | 2 | 7 | 5 | 2 |
| `ed84f40d` floating document (#579) | surfaces | 18 | 2 | shell 6, session 1 | 2 | 3 | 2 | 2 |
| `8d1a2cc7` document split (#578) | surfaces | 14 | 1 | shell 3, session 1 | 2 | 3 | 2 | 2 |

The shell files these commits touch are the same hubs every time: the catalog,
`Actions.cs` registration, the `IStudioDialogs`/`StudioDialogs` seam,
`RibbonGaps.cs` and `StudioClasses.cs`. A references feature needs no shell
behavior; it edits the shell only to register. Feature-owned commands, dialogs
and resources (MOD-03, MOD-06) turn these into edits inside the module.

## 5. Proposed module owners

### Module versus package

A **module** is the ownership and registration boundary: one cohesive feature
family or workspace, as #643 decides. A **package** is the delivery unit (one
project and one NuGet package). The two map one to one by default. A module
shares a package with another only when both have the same edition and
platform closure and the same release cadence, and splitting them would buy
no build or test isolation. This keeps the "no package merely to split files"
rule enforceable. The table proposes 6 infrastructure modules, 15 feature
modules and 4 heads. That replaces today's 8 `src` projects, against about
475 commands, so the result is far from a package per command.

### Workspace modules (#647)

The owner requested a separate module for every built-in workspace.
Track the 12 workspace layouts and the 21 functional owners independently.
For example, Review and Accessibility each compose the Validation tab.
Findings can serve both and several other workspaces. Shared command IDs
remain stable in the command catalog. The command router selects the
handler and checks availability against the active context.

| Workspace | Primary contributions used by the layout |
| --- | --- |
| Edit | Document surfaces, editing, formatting and rich content |
| Compare | Comparison, proofing, synchronization and optional PDF |
| Reading | Reading, annotations, navigation and optional Lexicon |
| Print | Print layout, book matter, preparation and output |
| Structure | EPUB structure, validation and the source editor |
| Review | Proofing and shared findings |
| Publishing | Readiness, EPUB structure and validation |
| Styles | Formatting and design |
| References | Citations, bibliography and optional Zotero |
| Accessibility | Validation, proofing, EPUB and view controls |
| Automation | Preparation, transforms and validation |
| Designer | Layout design and view controls |

`build/modules.json` maps each of the twelve built-in workspaces to a
dedicated package. Each package supplies its default tabs, optional
tabs, opening tab and arrangement through a `WorkspaceDescriptor`.
A descriptor can also name the panels its workspace opens with (#467). They
are IDs, because a layout package knows no feature package. Shell shows the
installed ones on the first visit and after a reset.
Desktop and SingleView use the same manifest. The host orders the
picker, validates registrations and restores tabs against the active
descriptor. Core keeps persisted identities, compatibility rules and
the two historical defaults used by layout files that only store a mode.

Edit and Compare supply the two required mode defaults. The other ten
layouts are optional through `BookProofInclude<Name>Workspace=false`.
The shared command router and registry serve every layout. Omitting
a layout leaves its feature providers available to other workspaces.
For example, set `BookProofIncludeAccessibilityWorkspace=false`.
Its picker entry disappears, its stable command
explains the omission and a saved selection falls back to the current
mode's default without deleting the saved value. The shared audit
command remains available in Review. Custom workspaces are user data
based on these layouts and keep their own tabs and filters.

The Ribbon.Session package owns the live panel bindings and search providers
that need an editing session (#643, #647). The portable layout contracts have
no Projects dependency. Session edits now reach 33 packages instead of 40.
The Print workspace uses only portable PrintModel fixtures. Projects owns
the three snapshot and pane persistence cases (#667). Changes to a session
leave all 12 workspace layout packages reusable.

The shared UI package `BookProof.Module.Ribbon.Contracts` supplies
portable page, section and item descriptions. The renderer and workspaces
that contribute pages depend on these contracts. The original Ribbon
assembly forwards its eight public description types for existing consumers.

`BookProof.Module.Ribbon` validates registrations and owns order, sizing,
overflow priority and selection-based contextual tabs. Both Studio hosts
pass the current selection and actual measured widths. Changes to fitting
or context detection rebuild only the renderer. Changes to the portable
types also rebuild the workspaces that use them. Changes to one workspace page
rebuild only its package, such as `BookProof.Module.Workspaces.Publishing`
or `BookProof.Module.Workspaces.Automation`.

#### Ribbon ownership in Full (#647)

All 19 ordinary pages come from registrations. The table uses the stable
tab IDs so translated titles and workspace names can change independently.

| Package under `BookProof.Module` | Page IDs | Count |
| --- | --- | ---: |
| Workspaces.Edit | Home, Styles, Design, Insert | 4 |
| Workspaces.Compare | Compare | 1 |
| Workspaces.Reading | Reading, Annotations | 2 |
| Workspaces.Print | PageLayout, Typesetting, Preparation, BookMatter, PrintOutput | 5 |
| Workspaces.Publishing | Publishing | 1 |
| Workspaces.Automation | Automation | 1 |
| Ribbon | References, Epub, Proofing, Validation, View | 5 |

Ribbon also supplies Table, Image, Footnote, Link and Source when the
selection supports them. Removing Review, Accessibility or Structure
leaves shared pages available to the remaining layouts. A workspace
can therefore own its layout without owning an exclusive page.

`RibbonContributions` orders pages by order and then tab ID. Each group
has an ID unique within its page. Groups sort by order and then ordinal
ID. For example, a group at 15 fits between Source (10) and Drafts (20)
on Epub. The same ID at 15 on View fits between Document and Appearance.
Overflow priority applies only when fitting a strip to the measured width.
Duplicate registrations fail before rendering and empty pages are omitted.

The window renders the registered groups and binds live controls such as
the proofing counter, the installed dictionaries and the view galleries.
The command router still determines availability and executes actions.
The shared page tests run in `BookProof.Ribbon.Tests`. The desktop tests
exercise group placement and dispatch through a real window, and
`BookProof.SingleView.Tests` checks the installed pages in reduced editions.

### Modules, edges and platform capabilities

R = required (typed, mandatory, fails composition when absent). O = optional
(a capability or contribution; absence disables or omits the contribution and
never breaks the UI).

| Module (proposed package) | From units | Extraction owner | Required | Optional | Provides (contracts and capabilities) | Platform capabilities | Editions |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **Core document services** (Core, BookModel, Markup, PortableStorage, Projects) | Core shared folders | MOD-07 #650 | Core has none. See the registry for each package. | Document style policy and review matching | Document locations, book resources, editing transactions, undo and project persistence | none | all |
| **Module contracts** (new, no Avalonia) | — | MOD-02 #645, MOD-03 #646, MOD-05 #648, MOD-09 #652 | Core | — | Module descriptor, command definitions and handlers, document capabilities, session participants, typed notifications, background-work and idle registration | none | all |
| **Shared UI** (new) | `shell` (themes, controls, dialog primitives, icons, localization infrastructure) | MOD-06 #649 | Contracts | — | Avalonia controls, `StudioClasses`, `StudioLayout`, dialog base, catalog generator | Avalonia, SkiaSharp, HarfBuzz | all |
| **Shell** (new) | `shell` minus Shared UI, plus `session` | MOD-04 #647, MOD-05 #648, MOD-08 #651 | Contracts, Shared UI, Core | every feature, only through contributions | Workspace host, ribbon and palette, docking, status, command router, session host (open, save, recovery, history, drafts) | Windowing, storage, clipboard, preferences, crash reports | all |
| **Book document surfaces** (new) | `surfaces`: read-only rendering, view registry, tabs, selection | MOD-11 #654 | Shell contracts, Core | — | Document view kinds, active document and selection contract, rendered Design surface | Svg.Skia, SkiaSharp | all |
| **Edit workspace and source editor** (new) | `surfaces`: Code editor, design input, clipboard, content editing | MOD-11 #654 | Surfaces | — | Editable capability for EPUB and XHTML documents, the Edit workspace | AvaloniaEdit | Full |
| **Reading and annotations** | `reading` | MOD-12 #655 | Surfaces | Lexicon, Navigation | Reader, reading positions, bookmarks, annotations, ink | none | Full, Reading |
| **Navigation and search providers** | `navigation` | MOD-40 #684 (integration via MOD-11) | Surfaces | Edit (replace), PDF (text provider) | Find providers, navigation map, position status; Search Everywhere stays in the shell | none | Full, Reading |
| **Lexicon** | `lexicon` | MOD-10 #653 (pilot) | Surfaces (selection) | — | `dictionary-lookup` contribution for Edit and Reading, the Dictionary group and popup of Reading | File import, external links | Full, optional in Reading |
| **PDF evidence** | `pdf` | MOD-14 #657 | Surfaces | — | PDF document capability, page rendering, text layer, anchors and regions | PDFium per head, PDFtoImage | Full; Reading only if selected (#671) |
| **Compare / OCR proofing** | `compare` | MOD-13 #656 | Surfaces, Edit | PDF, Findings | Two- and three-way comparison, review decisions, synchronization | none | Full |
| **Print** (UI package plus the existing `BookProof.Print` engine package) | `print` | MOD-15 #658 | Surfaces; engine package (desktop) | Automation (Preparation tab) | Print workspace, profiles, preview, output | BookProof.Print + PeachPDF, installed fonts; desktop | Full (desktop) |
| **References** | `references` (without Zotero) | MOD-16 #659 | Edit | PDF (coordinate capture), Navigation | Citations, bibliography, CSL, import, coordinates, locators | none | Full |
| **Zotero provider** | `references` (Zotero, credential stores) | MOD-16 #659 | References | — | Reference provider (local and web) | HTTP, OS credential store; desktop only | Full (desktop) |
| **Formatting, typography and styles** | `formatting` | MOD-33 #677, integrated by MOD-17 #660 | Edit | — | Styles, direct formatting, typography, style optimization | none | Full |
| **Rich content** | `richcontent` | MOD-34 #678, integrated by MOD-17 #660 | Edit | — | Tables, images, links, lists, notes, page markers | Clipboard | Full |
| **EPUB structure** | `structure` | MOD-35 #679, integrated by MOD-17 #660 | Edit | Findings | Contents, spine, DOM, CSS cascade, resources, metadata | none | Full |
| **Spelling and live proofing** | `proofing` | MOD-36 #680, integrated by MOD-18 #661 | Edit | Lexicon, Findings | Proofing runs, live proofing, dictionaries, autocorrect | Installed dictionaries | Full |
| **Findings** (review, validation, accessibility) | `findings` | MOD-37 #681, integrated by MOD-18 #661 | Surfaces | — | Findings registry UI, validation and accessibility commands | none | Full |
| **Automation and preparation** | `automation` | MOD-38 #682, integrated by MOD-19 #662 | Edit | Print (profile hint), Findings | Rule-based transforms, OCR preparation, automation plan | Rule-file storage | Full |
| **Publishing** | `publishing` | MOD-39 #683, integrated by MOD-19 #662 | Surfaces | Findings, Print, Structure | Readiness dashboard and export-target checks | none | Full |
| **Heads**: Desktop, Browser, Android, iOS | today's heads, without linked sources | MOD-08 #651, MOD-28 #672 | Shell plus the edition's static module list | — | Platform adapters (storage, clipboard, credentials, windowing) | Per head, see section 1 | per manifest |

```mermaid
graph BT
  Contracts --> Core
  UI[Shared UI] --> Contracts
  Shell --> UI
  Surfaces[Book surfaces] --> Shell
  Edit --> Surfaces
  Reading --> Surfaces
  Navigation --> Surfaces
  Lexicon --> Surfaces
  PDF --> Surfaces
  Findings --> Surfaces
  Publishing --> Surfaces
  Compare --> Edit
  References --> Edit
  Zotero --> References
  Formatting --> Edit
  RichContent[Rich content] --> Edit
  Structure --> Edit
  Proofing --> Edit
  Automation --> Edit
  Print --> Surfaces
  Print --> Engine[BookProof.Print]
  Engine --> Core
  Compare -. optional .-> PDF
  References -. optional .-> PDF
  Reading -. optional .-> Lexicon
  Proofing -. optional .-> Lexicon
  Publishing -. optional .-> Print
```

Only required edges are solid lines. Every optional edge is a capability
lookup or a contribution, never a type reference from the consumer to the
provider's implementation. The resulting graph is acyclic. Each of today's
cycles is removed by a contract, not by a move:

| Cycle today | Removed by |
| --- | --- |
| pdf ↔ compare | Synchronization subscribes to PDF navigation notifications (MOD-05) |
| formatting → proofing | Feature-owned registration (MOD-03) |
| compare ↔ navigation | Navigation map as a Surfaces service (MOD-11, MOD-40) |
| shell and session → every feature | Contributions and session participants (MOD-04, MOD-05; TD-81, TD-82) |

### Edition closure (for MOD-27, #671)

- **Reading.** Core, Contracts, Shared UI, Shell, Book surfaces, Reading,
  Navigation. Lexicon and PDF are optional selections. This closure does not
  contain AvaloniaEdit, the print engine and PeachPDF, the Zotero network and
  credential code, or (unless selected) PDFium. Today the reader depends on the
  Code editor through `DocumentViews` and `StudioWindow.Reading.cs`, so the
  Surfaces and Edit split in MOD-11 is a prerequisite.
- **Full.** All modules. Print and Zotero only where the platform supports
  them. Today these platforms are the desktop RIDs, and nothing decides yet
  whether that changes (#643).

## 6. Contracts that cross module boundaries

| Contract | Today (evidence) | Proposed contract | Owner | Related debt |
| --- | --- | --- | --- | --- |
| **Document session, transactions and Undo** | `Session` is referenced by 15 of 16 other units. `EditingSession` has 43 partials, 57 sites name a `…TransactionAsync` method (39 of them `RevisionTransactionAsync`), and there is one untyped `Changed` event | Keep one `EditingSession` and one transaction and Undo history. Modules add domain operations as Core types or extension members that run inside the session's transaction API, not as further `EditingSession` partials in feature packages. Typed change notifications: document replaced, draft changed, revision committed, project settings changed. | MOD-05 #648, MOD-07 #650 | TD-81, TD-86, TD-78 |
| **Active document and selection** | `ActivateBookSource` lives in the PDF partial. There are 10 direct writes of `State.ActiveSide`/`ActivePath`, and `PdfFocused` is read by text commands | One active-document owner in Surfaces exposes a typed document (EPUB revision, original, PDF, code resource) with capabilities and the selection. Writes go only through the owner. | MOD-09 #652, MOD-11 #654 | TD-83 |
| **Command definitions, availability and dispatch** | One 372-entry catalog, `RegisterCommands` (48 calls), and `UpdateContentCommands` (63 literal IDs and 8 foreign lists) | Each module contributes definitions and handlers. The router verifies required handlers and treats absent optional modules as "omit", not as an error. One generic availability refresh. Capability dispatch per document kind. | MOD-03 #646, MOD-09 #652 | TD-79 (done), TD-82, TD-84 (done), TD-85 |
| **Workspace and UI contributions** | Ribbon tabs are offered in up to 12 workspaces. Ribbon fields and panel slots are fields of `StudioWindow` | Workspace descriptors plus independently registered tabs, groups, panels, status items and settings, with stable placement and ordering keys | MOD-04 #647 | #412, #429, #471 |
| **Notifications and lifecycle** | `ObserveFileSession` resets 13 per-session states and the refresh lists about 14; the `Closed` handler holds a third list; #527 counted 22 `LatestOperation` owners | Session participants with `Reset`, `OnChanged` and `Dispose`, registered by each module. Typed events, not a bus used as RPC. A completeness check like CA2213. | MOD-05 #648 | TD-80 (done), TD-81, TD-87 |
| **Background work and idle** | 27 `…Task` test hooks, awaited 205 times (#527) | Registered background-work participants. The host offers `WhenIdleAsync()` for module test hosts. | MOD-05 #648, MOD-24 #667 | TD-87 |
| **Persistence and extension data** | `WorkspaceState` (89 settable properties) mixes view state with data owned by proofing, print, automation and reading. `ReviewProject` already retains unknown settings and entries | Versioned module sections in `project.json` and module-owned archive entries, following the `references.json` precedent. Sections of an absent module round-trip unchanged (Full → Reading → Full). | MOD-07 #650 | TD-28 #581 |
| **Dialogs and test seam** | `IStudioDialogs` has 82 members and changed in 17 of 132 recent commits | Each module owns a dialog interface; the shell keeps only generic choices. Scripted test doubles per module. | MOD-06 #649, MOD-24 #667 | #527 "considered and not proposed" (revisited here, because the seam is now a package boundary) |
| **Localization and resources** | One `UiText` catalog with 4,038 keys; 3,362 used by one unit; Serbian Cyrillic generated from Latin (#521) | A catalog per module with the same generator and the Cyrillic derivation. The shared vocabulary stays in Shared UI. Stable keys. | MOD-06 #649 | #521 |
| **Platform capabilities** | Compile-time file removal (2 places) and 13 run-time `IsBrowser()` checks | Platform adapters in heads (storage, clipboard, credentials, windowing). Module support is declared per edition and RID in the manifest, and unsupported modules are left out. | MOD-08 #651, MOD-27 #671, MOD-28 #672 | #518, #572, #575, #576 |

### Offline dictionary providers (#653)

The Lexicon package pairs the file picker patterns with the reader in
`ILexicalDictionaryProvider`. The default reader accepts StarDict information
files. Both the initial load and re-import use that reader. Studio supplies
the file picker, language normalization and the user's preference store.
The package keeps only paths and assigned languages in that store.

An import may reload a dictionary with a new index or new articles at the
same path in the same language. Each successful import or removal advances
the library revision. A pending read from an earlier revision must discard
its result or failure and consult the current list again. The source list
comparison under the preference lock still protects edits by other views.

The library captures the assignments and revision together before an
import or lookup. Within that library each cached import remembers the
revision that installed its articles. A delayed import or an older
dialog cannot overwrite or remove those articles after a re-import
with identical settings. A read into an empty cache does not count as
an import. Choices for unrelated dictionaries remain valid. The saved
format still contains just the path and assigned language.

Against `4f312f9f`, the two affected production files grow from 1,897 to
1,972 syntax tokens and 243 to 248 code lines. The 95th percentile stays
at 21 tokens per line. Only Lexicon changes package version.

### Bibliographic import ownership (#659)

References owns the BibTeX, RIS and CSL JSON picker patterns, reads through
the host's storage callback and prepares the two destination previews.
The request remembers the session and revision before opening the picker.
Replacing either while the file is being read retires the result and any
late read error. Draft edits in the same book leave the request alive.

The project and device libraries keep their own commit checks. The
workspace supplies the picker, the destination dialog and the localized
success message. A canceled or retired preview supplies no destination.
Only a committed project import triggers a content command refresh.

Against `02112ee9`, the window adapter drops from 244 to 158 syntax tokens
and 29 to 19 code lines. The 95th percentile falls from 28 to 27 tokens per
line. Including the production References package, the total grows from
42,019 to 42,312 syntax tokens and 2,922 to 2,953 code lines, with the same
change in the 95th percentile. Only References and its consumer Zotero
need new packages.

### Canonical quotation and locator ownership (#659)

The References package keeps a locator dialog tied to the session,
revision, reference systems and draft state that supplied its selection.
The same check protects opening, searching, quoting, navigation and
export. A search that completes after the view changes returns no rows.
An expired selection cannot start a clipboard write. Once the platform
has accepted a write, the package can only withhold the old quotation
from the completion message. Standalone readers still own their
snapshots.

Against `27875a65`, the two affected production files grow from 1,632 to
1,742 syntax tokens and 152 to 166 code lines. The 95th percentile stays
at 34 tokens per line. Only References and Zotero change package version.

### Draft style session ownership (#648)

The Formatting package owns the per-view queue for #233 (`1dbdf996`).
It registers the session participant introduced in `c30f79b4` in both
hosts, regardless of the optional Styles workspace. Studio supplies the
configured delay and the editor dispatcher. Projects owns the draft and the
transaction. Formatting has no dependency on Avalonia or an editor.

Each keystroke gets its own quiet period. A new revision invalidates
the old timer even before the next session notification. A queued
callback checks the operation, session version, buffer identity and
revision again before entering the editor. A busy editor can decline
and retry. Removing a book releases its buffers even without a view
subscriber. Closing one window leaves another window's work intact.

Against `6b701f7c`, the affected host files go from 2,881 syntax tokens
and 323 code lines to 2,474 and 260. Including the new module, the total
is 3,199 tokens and 366 code lines. The 95th percentile stays at 26
tokens per line. The new package depends on Composition and Core.
All 25 existing package versions stay unchanged.

### Annotation session ownership (#648)

A note dialog captures its view, its book and the exact annotation list.
A new note also captures its draft revision. The Reading participant
retires the prompt on disposal, supersession or an intervening change to
these inputs. It checks them again on return in case a dispatcher
notification has not arrived. An unrelated edit can proceed while a note
is open. Undo in another window cannot revive an invalidated prompt.

Core still owns the annotation list and the project history. Adding,
editing or removing a mark uses the same transaction as before. The
window owns the dialog, the localized status and drawing. It checks
ownership when opening an annotation and after refreshing the editors.

Against `e1189030`, the four desktop files go from 5,998 syntax tokens
and 475 code lines to 5,948 and 472. Across all affected production
files, including the Reading participant and registration, totals change
from 6,072 tokens and 484 code lines to 6,841 and 570. The 95th
percentile falls from 31 to 30 tokens per line. Only the Reading
package changes version.

### Bookmark session ownership (#648)

Both hosts register the Reading package independently of the optional
Reading layout. It depends on Composition and Core. Its view participant
resolves bookmark ranges, tracks progress against the current drafts and
invalidates spine lengths on document changes. The project retains the
records and Core still owns their format and matching rules. The host
presents localized labels and restores the selection in the active editor.

A saved project can reopen with identical bookmark IDs, text and labels.
The panel must bind the restored records. A pending dialog belongs to its
view, book and exact record. Replacing any of them retires the answer.
An unchanged label leaves the shared record and document version intact.
Navigation checks the same ownership and the current draft while the
host opens the editor. Only a unique move changes a stored offset.

Against `de6afff0`, the two desktop files go from 1,872 syntax tokens
and 223 code lines to 1,617 and 197. Including the participant and
registration, production totals are 2,669 tokens and 306 code lines.
The 95th percentile changes from 25 to 24 tokens per line. The generated
matrix gains Reading alongside the other consumers of Composition and
Core. Adding this package leaves all 24 existing versions unchanged.

### Find session ownership (#648)

Navigation registers one `FindSession` per view through the same scoped
participant contract as Automation. It owns the pending query, current
snapshot and inverse of the last confirmed batch. Closing a view cancels
its search, removes the Undo subscription and releases all three. Another
view of the same document starts with its own empty state.

A worker that returns after cancellation cannot update the controls. The
participant checks the actual books when publishing and reading results,
including the time before a replacement notification reaches the UI.
Replacing a revision retires batch Undo. A subsequent edit to a target
draft still goes through the existing all-or-nothing refusal in
`EditingSession.ApplyReplacement`. The host supplies the panel, timing,
progress and dialogs and continues to serialize rendered queries.

Against `84c2805d`, the affected host files fall from 5,760 to 5,632 syntax
tokens and 886 to 862 code lines. The 95th percentile rises from 19 to
20 tokens per line. Across the affected production files, the change is
from 5,882 to 6,446 tokens and 900 to 974 code lines. The 95th percentile
rises from 19 to 21. Only the Navigation package version changes.

Find in Changes and Search Everywhere now share the same comparison
check. A review decision leaves the comparison valid. Replacing it or
changing its inputs makes the previous snapshot unavailable, even
before the next view notification. The panel refreshes stale results
before F3 moves the selection. Direct row navigation checks again after
the Changes pane receives focus.

Relative to `194196f7`, the affected host file grows from 2,396 to
2,415 syntax tokens and 336 to 341 code lines. The 95th percentile
drops from 23 to 22 tokens per line. Across the three production files,
the totals rise from 3,590 to 3,774 tokens and 489 to 510 code lines.
The 95th percentile rises from 23 to 25. Navigation alone changes
package version.

### Automation session ownership (#648)

Both Studio hosts register `BookProof.Automation` through `StudioModules.targets`.
It depends on Core and Composition. Its `AutomationSession` belongs to one
view of an editing session. Import, export, dry run and Apply each have their
own lifetime. A new plan retires all four operations. Reopening the same
project or handing the session to a new language view disposes the old
participant, including any in-flight work. Only the serialized plan moves
with the document. Another view must run its own preview before Apply.

The participant owns stage order, enablement, document scope and rule
changes. A rule dialog can finish after a different view has saved a plan.
Before accepting the answer, the participant checks the revision and plan
identities and compares its last serialized value with the shared project.
The last check covers the interval before a queued notification arrives.
The result identifies the changed stage and which row to select, including
the empty selection after removing the last stage.

File pickers, reads and writes can outlive the plan that opened them. The
participant checks the shared project before accepting a file or reporting
an outcome. A write already in progress can finish atomically. Its success
or refusal cannot replace a later plan's status. The importer accepts a
UTF-8 signature and refuses malformed bytes before any rules are applied.

Against `914ca121`, the Automation panel drops from 3,455 to 3,334 syntax
tokens and 423 to 403 code lines. Its 95th percentile rises from 28 to 29
tokens per line. Including the production Automation package, the change
is from 5,082 to 5,516 tokens and 642 to 705 code lines, with the 95th
percentile unchanged at 27. Only the Automation package version changes.

Apply uses the exact plan and revision that produced the preview. The
participant converts the selected rows to unique enabled stage numbers
in execution order. If a second view replaces the plan while Core reruns
the chosen subset, the pending edit is cancelled before it can write.
Core still commits one undo step. Its revision notification retires the
preview, and Studio can report the result after the editors refresh.

Against `7a53a846`, the panel falls from 3,334 to 3,237 syntax tokens
and 403 to 396 code lines. Its 95th percentile stays at 29 tokens per
line. Including the production package, the total rises from 5,516 to
5,886 tokens and 705 to 760 code lines. The 95th percentile drops from
27 to 26 tokens per line. Only the Automation package version changes.

The same package contributes the four plan commands on the shared router
(#646). File operations can run without an open revision. Preview and Apply
require the current revision and Apply also checks the selected results.
The command catalog preserves their palette positions independently of the
order of the Plan and Run groups.

The separate `BookProof.Workspaces.Automation` package supplies the tab and
its layout. Omitting that workspace leaves the project data intact. The host
owns pickers, panel controls and localized status. Preparation owns the plan file
format. Automation checks the revision. Projects commits Apply as one undoable transaction. The
independent `BookProof.Automation.Tests` host exercises the lifetime contract.
`GuiSuite.AutomationWorkspace` covers the controls and project round trip.

## 7. Migration order

The order follows #643: "Start #644 and #663 in parallel. Establish #645 and
#664, then pilot #653 and impact-aware delivery on existing Core/Print/Generators."
It is refined by the measured fan-in: units with few dependents move first,
because they need the fewest contracts.

| Phase | Work | Entry evidence from this inventory |
| --- | --- | --- |
| 0 (now) | MOD-01 #644 (this document), MOD-20 #663 packages for Core, Print and Generators, and MOD-32 #676 immediate CI latency | Section 8 gives the baseline. Core, Print and Generators are already separate projects with tested dependency direction. |
| 1 | MOD-02 #645 contracts and composition root; MOD-21 #664 source and binary dependency modes | The composition root is already single (`StudioRuntime`, #527) |
| 2 | MOD-03 #646, MOD-05 #648, MOD-09 #652, then MOD-04 #647, MOD-06 #649, MOD-07 #650. Close TD-81, TD-82, TD-83 and TD-85 as their first increments. | 382 upward members and the per-session fan-out make these the shared prerequisites |
| 3 | **Pilot MOD-10 #653 Lexicon** with MOD-22 #665, MOD-23 #666 and MOD-24 #667 on Core, Print and Generators | Lexicon has fan-in 1 and fan-out 2. At depth 2 it reaches 5 units only through `ContentSelectionUnavailable` and the dialog seam, both of which phase 2 replaces. |
| 4 | MOD-08 #651 shell and heads; MOD-11 #654 surfaces and Edit split | The Reading edition needs the AvaloniaEdit dependency out of the reader (17 Edit files, `DocumentViews`) |
| 5 | Leaf features: MOD-14 #657 PDF, MOD-15 #658 Print, MOD-16 #659 References (fan-in 3), MOD-12 #655 Reading, MOD-40 #684 Navigation | PDF before Compare (compare → pdf). Print is already table-driven: the depth-2 closure has 3 units. |
| 6 | MOD-13 #656 Compare (after MOD-11 and MOD-14); editing families MOD-33 #677, MOD-34 #678, MOD-35 #679 (integrated by MOD-17 #660); MOD-36 #680 and MOD-37 #681 (integrated by MOD-18 #661) | formatting → proofing is resolved by MOD-03 before MOD-33 and MOD-36 |
| 7 | MOD-38 #682 and MOD-39 #683 (integrated by MOD-19 #662, which also removes the remaining shell fields) | Publishing depends optionally on Print, Findings and Structure, so it moves last |
| 8 | MOD-25 #668, MOD-26 #670, MOD-27 #671, MOD-28 #672, MOD-29 #673, MOD-30 #674; acceptance MOD-31 #675 | Compared against the section 8 baseline |

Feature work continues during the migration. Each extraction is one
independently verifiable slice, and existing feature issues keep their
acceptance criteria (#643).

### Unit to MOD issue mapping

| Inventory unit | Extraction issue | Integration owner |
| --- | --- | --- |
| `shell` | MOD-04 #647, MOD-06 #649, MOD-08 #651 (command parts MOD-03 #646) | MOD-31 #675 |
| `session` | MOD-05 #648, MOD-07 #650 | MOD-31 #675 |
| `surfaces` | MOD-11 #654 (capabilities MOD-09 #652) | MOD-11 |
| `reading` | MOD-12 #655 | MOD-12 |
| `compare` | MOD-13 #656 | MOD-13 |
| `pdf` | MOD-14 #657 | MOD-14 |
| `print` | MOD-15 #658 | MOD-15 |
| `references` (and Zotero) | MOD-16 #659 | MOD-16 |
| `lexicon` | MOD-10 #653 | MOD-10 |
| `formatting` | MOD-33 #677 | MOD-17 #660 |
| `richcontent` | MOD-34 #678 | MOD-17 #660 |
| `structure` | MOD-35 #679 | MOD-17 #660 |
| `proofing` | MOD-36 #680 | MOD-18 #661 |
| `findings` | MOD-37 #681 | MOD-18 #661 |
| `automation` | MOD-38 #682 | MOD-19 #662 |
| `publishing` | MOD-39 #683 | MOD-19 #662 |
| `navigation` | MOD-40 #684 | MOD-11 #654 |

## 8. Baseline metrics

### CI per job (Build desktop apps)

These runs predate the GUI shards of #676. They are the "before" values for
MOD-31.

| Job | Build 855 `430a8190` (dispatch) | Build 856 `0b74c619` | Build 858 `5a8bb49f` | Build 776 `ec38fbd7` (before Qodana, InspectCode and CodeQL were in the workflow) |
| --- | ---: | ---: | ---: | ---: |
| prepare | 0.1 | 0.1 | 0.1 | 0.1 |
| test (Linux) | 38.1: build 3.5, GUI 29.1, captures 2.3, Core 0.6, CI 0.7 | 41.8: build 3.4, GUI 32.5 | 42.2: build 3.4, GUI 32.9 | 24.3: build 2.5, GUI 18.9 |
| test-macos | 34.9: build 3.2, GUI 30.1 | 35.9 (GUI failure) | 15.0 (cancelled) | 33.0: GUI 27.9 |
| browser (after test) | 12.4: publish 3.2, end-to-end 7.3 | 20.0 (cancelled) | 16.6: publish 3.9, smoke 3.0, end-to-end 8.7 | 13.0 |
| Qodana | 54.0: scan 53.7 | 61.8 (cancelled) | 98.8: scan 98.5 | — |
| InspectCode | 4.7: build 3.1, inspect 0.6 | 5.5 | still inspecting after 109 min at 19:53 UTC | — |
| CodeQL | 15.9: instrumented build 11.4, analysis 4.0 | 12.1 | 12.9 | — |
| desktop | win-x64 only, 4.9 (failed) | not run | not reached | 7 RIDs, 2.6–5.1 each, 25.5 total |
| **Runner minutes (sum)** | **165.1** | **177.4** | ≥ 185.6 (incomplete) | **96.1** |
| **Wall time** | **59.1** | 62.2 | ≥ 98.8 | 37.5 |

- **Critical path (855).** prepare → Qodana (54.0) → required checks →
  desktop (4.9) → quality gate: 59.1 minutes. The second path, test (38.1) →
  browser (12.4), takes 50.6 minutes. In 858 Qodana alone took 98.8 minutes.
  The result agrees with #676, which reports build 855 at the same 59-minute
  critical path.
- **Duplicate compilation.** One push compiles the application at least five
  times before packaging: test, test-macos, InspectCode, CodeQL (instrumented)
  and inside Qodana. The browser publish adds a sixth compilation and the 7
  desktop RIDs seven more. #676 now runs 3 Linux and 2 macOS GUI shards, and
  each shard builds again (about 3.5 minutes). Every push runs all GUI checks
  on both operating systems, whatever changed.
- **Feedback frequency.** Builds 856 to 867 were all created after build 855.
  Of those 12 runs, 10 were replaced while pending: they show 0 jobs, so they
  were coalesced rather than wasted. Build 856 ran and was cancelled after 62
  minutes, and build 858 was still running 110 minutes after it started.
  Between build 855 and the measurement, main received no complete build
  result.
- **History limit.** The scheduled cleanup workflow (`clean-builds.yml`, every
  6 hours) deletes old runs. The listing no longer contains builds 777–854, and
  #527's builds 820 and 829 are gone. Baseline evidence must therefore be kept
  in issues or marked with the workflow's `keep` input.

### CI per job (mobile)

| Job | Run 92 `b5d81a6c` (success) | Run 104 `5a8bb49f` (failure) |
| --- | ---: | ---: |
| android | 7.2: APK build 6.2; queued 12.9 | 7.2: APK 5.0, emulator launch 1.2 (failed) |
| ios (`xcode-27` runner label) | 15.5: simulator build 14.2; queued 40.9 | 35.4: build 16.1, launch 10.8 (failed) |
| **Runner minutes** | 22.8 | 42.7 |

The mobile workflow runs on every `src/**` push, whatever changed. A complete
main push with packaging therefore costs about **186 + 23 ≈ 209 runner
minutes**: 855's 160 minutes of checks, plus 776's desktop packaging, plus
mobile run 92. This composite of different runs is an **estimate**. No single
recent run completed every stage.

### Change-context and size baseline

| Metric | Value at `3022b5cc` |
| --- | --- |
| `StudioWindow` partials / nonblank lines | 174 / 25,358 (#527: 171 / 24,997) |
| App C# tokens ≈ (unit table) | 399.5k. Shell 89.6k, surfaces 62.8k, every feature unit ≤ 34.4k |
| Cross-unit edges / unit pairs / largest component | 1,266 / 140 / all 17 units |
| Upward members (shell and session naming feature members) | 382 |
| Shared mutable members across units | 43 (18 used by two or more other units) |
| Commits within one unit (since 4 December) | 48% |
| Feature commits that also touch shell, session or surfaces | 57% |
| Files a recent feature commit touches | 14–36, of which 1–7 in the home unit |

Targets for MOD-31: a leaf-feature change touches no shell, session or
surfaces file except through a contract change. It builds and tests only its
module and its dependents. It reuses the unchanged packages. The comparison
uses the same commands as this baseline.

### Modular checkpoint (11 December 2026)

The planner at `df311e4a` registered five packages. The Composition and Lexicon
packages have independent module suites. Generators supplies Core's analyzer.
Print consumes the Core package. The new Core/Print contract checks the public
snapshot, render and PDF inspection path against both locked packages.
StudioWindow and its native workflow suite remain integration-owned.

The table records changes to fingerprints when substituting one file hash in
the tracked inputs to `node scripts/module-plan.cjs`. It measures selection
and evidence reuse. The same integrated workflow can still run after each of
these changes.

| Representative changed file | Module versions that change | Contract evidence invalidated |
| --- | --- | --- |
| `src/BookProof.Lexicon/LexicalDictionaryLibrary.cs` | Lexicon | None |
| `src/BookProof.Core/Review/Findings/FindingsRegistry.cs` | Core, Print | Core/Print |
| `src/BookProof.Print/BookPrintService.cs` | Print | Core/Print |
| `src/BookProof.App/Studio/Editing/Typography/StudioWindow.ProofingNavigation.cs` | None | None |
| `Directory.Build.props` | Composition, Generators, Core, Lexicon, Print | Core/Print |

Build 990 at `70a5593d` spent **3m05s** before the first job started, then
**23m28s** from the first job start to the last job finish. The hosted module
job took **22m55s** and ended at the Core source inspection gate. The jobs
with recorded execution total **23m27s** of runner time, summed from their
reported starts and finishes. This run exercised the module critical path
through the source gate. End-to-end timing still needs a green modular run
with integrated tests and packaging. The 37m28s active wall time of green
build 776 remains useful as a historical reference for the older workflow.
[Build 990](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48893917447) ·
[Build 776](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47552849938)

### Modular checkpoint (12 December 2026)

Build 1058 at `e4b44cd6` spent **5m06s** before the first job started and
**24m53s** from the first start to the last finish. The recorded jobs totalled
**24m52s** of unweighted runner time. The module job took **24m16s**, including
**22m57s** in its combined cleanup, inspection, build, test and package step.

The restored partial cache missed the required receipts for this composition.
Generators and Composition built and passed package tests. Lexicon stopped
at two InspectCode findings. Core reached the Release package, then stopped
when the package tests referred to internal Core types. Print and the platform
tests did not run. The following intervals come from the module job log and
measure the stages on the Core source path. They include each tool's startup
and report validation where the log identifies those boundaries.

| Core source stage | Time | Evidence |
| --- | ---: | --- |
| Debug bootstrap and deterministic cleanup | 2m56s | Cleanup pass start to the formatter result |
| Additional Debug build before InspectCode | 9.79s | MSBuild's reported elapsed time |
| InspectCode and SARIF gate | 2m09s | InspectCode startup to SARIF result |
| Qodana and SARIF gate | 5m47s | Scanner invocation to SARIF result. The run reported a Qodana Cloud baseline. |
| CodeQL and SARIF gate | 2m10s | Database initialization to SARIF result, including compilation for extraction |
| Release build and package | about 1s | Restore start to the package creation record. The CodeQL compilation already populated Release outputs. |

Commit `2cc32f4c` reuses the Debug output from unchanged cleanup for
InspectCode. The 9.79s row is the cost of the extra invocation in this run.
A comparable run is still needed to measure the actual time saved. Compare
the full pipeline with build 776 once a modular run completes the contract,
platform and packaging stages.

[Build 1058](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48912240412) ·
[Module job log](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48912240412/job/150432252837)

Build 1069 at `68803765` queued for **3m08s** and then ran for **26m07s**.
The recorded jobs total **26m01s** of unweighted runner time. The module job
took **25m32s**. The following UTC log intervals measure the Core source path
after the change to reuse cleanup output.

| Core source stage | UTC interval | Wall time |
| --- | --- | ---: |
| Debug bootstrap and cleanup | 02:02:03–02:06:09 | 4m05s |
| InspectCode and SARIF gate | 02:06:11–02:08:19 | 2m09s |
| Qodana stage between source gates | 02:08:19–02:14:09 | 5m49s |
| CodeQL and SARIF gate | 02:14:09–02:16:35 | 2m26s |
| Release packaging after CodeQL | 02:16:35–02:16:36 | about 1s |

InspectCode started about two seconds after the formatter returned, with no
second Debug build logged. Total module wall time increased by **1m16s**
between builds 1058 and 1069. The source changes and concurrent workers
differed, so that difference cannot isolate the effect of the removed build.
Composition and Generators passed package tests in 1069. Lexicon stopped at
one test-source inspection finding; Core created its Release candidate and
then its package tests failed to compile. Print and platform test timings
are still pending a run that reaches those stages.

[Build 1069](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48915180773) ·
[Module job log](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48915180773/job/150441372091)

### First parallel module sweep (12 December 2026)

[Build 1167](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48973883774)
ran the six producers registered at `3bb33d15` from a cold start. Preparation
started 35 seconds after dispatch and took eight seconds. Generators and
Lexicon started one second apart. Core and Composition started together two
seconds after Generators finished. Print and Zotero both started two seconds
after Core finished. References joined the graph after this run started.

| Job | UTC interval | Elapsed |
| --- | --- | ---: |
| prepare | 12:25:11–12:25:19 | 0m08s |
| Generators | 12:25:20–12:34:26 | 9m06s |
| Lexicon | 12:25:21–12:35:15 | 9m54s |
| Composition | 12:34:28–12:43:10 | 8m42s |
| Core | 12:34:28–13:47:54 | 73m26s |
| Print | 13:47:56–14:13:02 | 25m06s |
| Zotero | 13:47:56–13:57:59 | 10m03s |
| Verified module composition | 14:13:05–14:13:17 | 0m12s |

The six jobs and the final composition check passed. The eight jobs,
including preparation, took **108m06s** of elapsed time and **136m37s** of
runner time. The difference measures overlap in this run. A change to
the number of workers or a warm cache can change both numbers. The
critical path ran through Generators → Core → Print. Integration was
disabled for this sweep.

Core produced its candidate at 12:56:49 UTC. Cleanup, inspections and
Release checks for the package test project continued until 13:47:45.
Qodana spent 26m46s in the project analysis stage for those tests.
Core passed 642 checks, Print 105 and Zotero 11. Both formatter passes
reported zero changed files in each of these three jobs, so none needed
a cleanup commit.

[Core log](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48973883774/job/150633583822) ·
[Print log](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48973883774/job/150655795634) ·
[Zotero log](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48973883774/job/150655795651) ·
[Composition check](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48973883774/job/150663436503)

### Reusing verified packages after a failed run (12 December 2026)

Build 1196 at `97394638` failed during References test cleanup. The successful
Core and Print jobs published their own verified packages. Build 1209 at
`17f62897` restored both from run `48994145243`, attempt 1. Each restore
log records the cache key and `verified=true`.

| Module | Build 1196, including tests | Build 1209, verified reuse |
| --- | ---: | ---: |
| Core | [69m26s, 621 passed](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48994145243/job/150695377743) | [17s](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49003168206/job/150727595120) |
| Print | [26m24s, 105 passed](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48994145243/job/150718528932) | [19s](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49003168206/job/150727709652) |

Times use each job's start and completion timestamps. The two jobs consumed
95m50s of runner time together in 1196 and 36s in 1209. Other jobs ran in
parallel. The overall workflow duration also depends on the slowest chain
of changed modules. [The References publisher](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48994145243/job/150721589315)
detected newer inputs on main and skipped the stale cleanup commit. The
verified patch applied to the updated citation tests in `f3b9e461`.

### Cost of changing a shared command contract (13 December 2026)

The same 22 producers ran on two successive revisions. The header fix
in [1287](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49070491038)
changed host code. All module packages were reusable. The only files
changed in [1288](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49072907657)
were `CommandRegistry.cs` and its tests. Verifying Composition again
also required verifying its consumers against the new package.

| Revision | Fresh | Reused | Module span | Module runner time | Prepare through composition |
| --- | ---: | ---: | ---: | ---: | ---: |
| `7d25bd8f` | 0 | 22 | 51s | 4m06s | 1m11s |
| `77bf40e2` | 14 | 8 | 18m16s | 114m14s | 18m37s |

The second matrix started at 05:42:05 UTC. Generators finished at
05:42:18. [Composition](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49072907657/job/150950444482)
ran from 05:42:20 to 05:51:15. All twelve workspaces and Findings
started within three seconds of its completion. Reading and Structure
finished last at 06:00:21. The eight reused jobs took 1m43s of runner
time in total. The fourteen fresh jobs took 112m31s and passed all
84 source and test inspection gates.

| Phase across fresh jobs | Active seconds | Runner minutes |
| --- | ---: | ---: |
| Cleanup and Debug build | 209.39 | 12.592 |
| InspectCode | 173.96 | 7.644 |
| Qodana | 598.68 | 50.731 |
| CodeQL traced build | 249.41 | 11.365 |
| CodeQL analysis | 248.75 | 10.588 |
| Release build | 19.63 | 0.370 |
| Pack and verify | 11.30 | 0.188 |
| Execute package tests | 12.03 | 0.255 |

[The timing report](../CI-ARTIFACTS.md) counts overlapping intervals
once within each phase and counts each runner separately for work.
Phase rows can overlap. Job times include checkout, setup and transfer.
The last column includes preparation and the final package composition
check. Both runs excluded integration and distribution.

The high cost here follows a shared dependency. An implementation change
local to a workspace should leave other workspace packages reusable.
Keep feature behavior in the contributing package and reserve changes
to Composition for rules shared by all consumers. Qodana used 44.4% of
the second matrix's runner time. Executing the package tests used 0.2%.
These measurements support targeting repeated analysis of unchanged
inputs while retaining the quality gates. They do not establish a
speedup for an integrated application build.

### Measured critical path with all 22 producers rebuilt (13 December 2026)

[Run 1291](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49074417059)
at `b926eb60` built and verified every package. The 22 jobs consumed
260m37s of runner time in 103m19s of elapsed time. From the start of
preparation to the end of verified composition took 103m40s. Integrated
application checks and distribution were paused.

| Longest dependency chain | Start UTC | End UTC | Job time |
| --- | --- | --- | ---: |
| [Generators](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49074417059/job/150955145157) | 06:00:46 | 06:09:09 | 8m23s |
| [Core](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49074417059/job/150957438851) | 06:09:11 | 07:17:17 | 68m06s |
| [Print](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49074417059/job/150975772423) | 07:17:20 | 07:44:05 | 26m45s |

To reproduce this comparison, use the registry at the tested revision
and the start and completion times of the successful module jobs from
one attempt. For each package, add its job duration to the largest
cumulative time among its direct dependencies, starting at zero for a
package with no dependencies. The longest chain above took 103m14s.
The other five seconds were gaps between those jobs.

The next chain also passed through Core. [References](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49074417059/job/150975772492)
and [Zotero](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49074417059/job/150979112399)
finished at 07:29:42 and 07:38:27. With other job times fixed, shortening
Print alone could therefore save at most 5m38s on this run. Shortening
Core benefits both chains.

The phase report with `--split-scopes` attributes 25m48s of the Core job
to Qodana on test sources, 12m27s to InspectCode on test sources and
23s to executing the 622 package checks. Across all producers Qodana
consumed 117.56 runner minutes and test execution consumed 1.14.
Prioritize the scope and reuse of verified analysis inputs when assessing
Core boundaries. The 51s matrix in run 1287 remains the comparison for a
host-only change with every verified package available.

### Measured cost of a change to Automation (13 December 2026)

Both runs used the same 23 producers with integration and distribution
paused. The host-only correction in run 1318 reused every package. The
four plan commands in run 1319 changed only the Automation fingerprint.

| Main commit | Rebuilt | Reused | Matrix elapsed | Matrix runner time | Whole workflow |
| --- | ---: | ---: | ---: | ---: | ---: |
| [e34524cf](https://github.com/VasoliChatGPTOrg/BookProof/commit/e34524cf) | 0 | 23 | 67s | 4.82 min | 1m53s |
| [b54f0b70](https://github.com/VasoliChatGPTOrg/BookProof/commit/b54f0b70) | 1 | 22 | 483s | 12.58 min | 8m34s |

The [Automation job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49101407559/job/151040326599)
took 455 seconds. Qodana ran for 132.86 seconds on production code and
62.75 seconds on tests. Executing all eight checks against the package
took 1.43 seconds. These measurements describe the observed jobs and
include runner variability. The remaining 22 packages needed no new
inspections. Use `node scripts/module-timings.cjs --split-scopes` with the saved
job records and logs to reproduce the matrix and phase measurements.

### Tracking the cost of a shared dependency

The preparation summary from `node .github/actions/verification-summary/ownership.cjs`
counts packages without downstream consumers. For each shared package
it reports how many versions change when an input belongs exclusively
to that package. The total includes the producer and counts each direct
or transitive consumer once, even when several paths reach it.

At `300ce0c4` 17 of 22 packages had no downstream consumers. The
two-file Core change in #648 changed 19 package fingerprints relative
to `4ed10f2c`. Only Generators, Composition and Lexicon retained their
versions. A registry simulation can reproduce each row by changing only
the producer project file in the planner input and comparing versions.
Changes to shared inputs can affect more producers, and package reuse
depends on verified cache entries. The completed composition reports
actual package provenance separately.

### Tracking the remaining application code

The preparation job and `node .github/actions/verification-summary/ownership.cjs` count the
tracked C# sources outside registered packages. At `f3839b32` the 54,166
nonblank application lines include 25,697 in Studio, 10,859 in Dialogs,
16,116 in other desktop folders and 1,494 in the desktop project root,
Startup, SingleView and platform heads. The last group includes platform
credentials and startup services. Routing and lifetime code also lives in
the other groups, so this number alone cannot predict the final host size.

At `b0aa5548` the remaining count was 53,275 application lines in 492 files,
a reduction of 891 lines since `f3839b32`. The report shows two measures
of physical ownership to make the effect of Core's size visible.

| Scope | Application lines in packages | All application lines in scope | Share |
| --- | ---: | ---: | ---: |
| All registered packages and host | 60,119 | 113,394 | 53.0% |
| Excluding Core and Generators from both counts | 8,020 | 61,295 | 13.1% |

The second row includes Composition, Lexicon, Print, References and Zotero.
Both rows leave the same 53,275 lines in integration. Moving a feature out
of Core into a separate package can increase the second percentage while
the host size stays constant. Track the remaining line count alongside
the separate acceptance criteria of each feature.

This breakdown includes optional desktop adapters that still ship from the
host project. Each linked source counts once. When a folder moves to a
registered package, its lines leave this breakdown. Test and tool sources
appear separately in the ownership table. The reduced-edition measurement
below uses MSBuild to answer a different question about omission at build time.

### Findings registry extraction (#602)

The eighth package, `BookProof.Module.Findings`, owns run identity,
publication, resolution, counts over published findings, navigation and
action eligibility. Desktop and SingleView reference it directly. Core
retains the validators used by save and export, the book revision check
and the severity counter shared with validation. The host still owns the
Problems table and coordinates the remaining desktop providers.

A registry-only edit changes just the Findings package and its tests.
The matrix waits for Core and Composition before Findings. The package
implements the composition contract (#645) and registers its own
workspace registry and analysis worker. Desktop and SingleView select
the same descriptor through the generated manifest. The six
registry cases moved from Core to the package test executable, which
also rejects a resolution request containing only superseded IDs.
The executable carries the original HTML and revision EPUB fixtures
with it. Run it with `dotnet run -c Release --project tests/BookProof.Findings.Tests`.

Relative to `3ce6c49e`, Core dropped from 51,974 to 51,580 nonblank
production C# lines and from 22,392 to 22,046 test lines. This extraction
moves ownership between packages. A separate count for the application
host remains necessary to track the UI migration.

### Revision accessibility audit (#602)

Findings captures the live revision in one spine traversal. It looks up
open drafts by path, skips invalid drafts and records the number skipped
on the published snapshot. Auxiliary documents stay outside this audit.
The existing Core check receives immutable text and package metadata.
Publication checks the session again after notifying subscribers, since
a listener can withdraw or replace a result during notification.

The dialog returns the selected registry row with its run and ordinal.
Review, the dialog and the status bar share counts and the localized
omission warning. An empty partial audit no longer claims that the book
has no findings. The window still owns focus and source selection.

Against `906011c3`, affected desktop production files drop from 7,421 to
7,251 syntax tokens and from 705 to 700 code lines. Including Findings,
the change takes 8,395 tokens to 8,658 and 811 code lines to 860. The
95th percentile falls from 30 to 29 tokens per line. Only the Findings
package changes version.

### Validation refresh after publication (#470, #602)

Findings rechecks the exact published snapshot, committed input and
analysis result after notifying subscribers. If a subscriber replaces
an empty result with a new finding, the older refresh cannot update the
ribbon, report or Problems table. An inspection failure for the current
input is still shown. The next refresh retries the inspector.

Compared with `f1e5a250`, the affected production file grows from 237
syntax tokens to 317 and from 27 code lines to 33. The 95th percentile
falls from 28 to 24 tokens per line. Only Findings changes version.

### Tracking the split in each build

Run `node .github/actions/verification-summary/ownership.cjs` to reproduce the Actions
preparation summary. When registering an application package, add its ID
to the corresponding `functional_owners` entry in `build/modules.json`.
The list follows section 5. Several producers can serve one owner. The
first tracked nonblank C# source under a registered production project
counts that owner once. Platform heads, the generator and tests contribute
no additional owners. The mapping is outside the package build inputs.

When a producer or dependency changes, regenerate the Actions jobs with
`node scripts/module-matrix.cjs --write` and stage the workflow
alongside the registry. Before pushing, run both preparation checks and
the matrix tests together. A valid plan alone can still leave a producer
out of the workflow, as happened with Navigation in run 1328.

```sh
node scripts/module-matrix.cjs &&
node scripts/module-plan.cjs &&
node --test .github/actions/verification-summary/module-*.test.cjs
```

The preparation summary lists the areas and layouts that still lack
packaged application code, in inventory order. The two counts are
independent. For example, at `94827677` all 12 workspace layouts have
packages, including Reading. The reader and its annotations still lack
a functional package. Nine of 21 functional areas have at least one
producer with application code. Automation contributes both a workspace
and a separate participant for editing and running plans.

At that commit, 23 packages own 63,533 of 115,979 nonblank C# application
lines (54.8%). Outside Core and Generators the ratio is 11,732 of 64,178
(18.3%). Integration still owns 52,446 lines including 24,696 in
StudioWindow. The counts include partial extractions. An area leaves the
missing list on its first qualifying source file and remains subject to
the feature and edition acceptance criteria in its issue.

At `4d75c60f`, seven of 21 owners (33.3%) have packaged code. This includes
the Print engine while its workspace still lives in Studio. The eight
packages including the generator contain 60,922 of 113,888 nonblank C#
lines under `src`. Integration contains the other 52,966 lines (46.5%),
including 25,535 in StudioWindow. Excluding Core and Generators, packages
account for 9,186 of 62,152 lines (14.8%). Compare all three measures as
features move out of the host. Use the owning issues for acceptance and
the verified composition for evidence of the tested package versions.

### StudioWindow and the remaining host at `367149f9`

The preparation summary breaks down the StudioWindow files already included
in the Studio row. It counts `StudioWindow.cs` and `StudioWindow.*.cs` under
`src/BookProof.App/Studio/` by their first subfolder. Nested files and linked
sources count once. A folder leaves this table when a registered module
takes ownership. The percentages use the remaining host source as their
denominator. Folder names describe where the code lives today.

| Measurement | Nonblank C# lines |
| --- | ---: |
| Seven registered packages | 60,565 of 113,656 (53.3%) |
| Packages outside Core and Generators | 8,435 of 61,526 (13.7%) |
| Application code still in integration | 53,091 |
| StudioWindow subset of integration | 25,629 (48.3%) |
| Editing and Documents subset of StudioWindow | 9,004 |
| Shell and Ribbon subset of StudioWindow | 6,415 |
| Desktop root, Startup and platform heads | 1,469 |

The desktop Compile items at this revision cover 52,584 lines in 482
files. Disabling Lexicon and References also disables Zotero and removes
2,699 lines in 40 files. The resulting desktop and the nine platform
files together contain 50,392 lines. Startup, dependency wiring, platform
entry points and shared UI still span several folders. A final host size
depends on which of those responsibilities move into modules.

### Application composition at `a02f07b4`

The seven producers include the build-time generator. Excluding platform
heads, six of the 21 functional owners in section 5 (29%) have code in
a separate project (Core, contracts, Print, Lexicon, References and
Zotero). This counts partial extractions. Each issue tracks the
remaining dependencies, packaged tests and integration checks.

| C# scope | Files | Nonblank lines |
| --- | ---: | ---: |
| Tracked C# under `src`, including the build-time generator | 1,018 | 113,091 |
| Desktop host, full edition | 492 | 53,750 |
| Desktop files omitted with Lexicon and References off, including Zotero | 49 | 3,612 |
| Desktop host with those features off | 443 | 50,138 |
| SingleView and the Android, iOS and browser heads | 9 | 507 |
| Remaining desktop host and heads | 452 | 50,645 |
| Of those, files directly under the desktop project, Startup and the heads | 22 | 1,515 |

The **44.8%** still compiled by the reduced host and heads includes 24,801
lines under Studio and 8,667 under Dialogs. Much of that work belongs to
the planned shell, document surfaces and feature modules. The last row is
a reference point for startup and platform code. It excludes composition,
routing and lifecycle work still mixed with feature code. Neither measure
is a target for the final host.

To reproduce the desktop sets, run
`dotnet msbuild src/BookProof.App -nologo -getItem:Compile` with the defaults
and then with
`-p:BookProofIncludeLexicon=false -p:BookProofIncludeReferences=false`.
Count distinct tracked source paths once, excluding `obj`, generated output
and tests. Count lines containing a non-whitespace character, including
comments. The reduced edition omits Zotero with References. Do not subtract
Zotero a second time or add linked desktop files again for SingleView.

### Edition registration (#645)

Desktop and SingleView import the same `Startup/StudioModules.targets`.
To contribute a startup registration, put the fully qualified type in
`StudioModule` on the feature's existing `BookProofModuleReference`.
The feature import controls its package, resources, implementation and
registration together. Libraries without a startup role omit the metadata.

MSBuild writes typed constructor calls under the current target framework's
intermediate directory. The compiler checks the constructors and the
`IBookProofModule` contract. The runtime still validates descriptors and
orders dependencies before registering services. The command matrix reads
the full edition's imports without running a build. The packaging check
compares that list with both compiled manifests and switches editions
in place to catch stale registrations.

### Ribbon contributions (#647)

Workspace descriptors choose tabs by their existing identities. A feature
can register a group once for a tab offered by several layouts. The current
editor supplies the controls, so all placements use its command router,
availability and selection. Stored workspace layouts keep the same tab IDs.

A workspace can register a `WorkspaceRibbonFactory` alongside its
descriptor. Studio binds the shared caption lookup when composing the
registered pages. The page and its groups resolve captions when rendered.
Publishing owns its Publication, Preflight and Export groups. Automation
owns Plan and Run. Reading contributes two pages and Print contributes
five through the same factory contract. Compare contributes six groups
on one page. Omitting a workspace removes all its pages. The shared
commands remain available on other surfaces and the missing workspace command
explains the omission.

Reading owns navigation, chapters, typography, flow and source pages.
Annotations owns text marks, drawing tools, colors, margins and review.
A `RibbonField` identifies a live editor control such as the reading
scale or annotation margin width. Studio binds it to the current window.
A `RibbonCheckBox` uses the existing command's checked state. Lexicon
adds its own Dictionary group to the Reading page with a
`RibbonSection` (#440), so the page has no such group when Lexicon is
absent and Reading has no dependency on Lexicon. A `RibbonValueList`
shows the choices of an `IStudioChoiceCommand`, here the languages of
the imported dictionaries.

Print supplies one `RibbonPage<PrintRibbonLayout>` for each setting group.
The page carries the layout the inspector follows. Each visual group
preserves the large actions and compact rows defined in PrintModel.
Studio passes each `RibbonControl<PrintRibbonPlacement>` to PrintSetup.
Its per-window `PrintRibbonView` selects a field or button, applies the accessible
name and explains disabled commands and settings the engine ignores.
The host supplies button factories, placement tracking and shortcut text.
The workspace package requires neither Avalonia nor the print engine.
Omitting it removes the five pages and leaves the command router intact.

Compare supplies Sources, Comparison, Typography, Changes, Review and
Batch. Its eight menus use `RibbonChoiceMenu` to describe command IDs,
labels and icons. Studio reads the command state on every opening,
including both independent checkboxes in the compact Sources selector.
It binds the comparison options and change position to the current window.
An extension at order 15 appears between Sources and Comparison.

An independent feature can register a `RibbonSection` from Ribbon.Contracts
directly. Its factory supplies an immutable group of `RibbonButton`,
`RibbonColumn` and `RibbonRow` items in the current language. It never
holds a reference to a window. Custom placements use the same button
renderer after checking for unresolved IDs. The matrix recognizes
a button target by its literal ID or a qualified command constant.

The default Edit package contributes Home, Styles, Design and Insert
through nineteen ordered sections (#647, #355). The separate Styles
workspace can be omitted without removing those pages from Edit or custom
layouts. The shell binds ten live fields and galleries to the current
editor. Ribbon.Contracts supplies the shared caption helpers and a split
button with a primary command and ordered secondary actions. The command
router still resolves each ID. Inserting a Home group at order 25 puts
it between Font and Paragraph.

The shared Ribbon package contributes the References page and the Table,
Image, Footnote, Link and Source context tabs in both hosts. Their sixteen
groups live outside the desktop and the optional citation and Zotero tools.
The two Source toggles share stable IDs with the host command router.
The package resolves captions at render time and never retains an editor.
Turning off References still leaves notes, navigation and captions available.

A group ID must be nonblank and unique within its tab. Lower placement
numbers come first, then IDs in ordinal order. The remaining built-in
controls precede the registered groups during migration. The numeric priority for reducing
groups on a narrow screen remains independent of placement.

A `RibbonPage` registers the title and header placement of a complete
tab. Home (10), Styles (20), Design (30), Insert (40), References (50),
the five Print pages (80), Compare (100), Reading (120),
Annotations (130), Publishing (140) and Automation (150) use this contract.
Host-specific pages keep their original order at intervals of ten. At equal placements the
host-specific pages come first, followed by registrations in stable ID
order. A tab can have only one title registration. Contextual and retired
IDs cannot replace ordinary pages. An absent or empty page is omitted.
If a layout's initial page is unavailable, Studio opens View and leaves
the layout definition intact.

Each context tab has one registration. The order is its placement number
followed by its stable tab ID. A selection can match several tabs at once.
Tabs with no groups stay hidden. Removing a selected context restores the
workspace's first tab. The References tab retains the localized disabled
actions that explain an omitted provider, including Zotero.

### Header layout picker (#647)

The Ribbon package owns the ordered seven built-in layout choices, their
preview geometry, title keys and command IDs. The header resolves one
title in the active UI language. Opening the picker resolves all seven.
The same choices reserve the built-in names when a layout is saved.

Edit restores the project's editing arrangement. Comparison follows the
source layout independently of that arrangement. Reset falls back to
Compare if Edit lost the revision or three-way comparison lost a required
source. Studio supplies source availability and keeps command execution,
the layout slots, focus and view changes in the current session.

### Application menu and Settings (#647)

A feature can register an `ApplicationMenuSection` or add a `MenuPlacement`
to an existing section. Use `ApplicationMenuLayout.Settings` as the parent
to contribute a preference command. The menu and the Settings submenu use
the existing command catalog and router for handlers and availability.

Section IDs are ordinal and unique. Command IDs are unique per section.
Ordering uses placement number and then ID, even when translations are
identical. Commands missing from the edition and placements without a
parent section stay out of the menu. A section without visible commands
and a Settings submenu without choices are omitted. A command that is
installed but unavailable in the current editor keeps its normal reason.

### Portable presentation contracts (#647)

A module can contribute a panel or status field by
referencing `BookProof.Module.Ribbon`. The package provides the typed
descriptors, ordering and conflict checks without referencing Avalonia,
the application assembly or a workspace implementation. It depends on
Core and Ribbon.Contracts. Workspace pages and book search providers
use the portable types in Ribbon.Contracts. Ribbon forwards the six
original search types for callers compiled before the move. The desktop
host supplies translated messages, controls, session services and the
action router.

`PlaceSearchProviders.FindAsync` streams completed groups in order. The
consumer keeps earlier groups if a later provider fails. Cancellation
applies before and after each call and between matches in a group. The
host controls the per-group limit and maps returned locations to editors.

### Search Everywhere contributions (#647)

The shell owns All, Actions and command execution. Each place category
has at most one `PlaceSearchProvider` in the current session. The palette
orders installed providers by category, skips absent categories and can
run with Actions alone. It refuses duplicate and reserved categories.

Each provider receives the editing session, request, group limit and
cancellation token. The shell checks cancellation between providers.
Navigation offers Text and Changes independently to hosts that have a
search worker or a comparison. Studio supplies those services and the
same localized labels it uses in Find. A host that needs only Structure
and Files can still omit both services.

Text rejects results from a replaced book before publication. Each hit
retains its searched books and checks the target resource again before
the shell opens a buffer (#223). Changes checks the books, comparison
options and exact comparison instance. An old result cannot clear the
filter or select a row in a later comparison with the same fingerprint.

`BookProof.Module.Navigation` supplies Structure and Files to both Studio
hosts. It references Composition, Core and Ribbon.Contracts. It can run
without an editor or a workspace package. A provider can attach a
`CanOpen` check to a result. The host calls it on the dispatcher before
changing focus or selection. A resource must still belong to the same
book on the same side. A heading, ID or page marker additionally needs
the exact source that produced its offset. Editing a paragraph leaves
the file result usable and invalidates the old outline locations.

Find and Structure use the same source capture. It reads drafts on the
owning thread, keeps invalid drafts available to raw search, and skips
them for rendered search. Outline matching runs on immutable inputs
without copying a book's image and font resources. The host still owns
the rendered search queue, result presentation and editing operations.

The shell opens the palette, runs commands and supplies the installed
provider stream. Navigation owns the document query and the lifetime
of its results. A provider failure preserves completed groups only in
the originating session. Find and Search Everywhere both resolve a
comparison row again after moving focus to Changes. Only Search
Everywhere can clear the Changes text filter to reveal a hidden row.
The editor supplies replacement preview and undo independently, so a
read-only host can navigate without installing an editor. See #684
for the remaining indexing and cross-workspace history checks.

Against `90fc174f`, the affected host files fall from 3,087 to 2,021
syntax tokens and 366 to 247 code lines. Their 95th percentile falls
from 28 to 27 tokens per line. Across the changed production files,
including the new providers, the totals rise from 3,607 to 4,138 tokens
and 427 to 497 code lines. The 95th percentile drops from 27 to 26.
The contract change affects nine packages. A subsequent edit confined
to the Navigation provider or its tests changes only Navigation.

Moving Text and Changes from the host at `4b9587ed` reduces the affected
host files from 3,361 to 3,110 syntax tokens and from 430 to 409 code
lines. The 95th percentile drops from 26 to 25 tokens per line. Across
all affected production files, the totals rise from 4,022 to 4,294
tokens and 505 to 541 code lines with the new validity checks. The 95th
percentile stays at 25. Only Navigation changes package version.

### Status fields (#647)

A feature registers a stable field ID, position, order, style class and a
function of the current document context. The shell places each field
before the transient message or before the document position. Within a
position, order ties use ordinal field IDs. Empty IDs, duplicate IDs and
unknown positions fail during composition.

The display function receives a snapshot of review counts and language.
Returning null or empty text hides both the field and its separator.
The Full edition keeps the existing review and language IDs. Removing a
provider removes its controls without reserving space in the status bar.

### Zotero connection dialogs (#659, #384, #385, #603)

The provider pairs desktop status with recovery advice. Its web prompt
validates input, offers protected storage only when available and
reports the result of the current submission. Editing clears a previous
refusal without contacting the API. A second submission cannot start
during a check. A late response cannot accept a closed dialog. The
adapter owns the masked field, the window and the cancellation token.
The prompt retains no key in its fields.

Against `81a5919d`, the two host dialogs shrink from 1,161 syntax tokens
and 179 code lines to 952 and 146. Including the changed provider files
gives 1,309 to 1,481 tokens and 198 to 229 code lines. Both measurements
keep the 95th percentile at 17 tokens per line, with no lines over the
limit. The application scope report counts nonblank lines, including
comments, and records 36 fewer lines outside packages.

### Optional Zotero bindings (#659, #646, #385, #603)

The installed provider binds all five actions through the References
registration delegate. Only browsing the library needs an open revision.
The provider checks for a readable source first. Connection management
continues to work without a book. Each query reads the current state.
Native dialogs and source selection remain with the desktop adapter.

The catalog retains its five stable identities when an edition omits
the provider. The command matrix requires both feature imports, the
startup hooks, the exact delegate and the individual registered keys.

Against `4960908d`, the desktop adapter goes from 626 syntax tokens and
86 code lines to 579 and 81. Its 95th percentile drops from 22 to 20
tokens per line. Including the provider gives 855 to 962 tokens and
115 to 124 lines, with the 95th percentile unchanged at 22. Neither
file has lines over the limit. The five bindings bring the count of
catalog commands handled entirely by packages to 296 of 372.

### Reading navigation and annotation display (#646, #441, #438)

Reading owns seven navigation and preference commands plus seven display
commands. It chooses spine targets, reports boundaries and checks that a
delayed open still belongs to the active book before scrolling. Native
scrolling and reading preferences stay in the adapter. The display
session shares margin changes between direct fields and the palette.
Selecting a value already in effect, including a width at its limit,
preserves the project version. Only the four swatches understood by
persistence register handlers. Exact registrations replace the old
dynamic margin loop and unrestricted color prefix (#632).

Column reflow (#434) can put different paragraphs at the same height.
The native panel retains the restored block and fraction until the
reader scrolls, so the next scale change follows that block. After a
scroll, zoom and resize both use the first visible item in reading
order even if a later column starts higher on the page.

Against `74a74bc4` the affected desktop files go from 16,052 syntax
tokens and 1,704 code lines to 15,754 and 1,686. Including Reading gives
16,856 to 17,881 tokens and 1,789 to 1,911 lines. Both measurements
keep the 95th percentile at 27 tokens per line and 15 lines above the
limit.

### Style library and selection commands (#646, #471, #632)

Formatting registers the fifteen style library handlers and the two
selection handlers at window startup, together with the six per-style
command namespaces. The module states the three conditions: a revision
for the library, no file write in progress for export, and a writable
revision paragraph for applying a style, updating it from the selection
or creating one from it. It keeps the two refresh groups apart, so the
library follows the session and the selection commands follow the caret.
The gallery selection stays in the editor, which supplies it when a
command without a style ID runs. The editor keeps the dialogs, the
per-style palette entries and the edits.

### Links and images (#646, #471, #632)

RichContent registers the link, the cross-reference and the three image
handlers in the shared editing group. Image alignment reports the editing
state before the missing image context, and removal before the missing
image object, as the host did. Remove image has no palette entry and is
reached only from the Image ribbon, so its exact binding is what keeps
that button working. The editor keeps the dialogs and the edits.

### Package metadata, cover and manifest (#646, #471, #632)

EpubStructure registers the three package commands in the session refresh
group and now owns their rule: an editable EPUB revision first, then no
pending draft of the package document. The module reads the session and
resolves both refusals in the current language. The host handlers and the
structure overview ask the module for the same answer, so the rule has
one owner. The editor keeps the three dialogs and the transactions.

### Contents, page list and structure overview (#646, #471, #632)

EpubStructure registers the table of contents editor, its generation, the
page list and the structure overview once at window startup. The first
three depend on the navigation document. The overview only needs a
revision since the docked Structure pane replaced its dialog (#463). The
host still computes both reasons, because the handlers recheck them and
metadata registers with the session group; those three metadata commands
remain in the host.

### Page markers, breaks and anchors (#646, #471, #632)

RichContent registers the five handlers for page markers, the thematic
break and the anchor once at window startup. All five need an editable
content position. The marker taken from the scan also needs a loaded PDF;
the module orders that refusal after the editing state and resolves its
text in the current language. The editor keeps the marker dialog, the
label proposals and the edits.

### Notes and index commands (#646, #471, #632)

RichContent registers the six footnote, endnote and index handlers once at
window startup. The module states which condition each command depends on:
renumbering needs a writable revision, the four writing commands need an
editable content position, and removal needs the caret in a footnote
before it reports the editing state. The editor keeps the dialogs, the
footnote catalog and the edits. The six catalog entries stay at their
original palette positions with the same refresh policy.

### Inline formatting and the format painter (#646, #471, #632)

Formatting registers the six inline toggles, Clear formatting and the two
format painter commands as nine exact handlers in the shared editing group.
The module maps each toggle to its `InlineFormat` and owns the order of the
refusals: editing state, then a selected range, and for Apply a captured
format before either. It also declares the three keyboard shortcuts.
The editor still inspects the native selection, holds the captured format,
checks the profile for superscript and subscript, and applies the edit.
Other host commands keep using the same range check for their own handlers.

The catalog takes the four tables at their original palette positions.
The matrix test that guarded the old local ID spread from f2f414a9 keeps
that spread as a fixture and gains an exact-binding test for the module.

Against `7387c0ee` the application sources go from 1,240,288 syntax tokens
and 110,405 code lines to 1,240,826 and 110,455, including the new module
file. The 95th percentile stays at 26 tokens per line. Local verification
covered the Release build, the Formatting package suite and the CI checks.

### Typography and explicit characters (#646, #471, #632)

Formatting registers the eight searchable commands and three exact
case menu choices. The case options resolve their labels on invocation.
Only the editor knows how to inspect a native selection, resume focus
and present previews. The module uses that selection to distinguish
case conversion from explicit insertion. A selected range previously
enabled a nonbreaking space or soft hyphen before Core refused it.
Both surfaces now expose Core's localized single-caret reason up front.
Inserting a symbol or dash still supports replacing selected text.

Against `a6c84290` the affected desktop files go from 10,373 syntax
tokens and 1,002 code lines to 10,172 and 990. Including Formatting
gives 10,839 tokens and 1,048 lines. Both 95th percentiles stay at 27
tokens per line with two lines above the limit before and after.

### Offline reference and citation handlers (#646, #659, #394)

References registers thirteen commands through the exact registration
method of the shared router. The package takes a delegate so the offline
library continues to depend only on Core at runtime. The host supplies
native editor and PDF readiness, the existing dialogs and the localized
reasons it shares with other modules. The optional Zotero provider keeps
its own registrations between the two offline groups. The declaration
table stays available to editions that omit these assemblies so they
can explain unavailable tools in existing workspaces.

Refresh previously relied on an already opened buffer to identify the
read-only Original. The active source now determines editability even
before its first buffer is created. Bibliography insertion still checks
the caret and reading order only for in-document placement. A project
with only a generated bibliography can refresh without linked citations.

Against `ea2339f9` the affected desktop files go from 3,517 syntax tokens
and 404 code lines to 3,094 and 373. Including References gives 3,959
tokens and 451 lines. Both 95th percentiles stay at 28 tokens per line
with one line above the limit before and after.

### Pending drafts and active history (#646, #471, #632, TD-84)

Shell owns the six commands for pending changes, apply, discard, undo
and redo in the session refresh group. The host supplies selection and
native dialogs. Core still owns the draft and committed histories. The
exact Apply owner check from 2019c944 now requires Shell and rejects an
unconnected session group, even if the file picker is registered.

The PDF keeps the last book path for return navigation. Discard used
that path even with PDF focus. Discard and draft history now use the
same active writable book rule. Discard also respects ongoing writes.
The GUI exercises PDF focus with a real draft and reactivates the book
before discarding. The module checks refresh completion, invalid drafts
and the original shortcuts.

Against `2d81ba33` the affected desktop files go from 12,152 syntax
tokens and 1,404 code lines to 11,954 and 1,381. Including Shell
gives 12,744 to 13,410 tokens and 1,470 to 1,535 lines. Both 95th
percentiles stay at 23 tokens per line with five lines above the
limit before and after.

### Source suggestions, stylesheet navigation and language (#646, #407, #176, TD-80)

SourceEditing registers manual completion, completion while typing and
opening the first stylesheet. It owns their vocabulary and editor checks,
preference changes, localized feedback and the source-only command key.
The desktop translates Spacebar to the native Space key and owns the
popup, document switch and focus. The ribbon keeps its existing target.

A keystroke could still open a popup after switching to manual completion.
The session cancels the specific typing ticket on that switch or disposal.
A newer manual request and an ongoing import keep their own tickets.
The GUI checks the old typing delay, draft, caret and shortcut. The package
checks live CSS removal and editor access without creating buffers.

The same package owns document and element language, the menu entry
and language detection. Checking availability used to open the chapter.
It now inspects the current draft if one exists. A Design selection must
match the active path and revision. Native selection, dialogs and draft
updates remain in the host. Code and Split share the existing active
subview check with the content commands.

Against `c67d7890` the affected desktop files go from 8,778 syntax
tokens and 814 code lines to 8,468 and 779. Including SourceEditing
gives 10,283 to 11,059 tokens and 964 to 1,044 lines. Both 95th
percentiles stay at 27 tokens per line with four lines above the
limit before and after.

### Project and source files, write availability and reports (#646, #471, #632)

Shell owns eleven palette commands and the two additional report formats.
The active window supplies the file picker, storage adapter, committed
validation and navigation to an error. The source side is explicit. The
project picker still asks before replacing an open project. FileWriteState
remains per window so a project switch does not lose an outstanding save.

Before this change the availability rules skipped dictionary export
(fdbeb901). With a valid pending draft, all of Apply, Save and Export were
available while that write was in progress. A nonempty write kind now
always returns a localized busy message, retaining the specific messages
for project, revision, report and style library writes. Both the package
and GUI tests cover the busy interval and release without committing the
draft. The original GUI cases use the same policy with the host localizer.
The 2019c944 matrix case still rejects unrelated callbacks. Its exact Save
handler now lives in Shell. Apply retains its separate session registration.

The failed-validation export case exposed a regression in b9ec5fc8.
When the profile has no allowed element set, refreshing the two list
commands now refuses their required tags. Validation can report the
invalid profile and keep export blocked without claiming a write.

Against `168de620` the affected desktop files go from 24,365 syntax
tokens and 2,812 code lines to 23,559 and 2,720. Including Shell gives
25,273 tokens and 2,905 lines. Both 95th percentiles stay at 25 tokens
per line with eight lines above the limit before and after.

### Panel focus and workspace controls (#646, #471, #632)

Shell supplies seven focus commands in their original two palette groups.
A malformed target or an additional, initially hidden tool cannot acquire
a focus handler from a prefix. The 31a8580e checks now read the declarations
from Shell. They retain both palette slots and all negative binding cases.
Startup must also reach the panel adapter through the workspace commands.

The seven workspace controls include automatic layout, manual docking,
Inspector hiding, column balance and keyboard focus, ribbon collapse and
outline refresh. Automatic layout clears the current workspace pins and
manual Inspector hiding before reflow. Column commands require a live
divider. The host adapts the platform modifier for Find and ribbon
collapse, keeps F5 specific to the explorer and awaits docking changes.
Shell has no dependency on Avalonia or a particular workspace layout.

Against `eb0e041a` the affected desktop files go from 10,263 syntax tokens
and 1,079 code lines to 9,951 and 1,035. Including Shell gives 10,816
tokens and 1,128 lines. Both 95th percentiles move from 24 to 25 tokens
per line. The same four lines exceed the limit before and after.

### XHTML, stylesheet formatting and source tag edits (#646, #277, TD-84)

SourceEditing owns seven palette commands and the three scope choices.
Formatting and cleanup can open an XHTML draft on demand. A stylesheet
accepts formatting only when the writable Revision buffer is already
open. Looking up command availability never opens a buffer. A tag edit
requires an active Code or Split editor. Completion shares the editor
check but remains available while typing incomplete markup.

The module supplies the operation and both ends of the resulting range
(464488f1). Studio checks the live selection and validation profile after
the tag dialog and applies a single native edit. The scope checks still
use the active content selection. The scoped preview (46064a95), draft
version checks, native Undo and navigation belong to the host. The
matrix verifies the separate transform and navigation registrations on
the same startup path, including missing handlers and prefix mutations.

Against `4bb159f7` the affected desktop files go from 10,113 syntax tokens
and 924 code lines to 9,816 and 899. The 95th percentile stays at 28
tokens per line. Including SourceEditing gives 10,673 tokens and 988
lines before, 11,321 and 1,049 after. The combined 95th percentile falls
from 28 to 27. Both measurements retain four lines above the limit.

### Flow, scope, page breaks and editing guides (#646, #471, TD-84)

DocumentSurfaces owns ten palette entries and the three view toggles for
direct formatting, OCR differences and block boundaries. Continuous and
Pages, the page-break style and ruler refresh the layout. Block boundaries,
whitespace and formatting marks repaint existing surfaces in place.
The window still captures synchronized reading positions before changing
the book scope. Compare stays on whole books. PDF focus takes precedence
over editor mode when explaining why presentation choices are disabled.

The page-break handlers now bind three exact IDs. The separate display
table only supplies the checked state and display style for each ID.
The original tuple projection from f2f414a9 remains a parser fixture:
projecting Display instead of Id must still lose all three registrations.
The command matrix also checks each live binding and the startup call
independently of the editor preferences on the same router.

Against `90bef42e` the affected host files go from 8,771 syntax tokens
and 828 code lines to 8,099 and 756. Including DocumentSurfaces gives
9,262 tokens and 870 lines. Both 95th percentiles move from 27 to 28
tokens per line. One line is above the density limit before and after.

### Editor choice and document view settings (#646, #345, #619, TD-84)

DocumentSurfaces owns Code, Split, Design, Word Wrap, the source and
document view dialogs' choices and Reset. The ribbon retains the Source
toggle placement. The window supplies editor controls, PDF focus, reading
capture, dialog presentation and the final refresh. Only Code and Split
with an open text editor can toggle wrap. All three editor choices retain
the same PDF refusal in command search, enabled state and execution.

The initiating session, workspace, book, side and active path are checked
after a dialog returns. A delayed choice cannot change the next document's
paper, zoom or split arrangement. A delayed refresh cannot announce a
change in a different view. Source settings are normalized per resource.
Paper settings and zoom apply to one book side. Reset does not alter the
other side, the PDF or the project drafts.

Against `78f5cc7b` the affected host files go from 13,295 syntax tokens
and 1,096 code lines to 12,586 and 1,025. Including DocumentSurfaces gives
14,623 tokens and 1,245 lines. The host 95th percentile rises from 29 to
30 tokens per line. The combined percentile stays at 29 with one line
above the density limit before and after.

### Proofing corrections and confirmation scope (#646, #464)

Proofing registers the three replacement actions, both ignore actions
and text exclusions. Exclusion needs a revision selection. Corrections
and ignores need a selected finding and the corresponding permission
from Findings. Accept Listed can run without a selected row if the pane
is editable and the filtered list has suggestions.

An alternative belongs to the exact finding in one view. Replace All
matches the category, OCR artifact, language, word and offered replacement,
and keeps each occurrence's casing. Both batch dialogs capture the listed
suggestions before opening. After confirmation the host checks that the
queue and pane still permit the edit and that the visible suggestions
still match that snapshot. A changed list cannot authorize an edit to
hidden text. The existing transaction still applies the checked subset
as a single undoable change.

Against `36073575` the affected host files go from 10,697 syntax tokens
and 914 code lines to 10,418 and 906. Including Proofing gives 12,439
tokens and 1,143 lines. The combined 95th percentile drops from 27 to 26
tokens per line with two above the density limit before and after.

### Proofing checks and chapter scans (#646, #285, #286, #287, #602)

Proofing registers Check, the three individual language and typography
checks, OCR and scoped ligature cleanup. A single-provider check changes
only the settings of that run. It preserves the project's checkboxes for
the next combined run. OCR requires an enabled provider. All six actions
reject invalid revision drafts and check the selected scope again at use.

Full scans, live checks, OCR previews and recounts after a replacement use
the same chapter snapshot. An exclusion must match the path, source
fingerprint and finding range. The package preserves reading order and
checks cancellation again after the last progress callback. The host
still supplies dictionaries, captures drafts and selection, presents
dialogs and admits only current results to the findings registry.

Against `4daf1287` the affected host files go from 11,820 syntax tokens
and 1,028 code lines to 11,074 and 971. Including Proofing gives 12,892
tokens and 1,198 lines. The combined 95th percentile stays at 27 tokens
per line. Lines above the density limit drop from two to one.

### Built-in layouts and work modes (#646, #647, #357)

Shell owns the three preset commands, Save, Reset, Edit, Compare and the two
source arrangements. The ribbon keeps the gallery rows and the fallback
layout choice. The same availability rules apply to preset commands and
the host's named and custom layouts. Save records the current slot and
marks the project changed. Reset displays the default without replacing a
saved preset. Both source arrangements restore the original reference.

The mode command and the workspace picker use the same request for a
missing original. Replacing the revision or retiring the view while that
request is open cannot trigger a comparison or publish a cancellation in
the new session. The window still captures reading positions and presents
the file chooser. Its deferred layout restoration checks the session
again before restoring panels, docking or the ribbon.

Against `f341fae6` the affected host files go from 10,644 syntax tokens
and 1,084 code lines to 10,394 and 1,067. Including Shell gives 11,860
tokens and 1,248 lines. The combined 95th percentile drops from 24 to 23
tokens per line with four above the density limit before and after.

### Comparison tools and export (#646, #648)

Source comparison reads committed XHTML and CSS on a worker thread.
Review checks that the active session and its version still match
before asking the window to show a result. Change classification also
requires a current comparison. The host owns the evidence dialog,
cancellation and navigation after the user picks a source.

Review snapshots the report and its decisions before the user chooses
a destination. The host checks the snapshot again before writing.
A changed session, comparison or project version invalidates it.
File protection and storage stay in the host.

Uniform typography requires two books in Compare. A delayed dialog result
can apply only to the same books, session and original settings. The
host still captures reading positions before refreshing the display.

Against `c405267d` the affected host files go from 11,478 syntax tokens
and 1,283 code lines to 11,102 and 1,250. Including Review gives 12,048
tokens and 1,361 lines. The 95th percentile stays at 23 tokens per line
with one above the density limit before and after.

### Visible change navigation (#646, #321, #322, #367)

Review registers six palette commands and the existing First and Last
ribbon commands. Grouping changes the workspace order. Previous and
Next retain Alt+Up and Alt+Down. With no selection, Previous starts
at the end and Next at the beginning. First and Last always select
their own endpoints.

Skipping uses the same queue cursor as a correction. It captures the
visible order before the decision and selects the next surviving change
after filtering. This prevents advancing twice when the skipped change
leaves the pending queue. A skip sets the workspace state before the
session notifies subscribers. Toggling Reviewed or marking a change
unresolved clears its skipped state before that same notification.

The host scrolls the selection into view and awaits the selected change.
It translates status and refreshes every command in the registered group.

Against `88909014` the affected host files go from 9,320 syntax tokens
and 870 code lines to 8,648 and 803. Including Review gives 10,081 to
10,594 tokens and 957 to 1,025 lines. The 95th percentile holds at 26
tokens per line with one above the density limit before and after.

### Comparison settings (#646, #319, #471)

Review registers seven actions for text scope, normalization and
granularity. They require both books, even when the view shows only one.
The module changes one setting at a time and asks the host to refresh
the comparison. It keeps drafts separate from the committed inputs.
If the user switches books or changes settings while refresh is pending,
the earlier action cannot publish a stale status message.

The menu and ribbon use the same checked states as the commands.
The host owns the translated descriptions, indicators and status display.
The command matrix checks each individual binding and its registration
path from startup through the shared router.

Against `24f65c0d` the affected host files go from 8,200 syntax tokens
and 734 code lines to 7,852 and 670. Including Review gives 8,934 to
9,308 tokens and 819 to 853 lines. The 95th percentile remains at 26
tokens per line in the host and 25 overall with no lines above the limit.

### Change decisions and batch approval (#646, #323, #324)

Review registers six catalog actions and preserves the existing
`batch-whole-book` invocation outside the palette. Invalid draft text
blocks Restore and Apply. Accept can still record a decision. The module
limits selected changes to visible entries in queue order and checks a
pending correction before preparing a batch.

An approval belongs to its session, comparison, edit version, filter and
query. Before committing it, Review also checks the current targets. A
skipped item can leave the pending queue without changing the filter name.
The old approval cannot accept that item. File approvals compare only the
chosen file's visible changes. The explicit whole-book action still works
with an empty filtered list. Projects owns the transaction and its undo step.

The host reads controls, presents the confirmation dialog and restores
focus and navigation after an action. Review and Synchronization share
the Compare functional area and each depends on Composition and Core.
Neither package requires a rebuild when only the other changes.

Against `4a1b5c26` the affected desktop files go from 9,649 syntax tokens
and 896 code lines to 9,150 and 853. Including the new package gives 10,476
tokens and 991 lines. The 95th percentile stays at 26 tokens per line
with one line above the density limit before and after.

### Cross-source synchronization (#646, #648, #523)

Synchronization contributes eight actions through the shared router. Its
mode and group tables determine the available choices and which panes
participate. Choosing a mode or group also updates the legacy scrolling
and PDF preferences. The view resolves menu captions in the current
language each time it builds a menu.

The planner maps a semantic reading position between books. It uses
printed markers and calibration, then text matches, to resolve a PDF page.
Unresolved targets produce typed notices for the host to translate. The
host still reads the viewport, builds the navigation map, cancels obsolete
motions and applies targets. Scrolling between Code and Design inside one
source remains independent of this group.

The package depends on Composition and Core. The Compare workspace layout
and PdfEvidence stay independent. Only the synchronization package changes
version when its policy, planner or tests change.

Against `6166bd0d` the affected desktop files go from 10,075 syntax tokens
and 945 code lines to 9,436 and 884. Including the new package gives 10,751
tokens and 1,045 lines. The 95th percentile drops from 26 to 25 tokens
per line and the number of lines above the density limit falls from four
to two.

### EPUB files and spine order (#646, #648, #39)

EpubStructure registers seven commands on the shared router. It checks the
revision and selected file, chooses the insertion point and uses Core's
editing session for add, rename, remove and spine moves. Each operation has
one undo step. A name supplied after a change to the session, revision,
edit version or selected file cannot be applied to the new context.

The host supplies the file picker, tree selection, references panel and
selection-aware section split. The package depends on Composition and Core.
Neither the Edit and Structure layouts nor any of the other 30 packages
need rebuilding when the file action policy changes.

Against `ca6de49c` the changed desktop files go from 6,727 syntax tokens
and 472 code lines to 6,318 and 435. Including the new package gives 7,332
tokens and 542 lines. The 95th percentile stays at 28 tokens per line and
the number of lines above the density limit falls from two to zero.

### PDF evidence commands (#646, #648, #318)

PdfEvidence registers 16 actions on the shared router. It chooses when
navigation, fit, zoom, rendering, calibration, region editing, verification
and removal are available. It owns calibration changes and the transition
back to a two-book view on removal. A confirmation belongs to the view,
name and immutable scan buffer that opened it. Loading the same file again
invalidates the pending choice, even if the page and content hash match.
The region editor checks the current scan and render state after the dialog.

The package depends on Composition and Core. The desktop and SingleView
hosts still supply the comparison context, marker selection, native page
renderer, view controls and dialogs. PDFium and the page cache remain in
the platform integration scope of #657. A change to these commands alone
has no effect on the Compare layout or the other 31 package versions.

Calibration and source column controls share the shell's command availability
helper. It evaluates a refusal once per ID and supplies the corresponding
tooltip to every placement. Other callers retain their existing tooltips.

Against `dba350ed` the changed desktop files go from 13,117 syntax tokens
and 1,361 code lines to 12,380 and 1,257. Including the new package gives
14,459 tokens and 1,477 lines. The 95th percentile rises from 25 to 26
tokens per line. Lines over the density threshold fall from eight to seven.

### Document tab commands (#646, #619, #577)

DocumentSurfaces owns the six document tab commands, including the
separate Pin entry. Previous and Next follow the active document even
when Design has not yet updated the selected tab. In Compare the strip
shows book sides. A tab move is available only between two unpinned
positions. A rejected move leaves the status, reading position and
selection alone. Keyboard, context menu and drag share the same check.
An explicit reorder can initialize the other book's strip before the
first visit. Looking up command availability never initializes a strip.
The host handles native selection, drag coordinates and close dialogs.
Core retains the saved order, pin identities, drafts and history.

The package depends on Composition and Core. A tab change rebuilds
neither the Edit layout nor SourceEditing. Against `faff6b2a` the
changed desktop C# files go from 16,513 syntax tokens and 1,926 code
lines to 16,101 and 1,893. Including the new package gives 17,457
tokens and 2,026 code lines. The 95th percentile stays at 22 tokens
per line in the host and rises to 23 across the changed production code.

### Source navigation, search and folding (#646, #648, #471)

SourceEditing supplies nine commands and their availability to the shared
router. Seven shortcuts are restricted to the focused source editor. The
package identifies the grammar for both highlighting and navigation. It
reuses the active resource description only for the same book, resource
revision and path. Focus and fold state are read on demand. Checking
Replace does not open a draft. Original sources still allow Find.

Studio maps the shortcuts to native keys, displays dialogs and works
with the live editor. A request to close a tab cancels navigation. If the
person keeps the tab, the old Go to Line answer cannot move the selection
or replace the newer status. The same cancellation applies after matching
a pair and resolving a reference.

Only SourceEditing needs a new package. It depends on Composition and
Core and can run without a workspace layout or Avalonia. Against
`e66726d5`, the affected desktop code falls from 21,833 syntax tokens
and 2,369 code lines to 21,381 and 2,335. Including the new package gives
22,533 tokens and 2,458 code lines. The 95th percentile falls from 26 to
25 tokens per line. The count of lines above 40 tokens stays at 14.

### Workspace picker and switching (#646, #647, #648)

Shell owns the ordered set of twelve built-in command IDs and icons.
It validates descriptors independently of their registration order.
Edit and Compare are required for older projects. Additional layouts
are optional. Unknown tabs or arrangements, repeated tabs and duplicate
descriptors fail composition. An omitted workspace keeps its command
and saved state, but has no picker row. Studio supplies localized
titles and binds the registry to the existing command router.

The participant checks source requirements and owns the switch between
two surfaces. A missing Original may be opened on the way to Compare.
This changes the mode and the derived active workspace before the
picker returns. The participant therefore checks the stored workspace,
revision book and initiating view. A newer request supersedes any open
picker in that view. A replacement revision, a switch to another workspace
or disposal invalidates the pending request even if the previous workspace
is restored later. Entering a workspace saves its predecessor
once and leaves draft history untouched. The window still captures the
native controls, restores the layout and updates the ribbon.

Only Shell requires a new package. Its dependencies are Composition and
Core. No workspace package depends on it. Against `fdbeb901` the desktop
files go from 1,422 tokens and 166 code lines to 1,102 and 129. Including
Shell gives 2,203 tokens and 266 code lines. The 95th percentile stays
at 24 tokens per line.

### Proofing preferences and dictionary commands (#646, #648, #297)

Proofing registers twelve more commands. The four catalog groups keep
their original order around the optional module entries, proofing
navigation and replacement commands. Navigation and settings use the
same revision check. Only export requires an idle file writer. Adding
a term also checks the editor selection and preserves the distinction
between the personal and project dictionaries.

The view owns the live toggle from `b491721d`. Disabling it asks Studio
to clear live results before notifying the session. The settings editor
from `99c234f5`, rule editor and dictionary dialogs share a capture of
the current view, workspace state, revision book and change version.
The host retains cancellation, modal windows, file access and the live
background scan. Closing one view invalidates its pending answers even
if another window still edits the same book.

Only Proofing changes package version. Against `b9ec5fc8` the desktop
files go from 11,470 tokens and 945 code lines to 11,168 and 930. The
combined figures go from 12,454 and 1,068 to 13,032 and 1,148, with the
95th percentile unchanged at 28 tokens per line.

### List editing and selection (#646, #471)

RichContent owns the four paragraph list commands from `c6cc7615`.
The palette and editor buttons use the same ordered definitions. Studio
supplies the current editor and the localized profile restriction. The
router checks both before creating a list and checks the selected items
again before changing nesting. A plain paragraph can start a new list.
It cannot be indented or outdented as a list item.

The module reads the nearest list type for each selected block. The
range excludes a final paragraph at offset zero in either direction.
Mixed types give indeterminate toggles. List and table workers share
one revision check per view. Core still owns the XHTML transform and
Studio restores the native selection and shared Undo history.

Against `6eec3d85`, affected desktop files go from 14,231 syntax tokens
and 1,375 code lines to 13,977 and 1,347. Including RichContent the
figures go from 14,961 and 1,454 to 15,550 and 1,503. The 95th percentile
falls from 28 to 27 tokens per line. Only RichContent needs rebuilding.

### Table command ownership (#646, #471)

RichContent declares twelve table commands and registers them on the
shared editing router. Insert and Caption open a dialog. The other ten
prepare a Core transform for the current view. The same declarations
drive the palette titles and the operation choices in the table dialog.
RichContent resolves each title in the current interface language. Studio
uses the same actions to refresh editor commands and applies the
result to the draft. Delete Table retains its own confirmation.

The active participant and editing permissions are checked before the
selection. Only Insert can start outside a table. A worker captures the
validation profile and revision of its view. Closing the view or editing
the shared document invalidates its result even if a new view has the
same selection. Studio also checks the original selection on adoption.

Only RichContent needs a new package. Against `b943f0c7`, the desktop
files go from 1,973 syntax tokens and 224 code lines to 1,712 and 199.
Including the module gives 2,442 tokens and 278 code lines. The 95th
percentile remains 27 tokens per line across the changed code.

### Proofing navigation and filters (#646, #602, #464)

Proofing owns the three palette declarations, the panel's reveal action
and six exact filter bindings. Registration still flows through the
editing content group on the shared router. Each invocation checks the
current document view. Filters need an EPUB revision, navigation needs
a current result and reveal also needs a listed row. A resolved row
can still be revealed at its corrected location.

The participant keeps the search and category per workspace, including
separate custom layouts based on the same workspace. The registry keeps
one check result. The view applies category, resolution, rule and language
constraints. Studio supplies localized row text, checks dictionary terms
and restores the editor selection. The counter now uses the same filtered
list as the table, avoiding a second scan during each refresh.

Proofing depends on Core and Composition. Changing its navigation leaves
the Findings package, ribbon and workspace layouts reusable. Live checks,
proofing providers and dictionary management remain separate migration
work. Against `7b77a439`, the four desktop files go from 10,214 syntax
tokens and 773 code lines to 9,865 and 722. Including the new module
the total is 10,923 tokens and 854 code lines. The 95th percentile falls
from 29 to 28 tokens per line.

### Bookmark and annotation commands (#646, #437, #438)

Reading declares four bookmark and six annotation commands. The two
panels bind them to the shared command registry at startup, independently
of the optional Reading layout. The palette retains the four ink tools
between the annotation creation and selection groups. Studio translates
the resource keys, supplies the current selection and opens the editor
or dialog. The command matrix follows both calls from startup and
requires an exact binding for each ID.

Both groups check ownership of the selected record before execution.
If a second view replaces a row, its saved ID and text can still match
the displayed row. The old selection must then be refused until the
panel reflects the current record. Creating another mark remains
available when the source permits it. A missing participant takes
precedence over panel state and the reason follows the current language.

Against `8ee967aa`, the three affected desktop files change from 9,100
syntax tokens and 702 code lines to 8,841 and 685. Including the Reading
implementation the totals change from 10,078 tokens and 802 code lines
to 10,617 and 856. The 95th percentile changes from 28 to 29 tokens per
line. Only the Reading package changes version.

### Find panel commands (#646, #159)

Navigation registers eight exact IDs as one group on the shared router.
They cover panel focus, running a search, stepping in either direction,
opening the selected result, both replacement previews and batch Undo.
The panel and the F3 gesture use those same IDs. They remain panel
actions with their existing shortcut scope.

The router resolves the current view on each invocation. Without the
participant it reports a localized missing-feature reason. Batch Undo
also requires an inverse in that view. Only a successful Undo refreshes
the editor. The button and direct execution use the same decision.
Navigation cannot claim proofing's separate `replace-all-proof` command.

Against `4f142518`, the two host files change from 4,029 to 3,970 syntax
tokens and 550 to 551 code lines. Including the new command group the
totals become 4,356 tokens and 597 code lines. The 95th percentile stays
at 22 tokens per line. Only Navigation changes package version.

### Compare command ownership (#646, #433)

The Compare package declares `reference-original` and `reference-pdf` and
supplies their availability, checked state and visibility changes. The
catalog expands both definitions between Swap text panes and Three-way
comparison. The selector uses the same IDs. The existing command router
binds the package handlers once per window.

The package reads the current workspace and source attachments at
invocation. Removing the only visible reference brings back the other
one if attached. Otherwise the command reports why it is unavailable.
Studio supplies the current language, preserves reading positions,
reconciles focus and refreshes the panes. Toggling a pane preserves the
attached sources and their alignment.

### Validation run controls (#646, #470)

Findings registers EPUBCheck and Cancel together on the shared command
router. The module owns their IDs, title keys, icons and availability.
Cancel checks the live validation activity at invocation. The window
can interrupt a running command without replacing its pending task.
When idle, it uses normal dispatch. The desktop supplies no EPUBCheck
provider, so that command still gives the localized backend refusal.
A host with a provider awaits its own asynchronous check.

The matrix follows registration from Review through the Problems panel
to the validation ribbon and requires exact bindings. The two controls
retain their previous palette positions. Removing the startup call,
using another router or replacing an exact binding with a prefix loses
the corresponding coverage.

Against `32fa4a4e`, the three desktop files go from 8,870 syntax tokens
and 822 code lines to 8,834 and 814. Including the new group, the totals
are 9,037 tokens and 835 code lines. The 95th percentile changes from 23
to 25 tokens per line. Only Findings changes package version.

### Validation filter commands (#646, #470)

Findings registers the four severity choices and eight category choices
as one group on the shared command router. A duplicate in either list
rolls back both lists. The router checks the active revision on each
invocation. A severity change keeps the current category and search text.
Choosing all categories clears the accessibility-only filter.

The Problems panel supplies the selected values. The palette resolves
severity titles from the application resources and formats localized
category names. The ribbon keeps its shorter labels. The command matrix
checks both calls from the host and both complete ID columns. A partial
list or an unrelated router cannot provide registration evidence.

Against `08b08fcf`, the four affected host files drop from 10,372 to
10,202 syntax tokens and 934 to 916 code lines. Including the production
Findings package, the total grows from 14,863 to 15,005 tokens and from
1,469 to 1,487 code lines. Both measurements retain a 95th percentile
of 25 tokens per line. The package plan changes only Findings.

### Problem navigation (#646, #470, #602)

Findings registers Previous and Next together. Studio maps them to
Shift+F8 and F8 in the workspace shortcut scope and opens the selected
source. The module checks the snapshot that produced the displayed
rows against the active session on every invocation. Publishing a new
run with identical evidence cannot authorize a step through the old
list. Navigation follows validation in a mixed list and follows the
audit only when the accessibility category is selected.

Against `ee81b564`, the three affected host files drop from 8,489 to
8,437 syntax tokens and 704 to 693 code lines. The 95th percentile rises
from 26 to 28 tokens per line. Including the production Findings package,
the change is from 13,292 to 13,498 tokens and 1,275 to 1,292 code lines.
The 95th percentile rises from 25 to 26 tokens per line. No line exceeds
40 tokens in either measurement. Only the Findings package version changes.

### Dock command ownership (#646)

The shell's `DockCommands` table describes seven operations for each
installed pane. It registers the complete `tool:<operation>:<pane>` IDs
before the controls are attached. The menu and search use the same IDs
and the same router. The window supplies the operation and its availability
check. Unknown operations, missing panes and trailing components have no
binding. The localized pane and action labels appear in the status message.
Saved layouts still contain the original pane IDs.

The seven default panel focus commands keep their two positions in the
palette. `PanelFocusCommands` owns both groups, their localized declarations
and exact bindings. The window supplies the operation that selects the
panel. The matrix checks both the binding loop and the host registration.
The Source editor keeps its own Find shortcut scope.

### Workspace templates (#647, #432)

Register a localized `CustomWorkspace` as a singleton in the contributing
module. Studio offers installed templates in ordinal ID order after the
built-in choices. Each template uses the existing workspace's editor and
session. Its tabs, groups, commands and optional layout come from the same
validated format as a portable workspace. Each available template has an
exact `workspace-template:<id>` command. Duplicate IDs fail composition
and a missing base removes the template from both picker and router.

Opening a template leaves the person's saved list alone. Customizing it
starts a separate definition with a fresh ID. A saved workspace uses its
own command namespace even when its ID matches an installed template.

### Optional dock panels and saved layouts (#647)

The ten built-in slots keep their project IDs and regions. A new panel
supplies a stable `module-` ID, a default docking region and a localized
title. Register a `PanelDefinition<PanelHost<INameScope, Button>, Control>`
as a singleton `PanelDefinition` from the feature's module. Its factory
receives the window's name scope, command button factory and accessors for
the current session and draft. Return a fresh control and an optional
workspace refresh callback. This path requires no new Studio branch,
workspace edit or Core declaration.

A feature needing a specialized editor can bind a typed adapter per
window. Duplicate bindings and missing contexts for installed views fail
with the panel ID. An action-only definition needs no adapter. An omitted
feature requests no services and creates no controls.

Features register `PanelPlacement` actions independently, ordered
by number and then ordinal command ID. The same command can appear on
several panels. Duplicate placements in one panel fail composition.

A missing command or panel omits its actions. The shared router disables
direct commands for an absent panel with a localized reason. Removing
the Source panel leaves Code available through the editor and any other
placements. No feature needs a workspace-specific command handler.

When an edition lacks a known panel, the dock keeps its saved slot, pin,
visibility, floating bounds and region without creating a control for it.
Opening and saving in that edition preserves the original selection until
the user selects another tab in the same region. Resetting or loading a
different layout replaces the saved slots. The project format is unchanged.

## 9. Architecture decision record

### ADR-1: A module is a cohesive feature family or workspace contribution, not a command

- **Context.** About 475 router IDs, 21 prefix families. A typical feature
  touches 1–7 files in its own unit but 3–12 hub files elsewhere.
- **Decision.** One module owns its command family, handlers, availability,
  dialogs, panels, ribbon contributions, resources, persisted section and
  tests. This follows the #643 decision "A module is a cohesive feature family
  or workspace, not a command".
- **Rejected: a package per command or per handler.** That would create
  hundreds of projects. The handlers are already small and their domain work
  is in Core (#527). The coupling is in the shared plumbing (registration,
  availability, session fan-out), which per-command packages would multiply
  instead of removing. Restore, build and inspection cost grows per project,
  which works against the CI goal of #643.
- **Revised for MOD-04 (#647).** Each built-in workspace owns a separate
  layout package. Feature tabs can occur in several workspaces. The layout
  selects those contributions while their implementations and command
  handlers remain shared. This supersedes the earlier decision to keep
  all workspace descriptors in a single package.
- **Rejected: a package per current folder.** The `Studio/` folders do not
  follow the families. `Editing/Typography` holds proofing, and `Structure`
  holds references and Zotero.

### ADR-2: Modules and packages map one to one, with a documented exception

Section 5 defines this. Small modules (Lexicon about 2.1k tokens, Publishing
about 2.3k) stay separate when they have a distinct edition or optional
closure. Lexicon is optional in Reading. Publishing depends optionally on
three modules. If MOD-39 finds no such reason, Publishing may share a package
with Findings. The owner decides (open question 1).

### ADR-3: Static composition by default; dynamic loading only as an opt-in desktop profile

- **Decision.** Heads compose modules from an edition manifest at build time
  (MOD-28). That matches the trimmed browser build (`TrimMode=full`, any trim
  warning fails), Android trimming, iOS and the single-file desktop default.
  Independent NuGet delivery (MOD-20) does not require dynamic loading.
- **Rejected as default: folder or plugin loading** (`AssemblyLoadContext`).
  It conflicts with full trimming and AOT. It splits type identity for shared
  contracts, Avalonia and SkiaSharp. It needs native-asset resolution per
  RID. It adds a trust and signing surface. MOD-30 (#674) evaluates it as a
  separate opt-in profile.

#### Desktop evaluation (#674, 2026-12-16)

The [FR17-TEST catalog](https://github.com/VasoliChatGPTOrg/FR17-TEST/blob/ccd5e2fc012e04655ef90ed78cb611d4ba12f6df/src/FineReader.App/Modules/ModuleCatalog.cs)
loads an ordered list of module folders and discovers one exported implementation
per assembly. Its [load context](https://github.com/VasoliChatGPTOrg/FR17-TEST/blob/ccd5e2fc012e04655ef90ed78cb611d4ba12f6df/src/FineReader.App/Modules/ModuleLoadContext.cs)
shares the host assemblies, then earlier module assemblies, then resolves private
dependencies and native imports from the module's deployment. Linked targets
disable folder discovery. That design makes it possible to add a desktop
workspace after installation at the cost of a second distribution profile.

BookProof keeps linked constructors for every head. The NuGet graph already
provides versioned delivery and optional features. Loading by simple assembly
name would allow an earlier dependency to control the type identity seen by a
later module. Composition, Avalonia, shared document types and native rendering
libraries must be consistent in the process. Separate load contexts cannot
isolate untrusted code or guarantee that two native versions coexist safely.

A future desktop profile would need an explicit owner decision, a signed
manifest of permitted packages and hashes, a compatible shared API version,
a per-RID native dependency check and restart-only activation. Reject missing,
unexpected or incompatible modules before activating the workspace. Test
private managed dependency conflicts and native resolution on each supported
RID. Preserve the default single-file executable and never scan writable user
folders at startup.

The [Windows x64 preview 0.3.0.854](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/windows-test-0.3.0.854)
was 71,869,125 bytes at `430a8190`. This historical prerelease predates the
extraction. The original run has expired. The Windows x64 and x86 jobs now
record executable bytes and elapsed milliseconds from launching the isolated
executable through `--verify-distribution` and exit in the step summary.
This includes bundle extraction and verification. No measurement of time to
the first interactive window or comparable folder-profile build is available.
Do not infer a startup improvement from the package count.

### ADR-4: One transactional session; feature domain logic out of `EditingSession` partials

- **Decision.** Keep a single `EditingSession`, a single history and Undo, and
  a single revision transaction (#643: "Keep shared domain transactions,
  document identity, persistence and Undo atomic"). A feature package must not
  extend a Core class with a partial; partials cannot cross assemblies. Each
  of the 43 partials therefore either stays in Core because it is mandatory,
  or becomes a module-owned domain service that calls the session's public
  transaction API.
- **Rejected: an `EditingSession` per module.** It would split Undo and
  atomicity.
- **Rejected: an event bus for edits.** It is hidden orchestration, which #643
  excludes.

### ADR-5: Core stays one mandatory package until MOD-07 proves an optional domain split

- **Decision.** Keep the shared document core in Core. Move a feature domain
  folder (References/Csl, Print, Preparation, Lexicon, Review/Proofing) into
  its module's package only when the Reading closure or a measured build cost
  needs it, and only after its `EditingSession` partials have been converted
  (ADR-4).
- **Rejected: splitting Core into 10 domain packages now.** It is speculative
  and breaks the deliberate single namespace (`docs/ARCHITECTURE-REVIEW.md`).

### ADR-6: An edition is a product composition, not a preset or a fork

- **Decision.** Reading and Full are manifests over the same packages (#643).
  A platform omits a module's implementation and native assets. Hiding
  buttons, compiling stubs or adding `IsBrowser()` checks is not enough.
  Sections of an absent module round-trip unchanged (MOD-07).
- **Rejected.** Custom workspaces as editions; a forked reader application.

### ADR-7: Commands are semantic; implementations are chosen by document capability

- **Decision.** Definition, placement and handler are separate (#652). Text
  commands stop testing `PdfFocused` and instead ask whether the active
  document offers the capability. The dictionary look-up and thematic-break
  closures show the current cost.
- **Rejected.** Duplicating IDs per document kind; forcing unrelated
  operations under one ID.

### ADR-8: The inventory is not a whole-shell rewrite

- **Decision.** Migration is incremental, slice by slice (section 7), with the
  TD findings as the first steps.
- **Rejected.** Splitting `StudioWindow` in one change (the #527 audit and
  TD-28 #581 rejected it). Separate repositories (#643: "Keep one monorepo").
  Process isolation per feature (unneeded for a desktop editor with one
  transactional document).

## 10. Relation to existing work

| Existing | Relation |
| --- | --- |
| TD-28 #581 | Umbrella for `StudioWindow` size and state. The module extraction is its endpoint, and the TD slices are its first increments. |
| TD-79 #632, TD-84 #637 | Implemented on main at `ba74504d`. The `focus-*` IDs now have explicit handlers (6 IDs are still composed at run time: annotation margins and two themes). Issues open until CI evidence. |
| TD-80 #633 | Implemented at `b0ff9ccf` (one owner for source-command workflows). It is the model for the per-module background work of MOD-05. Issue open until CI evidence. |
| TD-81 #634, TD-87 #640 | Become the session-participant and idle contracts (MOD-05, MOD-24) |
| TD-82 #635, TD-85 #638 | Become generic availability and feature-owned registration (MOD-03) |
| TD-83 #636 | Becomes the active-document owner in Surfaces (MOD-09, MOD-11) |
| TD-86 #639 | Becomes typed post-edit notifications (MOD-05) |
| #676 MOD-32 (another owner) | Owns immediate CI latency (shards, browser decoupling, Qodana decision under #543). This document records the pre-#676 baseline. It proposes no workflow change. |
| #663 MOD-20 | Runs in parallel; the package IDs follow section 5 |

## 11. Open questions for the owner

1. **Package granularity.** Should small modules (Lexicon, Publishing,
   Navigation: under 10k App tokens each) have their own package, or may they
   share one with a module of identical closure (ADR-2)?
2. **Reading without AvaloniaEdit.** Is splitting Book surfaces from the Edit
   workspace and source editor accepted as the MOD-11 boundary? It is the
   prerequisite for a Reading closure without the Code editor.
3. **Core split.** Should References, Print, Preparation and Proofing domain
   code stay in Core until MOD-07 (ADR-5), or move with their modules earlier?
4. **Localization.** May the single `UiText` catalog be split per module,
   keeping keys stable and the Serbian Cyrillic generation (#521)?
5. **Qodana.** Qodana is on the critical path (54–99 minutes). Should it run on
   every push, or as a protected or scheduled gate? This is owned by
   #543/#676 and is not decided here.
6. **Print and Zotero on single-view heads.** Should they be omitted from the
   browser and mobile compositions instead of compiled as stubs? #643 records
   no platform decision yet.
   *Runner default, 2026-12-15, not confirmed by the owner:* the print model
   stays on every head as the headless, platform-neutral
   `BookProof.PrintModel` package; only the engine (`BookProof.Print`) is
   absent from single-view heads, as before; see "Print model move (#649)".
7. **Preparation.** Should OCR heuristics and normalization belong to
   Automation (proposed) while their ribbon tab stays in the Print workspace as
   a contribution?
   *Runner default, 2026-12-15, not confirmed by the owner:* the domain is the
   headless `BookProof.Preparation` package, because Print runs it and must
   not reference a user interface; see "Preparation domain move (#649)".
8. **CI history.** Should baseline runs 855, 856 and 858 be kept, or their
   numbers recorded in #644, before the cleanup workflow deletes them?

### Owner review of module ownership (2026-12-15)

The owner inspected seven or eight workspace and feature modules and found
that none owns its localization, its graphics or the appearance of its
ribbon, and that the packages are far from owning their domain. Measured
at `47788614` in nonblank C# lines:

| Where | Lines | Share |
| --- | ---: | ---: |
| `BookProof.Core` | 52,466 | 44 % |
| `BookProof.App` | 50,386 | 42 % |
| References, Print, Zotero, Lexicon | 8,843 | 7 % |
| All other packages together | about 8,500 | 7 % |

Formatting has 340 lines, while its domain has about 4,000 lines in Core
(`Editing/Styles`, `DirectFormatting`, `StylePromotion`, `StyleInventory`,
`Characters`, `Optimization`) and about as many in App (`Studio/Documents`,
`Dialogs/Styles`, `Dialogs/Formatting`, `Dialogs/Typography`). EpubStructure
has 182 lines. Only App, Core, Modules, Lexicon, References and Zotero
have a catalog, and every icon is in `BookProof.App/Assets/Icons`.

The packages therefore own command identities, availability and ribbon
layout (MOD-03, MOD-04), which is less than ADR-1 states. The owner's
remarks answer two open questions:

- **Question 4, localization.** A module owns its catalog. The catalog is
  split per module with stable keys and the generated Serbian Cyrillic
  (MOD-06 #649).
- **Question 3, Core split.** A module owns everything of its domain. This
  runner reads that as superseding ADR-5 for the functional modules: domain
  code moves with its module, and Core keeps the shared document, the
  transaction and the vocabulary other domains read. The owner confirmed
  it on 2026-12-15 after reviewing `323b19c9`, which moved only text: "a
  module must own its whole domain, not only those resources". The files
  that read a module's text, and their tests, belong to the module.

Further thin command slices stop. The next step extracts one module end
to end as the pattern: Formatting (MOD-33 #677) with its domain logic,
dialogs and controls, catalog and icons.

### Formatting extraction map (#677)

A read-only audit at `899d4eb4` mapped what the Formatting domain needs
before its code can leave Core and App.

**Seams that do not exist yet.**

- `EditingSession` has no public transaction API: every
  `RevisionTransactionAsync` overload is private, and Core has no
  `InternalsVisibleTo`. Style-library operations are session partials.
- No library project references Avalonia. Only App and the heads do, and
  SingleView compiles the App sources. A module cannot hold a dialog
  until a shared UI package exists (MOD-06 #649).
- Dialogs derive from the internal `StudioDialog` and are created behind
  `IStudioDialogs` in App. The smallest shared UI set is about 1,010
  lines: `StudioDialog`, `StudioControls`, `StudioClasses`,
  `StudioLayout` and `EventWork`.
- The shared UI package owns `Themes/StudioClasses.cs`.
  `StudioPolicyTests` verifies its selectors, markers and prefixes (TD-30 #529).

**Size.** The App side is 35 files and 3,638 lines that use 77
`StudioWindow` members. 280 of 3,699 `UiText` entries are read only by
that set and the module (335 with themes and the palette), and 101 of 898
`ErrorText` entries only by the Core formatting set.

**What stays in Core.** `Markup/*`, the `DirectFormatting` kernel,
`Source/Typography`, `SourceInlineFormatting` and CSS inspection in
`Rendering`: other domains read them.

**Order.** Each step is verified and pushed on its own.

| Step | Content | Needs the owner |
| ---: | --- | --- |
| 1 | `FormattingText`: the module's catalog and the host lookup of module catalogs | no |
| 2 | Leaf helpers out of Core with their tests: `FontSizeSteps`, `CssLengthSteps`, `ParagraphFormatting` | no |
| 3 | Headless workflows out of the `StudioWindow` style partials, with dialogs as delegates and public request and choice records | no |
| 4 | Core seam: a public session transaction API | confirmed 2026-12-15 |
| 5 | Style library domain: `Editing/Styles`, `StyleInventory`, `StylePromotion`, `CharacterStyles` and the session partial methods as a module service | after 4 |
| 6 | Shared UI package; `Themes/StudioClasses.cs` keeps its relative path and stays the one owner of class names (TD-30) | confirmed in direction 2026-12-15 |
| 7 | Dialogs | after 6 |
| 8 | Window partials behind a host contract | after 3 and 7 |
| 9 | `Editing/Optimization` (highest risk) | after 5 |

A file move also updates the paths pinned in `scripts/command_matrix.py`,
`tests/ci/test_command_matrix.py`, `tests/ci/test_localization.py`,
`tests/ci/test_module_build.py` and `scripts/clone-allowlist.json`.

Step 1 is delivered. `88aee4c3` moved the 31 entries of the module's
commands from `UiText` to
`src/BookProof.Formatting/Localization/FormattingText`, with typed
accessors inside the module and `ILocalizedModule` for keys the host
receives by name ([localization](localization.md)). The following commit
moved the 272 entries that only the domain's dialogs and window
workflows read, so the catalog has 303 entries and the application's has
3,396. The 70 entries the domain shares with other features stay in
`UiText`.

Step 2 is delivered. `FontSizeSteps`, `CssLengthSteps` and
`ParagraphFormatting` with `SelectedCssValue` moved from Core to
`src/BookProof.Formatting/Characters` and `Paragraphs`, in the module's
namespace. Their four checks moved from the Core suite to the package
tests. Core keeps `DesignDocument.Formatting` and
`SelectedBlockIndices`, which other domains read.

Step 3 is in progress. The style library workflows (new, duplicate,
modify, rename, delete, replace, merge, import, export, remove unused,
book themes) left `StudioWindow.StyleManagement.cs` for
`src/BookProof.Formatting/Styles/StyleLibraryWorkflows.cs`. The module
states what it needs from the application in two contracts next to it:
`IStyleLibraryHost` (session, selection, edit queue, status, refresh and
library files) and `IStyleLibraryDialogs`, with the request and choice
records the dialogs exchange. The window keeps a 91-line adapter. Nine
package tests drive the workflows without a window. The 55 entries only
these workflows and the theme, palette and design galleries read moved
with them, so the module's catalog has 358 entries and the application's
3,341.

The workflows of the book's designs and colors followed:
`src/BookProof.Formatting/Designs/BookDesignWorkflows.cs` owns apply,
delete, new, modify, duplicate, rename, export, import, preview and
restore of a design, and choosing, saving and removing the book's
palette, with the built-in palettes in `BookColorPresets`. Both workflow
classes start and end an operation in `BookStyleTargets`, the one owner
of "is this answer still for the book it was asked for". The window
keeps the command registration and one adapter,
`StudioWindow.FormattingHost.cs`, which implements `IStyleLibraryHost`,
`IBookDesignHost` and the two dialog contracts. Five more package tests
cover the designs and colors. Style promotion, optimization, the style
gallery and the typography, paragraph, font and character workflows
follow the same contracts.

Step 4 is delivered. `EditingSession.EditRevisionAsync( edit,
staleMessage, ct )` is the public transaction seam: a feature outside
Core changes the revision only through it, and the session keeps
staging the drafts, validating, committing one history step and
refusing a stale edit. A module states its session operations as an
extension block on `EditingSession`, so call sites read as before.

Step 5 is in progress, one cluster at a time. The book design domain
left Core for `src/BookProof.Formatting/Designs`: `BookTheme`,
`BookThemes`, `BookThemeStore`, `BookPalette`, `BookDesignOrigin` and
`BookDesignFile` (616 lines), with the five session operations as
`BookDesignSession` and the 24 `ErrorText` entries only this domain
raises. Its five Core test files (10 tests) moved to the package tests.
Core keeps what other domains also need and states it as public kernel
API:

| Kernel API | Why it stays in Core |
| --- | --- |
| `BookAssets.AvailablePath`, `Register`, `JsonCatalogs` | any feature that stores a catalog or stylesheet in the book |
| `BookStyles.SaveMany`, `OwnedCatalog`, `ManagedStylesheetPath`, `LinkEverywhere`, `UnlinkEverywhere` | the named-styles stylesheet, which direct formatting and inspection read |
| `BookColorStylesheet.Marker`, `Path` | the kernel keeps the color stylesheet linked last; Formatting owns its content |
| `Book.LocalStylesheetPaths`, `BookFiles.Remove`, `OutputFile.WriteTextAsync`, `NamedStyleSnapshot.Capture`/`ToStyle`, the CSS and JSON constants of `EpubFormat` | shared book, file and markup facts |

The style library operations followed. `StyleUsage`, `StyleReplacement`,
`StyleMerge`, `StyleLibrary`, `StyleLibraryImport` and `StyleInventory`
(689 lines) left `src/BookProof.Core/Editing` for
`src/BookProof.Formatting/Styles`, their seven session operations became
the `StyleLibrarySession` extension block, and the 11 `ErrorText`
entries only they raise moved to `FormattingText`. The two inventory
tests and the usage and library-file tests moved to the package tests.
For them Core states four more kernel facts:

| Kernel API | Why it stays in Core |
| --- | --- |
| `EditingSession.EditRevisionAsync( Action<Book>, staleMessage, ct )` | the synchronous form of the transaction seam, so a module does not wrap each edit in a task |
| `BookStyles.RemoveDefinitions` | the named-styles stylesheet stays with its kernel owner; a merge removes definitions through it |
| `DirectFormatting.OwnsClass` | which class names the generated direct-formatting layer owns |
| `CssRules.Parsed`, `SelectorPlace`, `LineAt`, `DesignDocument.Document`, `GetBlocks` | shared markup and rendering facts the inventory reads |

Style promotion followed. `StylePromotion`, `StyleSeeds` and
`StyleUpdatePreview` (304 lines) left `src/BookProof.Core/Editing/StylePromotion`
for `src/BookProof.Formatting/Styles/Promotion`, their four session operations
became the `StylePromotionSession` extension block, and the four
`ErrorText` entries only they raise moved to `FormattingText`. Its six
Core tests (#219) moved to the package tests. Promotion reads the
generated direct-formatting layer and the lexical text runs, which the
kernel keeps and now states as public API:

| Kernel API | Why it stays in Core |
| --- | --- |
| `DirectFormattingLayer.Read`, `Path`, `PropertiesFor` | a read-only view of the generated layer; only the direct-formatting kernel changes it |
| `GeneratedStyleCleanup.RemoveRedundantProperties` | removing generated declarations while keeping the computed appearance is the layer's own invariant; it moved next to the layer (`Editing/DirectFormatting`) |
| `SourceTextRuns.Scan`, `SourceTextRun`, `SourceElement`, `SourceAttribute` | the lexical model of a document source, which formatting and paste share |
| `EditingSession.Id`, `CheckParagraphSelection`, `BookStyles.RequireUniqueName` | session identity for previews, the paragraph selection guard and the unique-name rule of the catalog |

Character formatting stays a kernel entry point: `ApplyCharacterPropertiesAsync`
only validates and calls `DirectFormatting.TextAsync`, which images and
the preparation heuristics use too.

Catalog maintenance followed. Renaming a style, deleting an unused user
style and finding and removing unused styles left `BookStyles` for
`src/BookProof.Formatting/Styles/Catalog/StyleCatalogMaintenance.cs`,
with `UnusedStyles`; their three session operations are the
`StyleCatalogSession` extension block and the four `ErrorText` entries
only they raise moved to `FormattingText`. The check of the removal
(#251) moved to the package tests. Core states `Book.ReadClassUsage`
(`ClassUsage`: reference counts and unreadable resources),
`BookStyles.SavedCatalog`, `BookStyles.IsBookClassStyle` and
`CharacterStyles.Owns` as public API.

**What stays in Core after step 5, and why.**

| Core part | Reason |
| --- | --- |
| `BookStyles`: `NamedStyle`, the catalog, validation and the named-styles stylesheet (`Save`, links) | direct formatting validates through it, inspection reads the approved classes, and designs and the library write through it: it is the storage kernel |
| `ApplyStyleAsync`, `ModifyStyleAsync`, `RetagParagraphsAsync`, paragraph and character properties on `EditingSession` | Core's own history, persistence, resource and workspace tests use them as the representative revision edit; moving them needs those tests reworked first |
| `Editing/DirectFormatting` | images and the preparation heuristics format through it too |
| `Editing/Optimization` (step 9) | Direct formatting and draft commits share the generated CSS normalization kernel. Formatting now owns explicit optimization and background draft cleanup. |

**Step 9 update (#677, #650).** Formatting chooses the scope, prepares the preview, suggests named styles and applies approved changes. It owns the background cleanup policy and the optimization tests. Core exposes private revision previews and transactions that return source offset maps. A revision stamp checks the session, book and drafts before adoption. Background cleanup folds into the latest draft history entry. The host still coordinates editor focus, selection and viewport restoration.

The shared test fixtures gained the helpers both test packages use
(`BookFixtureSuite.Styles.cs`, `BookFixtureSuite.Contents.cs`). Step 5
is delivered to this boundary; the next step is the shared UI package
(step 6), which the dialogs (step 7) need.

Step 6 is delivered. `src/BookProof.UI` (package `BookProof.Module.UI`,
functional owner Shared UI) is the first library project that references
Avalonia. It holds what a dialog outside the application needs, as public
API in namespaces that follow its folders:

| Folder | Content | Came from |
| --- | --- | --- |
| `Themes` | `StudioClasses`: still the one owner of style class names (TD-30 #529), at the same relative path | `src/BookProof.App/Themes` |
| `Dialogs` | `DialogView`: the base of a dialog's content. `DialogForms`: the fields, buttons and shells every dialog builds with | the builders of `StudioDialog` in `src/BookProof.App/Dialogs` |
| `Controls` | `StudioControls`, `ViewChoice<T>` and `StudioLayout` | `src/BookProof.App/Shell` |
| `Diagnostics` | `EventWork` | `src/BookProof.App/Diagnostics` |
| `Localization` | `ControlsText`: `Cancel` and `InvalidLayoutMetric`, with both Serbian satellites | `UiText` |

**A module owns the content of its dialog, not a window.** The mobile and
browser heads (`src/BookProof.SingleView`) compile the application's
sources against their own `Window`, a `ContentControl` that the single
view shows as an overlay. A class that derives from Avalonia's `Window`
in a compiled library therefore serves the desktop head only: moving
`StudioDialog` into the package broke the single-view build at every
caller. So the split is:

- `DialogView` (package) is a `ContentControl`. It carries the title, the
  sizing, the name scope, its event work and a `Close( result )` request.
  A module's dialog derives from it and builds its content with
  `Forms`, a `DialogForms`.
- `DialogForms` (package) holds the builders once. It closes through a
  delegate, so a view and a window use the same code.
- `StudioDialog` (application, compiled per head) stays the window base
  of the application's own dialogs and forwards its builders to a
  `DialogForms`.
- `DialogViewWindow` (application) shows a module's `DialogView`: it
  adopts the view's title, sizing, style classes and names, closes with
  the view's result, reports the view's failed events through the window
  and disposes the view when it closes.

A failed event in a module's view reaches `StudioWindow` through
`DialogView.FailureReport`, which the hosting window sets; the package
knows no application type. `SideCaption` named a book side from `UiText`,
so it stayed in the application as `UiText.Caption( BookSide )`. The host
resolves `Cancel` by name for the validation ribbon, so `UiText.Lookup`
reads `ControlsText` after the application's catalog and before the
module catalogs.

The AXAML themes (`StudioStyles.axaml`, `StudioLayout.axaml`), the icon
geometries and the fonts stay in the application for now: the package
reads them at run time through the application's resources and
`avares://BookProof/Assets`. They move to their owners with the icons
(#649). `tests/BookProof.UI.Tests` runs the package's contract on the
headless platform, including a dialog view built only from the package;
the TD-30 architecture check reads the owner file at its new project and
accepts public members, with every assertion kept.

Step 7a is delivered. Fourteen dialog files left
`src/BookProof.App/Dialogs` for `src/BookProof.Formatting/Dialogs`, as
public `DialogView` classes in the module's namespace:

| Folder | Dialogs |
| --- | --- |
| `Styles` | rename (style and book design), the shared style-catalog base, export, import, inventory, merge, replacement, usage, unused styles |
| `Properties` | paragraph properties (`CssPropertyDialog`), style from selection, style update |
| `Designs` | book design import, book themes |

The application's `StudioDialogs` shows each through `DialogViewWindow`.
The text only these dialogs and the formatting commands read moved to
`FormattingText` (407 entries: `Styles`, `DirectParagraphFormatting`,
`RibbonImportBookDesign` and the three cascade captions). Six words that
dialogs of other domains also show moved to `ControlsText` (8 entries:
`CloseDialog`, `Preview`, `Save`, `Inherited`, `StyleUsageGoTo`,
`StyleUsageLocations`). `UiText` holds 3,327 entries.

`tests/BookProof.Formatting.Tests` gained the dialogs' own checks
(`FormattingSuite.Dialogs.cs`): they build a view on the headless
platform, without a window, the application or its themes, and check its
named controls, its candidate and what it asks its host to close with.
The application's GUI suite keeps the checks that need the window: themed
geometry, commands and approvals.

What stays in the application after 7a, and why:

| Dialog | Blocked by |
| --- | --- |
| `StyleEditorDialog` | the font catalog and font sources, the inspector panel and `StylePresentation` |
| `BookPaletteDialog` | `PresentationDialog` |
| `DesignDefinitionDialog` | `CommandFailurePolicy` and `StylePresentation` |
| `StyleOptimizationDialog` | `Editing/Optimization` (step 9) |

Step 7b is delivered. Formatting states the geometry of its dialogs in
`src/BookProof.Formatting/Themes/FormattingLayout.axaml`: twenty layout
metrics and eight styles left the application's `StudioLayout.axaml`
(paragraph properties, style inventory, style merge, unused styles, book
themes). A module that owns styles implements `IStyledModule` (shared UI
package) and returns a new `Styles`; the application adds the styles of
its installed modules after its own in `App.Initialize`, in both heads.
A view that hosts the workspace can still replace a metric in its own
resources, as the touch layouts do (#573). The module's tests load only
the module's styles and check that a window carrying a view's classes
takes its size from them and keeps an explicit size.

Three geometry classes stay in the application's layout because dialogs
of other domains use them as shared shapes: `RenameStyleDialog` (every
short prompt), `StyleUsageDialog` (list dialogs of languages, proofing
and typography) and `StyleReplacementDialog` (the page dialog). Their
names still say "style"; renaming them to the shapes they are is a
separate change.

Step 8a is delivered. The three workflows that ask which paragraph
properties to change left the window partials
(`StudioWindow.DirectParagraphFormatting.cs`,
`StudioWindow.StylePromotion.cs`) for
`src/BookProof.Formatting/Paragraphs/ParagraphPropertyWorkflows.cs`:
direct paragraph formatting, updating a named style from the selection
and creating a style from it. The window implements
`IParagraphPropertyHost` (the edit queue, the command refusal, the
captured paragraphs and expected failure handling) and
`IParagraphPropertyDialogs` in its Formatting adapter. The
`paragraph-properties` identity is `ParagraphPropertyWorkflows.PropertiesCommand`.
The dialog checks that never needed the window left the application's GUI
suite for the package tests; the application keeps the checks that run a
command through the window.

Formatting registers alignment, retagging, spacing, page breaks and the
properties dialog. It resolves the selected block range and completes
each transaction through BookStyleTargets so a late result cannot
replace a newer paragraph selection. The host supplies the live source
model and displays expected workspace errors.

Step 8d is delivered. The last four Formatting dialogs left the
application as dialog views: the custom palette prompt, the book design
editor (`DesignDefinitionDialog`, with the page sample the ribbon
galleries draw), the two style optimization dialogs and the style
definition editor. The module also took what only they and the Design
surface share: `Presentation/StylePresentation.cs` (CSS values as
Avalonia weights, lengths, brushes and decorations) and
`Presentation/FontCatalog.cs` (the offered and resolved font families).
The application's Design renderer reads both from the module. Thirteen
captions moved from `UiText` to `FormattingText` (alignment, font size
and style, margins, line spacing, stylesheet, the two theme commands
and the three optimization scopes); other domains that show the same
words read the owner's catalog. Thirty-five layout metrics and
twenty-one styles of these dialogs moved from the application's
`StudioLayout.axaml` to `Themes/FormattingLayout.axaml`, including the
height of the design sample in the ribbon and in the expanded gallery.
`NoValue`, the caption of a field with no value, is a constant of the
shared controls instead of the inspector panel.

Shared graphics in the UI package (#649). `StudioControls` in the UI
package read the icon set and the bundled fonts from
`avares://BookProof/Assets`, which only the application's assembly
served, so no dialog view that draws a glyph or the serif face could be
built without the application. `Assets/Icons` (manifest, themes, SVG
sources, generated resources) and `Assets/Fonts` (DejaVu faces and their
licence) now live in `src/BookProof.UI/Assets` and are read from
`avares://BookProof.UI/Assets`. The application and the single-view
heads still embed the serif face and the font licence for print and for
the notices, from the new location; the brand mark and the mockup
preview stay application assets. The icon generator, the packager, the
CI icon checks and the GUI checks that read the manifest follow the new
path.

With that, the halves of two GUI checks that never use the window moved
to the module's suite (`FormattingSuite.EditorDialogs.cs`): "The style
editor offers the book's and installed fonts…" (#377) and "The book
design editor edits each role on its own…" (#376). The application
keeps the halves that run `modify-style` and `new-book-design` through
the window. The style editor check adds the Fluent theme to its test
application, because the font and color pickers open flyouts that need
a templated window. The checks of the style optimization dialogs stay
in the application: they receive their preview from the live command.

The icon placement check (#53) reads every source project instead of
the application alone and knows the forms in which module ribbons and
dock actions name their icons (#646, #647). It had failed on main since
the ribbons moved to modules.

**Owner direction of 2026-12-15 (second part).** The first priority is
the redistribution of the existing code and of its existing tests by
domain, not new contracts or new tests. Only checks that cannot run
without the composed application stay in the integrated suites. Each
block goes to the module it fits best, and a specialized module has
priority over a more general one. No module may become the new dominant
owner. After each move the runner reports the lines left in App and Core
and the largest module.

### Citation engine move (#659)

The citation engine left Core for the References module with its existing
checks. `src/BookProof.References` now holds the CSL processor (`Csl`,
`Csl/Processing`), the bundled CSL locales and styles, citation insertion,
notes and reading order (`Citations/Placement`), and citation refresh,
bibliography generation and the style catalog (`Rendering`). The CSL
vocabulary (`CslVocabulary`) moved with its only reader.

The session operations of the engine are extension members on
`EditingSession` in `CitationSession` (insert, refresh, collect, inspect
and place the bibliography). They use five public seams of the session:
`ReplaceRevisionAsync`, `EditRevisionWithCitationsAsync`,
`RequireRevisionContent`, `StageRevisionAsync` and
`StageRevisionSourcesAsync`.

Core keeps the citation kernel that the project file, undo, comparison and
inspection read: `BibliographicItem`, `CitationLibrary`,
`CitationOccurrence`, `CitationAnchors`, `CitationLinks`,
`BibliographySettings`, `CslLimits`, the citation undo records in
`EditingSession.Citations.cs` and the reference coordinates.

Forty-five error messages that only the engine raises moved from Core's
`ErrorText` to the module's `ReferenceUiText`.

Eight files with 58 existing checks moved from `Core.Tests` to
`References.Tests` with their CSL fixtures. Five source helpers that both
suites use (`Html`, `HtmlChapter`, `RangeOf`, `SourceRejected`,
`Canceled`) moved to the shared `BookFixtureSuite`. The Core/Print contract
(#667) now also consumes the References package, because its bibliography
check generates the bibliography before printing it.

### Print engine code move (#658)

The single-view heads (browser, Android, iOS) compile the application's
sources without `BookProof.Print`, because the engine needs the PeachPDF
fork. The print settings, profile and preview model in `Core/Print` is read
by the print panels the application compiles for every head, so it cannot
move into the engine package as it is.

This step moves the 16 files (about 1.6k lines) that only the engine and
its tests read:

- `Matter`: printed contents and their sources, the printed index and its
  collation, note settings and PDF metadata.
- `Sheets`: finishing and sheet marks.
- `Styles`: break and column styles.
- `Preparation`: the output-copy preparation (`PrintPreparation`,
  `PrintProfileTransforms`, `PrintInputEncoding`, `PrintOutputStructure`,
  `PrintOutputAlternateText`, `PrintOutputFakeMargins`), which only
  `BookPrintService` calls.

The engine owns the catalog `PrintText` with the 49 messages only it
raises. The check that compares the registry's marks with the engine
mappings moved from `Core.Tests` to `Print.Tests`, because it needs both
packages.

**Open decision (question 6 of section 11).** About 5.6k lines of
`Core/Print` remain: profiles, the settings registry and resolver, paper
and device catalogs, author style, style policy, running matter, the page
map, imposition plans, the preview plan and PDF inspection. Their home
depends on the platform decision. If the Print workspace stays on the
single-view heads, they need a platform-neutral print package beside the
engine package. If Print is omitted there, they move into `BookProof.Print`
with the print panels.

### Source completion and folding move (#644)

Completion and the fold and pair analysis of a source text are read only
by the source editor: the SourceEditing commands and the editor features
the application hosts. Nothing else in Core read them, so they left Core
for `BookProof.SourceEditing`, the specialized package of that domain:

- `Completion/SourceCompletion.cs` (the catalog captured from a book, the
  XHTML suggestions and the places where typing offers completion),
  `Completion/CssCompletion.cs` and `Completion/VocabularyCompletion.cs`
  (package, NCX, SVG and MathML).
- `Layout/SourceLayout.cs` (fold ranges and matching tags and brackets).

The package owns the catalog `SourceEditingText` with the 25 captions only
this code shows (the completion kinds and help texts and the label of a
CSS fold); they came from `ErrorText`. Core made public the markup
constants and helpers the moved code reads (`XmlSyntax` delimiters,
`HtmlGrammar` executable-content tests, `CssRules.Descendants` and
`UrlFunction`, `NavigationVocabulary.StructuralSemantics`,
`SourceText.SplitsSurrogate` and `SourceFormatting.TagEnd`).

Their checks moved from the integrated Core suite to the package suite
(`SourceEditingSuite.Completion.cs`, `SourceEditingSuite.Layout.cs`): XHTML
completion (#150, #407), CSS completion (#408), vocabulary completion
(#408) and the XML and CSS layout checks (#173). The Core check that mixed
the bounds of the analysis with the restored workspace preferences is
split: the analysis half moved, the workspace half stays in Core. The two
layout assertions of the caption check (3f7c027b) moved with the fold
label.

Still in `Core/Source` and read by other Core domains, so not free to
move yet: search, navigation, lint, language, structure edits, clipboard
and typography.

### Reference and Zotero dialogs move (#659, #649)

The 18 dialogs of the reference tools were compiled in the application
(`Dialogs/References`, `Dialogs/References/Zotero`, `Dialogs/Coordinates`,
about 1.75k lines), although they read only the shared dialog base, their
domain and their own captions and geometry. They are dialog views of the
packages that own the domain now:

- `BookProof.References/Dialogs/Citations`: add, edit and link a citation,
  the insert placement, the refresh preview, the citation style choice and
  the unlink scopes.
- `BookProof.References/Dialogs/Library`: the bibliography heading and
  settings, the import scope and the reference usage list.
- `BookProof.References/Dialogs/Coordinates`: source coordinates, reference
  locators, edition comparison and the scheme choice.
- `BookProof.Zotero/Dialogs`: the desktop and web connections and the
  library picker.

Both packages reference the shared UI package and the composition
package (`LatestOperation`). The application keeps `ReferenceDialogs` and
`ZoteroDialogs`, which show each view in the application's dialog window
(`DialogViewWindow.ShowAsync`), and the file picker of the citation style
import, which receives the view instead of a window.

`DialogView` reports `Opened` when the host's window has opened, because
the Zotero dialogs start their first request or take focus then. It also
owns the lifetime of its window: `Closing` is cancelled and `IsClosed` is
set when the host disposes the view, so the two connection dialogs no
longer keep a cancellation source of their own. A view that owns further
background work releases it in `Dispose( bool )`.

Text. The sixteen dialogs that are titled as their command receive that
title from the host that opens them. The command titles stay in the
application's `UiText`, because `ReferenceCommands` names every reference
command in the editions without the reference tools or without Zotero as
well, to explain why it is unavailable (#659). Every other caption of the
dialogs was in `ReferenceUiText` and `ZoteroUiText` already.
`TwoPartDetail` and `RibbonImport`, which several features show, moved to
the shared `ControlsText`.

Geometry. Thirty-five layout metrics and thirteen styles of these dialogs
moved from the application's `StudioLayout.axaml` to
`BookProof.References/Themes/ReferencesLayout.axaml`, which the
application's `ReferencesModule` gives to the host (`IStyledModule`). The
citation and link dialogs still read `TypographyDialog.RulesHeight` from
the application's layout; that metric needs a neutral name when the
typography dialog moves.

Tests. The GUI checks keep their assertions. A check that opened one of
these dialogs through its command finds the dialog window by the type of
the view it shows (`OpenViewDialog`, `ViewWindows`, `ViewOf` in
`GuiSuite.TextTransforms.cs`); a check that built the dialog itself wraps
the view in `DialogViewWindow`. The checks that build a workbench dialog
without the window (reference usage, locators, source coordinates,
edition comparison) can move to the package suites once those have a
headless dialog fixture; they stay in the application suite for now.
`tests/BookProof.Build.Tests/DesktopEditionTests.cs` checks that no host compiles the
dialogs and that the provider’s dialogs ship in the Zotero package. The
SingleView edition tests also exercise command titles that have left the host.

### Transform, proofing and typography dialogs move (#649)

Thirty dialog files (about 2.3k lines) that the application compiled in
`Dialogs/Transforms`, `Dialogs/Proofing` and `Dialogs/Typography` are
dialog views of the modules that own their domain now:

- `BookProof.Automation/Dialogs` (8 files, 1.3k lines): the text, CSS and
  HTML rule editors over `OrderedRulesDialog`, the dry-run review base
  `TransformReviewDialog`, the element move dialog and the rules files.
- `BookProof.Proofing/Dialogs` (17 files, 0.7k lines): the proofing run,
  its results, the replacement selection, the dictionaries with their
  import, export and term dialogs, languages, rules, settings and the
  ignore list; `Dialogs/Autocorrect` (options and lists); and
  `Dialogs/Findings` (OCR, mixed scripts, repeated text, ligatures in a
  scope).
- `BookProof.Formatting/Dialogs/Typography` (4 files, 0.3k lines): the
  typography dialog with its preview, the proposed text changes and the
  Unicode character picker.
- `BookProof.UI/Dialogs/FindingNavigationDialog.cs`: the list of findings
  that closes with the chosen place. Proofing and the application's
  accessibility dialog both derive from it, so it belongs to neither.

The four preparation dialogs (`Dialogs/Preparation`: text normalization,
OCR heuristics, structure detection and their review base) stay in the
application until the home of the Preparation domain is decided. They
derive from Automation's review base and are dialog views already.

The application opens every one of these views in its own dialog window
(`DialogViewWindow.ShowAsync`). `InsertCharacterAsync` receives the choice
of a character as a task, because the symbol picker is a module view and
the dash and quote choices are still application dialogs. A test that
waits for a dry run reads it through `ITransformReview.PreviewTask`,
which every review has whatever it selects.

Text. 114 entries moved from `UiText` to the new `AutomationText` and 74
to the new `ProofingText`; both modules implement `ILocalizedModule`.
Thirteen captions that dialogs of several modules show moved to
`ControlsText`, and `RibbonSpecialCharacters` to `FormattingText`. The
host's command catalog names four of its categories from the catalog
that owns the caption now (*Insert* and *Language* from `ControlsText`,
*Dictionaries* and *Typography* from `ProofingText`), and
`scripts/command_matrix.py` reads them there. `ControlsText.Format` is
the one formatter of catalog templates for module dialogs; the three
module catalogs no longer carry a copy.

Geometry. Fifteen styles and twelve `TransformRules` metrics moved from
the application's `StudioLayout.axaml` and `StudioStyles.axaml` (the four
change marks) to `BookProof.Automation/Themes/AutomationLayout.axaml`,
which `AutomationModule` gives to the host (`IStyledModule`). Proofing
has no geometry of its own: its dialogs use the shared presentation,
notice and finding-list classes. The typography dialog class
(`studio-typography-dialog`) stays in the application's layout, because
Formatting's typography dialog and Proofing's autocorrect list both use
it, and `TypographyDialog.RulesHeight` is read by dialogs of Formatting,
Proofing, References and the application. Both need a neutral name and a
shared owner; that rename is not part of this step.

Tests. The GUI checks keep their assertions and open each dialog window
by the type of the view it shows. The checks of the rule editors, the
dry-run review and the proofing dialogs still need the whole window
(commands, the Revision, the ribbon), so they stay in the application
suite. `tests/ci/test_localization.py` reads every catalog the host
resolves a named key in for the proofing command titles, and
`tests/ci/test_module_build.py` expects Automation and Proofing to
consume the accessor generator and the shared UI package.

### Preparation domain move (#649)

The preparation domain left Core for a package of its own,
`BookProof.Preparation` (`BookProof.Module.Preparation`, 56 files, 7.1k
lines, namespace `Vipl.BookProof.Preparation`). It is headless: it
references Core and the catalog generator, no user interface. It holds
the ordered text, CSS and HTML rules with their files, pipelines and
previews (`Transforms`, `Styles`, `Elements`), the OCR heuristics and
their rules (`Heuristics`), text normalization and the reviewed
preparations (`Review`), structure detection and its review
(`Structure`) and the automation plan with its file and pipeline
(`Automation`). `InlineStyle` stays in Core (`Source/Styles`), because
the print, the review and the rendering code of Core read it too.

Why a package of its own and not Automation: the print engine runs
structure detection, the heuristics, normalization and the rule
pipelines while it prepares its output, and it must not reference a
package with a user interface. Automation, Print and both hosts consume
the one headless package; the functional area *Automation and
preparation* lists both packages. This is the runner's default for open
question 7 and for the Preparation part of question 3; the owner has
not confirmed it, and a rename or a merge into another package stays a
mechanical change.

Session seam. The six `EditingSession` partials of the domain are
extension members over two public members of the session now:
`PreviewRevisionAsync` (a dry run over a private copy of the Revision
with its valid drafts) and the `ApplySourceTransformationsAsync`
overload that validates the staged Revision before writing and may edit
the written book within the same undoable step (the OCR heuristics give
an accepted entity indent its direct formatting there). A reviewed
preparation is applied by its preview (`PreparationPreview.ApplyAsync`),
which replaces the generic session member. Eight Core types
and 38 members that the pipelines read became public; none changed
behavior.

Saved rules files. `WorkspaceState` still carries the text, CSS and HTML
rules files and the automation plan, as text Core does not read.
`WorkspaceState.Restore` no longer rereads them, because their codecs
left Core; `SavedRuleFiles.Restore` in the package does, and the
application's project reader (`WorkspaceFiles.ReadProjectAsync`) calls
it for every project it opens. The requirement of #585 and #598 (a file
that is no longer readable is dropped rather than failing to open the
project) holds at that point instead of inside Core.

Text. 106 messages that only this domain raises moved from Core's
`ErrorText` to the new `PreparationText`
(`BookProof.Preparation/Localization`), with their Serbian texts.

Tests. Ten files of the Core suite (3.1k lines, 87 checks) are
`tests/BookProof.Preparation.Tests` now, with their assertions and
provenance. The fixtures both suites use (sources, a Revision session, a
draft edit, archive comparison, refusal and cancellation readers) have
one owner in `tests/BookProof.TestFixtures`. Two assertions of the Core
print inspector check that read `OcrHeuristicOptions` moved to the
heuristics switch check of the new suite.

Still in the application: the four preparation dialogs
(`Dialogs/Preparation`, 0.4k lines). Seventeen of their field labels are
print setting labels that the print settings compose by key, so their
move depends on where those labels live.

### Publication, rich content, reading and source dialogs move (#649)

Thirty-three dialog files (about 1.75k lines) that the application
compiled in `Dialogs/Publication`, `Images`, `Tables`, `Notes`, `Pages`,
`Anchors`, `Languages` and `Source` are dialog views of the modules that
own their domain now; the eight folders are gone:

- `BookProof.EpubStructure/Dialogs` (9 files, 0.7k lines): file names,
  the manifest, the metadata, the page list, the table of contents with
  its level dialog, the structure overview, the book cover and the
  publication readiness list.
- `BookProof.RichContent/Dialogs` (12 files, 0.5k lines): image
  insertion and alignment, the table dialog and the clipboard table,
  captions, footnotes and their numbering, page markers, anchors, cross
  references, index entries and the generated lists.
- `BookProof.Reading/Dialogs` (3 files, 0.1k lines): the annotation
  note, the bookmark name and the source page.
- `BookProof.SourceEditing/Dialogs` (9 files, 0.5k lines): the element
  attributes, the source cleanup and format options with the scoped
  cleanup and its preview, and the three content language dialogs.

Placement of the language dialogs. The functional table gives "language
dialogs" to Proofing. The proofing language dialog is in Proofing
already; the language of an element, the language inventory and language
detection edit the `lang` attribute of the source, and their commands
are `SourceLanguageCommands` of SourceEditing, so the three dialogs
follow their commands. This is the runner's reading; the owner has not
confirmed it.

Host seams. A module view does not reach the application's services, so
the two dialogs that did receive what they need:

- `SourceImageDialog` takes an `ImageFiles` record (pick a file with the
  window's storage provider, read it as an `ImageAsset`). The application
  builds it from its workspace storage (`StudioDialogs.ImageFilesOf`).
- `PublicationReadinessDialog` takes the command that settles a check as
  a function and the export command as a value. The mapping from a check
  to a command of the application is `PublicationCheckCommands`
  (`Studio/Files`); the module keeps the row and summary text.

`TableCommand.Title` reads RichContent's catalog, and `TableCommands`
names each title as `nameof( RichContentText.Key )`, so the table dialog
no longer asks the host for a caption by name.

Text. 258 entries moved from `UiText`: 103 to the new
`EpubStructureText`, 72 to the new `RichContentText`, 17 to the new
`ReadingText` and 66 to `SourceEditingText` (91 entries now). Eight
captions that several modules show moved from `UiText` to `ControlsText`
and two from `FormattingText`. The four modules implement
`ILocalizedModule`. *Validation* is one of the shared captions: the
host's command catalog names that category from `ControlsText`, and
`scripts/command_matrix.py` reads it there; the generated matrix did not
change.

Geometry. Eighteen styles and forty metrics moved from the application's
`StudioLayout.axaml` to `EpubStructureLayout.axaml` (6 styles, 21
metrics), `RichContentLayout.axaml` (5 and 5) and
`SourceEditingLayout.axaml` (7 and 14), which the modules give to the
host (`IStyledModule`). Reading has no geometry of its own. The shared
field metrics (`Dialog.PanelGap`, `Dialog.FieldsGap`,
`Dialog.FieldsInset`, `SourceCleanup.ColumnGap`) and the
`studio-dialog-fields` style stay in the application.

Tests. The GUI checks keep their assertions and open each view in the
dialog window (`TrackView`). They still run in the application suite:
most of them drive the window's commands and the Revision, and the ones
that only build a view wait for a view-test harness the package suites
can share. `tests/ci/test_localization.py` reads the catalogs the host
resolves a named key in for fourteen title checks and parses the table
titles as `nameof( RichContentText.Key )`; `tests/ci/test_module_build.py`
expects the four modules to own a catalog and dialogs and to consume the
shared UI package; `CoreSuite.SerbianCatalogs` lists the three new
catalogs.

Still in the application (34 dialog files, 2.9k lines): the comparison
dialogs (Review), the validation profile and accessibility findings
(Findings), the remaining source dialogs (link, tag, line, view, paste),
the four preparation dialogs, and the shell's own dialogs (layouts,
workspace designer, history, drafts, recovery, presentation, reading
settings, confirmation).

### Document views, PDF display and source editor move (#649)

Forty-five files and one options class (about 5.0k lines) that the
application compiled in `Documents`, `Pdf`, `Editing/Source`,
`Infrastructure` and `Shell/Geometry` belong to the packages that own
their domain now. The application's `Documents` and `Pdf` folders and
`Shell/Geometry` are gone:

- `BookProof.DocumentSurfaces` (37 files, 3.9k lines; it held five
  files before, 26 came from the application and two from Formatting):
  the Code and Design view set of a book side
  (`DocumentViews`), the design renderers and the paragraph text box,
  the document flow panel with its notes, the ruler and its guides,
  linked split and source column layout, virtualization, the design
  alignment of the two sides, reading columns, book font faces, SVG and
  image previews, the reading preferences record and the caption of a
  document's edit state.
- `BookProof.PdfEvidence/Display` (9 files, 0.7k lines): the continuous
  PDF view, the page cache, the rasterizer, the display bitmap with its
  night transform, the text reader, the zoom policy, the reference image
  and the live scan, with `PdfCacheOptions`.
- `BookProof.SourceEditing/Editor` (7 files, 0.8k lines): source and
  embedded syntax highlighting, annotation and diagnostic markers, the
  overview strip, the selection and `SourceEditorFeatures`.

Shared helpers went to the lowest package that all of their users can
reference: the styled property attribute, `LayoutValue` and
`ViewportClip` to the UI package, `WorkerSlots` to the composition
package (it has no UI or domain dependency).

Placement decisions:

- `StylePresentation` and `FontCatalog` were in Formatting. The design
  renderers read them, and Formatting's dialogs preview with the
  renderers' font faces, so one of the two packages has to reference the
  other. The document surface is the lower layer: both classes moved to
  DocumentSurfaces and Formatting references it. The dependency is
  stated in `build/modules.json` and checked by
  `tests/ci/test_module_build.py`.
- `SourceContextMenu` stays in the application. It composes commands of
  SourceEditing, Formatting and the shared controls into one menu, and
  SourceEditing cannot reference Formatting.
- `ReadingPreferences` is a value of the document surface; the store
  that reads and writes it with the application's settings
  (`ReadingPreferenceStore`) stays in the host.
- The PDF display renders through PDFium, so PdfEvidence states the
  platforms of both hosts once for the whole assembly. Its commands and
  session remain independent of native PDF support at run time.
- `SourceEditorFeatures` takes its analysis delay as a `TimeSpan`; the
  application passes the value of its timing options, so the module
  does not read the host's configuration.

Styles and geometry. DocumentSurfaces states the styles of the flow
panel, the ruler and the design paragraph template in its own
`Themes/DocumentSurfacesStyles.axaml` and gives them to the host through
`IStyledModule`; the source overview's four styles and two metrics moved
to SourceEditing's layout file.

Tests that moved with their classes: the worker slot retirement check to
`BookProof.Modules.Tests`, and the PDF zoom and page cache checks to
`BookProof.PdfEvidence.Tests`, which runs them on a headless UI thread.
The other checks of these classes drive them through the studio window
and stay in the GUI suite; the view-only ones are owed to the package
suites together with a shared view-test harness.

### Review, findings, find and scan panels move (#649)

Twenty-six files (about 2.8k lines) that the application compiled in
`Review`, `Search`, `Dialogs/Comparison`, `Dialogs/Validation`, `Status`,
`Shell` and `Shell/Panels` belong to the packages that own their domain
now. The application's `Review`, `Search`, `Dialogs/Comparison` and
`Dialogs/Validation` folders are gone:

- `BookProof.Review` (10 files, 1.1k lines): the Changes panel, the
  correction panel, the captions and descriptions of a change and its
  type, the change overview strip with its data and panel, and the
  comparison details, review batch and source comparison dialogs.
- `BookProof.Findings` (7 files, 0.9k lines): the Problems panel, the
  findings table and its columns, the validation status text, the
  captions of accessibility rules and validation families, and the
  accessibility findings and validation profile dialogs.
- `BookProof.Navigation/Panels` (4 files, 0.3k lines): the Find panel,
  the result rows and summaries, Search everywhere and the document
  search bar.
- `BookProof.PdfEvidence/Panels` (2 files): the PDF alignment and
  inspector panels.
- `BookProof.Proofing/Panels` (2 files): the proofing dictionaries and
  proofing issues panels.
- `BookProof.Reading/Panels` (1 file): the bookmarks panel.

`ToolPanel` (the named grid every tool panel derives from) and
`TrimmingRow` went to the UI package, which all of these packages
reference.

Review, Findings and Navigation received their own localization catalog
(`ReviewText`, `FindingsText`, `NavigationText`) and layout file
(`Themes/<Module>Layout.axaml`) in this step; PdfEvidence and Proofing
received a layout file next to the catalog they already had. The styles
and metrics of the moved panels left the application's theme files.

Placement decisions (taken by the runner; to confirm with the owner):

- The proofing issues panel shows its rows in the findings table, so
  Proofing references Findings. Findings is the lower package: it knows
  nothing about spelling or dictionaries. The dependency is stated in
  `build/modules.json` and checked by `tests/ci/test_module_build.py`.
- The label of a change in the Find results is built by Review
  (`ChangeDescriptions.SearchLabel`); Navigation's `FindResults.Rows`
  takes the label as a function, so Navigation does not reference
  Review.
- `DocumentPlaceSearch` composes providers of several modules into one
  search and is host composition: it stays in the application's
  `Startup` folder.
- The correction panel records the decision of a reviewed change and
  belongs to Review, not to the shell.
- `UiText.Format` presented a change kind, a validation family and an
  accessibility rule implicitly. The owners caption them explicitly now
  (`ChangeTypeText.Caption`, `FindingCaptions.Caption`), and the host
  formatter calls those captions.
- Captions that several modules show (Footnotes, Text, Changes, the
  three and four part detail patterns) moved to the shared
  `ControlsText` catalog.

Tests that moved with their classes: the Find summary check to
`BookProof.Navigation.Tests` and the validation presentation check to
`BookProof.Findings.Tests`; neither needs a window. The checks that
construct the moved panels and dialogs stay in the GUI suite until the
package suites share a view-test harness.

### Print model move (#649)

The print model left Core for its own headless package
`BookProof.PrintModel` (`BookProof.Module.PrintModel`, 47 files, about
6.9k nonblank lines, namespace `Vipl.BookProof.PrintModel`). Core has no `Print`
folder any more. The package holds what describes a print without
producing one:

- profiles, their files, history and library, the 138 settings with
  their registry, status and precedence, the margins and the author
  style (package root);
- `Paper` (formats, device profiles and their embedded tables), `Sheets`
  (imposition), `Running` (running heads and page numbering), `Matter`
  (front and back matter), `Styles`, `Fonts`, `Preview` (the data of the
  preview and its comparison) and `Pdf` (output files and inspection
  data);
- the print ribbon tables (`PrintRibbons`), which the ribbon package and
  the Print workspace read.

It references Core and the catalog generator only. Its consumers state
the dependency in `build/modules.json`: Preparation (print preparation
reads the profile), the engine `BookProof.Print`, Ribbon, the Print
workspace and both hosts. The package is platform neutral, so the
single-view heads carry it and keep their print settings; they still do
not carry the engine.

Placement decisions (taken by the runner; to confirm with the owner):

- A separate package, not `BookProof.Print`: the engine carries the PDF
  fork and is desktop only, while profiles and settings are read by
  Preparation, Ribbon and the single-view heads. Putting the model into
  the engine would force the fork on all of them. This is the runner
  default for open question 6.
- Not `BookProof.Workspaces.Print`: a workspace module is an optional
  edition part, and the hosts must not reference it unconditionally.
- Core keeps the saved print profile of a workspace as text
  (`WorkspaceState.PrintProfile`). Reading it back through the print
  model (`PrintProfileFile.RestoreSaved`) is a host step next to the
  restoration of the saved rule files, because Core cannot reference the
  model.
- The 83 messages that only the print model raises moved from Core's
  `ErrorText` to `PrintModelText`; the package is headless, so the
  catalog is public and has no module class of its own.

Tests that moved with their classes: the seven Core suites of the print
model (profiles, precedence, inspector, preview, comparison, ribbons and
the paper catalog, about 1.9k lines) to `BookProof.PrintModel.Tests`.
The print fixtures of the shared suite base (`SettingStatus`, the A5
measures, `PrintPlan`, `PrintProfileStating`) moved to
`BookProof.PrintModel.TestFixtures`, which the print model, engine and
contract suites share. Two checks of other packages used one print type
each for half of an assertion; each keeps its own half and the print
suites keep the other (see the runner notes).

### Print interface move (#700, #658)

`BookProof.Module.PrintSetup` belongs to the existing Print area. The shared Studio manifest supplies
its controls, layout defaults and captions even when the Print workspace is omitted. It consumes the
headless PrintModel and the bounded PdfEvidence cache. The desktop engine and its PeachPDF dependency
stay outside the shared interface. The single-view host retains its unsupported-engine adapter.

The package owns the settings inspector, paper and cover pickers, findings, preview, command
presentation and preflight view. The host supplies validated options, paper favorites, fonts and file
selection. The shared UI owns command-key recognition, bitmap decoding and the four titles that
print commands share with Automation dialogs. PrintSetup owns 538 catalog keys, including the names
derived from the settings registry. Saved geometry keys stay unchanged.

When a host rebuilds its layout, PrintSetup detaches the current preview from its old parent
and queues a refresh without replacing the panel. It selects the preview toggles and the comparison
command from the print bindings. Studio supplies the pane frame and applies the resulting command
states through the shell router. The package test exercises all three parent types without a desktop engine.

The package suite covers both Serbian scripts, dynamic labels, command bindings, history isolation,
host layout overrides, preview limits and explicit consent for diagnostic book text. The existing
desktop tests still check the native dialog and rendered output. Single-view checks cover an
edition without the workspace. The remaining window coordination and output adapters are tracked
in #581 and #658. See #699 for the separate PrintModel verification.

### Publishing dashboard and readiness (#683, #600 and #465)

The functional Publishing package owns the committed-book readiness report, check labels, action
selection, cover preview, panel, dialog and geometry. The workspace layout stays independently
versioned. Both hosts obtain the same dashboard through the studio manifest. The host supplies
the active session, validation snapshot and installed commands. The package has no print engine,
validation service or EPUB editor dependency. Absent corrections and output targets have no action.
The existing export command still owns confirmation, draft handling and writes.

The package suite runs the original Core readiness scenarios and a provider availability check.
The App suite retains the publishing ribbon and dashboard interaction checks. A registry entry
records ownership. Issue completion still requires the applicable GitHub checks.

## 12. What could not be assessed

- **Run-time totals.** The command and router totals and the shared-member
  counts are source heuristics. Nothing was observed in a running
  application.
- **Exact unit assignment.** The rule table assigns a few mixed files to one
  unit. For example, the Typography partial carries proofing registrations,
  and `ContentEditing.cs` refreshes every family. Moving a file between units
  changes the edge counts by a few percent, not the components.
- **Build 858.** It was still in progress when measured: InspectCode had run
  for more than 109 minutes. Its totals are lower bounds.
- **Build 868.** The first build with #676 shards was pending, so this
  document has no "after" values for #676.
- **iOS runner.** The `xcode-27` label is recorded as reported. Whether it is
  a standard hosted image was not verified.
- **FR17-TEST.** The repository was not readable from this session.

## Appendix: reproducing the measurements

```sh
# Commands (#471 matrix rows) and print ribbon IDs
dotnet run --project tests/BookProof.App.Tests -c Release -- --command-catalog artifacts/commands.json
dotnet run --project tools/BookProof.CodeMetrics -c Release -- command-matrix artifacts/commands.json --check
sed -n '/Commands { get; } =/,/ById =/p' src/BookProof.Core/Print/PrintRibbons.cs | grep -oE '\( "[a-z0-9-]+"' | sort -u | wc -l

# Projects and packages
grep -nE 'ProjectReference|PackageReference|Compile (Include|Remove)' src/*/*.csproj tests/*/*.csproj

# Platform branches
rg -c 'OperatingSystem.IsBrowser\(\)' src/BookProof.App

# Token calibration (Roslyn): application csharp_tokens
dotnet build tools/BookProof.CodeMetrics -c Release
dotnet tools/BookProof.CodeMetrics/bin/Release/net11.0/BookProof.CodeMetrics.dll --root . --baseline HEAD

# CI runs and jobs
gh api 'repos/VasoliChatGPTOrg/BookProof/actions/runs?branch=main&per_page=60'
gh api 'repos/VasoliChatGPTOrg/BookProof/actions/runs/<id>/jobs?per_page=100'

# Commit spread
git log --no-merges --since=2026-12-04 --name-only --format=@@%h -- src/BookProof.App
```

**Unit rules.** The rules apply to paths under `src/BookProof.App`, and the
first match wins.

- `shell`: `Studio/Shell/**`, the generic `Studio/Ribbon/*` (application menu,
  contextual, galleries, appearance, commands, controls, header, panels,
  workspace ribbon), `Commands/*` (except print, table and validation
  categories), `Dialogs/Services`, `StudioDialog`, `ConfirmationDialog`,
  `TextChoiceDialog`, `Dialogs/Layouts`, `Dialogs/Recovery`,
  `Files/CustomWorkspaceStore`, `Files/NamedLayoutStore`, and every other root
  folder not listed below (`Startup` except credentials, `Status` except
  validation, `Diagnostics`, `Infrastructure`, `Themes`, `Localization`,
  `Shell`, `Workspace/Dock*`).
- `session`: `Studio/Files/*` (except publication),
  `Documents/StudioWindow.Live` and `DocumentIdentity`, `Editing/Drafts`,
  `Editing/History`, `DraftHistory`, `SourceSnapshots`, `Files/*`,
  `Dialogs/Drafts`, `Dialogs/History`.
- `reading`: `Ribbon/Reading`, `Ink`, `Documents/StudioWindow.Reading`,
  `Navigation/StudioWindow.Bookmarks`, `Review/StudioWindow.Annotations`,
  `Documents/Flow`, `Shell/ReadingPreferences`, `BookmarksPanel`,
  `BookmarkNameDialog`, `AnnotationNoteDialog`, `ReadingSettingsDialog`.
- `compare`: `Studio/Review/*` (except annotations, find, validation,
  problems, accessibility audit and draft review), `Review/Decisions`,
  `Review/Classification`, `Navigation/` ChangeNavigation, LinkedScrolling,
  LinkedSelection, Sync, Split and `Sources`, `Review/*` (App),
  `Workspace/Sync*`, `Documents/Comparison`, `CorrectionPanel`,
  `Dialogs/Comparison`.
- `pdf`: `Studio/Pdf`, `Pdf/*`, `PdfAlignmentPanel`, `PdfInspectorPanel`,
  `PdfRegionDialog`.
- `print`: `Studio/Print/*` (except preparation reviews and transform rules),
  `Ribbon/Print`, `Print/*`, `Commands/Print`, `Shell/Panels/Print`,
  `Files/PrintProfileStore`, `Dialogs/Output`.
- `references`: `Studio/References`, Structure `CitationEditing`,
  `CitationLinks`, `CitationUnlinking`, `ReferenceImport` and
  `ZoteroConnection`, `Ribbon/StudioWindow.AuthoringRibbon`, `References/*`,
  `Startup/Credentials`, `Files/LocalReferenceLibrary`, `Dialogs/References`,
  `Dialogs/Coordinates`.
- `lexicon`: `Lexicon/*`, `Editing/Proofing/StudioWindow.DictionaryLookup`.
- `formatting`: `Documents/Formatting`, `Documents/StudioWindow.` Styles,
  Fonts, ParagraphCommands and ParagraphFormatting,
  `Editing/Typography/StudioWindow.Typography`, `Editing/Formatting`,
  `InlineFormatting`, `Ribbon/` DesignGallery and BookColors,
  `Documents/Fonts`, `StylePresentation`, `Editing/DraftStyleOptimizer`,
  `Dialogs/` Designs, Formatting and Styles, `StyleEditorDialog`, and the
  `TypographyDialog`, `UnicodeInsertionDialog` and `TextTransformDialog`
  dialogs.
- `richcontent`: Editing `TableEditing`, `ImageEditing`, `LinkEditing`,
  `ListEditing`, `Footnotes` and `Pages`, `Navigation/Notes`,
  `NoteNavigation`, `BookProof.RichContent/TableCommands`, `Dialogs/` Anchors,
  Notes, Tables, Images and Pages, `SourceLinkDialog`.
- `structure`: `Studio/Structure/*` (except the references files),
  `Navigation/Contents`, `Navigation/StudioWindow.Explorer`,
  `Dialogs/Publication/*` (except readiness and file name).
- `proofing`: `Editing/Proofing/*` (except dictionary look-up),
  `Editing/Typography/*` (except Typography),
  `Configuration/InstalledSpellingDictionaries`,
  `Configuration/PersonalProofingDictionary`, the proofing panels, and the
  remaining dialogs in `Dialogs/Typography`, `Proofing` and `Languages`.
- `findings`: Review `Validation`, `Problems`, `AccessibilityAudit`,
  `DraftReview` and `Findings`, `Ribbon/Validation`,
  `BookProof.Findings/ValidationCategoryCommands`, `Review/ProblemsPanel`,
  `Status/ValidationStatusText`, `ValidationPanel`, `Shell/FindingsTable`,
  `Shell/FindingsColumns`, `Dialogs/Validation`.
- `automation`: `Studio/Automation`, `Ribbon/Automation`,
  `Print/StudioWindow.PreparationReviews`, `Print/StudioWindow.TransformRules`,
  `Dialogs/` Transforms and Preparation, `ReplacementPreviewDialog`.
- `publishing`: `Files/StudioWindow.Publication` and `PublicationPanel`,
  `Ribbon/Publishing`, `PublicationReadinessDialog`, `FileNameDialog`.
- `navigation`: `Studio/Navigation/*` (the remaining partials),
  `Review/StudioWindow.Find`, `Search/*`, `NavigationPanel`.
- `surfaces`: the remaining `Studio/Documents/*`, `Studio/Editing/*`,
  `Documents/*` and `Editing/*`, `Dialogs/Clipboard`, `PresentationDialog`,
  `Dialogs/Source*`.

**Test suite rules.** A suite name (`GuiSuite.X`, `CoreSuite.X`) is matched
against these keyword groups in order:

| Group | Keywords |
| --- | --- |
| print | Print, Paper |
| references | Citation, Bibliograph, Reference, Zotero, Csl, SourceCoordinates, EditionComparison, CredentialStore |
| lexicon | Lexical, DictionaryLookup |
| reading | Reading*, Bookmarks |
| pdf | Pdf |
| proofing | Proofing, Autocorrect, LanguageAndSource, Typography findings |
| findings | Accessibility, Validation, FindingsRegistry, SourceLint |
| automation | Automation, Transform, Rule, MoveElements, HtmlMoves, OcrHeuristic, TextNormalization, Structure detection and review |
| publishing | Publication, Publishing |
| formatting | Style, Typography, Formatting, Fonts, themes and palettes |
| richcontent | Table, Image, Link, List, Footnote, Breaks, PageMarker, PageList, Index, CrossReferences |
| structure | Attributes, Contents, CssCascade, DomStructure, Metadata, Resource, Structure |
| compare | Compar, Change, Review, Sync, Diff, Ocr, Merge |
| navigation | Find, Search, Navigation, SourcePages, Keyboard |
| session | Recovery, Persistence, round trips, History, Files |
| surfaces | Design, Document, Editing, Paste, Source |
| shell | Workspace, Docking, Layout, Ribbon, Shell, Command, the rest |
