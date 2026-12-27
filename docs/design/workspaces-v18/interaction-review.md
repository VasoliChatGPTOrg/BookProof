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

Draft for browser review. The standalone file contains the sample library. The File, export and assistant flows are simulations. The AI demonstration uses only the explicitly registered sample actions. No provider runs, no credentials are collected and no permission is granted outside this tab.

- [x] Parse the embedded script and the browser test. Check that all 12 workspace definitions target existing ribbons, all 27 tabs have descriptions and the shared action icons exist.
- [x] Exercise offline, ask, deny, allow, individual overrides and hidden-book refusal in the isolated JavaScript permission model.
- [ ] Run `node docs/design/workspaces-v18/review.mjs` with Playwright and Chromium. Set `CHROMIUM_PATH` if using a system browser. Review screenshots in the temporary directory printed by the script.
- [ ] Check each primary and contextual ribbon at desktop width, then inspect the narrow overflow menus, selection and focus after closing transient UI.
- [ ] Check each workspace with multiple books. Inspect Print alone and with the editor. Verify no stale annotations or requests after a book change.
- [ ] Compare keyboard and pointer actions in dialogs, results, notes, editable fields, ribbon groups, navigation, bookmarks and print thumbnails. Check high contrast, dark and light themes. Check the accessible names with a screen reader.
- [ ] Confirm remaining prototype-only actions and keyboard assignments with the owner before porting any design to application code.

### Trials

Use Alt+W to change workspace, Ctrl+F to search book text, Ctrl+K for commands, Alt+1 through Alt+5 in Search to change scope, F1 for the shortcut list, F6 to move focus and Shift+F10 for a context menu. Home → Connect AI starts a two-step local simulation. Try a bookmark request, refuse it, allow it once, undo the change, then hide the book and repeat. Reload to clear the simulated connection.
