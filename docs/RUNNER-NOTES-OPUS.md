# Runner notes: opus

This file is where the `runner: opus` runner records its evidence, findings and open points. It replaces issue comments.
Issues taken by this runner carry the `runner: opus` label and no assignee. Entries are newest first.

## Standing limitations

- **The account this runner pushes with is flagged by GitHub.**
  - Its profile returns HTTP 404.
  - Its pushes start no workflow ("Actions has been disabled for this user"), and it cannot dispatch one.
  - Its issue comments are probably hidden from other users, so the evidence is recorded here instead.
  - Another account copies these notes into the issues.
- **Verification is local.** It uses the same commands as CI: build, format, clones, `tests/ci`, the Core suite, the
  single-view checks, the full GUI suite and `scripts/capture_gui.py --compare`.
  - CI evidence arrives only with the next push or dispatch from another account.
  - Nobody should close an issue on these local runs alone.
- **Desktop tooling.** `native-desktop` and `avalonia-devtools` are unavailable in the cloud container. The GUI
  evidence is the headless suite and the captures.
- **Ownership.** The runner is unassigned from every issue, as the owner asked, and the label stays. It does not touch
  issues assigned to VasoliChatGPT.

## Archived final handoff — 2026-12-06

Opus stopped; the owner merged its three worktrees without post-merge verification. Full record: [final Opus handoff](https://github.com/VasoliChatGPTOrg/BookProof/blob/7df327bc004fd623255f2472fa693dc664f79655/docs/RUNNER-NOTES-OPUS.md).

All new implementation evidence transferred to #451–#453, #537, #442/#443, #543 and #610. Earlier partial implementation and technical debt records remain in their original/restored issues. The active label has been removed from the stopped runner's open tasks; the runner label is retained as provenance. No assignment or original acceptance is removed.

Remaining actions:
- Verify the merged tree (first complete CI after f84d3506); watch clone allowlist, formatting and merge conflicts. Fix failures before new features.
- #537 restored browser export regression; verify real browser CI. #610 verify SingleView and mobile after both merged launcher changes.
- #453 native XPath review UI remains unimplemented. #452 scene-break validation choice remains for owner; renumberHeadings, italicize and entityIndent remain unimplemented.
- #616 tracks capture-order-dependent dialog clipping.
- #543 evaluate new Qodana gate against Rider policy; deleted InspectCode branch is not a delivered baseline.
- References #391/#388/#392/#393/#394/#385 and mobile runtime #516/#518 remain open.
- Local tooling/verification limits above remain applicable. The historical handoff retains the exact verification commands, conflict list and worktree SHAs.

New entries only below this checkpoint.

### Handover — Opus runner stopped on the owner's request (2026-12-08)

- **Delivered this session and on main** (each has its own entry below): #593, #588, #592, #590 (+ #626 fix), #596, #597, #606, #607, #608, #609, #576, #572, #627, #628, TD-75 (src/tools part), TD-78 #625, the #527 audit, #521 (sr-Cyrl slice), and TD-80. The last runner commit before this entry is 379c496b. The runner closed no issues, because its pushes start no CI. Their passing CI runs on the listed SHAs still need to be recorded and the issues closed by the account that transcribes these notes.
- **Unverified work stopped mid-flight.** Patches are on branch `claude/wizardly-darwin-2rw82a` (3ddf6a0a) in `handoff/opus-unverified/`, with a README. None of them is on main:
  - #573 touch tablet/phone layout (base 6c7da4e3). The agent reported 2 of 3 failures in a test group that it said also fails on main; that claim is unconfirmed.
  - TD-75 #621 analyzer sites in the test projects (base 6c7da4e3).
  - TD-79 and TD-84 (proposed in #527): explicit focus-command routing and the shared PDF-focus refusal (base b0ff9ccf).
  - TD-82 (proposed in #527) had barely started and was discarded.
- **`active` labels removed** from #573 and #621. Both still carry `runner: opus`.
- **Next actionable items:**
  1. Apply and verify the three patches above.
  2. Transcribe TD-79 to TD-87 from `docs/design/ARCHITECTURE-AUDIT-527.md` as issues (TD-80 is already delivered).
  3. TD-82, TD-81.
  4. Fix the SIGPIPE flake in `scripts/smoke_android.sh` (owner of #575, see the entry below).
  5. Add a culture option to `scripts/capture_gui.py` for the sr-Cyrl captures.
- **Blocked:** #575 needs an Android SDK, which this container lacks. The remaining #521 languages need translators.
- **Pending owner decisions and approvals:** listed in the per-issue entries below. They include captures awaiting approval, the #628 `workflows` token permission, and a native-speaker review of the sr-Cyrl text.

### Handout: intermittent tests/ci failure in `test_android_emulator_smoke` (#575 owner) — Opus runner

- Symptom: `test_rejects_google_play_services_and_early_exit (scenario='google-play')` sometimes fails with `AssertionError: 'Google Play services' not found in ''`. stderr is empty and the exit code is nonzero. The runner caught it 3 times in about 10 `unittest discover -s tests/ci` runs on a loaded machine.
- Cause: `scripts/smoke_android.sh` runs under `set -euo pipefail` and contains `printf 'no\n' | avdmanager create avd …`. The test's mock avdmanager exits without reading stdin, so printf sometimes gets SIGPIPE (exit 141). pipefail then makes the pipeline fail, and `set -e` exits silently before the GMS check. The same race in isolation (`printf 'no\n' | bash -c 'exit 0'` under pipefail) failed 52 of 300 times.
- Fix, verified locally (8 of 8 test runs OK): replace the pipe with a here-string:
  `avdmanager create avd --name "$avd" --package "$image" <<<'no' >"$output/avd.log" 2>&1`
  Add a comment explaining why. The real avdmanager reads the answer the same way.
- Not pushed: #575 is assigned to VasoliChatGPT and labeled `active`. The owner, or whoever transcribes these notes, should apply it.

### TD-80 (proposed in #527) — one owner for source-changing command workflows — Opus runner

- Commit: b0ff9ccf on main. There is no GitHub issue for TD-80 yet; the other account should transcribe TD-79…TD-87 from `docs/design/ARCHITECTURE-AUDIT-527.md`.
- Policy: source-changing **command** workflows keep "one at a time, newest wins" through the new owner `Infrastructure/SourceCommandWorkflows.cs` (only `RunAsync`, `Cancel` and `Dispose`). Typing completion and manual `source-complete` are editor help, not a workflow, and run on their own `_sourceCompletion` `LatestOperation` (registered for disposal). `CleanupLiveViews` cancels both. Style optimization's Cancel now ends only the command workflow.
- Behavior changes: manual completion no longer cancels a running command, and a command no longer cancels a pending completion. Rare edge case: a completion triggered just before a modal command dialog opens can appear behind that dialog. This was judged acceptable; the owner can decide otherwise.
- Tests: a new GUI test, "Typing completion in Code during a reference import's file read leaves the import running to its preview" (`GuiSuite.TypingCompletion.cs`, new hook `ScriptedStorage.ReadResource`). It fails on the old code. A new tests/ci check, `test_source_command_workflows_have_one_owner_and_completion_its_own_slot`. The command matrix also gained the missing `GuiSuite.PrintProfileNotification.cs` row (main's `--check` had already been failing).
- Verification: the agent, on top of 83ee8ef1, ran build 0 warnings, Core 725, GUI completion 3, style 45, citation 15, proofing 20, ligature 2, zotero 8, tests/ci 135 and the matrix check. The push landed on top of #618 (bccf2a98), so after the push the runner ran build 0 warnings, Core 727, GUI completion 3, right-to-left 1, matrix OK and clones OK. tests/ci failed once and passed on a rerun; the intermittent failure is being investigated.

### #521 — Serbian Cyrillic interface locale (sr-Cyrl) — Opus runner

- Commit: b6ace09d on main. Only the sr-Cyrl slice of #521; the other languages in the issue are not done. Issue stays open.
- Design: `UiText.sr-Cyrl.resx` and `ErrorText.sr-Cyrl.resx` are generated from sr-Latn by `SerbianCyrillicCatalog` (Core) through `tools/BookProof.Catalogs` (`dotnet run --project tools/BookProof.Catalogs -c Release [-- --check]`), and they are checked in. The Core suite fails when they are stale, so **anyone who adds or changes an sr-Latn string must regenerate**. Rules are in `docs/design/localization.md`. A runtime transliterating ResourceManager was rejected (no review, cost on every lookup).
- Registration: `InterfaceLanguage.SerbianCyrillic` (added last), culture sr-Cyrl-RS, command `interface-language-serbian-cyrillic`, caption "Српски (ћирилица)". A system culture sr-Cyrl-* now maps to Cyrillic. The existing test `Culture(System, sr-Cyrl-RS)` changed from Latin to Cyrillic: #60 shipped only a Latin catalog, and #521 adds the Cyrillic one (traced in the commit).
- Verification (agent, then runner after the rebase onto 9916bbeb): build 0 warnings; Core 725/725; GUI "language" 24/24, "Serbian Cyrillic" 2/2, "UI resources" 1/1, "locali" 5/5, "command" 60/60; format 0; clones OK; tests/ci 134 OK; command matrix and catalog `--check` pass.
- Not verified: there are no sr-Cyrl captures, because `scripts/capture_gui.py` has no culture option. Clipped Cyrillic text has not been checked visually.
- Handout / owner decisions:
  - A native speaker should review the Cyrillic text. Doubtful items left as generated: `BookProofu`; quoted English command names (Save, Export, Code, Design) stay Latin as they are in sr-Latn; loanwords draft→драфт and tag→таг; `markup`, `inline`, `endnote` and `Unicode` stay Latin; `kôd`→`ко̂д` (combining circumflex).
  - Follow-up candidates: a culture option for capture_gui.py; the macOS launcher messages (`package.py`, `macos-launcher.sh`), which only know en and sr-Latn; a test for how plain `sr`/`sr-RS` maps under System.

## 2026-12-08 — #527 Architecture audit: command independence and agent context locality (local `f19cc2de`)

State: report pushed (`docs/design/ARCHITECTURE-AUDIT-527.md`, linked from `docs/ARCHITECTURE-REVIEW.md`); no source
change. **Transcribe the proposed TD issues below** into #611 (one finding per issue; the report has evidence,
representative-change cost, remedy and verification for each). The audit was done at `1ff5c2d8` from source and git
history only; nothing was built or run.

- **Key measurements:** 351 catalog commands, one definition and registration each; `StudioWindow` is 47.8 % of App
  nonblank C# lines with about 108 mutable fields; 170 of 171 partials form one strongly connected component; 68 % of
  605 Studio commits since October also touched a shared hub file. Thematic break reaches 10 files at depth 2, print
  font step 4, citation refresh 22 (33 at depth 3); a session-scoped feature edits 4–5 hub files with no detection of
  a missed one.
- **Proposed TD issues:**
  - TD-79 (P1, small): the open `focus-` prefix registration (`WorkspaceLayout.cs:281,886`) makes the router report a
    handler for every `focus-*` ID, defeating startup verification and the matrix; seven catalog `focus-*` IDs have no
    explicit registration and `FocusToolAsync` ignores unknown panes.
  - TD-80 (P1): one shared cancellation slot `_sourceEdits` (36 call sites in 23 partials plus 33 through
    `RunContentDialogAsync`), also used by typing completion and cancelled by rebuild cleanup and the style-optimization
    Cancel button — a keystroke may cancel a background citation or ligature workflow (inferred, not reproduced).
  - TD-81 (P1): session lifecycle reset/refresh in `FileOperations.cs:23–88` is a hand-kept list writing other
    features' private fields; only disposal is tool-checked (CA2213); TD-78 #625 was a defect of this kind.
  - TD-82 (P2): `UpdateContentCommands` lists 63 literal IDs plus 8 lists from other partials; 47 more per-family
    availability loops; nothing detects a placed command missing from them.
  - TD-83 (P2): `ActivateBookSource` lives in the PDF partial; 10 direct active-document writes in 8 partials set only
    part of its state.
  - TD-84 (P2, small): the dispatcher repeats the PDF-focus refusal for 8 view commands with a different, untested
    message (`Actions.cs:315`).
  - TD-85 (P3): misplaced shared helpers (`CommandRefused` in the palette partial, `RevisionUnavailable` in the layout
    partial, 15 References/Zotero/audit registrations inline in the shell).
  - TD-86 (P3): 85 `RefreshLiveAsync` calls whose `captureLocations` flag decides reading-position preservation, with
    no named contract.
  - TD-87 (P3): GUI tests wait on 27 feature-specific task hooks (205 awaits); TD-76 #622 and TD-77 #624 were fixed one
    hook at a time.
- **Cross-references, not duplicates:** TD-28 #581 (umbrella), TD-29, TD-34, TD-38, TD-19, TD-24, TD-72, TD-78.
- **Not assessed:** runtime confirmation (TD-80 unverified); field counts are regex estimates; SingleView, mobile,
  browser and Print heads not inventoried per command.

## 2026-12-08 — #572 PDF scans in the WebAssembly build (local `6ec0262c`)

State: pushed to main and verified locally in Chromium. Do **not** close #572: Firefox and WebKit are unverified for
scans (the scan workflow runs in Chromium only), and no CI run covers it.

- **Why it works now:** PDFtoImage 5.4.0's browser build has the same synchronous API as desktop; linking was the real
  blocker and `Sungaila.PDFium.BlazorWebAssembly` 160.0.8193 (the desktop PDFium version) ships a `net11.0-browser`
  archive that links with Emscripten 6.0.2 of SDK 11.0.100.
- **One renderer for every platform (criterion 2):** `PdfRasterizer.Browser.cs`, `IsSupported`, the demo's browser
  branch and `PdfScansUnavailableInBrowser` (en, sr-Latn) are removed; no caller had to become asynchronous.
- **Opening:** "open-pdf" used a path only, so a browser-picked file was ignored; it now uses the browser file picker
  (`OpenBrowserPdfAsync` in `StudioWindow.BrowserFiles.cs`) like books. `OpenPdfAsync` takes a read function and an
  optional path; `WorkspaceFiles.ReadPdfAsync(Stream)` checks the size before reading.
- **Memory:** `PdfTextReader` lets PDFium read the scan's pinned bytes instead of three copies (a 300 MiB scan ran out
  of memory before). Browser scans above 256 MiB are refused with the existing size message
  (`WorkspaceFiles.BrowserMaximumInputMiB`); a 501 MiB scan stopped the .NET runtime. Desktop and mobile keep 768 MiB.
- **Fix in `SingleViewWindow`:** replacing a scan with unsaved changes failed with "Cannot set Name: styled element
  already styled" for dialogs that name themselves; the window now styles itself when shown (`BeginInit`/`EndInit`).
- **Measurements (headless Chromium, synthetic 300 dpi, peak WebAssembly memory, ceiling 2 GiB):** demo three-way 412
  MiB; 48 MiB/120 pages 594 MiB in 6.2 s; 100 MiB/250 pages 690 MiB (971 before the reader change) 7.6 s; 200 MiB/500
  pages 996 MiB (1,472) 11.0 s; 300 MiB/750 pages 1,361 MiB (1,979 and OOM before), now refused; paging ten pages
  8.5–10.4 s. Site 41.2 → 44.4 MB, ZIP 15.5 → 17.2 MB, `dotnet.native.wasm` 10.1 → 13.1 MB. Documented in
  `docs/PLATFORMS.md`.
- **Tests:** `tests/browser/scan-workflow.mjs` + `scan-fixture.mjs` (from `smoke.mjs`, `scanRun`): demo three-way with a
  rendered page, next/previous page, a markerless original following the scan through its text layer (#224), the
  replace confirmation and a 120-page scan, no runtime errors and no upload or cross-origin requests. Two new
  SingleView tests (demo scan text layer read; a self-naming dialog returns its choice — fails without the window fix).
  Only `smoke.mjs` changed among existing tests (adds the scan run).
- **Local evidence (rebased on `8e3e66aa`, then onto `50dd3820` with a docs-only conflict resolved by keeping both
  sections):** Release build 0 warnings; trimmed publish 0 warnings; Chromium smoke 4 layouts + document + scan
  workflow 0 failures; Core 721/721; GUI scan 11, pdf 51, compar 38, open 78, replac 34; SingleView 8/8; format 0;
  clones exit 0; `tests/ci` 127 OK. Dependencies, notices and Dependabot updated.
- **Open:** Firefox and WebKit scans unverified; page rendering blocks the single-threaded tab about 1 s; the 256 MiB
  limit is a fixed constant; Avalonia's off-screen input scrolls the page 8 px and some status-bar segments overlap
  (seen, not fixed).

## 2026-12-08 — #627 Browser workflow waits for the dark System theme frame (local `043eba28`)

State: pushed to main; `src` unchanged. Do **not** close #627: WebKit and Firefox are verified only by the next CI
browser job (the Playwright CDN is blocked here).

- **Root cause (test timing, not product):** builds 820 and 828 used the same runner image and engines (Chromium
  159.0.8154.6, Firefox 159.0, WebKit 27.2); nothing between 820 and 828 touched the browser head, theme code or
  `tests/browser`; the CI stack shows a bare assertion (no `pageerror`). Avalonia.Browser 12.2.1 follows
  `prefers-color-scheme` via `matchMedia` and restyles before the next frame. The old check screenshotted a fixed 500 ms
  (`CONTROL_PAINT_MS`) after `emulateMedia`; locally Chromium needed 760–1,070 ms to paint the dark frame, hidden
  because the screenshot itself waits for a frame. In WebKit a 500 ms capture can still show the last light frame.
  Likely trigger (unmeasured): the larger workspace (Problems table, rule editor tabs) restyles more slowly.
- **Fix:** `checkSystemTheme` screenshots the header repeatedly, up to the existing 15 s `COMMAND_TIMEOUT_MS`, until it
  is darker than the light capture (PNG decoded with fflate's `unzlibSync`, checked on solid and gradient pages); no
  fixed sleep. The assertion keeps its message and is stricter (the header must get darker). Each engine reports
  `themeRepaintMs`; a failure includes the latest console errors. Provenance: #627, #574 ("It switches the
  application theme"), #65 THEME-01 ("System follows OS changes without restarting", epic #191). `docs/PLATFORMS.md`
  notes the timing.
- **Local evidence:** Release build 0 warnings; trimmed publish 0 warnings; Chromium smoke + document workflow 4 runs,
  0 failures, `themeRepaintMs` 1068 / 845 / 781 / 780; format 0; `tests/ci` 126 OK.
- **If WebKit still fails in CI after the 15 s wait,** it is a product defect and the console errors in the message
  will help.

## 2026-12-08 — TD-78 (#625) Every committed print profile change is reported once (local `56bfc88e`)

State: pushed to main and verified locally. Do **not** close #625: no CI run covers it.

- **Root cause:** `PrintSettingsPanel.Change` added the undo step and redrew the panel but did not raise `Edited`
  (inspector edits, resets, undo and redo did). `StudioWindow.ChangePrintProfile` worked around it by calling
  `KeepPrintProfile` itself; other callers (the #444, #587 and #592 inspector captures) left `State.PrintProfile`
  stale, so the preview's freshness check never laid out the committed profile.
- **Fix:** the panel is the single notification owner. `Change` records the step and then follows the undo/redo path,
  redrawing and raising `Edited` exactly once; `KeepPrintProfile` is the only subscriber (saves with the project,
  touches the session, queues the preview); `ChangePrintProfile` only delegates; the private `Commit` used by resets
  is folded into `Change`. A profile equal to the shown one is no step and raises nothing. **Behavior change:** a window
  command setting an identical profile (e.g. the preset already in use) no longer marks the project unsaved. Merge
  keys, history, stale guards and refused paths are unchanged.
- **Tests:** new `GuiSuite.PrintProfileNotification` (TD-78 provenance): direct `Change` (A6), window
  `ChangePrintProfile` (A4), field reset (A5), two undos and a redo each reported once, saved and laid out (page width
  checked against `PaperCatalog`); no-op and refused import report nothing. Before the fix it failed with "0 edits, 0
  project changes, stale False". `CapturePrintPageMap` (#590) now sets the map through `PrintSettings.Change` (with the
  field's undo description and merge key) instead of typing — its own comment said typing was only a workaround;
  checks unchanged.
- **Local evidence (on `d7422c66`):** Release build 0 warnings; Core 721/721; GUI print 32, inspector 30, undo 105;
  format 0; clones exit 0; `tests/ci` 127 OK. Captures: 221 rendered, 17/17 baselines match; all 221 PNGs pixel-identical
  to the unfixed code; inspector capture trees now show "Unsaved" for changes that reach the project (outside the image).

## 2026-12-08 — #617 and #626 CI evidence from builds 828 and 829 (no code change)

- **#617 (macOS header overlap at 980 DIP, dark):** "Long titles and resource paths remain bounded accessible and
  nonoverlapping across themes widths and three sources" **passed** in `test-macos` of build 828 (job 147430709612,
  `25661617`) and build 829 (job 147489922178, `89757356`), and in Linux `test` of both. It has not recurred since
  build 795; the owner can close #617 on that evidence or keep it open for one more matching macOS run.
- **#626 (composite format regression):** builds 828 and 829 fail only "UI resources translate Serbian … keep every
  format template valid" (offset 189) on Linux and macOS (751 passed, 1 failed in both). Root cause and fix are in
  `d747c58a` (escaped page map help tokens). No CI run has covered `d747c58a` or later yet, because this runner's
  pushes start no workflow runs; #626 needs a run on a descendant of `d747c58a` before it can close.

## 2026-12-08 — #628 Manual-test release 403 explained and named (local `4f36cbc1`)

State: pushed to main; `tests/ci` 127 OK. Do **not** close #628 until a matching run shows either a published preview
or the named refusal with the fallback artifact.

- **Evidence:** job 147428269188 (build 820) had `GITHUB_TOKEN` Contents: write; the only ruleset is "prevent delete
  main" (branch). Builds 809 and 820 failed; 807–819, 828 and 829 published `windows-test-*`. In both failures main
  received a `build.yml` change after the built commit and before the preview step (809: `d40f4969` built, `3439e01a`
  at 00:52Z, preview 01:30Z; 820: `cf78955c` built, `b5a0cdc5` at 10:00Z, preview 11:45Z). No success had that drift.
  Conclusion: GitHub refuses a workflow token that would tag a commit whose workflow files differ from the default
  branch (that needs the `workflows` permission, which a workflow token never has).
- **Change:** `publish_release.py preview` compares the built commit with `DEFAULT_BRANCH` first and, when workflow
  files differ, stops before creating anything with a message naming branch, files and commit. The step still fails,
  so the existing fallback keeps the verified executable as a run artifact and nothing looks published.
- **Tests:** new `test_manual_preview_refuses_a_commit_whose_workflows_main_has_since_changed` (#628 provenance); the
  existing preview test only passes the branch argument (assertions unchanged).
- **Owner decision:** publishing such builds needs a token with the `workflows` permission (a secret), or accepting
  the artifact fallback for them.

## 2026-12-08 — #609 Compare editions by canonical references and confirmed correspondences (see `git log --grep "#609"`, local `cc615f44`)

State: pushed to main and verified locally. Do **not** close #609: no CI run covers it, the captures await a person's
approval, and four decisions need the owner.

- **Comparison** (`Core/References/Comparison/`): `ReferenceComparisons.Compare` looks one locator up in up to three
  sources — revision, read-only original and the scanned PDF identified by SHA-256 — by equal labels of the same
  scheme and by confirmed correspondences overlapping the locator. Per source: Exact, Ambiguous, Incomplete,
  Unresolved, Missing or Conflicting, with partial and one-to-many correspondences reported; `Target` gives one place
  or none when ambiguous. No similarity alignment, no chaining of correspondences, no inference.
- **Correspondences** (`ReferenceCorrespondence`): a symmetric pair of locators in two schemes of one work, with
  provenance (edition consulted and stated basis). `Confirm` and `Remove` are one Undo step each through
  `ChangeReferences`; same-scheme pairs, cross-work pairs, labels the scheme refuses and duplicates are refused (en,
  sr-Latn).
- **`ReferenceCoordinate.Side`:** coordinates may sit on the original; resolution, duplicates, draft checks,
  `ReferenceMap` and capture work per side; revision relocation leaves original anchors alone; replacing or removing
  one side unplaces only that side's coordinates.
- **Persistence:** `references.json` v3 writes sides and correspondences; v1 and v2 migrate; an older entry carrying
  newer fields is refused.
- **GUI:** command `compare-editions` (References ribbon and command search) opens a native "Compare editions" dialog;
  each match is shown in its source's pane with synchronization held, other panes keep position, selection, zoom and
  mode; a changed source, hidden pane or unsaved draft is reported and left untouched; original and PDF bytes are only
  read.
- **Owner decisions** (`reference-coordinates.md`, "Edition comparison (#609)"): correspondences are separate data
  pointing at locators, not coordinates or a crosswalk table; coordinates gained a `Side` instead of a separate
  library for the original, so scheme definitions are not duplicated; labels at the same text place are not
  automatically turned into correspondences; a scan answers only for labels read on that exact scan.
- **Tests:** new `CoreSuite.ReferenceComparison` (5) and `GuiSuite.EditionComparison` with #609 provenance; removing
  the sync hold fails the GUI test and disabling `Conflicting` fails the Kant Core test. Mechanics-only changes:
  `ReferenceProvenancePersistence` (#607) uses `CurrentVersion`, builds v1 fixtures through `EarlierReferenceEntry`
  and shares `DeterministicReferenceEntry`; #608's `OfferedLocators` and capture use `OfferedWorkbench` and
  `ShowSearched`; `ReferenceLocatorDialog` shares scheme choice through the new `ReferenceSchemeDialog` base.
- **Local evidence (on `59a12d27`):** Release build 0 warnings; Core 721/721; GUI reference 37, compar 38, sync 22,
  undo 104, UI resources 1, edition comparison 1; format 0; clones exit 0; `tests/ci` 126 OK;
  `command_matrix.py --check` OK.
- **Captures awaiting approval:** `edition-comparison-{light,dark,graphite,warmlight}` (0 clipped, 0 unnamed); the
  "Revision" and "Original" source checkboxes sit very close together.
- **Open:** no GUI for placing coordinates on the original (Core only, `ReferenceCapture.Assign` with a side);
  confirming co-located labels in one action; a dedicated comparison pane; cross-work correspondences; more than three
  sources.

## 2026-12-08 — #608 Navigate, cite and export canonical locators (see `git log --grep "#608"`, local `9db97e3e`)

State: pushed to main and verified locally. Do **not** close #608: no CI run covers it, the captures await a person's
approval, and the export decisions need the owner.

- **Locator search** (`Core/References/Navigation/`: `ReferenceMap`, `ReferenceNavigation`, `ReferenceExport`): one
  scheme or all, exact labels (A341) and ranges (B33–274); results Found, Ambiguous, Incomplete, Unresolved or
  Missing. A place is a character offset in the saved revision's XHTML (`ReferencePlace`), independent of view, zoom,
  fonts, reading position and print profile. A marker's passage runs to the next marker of its scheme; an explicit end
  leaves a gap with no invented locator.
- **Quotation:** `ReferenceNavigation.Quote` copies the exact selection (whitespace collapsed, entities and markup
  handled) with locators in one or all schemes; it refuses a selection inside a tag, an empty one, unsaved draft text
  and files outside the reading order.
- **Export:** `ReferenceExport.ExportAsync` works on a copy (revision and Undo unchanged) and writes readable markers
  `[A19]` (uncertain readings joined by " / "); on request standard page-break semantics and a page-list nav, unless
  the book already numbers its pages, has no navigation document or the scheme is not a page numbering. No private
  notes are written; `ReferenceExport.Read` reads markers back; writing goes through `EpubExport.WriteBytesAsync`.
- **GUI:** command `reference-locators` (References ribbon; disabled with an explanation without a scheme) opens a
  native dialog: search, results, show a locator selected in Code, references at the selection with copy-quotation,
  an optional status bar display of canonical references beside the printed page (maps built off the UI thread and
  cached per book version), and Export EPUB with references (a message in the browser build). 40 UiText and 3
  ErrorText strings in en and sr-Latn.
- **Behavior-preserving refactors:** `CitationAnchors.SourcePlace`, `PageList.WithEntries`/`Exists`,
  `BookSnapshot.WithDocuments`, `EpubExport.WriteBytesAsync`, `SourcePageMarkers.PageBreakSemantics` (same attributes,
  same order).
- **Owner decisions** (`reference-coordinates.md`, "Navigation and export (#608)" and "Export decision"): the library
  stays project-only and the marked copy is always an explicit separate export; standard page-break semantics and
  page-list for at most one source page numbering, an existing book numbering is kept and a canonical scheme never
  becomes a page list; `pageBreakSource` and `dc:source`/`source-of` are not written (no ISBN-like source identifier;
  the Page Source Identification spec is a W3C community group report with a disputed form); non-page schemes have no
  EPUB standard, so the visible label is the portable part and `data-reference-scheme`/`data-reference-label` are
  BookProof's own.
- **Tests:** new `CoreSuite.ReferenceNavigation` (4 checks) and `GuiSuite.ReferenceLocators` (check + capture), with
  #608 provenance; a deliberate bug (page-break semantics on ambiguous markers) made the export check fail.
  Mechanics-only changes: `CaptureSourceCoordinates` (#607) uses the shared `CaptureDialogInEachTheme`;
  `ScriptedClipboard` and `ScriptedDialogs` gained members.
- **Local evidence (on `1c186ed2`):** Release build 0 warnings (rebuilt after the agent's formatting amend); Core
  716/716; GUI reference 37 (re-run after the amend), export 33, UI resources 1, undo 103; SingleView build 0 warnings
  (before rebase); format 0; clones exit 0; `tests/ci` 124 OK; `command_matrix.py --check` OK.
- **Captures awaiting approval:** `reference-locators-{light,dark,graphite,warmlight}` (headless; 0 clipped, 0 unnamed).
- **Open:** no inline marker drawing in Code or Design; the status bar choice is not saved with the project; no export
  from the browser build; `pageBreakSource` needs source identifiers; explicit ranges get no end markers; exported
  markers are not read back into coordinates; the quotation preview builds maps on the UI thread for very large
  books.

## 2026-12-08 — #576 Browser build published fully trimmed (see `git log --grep "#576"`, local `20742d9e`)

State: pushed to main and verified locally for the browser head. Do **not** close #576: Android and iOS are not
measured, and no CI run covers it.

- **Sizes** (`scripts/publish_browser.py`, decimal MB, same source `edd7f801`): untrimmed site 65.5 MB, ZIP 24.1 MB,
  253 entries; `TrimMode=full` before the fix 1 warning (IL2026); after 41.1 MB / 15.5 MB / 110 entries / 0 warnings
  (41.2 MB / 15.5 MB rebased on `f332ba69`) — 37 % smaller site, 36 % smaller ZIP. The issue's 55 / 21 MB figures were
  out of date; `docs/PLATFORMS.md` has a "Trimmed browser size (#576)" section.
- **Changes:** `BookProof.Browser.csproj` sets `PublishTrimmed`, `TrimMode=full`, `TrimmerSingleWarn=false` with no
  `TrimmerRootAssembly` or suppressions (warnings are errors, so a trim warning fails the publish);
  `Directory.Build.targets` also runs the TD-75 analyzers on `net11.0-browser`; the only remaining reflection binding
  in AXAML (`StudioLayout.axaml` `DesignEditorGuides` Presenter) is a `CompiledBinding`. JSON already used generated
  contexts (TD-75) and `StudioOptions` the configuration binding generator (#499). Android and iOS project comments
  only.
- **New CI tests** (`test_static_analysis_gate.py`, #576 provenance): the browser project stays fully trimmed with
  analyzers on; no AXAML under `src/` uses a reflection binding (shown to fail on the old file). No existing test
  changed; "Native Design guides paint over the presenter …" covers the converted binding.
- **Local evidence (on `f332ba69`):** Release build 0 warnings; trimmed publish 0 warnings; `tests/browser/smoke.mjs`
  in Chromium (4 layouts plus document workflow, 86,754-byte export) passes on both bases; a one-off Playwright
  comparison was pixel-identical to the untrimmed site with no console errors; Core 712/712; GUI guide 6, preference
  15, workspace 39, binding 1, formatting 13; SingleView 6/6; format 0; clones exit 0; `tests/ci` 126 OK.
- **Open:** Android not measured (workload present, no SDK; dl.google.com 403), still `TrimMode=partial`; iOS not
  measured (no macOS); Firefox/WebKit smoke left to CI; local smoke used global Playwright 1.63.0 via `NODE_PATH`
  because the pinned 1.65.2 Chromium is not installed; `mobile.yml` path filter lacks `Directory.Build.targets`
  (pre-existing).

## 2026-12-08 — #607 Capture and verify source coordinates against scanned editions (see `git log --grep "#607"`, local `5d2cdbfe`)

State: pushed to main and verified locally. Do **not** close #607: no CI run covers it, the captures await a person's
approval, and five decisions need the owner.

- **Provenance** (`Core/References/Coordinates/ReferenceProvenance.cs`): certainty Observed / Inferred / Verified, the
  edition read, the scan's SHA-256 and physical PDF page, the printed label as read (separate from the PDF page,
  empty when none), and the exact text read (e.g. `A 34l`, kept after a correction); misread and "from another scan"
  are reported.
- **Reading markers** (`Core/References/Capture/ScanMarkerReader.cs`, reusing the PDFium text layer that sync reads):
  prefixed schemes (Kant A/B) inline with a space after the prefix and common OCR digit confusions (a value needs a
  real digit, so "A lot" is not a marker); unprefixed single-level schemes from header, footer or running head
  (disagreeing header and footer both kept; footnote lines ignored); ambiguous readings kept as alternatives ranked by
  certain neighbours; an unnumbered page is inferred only when both neighbours advance exactly with the physical
  pages (plates and other gaps stay unlabelled); unprefixed multi-level schemes (Stephanus) are not guessed.
- **Placement** (`ScanMarkerPlacement.cs`): anchored by the following words, skipping an adjacent marker; the match
  must be unique and inside an element with an ID, otherwise unplaced with a reason.
- **Operations** (`ReferenceCapture.cs`): Import never overwrites (Added / AlreadyCaptured / Confirmed / Conflict);
  Verify, Correct (keeps evidence), Assign (manual verified label on a scan page), DefineScanScheme; each, including a
  many-marker import, is one atomic Undo step through `EditingSession.ChangeReferences`. Scan bytes are never written.
- **Persistence:** `references.json` format 2; version 1 is read, migrated and saved as 2; a version 1 entry with
  provenance or any invalid provenance is refused; still the source-generated context.
- **GUI:** command `source-coordinates` (command search only, like `reference-usage`; needs a revision and a loaded
  scan) opens `Dialogs/Coordinates/SourceCoordinatesDialog` (scheme definition, import off the UI thread, list with
  certainty, alternatives, PDF and printed page, misread evidence and place; verify, correct, add a label on the shown
  scan page, show on the scan page with the text selected in Code). en and sr-Latn text, `StudioLayout.axaml`
  geometry, `StudioClasses`. Docs: #607 section in `reference-coordinates.md`, `PROJECT-FORMAT.md`, command coverage
  and the regenerated command matrix.
- **Test changes with provenance:** `CoreSuite.ReferenceCoordinates` (#606) version assertions now use
  `CurrentVersion` (and `CurrentVersion + 1` for a newer version), following #607's required version bump; helpers
  moved unchanged into shared members for the clone gate.
- **New tests:** 5 Core #607 tests (OCR misreads, nonconsecutive pages, parallel A/B, conflicting labels, source
  replacement, migration and persistence); GUI test generating a real PDF with a text layer read through PDFium,
  driving the dialog and command with Undo, refusal of an unreadable label and navigation.
- **Local evidence (on `edd7f801`):** Release build 0 warnings; SingleView 0 warnings (before rebase); Core 712/712;
  GUI reference 36, scan 11, undo 103; format 0; clones exit 0; `command_matrix.py --check` OK; `tests/ci` 124 OK.
- **Owner decisions:** capture never adds element IDs; inference only for exactly consecutive decimal pages;
  verifying dismisses alternative readings while keeping evidence; evidence from a replaced scan is kept and shown as
  "from another scan"; no ribbon placement yet. Captures `source-coordinates-{light,dark,graphite,warmlight}` (0
  clipped, 0 unnamed; headless only) await approval.
- **Open:** rectangle evidence on the scan page; placing a coordinate at the editor caret; capture from existing
  page-break markers; OCR for scans without a text layer; docked panel or ribbon placement; placement scans the whole
  book per marker (slow on very large books).

## 2026-12-08 — TD-75 (#621) Core and App JSON metadata generated, trim/single-file/AOT analyzers enabled (see `git log --grep "TD-75"`, local `777f6ae3`)

State: pushed to main and verified locally. Do **not** close #621: test-project sites and the browser/mobile heads
remain, and no CI run covers it.

- **Diagnostics (trim + AOT + single-file analyzers, unique file/line/rule):** Core 34 → 0, App 18 → 0, Print 0,
  SingleView (net11.0) 0, tools/BookProof.CodeMetrics 2 → 0.
- **Analyzer policy:** a new `Directory.Build.targets` enables the three analyzers for every net11.0 project under
  `src/` and `tools/` and marks the libraries trimmable (in targets because the target framework is unknown when
  `Directory.Build.props` is read). No `[UnconditionalSuppressMessage]`, `NoWarn` or IL severity overrides.
- **Core:** a generated `ProjectJson` context backs `ValidationProfile.JsonOptions` with the same options (profile,
  workspace settings, project manifest — `ReviewProject.ProjectManifest` is now internal — and every saved-entry type
  including #623's `DocumentSplitView`); `SavedEntries` converters read and write through `GetTypeInfo<T>()`,
  `ForEntries<T>` takes generated options, the reflection-only `Default` is removed; `RecoverySession` has a nested
  context for `drafts.json` and `version.json`.
- **App:** a `PreferenceJson` context for every preference type (11 stores, `CustomWorkspaceStore`,
  `LocalReferenceLibrary`, `PrintProfileStore`); PDF verification signature, distribution report and preview book use
  named records with nested contexts; the tree header's string-path binding became `GetObservable( BoundsProperty )`.
  CodeMetrics output is a `Measurement` record with a snake_case context.
- **Compatibility:** the project manifest was byte-identical (10224 bytes) on origin/main and the new code. New Core
  test "Generated project workspace profile and recovery JSON matches the reflection serializer" (TD-75 provenance)
  compares bytes with the reflection serializer and fails if a new entry list lacks metadata; new CI test in
  `test_static_analysis_gate.py`. Existing tests changed only in call mechanics (`NavigationAndValidation`,
  `PreferenceStores`, `ProofingDictionaries`), assertions unchanged.
- **Local evidence (on `421f4527`):** Release, SingleView tests and CodeMetrics builds 0 warnings; Core 707/707; GUI
  preference 15, workspace 39, recovery 2, dictionar 10, layout 21, recent 2, verification 3, zotero 8, appearance 5,
  split 32; full GUI 748/749 before the last rebases, the one failure being the #590 resource regression below; format
  0; clones exit 0; `tests/ci` 124 OK.
- **Remaining sites:** tests/BookProof.Tests 52 (reflection JSON, `Assembly.Location` in `CoreSuite.Generators.cs`),
  tests/BookProof.App.Tests 8, tests/BookProof.SingleView.Tests 4 (linked `GuiCaptureReport.cs`); browser, Android and
  iOS heads not measured (no workloads here).

## 2026-12-08 — Regression fix: page map help braces (#590, local `d747c58a`)

The #590 `PrintSettingPageMapHelp` named `{section}` and other tokens literally, so the GUI check "UI resources
translate Serbian, fall back to neutral English and keep every format template valid" failed on main (found by the
TD-75 full GUI run). The tokens are escaped and setting help is read through `UiText.Format`; no other setting help
contains a brace. Evidence: build 0 warnings; that check 1/1, GUI page 45, print 31; format 0; `tests/ci` OK.

## 2026-12-08 — #606 Versioned reference schemes and stable textual coordinates (see `git log --grep "#606"`, local `db528c9d`)

State: pushed to main and verified locally (Core slice, no UI). Do **not** close #606: no CI run covers it, and six
design decisions in `docs/design/reference-coordinates.md` need the owner's review.

- **Model** (`Core/References/Coordinates/`, `ReviewProject.References` = `ReferenceSystemLibrary`):
  `ReferenceWork` (optional identifiers such as a CTS URN, stored only, never looked up), `ReferenceSource` (an
  edition, optionally a citation-library `BibliographicKey`), `ReferenceScheme` (`Id` + `Revision`; tied to one
  edition such as Kant A 1781 / B 1787 or source page labels, or edition-less and canonical for the work), levels
  typed `Number` / `Enumeration` / `Text` with prefixes, structured `ReferenceLabel`, point or range
  `ReferenceLocator`.
- **Labels:** `Parse`, `Format`, `Compare`, `Contains` handle Kant A/B, Stephanus, Bekker, Bible (Јн 1:14), source page
  labels and a user-defined Aquinas scheme without special code, including abbreviated ranges (A51–53, 514a–c,
  1094a1–5, Јн 1:14–2:3); labels are NFC-normalized.
- **Coordinates:** `ReferenceCoordinate` reuses the #383 `CitationAnchor` for start and optional end (a point marker
  runs to the next coordinate of the same scheme); no anchor means `Unplaced`; `Alternatives` keeps uncertain readings
  (an OCR marker read as A51 or A57). `Resolve(book)` reports Resolved, Unplaced, Missing, TextChanged, Ambiguous and
  the Duplicate / Uncertain flags without changing the book; `Find(locator)` returns all matches.
- **Editing:** `EditingSession.ChangeReferences` follows `ChangeCitations` (stale snapshot, pending draft in an
  anchored document and unresolvable anchors refused; one Undo step keeping drafts; identical change records
  nothing). Rename and split relocate anchors through `CitationAnchors.Relocation`, now shared with citations
  (`Relocate` and `ValidateCitations` unchanged); a manual merge is found by unique element ID; replacing the revision
  keeps the library but marks every coordinate unplaced.
- **Persistence:** new `references.json` archive entry, format 1, written by a source-generated
  `JsonSerializerContext` (no new reflection JSON), deterministic bytes, written only when non-empty; older projects
  open with an empty library; newer version, malformed JSON, unknown or duplicate members and invalid libraries fail
  with localized messages (6 new `ErrorText` strings, en and sr-Latn); older builds keep the entry as an unconsumed
  attachment. Nothing goes into the exported EPUB yet.
- **Owner decisions** (`reference-coordinates.md`, linked from `citation-model.md` and `PROJECT-FORMAT.md`): a separate
  library rather than citation library v2; a separate archive entry rather than a manifest member (independent of
  TD-75's manifest work); #383 anchors rather than XHTML markup or EPUB CFI (requires an element ID, which #607's
  capture would add); declared levels and prefixes rather than free strings or regex; point markers by default,
  invalid libraries refused whole; project-only data for now, with the EPUB representation left to #608.
- **New tests:** `CoreSuite.ReferenceCoordinates` (8 checks with #606 provenance); the split/rename check was shown to
  fail with relocation turned off. No existing test changed.
- **Local evidence (on `89757356`):** Release build 0 warnings; Core 706/706; GUI undo 102/102 (before the final
  rebase); format 0; clones exit 0; `tests/ci` 123 OK.
- **Open:** no command or UI; #607 (capture and provenance), #608 (navigation, extents, export) and #609 (edition
  correspondences) should build on this model.

## 2026-12-08 — #597 Grids, custom signatures, right-bound imposition, bleed, fold marks and printer calibration (see `git log --grep "#597"`, local `89ed246b`)

State: pushed to main and verified locally. Do **not** close #597: no CI run covers it, nothing was checked on a real
printer (a documented simulation stands in), two captures await a person's approval, and six decisions need the owner.

- **Custom signatures:** `signature-custom` with `signaturePages` (4–64, step 4). A signature that is not whole
  sheets is reported as `SignatureIsNotWholeSheets`; no PDF is made and nothing is scaled.
- **N-up grid:** `n-up` with `gridColumns` and `gridRows` (1–8), pages in reading order; the new
  `PrintImpositionKind.Grid` generalizes the column/row arrangement.
- **Right-to-left binding:** the existing `binding` setting reverses every row on every sheet side.
- **Bleed beyond trim:** 2-up and grids get a 2×bleed gutter; a folded sheet has no bleed at the fold; each page is
  drawn clipped to its bleed box.
- **Marks:** `PrintSheetMarks` draws crop marks (5 mm, starting bleed + 2 mm from the block) and dashed fold marks at
  the middle of a folded block, under the existing `cropMarks`.
- **Offsets and calibration:** `frontOffsetX/Y` and `backOffsetX/Y` (±10 mm, step 0.1) apply in printer coordinates
  after the back side is turned; offsets that push pages into the printer margin raise `OffsetsLeavePrintableArea`
  with the numbers. The sheet preview guides follow grids, right binding and offsets. New command
  `print-printer-offsets` opens the offsets in the inspector (Sheet & binding); command-coverage row added and the
  command matrix regenerated.
- **Finishing simulation:** `PrintFinishing.Simulate` is a documented physical model of long-edge, short-edge and
  manual duplex turning, signature nesting and reading order, manual feed order and front/back misregistration; the
  printer simulator has an adjustable back shift for negative controls.
- **Test changes with provenance:** `CoreSuite.PrintProfiles` registry count 141 → 148 for seven #597 settings (the
  #444/#594 registry requirement is unchanged); #462 tests in `CoreSuite.PrintSheets` now use shared helpers with
  unchanged assertions.
- **New tests:** `CoreSuite.PrintImposition` (4: settings and permutations for 11 variants with no lost or duplicate
  pages; finishing simulation with negative controls; bleed, marks, offsets, calibration and problems; imposed PDF);
  `GuiSuite.PrintImposition` (grid, right binding and offsets on the sheet preview, offset warning, calibration
  command, byte-identical Export PDF, book/drafts/history untouched).
- **Local evidence (on `25661617`):** clean (`--no-incremental`) Release build 0 warnings — the agent's one unexplained
  warning after its rebase did not reproduce; Core 697/697; GUI imposition 1, sheet 11, print 31; format 0; clones
  exit 0; `tests/ci` OK; `command_matrix.py --check` OK.
- **Owner decisions:** `cropMarks` also covers fold marks; `binding` drives right-bound imposition; N-up is reading
  order (handout), not cut-and-stack; the gutter is 2×bleed and crop marks start outside the bleed; offsets apply
  after the back side is turned; an invalid signature blocks the PDF instead of scaling. Captures
  `print-preview-sheet-grid.png` and `print-preview-sheet-grid-calibrated.png` await approval.
- **Open:** real printer and paper path; the logical print draws nothing outside the page box, so the bleed area is
  empty; cut-and-stack N-up; copies, page range and native printing stay with #418.

## 2026-12-08 — #596 PDF read-back preflight, image resolution, tagging and stage diagnostics (see `git log --grep "#596"`, local `99ffc418`)

State: pushed to main and verified locally. Do **not** close #596: no CI run covers it, no independent PDF/A or
PDF/UA validator was run, two captures await a person's approval, and the default PDF bytes changed.

- **Validator unavailable:** veraPDF could not be obtained (Maven Central 429; software.verapdf.org blocked by the
  proxy, 403). The preflight states on every conformance claim that it is not independently validated.
- **Read-back preflight** (`Core/Print/Pdf/`): the written PDF is read back for Media/Trim/Bleed boxes, embedded and
  subset fonts, image placements with effective ppi, the structure tree (figures without alt, tables without headers,
  skipped heading levels, language, DisplayDocTitle) and the XMP/OutputIntent claims. `PrintPdfPreflight` compares
  them with the profile (page size and bleed, unembedded fonts, low-resolution images, missing requested tagging,
  claims that differ or contradict); contradictions block. The report lists the changed settings actually applied;
  only `debugLinks` is still not applied.
- **Images:** `pdfImageDpi` drives the engine's resampling; new `pdfImageQuality` (default 85) sets JPEG quality; 0
  ppi keeps images as they are. The registry has 141 settings.
- **Tagging:** `pdfTagged` writes a structure tree through `Print/Pdf/PrintStructureTags.cs` over PeachPDF's public tag
  recorder (no engine patch); running headers and footers are artifacts. The PDF/UA-1 claim is written only with a
  title and a language; otherwise the new finding `PdfAccessibilityNotClaimed`.
- **Diagnostics ZIP:** `debugStages`, `pdfPretty` and `verbose` keep the prepared XHTML, the print stylesheet and the
  line layout; the preflight dialog saves a byte-identical ZIP. By default it redacts book text, free-text setting
  values, finding messages, document paths, attribute values, CSS strings and URLs; an "include book text" checkbox
  (off by default) disables redaction. Redaction and determinism are tested.
- **Test changes with provenance:** `CoreSuite.PrintPdf` tests 1 and 3 asserted the #461 "registered as not applied"
  behavior (cc62d49a) and are superseded by #596; `CoreSuite.PrintProfiles` registry count 140 → 141 for
  `pdfImageQuality`; `GuiSuite.PrintOutput` changed only the scripted dialog answer type, assertions unchanged.
- **New tests:** `CoreSuite.PrintPdfDiagnostics` (5: boxes and fonts; a hand-written PDF contradicting PDF/A-2B and
  UA-1 claims; tagged and UA-1 output; resampling at 300/150/0 ppi and quality 20; redaction and determinism); GUI
  `PrintDiagnosticsChecks`.
- **Rebase:** a `UiText.resx` (en, sr-Latn) conflict with #585 `41dcfa47` was resolved by keeping both sides' strings.
- **Local evidence (on `41dcfa47`):** Release build 0 warnings; Core 693/693; GUI print 30, pdf 51, diagnostic 2,
  rule 26 (page 45 and running 7 on the #590 base); format 0; clones exit 0; `tests/ci` OK.
- **Owner decisions:** default images now resample to 300 ppi at JPEG quality 85 (before effectively 96 ppi at 70),
  so default PDF bytes change; `pdfImageQuality` is not in the V17 mockup; the UA-1 claim needs a language; undated
  UA files get the fixed "undated" creation date; the "include book text" checkbox sits in the dialog heading;
  captures `print-preflight-dialog.png` and `print-preflight-diagnostics.png` await approval.
- **Open:** no veraPDF in local checks or CI; `debugLinks` not applied; the pages PDF writes no TrimBox/BleedBox;
  imposed sheets are neither PDF/A nor tagged; range and copies stay with #418; the read-back runs on the UI thread.

## 2026-12-08 — #590 Declarative page map, running-text variants and mirrored running matter (see `git log --grep "#590"`, local `23a9b0ef`)

State: pushed to main and verified locally. Do **not** close #590: no CI run covers it, the capture awaits a
person's approval, and the blank-page decision needs the owner.

- **Page map format** (`Print/Running/PrintPageMap.cs`): the `pageMap` setting is applied. One statement per line or
  `;`, `#` comments, at most 200 statements; declarative only (it runs, loads and looks up nothing).
  - Numbering ranges count physical pages (`1-4 = i`, `5 = none`, `6- = 1`, `200- = A-1`): decimal, lower or upper
    Roman, optional Unicode prefix; a prefix before a Roman numeral must end in a non-letter ("Appendix" is refused,
    not read as 509). Ranges may not overlap; pages outside every range keep numberStart / skipNumber / frontRoman.
  - `{pages}` is the label of the last plain-decimal page; unchanged without a map.
  - Variants `blank`, `first` (a page where a first-level contents entry starts), `section N`, `odd`, `even`, for
    `header` or `footer`, in that precedence, then the ordinary settings; an empty template suppresses the text.
  - Mirroring: `align = outside | inside | center` follows the binding side.
- **Labels:** logical `Label`; new `Historical` (last `pagebreak`/`doc-pagebreak` on or before the page); physical
  index. New tokens `{physical}` and `{historical}`. PDF page labels are written per page when the map numbers
  pages; contents (#589) and index (#595) follow the map through `PrintRunningMatter.Label`.
- **Blank pages:** a page with no line of text keeps its label and place but carries no running text unless a
  `blank` variant says otherwise.
- **Problems:** unreadable statements, overlaps, repeated variants or alignments and an over-limit map are left out,
  each a `PageMapNotValid` finding and an inspector problem (English, sr-Latn). `PageMapNotApplied` and
  "not applied: 590" are removed. The overlay layer is kept; margin boxes are not used.
- **Test changes with provenance:** `CoreSuite.PrintRunning` — the #459 assertion "any page map is reported as not
  applied" is superseded by #590 ("Define safe pageMap format") and now expects `PageMapNotValid` for an unreadable
  statement; token and overflow assertions unchanged; helpers became shared members. `CoreSuite.PrintInspector` no
  longer references `PrintRunningSettings.UnappliedKeys`.
- **New tests:** `CoreSuite.PrintPageMap` (5 checks: parsing and problems, variant precedence and blank pages, real
  layout with a right-hand blank page and exact PDF labels with a Cyrillic prefix, historical labels, repeat-identical
  PDF, untouched book, mirroring and overflow, contents labels); `GuiSuite.PrintPageMap` (problems while typing, read
  with the field status, cleared on correction); capture `print-page-map-{dark,light,graphite,warmlight}`.
- **Local evidence (on `a4c25bb6`):** Release build 0 warnings; Core 687/687; GUI running 7, print 29, page 45
  (full subsets on the #592 base, page-map check re-run after the #602 rebase); format 0; clones exit 0; `tests/ci`
  121 OK.
- **Owner decisions:** "blank" means "no line of text" because the engine's `IsReservedBlankSlot` is internal, so a
  picture-only page also gets no running text; running text on blank pages is off by default; `first` is a section
  start, not the document's first page; `section N` counts first-level entries (no selection by name).
- **Open:** an engine flag for blank pages; #453 `chapterMark` recto/verso is still not applied by the print;
  `PrintSettings.Change(...)` does not raise `Edited`, so inspector captures using it do not refresh the preview
  (separate defect, worth a TD issue).

## 2026-12-08 — #592 Installed-font selection and license-aware embedding (see `git log --grep "#592"`, local `c29f906c`)

State: pushed to main and verified locally. Do **not** close #592: no CI run covers it, the capture awaits a
person's approval, and three behavior decisions need the owner.

- **Installed-font selector:** `font`, `serif`, `sans` and `mono` accept any one-line family name (up to 256
  characters) besides their listed choices (`"openChoices": true` in `PrintSettings.json`). The Print inspector lists
  the fixed choices, then every family the engine finds installed; the single-view heads list none.
- **Field warnings:** the font, generic-family and `embedFamily` fields say when a stated family is not installed or
  its license forbids embedding, in the print finding's wording.
- **License rights:** `FontEmbeddingRights` reads OS/2 `fsType` from TTF/OTF, the first face of a collection, WOFF
  and WOFF2; with several usage bits the least restrictive counts; unreadable rights are unknown, never granted. The
  engine always embeds outline subsets, so a font must permit embedding, subsetting and outlines.
  - A refusing book font is not given to the engine; the text falls back and a finding names the file and reason.
  - A book font with unreadable rights is used, with a finding that the rights are unconfirmed.
  - A refusing installed font is reported only; the engine cannot leave it out of the PDF.
  - `PrintLayout.Fonts` lists every face used with its rights.
- **Generic remapping:** a profile's serif/sans/mono family that is not installed is mapped once the book's own
  `@font-face` font of that family loads.
- **Font sizes:** the absolute size in the `font` shorthand is now rescaled like `font-size`; legacy `<font size>`
  (1–7, ±N), which the engine ignores, prints at the HTML Standard size and follows rescaling; the book's own CSS
  still wins.
- **Test change with provenance:** `CoreSuite.PrintFonts` now expects `font: 12pt serif` → `font: 1.2rem serif` (5
  rescaled sizes, not 4). This reverses the #447 decision "the font shorthand is not rescaled" (Fable notes
  `2b6cf278`) under #592's "font-size mapping including unsupported shorthand/legacy cases". Helpers moved to shared
  members with unchanged assertions.
- **New tests:** `CoreSuite.PrintFontRights` (6 checks: fsType for TTF/WOFF/WOFF2, open choice and warnings, generic
  remapping with a portable font, Latin/Cyrillic fallback, searchable text layer, profile reset, `0x0002`/`0x0100`/
  `0x0200` refused and `0x0006`/`0x0008` used, no OS/2 table reported, shorthand and legacy sizes) using SIL OFL fonts
  from the PeachPDF submodule; `GuiSuite.PrintFonts` (installed families offered, chosen, missing warned, reset).
- **Local evidence (rebased on #588 `7ce6d4f9`):** Release build 0 warnings; Core 680/680; GUI font 12, print 28,
  column 10, hyphen 4; format 0; clones exit 0; `tests/ci` OK.
- **Owner decisions:** restricted book fonts are replaced by a fallback (print changes); restricted installed fonts
  are only reported; books with `<font size>` now print at different sizes even without font settings; capture
  `print-font-families-{light,dark,graphite,warmlight}` awaits approval.
- **Open:** no engine switch for whole-font embedding or omitting an installed font (`embedAll`/`subsetFonts` off is
  only reported); no portable test of a refusing installed font; WOFF2 collections read as unknown; the Typography
  ribbon font field lists only fixed choices.

## 2026-12-08 — #588 Print columns and hyphenation coverage (see `git log --grep "#588"`, local `c8231e5c`)

State: pushed to main and verified locally. Do **not** close #588: no CI run covers it, and no captures were made.

- **Columns reach the print** with no PeachPDF change. The engine already fragments columns across pages.
  `PrintColumnStyle` writes the user CSS on `bookproof-document[data-bookproof-document]` (`PrintFlow.BookDocuments`):
  - a stated count sets `columns` and the resolved gap (profile, then book, then 3.175 mm); generated title page,
    contents, collected notes and an index without its own section stay in one column;
  - a count of 1 gives no multi-column layout;
  - a stated gap alone replaces the gap of the book's own columns;
  - neither stated: the book's CSS decides.
- `PrintAuthorStyle` reads the count from the `columns` shorthand (`CssProperties.Columns`). `notApplied: 588` is
  removed from `columns` and `columnGap`; `command-coverage.md` is updated.
- **New finding `HyphenationPatternsMissing`** (`PrintHyphenationLanguages`): only with hyphenation on. The engine
  lists no supported languages, so each `lang` in the print text is probed on up to 64 of its own words of 8+ letters
  and reported when none breaks (Hungarian is the tested case). A language without long words is not judged.
- **Evidence in tests:** `CoreSuite.PrintColumns` (CSS cases, side-by-side 2 and 3 columns, gap offset, letter order,
  kept paragraphs finish, contents stays single-column, 80-row data table crosses columns and pages whole);
  `CoreSuite.PrintBreaks` (hyphenation through `<em>` and a link across a page in 1 and 2 columns keeps every
  `StructureAnchor` and rebuilds the source text; PDF letters match the layout; the Hungarian finding);
  GUI `PrintColumnSettings` (preview PDF byte-identical to `BookPrintService.RenderAsync`, applied ribbon fields,
  undo) and `PrintHyphenationPatternFinding`.
- **Local evidence (rebased on #593 `b1732f01`):** Release and single-view builds 0 warnings; Core 674/674; GUI
  print 27, column 10, hyphen 4; format 0; clones exit 0; `tests/ci` 121 OK.
- **Engine limits (fork unchanged):** `widows` does not apply at a column boundary; a bottom-of-page footnote called in
  a right column was once printed on the next page (no finding or test yet); hyphenation patterns are missing for
  Hungarian and Vietnamese among others; the book's own body columns did not reach the generated contents page.
- **Open:** no captures (design not approved); no `column-span: all` option for headings; the footnote-in-columns
  placement needs a finding or a fork fix; the language probe is a heuristic; per-table linearization stays the
  `role=presentation|none` attribute.

## 2026-12-08 — #593 Replacement cover and PDF output metadata (see `git log --grep "#593"`, local `a93e969c`)

State: pushed to main and verified locally. Do **not** close #593: no CI run covers it, and the cover preview capture
needs a person's approval.

- **Cover modes:** `coverMode` prints the book's own cover, a generated title page or no cover. In the source mode,
  `coverFile` names a local PNG, JPEG, GIF or WebP image that replaces the book's cover page (or prints first in a
  book without one) unless `preferSourceCover` keeps the book's cover. `coverAspect` fits or fills the text area. The
  cover prints on a named page, so it stays one page.
- **Ownership decision:** the replacement image is an output asset of the profile. The profile and project keep
  only its absolute path; it is read at each print and never copied into the project or the canonical EPUB. The
  Publishing "Book cover" command stays the way to change the book's own cover.
- **Validation:** path, existence, size (32 MB at most) and image signature are checked before reading. An unusable
  file is reported under its inspector field and as a print finding, and the book's cover is printed instead. A mode
  that prints no replacement says the named image is unused.
- **Inspector:** path box, Browse (image picker) and a preview with pixel size and type; a cancelled picker changes
  nothing.
- **PDF metadata:** publication date as creation and XMP dates; publisher, language, ISBN, tags and rights to Dublin
  Core; rating to `xmp:Rating`; series, series index and sort names to the Calibre XMP schema, inherited from EPUB
  file-as refinements and Calibre metadata. Fields that cannot be written become findings (all of them in an undated
  plain PDF, the Calibre fields in PDF/A); an unreadable date or rating is reported in the inspector.
- **Title page:** details are labelled in the output language where a translation exists (English, Serbian Latin)
  and the page carries that language. The language override names the output and its title page; layout and
  hyphenation keep the book's language.
- **Test changes with provenance:** `CoreSuite.PrintMatter` (#457, 7281397d) now expects the labelled title page;
  `CoreSuite.PrintPdf` (#461, cc62d49a) expects the PDF/A finding for the Calibre fields; `CoreSuite.PrintInspector`
  (7a2514ab) no longer lists the cover fields as unapplied. Each follows from the #593 acceptance criteria.
- **Local evidence (rebased on #594 `0de62303`):**
  - Release build: 0 warnings.
  - Core 668/668, including the new `CoreSuite.PrintCover`.
  - GUI: cover 8, print 25, footnote 12, including the new `GuiSuite.PrintCover`.
  - Format 0; clones exit 0.
- **Open:**
  - The running header can still print on the cover page.
  - The inspector preview reads the image synchronously.
  - The Calibre XMP fields are not verified in Calibre itself.
  - No Cyrillic (sr-Cyrl) title page labels.
  - The cover preview capture awaits a person's approval.

## 2026-12-08 — #594 Collected notes, endnotes and the footnote placement policy (see `git log --grep "#594"`, local `0de62303`)

State: pushed to main and verified locally. Do **not** close #594: no CI run covers it, and the owner should confirm
the policy decision.

- **Policy decision** (in `command-coverage.md`, "Footnote placement policy"):
  - The default is now **bottom-of-page**, as #522 required and tested and as the V17 footnote dialog lists first.
  - `at-source` applies only when a profile states it; the `Unstated` enum value is removed.
  - Endnotes, notes nothing calls, and notes called from another document never move.
  - End-of-chapter and end-of-book notes become an endnote collection (`epub:type="endnotes"`, `doc-endnotes`).
  - **The owner should confirm this default.**
- **Headings and backlinks:**
  - A new `footnoteTitle` setting gives the heading (default "Notes"; empty prints no heading).
  - End-of-book notes are grouped under each chapter title.
  - Each moved note gets a numbered doc-backlink to its call.
- **Numbering:** a new `footnoteNumbering` setting offers as in the book, per chapter or continuous. Only the first
  run of digits changes; a note called twice keeps one number, and symbol calls keep their symbol. The registry now
  has 140 settings.
- **Repeated IDs:** `PrintRepeatedIds` gives a separate print ID to an ID repeated across or within documents and
  updates the links to it. This also fixes a duplicate-key crash in `ElementOrder`. Source anchors keep the author's
  IDs.
- **New findings:**
  - `NoteReferenceUnresolved`;
  - `NoteTargetDuplicated`;
  - `FootnoteNotPrinted`, for a bottom-of-page note taller than the page, which the engine drops. The print now
    reports it instead of losing it silently.
- **Engine fix on the BookProof side:** every bottom-of-page footnote used to land on page 1. A zero-size call box
  (`content: counter(footnote); font-size: 0`) fixes it, and the tests check the note's PDF page against its call's.
- **Local evidence:**
  - Release build and single-view build: 0 warnings.
  - Core 663/663; `CoreSuite.PrintNotes` was rewritten into 6 checks that read the PDF.
  - GUI: footnote 12, print 24, note 23, including the new `PrintFootnoteSettings`.
  - Format 0; clones exit 0; `tests/ci` 121 OK.
- **Open:**
  - A bottom-of-page note taller than the page needs a PeachPDF patch.
  - Endnotes are not renumbered.
  - Footnote text is missing from the layout text runs; only the PDF text is checked.
  - The "Notes" heading default is not localized.
  - No captures.

## 2026-12-08 — #595 Printed index with the final page labels (see `git log --grep "#595"`, local `3333c9ac`)

State: pushed to main and verified locally. Do **not** close #595: no CI run covers it, the look needs approval, and
the open points below remain.

- **Source:** the book's semantic index through `SourceIndex.Read`, now shared by *Insert index* and print: marked
  `epub:type="index-term"` occurrences and the `index`/`index-entry`/`index-locator` markup. The print reads it on its
  worker thread through `FootnoteCatalog.Capture( BookSnapshot )`.
- **Page labels:** `LabelGeneratedPagesAsync` is one convergence loop for the contents (#589) and the index, at most 3
  extra rounds. Labels that never settle give `IndexPageLabelsUnsettled`.
- **Findings:**
  - a locator to an unmarked term or a repeated locator;
  - duplicate terms, which are merged;
  - no index section;
  - no marked terms.
- **Collation:** `PrintIndexCollation` groups terms by script (no letter first, then the index language's script, in
  a Serbian index the other Serbian script, then the rest). Each group is sorted with its own ICU collation (Serbian
  Latin c č ć d dž đ … lj … nj).
- **Placement:** the printed list replaces the book's list inside a copy of its index section, keeping its heading.
  Without a section, it goes into an extra document after the last one, without a heading, and that is reported.
- **Entry format:** `Term, 1, 2`, with one link per page to the first occurrence there. Entries without locators
  print as text.
- **Fixes:**
  - The page of an occurrence is found character by character, because block-level runs gave the wrong page.
  - The #589 fallback links no longer take `index-locator` links.
- **Settings:** V17 has only `printIndex`, whose not-applied mark is removed.
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 660/660. The 3 new checks read from the PDF the text, the page labels (arabic and Roman), the links and
    their destinations, and the byte-identical book; 30 front entries converge.
  - GUI: print 23, index 3. Single-view build 0 warnings.
  - Format 0; clones exit 0; `tests/ci` 121 OK.
- **Open:**
  - No captures.
  - No heading for an index without a section of its own (needs a decision).
  - No letter group headings, sub-entries, "see" cross-references or `doc-index` role.
  - The index is not in the PDF outline.
  - Locators outside the spine count as unresolved.

## 2026-12-08 — #574 Browser document workflow (see `git log --grep "#574"`, local `c36c99b2`)

State: pushed to main. Every acceptance item is met, with existing CI evidence: browser job
[147251366415](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47995387436/job/147251366415) of build 818
at `801019ed` passed the document workflow in Chromium, Firefox and WebKit. #574 can close after the next browser job
that contains this commit passes as well, because the new assertion first runs there.

- **The old failure** "The exported chapter is missing the committed browser edit" no longer occurs. It was a test
  bug:
  - The script typed with Playwright `keyboard.insertText` after `Control+End`.
  - Avalonia 12.2.1's browser host takes text only from `keydown`/`compositionend`, so the `beforeinput`/`input` pair
    was dropped.
  - `b4007c9f` had already switched to typed keys.
- **New check:** the test now asserts that the typed edit repainted the Code editor before export ("The typed browser
  edit did not reach the Code editor"), so a lost input has its own message.
- **docs/PLATFORMS.md** records the cause and the build 818 Chromium memory: 10 to 11 MiB V8 heap; locally 8 to
  11 MiB for the 10.5 MB uncompressed large fixture, with export in 2.6 to 3.2 s.
- **Local evidence:**
  - The published site, `smoke.mjs`: Chromium passed; Firefox and WebKit are not installed and reported SKIP.
  - Release build: 0 warnings; format 0; clones exit 0; `tests/ci` OK.
- **Possible follow-up for Avalonia:** text that arrives only as `beforeinput`/`input` (some soft keyboards and
  dictation) is ignored by the browser host. Typing with a real touch keyboard has not been verified.

## 2026-12-08 — TD-76 (#622) Review selected changes fails under load: cause found and fixed (test-only)

State: pushed to main (see `git log --grep "#622"`, local `d848807a`). This can close with a passing CI test job on a
SHA that contains it.

- **The check:** "Review selected changes previews exactly the selected visible identities…"
  (`GuiSuite.SelectedBatch.cs`, from `bd23ca85`, #323).
- **Reproduced:** 3 concurrent copies × 40 runs at load average about 6 on 4 cores failed **93 of 120**. Every
  failure was `A changed selection still recorded the batch`. A probe showed `reviewed=0 undo=False`, so the batch
  was correctly refused, but its status message had been overwritten by "Selected change located…".
- **Cause, in the test timing:**
  - The scripted dialog answer changes the selection and returns at once.
  - That starts change navigation, which waits 35 ms (`ChangeNavigationMilliseconds`) and then writes its own
    status.
  - Under load the command outlasts the debounce, so the navigation's status replaces the batch outcome.
  - A real modal dialog stays open far longer than 35 ms, so the product is not affected. Undo and atomicity were
    never affected either.
  - Waiting on `SelectedChangeTask` after `Execute` made the old test fail deterministically, 5 of 5 without load.
- **Fix:** the scripted answer awaits `studio.SelectedChangeTask`, the navigation its own selection change started,
  before it returns `true`. The wait is bounded by `Pump`/`UiWaitTimeout`, there is no sleep, and no assertion was
  weakened.
- **After the fix:** 120 of 120 passed under the same load, and 30 of 30 after rebasing.
- **Checks:** Release build 0 warnings; format 0; clones exit 0; `tests/ci` 121 OK. GUI: batch 6, review 82.

## 2026-12-08 — #589 Printed contents from the NCX, fallback links and final page labels (see `git log --grep "#589"`, local `c041c455`)

State: pushed to main and verified locally. Do **not** close #589: no CI run covers it, and there are no captures.

- **NCX source:** the printed contents read the NCX through the spine `toc` attribute or the NCX media type, but
  only when the navigation document gives no entries (`PrintContentsSources`).
  - It keeps the NCX's nesting and ignores its DOCTYPE.
  - An unreadable NCX gives no entries.
- **Fallback links** (`tocThreshold`, `tocMaxLinks`): only for generated contents, never for the book's nav or NCX.
  They are added in reading order up to the limit. Note references, back links, web links, links outside the reading
  order and places already listed are skipped.
- **`tocDuplicate`:** a link with a label already listed is added only when the setting is on and it leads to a
  different place.
- **Settings:** all three now apply, so their `notApplied: 589` marks are removed.
- **Leader dots:** each line is a #461 link with the label, followed by an unlinked `span.bookproof-contents-page`
  whose `::before` holds `leader(dotted)` and the page.
- **Final logical page labels:** for numbering that is not the default (for example roman front matter),
  `BookPrintService.LabelContentsPagesAsync` lays out again until the labels settle, at most 3 extra rounds.
  - Labels that never settle give the finding `ContentsPageLabelsUnsettled`, in English and sr.
  - With the default numbering, the engine's `target-counter` is kept.
- **The canonical nav and the book bytes** are unchanged.
- **PeachPDF fork patch waiting for the owner:**
  `docs/design/peachpdf-patches/0001-read-a-leader-as-the-space-between-words.patch` (local fork commit `dd3cd830`).
  The engine joins the words on either side of a `leader()` into one text run, so the link text and the page number
  read as "Uvod2". The runner could not push to the fork, because attaching that repository was denied. The main
  commit works without the patch through the span form. See that folder's README for `git am` and the submodule
  bump.
- **Local evidence:**
  - Release build and single-view build: 0 warnings.
  - Core 657/657. The 3 new checks cover the NCX, the fallback links, and roman labels `i,1,2,3` with PDF links to
    the entry pages and 40 entries that converge.
  - GUI: print 22, contents 9, toc 5.
  - Format 0; clones exit 0; `tests/ci` 121 OK.
- **Open:**
  - No captures.
  - No test triggers the unsettled-labels finding.
  - Fallback links are added at level 1 after the generated entries.

## 2026-12-08 — #591 Print preview comparison, sharp zoom and pane widths (see `git log --grep "#591"`, local `cd8d9b68`)

State: pushed to main and verified locally; partly implemented. Do **not** close #591: no CI run covers it, the
margin guides from the engine geometry are missing, and the new captures need the owner's approval.

- ***Before/After*** (`print-compare`) is now a real Preview command.
  - It compares the Original's print under the same profile with the Revision's. Without an Original, it uses the
    Revision with the profile before its last change.
  - Both prints come from the same `PrintEngine` as the export.
  - Pages are compared by laid-out text, character for character.
  - Both halves share one scale and step together. The status line says "N of M pages differ".
  - With nothing to compare, the command is disabled with a reason.
  - Code: `Print/Preview/PrintPreviewComparison.cs`, `StudioWindow.PrintPreview.cs`, `PrintPreviewPanel.cs`.
- **Sharp zoom:** beyond the preview resolution, a page is re-rasterized at a doubling DPI. It is capped by
  `Print:MaximumZoomDpi` (440) and 16 MP per image, with its own bounded cache (`PrintPreviewImages.cs`). Fit returns
  to the ordinary images, and Ctrl+wheel zooms.
- **Pane widths:** the Print workspace keeps its own Revision and preview column weights, saved with the project.
  Invalid values fall back to an even split.
- **Sheet that cannot be imposed:** the message gives the size needed and the printable area in millimetres (for
  example 296 × 210 needed against 291 × 204), using the same `PrintSheetFit` arithmetic that decides the problem.
- **GUI test through the ribbon covers:**
  - the Before PDF equal to a direct engine render of the Original;
  - export equal to the preview PDF, with the books unchanged;
  - facing spreads and a page only one print has;
  - a 480 px width and calibrated 125 % actual size;
  - stale and cancelled work never shown;
  - leaving the workspace stops the work;
  - the earlier-profile basis.
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 654/654.
  - GUI: print 21, preview 62, compare 18.
  - Single-view 6/6 (before the final rebase).
  - Format 0; clones exit 0; `tests/ci` 121 OK.
  - Captures: 185, with 17/17 baselines matching.
- **Captures for the owner to review:** `print-compare-{light,dark,graphite,warmlight}-{narrow,normal,wide}` and
  `print-compare-facing-light-normal`.
- **Open:**
  - Margin guides from the engine's real page geometry. `PageBandGeometry` is internal to the PeachPDF fork, so this
    needs a fork change.
  - Changed pages are reported only in the status line, not marked on the pages.
  - The default profile cannot impose its own A5 pages on A4 landscape with a 3 mm margin.
  - The pane widths are not part of the layout presets.
  - In one capture, the window status bar still says "Preparing…" after the preview has finished.

## 2026-12-08 — #587 Paragraph and CSS inspector feedback (see `git log --grep "#587"`, local `bcd5abab`)

State: pushed to main and verified locally. Do **not** close #587: no CI run covers it, the design is not approved,
and the open points below remain.

- **Already on main from `7a2514ab`:** the excludes/appliesWhen marks, the spacing-mode exclusion, and problems at the
  extraCss/otherCss fields.
- **Computed preview:** each line-height and spacing field states what the print does, from the same
  `PrintParagraphStyle` the engine uses. The line height says which of the book, the leading, the minimum or the
  exact height decides it; spacing gives the space, or names the spacing mode that replaces it. Assistive technology
  reads the same line.
- **Minimum line height for elements and classes** (`PrintLineHeightFloor`): applied to the print's copies of the
  stylesheets and style attributes.
  - A value below the minimum is raised in its own unit and keeps `!important`.
  - `inherit`, `unset` and higher values are left alone.
  - Absolute lengths, `normal`, `var()`/`calc()` and the `font` shorthand are counted, not guessed.
  - The book is never changed.
- **Engine checks** (`CoreSuite.PrintLineHeights`):
  - an important class line height beats the style attribute and is raised to 15pt;
  - important print-only CSS wins at 18pt; a reset gives 10pt;
  - minLeading -1 and 301 are refused;
  - equal settings give equal PDF bytes, and the preview shows that PDF.
- **Escaped property names** are read the way a CSS parser reads them (`m\61rgin` is `margin`).
- **Colour shorthands** (`background`, `text-decoration`, a `border` that is not expanded) are counted and shown at
  the colour filter field.
- **The sourceCss default stays off, as V17 says, but is no longer silent.** The inspector counts what the profile
  does to the book's own styles, and the book is never edited.
- **The paragraph controls** are inspector fields, as the V17 reference requires; no ribbon commands were added.
- **Local evidence:**
  - Release build and single-view build: 0 warnings.
  - Core 648/648, including 4 new checks.
  - GUI: print 19, inspector 28, typograph 10, including `GuiSuite.PrintSettingPreview`.
  - Format 0; clones exit 0; `tests/ci` OK.
  - The isolated captures `print-paragraph-preview-*` and `print-spacing-preview-*` show 0 clipped and 0 unnamed
    controls.
- **Open:**
  - Uncompared line heights and colour shorthands are reported only in the inspector, not as print layout findings.
    That needs `PrintLayout`/`PrintStyles.Findings`, which was left alone during #602.
  - The counts are per book, not per rule.
  - Exact line height still applies only to `body, p`.
  - The label "Exact line height (0 = automatic)" is cut off at the default inspector width, as before this change.

## 2026-12-08 — Capture findings fixed: floating title class (TD-30, #529) and the print preview capture race

State: pushed to main. The full capture comparison now matches **17/17** approved baselines, and no baseline needs
approval.

- **Status bar:** the culprit was `6455617e` (TD-30). `StudioControls.Text` began taking the full class name, but
  `StatusPanel` still passed `status-drafts`/`status-issues`. Main fixed this in parallel in `c355dc52`, and that fix
  is kept.
- **Floating window title** (TD-30 follow-up, "Restore the weight of the floating document title…"):
  - The floating document window title from `ed84f40d` (#579) still passed `"strong"`, so it lost its bold weight.
    It now uses `StudioClasses.Strong`.
  - `tests/ci/test_architecture.py` now refuses a string literal as the class argument of `Text`/`ChromeText`. The
    check fails when `"strong"` is restored.
- **Print preview capture race** ("Wait for the print preview before the Print workspace captures", test-only, src
  unchanged):
  - `SettlePrintPreview` waits for `PrintPreviewTask`, one layout pass and `PrintPreviewPanel.ImagesTask`, then checks
    that a print is shown. `CaptureTab` and `CapturePrintInspector` use it.
  - The waits share a named `UiWaitTimeout` (20 s) with `Pump`/`WaitForUi`, and there is no blind sleep.
  - Two renders of the 84 ribbon captures were byte-identical, and none shows "Preparing the print preview".
- **Local evidence:**
  - Release build: 0 warnings.
  - Format 0; clones exit 0; `tests/ci` OK.
  - `capture_gui.py --compare`: 164 captures, 17 of 17 baselines match.

## 2026-12-08 — #602 Unified versioned findings registry (see `git log --grep "#602"`, local `c92ec572`)

State: pushed to main and verified locally with the **full** GUI suite. Do **not** close #602: no CI run covers it,
and the open points below remain.

- **Core** (`Review/Findings/`):
  - `Finding`: a typed identity (source, run, position), source and scope, severity, the source's own category, a
    stable anchor (side, path, offset, length) and a status (open, accepted, ignored). There are three kinds:
    validation, proofing and accessibility.
  - `FindingsSnapshot`: immutable results that record their input (session, revision, draft version) and their
    lifecycle (running, completed, failed, cancelled, superseded).
  - `FindingsRegistry`: one current result per source and per session. It accepts a result only from the latest
    run, if that run was not cancelled and did not read an older draft.
  - `FindingCapability`: corrections and ignores only from the editable Revision, each refusal with its reason, and
    one shared navigation helper.
- **Consumers** (`Studio/Review/Findings/StudioWindow.Findings.cs`):
  - The Problems table, the counters, the ribbon's category counter and previous/next read the published validation
    result.
  - The proofing queue keeps only its settings. Ignore once, ignore all and accepted suggestions are new versions of
    the result.
  - Manual and live proofing and the recheck after a replacement are registry runs.
  - The correction commands ask the registry.
  - The accessibility audit publishes its result.
- **Local evidence:**
  - Release build of the solution: 0 warnings.
  - Core 639/639; single-view 6/6.
  - **Full GUI suite: 731/731.**
  - Format 0; clones exit 0; `tests/ci` 121 OK.
- **Captures:** 16 of 17 approved baselines differ, the same way on the base `d4659acf`, pixel for pixel. See the
  findings below.
- **Open:**
  - The ribbon's severity text still formats from the validation result object; its numbers are equal by
    construction and checked against the registry.
  - The accessibility findings appear only in their own dialog, not in the shared Review table.
  - Behaviour change: a newer live-proofing pass now supersedes an older manual run that is still in flight.

### Findings for TD issues (found while verifying #602)

- **Stale baselines on main.** In 16 of the 17 approved Linux baselines (application-menu, compare-two-way, the
  light-normal ribbons and the ribbon-home variants), "0 drafts" and "0 issues" in the status bar now render in larger
  dark text instead of the blue/brown style. The change is identical on `d4659acf`, so it entered main before #602.
  Either the style change was intended and the baselines need re-approval by a person, or the status-bar classes
  regressed. Look at the recent style-class work (TD-30, `6455617e`/`08cfc413`).
- **Print preview capture race.** `CaptureTab` in `GuiSuite.RibbonCaptures.cs` runs only pending UI jobs before the
  picture and never waits for the asynchronous print preview. 14 of the 15 light Print ribbon captures show
  "Preparing the print preview…", and one capture flips depending on timing.

## 2026-12-08 — #392 Bibliography settings (see `git log --grep "#392"`, local `c94a2e70`)

State: pushed to main and verified locally. Do **not** close #392: no CI run covers it, and the dialog's design needs
approval.

- **Model:** `BibliographySettings` (heading, level h1–h6, placement Caret, EndOfBook or OwnDocument) is stored as
  `CitationLibrary.Bibliography`, beside the style and locale. When it is missing, the old defaults apply: the
  localized "Bibliography", h2, at the caret.
- **Placement:**
  - At the caret: the existing #393 insertion.
  - End of book: after the last block of the last editable spine document.
  - Own document: a new spine document `bibliography.xhtml` (or the first free `-N`).
  - The last two go through `EditingSession.PlaceBibliographyAsync` as one transaction, and refuse a second generated
    bibliography.
- **Dialog:** *References → Bibliography → Settings* (`bibliography-settings`, no longer a ribbon gap).
  - It previews the heading markup and the placement, and names whether the project style puts citations in notes or
    in the text.
  - Use is one Undo step; Cancel changes nothing.
  - The command is in the References ribbon and therefore in the References workspace.
- ***Insert bibliography*** starts from the saved heading and level.
- ***Refresh*** applies the saved heading text and level as a `BibliographyHeading` change. A heading with markup is
  kept as `HeadingEdited`. The section is never moved.
- **Decisions:**
  - Note or in-text behaviour comes from the style's class.
  - Layout options come from the style.
  - A heading typed in the Insert dialog applies to that insertion only.
  - Print output-only overrides are documented as not supported.
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 640/640 (5 new); single-view 6/6.
  - GUI: citation 15, bibliography 6, refresh 18, references 22.
  - Format 0; clones exit 0; `tests/ci` 121 OK.
  - The isolated captures `bibliography-settings-*` show 0 clipped and 0 unnamed controls.
  - `command-matrix.md` was regenerated, which also refreshed rows that were already stale on main.
- **Open:**
  - The owner's decision on the bibliography locale without a saved locale (#388).
  - Moving an existing bibliography when its placement changes.
  - The rest of #467 (another runner).

## 2026-12-08 — #394 Note-style citations in linked footnotes (`62dfec8e`)

State: pushed to main and verified locally; partly implemented. Do **not** close #394: no CI run covers it, and the
issue's provider and propagation items remain.

- **Markup** follows the existing *Insert footnote* convention, with `CitationNotes` as its one owner:
  - at the caret, an `a epub:type="noteref" role="doc-noteref"`;
  - in the same document, an `aside epub:type="footnote" role="doc-footnote"` holding the citation span and a
    backlink.
- **Add** (#388) in a note style writes the reference and the note as one Undo step.
  - A profile that does not allow the markup is refused (`ActiveProfileDisallowsCitationNote`).
  - An invalid draft is kept, and the Original is refused.
- **Refresh:**
  - re-renders citations inside their notes and renumbers the references;
  - moves inline generated citations into new notes when the style becomes a note style, and back when it becomes an
    in-text style, with an exact round trip;
  - keeps a note edited by hand as written, reports it, and still renumbers its reference.
  - The new change kinds are NoteNumber, MovedIntoNote, MovedIntoText and NoteEdited.
- **Decisions:**
  - The note carries no `data-bookproof-generated` marker. The library's generated occurrence and the structure
    identify it, so the published EPUB stays plain.
  - The label is the citation's position in reading order (the CSL note number), so hand-written footnotes are not
    counted.
  - A new note goes before the next generated note, otherwise at the end of the body. Notes an author moved are not
    reordered.
  - A caret inside a footnote gets an inline citation.
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 635/635, including 5 new checks in `CoreSuite.CitationNotes.cs`.
  - GUI: citation 15, bibliography 4, refresh 17, including 2 new checks in `GuiSuite.CitationNotes.cs`.
  - Single-view 6/6; format 0; clones exit 0; `tests/ci` 121 OK.
  - The bundled Chicago 18 style gives a repeated work its short form instead of *ibid*. *Ibid* is covered by the
    Core note-style fixture.
- **Open:**
  - Re-reading and comparing provider metadata, and offline or partial provider failures.
  - Propagation across workspaces, and invalidation of print snapshots.
  - *Bibliography → Settings*.
  - Endnotes in another document.
  - Captures and CI evidence.

## 2026-12-08 — #603 Platform credential storage for the Zotero Web API key (see `git log --grep "#603"`)

State: pushed to main and verified locally. Do **not** close #603: no CI run covers it, and the Windows and macOS
stores have only been compiled.

- **Core** (`Infrastructure/CredentialStore.cs`):
  - `ICredentialStore`, asynchronous and cancellable;
  - `CredentialIdentity`, named `BookProof/<service>/<account>`, which refuses names that could collide;
  - availability reasons;
  - `CredentialStoreException`, whose message never contains the secret;
  - `UnavailableCredentialStore`, which keeps nothing and refuses writes.
- **Platform stores** (`App/Startup/Credentials`):
  - Windows: Credential Manager through P/Invoke (`CredReadW`/`CredWriteW`/`CredDeleteW`), generic type, kept on this
    computer only.
  - macOS: the login Keychain through the Security framework.
  - Linux: the Secret Service through `secret-tool`. The secret goes only over standard input and output, the
    arguments go through `ArgumentList`, and there are time limits and cancellation.
  - The browser, Android and iOS builds are session-only.
  - No new package or native library.
- **Behaviour:**
  - The key is remembered only on opt-in ("Remember the key on this device"). The option is shown only when a store
    is available; otherwise the dialog says why.
  - A new key replaces the remembered one. A key the API refuses is removed, and Disconnect removes it.
  - An unreachable Zotero keeps the key.
  - Only the remembered/not choice is written to `zotero-web.json`.
  - A store that refuses never leads to a silent downgrade, and a key it would not remove is never used again.
  - Startup contacts neither the store nor the network, by decision. The key is read only on Refresh.
- **Tests** use fake keys and an in-memory scripted store:
  - remembering, replacing and removing the key, with account and provider isolation and offline work;
  - unavailable and refusing stores;
  - the dialog option;
  - a restart with zero store reads and zero API requests;
  - no written file contains the key;
  - a fake `secret-tool` round trip, denial and cancellation.
- **Local evidence:**
  - Release build and single-view build (net11.0 and browser): 0 warnings.
  - Core 628/628.
  - GUI: zotero 8, web api 5, credential 3.
  - Format 0; clones exit 0; `tests/ci` 121 OK.
- **Platform evidence:** this container has no Secret Service (no `secret-tool` and no `org.freedesktop.secrets` on
  a private session bus). The real factory chose the Secret Service store and reported it missing, so the
  unavailable path was exercised for real. Windows and macOS were compiled only.
- **Open:**
  - Real round trips against Credential Manager, the Keychain and a running Secret Service. The macOS runner could
    host an opt-in Keychain check.
  - Stores for the Android Keystore and the iOS Keychain.
  - No retry for a key the store refuses to delete.
  - The Linux availability answer is cached for the session.
  - No capture of the new dialog option.

## 2026-12-08 — #388 Add citation in the saved project style and locale (`9ee961db`)

State: pushed to main and verified locally. Do **not** close #388: no CI run covers it, and the open points below
remain.

- **Defects found:**
  - *Add citation* ignored the project locale that #392 saves. It used the language inherited at the caret, so a
    saved sr-Latn-RS or sr-Cyrl-RS still produced English or inherited terms.
  - Add and Refresh disagreed. In a `lang="sr-Latn"` paragraph without a saved locale, Add wrote "str. 12" and the
    next refresh rewrote it to "p. 12".
- **Fix:**
  - Style and locale come from the library through `CitationStyles.Choice`; the unused `CitationStyles.For` is
    removed.
  - `CitationStyleChoice.LanguageAt` is the one language rule: the saved locale, then the language inherited at the
    citation, then the book's, then the style default, then en-US.
  - Add renders its new cluster through `CitationScope.Of`, among the book's citations in reading order, so records,
    numbering and disambiguation (#391) match Refresh exactly.
  - Refresh renders each citation in its own language, once per distinct language with all citations as context.
  - The generated bibliography keeps the saved locale or the style default, so #393 is unchanged.
- **Tests (each with an `Issue #388` comment):**
  - Core: Add in a saved sr-Latn-RS or sr-Cyrl-RS project gives "str. 12" or "стр. 12", the preview equals the
    inserted text, and Refresh then plans nothing.
  - Core: a refresh right after an add plans no change for the added citation, also when the add makes a "2020a"
    year suffix necessary. Only the earlier citations change, to "2020b".
  - GUI: sr-Cyrl-RS is saved through the native Citation style dialog. Add then previews and inserts
    "(Kant, 1793, стр. 12)", and Refresh reports up to date with Apply disabled.
  - GUI: Add in the References workspace inserts at the caret kept from Edit, and one Undo removes the text and the
    record.
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 628/628; single-view 6/6.
  - GUI: citation 13/0, bibliography 4/0.
  - Format 0; clones exit 0; `tests/ci` 121 OK.
- **Open:**
  - Note styles: delivered by #394 in `62dfec8e` (entry above).
  - Without a saved locale, the bibliography uses the style default while citations follow the inherited language.
  - The dialog does not explain that the style's sort can reorder a cluster.
  - The library snapshot has no page, volume or publisher fields.
  - The custom and Compare workspaces were not verified on their own.

## 2026-12-08 — #453 Structure detection review (`8ca1f4ae`)

State: pushed to main and verified locally; partly implemented. Do **not** close #453: no CI run covers it, the design
is not approved, and the print engine does not apply the result yet.

- **Ribbon:** *Detect chapters* and *Page break rules* (`print-detect-chapters`, `print-page-break-rules`) open a review
  through `PrintRibbonAction.Review` (`ReviewsFrom`). They keep their setting keys, so the "not applied (#453)"
  tooltip stays.
- **Core** (`Preparation/Structure/StructureReview.cs`):
  - `StructureReviewOptions` reads and writes chapterXpath, chapterMark, breakXpath, startXpath, removeFirstImage and
    tocLevel1–3. It writes only the values that differ.
  - `StructureReview.Preview` lists numbered entries in reading order, each anchored at document, line:column, element
    and fragment: chapter starts with their exact mark, page breaks, the reading start, the removed image and the
    contents entries per level.
  - Invalid XPath and over-limit levels are refused with localized reasons.
  - `EditingSession.PreviewStructureAsync` reads the staged Revision with its valid drafts.
- **App** (`Dialogs/Preparation/StructureDetectionDialog.cs`) is built on the shared `TransformReviewDialog`, which
  gains a settings-only mode (`ReviewsChanges = false`).
  - *Store settings* writes the profile as one inspector Undo step and never changes the book.
  - An invalid draft is kept and refuses the preview, and the Original is never changed.
  - The 24 new texts are in English and sr-Latn.
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 615/615, including 3 new checks in `CoreSuite.StructureReview.cs`.
  - Single-view: 6/6.
  - GUI subsets: structure 8/8, page break 1/1, heuristics 3/3, normalization 7/7, rule editor 5/5, dry run 4/4, print
    ribbon 2/2, print setting 6/6.
  - Format 0; clones exit 0.
  - `tests/ci`: only the main failure from the #600 publication files.
- **Captures:**
  - The four `structure-detection-*` captures render alone with 0 clipped and 0 unnamed controls.
  - In the full run, 16 of 17 approved baselines differ by 0.16–0.23 %. The difference is the validation warning
    count in the status bar of the ribbon and compare captures, a part this change does not touch. It was not
    re-measured on the base commit, so this is likely, not proven, to come from main.
- **Open:**
  - The print engine does not apply `OutputStructure` yet (#417).
  - "Page break after" has no profile setting.
  - fakeMargins and altFromMetadata have no Core.
  - EXSLT `re:test`, SVG cover images, a per-document time limit and EPUB 2 named entities are not supported.
  - The GUI does not cover a document that cannot be read; only Core does.

## 2026-12-08 — #391 CSL disambiguation, year collapsing and page ranges (`4d029ace`)

State: pushed to main and verified locally. Do **not** close #391 yet: no CI run covers it, and the options listed under "Still unsupported" remain.

- **Before:** the bundled styles reported these options as unsupported:
  - APA 7 and both Chicago styles: `disambiguate-add-names`, `disambiguate-add-givenname`, `givenname-disambiguation-rule`;
  - APA and Chicago author-date: `collapse="year"`;
  - both Chicago styles: `page-range-format="chicago-16"`, `disambiguate="true"`, and `position="ibid ibid-with-locator"`.
- **Now:** all bundled styles (APA 7, Chicago notes and author-date, IEEE, the BookProof default) report zero findings.
  - **Disambiguation** follows the CSL 1.0.2 order, in `Processing/CslDisambiguation.cs`: add names, then add given
    names (all five rules), then the `disambiguate` condition, then year suffixes in bibliography order. It also
    applies to the bibliography.
  - **Grouping** (`Processing/CslCiteGrouping.cs`): `cite-group-delimiter` and `collapse="year"`.
  - **Page ranges** (`CslPageRange.cs`): expanded, minimal, minimal-two, chicago/chicago-15 and chicago-16.
  - A space-separated `position` list is validated value by value.
  - Bug fix: with author suppression, an editor standing in for the author no longer falls through to the title.
- **New limit:** `CslLimits.MaximumDisambiguationRenders` = 250 000. Data beyond it is refused with
  `ErrorText.CslDisambiguationBudgetExceeded`, in English and sr-Latn.
- **Still unsupported, reported as findings:** `collapse="year-suffix"` and `"year-suffix-ranged"`,
  `subsequent-author-substitute`, and the `et-al-subsequent-*` options.
- **Documented gaps** in `docs/design/citation-model.md`:
  - `citation-label` is not generated;
  - the `disambiguate` condition is not switched on one element at a time;
  - letter-prefixed and roman page ranges are left as written.
- **Deliberate differences from citeproc-js:**
  - Without a `cite-group-delimiter`, cites in a group are joined with ", ". The spec and APA require this.
  - Year suffixes follow bibliography order, as the spec says.
- **Owner decision:** the official CSL test suite (commit `6eefc5b0`) states no licence. Its transcribed cases are
  noted in THIRD-PARTY-NOTICES.
- **Rendered output:** no existing expected string changed. The APA and Chicago styles now render what they ask for,
  for example:
  - `(A. Jovanović, 2021; M. Jovanović, 2021)`
  - `(Nikolić, 2020b, 2020a, p. 12)`
  - `Zbornik 3: 1496–504`
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 620/620, including 8 new checks in `CoreSuite.CslDisambiguation.cs` built from about 25 transcribed
    official cases.
  - The citation (11) and bibliography (4) GUI checks pass; format 0; clones exit 0.
  - Official human-readable suite cases: 551 → 600 of 845, with no regressions.
  - `tests/ci`: 1 failure that main already had. `test_style_classes_have_one_typed_owner…` flags
    `StudioWindow.PublicationPanel.cs` and `StudioWindow.PublishingRibbon.cs`, from the #600 commits. This change
    touches neither file.
