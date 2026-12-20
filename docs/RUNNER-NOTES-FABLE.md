# Runner notes: fable

Before build repairs, check [runner coordination](RUNNER-HANDOFF.md#opus-fable-and-codex-coordination-during-675) and [#675](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7887535766). Sign with your runner name.

The single place where the `runner: fable` runner records evidence, findings and open points, instead of issue comments.
Issues taken by this runner carry the `runner: fable` label and no assignee. Newest entries first.

## Standing limitations

- GitHub Actions is disabled for the account this runner pushes with, so its pushes start no workflow and it cannot
  dispatch one. Verification below is therefore local (same commands as CI). CI evidence for these commits arrives only
  with the next push from another account; nobody should close an issue on the local runs alone.
- Pushes are batched: at most one push per 90 minutes unless the owner asks for one.
- `native-desktop` and `avalonia-devtools` are unavailable in the cloud container (`scripts/preflight.py --task gui`);
  GUI evidence is the headless suite and `scripts/capture_gui.py`.

## Archive checkpoint — 2026-12-08

All handover entries through `4e2968c2` have been transferred into their tracked GitHub issues. Full verbatim archive: [#641](https://github.com/VasoliChatGPTOrg/BookProof/issues/641). Original snapshot remains in Git history.

No pending handover entries. Record only new evidence below this checkpoint; issue bodies are the source of current task status.
