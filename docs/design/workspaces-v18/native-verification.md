# Native V18 comparison for #709

[Checks 2881](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847)
and [Applications](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52640788713)
passed at `3490db8941b9dc4dc826ddcaf4be4ead745b8b77`.
[Windows x64](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52640788713/artifacts/18194578319)
and [other builds](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-8204066379)
belong to that revision. Any later theme changes need their own comparison and approval.

## Workspace strip

The [native capture archive](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/artifacts/18188743184)
contains the English Avalonia.Headless control trees and matching PNGs. For each
`workspace-*-light-{normal,narrow}` pair the same header picker names the workspace
at 1440 and 1040 DIP. The table omits the common “Workspaces · ” prefix and the
outer Home and View tabs. The first task tab is selected. Compare with the
[V18 workspace list](interaction-review.md#bookproof-v18-interaction-review).
Accessibility retains two extra task tabs. Print calls Typesetting “Typography”.
The two tabs displaced at 1040 have passing More tabs and resize scenarios.

| Picker name | Task tabs at 1440 DIP | Under More tabs at 1040 DIP |
| --- | --- | --- |
| Edit | Format → Insert → Styles → Design → References → EPUB → Review | Review |
| Compare | Compare → Review → Format | — |
| Reading | Reading → Annotations | — |
| Print / Typesetting | Page Layout → Typography → Preparation → Book Matter → Print Output | Print Output |
| Structure | Structure → EPUB → Validation | — |
| Review / Proofing | Review → Validation → Format | — |
| Publishing | Publishing → EPUB → Validation | — |
| Styles / Typography | Styles → Design → Format | — |
| References / Research | References → Insert | — |
| Accessibility | Validation → Structure → Review → EPUB | — |
| Automation | Automation → Validation | — |
| Workspace Designer | Workspace | — |

## Ribbon groups

Compare the ordered `RibbonGroup.automationName` values with the
[V18 groups](interaction-review.md#ribbon-review-for-the-next-native-capture).
Use Light normal and narrow trees, plus Light wide (1920 DIP) for all 22 ordinary
tabs. Use workspace entries for Reading, Automation and Publishing at both
smaller widths and for Review at 1040. Review uses `ribbon-proofing` at the two
larger widths. The final five rows use `context-*` captures. Group order agrees
across these widths, including collapsed groups.

| V18 page | Native groups in order | Compared with V18 |
| --- | --- | --- |
| Home | Clipboard → Book → Workspace → Output → Help | Missing Assistant |
| Format | Font → Paragraph → Active style → Structure → Typography | Same |
| Insert | Content → Structure → Links | Same |
| Styles | Style gallery → Definitions → Library → Optimization | Same |
| Design | Book theme gallery → Colors → Restore → Theme definitions → Library | Same |
| References | Notes → Citations → Bibliography → Zotero → Navigation → Captions & index | Same |
| EPUB | Package → Structure → Source → Drafts → Validation | Same |
| Review | Proofing → Issues → Language → Dictionaries → Checks → Text cleanup | Same |
| Compare | Sources → Comparison → Line-by-line reading → Changes → Review → Batch | Extra groups |
| View | Document → Panels → Display → Appearance → Window | Same |
| Reading | Navigation → Chapters → Flow → Typography → Source pages → Dictionary | Same |
| Annotations | Text marks → Draw → Ink → Margins → Review marks | Same |
| Structure | Navigation → Chapters → Semantic structure | Same |
| Validation | Checks → Findings → Profiles | Same |
| Automation | Rules → Execution → History | Same |
| Publishing | Publication → Preflight → Export | Same |
| Workspace | Workspace → Configuration → Library | Same |
| Page Layout | Profile → Page setup → Binding → Columns → Preview → Settings | Same |
| Typesetting | Fonts → Alignment → Spacing → Text flow → CSS and styles → Preview | Wording |
| Preparation | Text → Heuristics → Structure → Transform → Review | Same |
| Book Matter | Cover → Contents and index → Running matter → Preview | Wording |
| Print Output | Preflight → Output range → Sheet and binding → Preview → Output | Wording |
| Table | Rows & columns → Cells → Table | Same |
| Image | Image → Layout | Same |
| Footnote | Footnote | Same |
| Link | Hyperlink | Same |
| Source | Editing → Navigation → View | Extra groups |

Twenty-one sequences match exactly. Three Print pages spell out “and” in place
of “&”. Compare keeps Sources and Line-by-line reading, and Source keeps View.
Retain access to those operations when reviewing their placement. Home lacks
the Assistant group and direct Saved searches and Workspaces buttons.
An installed provider, consent, denial, one-time access, command overrides and
hidden-book isolation remain unverified. The prototype cannot establish them.

## What ran

| Platform | First GUI job | Second | Third | Total |
| --- | --- | --- | --- | --- |
| Linux | [421](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162895129903) | [285](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162895130754) | [308](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162895130464) | 1,014 passed, 10 skipped |
| macOS | [403](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162895130363) | [290](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162895130793) | [321](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52613293847/job/162895130962) | 1,014 passed, 10 skipped |

The six TRX reports have zero failures. All skips concern the Kant corpus.
Both platforms passed the following checks.

- [Workspace matrix](../../../tests/BookProof.App.Tests/ShellChecks.WorkspaceMatrix.cs)
  with English, both Serbian scripts and Hebrew. The eight sizes include
  900 × 690, 1280 × 800 and 1680 × 960. Themes and scales rotate by workspace.
  Separate picker tests distinguish the active layout from the workspace.
- [Keyboard traversal](../../../tests/BookProof.App.Tests/ShellChecks.RibbonFocus.cs)
  across all 27 pages in Serbian Latin and Hebrew, including focus, names and
  reasons for unavailable commands. Gallery paging arrows have a 24 × 14 DIP
  exception to the 24 × 24 minimum. The adjacent button exposes the full list.
- [Whole-book tabs](../../../tests/BookProof.App.Tests/ReviewChecks.WholeBookComparison.cs)
  with keyboard switching, menus, closing, refusal to close the last tab,
  replacement with a pending draft and stale menu events.
- [Print editor visibility and divider restoration](../../../tests/BookProof.App.Tests/PrintChecks.PrintComparison.cs)
  and [page navigation, facing pages, fit and scaling](../../../tests/BookProof.App.Tests/PrintChecks.PrintPreview.cs).

All 448 manifest entries report zero clipped, unnamed interactive, overlapping
or empty controls. The eight `density-*` captures show a 24 DIP gain in visible
height for Edit and Print at both compact sizes when switching density within
this build. See the [separate historical comparison](interaction-review.md#native-compact-layout-measurements).

Group labels and geometry leave command-by-command selection retention, every
overflow menu, touch and large-text readability, native screen readers and
subjective visual approval open. Desktop GUI results alone cannot certify
mobile interaction or an assistant permission flow.
