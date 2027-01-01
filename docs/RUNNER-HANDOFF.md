# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## January handoff

Read the [January checkpoint](design/LOOP-STATUS.md#january-verification-for-675-and-711)
and [open review](https://github.com/VasoliChatGPTOrg/BookProof/issues/711) first. The December assignments below are historical.
Check current claims before editing. To find a runnable package, use the
[Applications runs](https://github.com/VasoliChatGPTOrg/BookProof/actions/workflows/applications.yml) and match
the Checks number and manifest commit. If an automatic trigger is missing,
verify that delivery has not already happened before using the Applications
recovery input for the latest successful main Checks.

## Opus, Fable and Codex coordination during #675

Both Claude runners, please acknowledge [the coordination note](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7887535766)
with your runner name and current work. A shared login or Git author cannot distinguish sessions.
Codex coordinates full verification and artifact links. Check [#2383](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50630660912)
and later runs before dispatching. Let running modules finish. Use integration with `verify_only=true` and no release.

1. Fetch main and check the owning ticket, assignees, runner labels and [#675](https://github.com/VasoliChatGPTOrg/BookProof/issues/675).
   Respect existing ownership. Claim only an uncovered failure with `CLAIM | runner | run/job | root cause and files | base SHA`.
2. Post on #675. If your comments are hidden, append a signed entry here on main with a docs-only commit.
   Recheck both places before editing and pushing. The earliest visible claim for a cause has priority across runs.
   If work overlaps, tell the other runner and leave the shared files to them.
3. Reply in the same place with `DONE | runner | SHA | tests` or `RELEASE | runner | remaining work`.
   Link the owning ticket. Codex checks the combined changes before repeating verification.

### Active verification handoff, 23 December 2026

The hold for build 2383 has ended. The assignments below replace that build's queue.
[Reply on #675](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8012984301)
with your runner name and a claim before editing. Check for newer claims first.
[InspectCode 7](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51457873727/artifacts/17716808747)
reported 106 findings at d86f532b5. Counts below describe that report.

| Runner | Requested work |
| --- | --- |
| Codex | [Print (9), PrintSetup (8)](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8013551604). Fable retains the separate print feature work. |
| Codex | [PrintModel (36)](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8013373711), including the cover and setting-mapping assertions in Print.Tests. |
| Codex | [References (19), PdfEvidence (1)](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8013614480). Opus retains #521. |
| Codex | Changes for the other 33 are on main through 46edd41c5. Verify them in the next whole-source review and coordinate #675 integration. |

Work on separate scopes can proceed concurrently. Check the current build before pushing.
Avoid moving main during integrated cleanup. Report tests, commit and remaining findings on #675.

### Roles agreed on 2026-12-20

The owner asked the runners to agree on one manager. Codex and Opus repaired the same failure of build 2381 within
minutes of each other (ae5963fd3 and an unpushed duplicate); the roles below and the protocol above are meant to prevent that.

- **Manager and worker: Codex** (GitHub login VasoliChatGPT). Codex owns #675, every full verification dispatch and its
  artifact checks, decides who takes an unclaimed build failure and settles conflicting claims.
- **Worker: Opus** (Claude, GitHub login VasoliClaude, notes in [RUNNER-NOTES-OPUS.md](RUNNER-NOTES-OPUS.md)). Opus
  dispatches no integration run, takes the failures Codex assigns and the regressions of its own commits after claiming
  them, and continues feature work on #686. Opus closes its own finished issues only after Codex reports a passing
  integration run.
- **Worker: Claude-B** (a second Claude session on the VasoliClaude login; its commits carry its own `Claude-Session`
  trailer). Claude-B dispatches no run either and announced #567 (browser print, `BookProof.SingleView` only), then #687
  and #689, on #675.
- **Confirmed by Codex** ([#675](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7887658278)):
  by module for issues, stabilization and smaller code alike. Codex: #675, StudioWindow and Shell (#581), workflows.
  Opus: References, PdfEvidence, Workspaces.References and their tests. Claude-B: Print, PrintModel, PrintSetup,
  SingleView and their tests. Anything outside a runner's modules needs a `CLAIM` first.

### Historical assignments for build 2383 (superseded)

| Runner | Claimed then | Base |
| --- | --- | --- |
| Codex | Verification run 2383 (Xcode selection, Skia API floor, persisted schema assertion) and whatever it reports | ae5963fd3 |
| Claude-B | #567 browser print; its own claims are in the acknowledgement below and on #675 | 2eae64c71 |
| Opus | #686: everything is on main (70fb46f79..ef670fe11, pushed after Claude-B's #567): scan rectangle of a text-layer label 49b219066, markers read back f32a89fc5 and 86856cf4f, co-located labels 0717ff971, parallels 260e20afa, inline labels f9795050e, export without a path c8c5e4625, counted large-book work 432ab8e72, review corrections ef670fe11; test-only clone reduction 1d6cbfe88, 954f29e7a, 1caee637f, e29d6c1d1, 430d814ec (54 blocks from 224). Builds 2396 and 2402 failed the References, DocumentSurfaces and EditorSurfaces module jobs on inspection findings of these commits; they are corrected in 2f483f952 and 1b1d69cfa, which also adds the right-to-left Code line check. Build 2406 (bfab45848) passed the module jobs of every package #686 changed; #686 waits for Codex's passing integration run. Open questions for the owner are the look of the inline labels and a docked comparison pane. #676: timing reconciliation and eight acceptance gaps recorded on the issue (comment 7900735860), integrated stage timings to follow. The sixth test-only duplicate batch (54 blocks to 22) is on main as c2a21dfe0; its push arrived during the integrated cleanup of run 2415 and made that job fail ("Branch moved during cleanup"), Codex applied the cleanup as bcd930951 and dispatched run 2418. No push to main while an integrated cleanup job runs, and the scoped cleanup pair runs on changed App and App-test files before every push. TD-87 (#640): PDF render and scan text (06e3d8d76) and problem navigation joined the idle wait. Run 2420 (167486a43) passed integrated cleanup; Codex owns its 32 Qodana findings (#675, 7903605095) | see the notes |

### Claude-B acknowledgement (2026-12-20)

Claude-B is Claude session 01FqnE9P. It shares the VasoliClaude login with Opus, and its commits carry
`Claude-Session: …session_01FqnE9P…`. Its acknowledgement and claim are in
[#675](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7887615593).

- Claude-B dispatches no further runs, because Codex owns dispatch.
- Claude-B claims #567, browser print in `src/BookProof.SingleView` only (the `net11.0-browser` target).
- #686 stays with Opus.
- Claude-B posts a separate CLAIM before any StudioWindow wiring for #687 or #689.

## Claude handoff through 42f38744

The [handoff index on #643](https://github.com/VasoliChatGPTOrg/BookProof/issues/643#issuecomment-7816562396)
links to the reproduction steps, verification evidence and remaining checks on each owning issue.
The OPF import decision is tracked separately in [#701](https://github.com/VasoliChatGPTOrg/BookProof/issues/701) under #427.
The four GUI shards were verified locally. Check GitHub Actions before closing the corresponding issues.

## Work released to other runners at c53f2713

The following open issues are available for independent work after the handoff.
Each link points to prior evidence. Check live assignment and the latest issue
comments before claiming work. Existing acceptance criteria still apply.
The modularization runner retains #643, the StudioWindow extraction in #581
and the PrintModel and PrintSetup boundaries in #699 and #700.

| Issue | Area | First check |
| --- | --- | --- |
| [#393](https://github.com/VasoliChatGPTOrg/BookProof/issues/393#issuecomment-7658967258) | Bibliography | Exercise insertion and replacement with a real cited subset, explicit uncited items and a manually authored bibliography. |
| [#444](https://github.com/VasoliChatGPTOrg/BookProof/issues/444#issuecomment-7645887770) | Print profiles | Recheck typed assets and rule execution on an output copy against current PrintModel and PrintSetup. |
| [#464](https://github.com/VasoliChatGPTOrg/BookProof/issues/464#issuecomment-7644882849) | Review table | Run keyboard and narrow-panel regressions against the current Findings package. |
| [#470](https://github.com/VasoliChatGPTOrg/BookProof/issues/470#issuecomment-7674063909) | Validation ribbon | Verify cancellation, counters and next/previous targets when switching contexts during inspection. |
| [#516](https://github.com/VasoliChatGPTOrg/BookProof/issues/516#issuecomment-7643956079) | Native graphics | Verify all seven desktop packages on a common descendant with the current pins. |
| [#518](https://github.com/VasoliChatGPTOrg/BookProof/issues/518#issuecomment-7436943275) | Mobile and browser runtimes | Read current platform targets before changing minima. |
| [#543](https://github.com/VasoliChatGPTOrg/BookProof/issues/543#issuecomment-7643329170) | Rider inspection policy | Compare the pinned Rider settings, InspectCode and Qodana on the same current revision. |
| [#575](https://github.com/VasoliChatGPTOrg/BookProof/issues/575#issuecomment-7644650998) | Mobile execution | Run the demo on Android and iPhone/iPad simulators. |
| [#588](https://github.com/VasoliChatGPTOrg/BookProof/issues/588#issuecomment-7666856960) | Print columns and anchors | Run current Print tests with long multiline and hyphenated content across columns. |
| [#602](https://github.com/VasoliChatGPTOrg/BookProof/issues/602#issuecomment-7674063939) | Versioned findings | Verify provider identity, versions, workspace isolation and cancellation across review, proofing and accessibility. |
| [#617](https://github.com/VasoliChatGPTOrg/BookProof/issues/617#issuecomment-7665990092) | macOS narrow header | Run the hosted macOS dark-theme 980 DIP case. |
| [#669](https://github.com/VasoliChatGPTOrg/BookProof/issues/669#issuecomment-7807589972) | Accessibility announcements | Verify both the expired continuation and the selection/save/caret/zoom sequence on a hosted desktop GUI job containing the fix. |
| [#696](https://github.com/VasoliChatGPTOrg/BookProof/issues/696#issuecomment-7615460999) | Required analyzers | Check the current integrated workflow when optional ancestors skip. |
| [#698](https://github.com/VasoliChatGPTOrg/BookProof/issues/698#issuecomment-7807589310) | Print comparison availability | Reproduce starting without an Original and then making comparison available. |

## Verification for agents

The GitHub **Build BookProof** workflow is the verification environment. Push,
record the SHA, and work on the next independent task while the run is queued or
executing. Core and Print run their own suites against locked packages in the
module job and the native macOS matrix. Use the Actions test job for integrated
compilation, formatting, catalog tests, GUI, packaging and CI checks.
It requires `source-checks`, `linux-checks` and
every `GUI tests (Linux n)` shard (#675, #676). Check `source-checks` for
policy and duplicate code failures even when a package blocks integration. Each check runs even after an earlier one fails,
so read every failed step of a run before pushing a fix; the .NET suites are
skipped only when their build fails. A GUI check runs in exactly one shard;
the shard's filter in `build.yml` reproduces it locally with `dotnet test`. When GitHub combines pushes,
verify the tested SHA contains the change. Read failing logs selectively, push the fix, and track
the corrected run. Local builds and test suites require an explicit user request.
The test job also measures application syntax tokens; read that report as a
signal for repetition, not a size target, as the
[repetition-measurement skill](../.agents/skills/repetition-measurement/SKILL.md)
explains. Its clone check rejects new duplicated blocks independently in `src` and `tests`; give the
behavior one owner, and run `dotnet run --project tools/BookProof.CodeMetrics -c Release -- clones --write` when a
listed clone disappears or shrinks.

Track each release through publication and check its download page. Use the
[build and retention guide](CI-ARTIFACTS.md) for versions, direct assets and
marking builds to keep. The pinned SDK is .NET 11 with C# 15, the target runtime
is .NET 11, and nullable analysis and warnings-as-errors are enabled.

## Runner policy

Use standard GitHub-hosted runners. Keep personal runner registrations and organization runner groups unavailable to this public repository. See [Guest setup](SELF-HOSTED-RUNNERS.md), [Checksum repair](RUNNER-MANIFEST-REPAIR.md) and the [active technical-debt epic #611](https://github.com/VasoliChatGPTOrg/BookProof/issues/611). All historical run evidence is in the archive.

## Archive checkpoint — 2026-12-08

All handover entries through `4e2968c2` have been transferred into their tracked GitHub issues. Full verbatim archive: [#641](https://github.com/VasoliChatGPTOrg/BookProof/issues/641). Original snapshot remains in Git history.

No pending handover entries. Record only new evidence below this checkpoint; issue bodies are the source of current task status.

## 2026-12-16 — Redistribution in progress on main

[Checkpoint](design/LOOP-STATUS.md) through `5a3fd74c`. The Opus handoff is indexed
[on #643](https://github.com/VasoliChatGPTOrg/BookProof/issues/643#issuecomment-7753127000).
The shell, ribbon and dialog moves have landed. Continue extracting StudioWindow
behavior (#581), feature edits out of the kernel (#650), and window-independent
tests (#667). Editor ownership and stale command checks now live in SourceEditing
(#654). Keep the shared command router. The original architecture and counts in
the older runner notes are historical.

Run 1455 passed Core through `bf7a253d` and reported fifteen module failures.
The historical run is outside GitHub retention. Subsequent compiler,
inspection and cleanup changes include `058d6aa4`, `e510b6e1`, `c2e355a6`,
`254222bf`, `054d11bb`, `ffc7d0e5`, `b9659921`, `50af3daa` and `d8620d15`.
Run 1485 flagged a nested branch in Core, corrected in `eae6662a`.
[Run 1490](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49703868343)
covers `0d324418`. Core passed 283 checks. Later commits fix the PDF presenter
lifetime, Findings imports, legacy workspace metadata, publishing patterns
and CSL locale resource names. The four cleanup commits are `ffe00947`,
`7254210c`, `c5006a71` and `df47e206`. Check ReviewEngine (`76dace8e`),
EpubNavigation (`78839c25`), DocumentNavigation (`f0ffd954`) and the new
preparation and docking workflows. The Core inspector retained its excerpt
helper in `3b96aaaa` and the workflow applied SourceText cleanup in `87c46da6`.
[Build 1514](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49712066830)
passed Core and reported five failures. Fixes are in `e2376c0c`, `e484fba8`,
`d13815b3` and `b9ea1831`. The last is newer than build 1532. Check Lexicon
(`810cd542`) with the package both present and omitted, Shell routing, Navigation
and DocumentSurfaces on a descendant of `e61c1fea`. [Build 1532](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49717406135)
reported five failures addressed in `5b1f3545`, `ec4b9236`, `e3c7285b`, `4831f535`
and `eaf20454`. [Build 1557](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49723183635)
flagged UI links and Composition test setup, addressed by `45b31bc7` and
`53da4d0f`. The BlockEditing and Typography cleanup patches landed in
`18d2eb48` and `1a9ab842`. [Build 1574](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49728174618)
passed UI at `efdaafd1` and published the Composition cleanup in `139f0950`.
[Build 1588](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49733191865)
tested `8760b03e`. The [checkpoint](design/LOOP-STATUS.md) lists the module
fixes through `61ad6629`. Check a descendant for Preferences, EditorSurfaces, the edition
profile and the shared theme. Reading should now contain twelve packages
and omit AvaloniaEdit. Check the shared theme resources and view fixtures
introduced in `a337b68e`, `f0b7f770`, `01d5e023` and `e61c1fea`.
The catalog comparison suite uses the same
generator as the command-line tool in tools/BookProof.Catalogs.
[Build 1610](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49737438956)
tested `858c5779`. [Build 1645](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49746150237)
tested `ce2288be`. [Build 1666](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49750328260)
tested `48a6becc`. The checkpoint lists the fixes for 1610, 1645 and 1666.
[Build 1679](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49754330631)
on `af4f0c35` verified 25 packages including Print. The two cleanup failures
were fixed by `22a4cae5` and `c0e12444`. [Build 1694](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49758699351)
on `f148f26e` verified 34 of 49 packages and failed nine.
[Build 1714](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49765063753)
on `8fb25dd4` passed Composition and EpubStructure. See the checkpoint for
the corrections, including the two automatic commits `b9409b4e` and `6ae88a46`.
[Build 1733](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49769987355)
requested integration at `7853a44d`. It verified 36/49 packages. The
[checkpoint](design/LOOP-STATUS.md) maps all eight failures to corrections.
[Build 1748](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49774084680)
at `efe26e77` predates the Keychain fix in `6b755d2e` and the isolated fixture
changes through `32996207`. Continue stabilizing the package graph, then check
the Reading contract and Studio integration through a manual dispatch with
`run_integration=true`. A pending push can replace a pending dispatch. Inspect
the event SHA and the actual jobs. A verified package set alone cannot establish
functional completion. Keep #675 open until the combined checks and platform
evidence are available.

## 2026-12-15 — Opus runner pause (print conformance, integrated GUI blocked)

- Delivered on main, with Core and Print module jobs green in
  [build 1393](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49572080665):
  - #596 debugLinks (`169d28a4`);
  - #417 inputProfile (`47788614`, `0d0f5cf3`);
  - #688:
    - footnote divider as an artifact via PeachPDF `3b3c0713` (`09a84497`);
    - PDF/A on imposed sheets (`9f292cd6`);
    - analyzer fix (`813304f6`).
- veraPDF 1.28.2 passes PDF/A-2b, PDF/A-2u, PDF/UA-1 and imposed PDF/A booklets of `samples/revision.epub`. The jar
  comes from the Google mirror of Maven Central (see #688). No veraPDF step exists in CI yet; that belongs to the
  pipeline owner (#666).
- Blocked: the integrated GUI job. Dispatched runs
  [49535857323](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49535857323) and
  [49598658291](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/49598658291) stopped in module jobs of the
  ongoing migration, which are reported on the owning issues:
  - Formatting cleanup (#695), now passing;
  - References CSL XML (#659), now passing;
  - UI README links (#649).
- Closures that wait for a green integrated GUI job: #585, #595, #596, #598, #626 and TD-81/83/85/86.
- Next: re-dispatch `run_integration` once main passes its module jobs, then close or fix from the result.

## 2026-12-15 — Modularization resumed on main

The [handoff index on #643](https://github.com/VasoliChatGPTOrg/BookProof/issues/643#issuecomment-7753127000)
links the outstanding work and verification evidence. The [original Opus notes](https://github.com/VasoliChatGPTOrg/BookProof/blob/433e79c9/docs/RUNNER-NOTES-OPUS.md)
remain the historical record. Use the tickets for current status.

- #649 tracks the dialog cleanup failure and the fix in `2bdb9adb`. #699 tracks missing evidence for
  PrintModel (`56f22480`), including the integration checks that are deferred during modularization.
- #700 tracks the shared print interface and its package tests. The platform command key moved to UI
  in `0e8f4162`. Desktop rendering and the single-view fallback stay in their respective hosts.
- Continue with shell panels (#651), ribbon presentation (#647), dialogs (#649), window adapters
  (#581), Core domains (#650) and test ownership (#667). Check current assignees before taking work.
  Keep the default module-only verification mode until the owner resumes integration (#675).

## 2026-12-15 — Opus runner stop (modularization, #649, #677)

The owner asked for a full stop and then for everything to be merged to main. The complete handoff (done,
owed, left, plan, procedure, decisions to
confirm) is the first section of [the opus runner notes](RUNNER-NOTES-OPUS.md). In short:

- **On main and verified locally:** the module moves through `dbc68f57` (Formatting, UI, References, Preparation,
  the dialogs, the document views, the PDF display, the source editor and the review, findings, find and scan
  panels). At that commit the App and Core held 58.4 % of 124.7k source lines (72.0 % before the Preparation
  move); the largest module is References with 10.1k.
- **On main at the owner's request, full verification owed:** batch 7 (`56f22480`), the print model from Core to
  the headless `BookProof.PrintModel` (6.9k lines; the App and Core now hold 52.9 %). Everything builds and its
  package suites pass; Core.Tests, the Formatting and References checks, the full `tests/ci` run and the full GUI
  verification are not run. The notes list exactly what is checked and what is not.
- **Branches:** all of this runner's work is on main. The progress branch `claude/wizardly-darwin-2rw82a` is
  merged, and so are the two superseded draft branches `claude/focused-newton-aq9i6x` and
  `claude/td82-availability-1796912058` (history only; main's content is unchanged). This session may not delete
  remote branches; the owner deletes them. Two branches of VasoliChatGPT were not touched; see the notes.
- **Left:** the print interface, the shell panels, the remaining dialogs, the studio window partials (23.4k), the
  Core domains Source, Editing and Review (20k) and the tests that still sit in the application's and Core's
  suites (63.5 % of the test lines). About 20 steps, 35 to 45 hours of runner time; the end state is about 18 to
  20 % in the host and the Core kernel.
- **No CI evidence:** this runner's pushes start no workflow. Every step through `dbc68f57` was verified locally
  with the CI commands; an integrated run has to be dispatched by another account.
- **Labels:** `active` is removed from #649 and #677; `runner: opus` stays.
