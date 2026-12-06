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

## Closure list for the owner (updated 2026-12-06)

This runner closes nothing at the moment. The CI column names the first desktop build whose tested commit contains the
work. Build 759 tested `5bcf8058`, and builds 764 and 769 are listed in [RUNNER-HANDOFF.md](RUNNER-HANDOFF.md).

### Technical debt

Each item is fixed in full and can be closed with the build named. The original TD issues were closed as duplicates
of the restored ones in the third column, so close the restored issue.

| TD | Commit(s) | Restored issue | CI |
| --- | --- | --- | --- |
| TD-29 suppress-while-updating guard owner | `fe8d7e32` | #528 | 759 |
| TD-31 one preference store | `701751f0` | #530 | 759 |
| TD-32 unreachable catalog entries | `c39a7396`, `5dafc091` | #531 | 759 |
| TD-33 drag autoscroll owner | `314f3a76` | #532 | 759 |
| TD-34 `--mockup` out of availability rules | `e1dd4288` | #533 | 759 |
| TD-35 shared PDFium version pin | `11553d83` | #534 | 759 |
| TD-36 mobile display version from BuildVersion | `1ed46af9` | #535 | 759 |
| TD-37 shared GUI test setups | `08aa034c` | #536 | 759 |
| TD-38 one StudioWindow close path | `4303454a` | #538 | 759 |
| TD-40 palette captions in a named culture | `0669ab42` | #540 | 759 |
| TD-41 cancel synchronization glides | `81181b13` | #541 | 759 |
| TD-44 Heap Allocations Viewer hidden | `2e0903ed` | #544 | 759 |
| TD-45 single-view out of the solution | `b7402282` | #545 | 759 |
| TD-46 inspection defaults | `1317f126`, `32aaee56` | #546 | 759 |
| TD-47 test inspection policy | `9dbfd00f` | #547 | 759 |
| TD-48 async event entry point | `0339a6bd` | #548 | 759 |
| TD-49 captured and disposed variables | `9d05e11b` | #549 | 759 |
| TD-50 explicit culture | `d83f22d4` | #550 | 759 |
| TD-51 nullable annotations | `29cf0104` | #551 | 759 |
| TD-52 generated options binding and JSON | `da565f9e` | #552 | 759 |
| TD-53 possible-defect constructs | `2c1019e8` | #553 | 759 |
| TD-54 unused members | `69047ef3` | #554 | 759 |
| TD-55 visibility and mutability | `e762451b` | #555 | 759 |
| TD-56 naming and shadowing | `7d304fd7` | #556 | 759 |
| TD-57 generated regexes and imports | `f4fd843f` | #557 | 759 |
| TD-64 test namespaces | `4142881c` | #564 | 759 |
| TD-65 test exceptions and async I/O | `c95303ef` | #565 | 759 |
| TD-66 command status after automatic sync | `68a6a9d8` | #566 | 759 |
| TD-67 synchronization right after opening | `53233bf3` | #568 | 759 |
| TD-68 one citation reading order | `5fee7863` | #569 | 759 |

TD-43 (#543) is on the local `handover/resharper-inspection` branch at `313f2d34`, and its baseline is still a
placeholder (see RUNNER-HANDOFF.md). TD-58 to TD-63 (#558–#563) were not started.

### Platform and dependency upgrades

| Issue | Commit(s) | State |
| --- | --- | --- |
| #514 .NET 11 runtime | `6fb2bb08` | Closed (completed). |
| #515 Avalonia 12.2.1 | `670034f8` | Closed (completed). |
| #517 core, configuration and Roslyn dependencies | `cefe43a7` | Closed (completed). |
| #519 CI tools pinned, dependency freshness | `0f3e2ace` | Closed (completed). |
| #516 SkiaSharp 4 stack, PDFium 160 | `c17ab978`, `dce66fd9`, `44b8e42c` | Open: mobile runtime verification. |
| #518 mobile workloads | `6563c57b`, `bb8bc064` | Open. Others raised the iOS floor to 17 in `4dabe8e7`. Simulator, emulator and device runs are still to be done. |

### Design issues, all implemented in part

| Issue | Commit(s) | Done | Main remainder |
| --- | --- | --- | --- |
| #391 CSL engine | `9da39913` | Deterministic CSL 1.0.2 subset processor in Core. It has safe parsing with named limits and bundled en-US, sr-Latn-RS and sr-Cyrl-RS locales. | Unsupported CSL options (for example given-name disambiguation), which are reported as findings today. |
| #388 Add citation | `e1221301` | A rendered citation at the actual caret, or beside or replacing the selection, in Code, Design and Split. | *Add citation* should render with the saved project locale. |
| #392 Citation style | `3e0cb4bc` | Style and locale selector with bundled and imported styles, a background preview, one Undo step and offline persistence. | Bibliography settings (heading, placement) and the References workspace. |
| #393 Bibliography | `f0edd0ab`, `9d740954`; Design caret by others in `50a1fcdc` | Inserts the bibliography of the records actually cited, with a preview and stable IDs. Under the default profile, validation now approves the generated markup only inside the generated section. | Bibliography settings; References-workspace integration. |
| #394 Refresh citations | `d695052c`, `5fee7863` | Re-renders generated citations and the bibliography with a change preview: IEEE renumbering, year suffixes, *ibid*. Applies as one Undo step, with stale-plan guards. | Note-style citations moved into footnotes. |
| #385 Zotero Web API | `57c3ca24` | Opt-in connection with an explicit key. Read-only GET requests, the owner's and authorized group libraries, paging, Refresh and Disconnect. | Native secure credential storage for the key. |
| #417 Print engine | `30e31a93`, `6f0f6d3b`, `24628b4f` | Engine evaluation and owner decisions; deterministic page layout and PDF through the PeachPDF fork. Delivered as #522, now restored as #567. | Umbrella. The remaining slices are in #446–#462 and #567 (footnote default, PDF/A, submodule preflight #582). |
| #442 Print ribbons | `4181ef61`, `5d4d26fc` | The five print ribbons, built from the setting registry, with icon coverage. Commands whose feature was missing are disabled with a reason. | Wiring the commands whose features have landed since. The work in progress is described below. |
| #443 Print inspector | `b32a8604` | Each setting shows where it comes from, and inspector changes can be undone. | Inspector diagnostics from #448–#450, the no-space/blank-line mutual exclusion, and GUI evidence. The work in progress is described below. |
| #444 Print profile | `23e55726`, `3f4c970f` | Every field of a profile file is kept, settings resolve from the book's CSS, refused settings are shown, and author CSS sources appear in the inspector. | Typed assets and dependent-view verification. |
| #445 Paper catalog | `09ffab34` | Versioned trim and sheet catalog, with devices chosen by role. | Closed (completed). |
| #451 Encoding and normalization | `fe46b20c` | Scoped previews for transliteration, punctuation and ASCII (Core). | Native Preparation UI. The work in progress is described below. |
| #452 OCR heuristics | `fc9bedc3` | Opt-in proposals with per-rule findings (Core). | Native UI. The work in progress is described below. |
| #453 XPath structure | `dacd195b` | Preview of XPath matches and of output chapter starts, without changing the book (Core). | Native UI. The work in progress is described below. |
| #454 Text transform editor | `942d4754`, `3ce8ef75` | Ordered rules with per-change review and one-step Apply; the Preparation editor. Build 769. | Rule persistence, import and export, and Automation integration. |
| #464 Findings table | `39350af6`, `a03611c0`, `abcebab8`, `2638ce50`, `51d93dd6`, `4bc2a0a0`, `37bbab9d`, `41b297f8` | One findings table for validation and proofing, with filter, context, a choice of suggestions, accept-all as one Undo step and a narrow-dock summary. Build 764; 14 owner-approved baselines. | Shared result registry; accessibility and correction integration. |
| #470 Validation ribbon | `15bbcdc3`, `e271000b`, `39167ee7`, `7b1ca02f`, `0615b97b`, `9ee6e251`, `bd76eb96` | One Validation ribbon in every checking workspace, with previous and next problem, cancel, and category counts and filter. Build 764. | Shared result registry (with #464). |

## 2026-12-06: stopped work, merged to main unverified

The owner stopped the runner on 2026-12-06 for a general inspection and deleted every branch except main. At the
owner's request, the three pieces of work below were then cherry-picked onto main **without running any build or test**
after the merge. The sections keep their former branch names.

Conflicts resolved during the merge:
- `GuiSuite.TransformRuleEditor.cs`: main had removed trailing `CloseTestSession` calls (`0a5f81fb`).
- `scripts/test-clone-allowlist.json`: kept main's version, so the clone check may need `--write`.
- `command-coverage.md`: the review rows from #451/#452 combined with the "not applied yet" rows from #443.
- `CoreSuite.PrintRibbons.cs`: kept both checks.

The first CI run on main is the first verification of the merged result.

### `claude/opus-451-452-preparation-review` (`39971e85`, on main `c7546e33`)

- `3041d2a8` #451 adds *Normalize book text* in the Preparation ribbon's Text group.
  - It converts Serbian Latin to Cyrillic and back, and offers smart or plain punctuation and opt-in lossy ASCII.
  - Its preview covers every content document and lists each change with its exact source before and after.
    Unchanged foreign words are listed with their reason.
  - Changes are accepted or rejected one by one, then applied as one Undo step, with a guard against documents edited
    after the preview.
  - An unknown declared encoding is refused with a localized message.
- `b6cc1fa5` #452: the Heuristics button opens a review instead of the inspector section.
  - The rules are unwrap, dehyphenation, blank paragraphs, scene breaks and headings. All start off while heuristics
    are off in the profile.
  - Each proposal shows its rule, confidence, before and after, and the evidence for and against.
  - Both dialogs build on #454's `TransformReviewDialog` and `PreparationReviewDialog`. An invalid draft is kept and
    refuses the preview, and the Original is never changed.
- `39971e85` #453 is test-only. The flaky structure-detection check compared two exports that differ only in ZIP entry
  timestamps; it now compares the archive entries.
- **Evidence.**
  - On `c7546e33`: Release build with 0 warnings, formatting 0, clones exit 0.
  - In the agent's worktree on `5fa59861`: Core 609/609 and the focused GUI subsets (heuristic 3, rule editor 5, dry
    run 4, text normalization 2, ASCII 1, print ribbons 1).
  - Captures: 17 of 17 baselines match.
  - The full GUI suite and the single-view checks did not run.
- **Open.**
  - The #453 structure-detection UI was not started.
  - `<hr class="scene-break"/>` is refused by the default validation profile and needs an owner decision: allow the
    class or offer a choice.
  - The renumberHeadings, italicize and entityIndent rules have no Core yet.
  - In the full capture run, the new dialogs and the existing #454 `transform-rules-*` capture render overlapped and
    clipped on unmodified main as well. This is probably caused by the capture order. It renders correctly alone.
  - The "Left as written" list leaves empty space.

### `claude/opus-537-browser-export` (`7a10d350`)

- `84ca1bac` #537 (restored #483): in the browser head, a large EPUB export waited about 12.5 s for a
  navigation-map rebuild queued by the status bar's position lookup.
  - Position lookups now wait while a file write runs and resume after it.
  - In a local Chromium build, the 41-chapter download arrives after 2.7 to 3.1 s instead of 15.7 s. The bytes and
    the book are unchanged.
  - It restores the browser regression check. The agent was stopped while its rebased smoke runs were running.
- `7a10d350` fixes a single-view build failure on current main, caused by `453ca201` (#440):
  `ExternalLinks.OpenAsync` needs a `TopLevel`, and the single-view `StudioWindow` is a control. Not yet verified.

### `claude/opus-442-443-print-inspector` (`e13e084c`)

- **#443.**
  - Each row of `PrintSettings.json` now states what the print does with the setting: `notApplied` (with its issue),
    `interfaceOnly`, `excludes` (no-space and blank-line spacing are mutually exclusive) and `appliesWhen`.
  - A Core test keeps these marks equal to the settings the engine mappings read.
  - The inspector shows notes and problems at each field. `PrintProfiles.Edit` switches the excluded mode off in the
    same Undo step.
- **#442.** No waiting print command had a feature that exists now. The commands keep truthful reasons with corrected
  owners:
  - *Before*/*after* waits for #591;
  - *Compare changes* waits for an output-only preparation (#454);
  - *Print* waits for a printer (#418).
- **Evidence.** The commit includes Core and GUI tests. The agent was stopped during formatting and the CI checks, so
  formatting, clones, the full suites and the captures are unverified.

## Handoff for the next runner (2026-12-06)

This runner stops here. In order of urgency:

1. **Check the first CI run on `f84d3506`.** The merge above was not built or tested. Likely failures:
   - The test clone check. The allowlist kept main's version, so new duplicated test blocks from #451/#452 must be
     refactored into shared helpers. Removed or shrunk blocks are recorded with `python3 scripts/check_clones.py --write`.
   - Formatting and warnings in `7a2514ab` (#442/#443), whose agent stopped before its format check.
   - The four resolved conflicts listed above.
   - Fix a failure before taking new work.
2. **#537:** the agent stopped while its rebased browser smoke runs were running. The browser job on main is the
   evidence. The original timeouts in runs 725 and 726 came from the .NET 10 browser build and were not reproduced.
3. **#453:** the structure-detection UI was not started. It needs the XPath match list with source anchors, break rules
   and the profile fields, built on the shared `PreparationReviewDialog` like #451/#452.
4. **Owner decision for #452:** the scene-break rule writes `<hr class="scene-break"/>`, which the default validation
   profile refuses. Allow the class, or offer a class choice.
5. **Capture-run defect, worth a TD issue:** in a full `capture_gui.py` run, the #454 `transform-rules-*` capture and
   the new #451/#452 dialogs render overlapped and clipped, also on unmodified main. Each renders correctly alone, so
   an earlier capture probably leaves layout state behind (suspect: the print inspector page setup). It is not covered
   by an approved baseline.
6. **#543 (TD-43, restored #489), ReSharper inspection gate.**
   - The handover branch `313f2d34` was deleted with the other branches. An earlier WIP, `7bd4c3a0`, exists only in this
     runner's ephemeral container. It added `scripts/check_inspections.py`, an inspection baseline, a CI step and
     `tests/ci/test_inspections.py`.
   - Main now has a Qodana gate with a falling baseline (`4d8e95e7`, `628b4c82`). Decide whether that gate satisfies
     #543 before rebuilding the ReSharper one.
7. **References remainders** (all partly done, see the table above):
   - #391: unsupported CSL options such as given-name disambiguation.
   - #388: *Add citation* should render with the saved project locale.
   - #392/#393: bibliography settings and the References workspace.
   - #394: note-style citations moved into footnotes.
   - #385: native secure storage for the Zotero key.
8. **Mobile runtime evidence for #516/#518:** simulator, emulator and device runs.

### Local verification recipe used by this runner

- **Commands**, run in a separate worktree:
  - `dotnet build BookProof.slnx -c Release`
  - `python3 scripts/format_code.py`, which must report 0
  - `python3 scripts/check_clones.py`, which must exit 0
  - `python3 -m unittest discover -s tests/ci`
  - the Core suite (`dotnet run --project tests/BookProof.Tests -c Release --no-build`)
  - the single-view build and run (`tests/BookProof.SingleView.Tests`)
  - the GUI suite (`tests/BookProof.App.Tests`; `BOOKPROOF_TEST_FILTER` selects a subset)
  - `python3 scripts/capture_gui.py --no-build --output <worktree>/artifacts/gui-captures --compare`
- **Captures folder:** always pass `--output` inside your own worktree. A shared captures folder is overwritten by
  parallel runs.
- **Folder limit:** a `src` folder holds at most 12 `.cs` files. A subfolder keeps the parent namespace, as
  `Dialogs/References/Zotero` does.
- **Disk:** the container's disk fills up with several worktrees. Delete `bin` and `obj` of finished ones.

## Decisions and actions for the owner

- **Workflow runs.** Run the desktop, browser and mobile workflows manually on main after this runner's pushes. Its own
  pushes start nothing.
- **Old branches.** The owner deleted every branch except main on 2026-12-06.
- **Duplicate issues.** The originals #473–#526 were closed as `duplicate` of their restored copies #528–#581.
  Deleting them needs an admin and GraphQL, which this runner does not have.
