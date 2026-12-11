# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Verification for agents

The GitHub **Build BookProof** workflow is the verification environment. Push,
record the SHA, and work on the next independent task while the run is queued or
executing. Core's own suite runs against the locked package in the module job
and the separate native macOS job. Use the Actions test job for integrated
compilation, formatting, print and catalog tests, GUI, packaging and CI checks.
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
