# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 131 of 191 completed; 60 remain; next mandatory checkpoint 141 |
| Verified source | Book-pane ownership and clarified C# style, in this checkpoint's source commit |
| Compiler | SDK 11.0.100/C# 15; app/test runtime net10.0; nullable enabled; warnings are errors |
| Release build | Zero warnings/errors |
| Tests | 132 Core, 227 native GUI, 4 packaging, 16 CI policy/measurement/style checks passed |
| Other checks | Formatter, nullable-error compiler probe, runner manifest/parser, actionlint, icons, generated checklist and 496 local Markdown links passed |
| Remote CI | Prepare fails before its first step; no remote verification after `437b68e` |
| Active phase | Technical-debt cleanup; 0/10 new features |

[Architecture review](../ARCHITECTURE-REVIEW.md) records implemented boundaries,
measurements and open limits. [Runner/new-chat handoff](../RUNNER-HANDOFF.md)
contains continuation rules and verification commands. Historical cleanup and
separate test-only work remain in [cleanup measurements](../CLEANUP.md).

This round starts from `89c96d9`. DocumentViews and BookPaneViews own per-book
editors, Design anchors/revisions, scroll surfaces, cached models and resource
retirement. Partial rebuilds preserve the peer; failed construction and unattached
controls release resources. Retired Code/Design events cannot replace current drafts.
Source folding/matching uses LatestOperation and a theme host/update callback,
independent of StudioWindow. Completion shares structural phrasing classification;
PDF and editor limits/timeouts have names and retain their previous values.

The clarified policy is applied throughout: inline plain auto properties, empty
`()`/`[]`, attached `!`, spaced lambda/expression arrows and unspaced pointer arrows.
The root .editorconfig supplies Visual Studio/Rider settings; the formatter and
regressions cover exceptions and preserved literals/comments. Directory.Build.props
enables nullable analysis and warnings as errors for application, tests and tools.
A separate build importing the shared props rejects an intentional nullable
dereference as error CS8602; no suppression is used to satisfy the policy.

Application size: **163,373 syntax tokens**, down 71 (0.04%) this round; **22,634
nonblank lines**, down 750 largely through auto-property layout. The original
`9c505b3` had 162,485 tokens: current growth is 0.55%, so the 20% reduction remains
unmet. Descriptive names and formatting receive no token-size penalty or credit.
The 95th-percentile density is 24 tokens/code line; 228 lines exceed 40 tokens
(originally 46 and 769). Rendering/workflow and mutation-boundary debt remains open.

Logs: `/workspace/work/bookproof-implementation/views-strict-build.log`,
`views-{core,gui,ci,packaging}.log`, `views-style-check.log` and syntax/size JSON reports.
All four new resource-retirement/source-analysis cases pass. Supporting checks
retain 92 icons and all 191 feature IDs; no feature ID is completed by cleanup.

Most recently observed hosted source: `170b57b`, run `44089260443`; prepare failed
with zero steps and test/desktop/release jobs skipped. Local results do not establish
remote verification. Enable self-hosted mode only when both VMware guest runners
are ready. Never install a runner on the host.
