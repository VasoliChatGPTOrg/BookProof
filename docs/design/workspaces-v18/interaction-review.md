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
- [x] Chromium 156 on Linux. Tested the Windows, Linux and macOS window styles at 1680 × 960, 1280 × 800 and 900 × 690 respectively. These are simulated window controls. All three passes finished without a page error or an unexpected network request.
- [x] Visited every workspace and activated each assigned tab, including overflow as needed. Checked the active tab bounds and all five object previews. Inspected the full workspace contact sheet and selected screenshots. The run generated 132 screenshots excluding duplicate final frames.
- [x] Checked whole-book tab labels and Print without and with its optional editor. Tested book switching and isolation of the assistant activity log.
- [x] Switched books using Left and Right. Checked that the accessible tab list owns only the book tabs. Each close button remains independently reachable. A right-click on a book leaves the tab semantics intact.
- [x] Ran axe-core 4.14.1 in Chromium at 91 checkpoints for each theme and viewport combination. All 273 scans returned zero violations for the WCAG 2.0 and 2.1 A and AA tags. The checkpoints include 12 workspace openings, 60 ordinary ribbon activations, five contextual tabs, the workspace chooser, optional Print editor, book menu, bookmark editor, keyboard guide and bindings, search and results, two connection steps, activity, consent, permissions and high contrast. Some checkpoints repeat a view after a different interaction. This is automated coverage only.
- [x] Verified Home and End navigation from the Table tab, including focus through header relayout. At narrow widths the header hides an unreadable title fragment while the book tab stays visible. Exercised changes to the default AI permission for a level separately from an individual command.
- [x] Preserved the sample book's missing alternative text and low-contrast finding. The diagram has a fallback title and the audit excerpt identifies its contrast enhancement. The original text color remains available for correction.
- [x] Exercised bookmark creation, rename and removal through pointer and keyboard menus, tooltip dismissal, a custom shortcut, search results, high contrast, F6, simulated connection, denial, one-time consent, undo, per-command policy and hidden-book refusal.

### Reproduction and limits

Set `AXE_CORE_PATH` to the absolute path of a local `axe-core/axe.min.js` to include the accessibility scans in the review. Without this path the script runs the interaction and screenshot checks alone. The HTML itself has no dependency on axe-core.

Run `node docs/design/workspaces-v18/review.mjs` with Playwright and Chromium. Set `CHROMIUM_PATH` for a system browser. Screenshots go to a temporary directory printed by the script. The test does not exhaust every command, validate native screen readers, test other browser engines or prove that the production application implements the mockup. The selected themes are Light, Dark and Warm Light. The prototype uses its built-in sample texts rather than rendering a supplied EPUB.

### Trials

Use Alt+W to change workspace, Ctrl+F to search book text, Ctrl+K for commands, Alt+1 through Alt+5 in Search to change scope, F1 for the shortcut list, F6 to move focus and Shift+F10 for a context menu. Home → Connect AI starts a two-step local simulation. Try a bookmark request, refuse it, allow it once, undo the change, then hide the book and repeat. Reload to clear the simulated connection.
