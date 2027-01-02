# Native comparison with V18

This checklist compares the program with the [V18 prototype](BookProof-v18.html) for
[#709](https://github.com/VasoliChatGPTOrg/BookProof/issues/709). It names every difference between the twelve workspaces and the
27 ribbon pages. The behavior of each control is held by the tests in the
[command matrix](../workspaces-v17/command-matrix.md).

The prototype was read in Chromium at 1920 px and the program from its captures at 1920 DIP in the light theme
(`--capture-gui`, "Every visible ribbon tab" and "Selected objects"). Controls were matched by group and accessible name; what had
no match by name was compared by hand. The owner approved the changed baseline pictures of the V18 look
on 29 December 2026, and the 17 pictures with the new Home and the outlined controls on 2 January 2027.

## Workspaces

The program opens each workspace on the same page as V18, with the same pages in the same order. *More tabs* offers further pages
without changing that order.

| Workspace | Pages in order | Further pages in the program |
| --- | --- | --- |
| Reading | Home, Reading, Annotations, View | |
| Edit | Home, Format, Insert, Styles, Design, References, EPUB, Review, View | |
| Compare | Home, Compare, Review, Format, View | |
| Structure | Home, Structure, EPUB, Validation, View | Insert, References, Review |
| Styles | Home, Styles, Design, Format, View | |
| References | Home, References, Insert, View | |
| Review | Home, Review, Validation, Format, View | Styles, References, EPUB |
| Accessibility | Home, Validation, Structure, View | Review and EPUB stay between Structure and View |
| Automation | Home, Automation, Validation, View | EPUB |
| Print | Home, Page Layout, Typesetting, Preparation, Book Matter, Print Output, View | Validation |
| Publishing | Home, Publishing, EPUB, Validation, View | Review |
| Workspace Designer | Home, Workspace, View | |

## Ribbon pages

Every page has the groups of V18 in the same order, and the program keeps the commands it had beside them. A control that V18 calls by
another name is listed with the control that does its work.

| Page | Controls under another name, or placed elsewhere |
| --- | --- |
| Home | Open book → Open EPUB; Book properties → Project properties; Find in book → Find in EPUB; Print → Print / Typesetting; Keyboard guide → Search commands (F1), which lists each command with its shortcut. The three Assistant commands are visible and unavailable, because the program has no assistant ([#725](https://github.com/VasoliChatGPTOrg/BookProof/issues/725)) |
| Format | Font properties → font family, size and color fields; Style actions → Styles panel; Block element → Block properties beside the style gallery |
| Insert | The options of Table and Page marker open from the arrow of their buttons |
| Styles | The gallery shows Heading 4 to 6 and Subtitle as well |
| Design | Classic and More themes → theme picker; Book colors → color picker |
| References | Citation settings → Citation style and Bibliography settings |
| EPUB | Edit HTML → Code view; the options of Apply drafts open from its arrow |
| Review | None |
| Compare | The program also keeps the groups Sources and Line-by-line reading; Diff options → Types; Exit comparison → Return to editor |
| View | Continuous and Paginated → Reading page, Flow; each panel button says whether it shows or hides its panel; Search panel → Find in EPUB |
| Reading | Contents → Contents panel; Back and Forward to reading location → Back and Forward in contents; Column flow and Continuous scroll → the columns field; Text width, Font size and Font family → fields of the same groups; Reset zoom → Fit width; Page labels → Page markers |
| Annotations | Select text → the pressed drawing tool, which lets go when chosen again; Notes & marks → Annotations panel; Pen, Pencil, Marker and Eraser → Draw with pen and so on; Custom ink color → Pen and marker settings; Pen thickness and Margin width → fields of the same groups; Undo annotation → Undo |
| Structure | Spine → Structure overview; Add chapter → Add document; Split chapter → Section break; Merge chapters → Merge with the next document; DOM → Book outline; Regenerate TOC → Generate TOC; IDs & links → Find references |
| Validation | Accessibility → Accessibility audit; Filter → the severity and category menus; Refresh → Validate EPUB; Validation profile → Profile |
| Automation | New rule → New stage with its four kinds; Rule library → Automation plan with Import and Export; Regex / script → Edit stage; Dry run, Apply selected → Dry run plan, Apply chosen stages; Run history → History |
| Page Layout | The profile, size, margin and break menus have full names; Page offsets and Inspector likewise |
| Typesetting | The fields name the print setting they change; Source styles, Transform styles → Preserve source styles, CSS transform rules |
| Preparation | The heuristics, structure and transform commands have full names; Reorder rules → Move elements and the order in All transform rules |
| Book Matter | Header and Footer preset → Running header, Running footer; Detection → Contents detection |
| Print Output | Diagnostics → Conversion diagnostics; Download conversion report → Conversion report; Output conformance → PDF format |
| Publishing | Optimize → Optimize Styles; Export PDF and Output profile → Print / PDF, which opens Print with its profiles |
| Workspace | Save workspace → Save current layout; New workspace, Duplicate and Delete → Customize and Manage workspaces; Reset draft → Reset layout; Export and Import preset → Export and Import workspace |
| Table, Image, Footnote, Link, Source | None; they open for the selected object. Source also has a View group with word wrap, completion and formatting settings |

## Buttons and fields

- Buttons and toggles of dialogs and panels are outlined on the surface; a pressed, open or chosen one takes the selection. Unavailable
  ones only fade. `ShellChecks.ButtonFrames` holds this in all six palettes and `ShellChecks.RibbonFocus` on the 27 pages.
- A folded ribbon group is flat and shows an icon, its caption and an arrow. The icon is the one of its first command, or three dots where
  that group has none; the prototype chooses some of them by hand.
- The frame of a field stays darker than in the prototype, where it has a contrast of 2.0:1 with the surface. A field without a caption
  inside is recognized by its frame, which therefore needs 3:1 (WCAG 2.2, 1.4.11).

## Not covered here

- The assistant of the prototype is a simulation. The program connects to no assistant. It keeps the permissions of a book and shows
  them under *Settings*, *Assistant privacy*. The owner moved the connection to
  [#725](https://github.com/VasoliChatGPTOrg/BookProof/issues/725) on 2 January 2027.
- Pointer, keyboard and translated operation of each page is covered by `ShellChecks.RibbonFocus` (Tab, names, target sizes, availability
  and reasons on all 27 pages in Serbian and Hebrew), by `ShellChecks.WorkspaceMatrix` (English, Serbian Latin, Serbian Cyrillic and
  Hebrew at 900 × 690, 1280 × 800 and 1680 × 960) and by the tests the command matrix names, not by this comparison.
- Phones and the browser have their own layout, compared under #573 and #575.
