# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

### 8 December VasoliClaude session (reading, tabs, publishing, moves)

Closed with green test jobs: #441, #604, #619 (build 808), #584, #578 (build 811), #617 once (reopened by
another session). Pending closure, each implemented and passing the full local GUI suite:

- **#579 floating document** (`7ea2b835`) and **#583 view ownership** (`d66fbab7`, `7ea2b835`): build 813 on
  `9419d7ed` ran Linux GUI 714/714 but the job failed on the TD-30 style-class check (fixed in `aa2e0587`) and
  `test-macos` on #617. Close both on the first run whose Linux `test` job is green and contains `aa2e0587`.
- **#600 Publishing** (`9419d7ed` ribbon, `ef789b21` panel, `aa2e0587` style classes): stays open for
  target-specific output profiles and the save/export/reopen walk-through with capture approval.
- **#601 element moves** (`aa2e0587` Core, `24f75dee` editor): stays open for scoped automation (#598) and a
  side-by-side view of both locations.
- **#434 reading flow**: columns, clean screen and theme canvas are on main; open only for touch/orientation
  device evidence (#573, #575). Right-to-left was split into #618.

Lessons: placing a command in a second ribbon gives it a second control, so tests that take
`Commands[ id ].Single()` must name their ribbon (`CommandControls`); run `scripts/check_clones.py` and
`tests/ci` before every push (style classes go through `StudioClasses`).

### 8 December task log (for transcription into issues)

The owner asked for this log so another runner can copy each entry into its
issue. Each entry gives the commit, the local evidence and what still decides
closure. Builds are started by the owner; record the run and test job that
contains the SHA before closing anything.

- **#617 (macOS header overlap) — reopened, fix pushed in `8fb03a52`.**
  `test-macos` failed "Title/search overlap at theme-dark 980" again in build
  809 (`d40f4969`, run 47955195005), after builds 795 (fail), 794/797/808
  (pass). The check ran one dispatcher pass after a theme switch plus a
  narrower window. It now repeats dispatcher and layout passes until the
  header geometry stops changing (at most `HeaderSettlePasses` = 10); the
  assertion is unchanged and its message prints window, title, save and search
  bounds. Local Linux: check passes. Close after `test-macos` passes on a SHA
  containing `8fb03a52`; if it fails again, the printed bounds show which edge
  overlaps. Comment posted on #617.
- **Build 809 desktop (win-x64) 403 — not a code defect, no issue yet.** The
  step "Publish Windows x64 download for manual testing" got HTTP 403
  "Resource not accessible by integration" from POST /releases; build 808 created
  `windows-test-0.3.0.808` with the same code an hour earlier. The fallback
  artifact upload ran as designed. If it recurs, check the repository's
  Actions workflow permissions (Settings → Actions → Workflow permissions);
  this environment cannot read that setting.
- **#529 (TD-30, style classes) — implemented in `6455617e` and `08cfc413`.**
  - Defect: `studio-error`, which no theme declares, was applied by
    ParagraphFormattingDialog, WorkspaceDesignerDialog and three sites of
    PrintSettingsPanel; all now use `studio-file-error`. Also unstyled and now
    fixed: blocking table of contents problems (`studio-danger` → file error)
    and the proofing basis line (`muted` → `studio-muted`).
  - Owner: `src/BookProof.App/Themes/StudioClasses.cs` — 382 selector-backed
    names, 24 markers (`StudioClasses.Markers`, read by GUI tests or by
    DocumentFlowPanel), 3 prefixes (`StudioClasses.Prefixes`). `Text` and
    `ChromeText` take the full class instead of a role prefixed with
    `studio-`. `DocumentFlowPanel.BoundaryClass` and
    `StudioWindow.ValidationStaleClass` were folded into the owner.
  - Dead names removed: 40 `studio-*` names (32+ sites, e.g. the seven
    `studio-style-usage-uses`, `studio-recovery-dialog`, `studio-breadcrumb`)
    plus `reviewed` and `skipped` on change cards, and
    `studio-floating-document-window` from the parallel #579 commit.
  - Check: `test_style_classes_have_one_typed_owner_and_each_name_keeps_its_purpose`
    in `tests/ci/test_architecture.py`. Verified failing with the old
    `"studio-error"` line restored, passing after; it also caught the literals
    that `ed84f40d` (#579) added concurrently. AGENTS.md states the rule.
  - GUI regression: "The paragraph formatting error carries the error role in
    the light dark and system themes" (GuiSuite.DirectFormatting.cs) checks the
    class and the `Studio.Danger` color; it fails on the old class.
  - Local: solution and single-view builds 0 warnings, format clean, CI policy
    tests 121 OK, clone gate unchanged in src (2 blocks), filtered GUI checks
    pass (error role, 14 floating-document checks, long titles). Full GUI suite
    not run locally. Syntax tokens 947118 → 951394 (+0.45%), nonblank lines
    +393, in exchange for typed members replacing 688 string literals.
  - Close after a passing CI test job on a SHA containing `08cfc413`, with
    the GUI capture comparison unchanged (the removed names styled nothing).
- **#620 (TD-75, trim/AOT analyzers) — in progress, two slices pushed.**
  Measure with `dotnet build src/BookProof.Core -c Debug -m:1
  -p:TreatWarningsAsErrors=false -p:EnableTrimAnalyzer=true
  -p:EnableAotAnalyzer=true -p:EnableSingleFileAnalyzer=true` (unique
  file/line/rule triples). Core: 73 at start → 53 after `bdb3b703`
  (ProofingDictionaryFile, StyleLibrary, BookDesignFile, BookPalette,
  BookDesignOrigin) → 41 after `35d2d455` (BookThemeStore, DirectStylesheet,
  BookStyles) → 34 after the CustomWorkspaceFile commit (context declares
  `UseStringEnumConverter = true` in place of `new JsonStringEnumConverter()`;
  Core 612/612, 34 workspace GUI checks pass). Pattern: a private nested `JsonSerializerContext` in the owning
  type with the old options on `[JsonSourceGenerationOptions]`; data read
  under the SavedEntries policy gets a second "Saved…Json" context with
  `RespectNullableAnnotations` and `RespectRequiredConstructorParameters`,
  while writes keep default options, so output and refusals are unchanged.
  Core 612/612 and 43 style GUI checks pass after each slice.
  Remaining Core sites are coupled: `SavedEntries` (generic entry converters
  and `element.Deserialize<T>( options )`), `ValidationProfile.JsonOptions`
  (its own converters, reused by `ReviewProject.Archive` and
  `ValidationReport`), `ReviewProject.Manifest/Recovery` (`ProjectReadOptions`),
  and `RecoverySession`.
  Plan: one context for the project manifest graph that declares the enum
  converter and the entry converters as `JsonConverter` attributes or
  `Converters` on the context, then App (18 sites, incl. the string-path
  Binding in `StudioWindow.DocumentIdentity.cs`) and tests (48 sites, two
  `Assembly.Location`, two reflection sites), then enable the three analyzers
  in Directory.Build.props for net11.0 projects only. Not closable until the
  Release build with the analyzers on reports zero.
- **CI status.** Build 811 (`d66fbab7`): test 709 GUI + 612 Core + 5
  single-view passed, test-macos passed, CodeQL passed; InspectCode and Qodana
  still running at 02:10 UTC. It predates the task commits, so it closes
  nothing above. Build 812 (`7ea2b835`) contains `0fa84344`, `311a8b4a`,
  `c56b7f78`, `d86b987c`, `4a425c90` and `8fb03a52`: use it for #616, #610,
  #542, #539 and #617. TD-30 and TD-75 slices need the run after 812.
- **Still waiting for CI evidence** (from earlier today): #616 (`0fa84344`),
  #610 (`311a8b4a`, also mobile and browser), #542 (`c56b7f78`), #539
  (`d86b987c`, also mobile and browser), #543 and TD-58…63 (#558–#563, need an
  InspectCode run reporting zero; build 811 is the first with the cache and
  `-m:1`), Qodana ≤ 10 after `4a425c90`.
- **Next in #611:** #581 (TD-28, StudioWindow size and mutable state; measure
  first), #620 (TD-75, trim/AOT JSON source generation), #527 audit.

### 7 December inspection runner handoff (TD-43, #543)

Main at handoff: `4afc1062` or later. The owner asked for zero JetBrains InspectCode findings
at HINT level; what is not wanted is configured off with a reason, not left to hint.

- **Gate.** CI job `inspectcode` in `.github/workflows/build.yml` builds the
  solution in Debug first (the tool's own `--build` raced on
  `BookProof.Generators.deps.json`, runs 791/792), then runs `jb inspectcode
  --no-build --swea --severity=HINT`. `scripts/check_sarif.py` fails on any
  finding at all: the shrinking baseline reached zero on 2026-12-07 and, by
  owner decision, zero is now hardcoded (no baseline file; `4afc1062`, #543).
- **Progress.** Notes fell 1458 → 1063 → 41 → 0. The full local run of
  `0872b43c` reported 0 notes and three empty-default warnings, fixed in
  `4afc1062`. No CI run has measured it yet. The CI SARIF artifact cannot be
  downloaded from this cloud environment (artifact host blocked); its log
  prints counts per rule.
- **Deliberate exceptions** live in `.editorconfig` as file-scoped sections with
  their reasons (JSON/`Enum.Parse` catalogs, the styled property attribute, the
  single-view `TopLevel` qualifier, XPath line info, owner sets, `CslStyle.Parse`,
  `TransformPipeline.Walk`). Target-typed `new()` is pinned there as well.
- **Known traps.** StudioWindow sources also compile into
  `src/BookProof.SingleView` (outside the solution): inherited `TopLevel` members
  and usings that only the desktop project provides break it, so always build
  `tests/BookProof.SingleView.Tests` too. Never add `ConfigureAwait( false )` in
  App or tests (Rider's automatic pass broke 16 GUI tests; `bc52600e`,
  `c56e2fba`, `ae74cd12`). Enum `switch` statements must name every value and
  keep a `default` section, or the inspection reports them.
- **Verification on main.** Local: Release build and single-view build with 0
  warnings, format and clone gates clean, Core 612/612 at `68243c52`. Full local
  GUI suite on the merged area passes (`9e2ba971`): 697/701, of which three were
  repaired in `88b244b6` (#441 put View commands on the Reading ribbon too) and
  one ("Review selected changes…") fails only under heavy load and passes alone.
  Not run in full after `68243c52`; filtered GUI checks for its areas were run
  at handoff.
- **CI.** Actions does not start for this runner's pushes; the owner starts runs.
  Build 793 (`0a658f2e`) passed tests, CodeQL and Qodana, failed only InspectCode
  on one test warning (fixed in `1a438072`). Build 794 (`199af93d`, the #441
  push) failed the three ribbon-ambiguity GUI tests fixed in `88b244b6`. No run
  has tested `0028dafb` yet.
- **Qodana.** `scripts/qodana_ratchet.py` requires a fall of 100 problems per
  counted run from the `QODANA_BASELINE` variable (1128 after build 793; build
  794 on `199af93d` counted 1138 and failed). Owner decision 2026-12-07: the goal
  is zero; up to 10 problems pass the build but are printed as a warning and
  remain mandatory to fix. `qodana.yaml` now builds the source generators in
  its bootstrap, since 794's sanity check (103 compiler errors) and its missing
  styled property fields (24) and redundant partial modifiers (12) suggest it ran
  without generator output; unconfirmed. Findings only Qodana reports: XML/HTML
  highlighting (8), unknown attribute (2), missing `lang` (1), taint rules
  CommandInjection (6, likely the crash probe in `CrashReportChecks.cs`) and
  XPathInjection (4, user-authored structure XPath by design), a protected
  member in a sealed class, two nullable warnings and four Roslyn CA rules.
  `qodana.yaml` now excludes `samples`, `docs/design` and the upstream CSL
  locale files with reasons, which should cover most markup findings. The
  SARIF artifact cannot be downloaded here; the Qodana Cloud report link is in
  the job log.
- **8 December (build 808, `9e9a1aad`).** InspectCode was cancelled at the
  90 minute limit still in solution-wide analysis (runs 807 and 793 completed in
  61 and 75 minutes). A `--project` run still analyzes the whole solution, and
  turning off Roslyn analyzers changed nothing locally, so the job now restores
  and always saves ReSharper's `--caches-home` with `actions/cache`, gives the
  step 150 and the job 180 minutes, and `check_sarif.py` annotates each finding
  with file and line (run 807 printed only "12 findings"). Whether the cache
  shortens the analysis is unmeasured: compare the next two runs' step times.
  Qodana counted 27 (12 new, 15 unchanged) against the tolerance of 10; the 12
  new ones, named by the check-run annotations, were fixed in `80578c5c`.
  Qodana annotates only new problems, so `qodana_ratchet.py` now prints every
  counted problem; read the 15 unchanged ones (XML highlighting 4, protected
  member in a sealed class 1, CommandInjection 6, XPathInjection 4) from the
  next run's "Qodana problem:" lines. The taint rule IDs could not be looked
  up (jetbrains.com does not resolve here); exclude the by-design XPath and
  crash-probe findings in `qodana.yaml` only with their exact IDs and reasons.
  Qodana's sanity check still reports 36 compiler errors in the print sources
  (PeachPDF references), not counted in the gate.
- **Build 809 (`d40f4969`).** InspectCode failed in 19 s: the parallel Debug
  solution build raced on `BookProof.Generators.deps.json`; `3439e01a` builds
  it with `-m:1` like every other job. Build 811 is the first run with it.
- **Task by task (owner request of 2026-12-08).** Closed with CI evidence from
  build 808 (`9e9a1aad`): #582, #612, #613, #614, #615 (test job: 707 GUI checks,
  17 captures, CI policy) and #537 (browser job: large export in all three
  engines). #616 (TD-74): the cause is not capture order. #467 hoisted the
  dictionary dialog's column-first `Place` into `StudioDialog`, where it hid the
  global row-first `StudioControls.Place` in every dialog, so eight dialogs and
  the palette rows drew their parts over each other; the fix removes it, with
  GUI checks that fail on the old code. #610: SingleView regression check added.
  #542 (TD-42): the ZIP calls were already asynchronous; CA1849 is now enforced
  in Core and its three `MemoryStream.Write` sites await `WriteAsync`. TD-58 to
  TD-63 and #543 close once a CI InspectCode run reports zero; TD-59 and TD-63
  rules are now in AGENTS.md and the C# skill. #539 (TD-39) is being measured.
- **Next.** Start a CI run on main; fix anything InspectCode or Qodana names,
  then continue the open TD issues in #611. All work is on main.

### 6 December final runner reconciliation

Latest inspected source: `7df327bc004fd623255f2472fa693dc664f79655`. [Fable archive](https://github.com/VasoliChatGPTOrg/BookProof/blob/7df327bc004fd623255f2472fa693dc664f79655/docs/RUNNER-NOTES-FABLE.md) · [Opus archive](https://github.com/VasoliChatGPTOrg/BookProof/blob/7df327bc004fd623255f2472fa693dc664f79655/docs/RUNNER-NOTES-OPUS.md). These are immutable snapshots; new evidence belongs in the current runner notes and linked issues.

- Latest completed successful desktop run at reconciliation: [776](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47552849938) on `ec38fbd7`. Build [784](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47641841680) and mobile [66](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47641645722) failed before the final merged launcher fixes. Build [785](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47664953112) and Qodana [1](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47665133797) were in progress on `628b4c82`, which predates the final Opus cherry-picks. A new CI run on a descendant of `7df327bc` must verify the merged tree; do not close new fixes on an older run.
- #580 closed on historical fixes `68a6a9d8` and `53233bf3`, passing descendant build 776, and 64/64 local loaded checks. Fable #582, #558, #599 and #610 remain open; #612–#615 track the four already implemented technical-debt refactors awaiting CI. #616 tracks the unimplemented capture-order defect.
- Opus cherry-picks `a80e388c`, `f60d0313`, `b2a9460c`, `bb1e3567`, `f2cb34b7`, `7a2514ab` are on main but not verified together. #451/#452 native review, #453 archive comparison test, #537 browser export, #610 launcher, #442/#443 print diagnostics. Prioritize build/format/clone failures, browser regression and mobile builds, then remaining #453 UI and #452 owner decision. #543 Qodana evaluation pending.
- Active code quality epic is #611 (historical #200 closed); the checklist includes #612–#616. The stopped Opus runner's active labels are cleared, runner provenance retained. Earlier historical issue numbers and evidence below are retained, not current ownership.
- The owner must still choose scene-break validation policy and whether Qodana meets #543's policy. Native simulator/emulator/device execution is unverified.

### 4 December Opus handoff

[Desktop build 759](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47393640642)
tested main at `5bcf80581c01b0e16372b32c2e833f89d70517bf`. The
[Linux test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47393640642/job/145253391448)
and [macOS test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47393640642/job/145253391626)
each passed 522 Core and 668 GUI checks. Linux also passed five single-view
checks, 17 approved capture baselines, 14 packaging checks, 83 CI policy checks,
formatting and clone checks. Browser and release jobs track distribution separately.

- Bibliography validation `9d740954` and immediate-open synchronization
  `53233bf3` are on main and passed build 759. The local GUI run passed 668 checks
  and matched all 17 approved baselines. `50a1fcdc` adds Design insertion
  coverage for #393 and compares the editing endpoints when the viewport
  refreshes or a raw source offset is absent. The targeted Design and Code
  bibliography checks and the Design citation check passed locally. The
  remaining bibliography settings and References-workspace scope stay open.
- TD-66 (`68a6a9d8`, #520), TD-67 (`53233bf3`, #523) and TD-68
  (`5fee7863`, #525) are ancestors of the tested commit. The issue endpoints
  returned HTTP 404 from the connected account, so the test evidence is recorded
  here. #522 (`6f0f6d3b`, `24628b4f`) also returned 404 and remains a slice of
  the larger print engine #417.
- [Mobile run 56](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47393640658)
  at the same commit passed the Android APK and arm64 iOS simulator builds.
  `7419eac9` adds the UIKit scene manifest required by the iOS 27 SDK and relies
  on Avalonia's existing scene delegate. Simulator launch, emulator/device
  behavior and signed device execution still need verification for #518.
- #470 and #464 are on main through `488ec8f5`, with 14 owner-approved
  baseline updates for the Problems panel and EPUB ribbon. Both desktop test
  jobs and the browser job passed in
  [build 764](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47407316233).
  The shared result registry and remaining accessibility and correction
  integration stay open.
- #454 landed as `3ce8ef75` with the text rule editor and one-step Apply.
  Rule persistence, import and export, and remaining Automation integration
  stay open. #444 landed as `3f4c970f` with profile findings and author CSS
  sources in the Print inspector. Typed assets and dependent-view verification
  stay open. The full local Core suite passed at each checkpoint, with 525 checks
  for #454 and 528 for #444. Their focused GUI checks and 17 approved baselines
  passed. Both commits passed [build 769](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47450933037).
- The exact build 764 x86 package failed at SkiaSharp `SKTypeface.FromStream`.
  `570ca4a2` aligns managed and native SkiaSharp at 4.151.1 on Windows x86 only.
  [Build 765](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47449035149)
  passed both desktop test jobs and all seven desktop packages, including
  [standalone x86 verification](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47449035149/job/145459369719).
  The [published release](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.765)
  includes the verified Windows x64 and x86 executables. Native Intel and Apple
  silicon both passed the [release-specific launch verification](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47453451862).
  [#514](https://github.com/VasoliChatGPTOrg/BookProof/issues/514#issuecomment-7428135621)
  closed with this passing desktop test job, all seven packages and native smoke tests.
  [#515](https://github.com/VasoliChatGPTOrg/BookProof/issues/515#issuecomment-7428248205)
  closed with desktop, browser and mobile upgrade evidence.
- #489 (TD-43) and #526 (TD-69) also return HTTP 404 to the connected account.
  `2abdbad8` fixes #526. The historical Zotero ribbon pair now fails with 462
  of its 893 changed pixels in one comparison region. Two GUI comparison
  regressions and all 17 approved baselines passed locally. The same baseline
  comparison passed in [build 772](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47458380577).
  That run's separate #409 stale-marker test failed and was corrected in
  `673becaa`. Its verified [Windows x64 test executable](https://github.com/VasoliChatGPTOrg/BookProof/releases/download/windows-test-0.3.0.772/BookProof-0.3.0.772-win-x64.exe)
  was still published.
- #489 remains on the local `handover/resharper-inspection` branch at `313f2d34`.
  Its six baseline-policy tests passed. The Release build now resolves PeachPDF
  through its compiled assemblies. The environment restart interrupted the
  full InspectCode run before it could write a complete SARIF report. Generate
  the initial baseline from a completed run on current main before enabling
  the gate. The empty baseline is still a placeholder on that branch.
- #516 and #518 retain mobile runtime verification. `4dabe8e7` sets the iOS
  deployment floor to 17. The PDFium framework linked by mobile build 59
  declares that floor for the simulator and device. The Android APK contains
  the three native graphics libraries for arm64 and x64. The four mobile
  policy checks passed. [Mobile run 62](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47480373729)
  built the Android APK and iOS simulator app from the amended target.
- #451–#453 have Core work on main and need their native UI. #385 still needs
  native secure credential storage. #391 still reports unsupported CSL options
  including given-name disambiguation, as documented in the citation model.

The [December checkpoint](design/LOOP-STATUS.md#december-checkpoint) records
build 706, the verified Windows x64 download and the December quality review.
Native Intel and Apple silicon verification closed #235 after checking the
published 0.3.0.683 archives, and desktop build 703 verified and closed #353.

A requested whole-source review at `a7bb1594` is recorded in
[docs/quality/2026-12-source-review.md](quality/2026-12-source-review.md). It
opened TD-28 to TD-42 (#473–#482, #484–#488) in the code quality epic, and #483 for the
browser head's large EPUB export, which never completes in Chromium and whose
only check `3600945` removed instead of fixing. Fix #483 before taking new
feature work: runs 725 and 726 pass their test job and fail that browser job.

## Earlier verification

Priority follow-up #235: the user retested 0.3.0.502 on macOS x64. The launcher's
strict codesign gate failed with `code has no resources but signature indicates
they must be present`. The .NET apphost signature predates bundle construction;
the inspected 0.3.0.500 archive has an unbound Info.plist slot and no resource
envelope. Source for 0.3.0.502 changes only Markdown from that tested payload.
The follow-up replaces that incorrect gate with a SHA-256 manifest generated
after the final app files and metadata are staged, with its digest sealed into
the launcher. Real-shasum regressions cover
healthy bundles with that signature limitation, modified/missing files, malformed
or missing manifests, consent/refusal and escaped filenames. The native verifier
also tests modified metadata before its positive launch. Corrective
[run 503 / test job 140759401619](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46074542515/job/140759401619)
passes at `4bcb97fd1b3b83c906376bb15b78b4d8b29809e2`: zero warnings/errors,
formatting, 318 Core / 448 GUI, all 14 packaging / 47 CI policy checks, measurements
and both clone checks. All desktop jobs and publication succeeded: seven packages
and four archive checksums in [0.3.0.503](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.503).
The user's new native first launch remains pending; no local suite/build ran.
Native [run 46076475796](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46076475796)
was dispatched for this exact tag and corrected source. Neither Intel nor ARM64
job started: GitHub again reports failed payments or a spending limit. Keep #235
open until an actual native result; the user was asked to test both the launcher
and the approved app's normal entry. Do not retry billing-blocked jobs repeatedly.
Static Python/rendered-shell syntax and EN/SR catalog parity pass. Against
`833a68a`, application tokens/nonblank lines remain 432,733 / 57,855 (density
7.4796, p95 25); test C# tokens remain 292,241 while Python coverage adds 44
nonblank lines (27,959 → 28,003; density 10.4525 → 10.4361; p95 32). The three
packaging/verification scripts add 36 nonblank lines outside the C# syntax scope.
This is packaging/coverage growth, not a code reduction.

On 2026-11-27 main was verified at `4afe7896ce21ff0fd95fee5fb8710bf34b51a202`.
That batch's [run 500 test job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46045670949/job/140664586969)
passed Release with zero warnings/errors, 318 Core and 448 GUI checks, formatting,
ten packaging and 47 CI policy tests, measurements and both clone checks.
Application: 432,733 syntax tokens / 57,855 nonblank lines / density 7.4796 / p95 25;
tests: 292,241 / 27,959 / density 10.4525 / p95 32. Source clones remain four
regions / 206 tokens; tests 574 / 34,834. All seven packages and four archive
checksums are published in [BookProof 0.3.0.500](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.500)
from that exact tested source. Merge `1f9339a` has the same Git tree hash as
`4afe789`; it introduces no file changes. This reconciliation changes Markdown only.

The owned #234 and TD-23/24/25 (#236–#238) are closed with that passing descendant.
#203, #220 and #230–#233 retain their run 490 evidence at `1ac3234`.
#217 remains closed with the previously recorded run 468 evidence. Other runner
issues remain theirs even when this run contains their implementation. #234 now routes
Semantic Text through the existing Compare-mode command and removes its obsolete
pending placement. One GUI regression preserves three-way mode, an invalid draft,
book identities and committed history when returning from Edit; it passes in run 500.
#202's whole-codebase review uses the run 490 baseline and records its follow-up
verification separately at run 500 in `docs/quality/2026-11-review.md`.

The user's new priority is #235: Firefox's downloaded macOS x64 package reports
“BookProof is damaged” before launch. The release archive matches its published
SHA-256 (`d8212c2037f850e0b62d8cccdb254f2b8b665ac30ad5ff01ebea8dd8f16e0e33`);
its apphost's 22 SHA-256 code pages match the ad hoc signature. This does not
establish Apple Developer ID/notarization or a native Gatekeeper pass.

#235 gives the macOS launcher localized first-launch consent. It verifies the
executable with codesign, refuses noninteractive or declined quarantine approval,
and removes quarantine only from its own app bundle after explicit consent.
Six additional packaging tests cover the shell decisions, arguments and paths
with spaces; existing archive tests verify the generated localized launcher.
The manual `verify-macos.yml` workflow checks an exact released archive on Intel
and ARM64 macOS hosts, including native startup/version/crash-report metadata.
Its native run for 0.3.0.492 was blocked before either job started, as recorded
below. No local build or suite ran. Python/shell/YAML syntax, catalog parity and
all ten portable packaging tests pass; native verification remains blocked.
Against `6e7da23` (the other runner's overview-click test fix was retained):
application: tokens 427,711 → 427,939; nonblank lines 57,207 → 57,243; density 7.4766 → 7.4758; p95 25 → 25.
tests: tokens 289,736 → 289,736; nonblank lines 27,664 → 27,767; density 10.4734 → 10.4345; p95 32 → 32.
Python packaging coverage adds test lines outside the C# syntax-token count;
the density change is coverage growth, not code reduction. C# clone scopes are
unchanged by #235. The run 490 baseline has four source regions / 206 tokens and
574 test regions / 34,834 tokens. Initial run 481/485 compilation errors were
fixed before this verified baseline. Refresh ownership before taking more work;
never close another runner's issues.

#234 measurement against `a4b5372`:
application: tokens 427,939 → 427,937; nonblank lines 57,243 → 57,242; density 7.4758 → 7.4759; p95 25 → 25.
tests: tokens 289,736 → 290,019; nonblank lines 27,767 → 27,789; density 10.4345 → 10.4365; p95 32 → 32.

TD-23 / #236 addresses the review's four copied Avalonia framework pins. One
`AvaloniaVersion` MSBuild property now owns Desktop, Fluent, Inter and Headless;
all resolve to the same unchanged 12.1.6 release. Static XML resolution confirms
all other declared package versions are unchanged too. Application/test C# and
its syntax-token/nonblank-line scope are unchanged; this is build configuration
ownership, not an application code reduction. Existing GitHub restore/build/GUI
and native-dependency checks pass in run 500. No local build or suite ran.

TD-24 / #237 removes the implemented gallery ComboBox's fake pending-command ID.
`StyleGalleryPresentation` carries its content, typed choice and actual command
registrations, and `RibbonPanel` owns the complete current presentation from its
constructor. Replacements retire the old real command controls; selector updates
no longer cast controls recovered by a string key. There are no remaining pending
command placements. One GUI regression refreshes the gallery and applies a named
style through its current selector while checking registration retirement. Static
parsing, formatting, clones and GitHub execution pass in run 500. Against `93296ec` (the other runner's moved-footnote comparison was retained):
application: tokens 432,744 → 432,733; nonblank lines 57,857 → 57,855; density 7.4795 → 7.4796; p95 25 → 25.
tests: tokens 291,863 → 292,258; nonblank lines 27,923 → 27,955; density 10.4524 → 10.4546; p95 32 → 32.

#235's first-launch fix is delivered in 0.3.0.492 and retained in 0.3.0.500. Native workflow run
[46040726126](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/46040726126)
was dispatched for that exact tag, but neither macOS job started: GitHub reports
failed account payments or a spending limit. No native verification pass is
claimed; keep #235 open until an actual native result. The manual workflow is
ready for rerun after billing/runner availability is restored. Continue independent
work; do not change account billing or another runner's ownership.

The whole-codebase review #202 is recorded in `docs/quality/2026-11-review.md`
against the confirmed run 490 snapshot, with the earlier `e9986a5` measurements,
retained dependency reasons and all findings linked. TD-23/24/25 and #234 are
verified and closed with run 500; #235 remains blocked on native verification.
The five-task interval was respected before the routine CI inspection. No free
feature or bug remains; the unassigned #201 requires human visual sign-off.
Refresh live ownership before taking new work. Inspect only the latest main/push
run and preserve the other runner's moved-footnote work.

TD-25 / #238 updates the repository BookProof skill and its downloadable ZIP to
#216's approved global status bar. Their bytes match; the design README remains
authoritative. No C# or application behavior changes. Cloud-installed skill copies
are managed separately. This is a documentation correction with static archive
verification and passing descendant run 500; no local build or suite ran.

Run 499 at `ae23265` passed strict Release, formatting, 318 Core checks, ten
packaging and 47 CI policy tests, measurements and clones. Two of 448 GUI checks
failed because older gallery tests still queried the removed `apply-style-choice`
command ID. The follow-up keeps production source unchanged: a shared fixture
finds the displayed gallery selector, and retirement checks inspect the real style
buttons. Follow-up `4afe789` passes all 448 GUI checks in run 500, including both
older cases and the new #234/#237 regressions. The test-only correction changes
292,258 → 292,241 syntax tokens and 27,955 → 27,959 nonblank lines, density
10.4546 → 10.4525 and p95 32; production source is unchanged.

The optimizer preserves author markup through lexical stages and a conservative
computed-appearance/text proof. Code cleanup folds into its latest draft Undo;
Design cleanup is deferred to Apply to retain its active DOM nodes. Apply keeps an
unnormalized captured candidate when a newer draft arrives, preserving its class
definitions. CSS/OPF transformations retain current native Code carets through the
buffer's synchronous mapping event, and map stored readings through the session.

Against `56704cc`, application syntax tokens grow from 404,708 to 423,270;
nonblank lines from 54,541 to 56,665, density 7.4203 to 7.4697 and p95 stays 25.
Tests grow from 280,247 to 286,347 tokens and 26,781 to 27,356 nonblank lines;
density is 10.4644 to 10.4674 and p95 stays 32. The feature grows overall.
Clone checks retain four source regions / 206 tokens and 578 test regions /
35,099 tokens, with no new allowed clones. No local build or suite ran.

#217's compact Home, dedicated Styles gallery and book theme sets are closed
with the recorded run 468 evidence below. Its five Core and four GUI regressions
retain identity, direct/imported formatting, library/export/history, refusals,
responsive controls, Find, dialog cancellation and stale drafts.

Source `cc2f257811a22cd520e06d1f616d3ff23a25b017` passed the strict Release build with zero warnings/errors,
formatting, 288 Core and 419 GUI checks, four packaging checks, 47 CI policy
checks and both source/test clone checks in
[run 445](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136802120991).
All eight issues claimed by `VasoliChatGPT` in this batch are complete and closed
with that descendant test-job evidence:

| Issue | Result | Implementation |
|---|---|---|
| #37 / REVIEW-10 | Stable review decisions are retained across unrelated edits and conservatively invalidated when their baseline/content changes | `afe3b70` |
| #204 / TD-19 | One localized command failure policy, nonfatal crash reports for unexpected errors and silent cancellation | `2a32c41` |
| #205 / TD-20 | Shared Linked Split axis construction and proportional minimum ownership | `7ecf7df` |
| #206 / TD-21 | Named restore, XML/CSS reading and search phases; immutable search inputs | `dabccd2` |
| #207 / TD-22 | Shared GUI fixtures and separate shrink-only source/test clone lists | `e4f35c6` |
| #208 | Whole-book Compare tabs and spine-wide content, retaining Edit resource tabs and auxiliary Code access | `90917b1` |
| #218 | Persistent generated direct CSS, cascade conflict checks and visual b/i preserving author semantics | `74f19d1` |
| #219 | Explicit checked-property named-style promotion with proven redundant-override cleanup | `c13e97b` |

`VasoliClaude` closed #213, #214, #210, #211, #212, #38 (REVIEW-12), #61 (QUALITY-07) and
#62 (QUALITY-08) with the same run 445 test job; their commits are `7e0fefc`, `622d92f`,
`885164a`–`0f4e2c7`, `2e6ce4a`, `6949fbc`, `a22efc5` and `2c46c32`. `DraftPolicy` owns the
pending-draft rules for corrections, transactions and Undo; `WorkProgress` reports and cancels
long operations; `LargeBookBudgets`/`LargeWorkBudgets` hold the large-input budgets.

Source `fff10b4361dd9561597ef86304892f0c85d16727` passed the Release build, formatting,
Core, GUI, packaging, CI policy and clone checks in
[run 468](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/45842841375/job/139989295993)
(locally at the same commit: Core 294/294, GUI 431/431). Its Windows desktop jobs never ran
because the Windows guest went offline. Delivery is recorded for descendant `84caf32`:
[run 472](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/45913807881) passed its
test job, built the Windows packages on `BP-WIN-RUNNER` (both standalone x64/x86 EXEs passed
`--verify-distribution`) and published all seven packages and four archive checksums as
[BookProof 0.3.0.472](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.472).
`VasoliClaude` closed these issues with the run 468 test job:

| Issue | Result | Implementation |
|---|---|---|
| #40 / EPUB-04, #53 / THEME-06 | Every supplied icon is placed; `ReservedIcons` is empty | `f4f220e`, `eada87c`, `509d4f9` |
| #209 | Divider sync control; navigation by viewport readings only when the reading moved | `77dbc13`, `c924c34`, `7d05e18` |
| #221 | Parser-implied elements have no source start (`DesignDocument.SourceStart`) | `6def199` |
| #222 | Repeated recovered errors grouped into counted `BookProof-error-*` reports | `59e301c` |
| #216 | View panel toggles, document context in the global status bar, window chrome on the ribbon tab row | `cbde657`–`fff10b4` |
| #223 / UI-14 | Search Everywhere over actions, text, structure, files and changes | `84bf36b`, `a4bed73`, `fe65dba` |

Runs 464–467 found three shell regressions that are now covered: AvaloniaEdit's caret
bring-into-view request scrolled the stacked Code view's outer viewer (`ReplaceCaretLineRequest`
answers it inside the editor), the primary Export command lost contrast while hovered, and the
ribbon remembered its last focused command as its Tab entry point (it now re-enters at the
selected ribbon tab). #63 (QUALITY-09, `fcb754c`) passed the same job but stays open for the
manual macOS pass in `docs/PLATFORMS.md`.

#209 was reopened after a user test of 0.3.0.472 with the #215 Kant corpus: the compared
panes scrolled independently, and the divider control sat at the top of the divider with
its hover lock unreachable. The comparison of the whole HTML against the 18-file EPUB took
about 20 s (Myers diff over 63k against 165k tokens), and every scroll cancelled the
navigation map build that synchronization waited for. Large comparison regions are now split
at common unique tokens (`ComparisonEngine.DiffTokens`, exact diff up to 4,000 tokens), and
one background map build serves every request until its inputs change. The divider control
sits in the divider's middle with Sync now, a lock that stays visible, and an options menu.
The corpus files are not committed: `GuiSuite.KantCorpus.cs` verifies their SHA-256 and runs
only when `BOOKPROOF_KANT_CORPUS` names their folder (with the old code the EPUB followed
22 s after continuous scrolling; now 0.2 s).

The earlier handoff counted 194 of 197 design issues closed before #209 was
reopened. That count is historical; use live issues for ownership and scope.
The user resumed outstanding work, including the unassigned TD-18 item.

The same tested source includes CI follow-ups for clipboard semantics, generated
CSS metadata, checked-field validation, content-selection revisions, typed input
refusals, language catalogs and runtime ownership during language handoffs. Code
synchronization retains caret/focus/editor identity, maps composite viewport
positions without adding a native Y offset twice, and its regression waits for
the current operation when queued callbacks replace an earlier task. No assertion
was weakened. No local build or suite ran.

Application scope is 383,757 syntax tokens / 51,472 nonblank lines
(density 7.4556, p95 25); tests are 266,490 / 25,601
(density 10.4094, p95 31). The feature range grows overall. TD-20 removes
one layout policy copy; isolated TD-22 reduces tests by 3,150 tokens and 197
nonblank lines with `src` unchanged. Current clones are four source regions /
206 tokens and 585 test regions / 35,452 tokens. Later baseline shrinkage also
reflects changed test contracts and is not all structural reduction.

All seven packages and four archive checksums are published in
[BookProof 0.3.0.445](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.445)
for `cc2f257`. The isolated Windows x64 EXE passed `--verify-distribution`
in [its native job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44889460397/job/136804177302).

The user's latest request was to finish the owned backlog before taking more
work. None of the eight remains open. Earlier routine cadence was at least five
issue implementations between CI inspections, checking only the latest build
and fixing its failures. Never close or take another runner's assigned issue.
Terminal Git transport works. Earlier API publication used a leased fast-forward;
preserve the shared main history.

Two runners work in parallel: `VasoliChatGPT` and `VasoliClaude`. Take only
unassigned issues, assign yourself first, and leave the other runner's assigned issues alone.
THEME-10 (#54), THEME-11 (#55), QUALITY-01 (#57) and SAVE-09 (#52) are closed with
[run 368](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44749991968/job/136335586504);
THEME-06 (#53) was closed with run 468 once its reserved geometries were
connected. `VasoliClaude` closed VALID-01/02/05/07 and SAVE-03 (#47–#51) with run 379 and
EPUB-09/10 (#45, #46) with
[run 395](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44799020286/job/136509807600),
whose `3acc45f` also makes the source pane role check compare each role with its own text
width (the Draft role is narrower than Read-only). EPUB-08 contents editing (#44),
EPUB-07 attribute editing (#43) and EPUB-03 file operations (#39) retain their
individual completion evidence on GitHub. Book structure commands live in `Studio/Structure`, package writes go
through `PackageDocument`, and Metadata, Contents, Attributes and file name dialogs share
`StudioDialog.ScrollingForm`.
Technical debt is tracked as `technical-debt` issues in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200).
TD-12 records the owner's accepted resolution and a later visual review;
TD-18 remains open. TD-19–TD-22 are closed with run 445 evidence. The *Open code quality review* workflow opens a review issue with the
checklist of what to inspect on the first day of every month; run it by hand at
a ten-feature checkpoint. The
[architecture review](ARCHITECTURE-REVIEW.md#established-owners) lists the owner
of each recurring pattern.
[BookProof 0.3.0.445](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.445)
is the last confirmed complete publication, with seven packages and four archive
checksums for `cc2f257`. Check
tests and the final release job separately for each new source commit.
The monthly quality workflow was dispatched for checkpoints 161/171 in
[run 44808175054](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44808175054).
Run 296 had its release draft refused once
with HTTP 403 "Resource not accessible by integration", so check the release
job of each run and record delivery separately from tests. Take the next feature from the [open design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign). Each feature gets regression coverage and its own push. The next ten-feature checkpoint is 191.

## Verification for agents

The GitHub **Build desktop apps** workflow is the verification environment. Push,
record the SHA, and work on the next independent task while the run is queued or
executing. Use the Actions test job to confirm compilation, formatting, Core,
GUI, packaging and CI checks. Each check runs even after an earlier one fails,
so read every failed step of a run before pushing a fix; the .NET suites are
skipped only when the solution build fails. When GitHub combines pushes,
verify the tested SHA contains the change. Read failing logs selectively, push the fix, and track
the corrected run. Local builds and test suites require an explicit user request.
The test job also measures application syntax tokens; read that report as a
signal for repetition, not a size target, as the
[repetition-measurement skill](../.agents/skills/repetition-measurement/SKILL.md)
explains. Its clone check rejects new duplicated blocks independently in `src` and `tests`; give the
behavior one owner, and run `python3 scripts/check_clones.py --write` when a
listed clone disappears or shrinks.

Track each release through publication and check its download page. Use the
[build and retention guide](CI-ARTIFACTS.md) for versions, direct assets and
marking builds to keep. The pinned SDK is .NET 11 with C# 15, the target runtime
is .NET 11, and nullable analysis and warnings-as-errors are enabled.

## GitHub and VMware runners

Track each source SHA in Actions. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020)
on `f51757a` passed tests, packaged all seven distributions and ran the
isolated Windows x64 EXE with `--verify-distribution` on the Windows guest.
BookProof is now public. All CI jobs select standard GitHub-hosted runners:
`ubuntu-latest` for prepare, tests, Linux/macOS cross-publishes and scheduled jobs;
`windows-latest` for Windows publishes. Native macOS verification already uses
GitHub-hosted Intel and ARM64 runners. The former `BOOKPROOF_SELF_HOSTED` variable
has no effect. Release publication and retention are unchanged. Keep personal
runner registrations and organization runner groups unavailable to this public
repository. The new hosted build still requires GitHub verification.
[Guest setup](SELF-HOSTED-RUNNERS.md) · [Checksum repair](RUNNER-MANIFEST-REPAIR.md)

A Rider **Inspect Code** export of 33,503 findings is classified in
`docs/quality/2026-12-rider-inspection.md`: every inspection type has a decision
and an issue, TD-43 … TD-65 (#489 – #512), all sub-issues of #200. TD-43 (#489)
owns the shared inspection profile and the zero gate and closes last; TD-44 … TD-47
make the report trustworthy and precede the code changes. No source or test file
was changed by the classification. The owner decided four style choices on
2026-12-03: target-typed `new()` is pinned (TD-59), local functions follow the
method's statements (TD-63), LINQ is preferred over loops, with named LINQ helper
methods where needed (TD-61), and namespaces are `Vipl.BookProof.<package>` (TD-64,
#492).

New-chat prompt

> Read AGENTS.md, docs/RUNNER-HANDOFF.md, its linked checkpoint and the open
> technical-debt issues. Inspect the working tree and continue the requested phase.
> Preserve regression coverage and all feature IDs. Push each completed
> change and verify the matching GitHub Actions SHA.
