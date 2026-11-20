# BookProof mockup catalog and design direction

Updated: 2026-11-16. This is the design specification, not a claim that every
illustrated feature is implemented. Contemporary Word is the primary UX reference;
comparison draws on WinMerge, the workspace on Visual Studio/JetBrains, EPUB tools
on Calibre, and the discreet editor switch on Dreamweaver.

## Current visual reference

The primary workspace is the single-book EPUB editor shown in M03 and M04.
Home opens first. Keep the compact ribbon and contextual document controls from
M08 across workspaces. Compare is the entry point for optional OCR proofing,
including the two-source and three-source views shown below. EPUB validation,
language and editing commands are available while editing a book on its own.

![Current BookProof mockup with contextual document status](mockups/08-compare-contextual-status.png)

## Native implementation

[Current application captures](implementation/README.md) show the actual ribbon,
comparison workspace, named styles, and three-way PDF view alongside this design
specification. They are verification captures rather than additional generated
concepts.

Dark production equivalents now cover [Edit](implementation/dark-edit-design.png),
[Code/Design Split](implementation/dark-edit-split.png),
[Compare](implementation/dark-compare-design.png), and
[three-way PDF comparison](implementation/dark-three-way.png), including optional
[display-only PDF night colors](implementation/dark-three-way-night.png).
These show real controls, separate paper preferences and the current implementation;
they do not certify every pending theme/contrast requirement. The source syntax
palette and optional line overview now follow the application theme with verified
editor-token contrast; see [source themes](../EDITING.md).

## Mockup list

| ID | Image | Scope and status |
|---|---|---|
| M01 | [Initial Word direction](mockups/01-initial-word-direction.png) | Historical first concept, superseded by later iterations. |
| M02 | [Paginated visual comparison](mockups/02-visual-compare-pages.png) | Original/revision, changes, corrections, and Inspector. Functional reference; the crowded Mode/Editor/Layout/Scope row was rejected. |
| M03 | [Continuous whole-book WYSIWYG editing](mockups/03-edit-entire-epub-continuous.png) | Edit without comparison, continuous text across spine resources, rich formatting. Apply M08 command hierarchy. |
| M04 | [HTML and Design split editor](mockups/04-edit-code-design-split.png) | One document with linked source/editable Design, CSS/DOM, and validation. Apply M08 command hierarchy. |
| M05 | [HTML source comparison](mockups/05-code-compare-entire-epub.png) | Source differences across separate resources with explicit file boundaries. Apply M08 command hierarchy. |
| M06 | [Three-way comparison with PDF](mockups/06-three-way-pdf-compare.png) | Original PDF, original EPUB, and revised EPUB with independent zoom, anchors, and linked navigation. Apply M08 command hierarchy. |
| M07 | [Compact ribbon and editor](mockups/07-compare-compact-ribbon.png) | Intermediate revision without the switchboard/rulers; its top Code/Split/Design strip was subsequently moved. |
| M08 | [Contextual status line](mockups/08-compare-contextual-status.png) | **Current direction:** discreet Code/Split/Design below the text, scoped to the active document; no duplicated top row. |

Images are static generated mockups. Text, counts, button states, artifacts, and
messages are not implementation evidence. In M05, diff styling is not a request
to write strike/underline tags into EPUB source. In M06, Verified against PDF
requires an explicit user decision, never an automatic assumption.

## Decisions from user feedback

1. Use restrained desktop chrome and a compact Word-style ribbon. Keep related
   icons/labels close instead of distributing them across the full width.
2. Do not permanently display the large Mode/Editor/Layout/Scope switchboard.
   Keep capabilities discoverable through context, menus, and shortcuts.
3. **Code/Split/Design belongs in the local status line below document content**,
   above the bottom tool window. It affects the active EPUB source, not PDF, and
   is not repeated in the global status line.
4. Work mode, editor, pagination, and book scope are independent state axes, not
   four obligatory toolbar rows. Switching must preserve drafts and locations.
5. Hide rulers by default and expose them as an optional View preference.
6. Prioritize central text. Inspector, Changes, PDF, and Correction are dockable;
   Inspector can collapse in three-way mode to retain readable columns.
7. PDF is the read-only printed source. Original and revision have distinct roles;
   three-way comparison shows three full panes, not a PDF thumbnail or hidden tab.
8. **Light/Dark/System is required**; dark production equivalents are linked
   above. Theme floating windows and document surfaces; paper color may
   be a separate reading preference without changing exported EPUB CSS.
9. Icons share geometry and receive theme color through currentColor, native
   Avalonia stroke brushes, or masks. Do not maintain duplicate light/dark paths.
10. The new workspace is the actual application UI. The retired MainWindow and
    its styles are removed; incomplete actions are developed in this same UI.

## Design assets

- [Icon source, SVG files, and Avalonia resources](../../src/BookProof.App/Assets/Icons/README.md)
- Exact contact sheets at 16, 20 and 24 px: [light](icons/contact-sheet-light.svg),
  [dark](icons/contact-sheet-dark.svg), [high-contrast light](icons/contact-sheet-high-contrast-light.svg)
  and [high-contrast dark](icons/contact-sheet-high-contrast-dark.svg)
- [Generated icon style reference](icons/icon-style-reference.png)
- [Named style editing and CSS policy](../EDITING.md)

The PNG icon reference illustrates style, not a production sprite. Exact SVG/
Avalonia paths and every contact sheet come from one manifest. StudioWindow uses
these vector paths.

## Design epics

GitHub Issues holds the implementation tasks. Each task has a stable ID, an
area label and one parent epic. The epic checklists include completed tasks.
Each migrated task links to its original requirement and recorded evidence.
For new work, choose **Create sub-issue** on the relevant epic and add the
`design` label and its `area:` label so the task appears in the filtered lists.

| Epic | Areas |
|---|---|
| [EPUB editing and rendering](https://github.com/VasoliChatGPTOrg/BookProof/issues/185) | WYSIWYG, Code and Split, content editing, page flow, find and replace |
| [Book structure, validation and publishing](https://github.com/VasoliChatGPTOrg/BookProof/issues/187) | Spine and resources, validation, projects and EPUB export |
| [Editor workspace and navigation](https://github.com/VasoliChatGPTOrg/BookProof/issues/188) | Application shell, document locations, tabs and docking |
| [OCR comparison and PDF proofing](https://github.com/VasoliChatGPTOrg/BookProof/issues/189) | Comparison, PDF, synchronization and corrections |
| [Appearance, accessibility and performance](https://github.com/VasoliChatGPTOrg/BookProof/issues/191) | Themes, shared icons, accessibility, localization and performance |

P0 covers data integrity, workspace state and safe persistence. P1 covers primary
workflows, accessibility and themes. P2 covers advanced capabilities. Each area's
original priority and acceptance criteria are recorded on its issues.

[Open tasks](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign) · [Completed tasks](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aclosed+label%3Adesign) · [Original cross-workspace acceptance matrix](https://github.com/VasoliChatGPTOrg/BookProof/blob/17695619f97b0dedcdcf4965d6baa43cced50fe6/docs/design/FEATURES.md#delivery-order-and-acceptance-matrix)
