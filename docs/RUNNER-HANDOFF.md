# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

Source `c65b15d` passed the strict Release build, formatting, 201 Core and 314 GUI
checks, four packaging checks, 36 CI policy checks and the clone check in
[run 354](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44719427712/job/136231689164).
Checkpoint 151 is reconciled and 158 design issues are verified. EDIT-08 through
EDIT-10 and the eight integrated appearance/accessibility issues are closed with
that tested SHA. EDIT-11 (#22, clipboard paste choices and sanitization) is
assigned to `VasoliChatGPT` and implemented with five Core and ten GUI regressions;
its GitHub verification is pending. Run 357 passed all 206 Core checks and
323 of 324 GUI checks; `e72c4ec` resumes native Design editing after paste and
updates the real clipboard/Serbian IME regression. Run 358 reached its final
inline-span assertion; `90e2d8e` retains the preceding text affinity at Design
caret boundaries so paste stays before the existing line break. EDIT-12 (#23) is implemented
with five Core/four GUI regressions, plus an identical-paste history/focus check;
its GitHub verification is pending.
EDIT-13 (#24), assigned to `VasoliChatGPT`, adds reviewed, language-scoped
typography corrections and explicit NBSP/soft-hyphen insertion with seven Core
and six GUI regressions. Its GitHub verification is pending. The shared profile
regressions now distinguish rejected drafts from committed validation findings;
XHTML namespace aliases use their declared local profile names.
Two runners work in parallel: `VasoliChatGPT` and `VasoliClaude`. Take only
unassigned issues, assign yourself first, and leave the other runner's assigned issues alone.
THEME-06 (#53), THEME-10 (#54), THEME-11 (#55) and QUALITY-01 (#57) were reopened because
their regressions covered less than the requirement; each reopening comment lists the gaps,
and `VasoliClaude` owns finishing them. Close a reopened issue only when a green test job
covers every listed gap. SAVE-09 (#52) is implemented by `VasoliClaude` and awaits verification.
Technical debt is tracked as `technical-debt` issues in the
[code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200); the only open one, TD-12, needs a person's visual
sign-off. The *Open code quality review* workflow opens a review issue with the
checklist of what to inspect on the first day of every month; run it by hand at
a ten-feature checkpoint. The
[architecture review](ARCHITECTURE-REVIEW.md#established-owners) lists the owner
of each recurring pattern.
[BookProof 0.3.0.354](https://github.com/VasoliChatGPTOrg/BookProof/releases/tag/build-0.3.0.354)
is the last confirmed complete publication, with seven packages and four archive
checksums for `c65b15d`. Check
tests and the final release job separately for each new source commit.
The monthly quality workflow was dispatched for this checkpoint in
[run 44649339341](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44720668102).
Run 296 had its release draft refused once
with HTTP 403 "Resource not accessible by integration", so check the release
job of each run and record delivery separately from tests. Take the next feature from the [open design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign). Each feature gets regression coverage and its own push. The next ten-feature checkpoint is 161.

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

> Read AGENTS.md, docs/RUNNER-HANDOFF.md, its linked checkpoint and the open
> technical-debt issues. Inspect the working tree and continue the requested phase.
> Preserve regression coverage and all feature IDs. Push each completed
> change and verify the matching GitHub Actions SHA.
