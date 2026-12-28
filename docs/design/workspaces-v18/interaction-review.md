# BookProof V18 interaction review

This is the HTML prototype. It uses the V17 command handlers and the same sample books. It does not change the desktop or mobile clients.

| Workspace | Primary task and order | Secondary actions |
| --- | --- | --- |
| Reading | Read → annotate | Navigate from Contents, look up a word at the selection, change layout from View. |
| Edit | Format → Insert → Styles → Design → References → EPUB → Review | Font and paragraph changes affect the active text. Source remains a local view. |
| Compare | Compare → Review → Format | Keep source controls on their pane. Only the current edition accepts edits. |
| Structure | Structure → EPUB → Validation | Operate on the selected chapter. Preserve the reading order in the table. |
| Styles | Styles → Design → Format | Keep definition changes separate from local formatting. |
| References | References → Insert | Start with the library. Distinguish inserting a citation from editing a source. |
| Review | Review → Validation → Format | Resolve a finding before changing the rules. |
| Accessibility | Validation → Structure | Navigate from a finding to its content. |
| Automation | Automation → Validation | Preview rules before applying changes. |
| Print | Page Layout → Typesetting → Preparation → Book Matter → Print Output | Page count, spread and fit stay in the status bar. Editor is optional. |
| Publishing | Publishing → EPUB → Validation | PDF layout belongs to Print. |
| Workspace Designer | Workspace | Keep saved layouts separate from the list of workspaces. |

| Shared or contextual tab | Decision |
| --- | --- |
| Home | Clipboard, task transitions, project and AI controls. Move formatting to Format. |
| View | Panel visibility, layout, theme and presentation. Search stays in the title row. |
| Table | Row, column, cell and table changes require a table. |
| Image | Replacement, accessibility, size and layout require an image. |
| Footnote | Return to the reference or edit the note. |
| Link | Distinguish navigation, editing and unlinking. |
| Source | Source formatting, drafts and navigation belong to a code pane. |

## Review state

Interactive prototype for owner review. The standalone file contains the sample library. The File, export and assistant flows are simulations. The AI demonstration uses only the explicitly registered sample actions. No provider runs, no credentials are collected and no permission is granted outside this tab.

- [x] Parse the embedded script and the browser test. Check that all 12 workspace definitions target existing ribbons, all 27 tabs have descriptions and the shared action icons exist.
- [x] Exercise offline, ask, deny, allow, individual overrides and hidden-book refusal in the isolated JavaScript permission model.
- [x] #709. Edit permissions while disconnected. Verify a denial in Claude Code leaves Codex on its default, a Codex grant does not follow the user to Cursor, and reconnecting Codex restores that grant. Hiding the book blocks requests across programs.
- [x] Chromium 156 on Linux. Tested the Windows, Linux and macOS window styles at 1680 × 960, 1280 × 800 and 900 × 690 respectively. These are simulated window controls. All three passes finished without a page error or an unexpected network request.
- [x] Visited every workspace and activated each assigned tab, including overflow as needed. Checked the active tab bounds and all five object previews. Inspected the full workspace contact sheet and selected screenshots. The run generated 135 screenshots excluding duplicate final frames.
- [x] Checked whole-book tab labels and Print without and with its optional editor. Tested book switching and isolation of the assistant activity log.
- [x] Changed a command override with its explanation expanded. With Only changed active, removing the last override returns focus to that filter. Space reveals the inherited command again.
- [x] Switched books using Left and Right. Checked that the accessible tab list owns only the book tabs. Each close button remains independently reachable. A right-click on a book leaves the tab semantics intact.
- [x] Ran axe-core 4.14.1 in Chromium at 93 checkpoints for each theme and viewport combination. All 279 scans returned zero violations for the WCAG 2.0 and 2.1 A and AA tags. The checkpoints include 12 workspace openings, 60 ordinary ribbon activations, five contextual tabs, the workspace chooser, prototype controls, optional Print editor, book menu, bookmark editor, keyboard guide and bindings, search and results, two connection steps, activity, consent, program selection, permissions and high contrast. Some checkpoints repeat a view after a different interaction. This is automated coverage only.
- [x] Verified Home and End navigation from the Table tab, including focus through header relayout. At narrow widths the header hides an unreadable title fragment while the book tab stays visible. Exercised changes to the default AI permission for a level separately from an individual command.
- [x] Preserved the sample book's missing alternative text and low-contrast finding. The diagram has a fallback title and the audit excerpt identifies its contrast enhancement. The original text color remains available for correction.
- [x] Exercised bookmark creation, rename and removal through pointer and keyboard menus, tooltip dismissal, a custom shortcut, search results, high contrast, F6, simulated connection, denial, one-time consent, undo, per-command policy and hidden-book refusal.

### Cross-book checks (#709)

- Open the menu on an inactive book. Escape should focus the newly selected tab.
  Repeat with Shift+F10. Shift+F6 from the close control should reach the ribbon
  and F6 should return to the active tab. Close the third book from its menu and
  reopen it from the sample list.
- While a simulated bookmark request awaits consent, switch books. The request
  should disappear. Only the original book should record the denial. The prompt
  identifies the simulation, initially focuses the refusal button and returns
  focus to Request after Escape.
- In Code, enter an unapplied draft, select backwards and scroll. Switch books
  and return. Check both selection endpoints, direction, scroll offset and text.
- At 900 × 690 the Reading navigator previously extended 7 CSS pixels below
  its visible panel. Keep Current and Add above the status bar. Scroll the chapter
  list separately when needed. The shorter rows only apply to fine pointers in
  windows up to 720 CSS pixels tall.
- In Print, switch to View from the overflow menu at 900 × 690. Leave the
  pointer still while the ribbon changes. No tooltip should appear over Show
  editor. Move to the workspace chooser, hover its tooltip and dismiss it
  with Escape.

### Reproduction and limits

Set `AXE_CORE_PATH` to the absolute path of a local `axe-core/axe.min.js` to include the accessibility scans in the review. Without this path the script runs the interaction and screenshot checks alone. The HTML itself has no dependency on axe-core.

Run `node docs/design/workspaces-v18/review.mjs` with Playwright and Chromium. Set `CHROMIUM_PATH` for a system browser. Screenshots go to a temporary directory printed by the script. The test does not exhaust every command, validate native screen readers, test other browser engines or prove that the production application implements the mockup. The selected themes are Light, Dark and Warm Light. The prototype uses its built-in sample texts rather than rendering a supplied EPUB.

### Trials

Use Alt+W to change workspace, Ctrl+F to search book text, Ctrl+K for commands, Alt+1 through Alt+5 in Search to change scope, F1 for the shortcut list, F6 to move focus and Shift+F10 for a context menu. Home → Connect AI starts a two-step local simulation. Try a bookmark request, refuse it, allow it once, undo the change, then hide the book and repeat. Reload to clear the simulated connection.

## Compact desktop pass (#709)

Use **V18 · Prototype** in the status bar to reveal the review controls. Escape from
a control closes the strip and returns focus to the toggle. Escape dismisses an open
tooltip first. The review strip is specific to the HTML. Leave it out of the application.

These measurements compare the V18 shell at 66f7c1002 with the compact prototype in
Chromium on Linux. Each pair uses the same Light theme, book, panels, viewport and
Linux window controls. The value is the scroll viewport's client height in CSS pixels.
Edit keeps document zoom at 100%. Print keeps the same fit-spread mode, which can
change the rendered page scale to fit the available height.

| Window | Workspace | Before | Compact | Gain |
| --- | --- | ---: | ---: | ---: |
| 900 × 690 | Edit | 459 | 504 | 45 |
| 900 × 690 | Print | 461 | 502 | 41 |
| 1280 × 800 | Edit | 571 | 614 | 43 |
| 1280 × 800 | Print | 573 | 612 | 39 |

The hidden review strip accounts for 28 pixels at 900 and 26 at 1280. Only the
remaining 13–17 pixels come from the application chrome. The native product has
no review strip. Measure its gains separately. The command rows, group captions
and document font remain intact. The Print spread now uses one layer of padding
and keeps both page footers visible. Emulated touch at both widths uses a 42-pixel
book strip and status bar with 36-pixel close and review targets. This trial covers
these controls only. It does not establish full touch accessibility.

### Native compact layout measurements

[Linux captures from build 2811](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52226949572/artifacts/18024867439)
include 91319130d and 365d6e9d9. The desktop status strip uses 26 DIP and the touch
strip uses 40 DIP. The four comparisons retained the full zoom slider thumb at the
same slider setting. Print fits a single page and scales its contents to fit the
available area. The HTML comparison above uses a spread.

| Window | Edit viewport height (DIP) | Print page dimensions (pixels) | Page area gain |
| --- | --- | --- | ---: |
| 900 × 690 | 197 → 221 | 262 × 372 → 279 × 396 | 13.36% |
| 1280 × 800 | 331 → 355 | 346 × 490 → 362 × 514 | 9.75% |

### Native migration inventory at 10095c584

This is a source review of [registered layouts](../../../src/BookProof.WorkspaceModel/Surfaces/WorkspaceCatalog.cs)
and the twelve BookProof.Workspaces.* modules. The table compares task tabs.
Expose shared Home and View consistently, while keeping optional commands available
through customization. Verify actual rendered order, focus and availability in the
native application before marking a workspace complete.

| Workspace | Existing native task tabs | Work toward V18 |
| --- | --- | --- |
| Reading | Reading, Annotations | Check shared Home, navigation and selection commands. |
| Edit | Home, Styles, Design, Insert, References, EPUB, Proofing | Split Format from Home, open Format first and move Insert ahead of Styles. Surface proofing as Review. |
| Compare | Home, Proofing, Compare | Lead with Compare, then Review and Format. Preserve access to optional editing tabs. |
| Structure | EPUB, Validation | Lead with Structure, retaining EPUB and Validation. |
| Styles | Styles, Design | Add Format for applying styles to the selection. |
| References | References | Promote optional Insert to a default tab. |
| Review | Proofing, Validation | Use the Review label for proofing and offer Format. Preserve optional tools. |
| Accessibility | Validation, Proofing, EPUB | Add Structure after Validation. Keep access to Proofing and EPUB. |
| Automation | Automation, Validation | Check preview and apply states. Keep optional EPUB. |
| Print | Five layout and output tabs | Verify order and page controls. Keep the existing optional editor and optional Validation. |
| Publishing | Publishing, EPUB, Validation | Check export availability and optional Proofing. |
| Workspace Designer | View | Give layout editing a dedicated Workspace tab. |

[Persisted tab IDs](../../../src/BookProof.WorkspaceModel/WorkspaceTabs.cs) require care.
The legacy Review value maps to Compare. Keep that migration for old presets and
map the new Review label to proofing commands. Preserve existing numeric values.
Table, Image, Footnote, Link and Source identities already exist. Check selection
lifetime and the object menu for each. [Print preview](../../../src/BookProof.App/Studio/Print/StudioWindow.PrintPreview.cs)
already defaults to preview alone and keeps the editor alive. Verify it before
changing it. The native shell already specifies a 26 DIP status bar and 28 DIP dock
header. Its 34 DIP ribbon tab and 74 DIP ribbon are candidates for comparison with
the prototype's 30 and 70 pixels. Preserve touch overrides.
