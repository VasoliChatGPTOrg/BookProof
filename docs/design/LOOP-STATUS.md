# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 131 of 191 completed; 60 remain; next mandatory checkpoint 141 |
| Verified source | Validation ownership, currency and presentation, in this checkpoint's source commit |
| Compiler | SDK 11.0.100/C# 15; app/test runtime net10.0; nullable enabled; warnings are errors |
| Release build | Zero warnings/errors |
| Tests | 138 Core, 236 native GUI, 4 packaging, 23 CI policy/measurement/style checks passed |
| Other checks | Formatter, typed resource generation, runner manifest/parser, actionlint, icons and generated checklist passed |
| Remote CI | No remote verification for this source yet; last confirmed remote test source remains `437b68e` |
| Active phase | Technical-debt cleanup; 0/10 new features |

[Architecture review](../ARCHITECTURE-REVIEW.md) records implemented boundaries,
measurements and open limits. [Runner/new-chat handoff](../RUNNER-HANDOFF.md)
contains continuation rules and verification commands. Earlier cleanup and test-only
work remain in [cleanup measurements](../CLEANUP.md).

This round starts at `7bde2ae`. ValidationCheck freezes one finding enumeration and
caches typed severity counts. ReviewAnalysis supplies validation phases and current
content/profile state; live currency checks stream against existing stamps instead
of copying document/metadata arrays. Same-instance DOM edits with Dirty markers,
resource replacement and metadata changes now invalidate problem navigation and
mark exported JSON reports stale. View/PDF-only changes retain current results.

ValidationStatusText owns localized detail/summary/global status. The Window owns
its label references and applies presentation; problem filtering and icon roles use
typed severity instead of translated captions. Raw severity strings and JSON schema
remain compatible. The duplicate export-block flag and repeated protected-input
lists are removed. There are 564 English resource entries; generated accessors remain
checked. The largest source folder has ten C# files.

Current application: **183,172 syntax tokens** (172,329 C#/AXAML plus 10,843 RESX/JSON),
**24,751 nonblank source/data lines**. This is 1,824 more tokens (1.01%) this round,
and 12.73% above original `9c505b3` (162,485). The 20% reduction goal remains unmet.
Generated accessors/resources/configuration remain in scope; moving text or shortening
identifiers earns no reduction credit. C#/AXAML density: 95th percentile 24 tokens/code
line, maximum 97, 228 lines above 40 (235 at this round's start).

Evidence: `/workspace/work/bookproof-implementation/validation-build.log`,
`validation-{core,gui,ci,packaging}.log`, `validation-style-check.log`,
`validation-metrics.json`, `validation-runners.log` and `validation-distribution.json`.
Three new Core and two native regressions cover frozen input/counters, phase priority,
view-only updates, same-instance DOM/resource/metadata changes, finding identity,
stale reports, original bytes and invalid draft preservation. Existing navigation,
export blocking, failure/retry, schema and accessibility regressions pass.
All 498 local Markdown links resolve. Supporting checks retain 92 icons and all 191 feature IDs; cleanup completes no feature ID.

The preceding configuration round executed a self-contained Linux binary from an
isolated directory containing only its executable. That historical packaging evidence
is not new Windows execution verification for this source.

Last observed hosted source `e167bdd`,
[run `44204353445`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44204353445),
failed prepare with zero steps; test/desktop/release jobs were skipped. Local results
do not establish remote verification. Enable self-hosted mode only when both VMware
guest runners are ready. Never install a runner on the host.
