# StudioWindow V7.1 command coverage

The native shell exposes 459 recorded placements and aliases across 363 distinct command or interaction IDs. Parameterized IDs describe a family of real values. Counts include direct native interactions such as gallery paging and window controls.

| Implemented | Partial | Missing | Unique follow-up issues |
| ---: | ---: | ---: | ---: |
| 363 | 0 | 0 | 0 |

A partial operation has working UI or a supported subset and a tracked remaining backend. At an eligible location, the shared feature notice names the operation and issue. Read-only, selection and availability checks use the command router. The release and native verification record is maintained on [#239](https://github.com/VasoliChatGPTOrg/BookProof/issues/239). The layout reference is the [offline V7.1 prototype](BookProof-v7.1.html).

## Header

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Window and keyboard / Move window / native caption double-click | `window-drag` | Window open | `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Minimize window | `window-minimize` | Window open | `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Maximize / restore window | `window-maximize` | Window open | `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Close window | `window-close` | Window open | `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Open hidden tabs | `header-tabs-overflow` | Window open | `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Collapse or pin ribbon / Ctrl or Cmd + F1 | `collapse-ribbon` | Window open | `PanelLayoutCommands`, `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Open collapsed page temporarily / Escape / outside click | `ribbon-peek` | Window open | `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / B / Alt+F | `application-menu` | Window open | `QuickAccessMenu` | Implemented |
| Window and keyboard / Undo | `undo` | Available draft or project undo step | `DraftCommands` | Implemented |
| Window and keyboard / Redo | `redo` | Available draft or project redo step | `DraftCommands` | Implemented |
| Window and keyboard / Save project | `save` | Window open | `ProjectFileCommands`, `StudioWindow.RibbonHeader` | Implemented |
| Window and keyboard / Command search / Ctrl or Cmd + K | `command-search` | Window open | `SearchEverywhereWorkflow` | Implemented |
| Window and keyboard / Search everywhere / double Shift | `search-everywhere` | Window open | `SearchEverywhereWorkflow` | Implemented |
| Tabs / Home | `tab:home` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / Styles | `tab:styles` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / Design | `tab:design` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / Insert | `tab:insert` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / EPUB | `tab:epub` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / Review | `tab:review` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / Compare | `tab:compare` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / View | `tab:view` | Window open | `StudioWindow.Ribbon` | Implemented |
| Tabs / Table | `tab:table` | Active document object or code editor | `StudioWindow.Ribbon` | Implemented |
| Tabs / Image | `tab:image` | Active document object or code editor | `StudioWindow.Ribbon` | Implemented |
| Tabs / Footnote | `tab:footnote` | Active document object or code editor | `StudioWindow.Ribbon` | Implemented |
| Tabs / Link | `tab:link` | Active document object or code editor | `StudioWindow.Ribbon` | Implemented |
| Tabs / Source | `tab:source` | Active document object or code editor | `StudioWindow.Ribbon` | Implemented |

## B menu

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Project and sources / New project | `new-project` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Open project | `open-project` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Close project | `close-project` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Open EPUB / replace current EPUB | `open-revision` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Attach or replace original OCR | `open-original` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Attach or replace scanned PDF | `open-pdf` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Save project | `save` | Window open | `ProjectFileCommands`, `StudioWindow.RibbonHeader` | Implemented |
| Project and sources / Save project as | `save-project-as` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Revert from saved project | `revert-project` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Export EPUB | `export` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Project properties | `project-properties` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Settings submenu | `settings` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Recent project by path | `recent:{kind}:{path}` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Project and sources / Recent original, revision or PDF by role and path | `recent:{kind}:{path}` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Settings / Choose interface language | `interface-language` | Window open | `AppearanceCommands`, `InterfaceLanguageDialog` | Implemented (#521) |
| Settings / Follow system language | `interface-language-system` | Window open | `StudioWindow.CommandMenus` | Implemented |
| Settings / English | `interface-language-english` | Window open | `StudioWindow.CommandMenus` | Implemented |
| Settings / Serbian Latin | `interface-language-serbian` | Window open | `StudioWindow.CommandMenus` | Implemented |
| Settings / Serbian Cyrillic | `interface-language-serbian-cyrillic` | Window open | `StudioWindow.CommandMenus` | Implemented (#521) |
| Settings / Document presentation defaults | `document-view-preferences` | Window open | `StudioWindow.CommandMenus`, `DocumentViewCommands` | Implemented |
| Settings / Source editor and Split settings | `source-view-preferences` | Window open | `StudioWindow.CommandMenus`, `DocumentViewCommands` | Implemented |

## Home

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Clipboard / Paste | `paste` | Editable revision selection or block, as required by the command | `StudioWindow.Paste` | Implemented |
| Clipboard / Paste options / Paste | `paste` | Editable revision selection or block, as required by the command | `StudioWindow.Paste` | Implemented |
| Clipboard / Paste options / Paste as plain text | `paste-plain` | Editable revision selection or block, as required by the command | `StudioWindow.Paste` | Implemented |
| Clipboard / Paste options / Paste special… | `paste` | Editable revision selection or block, as required by the command | `StudioWindow.Paste` | Implemented |
| Clipboard / Cut | `cut` | Editable revision selection or block, as required by the command | `StudioWindow.ClipboardCommands` | Implemented |
| Clipboard / Copy | `copy` | Editable revision selection or block, as required by the command | `StudioWindow.ClipboardCommands` | Implemented |
| Clipboard / Format painter | `copy-formatting` | Editable revision selection or block, as required by the command | `StudioWindow.CharacterFormatting` | Implemented |
| Clipboard / Format painter | `apply-formatting` | Editable revision selection or block, as required by the command | `StudioWindow.CharacterFormatting` | Implemented |
| Font / Font family | `font-family:{family}` | Editable revision selection or block, as required by the command | `StudioWindow.Fonts` | Implemented |
| Font / Font size | `font-size:{size}` | Editable revision selection or block, as required by the command | `StudioWindow.Fonts` | Implemented |
| Font / Bold | `bold` | Editable revision selection or block, as required by the command | `StudioWindow.InlineFormatting` | Implemented |
| Font / Italic | `italic` | Editable revision selection or block, as required by the command | `StudioWindow.InlineFormatting` | Implemented |
| Font / Underline | `underline` | Editable revision selection or block, as required by the command | `StudioWindow.InlineFormatting` | Implemented |
| Font / Strikethrough | `strikethrough` | Editable revision selection or block, as required by the command | `StudioWindow.InlineFormatting` | Implemented |
| Font / Superscript | `script-super` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#240](https://github.com/VasoliChatGPTOrg/BookProof/issues/240) |
| Font / Subscript | `script-sub` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#241](https://github.com/VasoliChatGPTOrg/BookProof/issues/241) |
| Font / Text color / Default | `color-default` | Editable revision selection or block, as required by the command | `StudioWindow.FormatCommands` | Implemented |
| Font / Text color / Black | `text-color:#000000` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Font / Text color / Red | `text-color:#ff0000` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Font / Text color / Custom… | `custom-text-color` | Editable revision selection or block, as required by the command | `StudioWindow.FormatCommands` | Implemented |
| Font / Highlight / None | `highlight:transparent` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Font / Highlight / Yellow | `highlight:#fff59d` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Font / Highlight / Custom… | `custom-highlight` | Editable revision selection or block, as required by the command | `StudioWindow.FormatCommands` | Implemented |
| Paragraph / Align left | `align-left` | Editable revision selection or block, as required by the command | `StudioWindow.ParagraphCommands` | Implemented |
| Paragraph / Center | `align-center` | Editable revision selection or block, as required by the command | `StudioWindow.ParagraphCommands` | Implemented |
| Paragraph / Align right | `align-right` | Editable revision selection or block, as required by the command | `StudioWindow.FormatCommands` | Implemented |
| Paragraph / Justify | `justify` | Editable revision selection or block, as required by the command | `StudioWindow.ParagraphCommands` | Implemented |
| Paragraph / Line spacing / 1.0 | `line-spacing:1` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Paragraph / Line spacing / 1.15 | `line-spacing:1.15` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Paragraph / Line spacing / 1.5 | `line-spacing:1.5` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Paragraph / Line spacing / 2.0 | `line-spacing:2` | Editable revision selection or block, as required by the command | `StudioWindow.CommandMenus` | Implemented |
| Paragraph / Bulleted list | `list` | Editable revision selection or block, as required by the command | `StudioWindow.ListEditing` | Implemented |
| Paragraph / Numbered list | `ordered-list` | Editable revision selection or block, as required by the command | `StudioWindow.ListEditing` | Implemented |
| Paragraph / Decrease indent | `outdent-list` | Editable revision selection or block, as required by the command | `StudioWindow.ListEditing` | Implemented |
| Paragraph / Increase indent | `indent-list` | Editable revision selection or block, as required by the command | `StudioWindow.ListEditing` | Implemented |
| Paragraph / Paragraph spacing / Before… | `paragraph-properties` | Editable revision selection or block, as required by the command | `StudioWindow.DirectParagraphFormatting` | Implemented |
| Paragraph / Paragraph spacing / After… | `paragraph-properties` | Editable revision selection or block, as required by the command | `StudioWindow.DirectParagraphFormatting` | Implemented |
| Structure / Block element | `paragraph-tag:{tag}` | Editable revision selection or block, as required by the command | `StudioWindow.ParagraphCommands` | Implemented |
| Structure / Block properties | `element-attributes` | Editable revision selection or block, as required by the command | `SourceAttributeEditor` | Implemented |
| Active style / Active style | `select-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Active style / Update from selection | `update-style-from-selection` | Editable revision selection or block, as required by the command | `StudioWindow.StylePromotion` | Implemented |
| Active style / Create style | `style-from-selection` | Revision | `StudioWindow.StyleManagement` | Implemented [#247](https://github.com/VasoliChatGPTOrg/BookProof/issues/247) |
| Active style / Clear formatting | `clear-formatting` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Typography / Change case / Sentence case | `case-sentence` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#242](https://github.com/VasoliChatGPTOrg/BookProof/issues/242) |
| Typography / Open case preview | `change-case` | Selected editable text | `StudioWindow.Typography` | Implemented [#242](https://github.com/VasoliChatGPTOrg/BookProof/issues/242) |
| Typography / Change case / lowercase | `case-lower` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#242](https://github.com/VasoliChatGPTOrg/BookProof/issues/242) |
| Typography / Change case / UPPERCASE | `case-upper` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#242](https://github.com/VasoliChatGPTOrg/BookProof/issues/242) |
| Typography / Quotes | `typography` | Editable revision selection or block, as required by the command | `StudioWindow.Typography` | Implemented |
| Typography / Dash | `insert-dash` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#243](https://github.com/VasoliChatGPTOrg/BookProof/issues/243) |
| Typography / Ligatures | `expand-ligatures` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#244](https://github.com/VasoliChatGPTOrg/BookProof/issues/244) |
| Typography / Special character | `insert-symbol` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#245](https://github.com/VasoliChatGPTOrg/BookProof/issues/245) |

## Styles

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Style gallery / Previous gallery items | `gallery-previous` | Catalog visible | `RibbonGallery` | Implemented |
| Style gallery / Next gallery items | `gallery-next` | Catalog visible | `RibbonGallery` | Implemented |
| Style gallery / Expand gallery | `style-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Style gallery / Hover / focus preview | `style-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Style gallery / Apply selection | `style-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Definitions / New style | `new-style` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Definitions / Modify | `modify-style` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Definitions / Duplicate | `duplicate-style` | Revision catalog / selected block for apply | `StudioWindow.Styles` | Implemented |
| Definitions / Rename | `rename-style` | Revision | `StudioWindow.StyleManagement` | Implemented [#246](https://github.com/VasoliChatGPTOrg/BookProof/issues/246) |
| Definitions / Update from selection | `update-style-from-selection` | Revision catalog / selected block for apply | `StudioWindow.StylePromotion` | Implemented |
| Definitions / Create from selection | `style-from-selection` | Revision | `StudioWindow.StyleManagement` | Implemented [#247](https://github.com/VasoliChatGPTOrg/BookProof/issues/247) |
| Definitions / Find instances | `find-style-instances` | Revision | `StudioWindow.StyleManagement` | Implemented [#248](https://github.com/VasoliChatGPTOrg/BookProof/issues/248) |
| Definitions / Delete | `delete-style` | Revision catalog / selected block for apply | `StudioWindow.Styles` | Implemented |
| Optimization / Optimize styles | `optimize-styles` | Revision catalog / selected block for apply | `StudioWindow.StyleOptimization` | Implemented |
| Optimization / Merge similar | `merge-styles` | Revision | `StudioWindow.StyleManagement` | Implemented [#249](https://github.com/VasoliChatGPTOrg/BookProof/issues/249) |
| Optimization / Replace | `replace-style` | Revision | `StudioWindow.StyleManagement` | Implemented [#250](https://github.com/VasoliChatGPTOrg/BookProof/issues/250) |
| Optimization / Remove unused | `remove-unused-styles` | Revision | `StudioWindow.StyleManagement` | Implemented [#251](https://github.com/VasoliChatGPTOrg/BookProof/issues/251) |
| Optimization / Style usage | `style-usage` | Revision | `StudioWindow.StyleManagement` | Implemented [#252](https://github.com/VasoliChatGPTOrg/BookProof/issues/252) |
| Library / Import | `import-styles` | Revision | `StudioWindow.StyleManagement` | Implemented [#253](https://github.com/VasoliChatGPTOrg/BookProof/issues/253) |
| Library / Export | `export-styles` | Revision | `StudioWindow.StyleManagement` | Implemented [#254](https://github.com/VasoliChatGPTOrg/BookProof/issues/254) |
| Gallery navigation / Previous page of styles | `gallery-previous` | Catalog visible | `RibbonGallery` | Implemented |
| Gallery navigation / Next page of styles | `gallery-next` | Catalog visible | `RibbonGallery` | Implemented |
| Gallery navigation / Expand / Escape / outside dismiss | `style-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Expanded gallery and context menu / Hover or keyboard focus / restore on exit | `preview-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Apply gallery card | `select-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Modify selected definition | `modify-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Duplicate this definition | `duplicate-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Rename this definition | `rename-style` | Revision | `StudioWindow.StyleManagement` | Implemented [#246](https://github.com/VasoliChatGPTOrg/BookProof/issues/246) |
| Expanded gallery and context menu / Delete this definition | `delete-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Update this definition from selection | `update-style:{id}` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Create a style | `new-style` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Manage styles | `modify-style` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |
| Expanded gallery and context menu / Clear direct formatting | `clear-formatting` | Selected revision style or editable revision block | `StudioWindow.Styles / StudioWindow.StyleManagement` | Implemented |

## Design

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Book theme gallery / Previous gallery items | `gallery-previous` | Catalog visible | `RibbonGallery` | Implemented |
| Book theme gallery / Next gallery items | `gallery-next` | Catalog visible | `RibbonGallery` | Implemented |
| Book theme gallery / Expand gallery | `design-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Book theme gallery / Hover / focus preview | `design-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Book theme gallery / Apply selection | `design-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Colors / Colors — book color scheme | `book-colors` | Revision | `BookThemes.Change` | Implemented [#255](https://github.com/VasoliChatGPTOrg/BookProof/issues/255) |
| Colors / Customize colors | `edit-book-palette` | Revision EPUB | `StudioWindow.Galleries / BookPaletteDialog` | Implemented |
| Colors / Use design colors | `use-design-colors` | Revision | `BookThemes.Change` | Implemented [#257](https://github.com/VasoliChatGPTOrg/BookProof/issues/257) |
| Apply / Apply theme | `apply-book-design` | Revision EPUB / editable definition | `StudioWindow.DesignGallery` | Implemented |
| Apply / Preview | `preview-book-design` | Revision EPUB / editable definition | `StudioWindow.DesignGallery` | Implemented |
| Apply / Restore original | `restore-book-design` | Revision | `BookThemes.Change` | Implemented [#258](https://github.com/VasoliChatGPTOrg/BookProof/issues/258) |
| Theme definitions / New theme | `new-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Theme definitions / Edit theme | `edit-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Theme definitions / Duplicate | `duplicate-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Theme definitions / Rename | `rename-book-design` | Revision | `BookThemes.Change` | Implemented [#259](https://github.com/VasoliChatGPTOrg/BookProof/issues/259) |
| Theme definitions / Delete | `delete-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Theme definitions / Theme properties | `book-themes` | Revision EPUB / editable definition | `StudioWindow.StyleManagement` | Implemented |
| Library / Import theme | `import-book-design` | Revision | `BookThemes.Change` | Implemented [#260](https://github.com/VasoliChatGPTOrg/BookProof/issues/260) |
| Library / Export theme | `export-book-design` | Revision | `BookThemes.Change` | Implemented [#261](https://github.com/VasoliChatGPTOrg/BookProof/issues/261) |
| Gallery navigation / Previous page of design | `gallery-previous` | Catalog visible | `RibbonGallery` | Implemented |
| Gallery navigation / Next page of design | `gallery-next` | Catalog visible | `RibbonGallery` | Implemented |
| Gallery navigation / Expand / Escape / outside dismiss | `design-gallery` | Catalog visible | `RibbonGallery` | Implemented |
| Gallery and context menu / Focus or hover page specimen / restore on exit | `preview-design:{id}` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Gallery and context menu / Apply selected design | `apply-design:{id}` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Gallery and context menu / Create book design | `new-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Gallery and context menu / Edit candidate definition | `edit-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Gallery and context menu / Duplicate definition | `duplicate-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Gallery and context menu / Rename definition | `rename-book-design` | Revision | `BookThemes.Change` | Implemented [#259](https://github.com/VasoliChatGPTOrg/BookProof/issues/259) |
| Gallery and context menu / Delete custom definition | `delete-book-design` | Revision EPUB / candidate definition | `StudioWindow.DesignGallery` | Implemented |
| Gallery and context menu / Browse for themes | `import-book-design` | Revision | `BookThemes.Change` | Implemented [#260](https://github.com/VasoliChatGPTOrg/BookProof/issues/260) |
| Gallery and context menu / Save current design as theme | `export-book-design` | Revision | `BookThemes.Change` | Implemented [#261](https://github.com/VasoliChatGPTOrg/BookProof/issues/261) |
| Colors / Hover preview or leave | `preview-palette:{name}` | Revision EPUB | `StudioWindow.Galleries / BookPaletteDialog` | Implemented |
| Colors / Choose Office, Classic ink, Slate, Forest, Burgundy, Monochrome, Ocean or Sandstone | `book-colors` | Revision | `BookThemes.Change` | Implemented [#255](https://github.com/VasoliChatGPTOrg/BookProof/issues/255) |
| Colors / Customize paper, body, headings, accent and links | `edit-book-palette` | Revision EPUB | `StudioWindow.Galleries / BookPaletteDialog` | Implemented |
| Colors / Confirm validated custom palette | `custom-book-colors` | Revision | `BookThemes.Change` | Implemented [#256](https://github.com/VasoliChatGPTOrg/BookProof/issues/256) |
| Colors / Use design colors | `use-design-colors` | Revision | `BookThemes.Change` | Implemented [#257](https://github.com/VasoliChatGPTOrg/BookProof/issues/257) |

## Insert

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Content / Image | `insert-image` | Editable revision at a valid caret | `StudioWindow.ImageEditing` | Implemented |
| Content / Table | `insert-table` | Editable revision at a valid caret | `StudioWindow.TableEditing` | Implemented |
| Content / Table options / Insert table… | `insert-table` | Editable revision at a valid caret | `StudioWindow.TableEditing` | Implemented |
| Content / Table options / From clipboard | `table-from-clipboard` | Editable | `StudioWindow.TableEditing` | Implemented [#262](https://github.com/VasoliChatGPTOrg/BookProof/issues/262) |
| Content / Caption | `insert-caption` | Editable | `StudioWindow.EditCaptionAsync` | Implemented |
| Content / Symbol / Special characters… | `insert-symbol` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#245](https://github.com/VasoliChatGPTOrg/BookProof/issues/245) |
| Content / Symbol / Unicode… | `insert-symbol` | Selection | `StudioWindow.CharacterFormatting` | Implemented [#245](https://github.com/VasoliChatGPTOrg/BookProof/issues/245) |
| References / Footnote | `insert-footnote` | Editable revision at a valid caret | `StudioWindow.Footnotes` | Implemented |
| References / Endnote | `insert-endnote` | Editable | `StudioWindow.TableEditing` | Implemented [#264](https://github.com/VasoliChatGPTOrg/BookProof/issues/264) |
| References / Cross-reference | `insert-cross-reference` | Editable | `StudioWindow.TableEditing` | Implemented [#265](https://github.com/VasoliChatGPTOrg/BookProof/issues/265) |
| References / Index entry | `insert-index-entry` | Editable | `StudioWindow.TableEditing` | Implemented [#266](https://github.com/VasoliChatGPTOrg/BookProof/issues/266) |
| References / TOC entry | `toc` | Editable revision at a valid caret | `StudioWindow.Contents` | Implemented |
| Structure / Page marker | `insert-page` | Editable revision at a valid caret | `StudioWindow.PageMarkers` | Implemented |
| Structure / Page marker options / Insert marker | `insert-page` | Editable revision at a valid caret | `StudioWindow.PageMarkers` | Implemented |
| Structure / Page marker options / Auto increment | `page-auto-increment` | Editable | `StudioWindow.TableEditing` | Implemented [#271](https://github.com/VasoliChatGPTOrg/BookProof/issues/271) |
| Structure / Page marker options / Use PDF page… | `page-from-pdf` | Editable | `StudioWindow.TableEditing` | Implemented [#272](https://github.com/VasoliChatGPTOrg/BookProof/issues/272) |
| Structure / Section break | `insert-section-break` | Editable | `StudioWindow.TableEditing` | Implemented [#267](https://github.com/VasoliChatGPTOrg/BookProof/issues/267) |
| Structure / Thematic break | `insert-thematic-break` | Editable | `StudioWindow.TableEditing` | Implemented [#268](https://github.com/VasoliChatGPTOrg/BookProof/issues/268) |
| Structure / Page break | `insert-page-break` | Editable | `StudioWindow.TableEditing` | Implemented [#269](https://github.com/VasoliChatGPTOrg/BookProof/issues/269) |
| Links / Hyperlink | `insert-link` | Editable revision at a valid caret | `StudioWindow.LinkEditing` | Implemented |
| Links / Anchor | `insert-anchor` | Editable | `StudioWindow.TableEditing` | Implemented [#270](https://github.com/VasoliChatGPTOrg/BookProof/issues/270) |

## EPUB

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Source / Edit HTML | `view-code` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
| Source / Edit CSS | `stylesheet` | Revision with a stylesheet | `SourceCompletionCommands`, `StudioWindow.SourceEditing` | Implemented |
| Source / Word Wrap | `source-word-wrap` | Code or Split | `DocumentViewCommands` | Implemented [#345](https://github.com/VasoliChatGPTOrg/BookProof/issues/345) |
| Source / Complete While Typing | `source-auto-complete` | Source editing session (kept preference) | `SourceCompletionCommands`, `StudioWindow.SourceEditing` | Implemented [#407](https://github.com/VasoliChatGPTOrg/BookProof/issues/407): typing `<`, `</`, a space or an opening quote inside a tag offers completion after a short pause; prose, comments, CDATA, declarations and read-only sources stay silent; `source-complete` always works |
| Source / Format Source Options | `source-format-options` | Writable XHTML or CSS | `SourceTransformCommands`, `StudioWindow.SourceLineFormatting` | Implemented [#346](https://github.com/VasoliChatGPTOrg/BookProof/issues/346) |
| Source / Format source | `format-source` | Revision, active resource or pending drafts | `SourceTransformCommands`, `StudioWindow.SourceEditing` | Implemented |
| Source / Clean HTML | `clean-html` | Revision, active resource or pending drafts | `SourceTransformCommands`, `StudioWindow.SourceEditing` | Implemented |
| Source / Source scope / Current XHTML | `scope-current-xhtml` | Editable | `StudioWindow.SetSourceScope` | Implemented |
| Source / Source scope / Whole book | `scope-source-book` | Editable | `StudioWindow.SetSourceScope` | Implemented |
| Source / Command search / Source scope | `source-scope` | Editable | `SourceTransformCommands`, `StudioWindow.SelectSourceScopeAsync` | Implemented |
| Source / Source scope / Selection | `scope-source-selection` | Editable | `StudioWindow.SetSourceScope` | Implemented |
| Drafts / Apply drafts | `apply-drafts` | Valid pending drafts and no active write | `DraftCommands` | Implemented |
| Drafts / Apply drafts options / Apply selected | `apply-selected-drafts` | Editable revision, pending drafts and no active write | `DraftCommands` | Implemented |
| Drafts / Apply drafts options / Apply all | `apply-drafts` | Valid pending drafts and no active write | `DraftCommands` | Implemented |
| Drafts / Drafts (3) | `drafts` | Revision and no active write | `DraftCommands` | Implemented |
| Drafts / Discard draft | `discard-draft` | Active writable book draft and no active write | `DraftCommands` | Implemented |
| Structure / Edit TOC | `toc` | Revision, active resource or pending drafts | `StudioWindow.Contents` | Implemented |
| Structure / Generate TOC | `generate-toc` | Revision | `StudioWindow.Contents` | Implemented [#273](https://github.com/VasoliChatGPTOrg/BookProof/issues/273) |
| Structure / Spine order | `file-move-up` | Revision, active resource or pending drafts | `StudioWindow.Files` | Implemented |
| Structure / Spine order | `file-move-down` | Revision, active resource or pending drafts | `StudioWindow.Files` | Implemented |
| Structure / Page list | `page-list` | Revision | `StudioWindow.Contents` | Implemented [#274](https://github.com/VasoliChatGPTOrg/BookProof/issues/274) |
| Package / Metadata | `metadata` | Revision, active resource or pending drafts | `StudioWindow.Metadata` | Implemented |
| Package / Book language | `metadata` | Revision, active resource or pending drafts | `StudioWindow.Metadata` | Implemented |
| Package / Cover | `book-cover` | Revision | `StudioWindow.Contents` | Implemented [#275](https://github.com/VasoliChatGPTOrg/BookProof/issues/275) |
| Package / Resources | `focus-book` | Revision, active resource or pending drafts | `PanelFocusCommands`, `StudioWindow.Live` | Implemented |
| Package / Manifest | `edit-manifest` | Revision | `StudioWindow.Contents` | Implemented [#276](https://github.com/VasoliChatGPTOrg/BookProof/issues/276) |
| Package / Identifiers | `metadata` | Revision, active resource or pending drafts | `StudioWindow.Metadata` | Implemented |
| Validation / Validate EPUB | `validation` | Revision, active resource or pending drafts | `StudioWindow.Review` | Implemented |
| Validation / Profile / EPUB 3 | `validation-epub3` | Revision | `StudioWindow.ExportValidationReportAsync` | Implemented [#280](https://github.com/VasoliChatGPTOrg/BookProof/issues/280) |
| Validation / Profile / EPUB 2 | `validation-epub2` | Revision | `StudioWindow.ExportValidationReportAsync` | Implemented [#279](https://github.com/VasoliChatGPTOrg/BookProof/issues/279) |
| Validation / Profile / Custom… | `validation-profile` | Revision, active resource or pending drafts | `StudioWindow.Review` | Implemented |
| Validation / Cancel validation (the Validation ribbon's command, placed again) | `validation-cancel` | A validation is running | `StudioWindow.ValidationRibbon` | Implemented [#470](https://github.com/VasoliChatGPTOrg/BookProof/issues/470) |
| Validation / Previous problem | `problem-previous` | Listed validation problems | `StudioWindow.Problems` | Implemented [#470](https://github.com/VasoliChatGPTOrg/BookProof/issues/470) |
| Validation / Next problem | `problem-next` | Listed validation problems | `StudioWindow.Problems` | Implemented [#470](https://github.com/VasoliChatGPTOrg/BookProof/issues/470) |
| Validation / Export report / HTML | `report-html` | Revision | `StudioWindow.ExportValidationReportAsync` | Implemented [#281](https://github.com/VasoliChatGPTOrg/BookProof/issues/281) |
| Validation / Export report / JSON | `report` | Revision, active resource or pending drafts | `ProjectFileCommands`, `StudioWindow.FileOperations` | Implemented |
| Validation / Export report / Text | `report-text` | Revision | `StudioWindow.ExportValidationReportAsync` | Implemented [#282](https://github.com/VasoliChatGPTOrg/BookProof/issues/282) |

## Review

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Proofing / Check | `proof-check` | Revision | `ProofingScanCommands`, `ProofingScan` | Implemented |
| Proofing / Check scope / Entire book | `proof-scope-book` | Revision, selected text or active finding | `StudioWindow.RibbonCommands` | Implemented |
| Proofing / Check scope / Current section | `proof-scope-section` | Revision, selected text or active finding | `StudioWindow.RibbonCommands` | Implemented |
| Proofing / Check scope / Selection | `proof-scope-selection` | Revision, selected text or active finding | `StudioWindow.RibbonCommands` | Implemented |
| Proofing / Live check | `proof-live` | Revision | `StudioWindow.ToggleLiveProofing` | Implemented |
| Checks / Spelling | `proof-spelling` | Revision | `ProofingScanCommands`, `ProofingScan` | Implemented [#285](https://github.com/VasoliChatGPTOrg/BookProof/issues/285) |
| Checks / Grammar | `proof-grammar` | Revision | `ProofingScanCommands`, `ProofingScan` | Implemented [#286](https://github.com/VasoliChatGPTOrg/BookProof/issues/286) |
| Checks / Typography | `proof-typography` | Revision | `ProofingScanCommands`, `ProofingScan` | Implemented [#287](https://github.com/VasoliChatGPTOrg/BookProof/issues/287) |
| Checks / OCR errors | `proof-ocr` | Revision | `ProofingScanCommands`, `ProofingScan` | Implemented |
| Checks / Proofing options | `proof-options` | Revision | `StudioWindow.EditProofingSettingsAsync` | Implemented |
| Checks / Proofing rules | `proof-rules` | Revision | `StudioWindow.EditProofingRulesAsync` | Implemented |
| Language / Selection language | `element-language` | Current XHTML element in Code or Design | `SourceLanguageCommands`, `StudioWindow.SourceEditing` | Implemented |
| Language / Selection language | `document-language` | Writable revision XHTML | `SourceLanguageCommands`, `StudioWindow.SourceEditing` | Implemented |
| Language / Selection language | `proof-no-language` | Revision | `ProofingCorrectionCommands` | Implemented |
| Language / Detect language | `detect-language` | Editable text selection in a revision EPUB | `SourceLanguageCommands`, `StudioWindow.LanguageDetection` | Implemented |
| Language / Book languages | `book-languages` | Revision | `StudioWindow.Validation` | Implemented [#292](https://github.com/VasoliChatGPTOrg/BookProof/issues/292) |
| Language / Manage languages | `manage-languages` | Revision | `StudioWindow.EditProofingLanguagesAsync` | Implemented |
| Dictionaries / Add word / Project dictionary | `add-project-word` | Revision | `StudioWindow.AddProofingTermAsync` | Implemented |
| Dictionaries / Add word / Personal dictionary | `add-personal-word` | Revision | `StudioWindow.AddProofingTermAsync` | Implemented |
| Dictionaries / Dictionaries / Manage dictionaries… | `manage-dictionaries` | Revision | `StudioWindow.ManageProofingDictionariesAsync` | Implemented |
| Dictionaries / Dictionaries / Import… | `import-dictionary` | Revision | `StudioWindow.ImportProofingDictionaryAsync` | Implemented |
| Dictionaries / Dictionaries / Export… | `export-dictionary` | Revision | `StudioWindow.ExportProofingDictionaryAsync` | Implemented |
| Dictionaries / Ignore / Ignore once | `ignore-once` | Revision | `ProofingCorrectionCommands` | Implemented |
| Dictionaries / Ignore / Ignore all | `ignore-all` | Revision | `ProofingCorrectionCommands` | Implemented |
| Dictionaries / Ignore / Manage ignore list… | `manage-ignore` | Revision | `StudioWindow.ManageProofingIgnoresAsync` | Implemented |
| Dictionaries / AutoCorrect / Replacement lists… | `autocorrect-list` | Revision | `StudioWindow.EditAutocorrectListAsync` | Implemented |
| Dictionaries / AutoCorrect / AutoCorrect options… | `autocorrect-options` | Revision | `StudioWindow.EditAutocorrectOptionsAsync` | Implemented |
| Text cleanup / Fix OCR errors | `typography` | Revision, selected text or active finding | `StudioWindow.Typography` | Implemented |
| Text cleanup / Dehyphenate | `dehyphenate` | Revision | `StudioWindow.Validation` | Implemented [#305](https://github.com/VasoliChatGPTOrg/BookProof/issues/305) |
| Text cleanup / Normalize typography | `typography` | Revision, selected text or active finding | `StudioWindow.Typography` | Implemented |
| Text cleanup / Cleanup / Unicode normalization | `cleanup-unicode` | Revision | `StudioWindow.Validation` | Implemented [#307](https://github.com/VasoliChatGPTOrg/BookProof/issues/307) |
| Text cleanup / Cleanup / Whitespace cleanup | `cleanup-whitespace` | Revision | `StudioWindow.Validation` | Implemented [#308](https://github.com/VasoliChatGPTOrg/BookProof/issues/308) |
| Text cleanup / Cleanup / Ligatures | `cleanup-ligatures` | Revision | `ProofingScanCommands`, `ProofingScan` | Implemented |
| Text cleanup / Cleanup / Mixed alphabets | `cleanup-mixed` | Revision | `StudioWindow.Validation` | Implemented [#309](https://github.com/VasoliChatGPTOrg/BookProof/issues/309) |
| Text cleanup / Cleanup / Repeated text | `cleanup-repeated` | Revision | `StudioWindow.Validation` | Implemented [#310](https://github.com/VasoliChatGPTOrg/BookProof/issues/310) |
| Text cleanup / Cleanup / Confusable characters | `cleanup-confusables` | Revision | `StudioWindow.Validation` | Implemented [#311](https://github.com/VasoliChatGPTOrg/BookProof/issues/311) |
| Text cleanup / Transliterate / Latin → Cyrillic | `transliterate-to-cyrillic` | Revision | `StudioWindow.Validation` | Implemented [#312](https://github.com/VasoliChatGPTOrg/BookProof/issues/312) |
| Text cleanup / Transliterate / Cyrillic → Latin | `transliterate-to-latin` | Revision | `StudioWindow.Validation` | Implemented [#312](https://github.com/VasoliChatGPTOrg/BookProof/issues/312) |
| Text cleanup / Transliterate / Options… | `transliterate` | Revision | `StudioWindow.Validation` | Implemented [#312](https://github.com/VasoliChatGPTOrg/BookProof/issues/312) |
| Issues / Show diagnostic findings | `issue-navigation` | Current proofing results | `StudioWindow.ShowProofingIssuesAsync` | Implemented |
| Issues / Previous issue | `proof-issue-previous` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Next issue | `proof-issue-next` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Issue filter / All issues | `proof-filter-all` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Issue filter / Spelling | `proof-filter-spelling` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Issue filter / Grammar | `proof-filter-grammar` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Issue filter / OCR | `proof-filter-ocr` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Issue filter / Typography | `proof-filter-typography` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Issue filter / Unresolved | `proof-filter-unresolved` | Revision | `StudioWindow.RegisterProofingNavigation` | Implemented |
| Issues / Correction / Replace proofing suggestion | `replace-proof-issue` | Revision | `ProofingCorrectionCommands` | Implemented |
| Issues / Correction / Replace all matching findings | `replace-all-proof` | Revision | `ProofingCorrectionCommands` | Implemented |
| Issues / Correction / Accept all listed suggestions | `replace-listed-proof` | Revision | `ProofingCorrectionCommands` | Implemented |
| Correction panel / Replace current proofing suggestion | `replace-proof-issue` | Revision | `ProofingCorrectionCommands` | Implemented |
| Correction panel / Replace all matching findings | `replace-all-proof` | Revision | `ProofingCorrectionCommands` | Implemented |
| Correction panel / Accept all listed suggestions | `replace-listed-proof` | Revision | `ProofingCorrectionCommands` | Implemented |
| Correction panel / Ignore once | `ignore-once` | Revision | `ProofingCorrectionCommands` | Implemented |
| Correction panel / Ignore all | `ignore-all` | Revision | `ProofingCorrectionCommands` | Implemented |
| Correction panel / Add to project dictionary | `add-project-word` | Revision | `StudioWindow.AddProofingTermAsync` | Implemented |
| Correction panel / Add to personal dictionary | `add-personal-word` | Revision | `StudioWindow.AddProofingTermAsync` | Implemented |
| Correction panel / Focus comparison correction editor | `focus-correction` | Selected finding or active comparison | `PanelFocusCommands`, `StudioWindow.Review / CorrectionPanel` | Implemented |
| Correction panel / Apply manual comparison correction | `apply-next` | Selected finding or active comparison | `ReviewCommands`, `CorrectionPanel` | Implemented |

## Compare

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Sources / Original OCR / Choose file… | `open-original` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Sources / Original OCR / Source properties | `project-properties` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Sources / Original OCR / Remove source | `remove-original-source` | Comparison | `ProjectFileCommands`, `StudioWindow.Review` | Implemented [#316](https://github.com/VasoliChatGPTOrg/BookProof/issues/316) |
| Sources / Current EPUB / Choose file… | `open-revision` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Sources / Current EPUB / Source properties | `project-properties` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Sources / Current EPUB / Remove source | `remove-revision-source` | Comparison | `ProjectFileCommands`, `StudioWindow.Review` | Implemented [#317](https://github.com/VasoliChatGPTOrg/BookProof/issues/317) |
| Sources / Scanned PDF / Choose file… | `open-pdf` | File command availability and unsaved-changes guard | `ProjectFileCommands`, `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Sources / Scanned PDF / Source properties | `project-properties` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Sources / Scanned PDF / Remove source | `remove-pdf-source` | Comparison | `StudioWindow.Review` | Implemented [#318](https://github.com/VasoliChatGPTOrg/BookProof/issues/318) |
| Sources / Source properties | `project-properties` | File command availability and unsaved-changes guard | `StudioWindow.ApplicationMenu / file command pipeline` | Implemented |
| Comparison / 2-way | `two-way` | Window open | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Comparison / 3-way | `three-way` | Window open | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Line-by-line reading / Uniform typography | `uniform-typography` | Original and revision in Compare | `ComparisonTools`, `StudioWindow.UniformComparison` | Implemented |
| Line-by-line reading / Uniform typography settings | `uniform-typography-settings` | Original and revision in Compare | `ComparisonTools`, `StudioWindow.UniformComparison` | Implemented |
| Comparison / Diff options / Text granularity | `diff-granularity` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented [#319](https://github.com/VasoliChatGPTOrg/BookProof/issues/319) |
| Comparison / Diff options / Ignore whitespace | `ignore-whitespace` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented |
| Comparison / Diff options / Style comparison | `change-types` | Current comparison | `ComparisonTools`, `StudioWindow.ChangeTypes` | Implemented |
| Comparison / Diff options / HTML structure | `source-diff` | Original and revision | `ComparisonTools`, `StudioWindow.SourceComparison` | Implemented |
| Changes / First change | `first-change` | At least one visible change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented |
| Changes / Previous change | `previous` | At least one visible change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented |
| Changes / Next change | `next` | At least one visible change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented |
| Changes / Last change | `last-change` | At least one visible change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented |
| Changes / Change status / All changes | `review-filter-all` | Required sources and current difference for review | `StudioWindow.RibbonCommands` | Implemented |
| Changes / Change status / Unresolved | `review-filter-pending` | Required sources and current difference for review | `StudioWindow.RibbonCommands` | Implemented |
| Changes / Change status / Confirmed | `review-filter-reviewed` | Required sources and current difference for review | `StudioWindow.RibbonCommands` | Implemented |
| Changes / Change status / Restored | `review-filter-restored` | Required sources and current difference for review | `StudioWindow.RibbonCommands` | Implemented [#320](https://github.com/VasoliChatGPTOrg/BookProof/issues/320) |
| Changes / Change status / Skipped | `review-filter-skipped` | Required sources and current difference for review | `StudioWindow.RibbonCommands` | Implemented [#320](https://github.com/VasoliChatGPTOrg/BookProof/issues/320) |
| Changes / Types / Text | `change-types` | Current comparison | `ComparisonTools`, `StudioWindow.ChangeTypes` | Implemented |
| Changes / Types / Formatting | `change-types` | Current comparison | `ComparisonTools`, `StudioWindow.ChangeTypes` | Implemented |
| Changes / Types / HTML structure | `change-types` | Current comparison | `ComparisonTools`, `StudioWindow.ChangeTypes` | Implemented |
| Changes / Types / Whitespace | `change-types` | Current comparison | `ComparisonTools`, `StudioWindow.ChangeTypes` | Implemented |
| Changes / Types / Page markers | `change-types` | Current comparison | `ComparisonTools`, `StudioWindow.ChangeTypes` | Implemented |
| Review / Confirm change | `accept` | Required sources and current difference for review | `ReviewCommands`, `StudioWindow.ReviewActions` | Implemented |
| Review / Restore original | `restore` | Required sources and current difference for review | `ReviewCommands`, `StudioWindow.ReviewActions` | Implemented |
| Review / Edit manually | `focus-correction` | Selected finding or active comparison | `PanelFocusCommands`, `StudioWindow.Review / CorrectionPanel` | Implemented |
| Review / Skip change | `skip-change` | Selected visible change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented [#321](https://github.com/VasoliChatGPTOrg/BookProof/issues/321) |
| Review / Mark unresolved | `mark-unresolved` | Selected reviewed or skipped change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented [#322](https://github.com/VasoliChatGPTOrg/BookProof/issues/322) |
| Batch / Batch review / Selected changes | `batch-selected` | Comparison | `ReviewCommands`, `ReviewSession`, `StudioWindow.ReviewBatches` | Implemented [#323](https://github.com/VasoliChatGPTOrg/BookProof/issues/323) |
| Batch / Batch review / Visible changes | `accept-visible` | Required sources and current difference for review | `ReviewCommands`, `ReviewSession`, `StudioWindow.ReviewBatches` | Implemented |
| Batch / Batch review / Current section | `accept-file` | Required sources and current difference for review | `ReviewCommands`, `ReviewSession`, `StudioWindow.ReviewBatches` | Implemented |
| Batch / Batch review / Entire book | `batch-whole-book` | Comparison | `ReviewCommands`, `ReviewSession`, `StudioWindow.ReviewBatches` | Implemented [#324](https://github.com/VasoliChatGPTOrg/BookProof/issues/324) |
| Batch / Review report | `review-report` | Current comparison and no active file write | `ComparisonTools`, `StudioWindow.Review` | Implemented [#325](https://github.com/VasoliChatGPTOrg/BookProof/issues/325) |
| Workspace and source lock / Return to editor | `mode-edit` | Revision | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Workspace and source lock / Manual navigation | `sync-manual` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Lock navigation | `sync-locked` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Link original and revision | `sync-books` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Link PDF and original | `sync-pdf-original` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Link PDF and revision | `sync-pdf-revision` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Link all three | `sync-all` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Synchronize now | `sync-now` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Smooth synchronization | `sync-smooth` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |
| Workspace and source lock / Main text scope | `compare-main` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented |
| Workspace and source lock / Footnotes scope | `compare-notes` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented |
| Workspace and source lock / All text scope | `compare-all` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented |
| Workspace and source lock / Ignore soft hyphens | `ignore-soft-hyphens` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented |
| Workspace and source lock / Include hidden source text | `include-hidden` | Original and revision | `ComparisonCommands`, `StudioWindow.CompareOptions` | Implemented |
| Workspace and source lock / Toggle reviewed | `reviewed` | Selected visible change | `ChangeQueueCommands`, `StudioWindow.Review` | Implemented |
| Workspace and source lock / Mark verified against scan | `verify-pdf` | Visible sources in Compare | `StudioWindow.Sync / StudioWindow.Review` | Implemented |

## View

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Document / Reading | `view-design` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
| Document / HTML | `view-code` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
| Document / Split | `view-split` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
| Document / Find in EPUB | `focus-find` | Window, command-specific source or panel | `PanelFocusCommands`, `StudioWindow.WorkspaceRibbon` | Implemented |
| Document / Presentation / Continuous | `continuous` | Window, command-specific source or panel | `DocumentFlowCommands` | Implemented |
| Document / Presentation / Paginated | `pages` | Window, command-specific source or panel | `DocumentFlowCommands` | Implemented |
| Document / Presentation / Fit width | `reading-fit-width` | Window, command-specific source or panel | `StudioWindow.RibbonCommands` | Implemented |
| Appearance / Application theme | `theme-{variant}` | Window, command-specific source or panel | `StudioWindow.WorkspaceRibbon` | Implemented |
| Appearance / Reading style | `reading-{scheme}` | Window, command-specific source or panel | `StudioWindow.WorkspaceRibbon` | Implemented |
| Display / Page markers | `toggle-page-markers` | Window, command-specific source or panel | `DocumentFlowCommands` | Implemented |
| Display / Block boundaries | `show-blocks` | Active Design or Split book pane | `StudioWindow.EditingGuides / DocumentFlowPanel`, `DocumentFlowCommands` | Implemented [#326](https://github.com/VasoliChatGPTOrg/BookProof/issues/326) |
| Display / Formatting marks | `formatting-marks` | Window, command-specific source or panel | `StudioWindow.EditingGuides`, `DocumentFlowCommands` | Implemented |
| Display / Whitespace | `whitespace` | Window, command-specific source or panel | `StudioWindow.Review`, `DocumentFlowCommands` | Implemented |
| Display / Direct formatting | `show-formatting` | Active Design or Split book pane | `DocumentFlowCommands / DesignTextRenderer` | Implemented [#327](https://github.com/VasoliChatGPTOrg/BookProof/issues/327) |
| Display / OCR differences | `show-ocr-diffs` | Active Compare Design or Split book pane | `DocumentFlowCommands / DesignTextRenderer` | Implemented [#328](https://github.com/VasoliChatGPTOrg/BookProof/issues/328) |
| Panels / Contents | `toggle-panel:book` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Panels / Styles | `toggle-panel:styles` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / Issues | `toggle-panel:issues` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / Bookmarks | `toggle-panel:bookmarks` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / Search panel | `toggle-panel:find` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Panels / Source editor | `toggle-panel:source` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / Dictionaries | `toggle-panel:dictionaries` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / History | `toggle-panel:history` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / More panels / Contents | `toggle-panel:book` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Panels / More panels / Styles | `toggle-panel:styles` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / More panels / Issues | `toggle-panel:issues` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / More panels / Bookmarks | `toggle-panel:bookmarks` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / More panels / Search | `toggle-panel:find` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Panels / More panels / Source | `toggle-panel:source` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / More panels / Dictionaries | `toggle-panel:dictionaries` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panels / More panels / History | `toggle-panel:history` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Workspace / Layout preset / Editing | `layout-edit` | Revision | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Workspace / Layout preset / Reading | `layout-reading` | Window, command-specific source or panel | `StudioWindow.RibbonCommands` | Implemented |
| Workspace / Layout preset / Source editing | `layout-source` | Window, command-specific source or panel | `StudioWindow.RibbonCommands` | Implemented |
| Workspace / Layout preset / Proofreading | `layout-proofreading` | Window, command-specific source or panel | `StudioWindow.RibbonCommands` | Implemented |
| Workspace / Layout preset / Full comparison | `layout-compare` | Original or revision | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Workspace / Layout preset / Validation | `layout-validation` | Window, command-specific source or panel | `StudioWindow.RibbonCommands` | Implemented |
| Workspace / Layout preset / Custom | `layout-custom` | Window, command-specific source or panel | `StudioWindow.RibbonCommands` | Implemented |
| Workspace / Manage layouts | `tool-docking` | Registered tool pane | `PanelLayoutCommands`, `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Workspace / Save layout | `layout-save` | Original or revision | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Workspace / Reset layout | `layout-reset` | Window open | `LayoutCommands`, `StudioWindow.WorkspaceLayout` | Implemented |
| Application theme / Follow system | `theme-system` | Application preference | `StudioAppearance / StudioThemes` | Implemented |
| Application theme / Dark | `theme-dark` | Application preference | `StudioAppearance / StudioThemes` | Implemented |
| Application theme / Light | `theme-light` | Application preference | `StudioAppearance / StudioThemes` | Implemented |
| Application theme / Graphite | `theme-graphite` | Application preference | `StudioAppearance / StudioThemes` | Implemented |
| Application theme / Warm Light | `theme-warm-light` | Application preference | `StudioAppearance / StudioThemes` | Implemented |
| Reading style / Follow book CSS | `reading-book` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Light paper | `reading-light` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Sepia paper | `reading-sepia` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Dark paper | `reading-dark` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Open reading settings | `reading-settings` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Follow book / serif / sans serif / monospace | `reading-font` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Reading scale 80% to 200% | `reading-scale` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Line spacing | `reading-leading` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Measure | `reading-width` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Margins | `reading-margin` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Alignment | `reading-alignment` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Reset reading overrides | `reading-reset` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Reading style / Apply or cancel settings | `reading-commit` | Local display preference | `ReadingPreferenceStore / DesignTextRenderer` | Implemented |
| Dock panels / Contents | `toggle-panel:book` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Changes | `toggle-panel:changes` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Inspector | `toggle-panel:inspector` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Validation | `toggle-panel:validation` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Search | `toggle-panel:find` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Correction | `toggle-panel:correction` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / PDF alignment | `toggle-panel:pdf-alignment` | Registered tool pane | `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Dock, float, pin, focus or close a tool pane | `tool-docking` | Registered tool pane | `PanelLayoutCommands`, `StudioWindow.PanelToggles / DockWorkspace` | Implemented |
| Dock panels / Show or hide styles panel | `toggle-panel:styles` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panel content / Styles panel integration | `panel-styles` | Always | `StudioWindow.PanelToggles` | Implemented [#329](https://github.com/VasoliChatGPTOrg/BookProof/issues/329) |
| Dock panels / Show or hide issues panel | `toggle-panel:issues` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panel content / Issues panel integration | `panel-issues` | Always | `StudioWindow.PanelToggles` | Implemented |
| Panel content / Reveal proofing range | `proof-issue-reveal` | Selected finding | `StudioWindow.RevealSelectedProofingIssueAsync` | Implemented |
| Dock panels / Show or hide bookmarks panel | `toggle-panel:bookmarks` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panel content / Bookmarks panel integration | `panel-bookmarks` | Always | `StudioWindow.PanelToggles` | Implemented [#331](https://github.com/VasoliChatGPTOrg/BookProof/issues/331) |
| Panel content / Add bookmark | `bookmark-add` | Active text resource | `StudioWindow.AddBookmark` | Implemented [#331](https://github.com/VasoliChatGPTOrg/BookProof/issues/331) |
| Panel content / Remove bookmark | `bookmark-remove` | Selected bookmark | `StudioWindow.RemoveSelectedBookmark` | Implemented [#331](https://github.com/VasoliChatGPTOrg/BookProof/issues/331) |
| Panel content / Go to bookmark | `bookmark-go` | Selected bookmark | `StudioWindow.GoToSelectedBookmarkAsync` | Implemented [#331](https://github.com/VasoliChatGPTOrg/BookProof/issues/331) |
| Dock panels / Show or hide source panel | `toggle-panel:source` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panel content / Source panel integration | `panel-source` | Always | `StudioWindow.PanelToggles` | Implemented [#332](https://github.com/VasoliChatGPTOrg/BookProof/issues/332) |
| Dock panels / Show or hide dictionaries panel | `toggle-panel:dictionaries` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panel content / Dictionaries panel integration | `panel-dictionaries` | Always | `StudioWindow.PanelToggles` | Implemented |
| Dock panels / Show or hide history panel | `toggle-panel:history` | Window open | `DockWorkspace / StudioWindow.RibbonPanels` | Implemented |
| Panel content / History panel integration | `panel-history` | Always | `StudioWindow.PanelToggles` | Implemented [#334](https://github.com/VasoliChatGPTOrg/BookProof/issues/334) |

## Table

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Design context menu / Insert row above | `table-row-above` | Selected table cell | `StudioWindow.TableEditing` | Implemented, #646 |
| Design context menu / Insert column before | `table-column-before` | Selected table cell | `StudioWindow.TableEditing` | Implemented, #646 |
| Design context menu / Edit caption | `table-caption` | Selected table | `StudioWindow.TableEditing` | Implemented, #646 |
| Table dialog / Toggle header column | `table-header-column` | Existing table | `SourceTableDialog`, `StudioWindow.TableEditing` | Implemented, #646 |
| Rows & columns / Insert row | `table-row-below` | Selected table or cell | `StudioWindow.TableEditing` | Implemented |
| Rows & columns / Delete row | `table-delete-row` | Selected table or cell | `StudioWindow.ContextualRibbon` | Implemented |
| Rows & columns / Insert column | `table-column-after` | Selected table or cell | `StudioWindow.TableEditing` | Implemented |
| Rows & columns / Delete column | `table-delete-column` | Selected table or cell | `StudioWindow.ContextualRibbon` | Implemented |
| Cells / Merge cells | `table-merge-cells` | Table | `SourceTables.Apply` | Implemented [#335](https://github.com/VasoliChatGPTOrg/BookProof/issues/335) |
| Cells / Split cell | `table-split-cell` | Table | `SourceTables.Apply` | Implemented [#336](https://github.com/VasoliChatGPTOrg/BookProof/issues/336) |
| Cells / Cell properties | `element-attributes` | Selected table or cell | `SourceAttributeEditor` | Implemented |
| Table / Header row | `table-header-row` | Selected table or cell | `StudioWindow.ContextualRibbon` | Implemented |
| Table / Table properties | `insert-table` | Selected table or cell | `StudioWindow.TableEditing` | Implemented |
| Table / Delete table | `table-delete` | Table | `StudioWindow.TableEditing / EditingSession.DeleteTableAsync` | Implemented [#337](https://github.com/VasoliChatGPTOrg/BookProof/issues/337) |

## Image

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Image / Replace image | `insert-image` | Selected image | `StudioWindow.ImageEditing` | Implemented |
| Image / Alt text | `insert-image` | Selected image | `StudioWindow.ImageEditing` | Implemented |
| Image / Caption | `insert-caption` | Editable | `StudioWindow.EditCaptionAsync` | Implemented |
| Layout / Size | `insert-image` | Selected image | `StudioWindow.ImageEditing` | Implemented |
| Layout / Alignment | `image-align` | Image | `StudioWindow.AlignImageAsync` | Implemented |
| Layout / Remove image | `image-remove` | Editable image in Revision | `StudioWindow.ImageEditing` | Implemented [#339](https://github.com/VasoliChatGPTOrg/BookProof/issues/339) |

## Footnote

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Footnote / Go to reference | `footnote-go-reference` | Selected note or reference | `StudioWindow.RibbonCommands` | Implemented |
| Footnote / Renumber | `footnote-renumber` | Footnote | `SourceFootnotes.Describe` | Implemented [#340](https://github.com/VasoliChatGPTOrg/BookProof/issues/340) |
| Footnote / Edit reference | `insert-footnote` | Selected note or reference | `StudioWindow.Footnotes` | Implemented |
| Footnote / Remove footnote | `footnote-remove` | Footnote | `SourceFootnotes.Describe` | Implemented [#341](https://github.com/VasoliChatGPTOrg/BookProof/issues/341) |

## Link

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Hyperlink / Edit link | `insert-link` | Selected link | `StudioWindow.LinkEditing` | Implemented |
| Hyperlink / Open target | `open-link-target` | Selected link | `StudioWindow.RibbonCommands` | Implemented |
| Hyperlink / Remove link | `remove-link` | Editable hyperlink outside note references | `RichContentWorkflow.RemoveLinkAsync` | Implemented |

## Source

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Editing / Format source | `format-source` | Focused source editor | `SourceTransformCommands`, `StudioWindow.SourceEditing` | Implemented |
| Editing / Apply draft | `apply-selected-drafts` | Editable revision, pending drafts and no active write | `DraftCommands` | Implemented |
| Editing / Discard draft | `discard-draft` | Active writable book draft and no active write | `DraftCommands` | Implemented |
| Navigation / Go to line | `source-go-line` | Focused source editor | `SourceCommands` | Implemented |
| Navigation / Find in source | `source-find` | Focused source editor | `SourceCommands` | Implemented |
| Navigation / Validate source | `validate-active-source` | Focused source editor | `SourceNavigator` | Implemented |

## Status and document

| Group / control | Stable ID | Eligibility | Production owner | Status and issue |
| --- | --- | --- | --- | --- |
| Global status / Role, active path and source state | `status:document` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Semantic location and source position | `status:position` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Project saved or dirty | `status:save` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Modified or invalid working drafts | `status:drafts` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Validation state / open diagnostics | `status:validation` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Reviewed change progress | `status:comparison` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Language of active element | `status:language` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Work status and progress | `status:work` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Active view zoom | `status:zoom` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context` | Implemented |
| Global status / Reading | `view-design` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
| Global status / HTML | `view-code` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
| Global status / Split | `view-split` | Live workspace, active resource or focused scan | `StatusPanel / DocumentStatusText / StudioWindow.Context`, `DocumentViewCommands` | Implemented |
