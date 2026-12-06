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

## Archived second handoff — 2026-12-06

The owner transferred the second batch into #599, #580, #582, #558, #440 and #610. Four previously unregistered fixes are now #612–#615, under #611. Full historical evidence: [second Fable handoff](https://github.com/VasoliChatGPTOrg/BookProof/blob/7df327bc004fd623255f2472fa693dc664f79655/docs/RUNNER-NOTES-FABLE.md).

#580 closed with passing build 776 and 64/64 loaded local checks; other fixes remain open until applicable CI/remaining scope is satisfied. The complete local GUI run on 5ab1c3a passed 690/690; the later full run stopped at 534/534 and was not complete. No new work is recorded below this archive checkpoint. Add only new entries here.
