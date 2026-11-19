# Runner and new-chat handoff

Read AGENTS.md, [architecture review](ARCHITECTURE-REVIEW.md) and
[checkpoint](design/LOOP-STATUS.md). Repository: VasoliChatGPTOrg/BookProof, main;
checkout: /workspace/BookProof. Speak Serbian; code/comments/Markdown are English.
Preserve originals/PDF bytes, valid/invalid drafts, selections and reading positions.
StudioWindow is the only production UI. Commit and push each completed change.

## Current state

Source `24a6db8` passed the strict Release build and 146 Core plus 245 GUI
checks. See the [debt register](../TECHNICAL-DEBT.md) for outstanding
architecture and size goals. The feature ledger retains 131 completed items
and 60 remaining. The next full feature checkpoint is **141**. Implement,
test, commit and push each feature separately. Run the full suite after ten.

C# 15 and the .NET 11 SDK are pinned. The application and tests run on .NET
10. Nullable and warnings-as-errors remain enabled. Use .editorconfig and
the formatter for the conventions in AGENTS.md.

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
Do not use stale binaries after a failed build. If an interrupted build leaves an invalid assembly, use `dotnet build -t:Rebuild`.
GUI filtering:
BOOKPROOF_TEST_FILTER (one substring). Logs: /workspace/work/bookproof-implementation.

## GitHub and VMware runners

Track each source SHA in Actions. [Run 44415140789](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44415140789)
failed in prepare before any step. Last confirmed remote test source
`437b68e` reached packaging and encountered an upload quota failure.
Source `dcbb346` passed Linux single-file execution and Windows x64
cross-publishing. Native Windows launch is pending.

Both runners are VMware Pro guests and reported Idle. Self-hosted mode is the
default; set BOOKPROOF_SELF_HOSTED to false to use hosted runners again.
[Guest setup](SELF-HOSTED-RUNNERS.md) · [Checksum repair](RUNNER-MANIFEST-REPAIR.md)

New-chat prompt

> Read AGENTS.md, docs/RUNNER-HANDOFF.md and its linked checkpoint and debt
> register. Inspect the working tree and continue the requested phase.
> Preserve regression coverage and all feature IDs. Push each completed
> change and verify the matching GitHub Actions SHA.
