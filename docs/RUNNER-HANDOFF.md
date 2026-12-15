# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Verification for agents

The GitHub **Build BookProof** workflow is the verification environment. Push,
record the SHA, and work on the next independent task while the run is queued or
executing. Core and Print run their own suites against locked packages in the
module job and the native macOS matrix. Use the Actions test job for integrated
compilation, formatting, catalog tests, GUI, packaging and CI checks.
It passes only when the `linux-checks` job and
every `GUI tests (Linux n)` shard pass (#676); a failure is in one of those
jobs. Each check runs even after an earlier one fails,
so read every failed step of a run before pushing a fix; the .NET suites are
skipped only when their build fails. A GUI check runs in exactly one shard;
`BOOKPROOF_TEST_SHARD=index/count` reproduces a shard locally. When GitHub combines pushes,
verify the tested SHA contains the change. Read failing logs selectively, push the fix, and track
the corrected run. Local builds and test suites require an explicit user request.
The test job also measures application syntax tokens; read that report as a
signal for repetition, not a size target, as the
[repetition-measurement skill](../.agents/skills/repetition-measurement/SKILL.md)
explains. Its clone check rejects new duplicated blocks independently in `src` and `tests`; give the
behavior one owner, and run `python3 scripts/check_clones.py --write` when a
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
