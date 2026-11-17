# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 131 of 191 completed; 60 remain; next mandatory checkpoint 141 |
| Verified source | `d76ec3f`: immutable resources and focused text projection |
| Compiler | SDK 11.0.100/C# 15; app/test runtime net10.0; nullable enabled; warnings are errors |
| Release build | Zero warnings/errors |
| Tests | 135 Core, 227 native GUI, 4 packaging, 17 CI policy/measurement/style checks passed |
| Other checks | Formatter, nullable-error compiler probe, runner manifest/parser, actionlint, icons, generated checklist and 496 local Markdown links passed |
| Remote CI | Prepare fails before its first step; no remote verification after `437b68e` |
| Active phase | Technical-debt cleanup; 0/10 new features |

[Architecture review](../ARCHITECTURE-REVIEW.md) records implemented boundaries,
measurements and open limits. [Runner/new-chat handoff](../RUNNER-HANDOFF.md)
contains continuation rules and verification commands. Historical cleanup and
separate test-only work remain in [cleanup measurements](../CLEANUP.md).

This round starts from `ae92b36`. ResourceMap exposes immutable bytes and persistent
map snapshots. Actual replacement changes the revision; equivalent writes preserve
the version. Navigation/search inputs stay frozen, and history shares unchanged
storage across text/style edits and Undo without SnapshotAssets copying.
TextProjection.Build delegates to separate main-text, note-ordering, traversal,
visibility and annotation methods (13–30 lines, with two smaller annotation helpers).
Notes-only mode captures main page/reference positions without tokenizing main text.
Per-document CSS attachment removes a temporary Book and artificial async wrapper.
Four common UI global imports replace 187 repeated directives; two native-editor
uses retain explicit aliases. All implementation files remain in the size scope.

The clarified policy is applied throughout: inline plain auto properties, empty
`()`/`[]`, attached `!`, spaced lambda/expression arrows and unspaced pointer arrows.
Short array/collection initializers may remain inline; comments and nested forms
retain expanded layout. Prefer target-typed collection expressions where clear.
The root .editorconfig supplies Visual Studio/Rider settings; the formatter and
regressions cover exceptions and preserved literals/comments. Directory.Build.props
enables nullable analysis and warnings as errors for application, tests and tools.
A separate build importing the shared props rejects an intentional nullable
dereference as error CS8602; no suppression is used to satisfy the policy.

Application size: **162,598 syntax tokens**, down 775 (0.47%) this round; **22,043
nonblank lines**, down 591 through shared imports and compact collection layout. Original
`9c505b3`: 162,485 tokens; current growth is 0.07%, so the 20% target remains unmet.
Descriptive names and layout receive no token-size penalty or credit. Density:
95th percentile 25 tokens/code line; 227 lines above 40 (originally 46 and 769).
Rendering/workflow coupling, long loaders, DOM/byte-provenance and DTO mutation
boundaries remain open. Resource bytes/maps are now immutable.

Logs: `/workspace/work/bookproof-implementation/immutable-final-build.log`,
`immutable-{core,gui,ci,packaging}.log`, `immutable-style-check.log` and size JSON.
`projection-differential.log`: 624 cases against `ae92b36` match text, tokens,
styled segments, blocks, pages, reference maps and annotations. The committed case
covers all 24 option/scope combinations; resource tests cover frozen read paths,
version invalidation and shared retention through text/style edits and Undo.
Supporting checks retain 92 icons and all 191 feature IDs; cleanup completes no feature ID.

Hosted source `d76ec3f`, [run `44147893220`](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44147893220): prepare failed
with zero steps and test/desktop/release jobs skipped. Local results do not establish
remote verification. Enable self-hosted mode only when both VMware guest runners
are ready. Never install a runner on the host.
