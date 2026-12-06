# Runner notes: fable

The single place where the `runner: fable` runner records evidence, findings and open points, instead of issue comments.
Issues taken by this runner carry the `runner: fable` label and no assignee. Newest entries first.

## Standing limitations

- GitHub Actions is disabled for the account this runner pushes with, so its pushes start no workflow and it cannot
  dispatch one. Verification below is therefore local (same commands as CI). CI evidence for these commits arrives only
  with the next push from another account; nobody should close an issue on the local runs alone.
- Pushes are batched: at most one push per 90 minutes unless the owner asks for one.
- `native-desktop` and `avalonia-devtools` are unavailable in the cloud container (`scripts/preflight.py --task gui`);
  GUI evidence is the headless suite and `scripts/capture_gui.py`.

## Earlier entries

The owner archived the earlier entries up to commit `2b6cf27` and cleared the file (`ec38fbd`).

The next batch, including #463, #471, #440, #467, #439 and #586, was transferred into the tracked issues and archived at [e66dfb4](https://github.com/VasoliChatGPTOrg/BookProof/blob/e66dfb45157bd7dfc5e2bbfb56acc181536b8fc3/docs/RUNNER-NOTES-FABLE.md). Follow-ups #601 and #604 and platform regression #610 are tracked separately. All unfinished acceptance remains open. Mobile run 64 failed; desktop run 778 was still running at archival. New entries belong below this section; only work pushed after this archive should be added.

## Closure list for the owner (work after the archive)

| Issue | Commits | Delivered | Still open |
| --- | --- | --- | --- |
| #599 Styles inventory | section below | Inventory reads valid stylesheet drafts; nested conditional rules at their own place with all conditions; navigation into drafts, refused for changed or invalid sources. | Draft-aware effect cascade, author vs user-named review, docked Styles surface, edits through style commands, capture approval. |
| #580 TD-28 flaky GUI checks | section below | Cause per check traced to fixes already on main (`68a6a9d` TD-66/#520, `53233bf` #523); 16 loaded runs of each check, 0 failures. No code change. | Owner decision: close as fixed by those commits, or keep open for CI evidence over more builds. |
| (no issue) Technical debt, epic #200 | `bafa4f0`, `1cbde2d`, `0a5f81f`, `d2a8207` | Four findings fixed without a `TD-NN` issue: one owner for synchronous text-change reactions; shared capture helpers, case-owned studio closing and a named draft step in GUI checks. | Owner may file TD issues after the fact and close them with these commits, or leave them as recorded here. |
| #582 Preflight submodule | section below | Required `submodules` capability: a declared submodule that is absent or empty is reported with `git submodule update --init --recursive`, the build is reported blocked by it, nothing is downloaded. Four regression checks. | Nothing known; closable once CI passes. |
| #558 TD-58 redundant code | `dce3373`, `8612319` | Slice: 98 unused using directives removed (50 src, 48 tests). | Every other inspection of the issue (static qualifiers, name qualifiers, parentheses, casts, default arguments, ...) needs Rider or `jb inspectcode`, which this workspace does not have. Keep open. |

## 2026-12-06 — #558 TD-58 slice: unused using directives; single-view build repair

- `dce3373` (src, 50 directives) and `8612319` (tests, 48 directives): found with IDE0005 in a command-line
  build (`EnforceCodeStyleInBuild`, documentation mode on, severity raised in a temporary, uncommitted
  `.editorconfig` change). Application syntax tokens 933067 -> 932719, test tokens 552888 -> 552562.
  `HeadlessApplication.cs` keeps its directive because the single-view test project compiles that file.
- `75640fd`: while checking the single-view build, `453ca20` (#440 online look-up, already pushed) turned out
  not to compile there: it passed the studio as a `TopLevel`. `IExternalLinks.OpenAsync` now takes a `Visual`.
  The CI single-view and mobile jobs for `453ca20`..`2563687` were most likely red for this reason; not
  checked on GitHub.
- Local evidence: solution and `tests/BookProof.SingleView.Tests` build with 0 warnings; Core suite 604 passed;
  `tests/ci` 93 OK; GUI filter "ictionar" 10 passed.

## 2026-12-06 — #582 Preflight detects an uninitialized submodule

- `scripts/preflight.py`: `declared_submodules()` reads the paths from `.gitmodules` (no working git needed);
  the `submodules` probe reports a path that is absent or empty as misconfigured, with the command to run. The
  `build` probe depends on it, so a build is reported as blocked rather than attempted. The preflight runs no
  fetching command.
- `.agents/capabilities.json`: required baseline capability `submodules` with purpose, request and cost.
- `tests/ci/test_preflight.py`: `SubmodulePreflightTests` runs a copy of the script in a scratch workspace
  (absent directory, empty directory, initialized, no `.gitmodules`) and checks that the fake `git` was never
  asked for anything but its version. The fake-toolchain helpers moved to a shared base class; the existing
  assertions are unchanged.
- Local evidence: `python3 -m unittest discover -s tests/ci` 93 tests OK; the real workspace reports
  `submodules` working (`external/PeachPDF`).

## 2026-12-06 — Technical debt without an issue: text-change subscriptions and capture blocks

Requested by the owner after the feature slices. No `TD-NN` issue was created
(GitHub writes are kept minimal); both findings are recorded here instead.

**`bafa4f0` One owner for synchronous text-change reactions.** Fifteen dialogs
and panels each subscribed to `PropertyChanged`, filtered on
`TextBox.TextProperty` and called their handler, because `TextChanged` is raised
deferred. `StudioControls.WhenTextChanges( this TextBox, Action )` now owns that
contract. Behaviour is unchanged. Application syntax tokens 933264 -> 933049,
nonblank lines 123248 -> 123190, p95 tokens per line 26 unchanged.

**`1cbde2d` Shared capture helpers in GUI checks (test-only, src unchanged).**
Twenty-three checks carried their own copy of the `BOOKPROOF_CAPTURE_DIR` block.
They call `SaveCapture( studio, file )` (as rendered),
`SaveLaidOutCapture( studio, file )` or `SaveCapture( dialog, file )` (after a
layout pass). No assertion, fixture or capture file name changed. Test syntax
tokens 556260 -> 555064, nonblank lines 48678 -> 48580; duplicated test blocks
453 -> 428 (25773 -> 24045 tokens). Seven irregular capture blocks stay as written.

**`0a5f81f` The GUI case closes the studio its check opened (test-only).**
`GuiCase.Dispose` already calls `CloseTestSession` on every tracked
`StudioWindow` straight after the check body; 333 checks repeated the call as
their last statement. Removed only in `Test( name, () => { ... } )` bodies with
exactly one studio and no other close. Mid-check closes, checks with several
studios and 14 places where the removal would have produced a new duplicated
block stay as written. Test syntax tokens 555064 -> 553066, nonblank lines
48580 -> 48247; duplicated test blocks 428 -> 402.

**`d2a8207` `AppendToDraft( studio, path, suffix )` (test-only).** Twelve checks
and `ArrangeCodeDraft` opened a revision source and appended to its draft in two
copied statements. Test syntax tokens 553066 -> 552888, lines 48247 -> 48241;
duplicated test blocks 402 -> 394.

Local evidence: build 0 warnings; clone check exit 0; five of the touched checks
run with a capture directory passed and wrote their PNG files. A full GUI run on
the final tree is listed under "Full GUI suite runs" once it completes.

## 2026-12-06 — #580 TD-28: four GUI checks that failed intermittently under load

- Labelled `runner: fable`. No code or test was changed for this issue.
- Finding: the failures were reported on 2026-12-03; two fixes landed on main on 2026-12-04 that remove the causes.
  - `68a6a9d` (TD-66, #520): automatic synchronization, which starts an interval after a caret or text change,
    wrote its result to the global status and could replace the message of a command that had just finished.
  - `53233bf` (#523, TD-67): a late layout pass reported the revealed Code viewport as the reader's own scroll and
    replaced the caret as the synchronization leader.
- Cause per check:
  1. "Source structural commands retain reverse selections native Undo and unrelated drafts": it moves the caret and
     then asserts the command's status ("selection changed", "invalid"); the automatic synchronization the caret
     started could overwrite that status. Removed by `68a6a9d`.
  2. "Previous Next change shortcuts cross files and scopes respect filters and never edit Code": the recorded failure
     text is the synchronization result itself in place of "Last visible change". Removed by `68a6a9d`. The command
     already awaits the change navigation it starts (`MoveLiveChangeAsync` awaits `SelectedChangeTask`).
  3. "Manual synchronization aligns across resources only on demand and preserves leader focus": the stale viewport
     reading replaced the caret target of the manual synchronization, as the message of `53233bf` states.
  4. "Table commands protect Original invalid drafts and profile restrictions and discard changed dialog contexts":
     named in the message of `68a6a9d` as failing intermittently for the status overwrite.
- Evidence: each check run alone 16 times while three other copies and a complete GUI run loaded the machine:
  16/16 passed for all four. The complete local runs recorded below since 2026-12-05 (684 to 689 checks) had no
  failure of these checks. The cause attribution for checks 1 and 3 is from reading the test and the fix, not from
  reproducing the failure with the fix reverted.
- The issue asked for explicit waits; the fixes instead made the product's behaviour independent of the timing, so
  no wait was added and no check was skipped or weakened.

## 2026-12-06 — #599 Draft-aware class inventory and exact nested rule places

- Labelled `runner: fable`; follow-up to #466.
- `StyleInventory.Read`: the source provider is now asked for stylesheets too, so rules and places come from a valid
  stylesheet draft. Rules are located in written order with one cursor; a rule inside conditional groups stands at
  its own selector and states every condition around it, outermost first (`CssRules.SelectorPlace`, `LineAt` shared
  with `CssRules.Located`).
- App: the inventory command reads live stylesheet drafts and opens a rule inside a draft. A place is refused when
  the resource reads differently than when it was listed, or when its draft is invalid (before: any stylesheet with
  a draft was refused, and an invalid document draft was not checked).
- Test changes with provenance: the #466 Core check expected a nested rule at its group's condition line (5); #599
  requires the exact place, so it now expects line 6 and the offset of the nested selector. Two #466 fixtures passed
  a source provider that threw for stylesheets; they now answer null there, assertions unchanged.
- New: Core checks for nested groups and a stylesheet draft; GUI test "The class inventory reads stylesheet drafts,
  opens a nested rule in the draft and does not navigate a changed or invalid source" (two CSS drafts, changed
  draft, invalid XHTML draft, history and bytes unchanged).
- Local evidence: Core suite 604 passed; GUI filter "class inventory" 2 passed; clones 0; tests/ci 89 OK.
- Not done: `StyleInventory.Effect` still computes the cascade from committed stylesheets (documents follow drafts);
  author vs user-named distinction review; docked Styles surface; edits through the style commands; no new capture.

## Full GUI suite runs

- 2026-12-06, commit `5ab1c3a` (#586 Core protection, #599 draft-aware inventory): complete run, 690 GUI checks
  passed, 0 failed; Core suite 604 passed.
- 2026-12-06, tree of `d2a8207` (technical-debt test refactors `1cbde2d`, `0a5f81f`, `d2a8207` and `bafa4f0`): run not complete when the session stopped,
  534 GUI checks passed, 0 failed at the time of writing. Later commits (`a896798`, `75640fd`, `dce3373`,
  `8612319`) have no full GUI run; only the filters named in their sections.
