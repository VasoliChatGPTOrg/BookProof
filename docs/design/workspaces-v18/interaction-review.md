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
- [x] #709. Confirmed that Format, Text and CSS reflect the selected paragraph's font. Applied Arial at 14 pt, changed the next paragraph independently and cleared each override. Reopened Format and verified that the inherited Georgia at 17 px returns. Also checked switching sample books at 900 × 690.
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

The historical Linux captures from build 2811 are no longer downloadable. They included 91319130d and 365d6e9d9. The desktop status strip uses 26 DIP and the touch
strip uses 40 DIP. The four comparisons retained the full zoom slider thumb at the
same slider setting. Print fits a single page and scales its contents to fit the
available area. The HTML comparison above uses a spread.

| Window | Edit viewport height (DIP) | Print page dimensions (pixels) | Page area gain |
| --- | --- | --- | ---: |
| 900 × 690 | 197 → 221 | 262 × 372 → 279 × 396 | 13.36% |
| 1280 × 800 | 331 → 355 | 346 × 490 → 362 × 514 | 9.75% |

The same windows on 29 December 2026, after the ribbon and pane spacing followed V18 (`--capture-gui "Edit and Print compare"`). The gain
is measured from the first value of the table above.

| Window | Edit viewport height (DIP) | Print page dimensions (pixels) | Page area gain |
| --- | --- | --- | ---: |
| 900 × 690 | 259 (+62) | 285 × 402 | 17.55% |
| 1280 × 800 | 393 (+62) | 367 × 521 | 12.78% |

No control of the four windows is clipped or without a name. The ribbon takes 104 DIP and the status row 50 DIP. Pointer targets in the
ribbon are at least 24 × 24 DIP and touch targets at least 40 × 40 DIP, except the paging arrows of a gallery, beside which a full
button opens all choices.

### Native migration inventory at acf591d44

[Issue 709](https://github.com/VasoliChatGPTOrg/BookProof/issues/709) tracks native acceptance.
This inventory records registrations and test locations. A linked scenario covers part of
the review question. It does not certify a passing run or a visual match.

All twelve built-in descriptors place Home first and View last. The first task tab
below is the default on a fresh layout. A saved available tab takes precedence.
Preserve [numeric tab IDs](../../../src/BookProof.WorkspaceModel/WorkspaceTabs.cs).
Review in the UI means Proofing. The legacy Review ID still restores Compare.

| Built-in definition | Task tabs between Home and View | Native review |
| --- | --- | --- |
| [Reading](../../../src/BookProof.Workspaces.Reading/ReadingWorkspaceModule.cs) | Reading → Annotations | Restore position and marks without changing Print. |
| [Edit](../../../src/BookProof.Workspaces.Edit/EditWorkspaceModule.cs) | Format → Insert → Styles → Design → References → EPUB → Review | Keep the chapter strip local and preserve draft selections. |
| [Compare](../../../src/BookProof.Workspaces.Compare/CompareWorkspaceModule.cs) | Compare → Review → Format | Show both book identities. Only Revision accepts edits. |
| [Structure](../../../src/BookProof.Workspaces.Structure/StructureWorkspaceModule.cs) | Structure → EPUB → Validation | Keep Insert, References and Review optional. |
| [Styles](../../../src/BookProof.Workspaces.Styles/StylesWorkspaceModule.cs) | Styles → Design → Format | Distinguish the style definition from local formatting. |
| [References](../../../src/BookProof.Workspaces.References/ReferencesWorkspaceModule.cs) | References → Insert | Open Notes, Index and Sources beside the book. |
| [Review](../../../src/BookProof.Workspaces.Review/ReviewWorkspaceModule.cs) | Review → Validation → Format | Keep Styles, References and EPUB optional. |
| [Accessibility](../../../src/BookProof.Workspaces.Accessibility/AccessibilityWorkspaceModule.cs) | Validation → Structure → Review → EPUB | The last two pages extend the prototype. Preserve access in overflow. |
| [Automation](../../../src/BookProof.Workspaces.Automation/AutomationWorkspaceModule.cs) | Automation → Validation | Keep EPUB optional. Preview must leave the book untouched. |
| [Print](../../../src/BookProof.Workspaces.Print/PrintWorkspaceModule.cs) | Page Layout → Typesetting → Preparation → Book Matter → Print Output | Start with preview alone. Restore the editor on request. Validation is optional. |
| [Publishing](../../../src/BookProof.Workspaces.Publishing/PublishingWorkspaceModule.cs) | Publishing → EPUB → Validation | Keep Review optional. Use Print for the PDF layout. |
| [Workspace Designer](../../../src/BookProof.Workspaces.Designer/DesignerWorkspaceModule.cs) | Workspace | Distinguish the active workspace from a saved layout. |

#### Ribbon review for the next native capture

Compare [registered pages](../../../tests/BookProof.App.Tests/ShellChecks.Captures.cs)
with the prototype groups below. Include the five contextual pages at the end.
Use the Light narrow and normal captures at 1040 and 1440 DIP. For Reading,
Automation and Publishing use the workspace entry captures at those widths.
At 1920 DIP check the expanded regular pages. Exercise collapsed groups and
More tabs directly. A missing command ID in the tree alone cannot distinguish
a hidden action from an untagged gallery, custom field or menu item.

The [native layout test](../../../tests/BookProof.App.Tests/ShellChecks.WorkspaceMatrix.cs)
also requests 900 × 690, 1280 × 800 and 1680 × 960 DIP for each workspace in English,
Serbian Latin, Serbian Cyrillic and Hebrew. It checks visible pages for layout faults
and preserves both drafts. Themes and monitor scales rotate by workspace. This test
does not open overflow menus or trigger contextual pages that need an object selection.

| Page and related test | V18 groups in order | Check in the running app |
| --- | --- | --- |
| [Home](../../../tests/BookProof.App.Tests/ShellChecks.FileCommands.cs) | Clipboard → Book → Workspace → Output → Assistant → Help | Check Paste choices and the F1 command list. The Assistant commands stay visibly unavailable: no provider or permission flow is installed. |
| [Format](../../../tests/BookProof.App.Tests/EditingChecks.ParagraphFormatting.cs) | Font → Paragraph → Active style → Structure → Typography | One spacing action should reach both fields without losing the range. |
| [Insert](../../../tests/BookProof.App.Tests/EditingChecks.LinkEditing.cs) | Content → Structure → Links | Open the dialog on the selection and cancel without a draft change. |
| [Styles](../../../tests/BookProof.App.Tests/StyleChecks.StyleInventory.cs) | Style gallery → Definitions → Library → Optimization | Distinguish browsing the library from applying a style. |
| [Design](../../../tests/BookProof.App.Tests/StyleChecks.BookThemes.cs) | Book theme gallery → Colors → Restore → Theme definitions → Library | Restore the original without discarding the saved theme. |
| [References](../../../tests/BookProof.App.Tests/ReferenceChecks.CitationInsertion.cs) | Notes → Citations → Bibliography → Zotero → Navigation → Captions & index | Check source selection and citation insertion separately. |
| [EPUB](../../../tests/BookProof.App.Tests/EditingChecks.DraftCommits.cs) | Package → Structure → Source → Drafts → Validation | Keep invalid drafts recoverable and prevent publishing them. |
| [Review](../../../tests/BookProof.App.Tests/ProofingChecks.ProofingIssuesPanel.cs) | Proofing → Issues → Language → Dictionaries → Checks → Text cleanup | Select a finding before offering corrections. Capture ID is proofing. |
| [Compare](../../../tests/BookProof.App.Tests/ReviewChecks.WholeBookComparison.cs) | Comparison → Changes → Review → Batch | Open Types directly. Reject clicks belonging to another book. |
| [View](../../../tests/BookProof.App.Tests/ShellChecks.WorkspaceMatrix.cs) | Document → Panels → Display → Appearance → Window | Verify Contents and Resources lead to different panels. |
| [Reading](../../../tests/BookProof.App.Tests/ReadingChecks.ReadingRibbons.cs) | Navigation → Chapters → Flow → Typography → Source pages → Dictionary | Find Resources under More without losing Contents. |
| [Annotations](../../../tests/BookProof.App.Tests/ReadingChecks.ReadingInk.cs) | Text marks → Draw → Ink → Margins → Review marks | Check ink controls at narrow width and restore marks after switching. |
| [Structure](../../../tests/BookProof.App.Tests/ShellChecks.WorkspaceMatrix.cs) | Navigation → Chapters → Semantic structure | Separate chapter navigation from reading order and semantic changes. |
| [Validation](../../../tests/BookProof.App.Tests/ProofingChecks.ValidationProfile.cs) | Checks → Findings → Profiles | Change profiles and check findings and cancellation. |
| [Automation](../../../tests/BookProof.App.Tests/PreparationChecks.AutomationWorkspace.cs) | Rules → Execution → History | Distinguish inspection of history from report export. |
| [Publishing](../../../tests/BookProof.App.Tests/PrintChecks.PublishingRibbon.cs) | Publication → Preflight → Export | Verify preflight availability before export. |
| [Workspace](../../../tests/BookProof.App.Tests/ShellChecks.CustomWorkspaces.cs) | Workspace → Configuration → Library | Reopen a custom layout without replacing its stored order. |
| [Page Layout](../../../tests/BookProof.App.Tests/PrintChecks.PrintMargins.cs) | Profile → Page setup → Binding → Columns → Preview → Settings | Verify page setup changes in preview without opening the editor. |
| [Typesetting](../../../tests/BookProof.App.Tests/PrintChecks.PrintFonts.cs) | Fonts → Alignment → Spacing → Text flow → CSS & styles → Preview | Check font controls and overflow at the narrow width. |
| [Preparation](../../../tests/BookProof.App.Tests/PrintChecks.PrintPreparationChanges.cs) | Text → Heuristics → Structure → Transform → Review | Require explicit acceptance before editing the revision. |
| [Book Matter](../../../tests/BookProof.App.Tests/PrintChecks.GeneratedLists.cs) | Cover → Contents & index → Running matter → Preview | Preview generated matter without changing the source. |
| [Print Output](../../../tests/BookProof.App.Tests/PrintChecks.PrintOutputRange.cs) | Preflight → Output range → Sheet & binding → Preview → Output | Check range selection and unavailable output actions. |
| [Table](../../../tests/BookProof.App.Tests/EditingChecks.TableSpans.cs) | Rows & columns → Cells → Table | Verify merged cells and keep selection through a menu action. |
| [Image](../../../tests/BookProof.App.Tests/EditingChecks.ImageEditing.cs) | Image → Layout | Use a picture selection and verify replacement and size controls. |
| [Footnote](../../../tests/BookProof.App.Tests/NavigationChecks.ContextMenus.cs) | Footnote | A note reference must not offer plain unlink. |
| [Link](../../../tests/BookProof.App.Tests/EditingChecks.LinkEditing.cs) | Hyperlink | Preserve formatted text and named destinations on unlink. |
| [Source](../../../tests/BookProof.App.Tests/EditingChecks.MixedSourceSyntax.cs) | Editing → Navigation | Check Code focus and retain local source navigation. |

#### One identity for each command

[Issue 746](https://github.com/VasoliChatGPTOrg/BookProof/issues/746) compared every command on the pages of all twelve workspaces. The
[identity check](../../../tests/BookProof.App.Tests/ShellChecks.RibbonIdentity.cs) now holds these rules:

- A command has one accessible name and one picture wherever it stands. A short caption may stand beside the picture, for example Paste or
  Cancel; the tip and the screen reader give the whole name. The button of a panel says Show or Hide, because its action changes.
- A name belongs to one command. Delete style and Delete saved theme replace the two buttons that were both called Delete.
- A page shows a command once. Book language and Identifiers open the metadata form at their own field, and Unicode opens the character
  dialog at the code point, instead of repeating the general command.
- Home keeps the clipboard, the project, the ways to other tasks and the assistant. Task pages do not repeat its commands.
- The menu of a split button names the action of the button as the button does and starts no action twice.
- At 900 DIP each tab is in the header or under More tabs, once.

#### Remaining evidence

- [x] Compare all twelve workspace strips and 27 pages at the same revision.
  [Checks 2881](native-verification.md) records group order, extra and missing groups and the limits of the control trees, and
  the [native comparison](native-comparison.md) names every control that differs.
- [x] Check enabled state and focus with keyboard, pointer and a translated interface.
  [One walk](../../../tests/BookProof.App.Tests/ShellChecks.RibbonFocus.cs) uses Tab alone on all 27 pages, in Serbian and
  in Hebrew, which reads from the right. Tab reaches every available control and no unavailable one, focus is visible, each control
  has a name and is at least 24 × 24 DIP, and each unavailable command gives its reason in its tip. Only the paging arrows of a
  gallery are smaller (24 × 14): the button beside them opens all choices.
- [x] Compare the 900 × 690 and 1280 × 800 Edit and Print views again after the
  ribbon spacing changes: [measurements](#native-compact-layout-measurements). The walk above
  checks the focus rings.
- [x] Verify switching, dismissing and replacing books with a pending draft,
  including stale menu events:
  [whole-book comparison](../../../tests/BookProof.App.Tests/ReviewChecks.WholeBookComparison.cs).
- [ ] Check hidden books and consent if an assistant provider becomes available
  ([#725](https://github.com/VasoliChatGPTOrg/BookProof/issues/725)).
  The prototype cannot supply that evidence.
- [ ] Link the passing GitHub jobs, visual review and downloadable applications
  on the ticket. Keep any unverified platforms and actions explicit.
