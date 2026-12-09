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

## Archive checkpoint — 2026-12-08

All handover entries through `4e2968c2` have been transferred into their tracked GitHub issues. Full verbatim archive: [#641](https://github.com/VasoliChatGPTOrg/BookProof/issues/641). Original snapshot remains in Git history.

No pending handover entries. Record only new evidence below this checkpoint; issue bodies are the source of current task status.

### Verification of the VasoliChatGPT-assigned `runner: opus` issues (2026-12-09)

The owner asked the runner to check these issues and to finish what is missing. #602, #588, #470, #464 and #393 carry `active` and were changed today by the other session, so they are left to it. The read-only check below was run against main at 61b6a618.

**CI used:**
- Build 858: the [`test` job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48369308726/job/148537020509) passed on 5a8bb49f, which contains every commit of these three issues.
- Build 776 on ec38fbd: [all seven desktop packages passed](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47552849938). This is the last fully green build.
- Mobile 104 on 5a8bb49f: [Android exited during startup and iOS timed out in `simctl install`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48369308188). Fixes followed in b85decb3 and 367336d5.
- Mobile 109 on 367336d5: [Android 12 AOSP startup PASS](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48377456214/job/148566498537). This is the first native Android startup evidence. iOS was still running at the time of the check.

**#444 conversion profile schema: not ready to close.**
- Met:
  - typed, versioned settings (33ef8bb1, 23e55726);
  - precedence (`PrintSettingResolver`, `CoreSuite.PrintPrecedence`);
  - view state kept separate;
  - unknown fields round-trip;
  - a single registry;
  - round-trip, reset and preset tests;
  - GUI tests on a CI-passed SHA.
- Missing:
  - a typed profile asset model (an `assets` field exists only as an unknown field, `PrintProfileFile.cs:33`);
  - profile transform rules (`PrintTransformRule`) are stored but never run on the output copy;
  - verification of the dependent views (print output and preview).
- The runner takes the asset model and running the rules next.

**#516 native graphics stack: close after one green desktop packaging run.**
- Met at build 776: the stack, the aligned PDFium packages, all desktop architectures, browser WASM, rendering tests and the #402 reassessment.
- Since then, HarfBuzzSharp moved to 15.0.0.100 (ad663c8b). Only build 855's win-x64 package was verified with it.
- Needed: one build whose seven desktop package jobs pass on a SHA after ad663c8b. Mobile native rendering beyond startup belongs to #518/#575.
- The stale "HarfBuzzSharp 14" comment is corrected in this push.

**#518 mobile and WASM workloads: cannot close yet.**
- Met:
  - workloads;
  - pinned Xcode, with no `ValidateXcodeVersion`;
  - documented minima (Android API 31; iOS raised to 17 for PDFium 160);
  - all heads build;
  - Android emulator startup (mobile 109);
  - browser on Chromium, Firefox and WebKit;
  - honest blocker reporting.
- Missing:
  - an iOS simulator startup pass on iPhone and iPad (wait for mobile 109/110);
  - documentation of the Google Play and App Store submission requirements, separately from the minima;
  - a recorded runtime choice per platform (CoreCLR/Mono/AOT).
- Needs the owner: iOS device signing and Android device runs (overlaps #575).
- The runner takes the two documentation points.

### Ready to close: CI evidence for the delivered `runner: opus` issues (2026-12-09)

Evidence: the `test` job of main build 858 passed on `5a8bb49f`, which contains every delivery below: [job 148537020509](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/48369308726/job/148537020509). The owner's decisions of 2026-12-09, recorded below, settle their pending points. InspectCode and Qodana are still red on main; that repair is tracked separately and is not part of these issues' acceptance criteria.

- **Close (26):** #625, #609, #608, #607, #606, #603, #597, #596, #594, #593, #592, #591, #590, #589, #587, #576, #572, #453, #452, #451, #443, #442, #394, #392, #391, #388, #385.
- **#628:** close as well. Build 855 showed the new drift check refusing a tag with the explicit message instead of HTTP 403, and the owner chose option (b).
- **Keep open:** #595 (the index heading is not implemented yet), #621 (test-project part pending), #573 (pending patch), #521 (other languages), #417 (the engine continues in the print issues).
- **Not this runner's:** #602, #588, #518, #516, #470, #464, #444, #393 are assigned to VasoliChatGPT. Remove the `runner: opus` label from them.

### Owner decisions on the pending runner points (2026-12-09)

The owner answered in this session. Their words: "ako je prevod onda je prevod. Za sada uradi onako kako mislis da je najbolje za sve ove ostale" ("a translation is a translation; for now, do whatever you think is best with all the rest").

- **#521 Serbian text:** translate it fully. English command and view names quoted inside sr-Latn strings (Save, Export, Code, Design, Split, …) become the Serbian names those commands carry in the Serbian UI. sr-Cyrl is regenerated from sr-Latn, so it follows. In progress.
- **#628:** option (b). A run whose commit main's workflows have since moved past keeps its verified executable as an artifact; no `workflows`-scoped secret is added. This is the current behaviour.
- **Defaults that were implemented and are now accepted as they are:**
  - #594: footnotes go at the bottom of the page by default; `at-source` only when a profile states it.
  - #596: images default to 300 ppi at JPEG quality 85.
  - #592: book fonts whose licence forbids embedding are replaced by a fallback; restricted installed fonts are only reported; `<font size>` is honoured.
  - #590: "blank" means no line of text; running text on blank pages is off by default; `first` is a section start; `section N` counts first-level entries.
  - #606–#609, #597, #593: the design choices recorded in `docs/design/reference-coordinates.md`, the #597 imposition entry and the #593 ownership entry.
  - The CSL test-suite cases stay attributed in THIRD-PARTY-NOTICES.
- **#595, an index without a section of its own:** runner's choice. It gets a heading, by the same rule as the notes heading (`footnoteTitle`). To be implemented; until then it is recorded as open.
- **Captures listed as awaiting approval** (#587, #592, #593, #595, #596, #597, #607, #608, #609): these are evidence captures, not compared baselines, so they do not block CI. The owner delegated the decision, and the runner does not approve its own visual design. They stay as evidence, and an issue can close on its CI evidence and acceptance criteria. If a later visual review finds a problem, it becomes its own issue.

### Handover — `runner: opus` issue inventory and CI state (2026-12-09)

**Why 41 issues carry `runner: opus`.** The runner labels an issue when it takes it and never closes one. Its pushes start no workflow, and AGENTS.md closes an issue only with a passing GitHub test job on a SHA that contains the work. Main has been red since build 829, so no delivered issue has had a passing job to close with, and they have accumulated. The list below sorts them. Issue bodies remain the source of acceptance criteria. "Delivered" means the runner verified the work locally; it does not mean CI passed.

1. **Delivered: close once main is green and the criteria are checked against the body** (29). #628, #625, #609, #608, #607, #606, #603, #597, #596, #595, #594, #593, #592, #591, #590, #589, #587, #576, #572, #453, #452, #451, #443, #442, #394, #392, #391, #388, #385. Several have open owner decisions or captures awaiting approval, recorded in their archived entries (#641).
2. **Partial: keep open** (4).
   - #621 TD-75: src/tools are done. The test-project part is a patch under verification.
   - #573 touch layout: a patch under verification.
   - #521: only the sr-Cyrl slice is done; 72 languages remain and need translators.
   - #417: the evaluation is done; the engine itself continues in the print issues.
3. **Assigned to VasoliChatGPT: not this runner's work despite the label** (8). #602, #588, #518, #516, #470, #464, #444, #393. The label should be removed from them, or the issues treated as VasoliChatGPT's.

**CI state on main and fixes in progress.**
- Android smoke: fixed in fdedcbdd. Only the signed APK is passed, and the SIGPIPE flake is gone.
- GUI captures: approved by the owner. The other session pushed 0b74c619.
- macOS "Title/search overlap at theme-dark 980": failed in 854 and passed in 855. It looks intermittent; watch it.
- Windows manual-test publication in 855: the #628 drift check refused the tag because main changed `mobile.yml` during the run. This is intended, and later runs are unaffected.
- InspectCode: 344 findings, reproduced locally with the pinned 2026.3.0.2. Most were introduced by this runner's print, references, credentials and sr-Cyrl commits. Three parallel fixes, for Core, App/Print and tests/tools, are being verified. Qodana reports the same problems and is expected to fall with them.
- Patches from the stopped agents (#573, TD-75 tests, TD-79/TD-84): being applied and verified on current main.
