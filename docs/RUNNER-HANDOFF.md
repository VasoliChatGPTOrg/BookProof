# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

Source `698359b` passed the strict Release build and 153 Core plus 262 GUI
checks. The [debt register](../TECHNICAL-DEBT.md) has no open item; its
repetition guard lists the owner of each recurring pattern.
[BookProof 0.3.0.294](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.294)
published all seven packages for `7cecd3a`; run 296 later had its release draft
refused with HTTP 403 "Resource not accessible by integration", so check the
release job of each run and record delivery separately from tests. Take the next feature from the [open design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign). Each feature gets regression coverage and its own push. The next ten-feature checkpoint is 141.

## Verification for agents

The GitHub **Build desktop apps** workflow is the verification environment. Push,
record the SHA, and work on the next independent task while the run is queued or
executing. Use the Actions test job to confirm compilation, formatting, Core,
GUI, packaging and CI checks. Each check runs even after an earlier one fails,
so read every failed step of a run before pushing a fix; the .NET suites are
skipped only when the solution build fails. When GitHub combines pushes,
verify the tested SHA contains the change. Read failing logs selectively, push the fix, and track
the corrected run. Local builds and test suites require an explicit user request.
The test job also measures application syntax tokens; read that report as a
signal for repetition, not a size target, as the
[repetition-measurement skill](../.agents/skills/repetition-measurement/SKILL.md)
explains. Its clone check rejects new duplicated blocks in `src`; give the
behavior one owner, and run `python3 scripts/check_clones.py --write` when a
listed clone disappears or shrinks.

Track each release through publication and check its download page. Use the
[build and retention guide](CI-ARTIFACTS.md) for versions, direct assets and
marking builds to keep. The pinned SDK is .NET 11 with C# 15, the target runtime
is .NET 10, and nullable analysis and warnings-as-errors are enabled.

## GitHub and VMware runners

Track each source SHA in Actions. [Run 44440241020](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44440241020)
on `f51757a` passed tests, packaged all seven distributions and ran the
isolated Windows x64 EXE with `--verify-distribution` on the Windows guest.
Both VMware guest runners are active. Self-hosted mode is the default and
uploads verified packages from the job workspace straight to GitHub Releases. Setting `BOOKPROOF_SELF_HOSTED` to `false`
selects GitHub-hosted runners, which remain subject to the account billing limit.
[Guest setup](SELF-HOSTED-RUNNERS.md) · [Checksum repair](RUNNER-MANIFEST-REPAIR.md)

New-chat prompt

> Read AGENTS.md, docs/RUNNER-HANDOFF.md and its linked checkpoint and debt
> register. Inspect the working tree and continue the requested phase.
> Preserve regression coverage and all feature IDs. Push each completed
> change and verify the matching GitHub Actions SHA.
