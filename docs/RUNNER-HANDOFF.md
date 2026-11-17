# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current task

Continue technical-debt cleanup. ResourceMap now stores immutable bytes in a
persistent immutable map. Snapshot capture, navigation and search share frozen
versions; text/style history shares unchanged storage without a separate copy cache.
TextProjection.Build delegates to focused traversal, ordering and annotation methods
(maximum 30 physical lines). Notes-only projection skips main-text tokenization.
CSS attachment is synchronous and decorates a replacement document directly.

Find/Problems panels and book-pane resources already have separate owners. Remaining
work includes Window rendering/workflow coupling, long loading methods, mutable DOMs,
OriginalBytes/PdfBytes and persistence DTOs. The report records these acceptance limits;
the requested 20% application-token reduction is still open.

Original size baseline: `9c505b3`; this round: `ae92b36`. Identifier/literal length
and formatting compression do not reduce syntax-token size. Current application:
162,598 tokens (775 fewer this round; +0.07% from the original), 22,043 nonblank lines.
Four UI global imports replace 187 repeated directives; native editor aliases
remain explicit. All extracted implementation files stay inside the measured scope.

SDK 11.0.100/C# 15 are pinned; application/tests target net10.0, tooling net11.0.
Nullable analysis and warnings as errors are global in Directory.Build.props.
Follow the corrected style: inline auto properties, empty `()`/`[]`, spaced `=>`,
attached `!`, compact short array/collection initializers and Allman executable bodies.
Follow the control-flow exceptions in AGENTS.md.
The root .editorconfig supplies Visual Studio and Rider/ReSharper rules; the style
command covers remaining exceptions. Use modern C# features where they simplify design.

No feature ID was completed during cleanup: 131 done, 60 remaining, all 191 retained.
When feature work resumes, implement/write tests/commit/push one TODO at a time;
run and fix the full suite after ten features. Next feature checkpoint: **141**.

## Verification

Verified source: `d76ec3f`. The local Release build passes with zero warnings/errors;
135 Core, 227 GUI, 4 packaging and 17 CI policy/measurement/style checks pass. Supporting evidence and
remote status are in the checkpoint. Workspace interruption did not lose the edits.
Projection compatibility: 624 comparisons against `ae92b36` preserve text, offsets,
styles, blocks, pages, references and annotations. The committed regression covers
all 24 option/scope combinations. Source/CI references are in the checkpoint.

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
Source `d76ec3f`, run `44147893220`, failed prepare with zero steps; test, desktop
and release jobs were skipped. Inspect current runs through connector GET fetch
when gh is blocked.

Both runners must be VMware Pro guests, never host services. Enable
BOOKPROOF_SELF_HOSTED only after both are ready/Idle. See
[guest setup](SELF-HOSTED-RUNNERS.md) and [checksum repair](RUNNER-MANIFEST-REPAIR.md).

New-chat prompt: "Read AGENTS.md, docs/RUNNER-HANDOFF.md and its linked review/checkpoint.
Inspect the working tree, continue the requested phase, preserve regression coverage
and all feature IDs, keep unmet goals explicit, and push after every commit."
