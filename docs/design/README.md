# BookProof mockup catalog and design direction

Updated: 2026-12-03. This is the design specification, not a claim that every
illustrated feature is implemented. Contemporary Word is the primary UX reference;
comparison draws on WinMerge, the workspace on Visual Studio/JetBrains, EPUB tools
on Calibre, and the discreet editor switch on Dreamweaver.

## Current visual reference

**Current GUI target: [V17 interactive reference](workspaces-v17/BookProof-v17.html)** ([pinned approved version](https://github.com/VasoliChatGPTOrg/BookProof/blob/bf3026459a90bdc63e598399462644942218919f/docs/design/workspaces-v17/BookProof-v17.html); standalone HTML/CSS/SVG/JS; download and open locally). Parent [#429](https://github.com/VasoliChatGPTOrg/BookProof/issues/429) tracks the next UI-first implementation and 42 initial individual follow-ups (#430–#471). The user approved V17 as the next implementation target, not as a final design. It preserves the V8.2 visual system and inherited ribbons, unifies Compare, introduces twelve task-oriented workspaces including a custom Workspace Designer, and specifies Reading/Annotations and Print/PDF conversion with live preview and searchable inspector. Read the parent and existing #411–#421/#427; V17 supersedes conflicting older requirements, but does not cancel existing functional tasks. Audit every new control/field against current native code, create and link missing independent implementation issues, and maintain the V17 command coverage matrix. The HTML is a specification, not production code or proof of working native engines/providers. The prototype's internal title may still say V16; the approved filename and Git blob SHA identify V17.

**Previous ribbon baseline: [V8.2 interactive reference](ribbon-v8.2/BookProof-v8.2.html)** (standalone HTML/CSS/SVG/JS; download and open locally). Parent [#354](https://github.com/VasoliChatGPTOrg/BookProof/issues/354) tracks the UI-first redesign and 44 individually specified initial follow-ups. V8.2 supersedes V7.1 for ribbon density, header workspace picker, local editor mode controls, contextual Compare, pane identity/divider controls, dockable workspace, galleries and References. The earlier document/session/preservation contracts remain binding. Zotero and other demo operations are UI specifications, not implementation evidence. Runner must create additional detailed issues for every uncovered missing command and maintain the V8.2 coverage matrix.

**Previous ribbon and chrome redesign:** [V7.1 interactive reference](ribbon-v7.1/BookProof-v7.1.html) (download and open locally; includes HTML, CSS, SVG and interaction logic). Tracked in [#239](https://github.com/VasoliChatGPTOrg/BookProof/issues/239). V7.1 supersedes earlier ribbon/header/appearance layouts, while retaining the established document/workspace contracts. All missing backend operations must be inventoried and individually tracked; the mockup is not implementation evidence. The [command coverage matrix](ribbon-v7.1/command-coverage.md) records the native owner, availability and tracked gaps for each placement.

The primary workspace is the single-book EPUB editor shown in M03 and M04.
Home opens first. M08 is a useful compact-ribbon visual reference, but its
separate contextual footer is superseded by the consolidated global status
bar requirement in [#216](https://github.com/VasoliChatGPTOrg/BookProof/issues/216).
The contextual Compare tab appears after explicitly entering comparison from the editor header, View, B menu or a comparison layout. It is the entry point for optional OCR proofing,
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
| M08 | [Contextual status line](mockups/08-compare-contextual-status.png) | Earlier compact-chrome reference; the local status/footer row is superseded by the single global status bar in #216. |

Images are static generated mockups. Text, counts, button states, artifacts, and
messages are not implementation evidence. In M05, diff styling is not a request
to write strike/underline tags into EPUB source. In M06, Verified against PDF
requires an explicit user decision, never an automatic assumption.

## Decisions from user feedback

1. Use restrained desktop chrome and a compact Word-style ribbon. Keep related
   icons/labels close instead of distributing them across the full width.
2. Do not permanently display the large Mode/Editor/Layout/Scope switchboard.
   Keep capabilities discoverable through context, menus, and shortcuts.
3. **Code/Split/Design and contextual source details move into the global bottom
   status bar**, driven by the active document/pane; remove the separate
   per-document footer line. Original/PDF controls remain appropriately read-only.
   This supersedes the older M08 local-status placement ([#216](https://github.com/VasoliChatGPTOrg/BookProof/issues/216)).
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
11. In the current follow-up, merge application/document identity, ribbon **tab
    names** and top-right command search/status into one compact title/tab row;
    ribbon commands remain on the next row. Remove the blank strip below the
    ribbon, drop the permanent theme-name status text, and place panel visibility
    toggle icons in View ([#216](https://github.com/VasoliChatGPTOrg/BookProof/issues/216)).
12. **Compact Home**: group Cut/Copy/Paste without excessive empty padding; move
    the duplicate Find action out of Home (keep Ctrl/Cmd+F document search distinct
    from top-row command search); widen the font selector to approximately
    190–220 px where the window permits ([#217](https://github.com/VasoliChatGPTOrg/BookProof/issues/217)).
13. Move the named-style gallery and editing commands into a dedicated **Styles**
    ribbon. Include apply/new/modify/duplicate/delete and a context-menu **Update
    Style to Match Selection**; Book Themes affect EPUB author styles and are
    distinct from Light/Dark/System app appearance. Direct formatting stays local
    until explicit style promotion ([#217](https://github.com/VasoliChatGPTOrg/BookProof/issues/217),
    [#218](https://github.com/VasoliChatGPTOrg/BookProof/issues/218),
    [#219](https://github.com/VasoliChatGPTOrg/BookProof/issues/219)).
14. Local direct-formatting classes belong to generated overrides separate from
    named-style rules; provide lazy local cleanup and opt-in conservative,
    consolidating or suggestive style optimization. Prefer visual `b`/`i` author
    markup without erasing distinct `strong`/`em` semantics ([#218](https://github.com/VasoliChatGPTOrg/BookProof/issues/218),
    [#220](https://github.com/VasoliChatGPTOrg/BookProof/issues/220)).

## Design assets

- [Icon source, SVG files, and Avalonia resources](../../src/BookProof.UI/Assets/Icons/README.md)
- Exact contact sheets at 16, 20 and 24 px: [light](icons/contact-sheet-light.svg),
  [dark](icons/contact-sheet-dark.svg), [high-contrast light](icons/contact-sheet-high-contrast-light.svg)
  and [high-contrast dark](icons/contact-sheet-high-contrast-dark.svg)
- [Generated icon style reference](icons/icon-style-reference.png)
- [Named style editing and CSS policy](../EDITING.md)

The PNG icon reference illustrates style, not a production sprite. Exact SVG/
Avalonia paths and every contact sheet come from one manifest. StudioWindow uses
these vector paths.

## Engine evaluations

- [Paged-layout engine evaluation for print output](PRINT-ENGINE-EVALUATION.md)
- [What the print engine can set, and its limits](PRINT-CAPABILITIES.md)
  ([#417](https://github.com/VasoliChatGPTOrg/BookProof/issues/417)): measured
  candidates, licence and maintenance facts, and the recommended engine for the
  print preview, PDF export and printer output; the owner makes the final choice.
- [Calibre EPUB→PDF parity matrix](CALIBRE-PARITY-427.md)
  ([#427](https://github.com/VasoliChatGPTOrg/BookProof/issues/427)): every Calibre 9.19
  conversion option with its default and source line, the print setting that covers it and its class.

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
