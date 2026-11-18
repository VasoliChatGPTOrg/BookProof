# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 131 of 191 completed; 60 remain; next mandatory checkpoint 141 |
| Verified source | Configuration, localization and presentation cleanup, in this checkpoint's source commit |
| Compiler | SDK 11.0.100/C# 15; app/test runtime net10.0; nullable enabled; warnings are errors |
| Release build | Zero warnings/errors |
| Tests | 135 Core, 234 native GUI, 4 packaging, 23 CI policy/measurement/style checks passed |
| Other checks | Formatter, typed resource generation, runner manifest/parser, actionlint, icons and generated checklist passed |
| Remote CI | No remote verification for this source yet; last confirmed remote test source remains `437b68e` |
| Active phase | Technical-debt cleanup; 0/10 new features |

[Architecture review](../ARCHITECTURE-REVIEW.md) records implemented boundaries,
measurements and open limits. [Runner/new-chat handoff](../RUNNER-HANDOFF.md)
contains continuation rules and verification commands. Earlier cleanup and test-only
work remain in [cleanup measurements](../CLEANUP.md).

This round starts at `0a56041`. StudioRuntime owns per-workspace DI services and
validated .NET options. Embedded JSON defaults plus an optional adjacent JSON override
control window/status geometry, debounces, screen polling and PDF rendering/cache limits.
DocumentStatusText separates localized formatting from Window updates. The 529 English
RESX entries cover migrated static UI/command text and status/error templates; generated
typed accessors are checked for drift. Legacy dynamic text/policy work remains open.

Application components use module namespaces and functional folders; Core public
namespaces remain compatible. The largest source folder has nine C# files. Partial
Window files retain their required common namespace; physical moves alone do not
remove rendering/workflow coupling.

The formatter distinguishes ternary `?`/`:` from namespace `::`, applies normal
named-argument/inheritance spacing, continuation indentation, separate custom accessors and nontrivial members,
and preserves inline auto properties/short collections. Null checks use patterns
where equality semantics are preserved. The ruler names its geometry rules and keeps
Avalonia styled properties; the native regression verifies theme-driven ink changes.
Crash report formatting uses raw interpolation with stable English field constants,
round-trip UTC, platform header line endings and unmodified exception text.

Current application: **181,348 syntax tokens** (171,170 C#/AXAML plus 10,178 RESX/JSON),
**24,503 nonblank source/data lines**. This is 18,750 more tokens (11.53%) than this
round's baseline and 11.61% above original `9c505b3` (162,485). The 20% reduction
goal remains unmet. Generated accessors/resources/configuration remain in scope;
moving text or shortening identifiers earns no reduction credit. C#/AXAML density:
95th percentile 24 tokens/code line, maximum 97, 235 lines above 40.

Evidence: `/workspace/work/bookproof-implementation/config-final-build.log`,
`config-{core,gui,ci,packaging}.log`, `config-style-check.log`,
`config-distribution.json`, `config-{original-,}metrics.json` and `config-runners.log`.
All seven new native cases pass: embedded defaults, partial overrides/service lifetime,
invalid configuration, neutral resource fallback/templates, document/source status
semantics and interpolated crash-report preservation. Distribution verification also
loads DI/options and resource text. A fresh self-contained Linux single-file publish
passes the same probe from an isolated directory containing only the 55,853,955-byte
executable: defaults, resource text, bundled books/font/licenses and native PDF rendering
work without adjacent files. Evidence: `config-single-file{,-build}.log` and JSON.
This is local Linux execution evidence, not a new Windows execution result. The earlier projection-only round passed 624
comparisons against `ae92b36`; the committed scope/offset regression still passes.
All 498 local Markdown links resolve. Supporting checks retain 92 icons and all 191 feature IDs; cleanup completes no feature ID.

Last observed hosted source `d76ec3f`,
[run `44147893220`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44147893220),
failed prepare with zero steps; test/desktop/release jobs were skipped. Local results
do not establish remote verification. Enable self-hosted mode only when both VMware
guest runners are ready. Never install a runner on the host.
