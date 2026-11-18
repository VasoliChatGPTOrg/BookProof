# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current task

Continue technical-debt cleanup. The current round starts at `0a56041`.
StudioRuntime is the per-workspace .NET DI composition/lifetime root. Validated
options bind embedded Configuration/appsettings.json defaults plus an optional
appsettings.json beside the executable. Window size/status geometry, all UI
debounces/polling and PDF rendering/cache limits use these options. No sidecar is
required for the standalone EXE; malformed/invalid overrides fail startup.

DocumentStatusText owns localized document/PDF/source status presentation.
Localization/UiText.resx has 529 English entries; regenerate typed accessors with
`python3 scripts/generate_ui_text.py` after key changes. Crash report labels stay
stable English constants, with raw interpolation and exact exception text.
App components now use module namespaces; StudioWindow partials stay in BookProof.App
and functional subfolders. Core files use domain folders with compatible public
namespaces. Each source folder currently contains at most nine C# files.

Remaining work includes the legacy literal/policy inventory, Window rendering and
workflow coupling, long loaders, mutable DOMs, OriginalBytes/PdfBytes and persistence
DTOs. Grouping files does not remove these architectural limits. Resource bytes and
map snapshots remain immutable; projection construction retains focused phases.

Measure all application source/data, including generated accessors, RESX and non-asset
JSON. Current: 181,348 tokens (171,170 C#/AXAML + 10,178 resource/configuration),
24,503 nonblank source/data lines. This is 11.53% above `0a56041` and 11.61% above the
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

Verified source: `e167bdd`. The local Release build passes with zero warnings/errors: 135 Core, 234 native GUI,
23 CI policy/measurement/style and 4 packaging checks pass. Source/CI references
are in the checkpoint. The seven new native cases cover embedded defaults,
partial overrides, invalid configuration, independent service lifetimes, neutral resource
fallback, document/source status semantics and interpolated crash-report preservation.
The distribution probe also loads DI/options and UI resources. A fresh self-contained
Linux single-file publish passes from an isolated directory containing only its executable,
with no adjacent configuration, samples, fonts or native libraries. This is Linux
evidence; new Windows execution evidence remains dependent on CI/runners.
The earlier projection-only round passed 624 comparisons against `ae92b36`.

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
Source `e167bdd`, run `44204353445`, failed prepare with zero steps; test, desktop
and release jobs were skipped. Inspect current runs through connector GET fetch
when gh is blocked.

Both runners must be VMware Pro guests, never host services. Enable
BOOKPROOF_SELF_HOSTED only after both are ready/Idle. See
[guest setup](SELF-HOSTED-RUNNERS.md) and [checksum repair](RUNNER-MANIFEST-REPAIR.md).

New-chat prompt: "Read AGENTS.md, docs/RUNNER-HANDOFF.md and its linked review/checkpoint.
Inspect the working tree, continue the requested phase, preserve regression coverage
and all feature IDs, keep unmet goals explicit, and push after every commit."
