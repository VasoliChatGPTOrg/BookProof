# StudioWindow V17 workspace coverage

This matrix records the V17 workspaces as they are built in the native shell
([#429](https://github.com/VasoliChatGPTOrg/BookProof/issues/429)). The ribbons themselves still follow the
[V8.2 matrix](../ribbon-v8.2/command-coverage.md); a V17 ribbon is listed here once its own issue places it. The
[V17 reference](BookProof-v17.html) is a visual and interaction specification, not implementation evidence: a row is
**Implemented** only when the native command exists and a regression test exercises it.

## Workspace model

| Concern | Native owner | Status and issue |
| --- | --- | --- |
| Built-in workspace definitions: work mode, header ribbons, optional ribbons, first ribbon, starting arrangement | `Core/Workspace/Surfaces/WorkspaceCatalog` | Implemented, [#430](https://github.com/VasoliChatGPTOrg/BookProof/issues/430) |
| Per-workspace state: ribbon tab, layout kind, editing arrangement, panel and source-view preset | `WorkspaceState.Surfaces` | Implemented, #430 |
| Legacy migration: a project without a stored workspace opens in the workspace its work mode names | `WorkspaceCatalog.Active`, `WorkspaceState.Restore` | Implemented, #430 |
| Mode commands (`mode-edit`, `mode-compare`, layout commands) keep the workspace consistent with the work mode | `StudioWindow.SetWorkMode` | Implemented, #430 |
| Ribbon availability by workspace; optional ribbons open from More tabs | `StudioWindow.RibbonHeader` | Implemented, #430 |
| Custom workspace definitions and the visual ribbon editor | — | Missing, [#431](https://github.com/VasoliChatGPTOrg/BookProof/issues/431) |
| Versioned import and export of custom workspaces | — | Missing, [#432](https://github.com/VasoliChatGPTOrg/BookProof/issues/432) |

## Workspace commands

Every workspace command is in the shared registry and in Search Everywhere. A workspace that cannot open is listed
with its reason and does nothing when chosen. Opening a workspace changes no draft, history, selection or book byte.

| Workspace | Stable ID | Eligibility | Header ribbons (optional ribbons) | Dedicated surface |
| --- | --- | --- | --- | --- |
| Edit | `workspace-edit` | A revision is open | Home, Styles, Design, Insert, References, EPUB, Review, View | Implemented (editor) |
| Compare | `workspace-compare` | A book source is open; asks for the original when only the revision is | Home, Review, Compare, View (Styles, Design, Insert, References, EPUB) | Implemented (comparison); source selector [#433](https://github.com/VasoliChatGPTOrg/BookProof/issues/433) |
| Reading | `workspace-reading` | A revision is open | View | Reading arrangement of the editor; reflow surface and ribbons [#434](https://github.com/VasoliChatGPTOrg/BookProof/issues/434), [#441](https://github.com/VasoliChatGPTOrg/BookProof/issues/441) |
| Print / Typesetting | `workspace-print` | A revision is open | View | Editor; print ribbons and preview [#442](https://github.com/VasoliChatGPTOrg/BookProof/issues/442), [#446](https://github.com/VasoliChatGPTOrg/BookProof/issues/446) |
| Structure | `workspace-structure` | A revision is open | EPUB, View (Home, Insert, References, Review) | Validation arrangement of the editor |
| Review / Proofing | `workspace-review` | A revision is open | Review, View (Home, Styles, References, EPUB) | Proofreading arrangement of the editor |
| Publishing | `workspace-publishing` | A revision is open | EPUB, View (Review) | Editor |
| Styles / Typography | `workspace-styles` | A revision is open | Styles, Design, View (Home) | Editor |
| References / Research | `workspace-references` | A revision is open | References, View (Home, Insert) | Editor |
| Accessibility | `workspace-accessibility` | A revision is open | Review, EPUB, View | Validation arrangement of the editor |
| Automation | `workspace-automation` | A revision is open | View (EPUB) | Editor |
| Workspace Designer | `workspace-designer` | A revision is open | View | Editor; designer canvas #431 |

Contextual ribbons (Table, Image, Footnote, Link, Source) follow the selection in every workspace. The header picker
names the open workspace, lists the built-in ones above the layouts and marks the open one; Edit and Compare keep
showing their layout's name.

## Verification

| Evidence | Test |
| --- | --- |
| Catalog invariants, legacy migration and defensive restore | `CoreSuite.Workspaces` |
| Own ribbon tab and arrangement per workspace, draft and book bytes unchanged, picker, reopening a project | `GuiSuite.Workspaces` |
| Mode commands and workspaces stay consistent; unavailable workspaces explain why | `GuiSuite.Workspaces` |
