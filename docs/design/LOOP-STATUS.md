# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 131 of 191 completed; 60 remain; next mandatory checkpoint 141 |
| Verified source | Markup vocabulary, localized errors and theme geometry (source SHA recorded after push) |
| Compiler | SDK 11.0.100/C# 15; app/test runtime net10.0; nullable enabled; warnings are errors |
| Release build | Zero warnings/errors |
| Tests | 140 Core, 239 native GUI, 4 packaging, 24 CI policy/measurement/style checks passed |
| Other checks | Formatter, typed resource generation, runner manifest/parser, actionlint, icons and generated checklist passed |
| Remote CI | Source `a869759` fails prepare before any step; last confirmed remote test source remains `437b68e` |
| Active phase | Technical-debt cleanup; 0/10 new features |

[Architecture review](../ARCHITECTURE-REVIEW.md) records implemented boundaries,
measurements and open limits. [Runner/new-chat handoff](../RUNNER-HANDOFF.md)
contains continuation rules and verification commands. Earlier cleanup and test-only
work remain in [cleanup measurements](../CLEANUP.md).

This round starts at `4859801`. Core/Markup centralizes HTML/CSS/XML names and
composes immutable structural groups used by editing, completion, projection and Design.
Distinct policies remain distinct; frozen groups cannot be modified through an editor API.
Core error/recovery templates (142) and App UI/status/error entries (689) use neutral
English RESX catalogs with generated accessors and culture fallback. Exception arguments,
inner exceptions and existing English output remain compatible. Diagnostic report captions
and some nested status fragments remain part of the legacy-literal audit.

Themes/StudioLayout.axaml owns 46 window dimension defaults/constraints across 15
roles plus shared command/field/choice/glyph geometry. Named classes replace constructor
literals. Theme resources affect initial sizing and live constraints; native actual/user/
saved sizes take precedence. Floating placement uses skin defaults and monitor fitting.
Main-window geometry remains configurable through validated JSON. Inner-control dimensions
and persisted-data recovery limits are not fully migrated.

Current application: **195,769 syntax tokens** (179,815 C#/AXAML plus 15,954 RESX/JSON),
**26,195 nonblank source/data lines**. This round adds 12,597 tokens (6.88%); the total
is 20.48% above original `9c505b3` (162,485). **The 20% reduction goal remains unmet.**
Named protocol constants, resource accessors/templates and dynamic theme setters add code/data;
this is centralization and skin/localization support, not a size reduction. All generated
resources/configuration remain in scope. C#/AXAML density: p95 24 tokens/code line,
maximum 97, 235 lines above 40 (228 at this round's start).

Evidence: `/workspace/work/bookproof-implementation/literals-build.log`,
`literals-{core,gui,ci,packaging}.log`, `literals-style-check.log`,
`literals-metrics.json`, `literals-runners.log` and `literals-projection-parity.log`.
New Core checks cover grammar differences, immutability, fallback and format templates.
Native regressions cover nine specialized dialog roles, shared controls, skin constraints,
dark mode, user sizing and saved floating bounds. All 624 differential projection cases
match `ae92b36`. The formatter also retains indentation when long collections wrap.
All 500 local Markdown links resolve. Supporting checks retain 92 icons and all 191 feature IDs; cleanup completes no feature ID.

The preceding configuration round executed a self-contained Linux binary from an
isolated directory containing only its executable. That historical packaging evidence
is not new Windows execution verification for this source.

Hosted source `a869759`,
[run `44211763062`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44211763062),
failed prepare with zero steps; test/desktop/release jobs were skipped. Local results
do not establish remote verification. Enable self-hosted mode only when both VMware
guest runners are ready. Never install a runner on the host.
