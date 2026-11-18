# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current task

Continue technical-debt cleanup. This round starts at `4859801`.
Core/Markup owns canonical HTML tags, EPUB elements, XML namespaces, attributes and
CSS property names. Immutable structural groups compose shared classifications while
preserving different Design, projection, style and completion boundaries. SourceStructure
and completion no longer own duplicate phrasing rules or namespace definitions.

Core/Localization/ErrorText.resx contains 142 neutral English error/recovery templates;
App/Localization/UiText.resx contains 689 entries. The shared generator checks both
catalogs. Exception parameters/inner exceptions and existing English messages remain
compatible. Inspection diagnostic captions and several nested status fragments still
need localization; stable report codes/protocol tokens must not be translated.

Themes/StudioLayout.axaml owns 46 window metrics for 15 roles and shared-control
geometry. Constructors apply semantic classes instead of local dimension literals.
DynamicResource supplies defaults/constraints; native actual/user/saved window sizes
have priority. Floating placement reads theme defaults before monitor fitting and
preserves saved bounds. The main window still uses validated JSON options through
StudioRuntime, the per-workspace .NET DI/lifetime root. Embedded defaults need no
sidecar; optional adjacent appsettings.json overrides individual settings.

Remaining work includes inner-control geometry, inspection captions, other legacy
policies, Window rendering/workflow coupling, long loaders and mutable DOM/byte-array/
persistence compatibility surfaces. Direct DOM edits still need the Dirty marker.
Source folders have at most ten C# files. Keep current validation ownership/currency
and draft/original/PDF preservation contracts intact.

Measure all application source/data, including generated accessors, RESX and non-asset
JSON. Current: 195,769 tokens (179,815 C#/AXAML + 15,954 resource/configuration),
26,195 nonblank source/data lines. This is 6.88% above this round's baseline and 20.48% above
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

Verified source: this markup/theme/error cleanup; SHA is recorded in the checkpoint.
The local Release build passes with zero warnings/errors: 140 Core, 239 native GUI,
24 CI policy/measurement/style and 4 packaging checks pass. Regression coverage includes
immutable grammar boundaries, resource fallback/templates, skin overrides across nine
specialized dialogs, live constraints, dark appearance, explicit/saved sizing and floating
tools. A differential harness also passes 624 projection cases against `ae92b36`.
The earlier isolated Linux single-file execution remains historical packaging evidence,
not new Windows verification.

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
