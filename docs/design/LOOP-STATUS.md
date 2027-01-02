# Verification and architecture checkpoint

## January verification for #675 and #711

| Main snapshot | Evidence | Scope |
| --- | --- | --- |
| 96fc8cfde | [Checks 2943](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53150160923) and [ten applications](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8284737078) | All 61 packages restored. The platform tests and download checks ran separately. |
| 266d0e6e9 | [Checks 2946](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53174915633) and [ten applications](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8291200062) | All 61 packages rebuilt. Applications recovered the verified input after the automatic trigger did not arrive. No release published. |
| 447d11271 | [Worker sample](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8289017736) and [global review](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53180952997) | 22 workers, 39 packages restored. Multiple UI and test changes contributed to the 47m31s package phase. |
| f66578b5f | [PdfEvidence](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53206152428/job/164764575722), [PrintSetup](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53206152428/job/164769093669) and [composition](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53206152428/job/164772685719) | Only these two modules rebuilt, with 21 and 83 passing tests respectively. The other 59 packages were reused. This row covers only the module phase. |

[Distribution and rollback](https://github.com/VasoliChatGPTOrg/BookProof/issues/673) and [incremental verification](https://github.com/VasoliChatGPTOrg/BookProof/issues/703#issuecomment-8284916450)
have passed their acceptance checks. The [immutable feed pilot](https://github.com/VasoliChatGPTOrg/BookProof/issues/663)
and an isolated shared-contract timing comparison with MOD-01 remain outstanding.
Compare the [same-commit replay](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53138252707/job/164549937145)
before attributing cost differences across unrelated revisions to the impact analyzer.

## Architecture acceptance for #675 — 2026-12-29

[Checks 2881](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847)
passed on attempt 4 and [Applications](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52640788713)
passed on the same main commit, `3490db8941b9dc4dc826ddcaf4be4ead745b8b77`.
The [artifact handoff](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8204066379)
covers version 0.3.0.2881. No release was published.

| Gate | Evidence and limits |
| --- | --- |
| Package boundaries and ownership | [Preparation](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162810618726) checked the registry and contract boundaries. [Print](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162811282193) was the sole module worker. It took 29m50s including 28m03s for the combined cleanup, inspection, build and test step. All 294 tests passed before package promotion. |
| Platform coverage | Eight [macOS package jobs](../CI-ARTIFACTS.md#test-and-analysis-results) spent 37.55 runner minutes on 32 successful suite steps. A step can reuse a verified result. Count actual executions from native test reports. The one-worker result establishes scoped package production only. |
| Editions | Five contract jobs passed. [Reading](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162829597300) ran the contract tests, published and launched the trimmed Linux x64 executable and verified its packages. [Full verification](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52640788713/job/162903493180) covered seven desktop and three portable downloads under the [edition matrix](EDITION-MATRIX-671.md). Reading remains a contract target and iOS a simulator target. |

### Cost including retries

For the Actions jobs API use `filter=all` and paginate both runs. Count each
(job name, start time, completion time) once within a run because later attempts
carry earlier results forward. Sum durations before rounding. Exclude skipped
jobs and four capacity cancellations with no runner assigned. These are raw
runner minutes without billing multipliers.

| Work | Seconds | Runner minutes |
| --- | ---: | ---: |
| Successful Checks jobs retained in the final result | 17,207 | 286.78 |
| Three earlier Windows x64 fallback builds and eight failed gate jobs | 613 | 10.22 |
| Applications, including composition verification | 840 | 14.00 |
| Total | 18,660 | 311.00 |

Elapsed time from the first job start to the final download check was 171m06s
(21:06:33 to 23:57:39 UTC), including queue gaps and retries. The last iPhone
smoke check finished at 23:53:32 UTC. This sample measures delivery through
Applications. The [earlier comparisons](#what-the-server-actually-ran) cover
leaf and shared changes separately. A comparable isolated shared-contract
measurement on the current graph is still needed to quantify the change from MOD-01.

### Remaining acceptance evidence

[Distribution and rollback](https://github.com/VasoliChatGPTOrg/BookProof/issues/673#issuecomment-8255777658)
and [incremental verification](https://github.com/VasoliChatGPTOrg/BookProof/issues/703#issuecomment-8285463093)
are now closed. The immutable feed review (#663) remains open.
[Checks 3055](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/53323481881/artifacts/18476850470)
reused all 61 verified packages on d9d608dbe. The sampled EpubNavigation and
SourceModel inputs were unchanged from a10d19d86. This demonstrates reuse
after integration test cleanup. It does not measure a shared contract change
or establish application acceptance. The Linux comparison found 16 differences
in 17 captures. The
[tool inventory](../TOOLCHAIN.md), [semantic tooling measurements](../AGENT-TOOLING.md#look-up-a-symbol-across-modules-675)
and [module authoring and release guide](../CI-ARTIFACTS.md#adding-a-capability)
describe the supporting checks. Apply this checkpoint only to the tested
revision. Subsequent changes to References tests and PeachPDF need their own evidence.

## Acceptance evidence on main — 2026-12-27

At `54b6f714e`, run `node .github/actions/verification-summary/ownership.cjs` from the root.
It counts nonblank tracked C# lines under `src` once. Tests, tools and AXAML are outside
this measure. The December 16 figures below used a different scope.

| Production C# | Lines |
| --- | ---: |
| Registered packages (61), including Core (137) and Generators (184) | 138,532 |
| Integration, including Studio (6,079), desktop root, startup and platform heads (2,089), other desktop folders (1,416) and dialogs (172) | 9,756 |
| Total | 148,288 |

Packages own 93.4% of production C#. The [registry](../../build/modules.json) covers
all 21 functional areas and gives all 12 workspaces dedicated packages. Some areas
are partial. Registration cannot establish acceptance. StudioWindow still spans
6,047 lines in 118 files. Of the 61 packages, 26 have no downstream consumers.
Core has 57 downstream consumers, so a change to its contract has broad impact.

### What the server actually ran

| Checks | Scope | Fresh workers | Verified in preparation | Worker elapsed | Worker minutes |
| --- | --- | ---: | ---: | ---: | ---: |
| [2753](https://github.com/VasoliChatGPTOrg/BookProof/issues/703#issuecomment-8124066663) | [15 directly changed packages and seven consumers with unsupported generator or XAML contexts](https://github.com/VasoliChatGPTOrg/BookProof/issues/703#issuecomment-8122622563) | 22 | 39 | 47m07s | 214.47 |
| [2765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52167919466/job/161318119223) | Print leaf, 262 passing tests | 1 | 60 | 22m30s | 22.50 |
| [2774](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52177188641/job/161346399741) | Same module inputs, 53s preparation | 0 | 61 | 0s | 0 |

These measurements cover module workers only. The mixed change in 2753 is not an
isolated contract benchmark. For that earlier experiment see the [Composition change
in 1288](MODULE-INVENTORY-644.md#cost-of-changing-a-shared-command-contract-13-december-2026) with 14 of 22 workers
rebuilding. For the current inventory use the [comparison procedure](SEMANTIC-IMPACT-703.md#server-validation)
before claiming equivalent cold and incremental outcomes.

### From checks to applications

For `8478932d3`, [Checks 2742](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097)
reused all 61 packages. Its 33 successful jobs consumed 277.17 runner minutes.
[Applications 2742](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52107061844)
added 16.45 runner minutes across 12 jobs. From the first job start to the final job
completion, including the workflow transition, elapsed time was 106m22s.
The [package handoff](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8120222967)
records verification of the ten packages. No release was published.

The longest stages were [browser](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/job/161106298634)
at 40m07s and [macOS GUI part 1](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/job/161093622035)
at 34m11s. The [MOD-01 baseline](MODULE-INVENTORY-644.md#ci-per-job-build-desktop-apps)
recorded 59.1 elapsed and 165.1 runner minutes for 855. That run failed at Windows
packaging and omitted much of the current platform matrix. The two totals do not
demonstrate an overall speedup. Whole-product tests still verify host wiring,
platform behavior and the exact assembled applications.

## Functional redistribution on main — 2026-12-16

Through [5a3fd74c](https://github.com/VasoliChatGPTOrg/BookProof/commit/5a3fd74c),
all 21 functional areas have registered owners across 49 packages, including
the generator and 12 workspace layouts. Registration alone does not establish
completion. Count a finished area only after its scope and GitHub job are
confirmed. The four platform entry points remain outside the denominator.

| Tracked sources | At the handoff | At 5a3fd74c |
| --- | ---: | ---: |
| App and Core share of nonblank C# and AXAML lines under src | 52.9% | 22.72% |
| StudioWindow nonblank C# lines under App/Studio | 23,299 | 10,609 |
| StudioWindow files under App/Studio | 172 | 160 |

The latest source count is 128,946, including App 12,836 and Core 16,456.
Shell now owns project replacement, confirmation and command routing
(`423588d7`, `6553ce71`, `b1fb92eb`, `69969a4e`). The router keeps active
operations intact during cancellation and picker requests (`8d26f185`).
The explorer uses EPUB-owned commands and the installed keyboard shortcuts
(`e6dc2942`). Navigation rejects stale raw matches and supplies contents
history and note traversal (`8fb25dd4`, `13b8b316`). Review restores the
selected change after comparison (`258e2ad2`). DocumentSurfaces owns the
sample book, split and floating view operations and guide updates
(`03e60b7d`, `2ce1a73d`, `cca7f604`). Reading supplies printed source pages
and clean view. DocumentSurfaces supplies the ink tools. Formatting applies
the font commands (`94639446`, `5a3fd74c`, `986f538b`).

Shell restores project arrangements and named layouts (`bef21bf7`, `fffb6204`,
`8a1a3424`). DocumentSurfaces renders flow, page markers and images in both the
read-only and editable views (`f148f26e`). Reading can now open an independent
chapter (`d11da37b`). Its package contract saves a bookmark in a project whose
Print workspace and newer optional data are unavailable (`2db71263`).
Findings owns the validation report commands (`b1c506e7`). Tab activation,
resource selection, change filtering and button dispatch moved to their
respective controls and Shell (`e13632eb`).

The package graph now includes Publishing (#683), PrintSetup (#700),
Typography (#677), Notes and BlockEditing (#678). Navigation owns contents,
the resource tree and the notes browser. SourceEditing owns selection snapshots
and the checks before a command applies its result. Find is read-only in Navigation until the
editor provides replacement and undo (#684). EpubStructure owns metadata,
resource and package edits (#679). Zotero owns account access, References
owns citation actions (#659), and Shell owns responsive panel layout (#651).
PrintSetup owns the shared settings, preview and output selection (#700).
Review owns comparison evidence, source pairing, the report, correction labels
and their tests. Synchronization owns map caching and scheduling.
EditorSurfaces owns linked Code and Design selections and synchronized
followers (#656). DocumentSurfaces owns common view state and tabs.
SourceEditing owns language commands and draft completion (#654).
Reading owns positions, clean view and its read-only actions (#655).
PdfEvidence owns presentation, alignment, calibration, scan text and marker
selection (#657). Shell owns recovery, draft restoration, workspace import
and design. Ribbon.Contracts owns portable workspace definitions and
Ribbon shares one renderer between preview and live tabs (#647, #651).
ReviewEngine owns analysis, draft validation and semantic comparison
without UI dependencies (#656). EpubNavigation owns table of contents,
NCX, page lists, source pages and marker export (#679). DocumentNavigation
owns source and rendered search, location maps and scan alignment (#684).
These three packages have their own test executables and matrix jobs. Core
locates protected navigation files and preserves optional module data
across editions (#650). BlockEditing owns XHTML joins, anchors and breaks.
SourceEditing applies edits to the original selection, Formatting owns typography
previews, and Automation owns preparation reviews and rule tab switches.
Shell now owns docking headers, region actions, presets and maximization.
Project saves and revision exports share the Shell write gate (#651). PdfEvidence
bounds scan input even without a stream length. Review owns the sync menu and
divider controls. EditorSurfaces owns split preview refresh. SourceEditing
owns both Code views, source lint and XHTML and CSS formatting. Typography owns
author text groups, Unicode scripts and Serbian transliteration. The catalog
generator runs from tools, outside the application. Proofing captures dictionary
terms and applies corrections at typed boundaries (#650, #654, #677, #680).
The Reading contract composes twelve packages with separate settings and checks
the excluded features. EditorSurfaces keeps AvaloniaEdit out of the reader.
Preferences supplies storage to Shell, Reading, Proofing, Automation and PrintSetup.
Shell applies the edition profile to the language, appearance and recent files.
BlockEditing owns tag edits. Proofing owns the scan queue and filters. Desktop credentials ship with the optional Zotero provider
only on desktop. Findings owns validation reports and audit navigation.
All 32 Full module constructors now belong to packages. The host registers
platform dialog and credential adapters. Ribbon owns contextual headers,
standard controls, galleries and the layout picker. Shell owns the quick
access menu, panel aliases, dock commands and placed command search. Proofing
rejects a pending correction after a rescan, even for the same finding.
PrintSetup registers the profile, preview and output actions.
The window still coordinates document lifetime, parts of editing and ribbon,
review and print.

The dictionary now ships its commands, editor and reading placements, dialog
and source list in Lexicon (#653). Shell provides preferences and routes
the active catalog's commands (#646). Navigation owns Search Everywhere (#684).
Formatting owns galleries and paragraph inspection (#677). DocumentSurfaces
owns the role, order, buffers, source header and mode commands of a book pane.
Zoom dispatch uses the active book or PDF through document capabilities (#652).
Shell owns project inputs and recent files. UI supplies the palette, shared
metrics and theme selection. A package states the looks and geometry of its own
controls and dialogs (#649).
Lexicon, Navigation and SourceEditing run dialog checks in a headless module
host. Studio retains the corresponding cross-module interactions (#667).

DocumentSurfaces applies live guides, highlights and margin notes.
Proofing owns row selection, filtering and stepping. Automation opens its
own stage editors. The Publishing dashboard can be omitted independently
of EPUB export. The [CI guide](../CI-ARTIFACTS.md) describes dependency
checks, the source and package modes, contracts, promotion and recovery.

[Build 1610](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49737438956)
tested `858c5779`. Of 49 packages, 26 passed, 11 failed and 12 remained
blocked. Completed module jobs spanned 3,556 seconds and consumed 303.37
runner minutes. This failed run cannot establish a speedup. Corrections
include Preferences `ba6481e5`, PdfEvidence `23988b07`, EpubStructure `90127d45`,
Navigation `399d644a`, Ribbon `e8f75cbd`, Findings `e71d10cb`, SourceEditing
`166a3d94`, DocumentSurfaces `b281a87b`, Preparation `8eaaa0a6`, Review
`ce2288be` and RichContent `357a20de`.

[Build 1645](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49746150237)
tested `ce2288be`. It passed the graph check, reused 25 packages and passed
[Preferences](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49746150237/job/153247549130),
[Preparation](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49746150237/job/153247747642),
[Review](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49746150237/job/153247786069)
and [Workspaces.Print](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49746150237/job/153247747726)
on fresh builds. The final count was 29 verified, 12 failed and eight blocked.
Completed jobs spanned 1,590 seconds and used 128.58 runner minutes.
Corrections include EpubStructure `4af25919`, Navigation `24e3c6b4`,
RichContent `daa9a17b`, Ribbon `5f423e78`, SourceEditing `3b50d2a5`,
PdfEvidence `8407dc57`, DocumentSurfaces `9883585b`, Findings `4b8bf318`,
Shell `4363a359` and `7caafbc2`, Automation `f0cea0f2`, References `e66cde24`
and Print `1e0060a2`.

[Build 1666](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49750328260)
tested `48a6becc`. Of 49 packages, 32 passed, 13 failed and four were blocked.
It reused 27 packages and built Ribbon, DocumentSurfaces, PdfEvidence,
Findings and References. Completed module jobs spanned 1,276 seconds and used
127.00 runner minutes. Seven of 21 owners had all their packages verified.
Run `node scripts/module-timings.cjs --owners` against the jobs for the exact SHA
to distinguish this number from functional acceptance.

Corrections for 1666 include SourceEditing and Automation `22778f42`,
Synchronization `c20be8c0`, EpubStructure `7bc68803`, Navigation and RichContent
`b50626eb`, Shell `05e043c4`, Reading and EditorSurfaces `85a2ae13`, Proofing
and PrintSetup `233f353f`, Print `1e0060a2` and Zotero `d0956967`.
[Build 1679](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49754330631)
tested `af4f0c35`. It reused 23 packages and built
[Print](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49754330631/job/153274195369)
and [Workspaces.Reading](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49754330631/job/153273907398).
Of 49 packages, 25 passed, two failed cleanup and 22 could not start.
Completed jobs spanned 1,578 seconds and used 54.05 runner minutes.
Print alone took 1,507 seconds. The shorter runner time reflects blocked
work and cannot establish a speedup. The cleanup commits were `22a4cae5`
and `c0e12444`. [Build 1694](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49758699351)
at `f148f26e` verified
[DocumentNavigation](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49758699351/job/153289032440),
[UI](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49758699351/job/153288848971)
and [Ribbon.Contracts](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49758699351/job/153289032283).
This run verified 34/49 packages (16 built, 18 reused). Nine failed
and six were blocked. Eight functional areas had every package verified.
Completed jobs spanned 2,007 seconds and used 201.52 runner minutes.
The corrections were Findings `456a06fc`, Automation `8811da80`, PrintSetup
`91081e2e`, DocumentSurfaces `e2e090c5`, Ribbon `458a9412`, SourceEditing
`7bc38d46`, Navigation `b79cbd72`, Shell `d2980447` and Zotero `74d8b5c0`.

[Build 1714](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49765063753)
at `8fb25dd4` verified the [Composition package](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49765063753/job/153309766780)
with command execution modes and the [EPUB structure package](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49765063753/job/153314753183)
with the explorer menu. It verified 34/49 packages, with 20 builds and
14 cache hits. Nine failed and six did not run. The jobs spanned 1,948
seconds and used 250.60 runner minutes.

[Build 1733](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49769987355)
requested integration at `7853a44d`. The module gate verified 36/49 packages
and covered all the packages of nine functional areas. It reused 33 and built
[Ribbon](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49769987355/job/153330782229),
[Review](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49769987355/job/153330956102)
and [Zotero](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49769987355/job/153330998062).
Eight failed and five could not run. The jobs spanned 952 seconds and used
85.15 runner minutes. These incomplete runs had different cache hits and
dependency graphs. Neither gives a full build duration.

| Failed package | Correction on main |
| --- | --- |
| Navigation | `7d142e69` separates the local currency check |
| PrintSetup | `f91fd2be` binds preview commands to the selected actions and simplifies cache and preflight guards |
| Shell | `df321deb` applies the project lifecycle cleanup |
| Findings | `5e88107f` checks the unchanged invalid draft in one pattern |
| Automation | `a5494566` applies the preparation review fixture cleanup |
| DocumentSurfaces | `a9c15b61` applies the surface fixture cleanup |
| SourceEditing | `9d719abb` supplies the XHTML document required by the language selection test |
| Zotero.Desktop | `6b755d2e` handles Keychain update and insertion statuses explicitly |

[Build 1748](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49774084680)
at `efe26e77` includes the first seven corrections and the shared View tab.
The next integration dispatch must include the Keychain change and the
fixture changes through `32996207`. The duplicate inventory now retains
325 test regions and two production regions. No new duplicates were accepted.

With `5db0d5ad` the Reading contract resolves the controls on all three
pages with the reader's actual installed catalogs. DocumentNavigation
uses one position resolver for the status bar and synchronized scrolling.
Fourteen features create 73 dialog requests through IDialogPresenter.
The platform presents and disposes the views. The host supplies storage,
print settings labels and installed publication targets. See `d9edbd8d`,
`38b048b8` and `af4f0c35`.

Synchronization now joins book and scan motions and drops results from
retired sessions. Navigation coordinates the Changes filter with Find.
SourceEditing verifies selected search rows and builds the replacement
batch from the captured search. PrintSetup owns the profile menu.
The host still supplies the live views and the shared command router.
The edition check compares each restore target to its full runtime set,
including the desktop-only exceptions. Integrated evidence remains pending.

[Core passed](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49712066830/job/153134985621)
in build 1514 at `87c46da6`. EpubNavigation and Proofing needed compiler
fixes (`e2376c0c`, `b9ea1831`). The DocumentNavigation, PdfEvidence and
Ribbon.Contracts cleanup patches landed in `e484fba8` and `d13815b3`.
[Build 1532](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49717406135)
covers `21e5490e`, before the Proofing fix and latest pane commands.
[Build 1557](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49723183635)
passed Core, ReviewEngine, EpubNavigation, DocumentNavigation and Ribbon.Contracts.
The fixes for UI, Composition, BlockEditing and Typography landed in
`45b31bc7`, `53da4d0f`, `18d2eb48` and `1a9ab842`.
[Build 1574](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49728174618)
tested `efdaafd1` and published the Composition cleanup in `139f0950`.
The remaining BlockEditing cleanup and Ribbon inspection fixes landed in
`57f80f14` and `eec32253`. [Build 1588](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49733191865)
tested `8760b03e`. The Preferences timeout fix is in `bd5a38e9`, both host
parameter fixes in `9f19aa35`, the DocumentSurfaces and PDF changes in
`786ce316`, the ribbon property fix in `b39c4ea8`, and synchronization in
`1e89a988`. The reviewed XPath and locale paths follow their source packages
in `dcf45dd3` and `e75c7554`. EpubStructure and SourceEditing cleanup landed
in `1c111f17` and `da7d54f7`. Verify these changes on a later SHA.
See [#643](https://github.com/VasoliChatGPTOrg/BookProof/issues/643)
and the [handoff](../RUNNER-HANDOFF.md) before attributing a result to a commit.

## Resumed modularization — 2026-12-15

[Opus handoff and work queue](https://github.com/VasoliChatGPTOrg/BookProof/issues/643#issuecomment-7753127000).
The new PrintSetup package (#700) shares the inspector, preview and preflight across the two hosts.
App and Core together hold 50.9% of nonblank source lines after this move. The denominator remains
21 functional areas. Print still has host coordination and pending verification in #658 and #699.
Check GitHub for the exact SHA, module jobs and integrated verification before closing tickets.

## Earlier modularization checkpoint — 2026-12-15

The domain redistribution under #643 (owner direction of 2026-12-15: a module owns its whole domain) stopped at
the owner's request. Main holds every step, the last one being the print model move (`56f22480`), which was merged
before its full verification: the App and Core hold 52.9 % of 124.7k source lines (58.4 % at the last fully
verified step, `dbc68f57`). The state, the owed verification, the remaining steps and the plan are in
[the opus runner notes](../RUNNER-NOTES-OPUS.md) and summarized in [the handoff](../RUNNER-HANDOFF.md). All of it is
verified locally only; no GitHub run covers these commits yet.

## December checkpoint

[Build 706](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46985315860)
verified `96d6f4ca` with strict Release, 365 Core, 586 GUI and five single-view
checks. The browser site and all desktop distributions were published.
[Windows x64](https://github.com/VasoliChatGPTOrg/BookProof/releases/download/build-0.3.0.706/BookProof-0.3.0.706-win-x64.exe)

A requested whole-source pass at `a7bb1594` is recorded in the
[December source review](../quality/2026-12-source-review.md). It opened TD-28
to TD-42 ([#473](https://github.com/VasoliChatGPTOrg/BookProof/issues/473)–[#482](https://github.com/VasoliChatGPTOrg/BookProof/issues/482),
[#484](https://github.com/VasoliChatGPTOrg/BookProof/issues/484)–[#488](https://github.com/VasoliChatGPTOrg/BookProof/issues/488))
in the code quality epic and one defect,
[#483](https://github.com/VasoliChatGPTOrg/BookProof/issues/483): the browser
head never completes a large EPUB export in Chromium, and the check that covered
it was removed in `3600945` instead of fixed. Runs 725 and 726 pass their test
job and fail that browser job.

#235 and #353 are closed with native and desktop verification respectively.
The [December review](../quality/2026-12-review.md) records the measured snapshot
and the two dependency and persistence findings. GitHub Issues owns active
assignments and verification for later work.

## November checkpoint archive

Active #235 follow-up: 0.3.0.502's native retest confirms the embedded apphost
signature is not a valid resource seal for the generated app bundle. Replace the
strict codesign gate with final-file SHA-256 verification, preserving per-copy
quarantine consent. [Run 503](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46074542515/job/140759401619)
passes all 14 packaging regressions with the real checksum tool; the native
metadata-tamper/startup verifier awaits native execution. First-launch confirmation
is still required before #235 closes. Native run 46076475796 for 0.3.0.503 did
not start either job because GitHub billing/spending limits still block the hosts.

Latest interval check: [run 500](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46045670949/job/140664586969)
at `4afe789` passes strict Release, formatting, 318 Core / 448 GUI, ten packaging /
47 CI policy checks, measurements and clones. Its test-only follow-up fixes the
two obsolete gallery queries reported by run 499 through one shared selector
fixture and actual style-button assertions. Production source is unchanged by
that follow-up. Native macOS verification remains separately blocked in #235.

| Item | Current state |
|---|---|
| Features | 205 of 209 design issues are closed in GitHub. Run 500 reconciles the current owned fixes and debt findings; the next feature checkpoint is 211. GitHub owns stable IDs, area labels and completion evidence. |
| Verified source | `4bcb97fd1b3b83c906376bb15b78b4d8b29809e2` (latest inspected passing test job, run 503) |
| Compiler | SDK 11.0.101, C# 15, net11.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 318 Core and 448 GUI checks, 14 packaging checks, 47 CI policy checks, formatting and both clone checks passed in run 503 |
| Repetition signals | Run 503: application 432,733 syntax tokens / 57,855 nonblank lines / density 7.4796 / p95 25; tests 292,241 / 28,003 / density 10.4361 / p95 32. Source clones: four regions / 206 tokens; tests: 574 regions / 34,834 tokens. Packaging scripts grow outside the C# counter; this is behavior/coverage growth. |
| Other checks | Formatter, typed resources, runner parser, actionlint, icons and feature checklist passed |
| Distribution | All seven packages and four archive checksums are published in [0.3.0.503](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.503) from tested source `4bcb97f`; every desktop job and the final release job succeeded. #235 awaits the user's new native result after correcting the invalid codesign gate exposed by 0.3.0.502. Earlier native run 46040726126 could not start because of GitHub billing. |
| Earlier CI evidence | [Run 44631463637](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44631463637) passed build, formatter, Core, GUI, packaging, CI policy and clone checks for `698359b`, and its seven packages went to the published [BookProof 0.3.0.303](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.303) release. Run 296 had its release draft refused once with HTTP 403 "Resource not accessible by integration", so delivery is recorded per run. [Run 44538790765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44538790765) passed build, formatter, Core, GUI, packaging and CI policy tests on the Linux guest for `913b084`, the first green commit after the package update; its seven packages went straight to the published [BookProof 0.3.0.253](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.253) release. [Run 44460148398](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44460148398) passed build, Core, GUI, packaging and CI policy tests on the Linux guest for `f31aefd`. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020) passed tests and seven distribution jobs on the VMware guests for `f51757a`. [Run for `42d7cfb`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44442150592) is separate. |
| Current verification | [Run 445, test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136802120991) passed all checks for `cc2f257`. All eight owned issues are closed with that descendant evidence. [BookProof 0.3.0.445](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.445) publishes all seven packages and four checksums, including the [Windows x64 EXE](https://github.com/VasoliChatGPTOrg/BookProof/releases/download/build-0.3.0.445/BookProof-0.3.0.445-win-x64.exe). |
| Current authoring batch | #234 and TD-23/24/25 (#236–#238) are closed with run 500 at `4afe789`. They share the Compare command, centralize unchanged Avalonia pins, give the gallery typed state and update the shipped coding skill. #202 records the whole-codebase review at run 490 plus these verified follow-ups. #235's localized first-launch script and six new packaging regressions pass portable CI; its native Mac confirmation remains blocked. #203, #220 and #230–#233 retain their run 490 evidence. |
| Feature batch | REVIEW-10 (#37) retains stable review decisions across unrelated edits and invalidates changed content. #208 presents whole books in Compare while Edit retains resource tabs. Their new and existing regressions pass in run 445, including caret/focus/editor identity and strict viewport alignment. Other runner ownership remains on each issue. |
| Accessibility batch | THEME-10 (#54), THEME-11 (#55), QUALITY-01 (#57) and SAVE-09 (#52) retain run 368 evidence. `VasoliClaude` closed THEME-06 (#53) and EPUB-04 (#40) with run 468; supplied icon geometry is placed and `ReservedIcons` is empty. |
| Quality review | The [November review](https://github.com/VasoliChatGPTOrg/BookProof/issues/202) covers snapshot `1ac3234`; [its report](../quality/2026-11-review.md) records measurements against `e9986a5`, retained pins, resolved findings and run 500 follow-up verification. |

The main Inspector uses themed spacing, margins and CSS preview sizing.
The docking regression verifies these dimensions in the main and floating
windows. PDF consumers and archive tests use immutable `PdfContent`.
Persistence checks still cover input mutation, a later PDF replacement
during saving, and reopening workspaces with and without a PDF.

TD-02 is addressed: workspace tabs are selected by identity, confirmation
prompts return typed choices, and window construction verifies that every
catalog entry and placed command control has a handler. TD-24 removes the final
obsolete pending placement; the pending list is empty. TD-04 is
addressed: in-flight PDF page requests cancel when their source retires, and
the remaining owner-thread serialization, native render and atomic write
boundaries are deliberate. TD-09 is reduced further: the session owns every
PDF rectangle, verification, calibration, page offset, comparison option
and review-state change, and replaces the scan and moves its page. TD-14 is
addressed: language tags are read through named BCP 47 subtag rules, the
language dialog constructor is split by responsibility, and source
completion, source layout, semantic comparison, HTML reference lookup,
replacement preview, design location mapping and workspace restore are split
into named phases. The single Core namespace is a recorded decision. TD-09
also routes book and validation profile replacement through the session, and
validation results record whether they audited an original instead of
holding the live books. TD-09 is addressed: the validation profile is
immutable, the project workspace is session-owned, DOM edits are observed
through the mutation version and workspace saves capture a normalized copy.
TD-12 is accepted as resolved by the owner; a person reviews visual parity
with M08 later. TD-01 is resolved: file writes, the displayed scan, source
column and linked split sizing, the replacement preview, PDF zoom
(`PdfZoom`), dock drop targets and floating tool windows
(`DockDropTargets`, `FloatingToolWindow`), synchronization planning
(`SyncPlanner`), file command availability (`FileCommandRules`), Find
results (`FindResults`) and the Code context menu (`SourceContextMenu`) have
owners outside the window, Core keeps buffers, drafts and history in separate
session parts, and the window only coordinates them with no method above 66
nonblank lines. [Run 44550661818](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44550661818)
passed build, formatter, Core, GUI, packaging and CI policy tests for
`d91f737`; its release draft was refused with HTTP 403, so delivery of that
build is recorded separately. TD-16 is resolved: pickers,
writers, confirmation choices, editor dialogs and appearance settings come
from the composition root, the window has no override delegates, and
[run 44548215885](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44548215885)
passed the test job for `e472f30`. PDFtoImage stays on 5.2.1 because later releases move to
SkiaSharp 4 while Avalonia 12.1 uses SkiaSharp 3.119; a CI check keeps every
SkiaSharp package in the desktop restore on one native release.

TD-13 and TD-17 are resolved: styled properties are generated from
attributed partial properties, a CI clone check rejects new duplicated blocks
in `src` with a list of existing ones that may only shrink, commands keep one
catalog definition including their tone, source edits revalidate through
`SourceSnapshot`, and dialog headings and explanations come from shared
factories. The architecture review lists every owner.
[Run 44628636414](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44628636414)
passed the test job for the generator at `e01d2ab`.

TD-07 is addressed: dialog, PDF, panel, dock, workspace and preview
geometry lives in StudioLayout, and skin-role regressions cover dialogs,
PDF controls, Find, the code surface, icons and the command palette.
TD-15 is addressed by the successful VMware build and native distribution
check. Technical debt is tracked in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200); see also the
[architecture review](../ARCHITECTURE-REVIEW.md) and
[runner handoff](../RUNNER-HANDOFF.md).

TD-19, TD-20, TD-21 and TD-22 are resolved with run 445 evidence: one command
failure policy reports unexpected failures, Linked Split has one axis constructor,
restore/source/search phases have explicit owners, and recurring GUI arrangements
share fixtures. The clone check covers source and tests separately, with lists
that may only shrink. Isolated TD-22 keeps all named cases and assertions and
leaves application source unchanged.
