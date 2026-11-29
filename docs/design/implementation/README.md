# Native application captures

## StudioWindow V7.1

These captures show the production Avalonia workspace with the sample EPUB. The [approved V7.1 reference](../ribbon-v7.1/BookProof-v7.1.html) defines the ribbon and appearance controls.

- **Home** · [Home light](ribbon-v7.1/home-light.png) · [Home dark](ribbon-v7.1/home-dark.png) · [Home graphite](ribbon-v7.1/home-graphite.png) · [Home warmlight](ribbon-v7.1/home-warmlight.png)
- **Menus and galleries** · [Application menu](ribbon-v7.1/application-menu.png) · [Styles expanded](ribbon-v7.1/styles-expanded.png) · [Design expanded](ribbon-v7.1/design-expanded.png) · [Book colors](ribbon-v7.1/book-colors.png) · [Appearance](ribbon-v7.1/appearance.png)
- **Dialogs** · [Style editor](ribbon-v7.1/style-editor.png) · [Design editor](ribbon-v7.1/design-editor.png) · [Reading settings](ribbon-v7.1/reading-settings.png)
- **Review and comparison** · [Review](ribbon-v7.1/review.png) · [Compare two way](ribbon-v7.1/compare-two-way.png) · [Compare three way](ribbon-v7.1/compare-three-way.png)

## Earlier workspace captures

These images were rendered from the actual Avalonia workspace using Avalonia
Headless with Skia and the repository's sample book. Original captures date from
14 November 2026; the dark workspace set was refreshed on 16 November 2026. They
document the implementation and do not replace [M08](../mockups/08-compare-contextual-status.png)
as the design reference. Native OS window decorations are not part of these
captures. Unimplemented commands remain tracked in [open design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign).

| View | Capture |
|---|---|
| Shared themed style-dialog chrome/error with independent author-color paper and CSS | [Light palette](shared-style-palette-light.png) · [Dark palette](shared-style-palette-dark.png) |
| Explicit element/file language, inheritance, BCP 47 validation and Serbian script presets | [Element language](element-language.png) |
| Resource-local wrap, indentation, folding, guides and matching with reachable Apply/Cancel | [Source preferences](source-preferences.png) |
| Native folding, wrapped source, indentation guides and matching tag outlines | [Light source options](source-options-theme-light.png) · [Dark source options](source-options-theme-dark.png) |
| Dark Home/Edit with semantic style selection and separate dark reading paper | [Dark Edit](dark-edit-design.png) |
| Dark production Code/Design workspace, readable syntax, optional overview and contextual switch | [Dark Split](dark-edit-split.png) |
| Dark comparison, original/revision diff, correction and Inspector | [Dark Compare](dark-compare-design.png) |
| Three full sources with original PDF scan colors | [Dark three-way](dark-three-way.png) |
| Same three-source workspace with independent display-only PDF night colors | [Dark three-way, night PDF](dark-three-way-night.png) |
| View-only paper size, margins, reflow and zoom with reset | [Document view preferences](document-view-preferences.png) |
| Original/revision comparison and compact task ribbon | [Compare](compare.png) |
| Home ribbon, semantic style gallery, selected paragraph, and Inspector | [Home and styles](home-styles.png) |
| Word-style modification with simultaneous visual and clean CSS previews | [Modify style](modify-style.png) |
| Distinct printed EPUB label and independent physical PDF index in the global status | [Source numbering](source-position-numbering.png) |
| Explicit coordinate-backed, source-bound scan annotation without automatic verification | [PDF reference rectangle](pdf-reference-rectangle.png) |
| Original PDF, original text, and revised EPUB | [Three-way comparison](three-way.png) |
| Dark application chrome with original book colors on light paper | [Dark UI, light paper](dark-light-paper.png) |
| Dark application chrome with a separate dark reading surface | [Dark UI, dark paper](dark-dark-paper.png) |
| Explicitly enabled, text-aligned CSS-pixel ruler | [Optional ruler](optional-ruler.png) |
| Persistent, accessible export failure and Retry action | [File command error](file-command-error.png) |
| Linked source/Design with a persisted, keyboard-resizable divider | [Linked Split](linked-split.png) |
| Keyboard/mouse source dividers and explicit Inspector collapse with a retained Code draft | [Resizable source columns](resizable-three-source-columns.png) |
| Three full sources at the 980-pixel minimum width | [Narrow three-way workspace](narrow-three-way.png) |
| Complete grouped resources and safe binary metadata inspection | [Book explorer](resource-explorer.png) |
| Last committed validation with an explicitly unvalidated draft | [Pending draft validation](validation-pending-draft.png) |
| Bidirectional Code/Design selection, source navigation and element inspection | [Linked element selection](linked-element-selection.png) |
| Cross-file selected change, exact selections, margin markers and Inspector context | [Selected change navigation](selected-change-navigation.png) |
| Explicit marker selection, editable calibration anchors and effective mapping provenance | [PDF calibration](pdf-anchor-manager.png) |
| Manual/Locked synchronization and any two/three source group | [Sync options](synchronization-options.png) |
| Independent PDF/book zoom and restored three-source reading state | [View continuity](three-source-view-continuity.png) |
| Explicit Find target, readable results and exact source selection | [Find source scopes](find-source-scopes.png) |

The earlier workspace specification is [M08](../mockups/08-compare-contextual-status.png);
behavior and remaining work are recorded in [design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+label%3Aepic).
