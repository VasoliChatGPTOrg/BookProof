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
