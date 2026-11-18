# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current task

Continue technical-debt cleanup. The current round starts at `7bde2ae`.
ValidationCheck owns immutable findings and cached typed counts. ReviewAnalysis
produces validation phases and checks current book/document/resource/metadata stamps
without copying stamp arrays during live currency checks. Same-instance committed
changes now stale the status, findings navigation and exported JSON report.
ValidationStatusText owns localized presentation; problem filters/icons use typed
severity while JSON severity strings remain compatible. The duplicate export-block
flag and repeated protected-input path lists are removed.

StudioRuntime remains the per-workspace .NET DI/lifetime root. Validated options
bind embedded defaults plus optional adjacent appsettings.json overrides. The
standalone EXE needs no sidecar. Localization/UiText.resx has 564 English entries;
run `python3 scripts/generate_ui_text.py` after key changes. App components use module
namespaces; StudioWindow partials use functional folders. Core public namespaces
remain compatible. The largest source folder now contains ten C# files.

Remaining work includes other legacy literals/policies, Window rendering/workflow
coupling, long loaders, mutable DOMs, OriginalBytes/PdfBytes and persistence DTOs.
Grouping files does not remove those limits. Resource bytes/maps and validation
findings are immutable; their book provenance references remain live identities.
Direct DOM changes still require the Dirty marker to advance the revision.

Measure all application source/data, including generated accessors, RESX and non-asset
JSON. Current: 183,172 tokens (172,329 C#/AXAML + 10,843 resource/configuration),
24,751 nonblank source/data lines. This is 1.01% above `7bde2ae` and 12.73% above
original `9c505b3` (162,485 tokens). The 20% reduction target remains unmet.
Identifier/literal length and formatting compression receive no reduction credit.

SDK 11.0.100/C# 15 are pinned; application/tests target net10.0, tooling net11.0.
Nullable analysis and warnings as errors are global in Directory.Build.props.
Follow the corrected style: inline auto properties, empty `()`/`[]`, spaced `=>`,
attached `!`, spaced ternary `?`/`:` and unspaced namespace `::`, compact short
array/collection initializers, separated custom accessors and Allman executable bodies.
Prefer null patterns when equality semantics are preserved. Ordinary `field` storage
must not replace Avalonia styled-property accessors; those participate in themes/bindings.
Follow the control-flow exceptions in AGENTS.md.
The root .editorconfig supplies Visual Studio and Rider/ReSharper rules; the style
command covers remaining exceptions. Use modern C# features where they simplify design.

No feature ID was completed during cleanup: 131 done, 60 remaining, all 191 retained.
When feature work resumes, implement/write tests/commit/push one TODO at a time;
run and fix the full suite after ten features. Next feature checkpoint: **141**.

## Verification

Verified source: `a869759`. The local Release build passes with zero warnings/errors: 138 Core, 236 native GUI,
23 CI policy/measurement/style and 4 packaging checks pass. Source/CI references
are in the checkpoint. New regressions cover one-time
finding capture, immutable cached counts, every validation phase, view-only changes,
same-instance DOM/resource/metadata edits, finding identity and stale JSON reports.
The prior configuration round verified an isolated self-contained Linux executable;
that historical evidence is not new Windows execution verification.

```bash
dotnet build BookProof.slnx -c Release -m:1 --no-restore --nologo
dotnet run --project tests/BookProof.Tests -c Release --no-build --no-restore
dotnet run --project tests/BookProof.App.Tests -c Release --no-build --no-restore
python3 scripts/format_code.py
python3 scripts/generate_ui_text.py --check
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
Never run builds concurrently, including the SDK build inside code_tools.py.
Do not use stale binaries after a failed build. GUI filtering:
BOOKPROOF_TEST_FILTER (one substring). Logs: /workspace/work/bookproof-implementation.

## GitHub and VMware runners

Track CI by source SHA; a push is not remote test evidence. Last confirmed remote
test source: `437b68e`, with passing publishing/EXE checks and quota-only upload failure.
Source `a869759`, run `44211763062`, failed prepare with zero steps; test, desktop
and release jobs were skipped. Inspect current runs through connector GET fetch
when gh is blocked.

Both runners must be VMware Pro guests, never host services. Enable
BOOKPROOF_SELF_HOSTED only after both are ready/Idle. See
[guest setup](SELF-HOSTED-RUNNERS.md) and [checksum repair](RUNNER-MANIFEST-REPAIR.md).

New-chat prompt: "Read AGENTS.md, docs/RUNNER-HANDOFF.md and its linked review/checkpoint.
Inspect the working tree, continue the requested phase, preserve regression coverage
and all feature IDs, keep unmet goals explicit, and push after every commit."
