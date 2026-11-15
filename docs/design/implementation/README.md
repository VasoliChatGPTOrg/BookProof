# Native application captures

These images were rendered from the actual Avalonia workspace on 14 November
2026 using Avalonia Headless with Skia and the repository's sample book. They
document the implementation and do not replace [M08](../mockups/08-compare-contextual-status.png)
as the design reference. Native OS window decorations are not part of these
captures. Unimplemented commands remain tracked in [the backlog](../FEATURES.md).

| View | Capture |
|---|---|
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

The ribbon has a consistent height across tasks. Its selected tab has a visible
underline above the command surface. Save and Export remain available outside the
selected tab. Side panels align with source headers, and paper centers in the
available document viewport. Code/Split/Design stays in the local status line.
Edit mode opens Home and Book, hides Correction and comparison decorations, and
keeps validation scoped to issues in the committed revision. Compare restores
Changes and Correction without discarding drafts.

See [the style policy](../STYLES.md) for CSS generation and current renderer
limitations, and [verification](../../../VALIDATION.md) for test evidence.

View → Theme → Dark document paper changes the reading surface independently of
Light/Dark/System application appearance. Light paper retains book colors; dark
paper uses readable view-only ink and suppresses ordinary book highlights. Diff
decorations remain visible. The EPUB's CSS/colors and the original PDF bytes do
not change. The global appearance label reports the actual current app theme.

The ruler is hidden by default. View → Presentation → Ruler enables it for
Design or the Design half of Split; Code and PDF remain independent. The ruler
measures CSS pixels in the rendered view, not physical print centimeters, and
its preference is saved with the project. It never adds markup to the EPUB.

Save and Export retain their outline/primary hierarchy and remain outside the
selected ribbon task. Missing inputs, invalid drafts, busy writes and committed
export validation errors have explicit disabled states. A failed operation shows
a themed Retry action with the actual error in accessible help; view changes do
not erase it. Successful retries restore the usual action name.

Split uses the same source buffer for Code and editable Design. Its divider can
be dragged or focused and resized with Left/Right arrows. Home or double-click
balances both halves; the per-document ratio is stored in the project. Resizing
does not recreate the editor or discard its selection/draft, and original sources
remain read-only in both halves.

At narrower widths secondary panels auto-hide to preserve readable document
columns. Existing Panels menus and command search reveal them; Automatic panel
layout returns to automatic visibility. Resizing retains the live editor objects,
source selections/drafts and prior sidebar widths. The minimum-width capture
shows three full sources with both secondary sidebars automatically collapsed.

Book includes all resources, manifest-aware media types, spine order, auxiliary
content, headings and IDs. Original roles are explicit. Selecting a binary asset
shows read-only metadata in Inspector while retaining the active editor/draft;
preview and replacement remain separate backlog work. Text resources open in the
appropriate read-only source view, and decoding failures preserve the prior view.
