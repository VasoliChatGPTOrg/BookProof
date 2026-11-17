# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current task

Continue technical-debt cleanup. Find/Problems panels and book-pane view resources
now have independent owners. Source folding/matching no longer depends on the Window
and shares LatestOperation cancellation. Retired editors cannot replace current drafts.
The report records remaining rendering/workflow coupling and mutable compatibility APIs;
these goals and the requested 20% syntax-token reduction remain open.

The original size baseline is `9c505b3`; this round starts from `89c96d9`.
Identifier/literal length and formatting compression do not reduce syntax-token size.
Report nonblank lines and token density too. Current size: 163,373 application tokens,
71 fewer this round but 0.55% above the original baseline.

SDK 11.0.100/C# 15 are pinned; application/tests target net10.0, tooling net11.0.
Nullable analysis and warnings as errors are global in Directory.Build.props.
Follow the corrected style: inline auto properties, empty `()`/`[]`, spaced `=>`,
attached `!`, Allman executable bodies and the control-flow exceptions in AGENTS.md.
The root .editorconfig supplies Visual Studio and Rider/ReSharper rules; the style
command covers remaining exceptions. Use modern C# features where they simplify design.

No feature ID was completed during cleanup: 131 done, 60 remaining, all 191 retained.
When feature work resumes, implement/write tests/commit/push one TODO at a time;
run and fix the full suite after ten features. Next feature checkpoint: **141**.

## Verification

Verified locally: Release build with zero warnings/errors, 132 Core, 227 GUI,
4 packaging and 16 CI policy/measurement/style checks. Supporting evidence and
remote status are in the checkpoint. Workspace interruption did not lose the edits.
Verified source: `87151af`; hosted run `44108614128` failed prepare with zero steps,
and all downstream jobs were skipped. Remote tests did not execute.

```bash
dotnet build BookProof.slnx -c Release -m:1 --no-restore --nologo
dotnet run --project tests/BookProof.Tests -c Release --no-build --no-restore
dotnet run --project tests/BookProof.App.Tests -c Release --no-build --no-restore
python3 scripts/format_code.py
python3 -m unittest discover -s tests/packaging -v
python3 -m unittest discover -s tests/ci -v
python3 scripts/build_feature_checklist.py --check
pwsh -NoProfile -File tests/runners/Test-ImageManifest.ps1
actionlint -shellcheck= .github/workflows/build.yml
python3 scripts/generate_icons.py --check
python3 scripts/measure_codebase.py --baseline 9c505b3
```

Installed executables: /workspace/work/dotnet/dotnet,
/workspace/work/powershell-check/pwsh, /workspace/work/actionlint/actionlint.
Set BOOKPROOF_DOTNET to the dotnet path for Python commands when it is not on PATH.
Never build concurrently or use stale binaries after a failed build. GUI filtering:
BOOKPROOF_TEST_FILTER (one substring). Logs: /workspace/work/bookproof-implementation.

## GitHub and VMware runners

Track CI by source SHA; a push is not remote test evidence. Last confirmed remote
test source: `437b68e`, with passing publishing/EXE checks and quota-only upload failure.
Subsequent hosted runs fail prepare before their first step; inspect current runs
through connector GET fetch when gh is blocked.

Both runners must be VMware Pro guests, never host services. Enable
BOOKPROOF_SELF_HOSTED only after both are ready/Idle. See
[guest setup](SELF-HOSTED-RUNNERS.md) and [checksum repair](RUNNER-MANIFEST-REPAIR.md).

New-chat prompt: "Read AGENTS.md, docs/RUNNER-HANDOFF.md and its linked review/checkpoint.
Inspect the working tree, continue the requested phase, preserve regression coverage
and all feature IDs, keep unmet goals explicit, and push after every commit."
