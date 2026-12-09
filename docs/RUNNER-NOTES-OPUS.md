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
