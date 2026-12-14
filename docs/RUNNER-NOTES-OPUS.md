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

## Archive checkpoint — 2026-12-09

All handover entries through the recorded 9 December snapshot have been transferred into their tracked GitHub issues. Verbatim archives: [#641](https://github.com/VasoliChatGPTOrg/BookProof/issues/641) (through 8 December) and [#685](https://github.com/VasoliChatGPTOrg/BookProof/issues/685) (9 December). Owner accepted the closure list; 28 delivered issues were closed, and residual acceptance is tracked in #686–#691 and existing open issues. Original snapshots remain in Git history.

No pending handover entries. Record only new evidence below this checkpoint; issue bodies are the source of current task status.

## 2026-12-14 — Resync after the weekly usage stop

- **Stop.** The runner and its five helper agents stopped on 2026-12-10 at the weekly usage limit. Main moved by 498
  commits meanwhile, almost all by VasoliChatGPT (#646, #647, #648, #653, #659, #663, #667, #670, #644, #645, #543,
  #444, #516).
- **Superseded helper work, not to be pushed.**
  - InspectCode cleanup (worktrees `wiccore`, `wicapp`, `wictests`): written against the 344 findings of build 855.
    Inspections now run per module package with zero findings (#670, #543), so the patches are obsolete.
  - MOD-02 (#645) and MOD-20 (#663): both issues are now assigned to VasoliChatGPT and delivered in slices (for
    example 80c64816 for #663 and build 1288 for #645). The unreviewed `w645` and `w663` worktrees are obsolete.
- **Main state.** Build 1368 on f596b700 passed. Push builds run only the 33 module package jobs. The integrated
  `test`, GUI, InspectCode, Qodana and packaging jobs run only on a dispatch with `run_integration`.
- **Open `runner: opus` issues without CI evidence.** #595 (79606791), #573 (3022b5cc), #621 (de587c3b) and #521
  (df1ecf2b) were pushed after build 858, the last integrated run in this runner's record. They need an integrated
  run on a SHA that contains them. #417 is the print engine umbrella and stays open.
- **Residual acceptance.** #686–#689 and #691 are unassigned. #690 is in progress under VasoliClaude.
