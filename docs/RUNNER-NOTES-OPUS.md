# Runner notes: opus

Before build repairs, check [runner coordination](RUNNER-HANDOFF.md#opus-fable-and-codex-coordination-during-675) and [#675](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7887535766). Sign with your runner name.

This file is where the `runner: opus` runner records its evidence, findings and open points. It replaces issue comments.
Issues taken by this runner carry the `runner: opus` label and no assignee. Entries are newest first.

## Standing limitations

- **Account (since 2026-12-20).** The runner works as `VasoliClaude`, shared with another runner. Its pushes start the
  main build, and it can comment, dispatch and close. Keep API use light, because the account is shared.
  - Until 2026-12-19 the runner's account was flagged: its pushes started no workflow and its comments were hidden,
    so older evidence is only in these notes.
- **Verification is local first.** It uses the same commands as CI: build, format, clones, Build.Tests, the catalog
  and single-view checks, the reduced editions, the full GUI suite, the GUI captures against the baselines,
  InspectCode and CodeQL. Qodana needs the licensed linter and macOS jobs need a hosted runner.
  - An issue closes on a passing GitHub job that contains its commits. Since 2026-12-22 the owner also accepts a request
    to close an issue on local evidence. The evidence is written on the issue first, with the commit that was tested.
- **Desktop tooling.** `native-desktop` and `avalonia-devtools` are unavailable in the cloud container. The GUI
  evidence is the headless suite and the captures. For real windows, `scripts/native-desktop.cjs` runs in a virtual
  X11 screen (Xvfb with a window manager, `xdotool`, `wmctrl`). These packages are not part of the environment.
- **Ownership.** The runner is unassigned from every issue, as the owner asked, and the label stays. It does not touch
  issues assigned to VasoliChatGPT.

## 2026-12-25 — picked files on a phone (#575)

- **What was wrong.** A picker of Android gives an address without a path. The file commands took that for a cancelled choice, so Open,
  Save and Export did nothing and said nothing. About 25 commands ask for a path this way.
- **What is new.** `WorkspaceStorage` gives each picked document a working copy (`PickedDocuments`), so every command keeps working
  with a path. The desktop changes only where a picker gives no path, for example a file of a remote folder.
- **Limits.** Checked headless with documents in memory. The pickers of Android and iOS themselves are not driven yet.

## 2026-12-23, evening: decisions of the owner, and what comes next

- **Decisions** (21:20 UTC, given in the session of the Opus runner):
  - #571 (HarmonyOS) is closed as deferred until .NET and Avalonia support that system.
  - #575 and #518 close when opening, editing, export, the file pickers and a restart pass on the Android emulator and on
    the iPhone and iPad simulators. Real devices and signing move to a ticket of their own.
  - #399: the corrected toolbar is approved, with nine changed pictures. Unavailable buttons turn grey, and the captions
    *Font* and *Structure* keep their distance from the buttons.
  - #521: all 73 languages. The estimate is 6 to 12 million output tokens without a second reading.
- **Before 26 December, 01:00 UTC,** when the weekly limit of the account resets, the Opus runners only finish what is
  ready, each as one commit on its branch:

  | Runner | Branch | Commit for main |
  | --- | --- | --- |
  | Opus-2 | `claude/opus-2-421-workspaces` | Dialogs that were cut on a phone (#573), the whole reason of a failure in the status bar |
  | Opus-4 | `claude/opus-4-417-print` | Headers and footers of a long book in less time (#417) |
  | Opus-5 | `claude/opus-5-521-languages` | Reasons of failures in the interface language (#521) |
  | Opus-6 | `claude/opus-6-399-tooling` | The packaged workflow of #575, then the toolbar of #399. Both follow the commit of Opus-5 |

- **After that:**
  - #521 starts with the way a language is stored, one compact file each instead of 51 catalogs, and with a pilot of two
    languages that measures the real cost.
  - #575 still needs the file pickers of the system, and recovery and preferences after a restart.
  - #63 waits until the check of the desktop has passed on Windows and macOS. The jobs call it since 60f452ee8 (Codex).
    A first failure there can be the script itself: its parts for these systems have run only against stand-ins.
  - #687 waits for the native key store on macOS and Windows.
  - The evidence of the tickets closed on 23 December gets the result of the next complete run.

## 2026-12-23 — the document workflow inside the packaged mobile apps (#575)

- **Assignment.** Acceptance 1 and 2 of #575: the installed Android and iOS application itself opens the demo, edits, exports,
  opens the export and a PDF scan. This is also point 15 of #399.
- **New.** `PackagedWorkflow` in `BookProof.SingleView`, reached only by the explicit smoke argument. The scripts of the emulator and the
  simulators wait for its report and keep it as evidence ([platforms](PLATFORMS.md#building-and-checking)).
- **A step beside the workflow.** "reason" fails when a trimmed build gives message keys instead of sentences (#521).
- **Limits.** This machine has no KVM and no macOS, so the server jobs `android` and `ios-smoke` run it for the first time. A pass
  proves neither document pickers and restart (#575, acceptance 3), nor a device or signing.

## 2026-12-23: #521, the foundation for 73 interface languages (runner Opus-5)

- **Assignment.** Everything a language needs apart from its text, so that a language is only data. No translation was started.
- **New.** `InterfaceLocales` registers the 73 languages and the Italian alias. The selector finds a language by its own or its
  English name and offers only languages with text. The interface mirrors for right-to-left languages, while the book, its
  source, scans and sketches do not. `InterfaceFonts` names the fonts of each script. `tools/BookProof.Catalogs` has `status`,
  `missing`, `problems`, `export` and `import`. The macOS launcher takes its messages from every `UiText` catalog, and
  `--language <tag> --capture-gui <folder>` renders the pictures in a language.
- **Found and corrected.** After a live language change, later events read their text in the previous language, because the
  culture was set only on the flow of the command. A change's kind stood in English in the correction panel.
- **Limits.** .NET drops the private part of `la-x-…` and `bo-x-classic`, so their catalogs carry a variant (`la-CLASSIC`).
  MSBuild needs one more target for 23 languages, which the design document holds. A browser has no system fonts. No expert
  reviewed the names and scripts of the historical languages. Details: [localization](design/localization.md).

## Archive checkpoint — 2026-12-09

All handover entries through the recorded 9 December snapshot have been transferred into their tracked GitHub issues. Verbatim archives: [#641](https://github.com/VasoliChatGPTOrg/BookProof/issues/641) (through 8 December) and [#685](https://github.com/VasoliChatGPTOrg/BookProof/issues/685) (9 December). Owner accepted the closure list; 28 delivered issues were closed, and residual acceptance is tracked in #686–#691 and existing open issues. Original snapshots remain in Git history.

No pending handover entries. Record only new evidence below this checkpoint; issue bodies are the source of current task status.

## 2026-12-23 — the reason of a failure can be read in the status bar (#61, #63)

- **What was wrong.** A command that fails answers only in the status bar, where the message was cut to its first words and looked like any other.
- **What is new.** `StatusPanel.ShowFailure` owns the state until the next message. The reason takes the room of the position and the note on processing;
  if that is not enough it gets a row of its own, up to four lines, and it is drawn in the color of a danger.
- **Checks.** `ShellChecks.StatusBarShowsFailure` (1920 to 480 DIP) and `SingleViewTests.PhoneStatus` (390 and 320), in English and both Serbian scripts.
- **Limits.** A reason of more than four lines is still cut. What a message says is not part of this change.

## 2026-12-23 — dialogs that a phone can use to their last field (#573)

- **How it was found.** A trial ran every available command and pressed every enabled button of the single view with touch, at 390 × 844, 844 × 390 and 1280 × 800.
- **What was wrong.** The heading of a dialog does not scroll. On a phone on its side it left the body 20 DIP in *Source coordinates*, whose fields then lay
  under the buttons. *Citation style* and *Customize workspace* lost fields too, and a long row of the accessibility audit was cut. Check boxes were too small.
- **What is new.** `DialogSections` scrolls heading and body together when the body gets too little room, `DialogPanes` puts panes under each other on
  a narrow dialog, and the buttons wrap. The dialogs of References have phone sizes, so a phone shows them unscaled.
- **Check.** `SingleViewTests.DialogTargets` opens fourteen dialogs at three sizes: touch size, names, nothing cut, every field comes into view.
- **Limits.** Other dialogs with a stated minimum width over 366 are still scaled down on an upright phone. Dialogs that need a selection were not opened.

## 2026-12-23 — the program on a real desktop, and long books (#63)

- **Method.** The program ran in a real window system on Linux (Xvfb with Openbox, later with Metacity), driven by keyboard and mouse, at 100, 150 and
  200 %, with books of up to 840,000 words. Every command that is offered was run in five states, and every button of 12 workspaces was pressed.
- **Long books.** A long text beside one that shares only common words was compared without an end (`ExactDiffMaximumEdits`). Cancel left the previous book on
  the screen. The Inspector rebuilt hidden tabs with every key (`ShownContent`). A letter now shows after 0.1 to 0.2 s in most cases, before 0.45 to 0.6 s.
- **Windows and dialogs.** `App.KeepOnScreen` limits the main window and every dialog to the work area. Six dialogs had no size of their own.
- **Files of the user.** .NET names no folder for them when it does not exist yet, as on a new Linux account. Recovery versions then went to the folder in
  which the program was started. `UserData.Folder` is the one owner of that path.
- **Keyboard.** `App.AskAsync` gives the keyboard back to the floating window that had it. `AttachFloatingKeys` gives the window of a document the shortcuts.
  `UpdateFloatingInput` lets floating windows wait for a save, because a second save joins the running one and leaves out what was typed meanwhile.
- **Crash.** The options of a docked panel ended the program: Avalonia opens a context menu only at a control that it belongs to. Use `OpenMenu` for a menu that
  opens at another control.
- **Memory.** Every new rendering left the pages before it in memory, and with them the whole book, until the window closed. A control that is rebuilt looks
  its brushes up itself (`control.GetResourceObservable`), never through the window. Avalonia 12.2.1 does not take the styles off the inside of a removed
  `Viewbox`, which every icon and scroll bar has; `RemovedViewboxes` does. `ReplacedPagesLeaveMemory` fails without either.
- **Permanent checks.** `EveryOfferedCommandRuns` runs all offered commands. `scripts/native-desktop.cjs` drives the desktop program: 22 of 22 with Openbox
  at 100 and 200 %, 21 of 22 with Metacity (a limit of Avalonia's GTK dialog, see [PLATFORMS](PLATFORMS.md)).
- **Limits.** The Windows and macOS parts of the script have run only against stand-ins for the functions of these systems (the real `native-desktop.ps1` under
  PowerShell 7.5, and the JavaScript for System Events in Node). Codex adds them to `build.yml`. No signed bundle was available for the place of the crash
  reports on macOS.

## 2026-12-23 — agent tooling and shared controls audited (#399)

- **Assignment.** Hold the 19 acceptance points of #399 against the product and close the gaps that belong to it.
- **New.** The layout report also names overlapping controls and commands without an icon or text, on the desktop, the tablet and
  the phone. `ComponentCatalog` shows 14 shared controls in up to six states in six themes and is part of `--capture-gui`. Each kind of
  defect has a check, listed in [agent tooling](AGENT-TOOLING.md#which-check-reports-which-defect-399).
- **Found by them.** Disabled toggles and the icon of a disabled split button looked available, and two captions of the Home tab
  lay 3 DIP under the second row of buttons. Both are corrected; the owner approved the new pictures on 23 December. The 347 captures show no other accidental overlap.
- **Published site.** Checked at its address: version 0.3.0.785 of 6 December works, but is not today's main
  ([platforms](PLATFORMS.md#the-published-browser-site-on-23-december-2026-399)).
- **Limits.** A divider handle, a layered panel and a window of the single view are no fault by rule. Not verified: real
  devices, signing, Chinese Android systems, a native window on Windows and macOS.

## 2026-12-23 — a status bar whose texts keep apart (#61, #573)

- **What was wrong.** The parts of the bar stood in columns that did not know their content. On a 390-wide phone the Serbian counts ran past the edge. In a
  window of 1480 a running comparison pushed the segments under the location of the document.
- **What is new.** `StatusLayout` shares the width by priority. Zoom, running work, segments and the reviewed count come first, then the location, the reading
  position and the note on local processing, which trim. When the first ones do not fit, the bar takes another row. The progress bar has its stated 72 DIP
  (the theme held it at 200) and *Cancel* stands on the line of the texts.
- **Checks.** `ShellChecks.StatusBarWithRunningWork` (1920 to 700 DIP) and `SingleViewTests.PhoneStatus` (390 and 320 DIP), both in English and both
  Serbian scripts, at rest and with running work.
- **Limits.** Pictures and checks are headless. A real window was not tried again.

## 2026-12-23 — four workspaces that open for their purpose (#421)

- **Assignment.** Styles, References, Accessibility and Automation open with the panels and commands of their purpose. Only References did.
- **Panels.** Styles opens with the gallery, the classes and the Inspector, Accessibility with the structure and Problems, Automation with its
  plan. All of them existed; each workspace module names them by their IDs. `ShellChecks.PurposeWorkspaces` checks the project, a second window,
  the exported workspace and the refusals for a read-only book.
- **Contrast.** The accessibility audit had no contrast check. `ContrastAudit` reads the stated colors through the cascade and reports each pair
  below WCAG 2.2, 1.4.3 once per document, at its first element. 8,000 paragraphs in #888 under 300 rules took 1.1 s in this container, also
  nested four deep. The computed size of a text is asked once for each kind of element; asked for every element it took 25 s.
- **Phone.** The caption of the open tab pushed *Collapse ribbon* off a 390-wide screen in three of the workspaces. The limit that a compact
  desktop has for that caption now also holds where the application draws no window buttons.
- **Limits.** A document with a remote, missing or importing stylesheet has no contrast findings. Contrast over images, in see-through colors and under `@media` is not known and not reported. A page without a stated background
  counts as white. Windows, macOS and real devices were not tried.

## 2026-12-23 — a second view of its own, and a window that is dragged home (#623)

- **Assignment.** #578 and #579 gave a document one second Code view and one window; ebe628c6, 1b1420c0 and 14149312 added its Design, a split for every open document and the scope of the whole book.
  Left were Code and Design together, a place of its own, the way of a window back by drag, and checks over history, invalid drafts, comparison, the project and the single view.
- **The second view** (`SecondDocumentView`) shows Code, Design or both, whatever the pane shows, and has its own caret, selection, place and divider. They are a `DocumentViewState` in the split of the
  workspace, so they survive a rebuild, the move below or beside the first view, and the project. In its own Split the half in use leads the other. Its Design is for reading and copying.
- **No second engine.** Both views show the one `SourceBuffer` of the document, with its one history. `LinkedEditors` places and reads any Code editor for any view state (`LinkedEditors.Places.cs`).
- **The view in use.** Commands act where the keyboard was last. The workspace knows it (`WorkspaceState.WorkIn`, `ViewInUse`), and `DocumentViews.CodeInUse` gives its editor. Before, paste, the shortcuts
  and the ribbon acted in the first view while the caret blinked in the second, and Undo in the second view turned a pane in Design into Code.
- **A caret stays at its text** when the other view writes above it (`SourceSelection.Through`). It stayed at its offset before, so it drifted. Where an edit changes only the markup around a text, as a
  format over several paragraphs and its Undo do, every place goes along with its character.
- **A renamed document keeps its places.** The caret, the selection and the reading place of each view named the old file, so the pane went back to the beginning (`WorkspaceState.RenameResource`).
- **A place at the top of a line is that line.** The offset of line 62 is 60.99999999999999 line heights. That was read as the end of line 61, so the pane went on one line off.
- **Drag home** (`HeaderDrag`, one handle for the window of a document and that of a panel). The name in the header is the handle; what the window covers is no target; a mark shows the place between the
  tabs. The document returns with its caret, place and keyboard, and the next window opens where the last one stood.
- **A window is a full place to work.** Undo steps its draft beside another chapter in the pane. A jump, a match and a finding go on in it; Find failed there before, because the pane has no editor for it.
- **Timers in GUI checks.** The headless dispatcher looks at its timers only after a job, so `WaitForUi` and `PumpFramesFor` post an empty one. Before, the drag that scrolls Design went on when the
  recovery copy was written, ten seconds after the book was opened.
- **Limits.** The second view has no completion while typing, no context menu and no folding. Shortcuts other than Undo, Redo and those of the editor are not sent from the window to the workspace; the
  ribbon commands act in it while its document is the active one.

## 2026-12-23 — one pagination engine, its proof and its limits (#417)

- **Assignment.** Runner Opus-4 checked the whole text of [#417](https://github.com/VasoliChatGPTOrg/BookProof/issues/417)
  against main. Most of it was delivered by earlier print tickets.
- **New checks.** `CoreSuite.PrintGolden.cs` (page model with source elements and offsets, page sides behind a blank page),
  `PrintWork.cs` (cancellation while the engine works), `PrintCapabilities.cs` (formulas, drawings, content too wide or too
  tall, pictures) and `PrintArtifactSuite.cs` in the contracts (one layout for every output, exact revision and profile,
  invalid drafts).
- **New page.** [PRINT-CAPABILITIES.md](design/PRINT-CAPABILITIES.md) states what the engine sets and its limits.
- **Corrected.** Content the engine cannot set (`iframe`, `canvas`, parts of MathML, `epub:switch`) and a formula past the
  edge of its page are findings now (`PrintUnsupportedContent.cs`). The anchor of a cell names no `tbody` the source lacks.
- **Measured.** The check of 10,000 formulas takes 0.6 s of a 21 s print of 667 pages.
- **Limits.** The page lists them. An element the book hides with `display: none` is reported too: the scan
  reads the source, and the layout gives lost media and a hidden element the same empty bounds.
- **Not verified.** Windows, macOS and a real printer.

## 2026-12-23 — Structure, Review and Publishing open for their purpose (#420)

- **Assignment.** Runner Opus-3. The audit found the commands and panels of the three workspaces on main (#463, #464, #470, #600, #602).
- **New.** Review opens with Contents, the annotations and, in front, the proofing findings. Publishing opens with the
  Publication pane. The annotations pane has *Add note*, so a comment starts where the comments are listed.
- **Check.** `PurposeWorkspacesShareOneSession` takes one session through the three workspaces with a valid and an invalid
  draft, up to the exported book and back by Undo. The phone and tablet check of #421 also opens Review and Publishing.
- **Limits.** Where a window has no room beside the text, the Publication pane waits behind its command (#467). The
  mock-up's own Structure tab stays covered by the EPUB ribbon and the Structure pane. Real devices were not used.

## 2026-12-23 — the key in the real store, and citations beside an edition (#687)

- **Assignment.** #687 collects what the audits of #603, #388 and the citation work left without evidence. Most of its points have checks. Three had none.
- **The store of the system.** Every check of the credential stores used a stand-in, so a wrong native call would show only at a reader. `DesktopStoreSuite.StoreOfThisSystem` asks the real one to keep,
  replace and remove a secret, also after a restart and beside another account. It uses two accounts with random names and removes both.
  - Linux: passed against GNOME Keyring 46.1 with `secret-tool` 0.21.4 on a private session bus. Nothing was installed. The test jobs have no keyring, so there the check is skipped with that reason.
  - macOS: runs in the package job of `BookProof.Zotero.Desktop`. Windows: no test job runs there yet. Codex adds the step under #675.
- **Citations beside an edition.** *Add citation* is checked in the Compare workspace and from the ribbon of a workspace that the reader imported. It cites at the selection of the revision in one Undo step and
  refuses the original beside it.
- **Attribution.** Every style and locale of the CSL project in the package names its authors and its licence, as `THIRD-PARTY-NOTICES.md` says.
- `docs/PLATFORMS.md` names the projects that own the stores now, and where the round trip has run.

## 2026-12-23 — the page on the screen is the place of the reader (#414)

- **Assignment.** The rest of the claim on #414 (7980459958): its V15 text wants reading progress and bookmarks in the reading workspace, #437 "progress based on actual document not synthetic count".
- **What was wrong.** Nobody clicks in a book to read it, but four things waited for a click.
  - *Add bookmark* was refused until somebody clicked in the text. After a click it kept that place, whatever the screen showed.
  - The progress in the bookmarks panel named no document, and after a jump it stayed at the target of the jump.
  - *Next source page* counted from the last click or jump. A page mark between two paragraphs did not move the page.
  - *Go to* a bookmark, an annotation or an ink mark opened the source code, also in the middle of reading.
- **One place.** `ReadingPositions.PlaceRead` says where the reader is, by the rule that the status bar has (`DocumentPosition.Resolve`): the first whole line on the screen once the page has moved, otherwise
  the caret or the place of the last jump. Bookmarks, progress, source pages and notes all ask it.
- **A bookmark** keeps the text that the reader sees selected, or the caret of an open editor. Without them it keeps the page, and going back to it shows the same lines at the top.
- **Marks open in the view that is being read.** Design shows the line of a mark at the top and selects its text there. Code selects it as before. A draft with an error and a resource that is no
  chapter open in Code, because they have no page.
- **At the top** stands the line of the place, as in the approved mock-up, also when it is in the middle of a paragraph. A heading shows whole.
- **Progress** stands in the status bar of the Reading workspace too, and it is 100 % when the last lines of the book are on the screen. The other workspaces keep their status.
- *Found by the contract of the reader edition:* that edition has no Navigation module, so the captions of its ribbon have to be in the catalog of Reading, as those of Back and Forward are.

## 2026-12-23 — the focus ring stands where the platform does not cut it off (#57)

- **Found** in the pictures for #414: a toggle command that had the focus showed a dot at one corner. QUALITY-01 (2beb37dd8) asks for one accent ring at every control.
- **Cause.** The ring stood two pixels outside its control. The platform clips it to the bounds of every control that clips its own content, so toggle commands, rows of lists, the slider, the splitter
  and the text of Design had no visible ring. The check of that time asked only whether the ring exists.
- **Now** the ring stands inside the control. `FocusRingIsSeen` compares the pixels at the four sides of one control of every kind before and after it takes the focus. With the old ring a toggle
  command changed 8, 0, 8 and 0 percent of its sides.
- The approved pictures show no control with this ring, so they stay as they are.

## 2026-12-23 — the contents follow the reading, and every jump arrives (#414)

- **Assignment.** Claimed on #675 (7980459958) as the rest of #414: the levels of the contents, the section being read, the headings, the history and the contents of the
  clean screen. The filter, the breadcrumb and the first history came with #436, the split into Contents and Resources with #365.
- **What was wrong.**
  - In the view of the whole book a chapter that was opened without an anchor became the active one, but the page did not move. *Next chapter* then counted from the chapter that was still on
    the screen.
  - A section that was chosen came into sight only at the lower edge of the view. In Code its chapter opened at the first line, wherever the section stood.
  - Every jump filled the list of the contents anew, so an arrow key worked once.
  - Back led to the place that the last jump had aimed at, and not to the lines that the reader had left.
- **One state, three places.** `ReadingContents` holds the entries, the folded branches and the entry being read. The book panel shows it, a flyout at the picker of the Reading ribbon, and on the
  clean screen a drawer at the left edge, as the approved mock-up has it: from the top to the bottom, or to the bar under the page on a phone and a tablet. Rows that did not change keep their
  controls, and with them the focus and the scroll position.
- **The mark.** It goes with the reading. A scroll knows only the paragraph at the top of the view, so an entry is found by the paragraph that it begins with. The entry that the
  reader chose stays marked as long as the view stands at its place, also when two entries lead there or its anchor is missing.
- **Keys and fingers.** Beside the text the arrow keys go from entry to entry and the text follows. In front of the text they only look for a place, and Enter, a tap or a click goes there. Left and
  Right fold and open. The list takes the focus and not the filter, which would bring up the keyboard of a tablet.
- **`ReadingHistory`** keeps where the reader really was: the place that a jump led to while it is still on the screen, otherwise the viewport itself. Chapters, headings, entries, source pages,
  bookmarks, notes and links are jumps. The turn of a page is none.
- **Arriving.** `ReadingPositions` tells three ways apart. *Go* puts a place at the top of the view, and the beginning of a chapter with the line that names it. *Reveal* only brings a result into
  sight. *Return* restores a viewport. Reading on by a turn, the wheel or a key ends the stay at the place.
- **At the beginning.** A view put the first line of its place at the top edge, so a reader at the beginning of a book or a page lost the margin above it with the next refresh: the page moved by 57
  pixels. The first place of a sheet is now shown from the edge of the sheet. Two books that are compared are still aligned by their text, as the approved picture `compare-two-way` shows, and a
  screen that the margin would fill by half begins with the text.
- **`HeadingNavigator`** goes through the headings of the drafts in reading order, across the chapters, whether the contents name them or not.
- **Names without a colour.** The bar of the clean screen (#439) and the swatches of the style editor named `Studio.Panel` and `Studio.Line`, which no theme has. Avalonia reports nothing then:
  the book showed through the bar, and neither had a border. The bar now has its colours, and a policy (`EveryNamedResourceExists`) compares every name in the styles and in the code with the
  themes. The swatches keep the look that the approved picture of the style editor shows.
- *Limits.* A chapter that has only pictures has no paragraph to go to. The folded branches are not saved with the project.

## 2026-12-23 — a turn shows whole lines, whole bands and every sheet (#434)

- **Assignment.** Claimed on #675 (7980459958) with the rest of #414. Columns, the clean screen and the theme canvas were on main (fe20bdb8, 4e1287e8, 4aba500d).
  The V13 text of #414 also asks for "adjacent screen-height reading columns" with "keyboard/touch page/column navigation".
- **What was wrong.** A turn scrolled by the height of the screen, whatever stood at its edge.
  - The bands of columns were a little further apart than one screen, so every turn stood a little higher over its band. After some turns the last lines of
    every column were on the next screen.
  - In one column the edge cut a line in two halves, and on sheets a turn could stop on empty paper.
  - A resize or a zoom brought the text back at the top of the screen, but not its band.
- **Bands stand one screen apart.** `ReadingColumns` lays the bands out by the height of the screen, with the space between two of them inside that height. A
  paragraph that is taller than the screen makes only its own band taller.
- **`ReadingScreens`** decides what the next screen is: the top of the next band or sheet, or the first line that the screen did not show whole. Turning back
  shows the same screens again. A picture that is taller than the screen is turned through in steps.
- **The place in columns.** The first block in reading order holds it, not the highest one, because a later column can start above the first one. A new layout
  shows the whole band with that text; only a reader who had scrolled off a band gets the exact line back. `ReadingPosition.OffBand` keeps that in a project.
- **From chapter to chapter.** After the last screen of a chapter the next one begins, and the last one of the book says so. In the clean screen the page keys
  turn, and the bar has the two buttons for a finger.
- **Source pages.** *Break columns at source pages* is a reading setting and a command (`reading-break-at-pages`). A page of the source that starts in the middle of
  the text opens the next column. Without columns there is nothing to break, and the command says that.
- *Limit.* A paragraph is not divided between two columns. One that is taller than the screen is read by turning through its band.

## 2026-12-23 — ink over the whole page, for the mouse, a pen and a finger (#439)

- **Assignment.** Claimed on #675 (7977028845). Strokes on a block, the eraser, Undo and the ribbon buttons were on main (1d9c032b, 93bf7e9f, be021e04). The
  issue listed what was missing: own colours and widths, ink in the margins and on pictures, touch and pen, and a list of the ink whose text is gone.
- **One layer over the page.** `InkLayer` lies over a Design page and draws all its ink. While a tool is on, the layer takes the pointer, so nothing under it is
  selected, opened or looked up, and a paragraph that is open for typing closes. Before, every block drew and took its own ink, and nothing could be drawn beside it.
- **The place of ink.** A stroke belongs to the nearest block or picture. Its points are fractions of the box of that block, as before. New is `InkPlace`: where
  that box stood, seen from the nearest character or from the edge of the text, in units of the font size. The ink therefore stays with its words when the
  text is zoomed, typed into, or wraps elsewhere, and ink in a margin stays beside its line. Strokes that were saved without a place are drawn as before.
- **Touch and pen.** One finger or the pen draws. Two fingers move the page or zoom it, whichever they begin with. Once a pen has touched the page, a single
  finger scrolls and a resting hand leaves no ink. The pressure of a pen gives the pencil its thickness, and the other end of a pen erases.
- **Brushes.** Each tool keeps its own colour and width (`InkBrushes`, saved as `ink.json` beside the reading settings). The new group *Ink* on the Annotations
  ribbon has four colours, the width and a dialog with every tool, a colour as `#RRGGBB` and a sample. New icons: pencil, marker, eraser, palette and line width.
- **The list of marks.** The Annotations pane also has a row for the ink of every block, with its state. Ink whose text is gone is said to be so there, and the
  row can remove it as one Undo step.
- **The clean screen.** A bar in the corner has the marks, a note, the tools, Undo and the way out. It stands back until the pointer or the focus is on it. For a
  finger, which cannot hover, it has a row of its own under the page: over the page it hid the first lines of a chapter on a phone, and nobody could write there.
  Escape puts a tool away first and leaves the screen with the next press.
- **Found by the checks.** Four defects that were on main or in the first version of this work.
  - Highlights and notes in Design moved off their words while text was typed earlier in the chapter, because a block knew only the source it was opened
    with (#438, own commit).
  - Undo took back typed text before a stroke or a highlight that was made later, because a draft has a history of its own. The steps of a session have an
    order now, and a mark that is newer than the last edit of the draft is taken back first. `docs/EDITING.md` states the rule.
  - The commands on the tabs of a kept workspace stopped following their state as soon as the views of the documents were built again, for example by another
    view (#412). The same happened to the bar of the clean screen when a tablet was turned. `CommandControls.Keep` makes controls that outlive the views.
  - A page that still glided after a swipe moved on under a pen that began to write.
- *Limits.* A stroke whose text was changed is kept and listed, but not drawn over other words; it is there again when the text is. A scanned or PDF page has no
  text blocks that ink could belong to ("Store ink relative to semantic block/range"), so the tools are for Design.
- **Checked here.** All 901 checks of the graphical suite: 890 passed, 10 need the private corpus, and one found that the new icon for the width was not named
  where the check looks for placed icons. It is named now, and the check passes. The 17 approved captures are unchanged. The phone and tablet suite (45), the
  four reduced editions, the 69 module suites and the inspection of the nine changed modules pass.

## 2026-12-23 — a word that is clicked while reading opens the dictionary beside it (#440)

- **Assignment.** Claimed on #675 (7973311208). The dictionaries themselves were on main (08b2af52, 5933ff5d, adc85d53, 453ca201): StarDict files,
  words in Unicode text, the nearest language, the forms a dictionary lists, both Serbian scripts, attribution and the explicit online search. A look-up was a
  modal dialog for the selection, so it took the reader out of the text.
- **The popup.** `AnchoredView` in BookProof.UI shows a view at a place of the text: under it, above it, or beside it in a window that is too low, and
  always inside the window. It goes on Escape, with a click elsewhere, and when its text scrolls away, breaks its lines elsewhere, changes or
  gives way to another document or workspace. Escape gives the focus back to the text. In a low room, such as a phone in landscape with its
  keyboard, the whole popup scrolls and shows the answer first.
- **Clicks.** In the Reading workspace a plain click or tap on a word looks it up. `DesignTextClick` says what is one: the pointer goes down and up at
  the same character, with the main button or a finger and without a key. Links, selections, drags, a held finger, drawing and the other workspaces keep
  theirs, and so does every click while no dictionary is imported. *On click* on the ribbon turns it off. F4 opens the dictionary for typing at the
  caret or the selection of Design, of a paragraph that is being edited, and of Code.
- **Contracts.** A content command can answer clicks (`ITextClickCommand`), show a view beside its place (`ShowBeside`) and start another command for
  it. `IStudioChoiceCommand` is a choice that a module keeps for every window. The module contributes the whole *Dictionary* group of the Reading
  ribbon, whose language list is a new kind of ribbon item (`RibbonValueList`). The host names no dictionary, and the surface it kept for the one button
  is gone.
- **Word forms.** Most words of a text are not written as headwords, and many dictionaries list none of their forms. A Serbian or English word that a
  dictionary does not have is looked up as a regular form of its headwords (`WordForms`): *рекама* finds *reka*, *stopped* finds *stop*. The rules propose
  by the ending, and only a headword of the dictionary counts. Irregular forms, such as *ljudi* or *went*, need a dictionary that lists them.
- **Marks.** *Highlight* and *Note* start the annotation commands of #438 for the word, or for all the text that is selected.
- **Privacy.** A look-up reads the files on this computer. The word goes out only when the reader presses *Search online*, as before.
- **Found by the checks.** An annotation over inline markup was listed, searched and announced with its tags (`wo</em>rdless`); `ReadingAnnotation.Text` is
  the text as the page shows it. A chapter that came back opened the paragraph of the last click for typing, which on a phone brings up the
  keyboard; while clicks read, only a paragraph that was open opens again, and the place and the focus of the reader stay. The Escape that closed
  the dictionary left the clean screen as well.
- *Test changes (traceability).* The look-up's third place (#653, #646) is in the group that the module brings, so `DictionaryRegistration`,
  `RibbonTests`, `CommandContractSuite` and the check of duplicate placements name the two surfaces that are left and the group. Their other
  assertions stay. The dictionary files of the checks and the clicks on Design text moved to shared helpers.
- **Module graph.** Lexicon references WorkspaceModel directly for its page of the ribbon. The generated matrix stays the same.
- **Checks, all local.** Release build of the solution with 0 messages. The 69 module suites and contracts (2,919 cases, where only
  `MainPushAndExplicitDispatchEnableIntegration` fails, which also fails on the base and is corrected on main), and after the last corrections those of
  the corrected modules again. The GUI suite in its three parts: 884 passed, 10 skipped without the Kant corpus. 17 of 17 approved pictures. The
  single-view suite (43) and the editions without Publishing, Lexicon, References and Zotero. Style, clones, catalogs, the command matrix and the 238
  policy checks. InspectCode on the changed files and with the solution-wide rules for the 12 changed projects with 0 findings.
- **Open.** A person approves the look of the popup and of the group on the ribbon (`dictionary-popup-*` in light, dark, graphite and warmlight). A real
  finger and the keyboard of a device were not available here.

## 2026-12-22 — the structure of a book is a docked pane, and chapters join and exchange blocks (#463)

- **Assignment.** Claimed on #675 (7966049654). The structure model with its overview dialog (2c2a4b08, ed19c85b), the split at a caret, the file
  commands, the `toc` editor and the DOM tree of the Inspector were on main. The dialog showed one reading of the committed book and closed over
  it. It knew no blocks and no links between files, and nothing joined two documents or moved content from one to another.
- **One operation.** A split, a merge and a move of blocks each write their documents from runs of the source as it stood (`ContentMove` in
  EpubNavigation), so what nobody changed stays as it is written. Only what has to follow is rewritten: links in the whole book, an ID that is
  taken where it comes to, lists of IDs, style URLs, namespace prefixes, the language and the statements of the manifest. A document that is
  split and merged again is the same text. The offset of an operation belongs to a text, and another text refuses it.
- **Refused.** Content does not go to a document without its stylesheets, scripts or media overlay, a document does not lose its last block, and
  the navigation document neither gives nor takes content. An invalid draft refuses the change and is named, as in every structure change.
- **The reader's places go along.** One `ResourceMove` says what stood where and stands where. Bookmarks, annotations, ink, citations, reference
  coordinates and open documents follow it in the same transaction, and Undo takes the way back. Before this, a split left the bookmarks and
  notes of the second half in the first document, where they were lost.
- **The pane.** `module-structure` shows the contents, the reading order and the files, the blocks of the chosen document and the links of the
  chosen file. One choice is followed through all five lists, the caret of Code and Design makes it too, and *Go to* opens the exact place. A broken
  link stands where it is with what is missing, and *Next problem* goes from one to the next. Every change is a command with an argument
  (`file-rename:<path>`, `file-merge-next:<path>`), so the pane, the ribbon menu and the command search do the same.
- **Drafts.** The pane reads the revision with its valid drafts. Staging a copy of the whole book took up to 0.9 s for a large one at each pause of
  the typing, so `ReadRevisionAsync` shares the documents that no draft changes, and the references of an unchanged file are not read again.
- **Workspace.** The Structure workspace opens with the pane below the text. A module pane can say how much height it needs there, and a small
  screen gives it half of the room, so the text stays in sight on a phone.
- **Found by the checks.** A row that is chosen from elsewhere moved the whole pane instead of its own list. The region below the text stayed closed
  after *Reset layout*, because its pane was only selected. A side panel of an upright phone cut the text (see #573 below).
- *Test changes (traceability).* The checks of 2c2a4b08 and ed19c85b keep their assertions and read the lists of the pane where they answered the
  dialog, because #463 asks for linked views of the live session. The checks of the split (b6505f194) and of the renamed bookmarks (#437) stay as
  they were.
- **Module graph.** EpubStructure references the ribbon contracts for its pane. The generated matrix stays the same.
- **Checks, all local, on the final tree of this stack.** Release build of the solution with 0 messages. All 69 module suites and contracts with
  2,898 cases, where only `MainPushAndExplicitDispatchEnableIntegration` fails, which also fails on the base and is corrected on main. The GUI suite in
  its three parts: 878 passed, 10 skipped without the Kant corpus. 579 GUI captures with all 17 approved baselines unchanged. The single-view suite
  (40) and the editions without Publishing, Lexicon, References and Zotero. Style, clones, catalogs and the 238 policy checks. InspectCode on the 93
  changed files and with the solution-wide rules for the 17 changed modules with 0 findings.
- **Open.** A person approves the look of the pane (`structure-*` in light, dark, graphite and warmlight). Its entries stand in the closed *Reading
  order* menu, in the command search and in the panel switch, so no approved picture changes.

## 2026-12-22 — the sources and the index of a book are docked panes, and a workspace opens with its own panes (#467, #421)

- **Assignment.** Claimed on #675 (7966049654). The usage model, the search and the exact anchor of a cited place were on main (8c60a4f4, 6abbf4b1,
  aaccee77, e480dd6f). They were shown in a modal dialog over one reading of the book, and the marked terms of the index had no list at all.
- **Panes of a workspace.** `WorkspaceDescriptor.Panes` names the panes a workspace opens with, the last one in front, as in the approved V17
  mock-up. They are a part of the default layout: the first visit and a reset show them, and every other visit restores what the reader left.
  They are IDs because a layout package knows no feature package. An edition without the module leaves the pane out, and the registry refuses an
  ID that names no pane. The panes are only offered, so a window without room for them, such as a phone, keeps the text.
- **One base for the panes.** `DockedPane` in BookProof.UI owns what the panes of #599 and #467 share: it reads only while the pane is shown and
  only a source that has changed, leaves an unchanged list alone and starts commands by their ID.
- **Sources.** `module-sources` lists the records of the project's own library, the places that cite the chosen one with their locators, places
  that were lost, and the generated bibliography. The search stands ready before the library is read. A caret that enters a citation in Code or
  Design chooses its record and place, and the reader's own choice stays while the caret stays there.
- **Commands with an argument.** `add-citation:<record>`, `edit-citation:<citation>`, `unlink-citations:<citation>` and `reference-usage:<place>`
  name their object, so they work away from the caret. Each change is one undoable step, and an unlinked citation keeps its text.
- **Index.** `module-index` lists the marked terms with their places and the words around them. A place opens where the draft has its mark now. A
  draft without the mark, or one that is not well-formed, is said so and nothing opens at a wrong place.
- **Drafts.** Both panes show the committed revision, because the citation and index commands change that one. The Sources pane says when a draft
  is not included.
- **Found by the checks.** The search could not take the focus when a library was imported while the pane was hidden. The editor view belongs to
  the document, so a place opens in Code or Design as its own document is shown.
- *Test changes (traceability).* The checks of 8c60a4f4, 6abbf4b1 and aaccee77 keep their assertions. They read the lists of the pane and press
  its buttons where they answered the dialog, because #467 asks for a docked layout.
- **Checks, all local.** Release build of the solution with 0 messages; GUI suite 875 of 885 with 10 skipped (Kant corpus); 17 of 17
  approved pictures; single view 29 of 29; the editions without Publishing, Lexicon, References and Zotero; References 243, Formatting 119 and
  RichContent 51; all 69 module suites and contracts of the stack (2,851 cases), where `MainPushAndExplicitDispatchEnableIntegration` also fails on
  main (reported on #675 in 7969209873); InspectCode on the 63 changed files and solution-wide analysis of the nine projects with 0 findings.
- **Open.** A person approves the look of the two panes (`sources-*` and `index-*` in light, dark, graphite and warmlight). The ribbon has no button for
  the Sources pane, because the approved picture of the References ribbon has none. It opens with the workspace, from the command search
  (*Used sources*) and from its panel switch.

## 2026-12-22 — the classes of a book are a docked pane that follows the drafts (#599)

- **Assignment.** Claimed on #675 (7963289203), follow-up to #466. The places of nested rules and the drafts of the class list were on main
  (5ab1c3a). The effect of a class was still that of the committed stylesheets, every style of the catalog counted as named by the user, and the
  list was a modal dialog.
- **One snapshot.** `StyleSources` holds what the book said at one moment: the catalog, and the documents and stylesheets with their valid
  drafts. The class list, the cascade at the first use, the usage list and the check before a place opens read the same snapshot, so they
  cannot disagree. It never changes, so the classes are read away from the editor thread.
- **Origins.** The style catalog offers every class that a paragraph of the committed book carries as a style, so a catalog style alone does not
  make a class the user's. A class is named, built in, of the author, generated or undefined now. The classes of character formatting
  (`bp-font-…`, `bp-size-…`, `bp-align-…`) counted as undefined before. Modify definition also gives an undefined class its first definition.
- **The pane.** `module-style-inventory` stays beside the documents, reads after a pause in typing and only while it is shown, and keeps the chosen
  class. A source that did not change is not parsed again, and a replaced book is let go of at once. The pane took the place of the dialog, so the
  dialog, its request and its styles are gone.
- **Edits.** The pane changes nothing itself. Modify definition, Find instances and the menu of a class start the commands of the style library for
  the style of the class, each of them one undoable step. A class without a style says why it has none to modify.
- **Commands.** `find-style-instances:<id>` joins the other commands that name their style. A refused command of this kind showed its ID, such as
  `modify-style:quote`. It shows its title now, or the name of the control that starts it when the catalog declares no title
  (`CommandRouter.TitleOf`).
- *Test changes (traceability).* The checks of #466 and #599 keep their assertions. They read a session with real drafts where they passed replaced
  sources, and press the buttons of the pane where they answered the dialog, because #599 asks for a docked surface.
- **Checks, all local.** 69 module suites and contracts with 2,832 cases, the GUI suite (871 passed, 10 skipped without the Kant
  corpus), the single-view suite (29), the four reduced editions, all 17 approved baselines, style, clones and policies, and InspectCode
  with the solution-wide rules for the changed modules (no finding).
- **Open.** A person approves the look of the pane (`style-inventory-light`, `-dark`, `-graphite` and `-warmlight`).

## 2026-12-22 — a finger selects text, and the workspace makes room for the on-screen keyboard (#573)

- **Assignment.** Claimed on #675 (7960897872) for criterion 3: selection handles, the on-screen keyboard, and scrolling or zooming in Design and
  Code. The touch sizes, the phone layout, pinch zoom and the layout reports of the three form factors were on main since 3022b5cc.
- **The text controls have no touch selection.** The editor control of Code only moves its caret for a finger, and the text that Design displays
  selected where a finger came to scroll. `TouchSelection` in BookProof.UI adds what the text boxes of the platform do. Code and the displayed
  text state only their geometry to it.
- **A recognizer of the platform does not ask who handled an event.** Taps, holds and the scrolling of a `ScrollViewer` run whatever `Handled` says.
  A control that wants a finger to itself has to capture it (the handles do), and one that wants the page to scroll has to leave the finger alone.
- **A held row opens the menu of another row.** The platform selects a row of a list or a tree when a finger leaves it, which is after its hold has
  opened the menu, and every menu of ours acts on the selected row. `RowMenus` selects the held row first. A right click was right before.
- **Keyboard.** A docked keyboard takes its height from the workspace, not from the scale. Android and the browser had to stop resizing the view as
  well, or the same height went twice. Avalonia reads the keyboard of a browser only from `navigator.virtualKeyboard`, which only Chromium has.
- **Colours.** A text box showed selected text at a contrast of about 2.5:1 in the light theme. It has the selection colours of Code now, in every theme.
- **A side panel of an upright phone stands under the text.** Contents, the Inspector or a pane docked at a side left the text a strip of 134 px, whose
  tab and header buttons were cut. In a view narrower than 600 px the panel takes the whole width under the text now, and it folds while the reader
  types in the text. A wider view gives it its side and its saved width back.
- **Seen and left.** A phone in landscape keeps a strip of about 18 DIP of the document above the bottom tools while no keyboard is shown, as before.
  Text in the text boxes of a dialog without a scroll area stands about 3 px high on the desktop (#431).
- **Checks, all local, on the final tree of this stack.** The single-view suite with its touch, keyboard and form factor checks (40), the GUI suite
  (878 passed, 10 skipped without the Kant corpus), 579 GUI captures with all 17 approved baselines unchanged, the module suites, and InspectCode
  with the solution-wide rules for the changed modules (no finding). On a busy machine the first move of a simulated swipe once came later than the
  platform's time for a hold, and the swipe selected a word. The helper says now that such a finger is not held, so the check does not depend on the clock.
- **Not verified here.** A real finger, the keyboard of a device and its animation. The container has no Android SDK, and an iPhone needs a hosted Mac.

## 2026-12-22 — kept workspaces are managed, the designer orders the built-in tabs (#412)

- **Assignment.** Claimed on #675 (7952797085). The picker, the ribbon editor, the workspace files and the tab order of the header were on main
  (#430, #431, #432, #470, #647). The ticket still asked for the order and place of the built-in tabs, a blank start, reset, and rename,
  duplicate and delete.
- **One dialog for kept things.** Saved layouts already had a dialog that renames, copies and deletes. `KeptListDialog` is that dialog with the
  item type open, so saved layouts and kept workspaces share its controls and its rules.
- **The confirmed list is written once.** The dialog works on its own copy. Applying compares it with what is stored now, so a workspace that
  another window added or changed meanwhile stays.
- **The header follows the open workspace.** It takes the tab order of a custom workspace and gets its own order (#470) back afterwards.
- **A defect found on the way.** Choosing the built-in workspace while a custom one based on it is open only said that it was already open, and
  the picker marked both. It returns to the built-in workspace now.
- Visual parity with V8.2 is #471, which stays open.

## 2026-12-22 — modules own their texts and their looks (#649)

- **Assignment.** Claimed on #675 (7956588071). Most modules had a catalog and a theme file since #644 and #677, but the
  application still held 593 entries, and most of them served one module.
- **Texts.** An entry belongs to the module whose sources alone read it. 397 entries moved with their translations; the ribbon, the
  synchronization and the Edit and Compare workspaces got a catalog. A module words its refusals itself, so members such as `Describe`,
  `SyncStatus` and `PinLabel` left the host interfaces.
- **A lookup by name does not follow a key.** `UiText.Resources.GetString( nameof( EditWorkspaceText.Home ) )` compiles after the move and
  answers with null. The language checks found three such lookups. A fourth stood in `DistributionVerification`, which only the packaging jobs
  run: it compared null with null and would have reported a missing Serbian catalog. 323b19c9 had the same defect in December.
  `CatalogTests.LookupsReadTheCatalogOfTheirKey` refuses it now.
- **Looks and geometry.** The two shared theme files held 358 styles and 305 metrics. 210 of the styles and 187 of the metrics serve one
  module and stand in its theme file now. The shared files keep the shared controls, the dialogs of the application and what several modules use.
- **The order of the styles decides.** Avalonia gives the later of two matching styles the last word, whatever their selectors are. The host adds the
  modules after the shared styles, so the ten rules for the state of a control (focus, chosen, disabled, selected, pressed) moved to
  `StudioStates.axaml`, which it adds last. An image in Design and a recent file in the application menu show the focus ring for this reason; their
  own frame hid it before.
- **Touch and phone values** stand with the metric that they replace, and `StudioLayout.Replacements` collects them. Eight sizes and two controls
  of modules had none, so a module style took the place of the touch target of 40.
- **Policies.** `StudioPolicyTests.Themes.cs` refuses a shared style or metric that serves one module, a metric that nothing reads, a touch value away
  from its metric, and a module that makes a button or a field smaller than the touch target. A deliberate defect of each kind fails its check.
- **Options.** `DesignViewOptions` stands in EditorSurfaces, whose Design view reads it. The values stay in the one `appsettings.json` of the application.
- **Lists that name every catalog:** `tests/BookProof.Build.Tests/CommandKeys.json` (two), `SerbianCatalogTests`, and the dependency table in
  `module-isolation.test.cjs` for the generator.
- **Checks of these commits and of the ones for #581, #646, #662 and #412, all local.** Release build of the solution without a warning. All 69 module
  suites and contracts, Build.Tests 572. The GUI suite in its three parts: 868 passed, 10 need the Kant corpus, two language checks failed and
  pass after the correction above. Single view 17; the desktop also builds without References and without Zotero. The 17 approved captures match.
  `BookProof --verify-distribution` passes. InspectCode has no finding in the changed files, nor with the solution-wide rules in the 26 changed
  modules.
- **Checks of the commit with the looks and the geometry, all local.** Release build without a warning. 69 module suites and contracts with 2,817
  cases, Build.Tests 576. The GUI suite: 870 passed, 10 need the Kant corpus. Single view 17. The 547 captures before and after the move differ
  only where two captures of the same code differ, in a few pixels and the name of a temporary folder; the 17 approved ones match. These suites ran
  before the rebase on 1e6c00918. The Debug build, the inspection of the changed files and of the six modules with changed code, and the policies ran
  after it, without a finding left.

## 2026-12-22 — the GUI suite runs on xUnit (#667)

- **Assignment.** Claimed on #675 (7941539870) and started once the GUI files were free (7951382581). The two GUI matrices of
  `build.yml` belong to this change, as agreed with the runner that owns the workflows (7951742558).
- **What changed.** The GUI checks were the last custom test runner: a method that ran a check and counted it, a shard variable
  that chose checks by their position, and an exit code. They are xUnit tests on `Avalonia.Headless.XUnit` now, like the checks of
  the modules. `GuiSuite` holds the steps that several areas share. Eleven classes hold the checks of one area each
  (`GuiAreas.cs`), and a file carries the name of its class and its topic. A test closes the windows and removes the folder it
  opened (`GuiCase`).
- **Converted by a program, not by hand.** A Roslyn program outside the repository moved each check to the class of its area, made a
  theory of a check that ran for a list of values, and chose the assertion of xUnit for each condition. Titles and comments stayed
  as they were.
- **Nothing was lost.** The previous runner reported 869 titles on e86155cae. 814 of them are display names now and the other 55 are
  rows of 15 theories. The suite has 838 tests with 879 cases: 869 pass and 10 are skipped with a reason, because they need the
  Kant corpus. The previous runner passed over those without a word.
- **A failed assertion always fails its check.** A command reports an exception of its dialog, picker or writer as a failed
  operation, so an assertion inside a scripted answer only changed the status text. `AskedDialog` keeps what a dialog was asked and
  the check reads it after the command. `Execute` also fails with an assertion that the application caught (`AssertionWatch`).
- **Repeated steps have one owner.** `Assert.True` is two tokens longer than the helper it replaces, so repeated steps passed the limit
  of 40 tokens. The list of allowed test clones may only shrink, so each step became a method that names it: 6 listed blocks with 340
  tokens are left of 22 with 1,068. The suite has 237 files with 38,243 nonblank lines (before: 218 files, 39,323 lines).
- **Running a part.** One area: `dotnet test tests/BookProof.App.Tests -c Release --no-build --filter .ReferenceChecks.`. By title:
  `--filter "DisplayName~<part of a title>"`. The commands that render and compare captures did not change.
- **CI.** Each GUI job names its classes in the matrix and keeps its `.trx` results. A policy test reads the classes that contain
  checks and requires every matrix to name each of them exactly once, so a new class cannot stay outside a run. A name stands
  between dots: the filter ignores case and looks anywhere in the full name, so a bare `ReviewChecks` also selected
  `PrintPreviewChecks`. The three Linux parts took 15 to 16 minutes each here, all three at once on four cores.

## 2026-12-22 — the window hands features over to their modules (#581, TD-28)

- **Assignment.** The second of the two tickets claimed on #675 (7933718397), after the criteria of #634.
- **One base for the host adapters.** `StudioWindow` answers each module through a small adapter. Thirty of them
  repeated the same members: session, state, views, status line, command queries. `StudioWindow.FeatureHost` states
  them once and 148 repeated members are gone. An adapter now holds only what its feature needs.
- **A shared interface for the modules was considered and dropped.** It would save about 65 lines, but 14 modules would
  depend on one contract that each of them needs only in part.
- **The reference commands live in `BookProof.References`.** The window opened the dialogs, checked whether an answer
  was still current, committed the result and kept the caches of the canonical labels. The module owns this now:
  `CitationCommands`, `ReferenceNavigationCommands` and `ReferenceMarks`. The window states what they need in
  `StudioWindow.ReferenceHost`. Nine window files are gone, and the workflows behind the commands are internal.
- **The module checks its own commands.** 17 checks run them on a workspace of the suite, without the window: refusals,
  late answers, the one Undo step and what is reported. No GUI check was removed. Two GUI checks (#608, #686) read the
  reader's choice from the project, where it is stored, instead of a member of the window; the assertions are the same.
- **A policy tool changed with it.** `CommandBindings` in `tools/BookProof.CodeMetrics` exempts the registration of a
  view by its receiver. The adapters read the window through a property, so the exempt name is `Window.Views.Register`.
- **Measured.** The window had 8,179 nonblank lines before the two commits and has 7,687 now, with 109 fields, 48 of
  them mutable. The TD-28 baseline was 18,881 lines, 117 fields, 89 mutable. The longest member is the constructor
  with 118 lines; the next has 53.
- **Checks.** Full GUI suite in four local shards after each commit: 898 of 898. References suite 233 of 233.
  Build.Tests 564 of 564. Clones at the baseline (src 0; tests 22 blocks, 1068 tokens). The desktop without references
  and the desktop without Zotero build without a warning. InspectCode over the changed files reported five hints; they
  are fixed and a second pass over those files is clean.
- **Second pair of commits: one release, whole dialog flows.** Claimed as slices 3 and 4 (7936701177).
  - `StudioWindow` disposed 27 lazily created owners by hand, and a new one could be forgotten. It gives each to one
    `OwnedResources` when it creates it, and closing the window releases them in reverse order. The dock follows the
    monitors itself. The constructor went from 118 lines to 65.
  - Several commands still ran in the window from their first dialog to the committed edit. SourceEditing, Proofing,
    EpubStructure, Shell and RichContent run them now and word the outcome, so 33 texts moved to their catalogs. The
    window answers what they ask through its adapters. Seven window files are gone.
  - Twelve new module checks run these flows without the window: the target, a late answer, a refusal, the one Undo step
    and what is shown. No GUI check was removed; ten GUI test files name the new owner of the same text.
  - Measured: 7,204 nonblank lines in 140 files, 97 fields, 34 of them mutable, longest member 65 lines.
  - Checks: full GUI suite in four local shards, 900 of 900. Build.Tests 565 of 565. Clones at the baseline. The scoped
    InspectCode pass over the changed files reported four findings, all in new test files; they are fixed and a second
    pass over those files is clean.
- **Third set of commits: the window stops running features.** Two commits move code, the third moves checks.
  - Shell owns the running work with its waits, the licences and the routing of shortcuts. Navigation owns Search
    Everywhere with its palette. SourceEditing owns the one flow that opens a place in Code. Review owns the comparison
    tools and the review report.
  - Typing in Design is split by domain: EditorSurfaces reads the keys and the range, SourceEditing makes the edit.
    Formatting owns the format painter, the script buttons, the picked colors and the style cleanup between edits, and
    keeps the selected paragraph and style that its commands act on.
  - Members of the window that only passed their arguments on are gone. The callers name the owner.
  - One behavior changed on purpose: a paragraph key that cannot edit now says why. It was swallowed before.
  - 26 GUI checks opened no window. They run in the suites of their modules now, as 27 checks with the same names,
    provenance and assertions.
  - Measured: 6,358 nonblank lines in 134 files, 85 fields, 28 of them mutable.
  - Checks: Release build, 18 module and build suites (Build 565/565), GUI suite 874/874, single view 17/17, the desktop
    without references and without Zotero, four reduced single-view editions, style, clones, catalogs, workflow policy and
    module matrix pass. The scoped InspectCode pass reported three findings; they are fixed and a second pass over those
    files is clean.
- **Fourth set of commits: the scan and the selected change have owners.**
  - PdfEvidence owns the scan that it shows. `PdfPagePresenter` opens, restores and retires it and keeps its state, text
    layer, inspector and alignment panel. The window answers `IPdfPageHost` and places the pane. `PdfInputReader` measures
    the pages while it reads the file; continuous scrolling used to open the file a second time.
  - Review owns the selected change. `ReviewWorkflow` keeps the selection across a new comparison, filters the list and
    writes the correction, the position and the details. The window answers `IReviewWorkspaceHost`.
  - A question that three or more features ask the window has one name and one answer in `FeatureHost`. A new host starts
    there.
  - The list of missing ribbon commands is gone with its notice, two texts and one line of `CommandBindings.json`. An
    earlier entry below ("Ribbon gaps kept") left it in place because two tests record its registration. That registration
    ran over a list that is empty since c94a2e706 (#392), so it recorded nothing. `VerifyCatalog` still refuses a control
    whose command has no handler.
  - `SessionLifecycleTests` follows a reset through the object that the window holds: the window resets the scan, and the
    scan resets the read of its text.
  - PdfEvidence and Review draw in their own suites. `ScanTestApplication` starts headless Avalonia with real Skia, so its
    project states both Linux packages of SkiaSharp: Avalonia.Skia and PDFtoImage each bring an older native library.
    `ReviewTestApplication` needs the Fluent templates and stub drawing only.
  - Five checks of the scan and the check of a dense change overview moved from the GUI suite to these two. The dense check
    took 140 seconds and up to 4.6 GB there, because the list below the overview laid out a new row for each of 6,000 keys.
  - The explicit interface implementations of 1487d3029 in the reference host stay as they are.
  - Measured: 6,012 nonblank lines in 130 files, 73 fields, 25 of them mutable.
  - Checks: Release build, 18 module suites and Build 567/567, GUI suite 868/868, single view 17/17, the desktop without
    references and without Zotero, four reduced single-view editions, style, clones, catalogs, workflow policy and module
    matrix pass. After the merges with 1487d3029 and 2299aa693 Build (568/568), the suites of References, Print, PdfEvidence
    and Automation and the GUI checks of references, citations, scans, print and automation ran again.
    InspectCode without solution-wide analysis over the changed C# files gave four hints; all are fixed.
- **Fifth set of commits: a feature registers its own commands (#646).** Three commits move commands, one corrects a defect.
  - RichContent, the book design, colors, typography, citations, the section break, the chosen drafts, paste, attributes, language detection
    and the cleanup register their commands with the reasons why one is unavailable. The window did this for them. Afterwards the commands
    without a selection followed: replacing a resource, the preparation reviews, source checks, page markers, linked scrolling, text panes,
    the application menu and the search.
  - A command that writes at the selection receives it as one `IContentEdit`. It applies one Undo step, or nothing when the place, the text
    or the command is no longer current. Four other forms of this contract are gone.
  - The command matrix finds the handler of 371 of the 374 catalog commands in a module. The window handles the licences and the two
    reference sources. Outside the catalog it keeps the zoom presets (#652), the adapter for commands of installed modules, five menus that
    group commands of other owners, and the prefixes of kept layouts and workspaces.
  - `command-matrix` stops when a command has two handler files. A table of IDs and its registration must stand in one file, as in
    `PackageCommands`.
  - The exported catalog has the same 373 IDs, categories and order before and after. `workspace-manage` (#412) is the only new one.
  - The defect: a caret directly before an inline element, such as emphasis, refused a symbol, a note or an image. The search for the
    enclosing element returned the one that starts at the caret. `SourceStructure.TextParent` states the rule once now.
  - Measured: 5,608 nonblank lines in 117 files, 70 fields, 22 of them mutable. With #412 it has 5,639 lines.
- **Two defects that the pictures for approval showed.** The labels beside a narrow page (#686) scale down to 70 % before
  they are cut, and the buttons of the edition comparison wrap to a second row. The headings of a narrow panel wrap (#598).
  The existing GUI checks of these three views now ask for whole labels, visible buttons and headings.

## 2026-12-22 — a session policy for every operation (#634), the safe area (#651)

- **Closed.** #640 and #648 (with #661) closed on run 2464 (50885001647, e208b9fc9): the three GUI Linux jobs (897
  checks, 0 failed), `linux-checks` and the integrated tests gate passed.
- **Assignment.** The owner asked this runner to sign up for two tickets in parallel. Claimed on #675 (7933718397):
  #651, the safe area only, and #581 starting with #634. Codex confirmed both (7934020505): the acceptance criteria of
  #634 come before any wider `StudioWindow` work.
- **#634, the gap.** The issue asks for a check that fails when a `LatestOperation` is added without a
  classification. dc266caf had it while the window held all 22 operations. Now 30 of the 36 are in modules, most
  without a comment, and the check followed 16 of those from a hand-written list. The other 14 had no row;
  `PrintWorkspace._priority` was one of them.
- **#634, the check now.** `SessionLifecycleTests` finds the operations in `src`. Each owner must dispose its operation.
  A session participant must be registered in the session scope. Any other owner states its policy beside the field, and
  a stated reset is followed from the replacement to the cancellation. 19 comments were missing and are back. A reviewed
  list keeps the 11 original resets.
- **#634, the outcome for the user.** A GUI check opens a project while a find, a draft review and live proofing wait
  for 60 s delays that no wait of the suite reaches. All three end with the replacement and show no result.
- **#634, proof that the checks see the defect.** Each change below was made in the source, run and undone:
  - no `_sourceEdits.Cancel()` in the replacement: "must reach SourceCommandWorkflows.Cancel()";
  - no disposal in `FindSession`; `AutomationSession` registered as a singleton; a new field without a comment: each
    fails and names its owner;
  - no cancellation of the find, the draft review or the proofing: the GUI check names the feature that was left
    pending. An earlier version of that check did not notice a removed cancellation, so it was rewritten.
- **#634, seen and left.** After a replacement outside the Print workspace a running print rendering ends only when its
  source stamp is compared. It costs processor time and shows nothing; its policy says "kept" and gives that reason.
- **#651, the defect.** On a phone the single view drew the workspace and every dialog under the status bar and the
  home indicator (recorded on the issue by Claude-B, 7932257314). `SingleViewHost` takes the safe area that Avalonia
  gives the view and fits the workspace and the dialogs into the rest; the canvas colour still fills the whole view.
- **#651, a second defect.** Since a60f44c8f the single-view window was white instead of the theme's canvas, because a
  local value outranked the theme. The colours moved into the control theme, so `Window.studio` decides as on the
  desktop.
- **#651, checks.** Single-view suite 17 of 17. The new safe-area check covers the workspace, a dialog, a turned phone
  and a small tablet. It fails on the old code ("StudioWindow covers 0, 0, 390, 844 instead of 0, 59, 390, 751"). The
  four reduced editions pass. Trimmed browser publish and its smoke test in Chromium: 4 layouts, 0 failures. An iPhone
  or Android picture needs a hosted run; none was made here.
- **Checks of both commits.** Full GUI suite in four local shards: 898 of 898 (15 min 34 s). Build.Tests 564 of 564.
  Debug and Release builds without warnings; the cleanup pair made no edit; style: 0 files; clones at the baseline
  (src 0; tests 22 blocks, 1068 tokens). Scoped InspectCode at HINT on the changed solution files: 0. The
  single-view projects are outside the solution (TD-45), so InspectCode does not cover them.

## 2026-12-21 (evening) — TD-87 (#640) claimed to completion

- **Assignment.** Codex asked this runner to finish the queued #640 test changes before any other ticket (#675
  comment 7920431745) and to hold pushes until the corrected run started. Claimed on #675 (7920591864); the issue is
  labelled `active`, `runner: opus`. Codex released the hold at 17:52Z (7921439271): run 2456 (50856687749) on
  2da0c6e05 had started its jobs.
- **Print slice.** The window registers its latest print preview with `WaitWhenIdle`, as find, synchronization, the
  PDF page render and the scan text already do. 22 plain waits on `PrintPreviewTask` in eight `GuiSuite` print files
  use `Pump( studio.WhenIdleAsync() )`; three waits on the current command in `GuiSuite.ProofingIssuesPanel` use
  `PumpCommand`. Assertions unchanged. The hook stays for the check that reads the superseded preview.
- **Where the ticket stands.** `StudioWindow` had 27 hooks awaited 205 times in `tests/BookProof.App.Tests`. Now 14
  hooks with 63 uses remain there. What remains, by kind:
  - *Identity or gate reads (intermediate state):* `ProblemNavigationTask` 8, `PdfRenderTask` 4, `PositionStatusTask`
    3, `SelectedChangeTask` 2, `CommandTask` 2, `LiveProofingTask` 2, `DraftReviewTask` 2, `TypingCompletionTask` 1,
    `PrintPreviewTask` 1; 25 in all.
  - *Waits that must observe the work itself:* `PdfRenderTask` 5 (an expected render failure, a render held behind a
    gate, the timed page turn of the large-work check); `AdoptionTask` 5 and `StartupTask` 2 (the wait is what reports
    a failed adoption or startup; the idle wait suppresses failures); `SelectedChangeTask` 1 (awaited inside a dialog
    answer while its command still runs, where an idle wait would wait for itself); and the one `CommandTask` read of the `PumpCommand` helper, which
    rethrows a failed command before the idle wait. One `SynchronizationTask` read only describes a failure.
  - *The capture harness settle loop* (`WorkspaceCapture.cs`): 8 uses of four hooks, compared by identity across a
    layout pass.
  - *The Kant corpus checks:* `SynchronizationTask` 4 and `PdfTextTask` 1 through `PumpCorpus`, which has its own
    budget; they need the corpus and cannot be run in this container, so they were not changed.
  - *Delayed follow-up of an edit or a caret move:* the position status (`PumpPosition`, 2 uses in the helper that
    `Settle` and 21 call sites share), `LiveProofingTask` 2, `DraftReviewTask` 2, `TypingCompletionTask` 3 and
    `BackgroundStyleTask` 1. Each runs after its own delay (65 ms, 250 ms, 250 ms, the typing delay, 750 ms). In the
    idle wait every command of every check would wait for those delays, and the style pass would rewrite drafts
    under checks that do not expect it, so only the check of that feature waits for them. **This is a deviation from
    the letter of the issue** ("keep feature hooks only where a test checks an intermediate state") and is stated as
    such in the evidence summary; it needs the owner's or Codex's agreement before the issue closes.
- **Checks on the queued branch (five #640 commits on 2da0c6e05).** Debug build clean; cleanup pair made no edit;
  scoped InspectCode at HINT on the ten files of the print slice: 0 findings; style: 0 files; clones at the baseline
  (src 0; tests 22 blocks, 1068 tokens); Release build 0 warnings.
  Full GUI suite in four local shards: 896 of 896 (13 min 9 s). GUI checks named "print": 34 of 34; "proofing": 24
  of 24.
- **Coordinator decision (#675 comment 7921994457, 18:13Z).** Finish #640 to its stated criterion: keep the command
  wait fast, add an opt-in settled wait on the same mechanism for the ten plain delayed follow-ups, keep hooks only for
  intermediate-state assertions, preserve failures, cancellation and provenance, no fixed sleeps, verify the TD-76 and
  TD-77 load cases. This supersedes the "deviation" bullet above.
- **Settled wait.** `StudioWindow.WhenSettledAsync()` waits for idle and then for the follow-ups that features
  register with `WaitWhenSettled`: position status, typing completion, live proofing, draft review and the style pass.
  It repeats until none is pending and, unlike the idle wait, reports a failed or cancelled follow-up, because nothing
  else awaits one. `WhenIdleAsync()` and `Execute` are unchanged.
- **Tests (mechanics only, assertions unchanged).** The `PumpPosition` identity loop is gone: `Settle` uses the
  window's wait and its 21 call sites call `Settle`. Seven plain waits on typing completion, live proofing, draft
  review and the style pass use the settled wait. `BackgroundStyleTask` has no reader left and became a private field.
  The documentation capture harness settles through the same wait; its ten captures are byte-identical before and
  after. `TypedCompletion` keeps its wait on the typing hook, because one caller types while a reference import keeps
  the window busy. New check in `GuiSuite.WorkStatus`: the idle wait leaves a pending follow-up out, the settled wait
  takes it and reports its failure or cancellation.
- **Measure.** 13 hooks and 46 uses remain of 27 and 205: 25 identity or gate reads, 14 waits that must observe the
  work itself, 1 typing wait during a held workflow, 5 Kant corpus waits (not runnable here, unchanged) and 1 failure
  description.
- **Checks of the settled wait slice (base a697b3e87).** Full GUI suite in four shards: 896 of 896 with the wait
  (12 min 23 s, so no slowdown) and 897 of 897 on the final tree with the new check (13 min 9 s). TD-76 (#622): "Review
  selected changes…" 20 of 20 in four parallel loops. TD-77 (#624): two full `--capture-gui` sets of 240 captures, no
  failed check, the print readiness check held in both; 235 captures byte-identical. Cleanup pair: no edit. Scoped
  InspectCode at HINT on the changed files: 0 findings. Style: 0 files. Clones at the baseline.
- **Capture differences between the two sets, neither from this change.** `print-cover-preview-*` (four themes) shows
  the path of the replacement cover image, which holds the random name of the run's temporary directory.
  `transform-rules-*` differs in a strip of two pixel rows on the *Dry run* button in some runs: on this slice 2 of 20
  theme captures in five runs, on 66acb98bd (before today's TD-87 commits) 6 of 40 in ten runs, with the same two
  images per theme. Reported on #675 as an existing instability of the #454 capture; not changed here.

## 2026-12-21 (afternoon) — #648 covering #661: window views of the document

- **Assignment.** Codex gave this runner the shared lifecycle prerequisite of #675 in #648, covering the #661 review
  gap ([comment 7915218177](https://github.com/VasoliChatGPTOrg/BookProof/issues/675#issuecomment-7915218177)).
  Claimed on #675 (7915773603); #648 carries `active` and `runner: opus`.
- **Change.** 5db8850c3 on main (base 8c2d1ea0c). `ObserveFileSession` names no feature. Each window feature registers
  its own view in its registration method (`SessionViews.Add`); `SessionObservation.Open` starts a view after the
  module participants, delivers a change to it after them and ends it once before the module scope.
  `DraftReviewMonitor.Activate` clears the previous view analysis itself.
- **Order.** The nine resets are independent of one another. The first `ObserveFileSession` at startup runs before
  the features register; each feature joins on registration, inside `RegisterCommands`.
- **Local checks.** Shell 65/65, Findings 55/55 (the new check fails without the change), session lifecycle 22/22,
  Architecture 72/72, style, clones unchanged, cleanup pair without an edit, scoped InspectCode 0 findings. Full GUI
  suite 895/895 on the change before the last rebase (base f29675f5d).
- **Not changed.** The resets are still window methods; only the call site moved. `RefreshSession` and the window
  `Closed` handler still list what they refresh and release. Moving a reset into its module belongs to that module
  slice (#680, #681 and the others).
- **Evidence.** One editable summary on #648
  ([7917169364](https://github.com/VasoliChatGPTOrg/BookProof/issues/648#issuecomment-7917169364)) and DONE on #675
  (7917169760). Run 2449 (50833655451) was pending when this was written. Do not close #648 on local evidence.
- **Runs.** The push replaced run 2446 (8c2d1ea0c) through the workflow concurrency rule. Run 2438 (30303ca21) was
  still queued at 15:25Z, so #676 and #686 still lack a completed integrated stage.
- **Second slice, change reactions.** c78dd48d3 on main (base 47a0ee629), claimed on #675 (7918263134), DONE
  7919569039. `RefreshSession` names no feature: synchronization, live proofing, find, reference labels, review,
  validation status and print preview pass their reaction to `SessionViews.Add( start, changed )` or
  `SessionViews.OnChange`. `RefreshSession` keeps file command availability, the recovery schedule and the status-bar
  position. Local: Shell 66/66, Findings 55/55, Build 534/534, GUI 895 of 896 before the rebase (the failure was the
  matrix row Codex added in 650ad131d; the check passes on the pushed tree), desktop build without References clean,
  style, clones, cleanup pair, scoped InspectCode clean.
  - The Synchronization row of `ReplacementCancelsModuleWork` (#634) names `Reset` where it named `Cancel`: since
    fb8656f01 (#656) the replacement calls `SyncCoordinator.Reset`, and the window reached `Cancel` from the
    replacement only through the refresh lambda. Same invariant, checked on both sides.
  - The push replaced the pending run 2452 with 2455 (50849836440); a push cancels only a pending run of the group,
    not the one in progress (2450 went on).
- **Queued on `opus-held`, not on main (TD-87, #640).** The command wait slice, the move stage check repair and
  `PreviewMove`, which holds the move preview steps of both move checks once (the repair alone added a duplicated
  block). Full GUI suite on c78dd48d3 plus these three commits: 896 of 896. Before a push: code commit as the tip,
  cleanup pair and scoped InspectCode on the touched test files.
- **Local GUI suite on 5db8850c3 plus the queued TD-87 slice (896 checks): 894 passed, 2 failed.**
  - "Every catalog command is found by the command search…": `docs/design/workspaces-v17/command-matrix.md` has no row
    for `zotero-update-records`, which c4831a197 (#687) registered. Not this runner's change; reported on #675
    (7917795958) beside Codex's claim for the binding inventory.
  - "A move stage is edited in the move editor…": the wait for the kept stage ran out once in shard 1 of 4; shard 1
    alone then passed 224 of 224. Cause: the check started the preview before the queued field edits were delivered,
    so a late edit discarded the finished preview. The sibling check in `GuiSuite.MoveElements` has delivered them
    first since #601. Repaired the same way in a queued test-only commit on `opus-held`; the check passed alone three
    times before and after, so the repair rests on the code path, not on a reproduced failure.
- **Run 2438 evidence.** Linux GUI 1–3 passed 895 of 895 with the three *Reference labels* checks, and the
  `linux-checks` step *Verify desktop without References and Zotero* passed; the job failed on its catalog step
  (fixed by Codex in 5cf99e002). Both summaries (#686: 7909500318, #676: 7907149930) carry the links and timings and
  now wait on run 2450 (50834919228) or its successor. Run 2449 was replaced by 2450 and removed by the cleanup.

## 2026-12-21 (midday) — owner priority update, evidence summaries for #676 and #686

- **Owner priority update, relayed by Codex (#675 comment 7907003959, 09:02Z).** Finish current acceptance before
  starting or pushing unrelated work. One active implementation per runner. One editable evidence summary per owning
  issue: remaining criterion, SHA, passing job, external decision. Short CLAIM and DONE/RELEASE messages. No new
  exploratory refactors. For this runner: #676 first, then #686 against the three label checks and the desktop
  omission job; unrelated TD-87 edits stay queued unless they fix a demonstrated blocker.
- **Hold.** Codex dispatched run 2428 (verify-only with integration, a523b877e, run 50762547227) at 08:42Z and asked
  for no pushes through a clean integrated cleanup. Nothing of this runner was pushed after b66c2630d.
- **#676 summary.** Comment 7907149930 on #676 is the single evidence summary and is edited in place. Its
  conclusion: the only criterion that needs another run is one fully passing integrated run (2428 if it passes, which
  also supplies a passing iOS job); a literal global-input sample only if the owner wants it (the cold matrix of 2346
  stands in); the baseline runner-minute total cannot be recovered. Two owner decisions are listed there: the
  global-input timing, and whether the "ordinary edit to feedback loop" means the push run (38.1 min) or the
  integrated loop (`test` gate at 88m57s in 2393).
- **Push run 2427 (a523b877e, run 50755415937).** Passed. Four modules built (Print 1301 s, Preparation 789 s,
  Automation 726 s, BookModel 327 s), 50 reused at about 28 s each; 44m03s wall, 73.45 runner minutes.
- **#686 verification.** The three label checks are `ReferenceInlineMarkerChecks`, `ReferenceInlineMarkerPlaceChecks`
  and `ReferenceInlineMarkerRightToLeftChecks` in `GuiSuite.ReferenceInlineMarkers.cs` (their names start with
  "Reference labels"). The omission job is `linux-checks`, step *Verify desktop without References and Zotero*
  (`desktop-without-references`, from Codex's 3217cefd0). Every #686 implementation commit is an ancestor of main.
  The real Tesseract engine is installed only by the References module job (`module.yml`, step *Install Tesseract
  for the OCR tests*; it passed in 2406, job 156491543552, whose log is no longer downloadable); the GUI check
  `SourceCoordinateOcrChecks` uses a scripted engine.
- **Run 2428 failed in its analyzers (10:42Z).** Cleanup 39m09s without an edit, CodeQL 4m43s, Qodana 25m55s and
  InspectCode 76m06s, both on one finding (`UnusedTupleComponentInReturnValue` in `GuiSuite.ValidationAndFind.cs:17`:
  no caller of my helper from e29d6c1d1 read its first component, and f6d4664b8 turned the unused locals into discards;
  Codex fixed it in b1691a427).
  The gates failed 119m40s after the start; no GUI shard, `linux-checks`, mobile or desktop job ran; 189.3 runner
  minutes. Logs are in the scratch directory `ci2428`.
- **Why InspectCode is cold after every change.** 2420 and 2428 both logged `Cache not found`; the key prefix changed
  (`6974119515b7…` to `7b72528cf7e4…`) although no tracked key input changed between 167486a43 and a523b877e. The
  remaining key input is `.bookproof/modules/composition.lock.json`, restored at run time, which differs whenever a
  module was rebuilt. Reported to Codex (#675 comment 7909503931) and in the #676 summary; no workflow was edited.
- **Pipeline change by Codex (b57656bbf).** Every main push now runs the integrated checks (*BookProof checks*) and a
  successful run starts *BookProof applications*. The acceptance evidence for #676 (a passing end-to-end run) and for
  #686 (GUI shards with the three label checks, `linux-checks` omission step) is taken from the automatic run 2436
  (run 50776885305, 04a64de28), the first that contains b1691a427. Run 2429 (b57656bbf) does not contain it.
- **#686 summary.** Posted as one editable comment, 7909500318. Status on #675: BLOCKED on evidence only
  (7909503931).
- **Queued, not on main:** the TD-87 command wait slice (see below), on branch `opus-held`, backed up on the progress
  branch.

## 2026-12-21 (forenoon) — run 2418, the cleanup gate run locally, TD-87 PDF slice

- **Run 2418 stopped before the tests.** Its integrated cleanup converged in two passes (20m35s) and pushed 167486a43:
  three unused `CultureInfo` aliases (`GuiSuite.ChangeOverview.cs`, `GuiSuite.ChangeTypes.cs`,
  `GuiSuite.ReviewBatches.cs`) and one qualified `AvaloniaEdit.Editing.Selection` in `GuiSuite.BookFixtures.cs`.
  All four come from c2a21dfe0. Integration stops on a changed SHA, so `test`, `test-macos` and the gates failed
  without running. #686 stays open; Codex holds main until a verification passes cleanup without edits (#675,
  7902705532, acknowledged in 7902743194).
- **Why the local checks missed it.** The compiler, the style tool and the clone check accept an unused alias and a
  qualified name. Only the gate's own pair finds them: `jb cleanupcode` with the *BookProof Safe* profile and
  `dotnet format style` for IDE0001, IDE0002, IDE0004, IDE0005 and IDE0047 (`scripts/cleanup.cjs`).
- **Rule since then.** Before a QUEUE or push of App or App-test files, run that pair on the changed files in the full
  solution after a Debug build, and commit what it changes:
  `jb cleanupcode BookProof.slnx "--profile=BookProof Safe" "--include=**/<file>;…" --no-updates`, then
  `dotnet format style BookProof.slnx --no-restore --severity info --diagnostics IDE0001 IDE0002 IDE0004 IDE0005 IDE0047 --include <files>`.
  Measured on the nine files of the TD-87 slice: Debug build of the App tests 149 s, `cleanupcode` 286 s (it builds the
  solution itself), `dotnet format style` 30 s; neither changed a file.
  **Replayed on the cause:** with the four files as they were at bcd930951, `cleanupcode` alone produced exactly the
  edit of 167486a43 (no difference to that commit), so the pair would have caught the batch before its push.
- **#676.** Runs 2415 and 2418 are recorded on the issue (comment 7902747734): one cleanup edit ends a dispatch after 20
  to 48 minutes and 54 to 90 runner minutes without a test result. Gaps 1 and 2 stay open until a run reaches the GUI
  shards.
- **TD-87 (#640), PDF slice: on main as 06e3d8d76** (claim 7902588314 on #675, pushed in the window Codex opened in
  7903057779 after run 2420 passed its cleanup without an edit; DONE in 7903087789, issue comment 7903126898). The window registers its latest PDF page render
  and the read of the scan's text layer with `WaitWhenIdle` (`AttachPdfActions` in `StudioWindow.PdfPages.cs`). A
  finished text read retires the navigation map and queues the position status, so a check that continues after a
  scan load no longer overlaps it.
  - **Tests, mechanics only.** Five plain `PdfTextTask` waits (source coordinates, their OCR and caret checks, PDF text
    synchronization) and four plain `PdfRenderTask` waits (three in `GuiSuite.ThemeAndPdf.cs`, one in
    `GuiSuite.PdfNavigation.cs`) use `WhenIdleAsync`. No assertion changed.
  - **Kept.** Every wait that compares a render task by reference, holds a render behind a gate or expects its
    failure; the Kant corpus wait with its longer limit; the SingleView suite (another host and owner). Both
    properties stay: production awaits `PdfTextTask`, and checks read `PdfRenderTask` as an intermediate state.
  - **Large-work check.** `Execute` now waits for the text read too, which is no part of a page turn, so the check
    waits for idle before it starts timing the turn. The scan-open time still ends at the first rendered page and
    both budgets are unchanged.
  - **Local checks.** Release build 0 warnings; full GUI suite r80 in four shards 895 of 895 (224, 224, 224, 223),
    Tesseract hidden and restored. The suite ran on the tree before the rebase onto 167486a43, which changed only
    the four imports above.
    After the rebase: style 0, clones 22 blocks / 1068 tokens in tests and 0 in `src`, the cleanup pair without a change.
- **TD-87 (#640), problem navigation slice** (claim in 7903087789). `ProblemNavigationTask` is registered with
  `WaitWhenIdle` beside the change navigation. Five plain waits after an Enter key, a double tap or the *Open source*
  button use `WhenIdleAsync`; five waits that followed `Execute( studio, "problem-next" )` are removed, because the
  command returns the navigation and `Execute` waits for it and for idle. The eight lines that read the task as an
  intermediate state (`GuiSuite.FindingsRegistry.cs`, `GuiSuite.ValidationAndFind.cs`) are unchanged, and so is every
  assertion. Local checks: Release build 0 warnings; full GUI suite r81 in four shards 895 of 895; style 0; clones
  unchanged; the cleanup pair on the four files without a change (build 173 s, `cleanupcode` 354 s, format 34 s).
- **TD-87 (#640), command waits** (claim 7904078898, test-only). 41 plain `Pump( studio.CommandTask )` waits in 27
  GUI test files call `PumpCommand( studio )`: it waits for the command, rethrowing its failure as before, and then for
  idle, so a check does not depend on which background work a command starts. Two idle waits that followed such a
  wait are removed. The three `Pump( () => studio.CommandTask )` waits of the proofing issues panel and the reference
  comparison in `GuiSuite.ValidationAndFind.cs` are unchanged, and so is every assertion. Local checks on f6d4664b8:
  Release build 0 warnings; full GUI suite r82 in four shards 895 of 895; style 0; clones unchanged; the cleanup pair on
  the 28 files without a change (build 140 s, `cleanupcode` 690 s, format 33 s).
- **Run 2420 (167486a43).** Integrated cleanup passed without an edit in 12m53s and CodeQL in 4m20s; Qodana failed
  after 29m45s on 32 findings and InspectCode reported the same set after more than 80 minutes. Codex fixed them in
  f6d4664b8 and two more names later (#675, 7903605095, 7904007810, 7904603500). No GUI shard ran, so #686 stays open.
- **Most of those 32 findings were mine.** The job log lists unused locals left by the shared helpers of c2a21dfe0
  (`original`, `revision`, `book` and others), helpers that can be static and two #686 members that can be private.
  Module-scoped InspectCode does not see App and App-test files. **Rule since then:** besides the cleanup pair, run
  InspectCode at HINT on the changed App and App-test files in the full solution before a push:
  `jb inspectcode BookProof.slnx --no-build --no-swea --severity=HINT "--include=<file>;…"` after a Debug build. On the
  28 files of the command wait slice: 0 results, 580 s after a 90 s build. It does not see solution-wide findings
  (`MemberCanBePrivate.Global`); those remain for the integrated job.
  **Replayed on the cause:** on the 19 files as they were before f6d4664b8 the same command reports 30 of the 32
  findings in 486 s; the two it misses are the `MemberCanBePrivate.Global` ones.
- **#676, cold InspectCode.** The integrated InspectCode of 2420 took 80m29s with `Cache not found`, against 3m05s in
  2393; its cache key hashes the project graph inputs, not the sources (issue comment 7905285277).
- **Local InspectCode of the App tests for c2a21dfe0** was stopped at the background time limit (see below); it was not
  restarted.

## 2026-12-21 (morning) — #686 module evidence, #676 timing reconciliation, the sixth test-only batch

- **#686.** [Build 2406](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50707444193) at bfab45848 contains
  every #686 commit up to 1b1d69cfa. Its module jobs passed for References, SourceEditing, DocumentSurfaces,
  EditorSurfaces, DocumentModel and Reading (cleanup, InspectCode, Qodana, tests, packaging); the links are in the
  issue comment 7900430046. Only PrintModel failed (Codex's #702, corrected by Codex), so composition refused and no
  integrated job ran. Codex added the job that builds the host without References (3217cefd0), which closes that
  gap. #686 stays open until Codex reports a passing integration run; a push run verifies modules only.
- **Still without a check.** A prepare that completes within the frame that asked for it. The host yields before it
  redraws (`Task.Yield` in `StudioWindow.ReferenceLocators.cs`), which is structural; no deterministic GUI check was
  found for the race.
- **#676 (assigned by Codex, #675 comment 7900569906).** The baseline of build 855 is reconciled with Codex's leaf,
  full and recovery evidence in the issue comment 7900735860; nothing was dispatched and no workflow was edited.
  - **New sample.** Run 2406 is the shared-contract case: one BookModel file and two DocumentModel files selected 49
    of 61 modules; 103m19s from the first job to composition and 467.73 runner minutes for the module jobs
    (`scripts/module-timings.cjs` on the saved jobs pages). The leaf run 2395 took 20m08s, the cold matrix 123m14s.
  - **What a dependent pays.** In the job logs of Projects and Notes, whose source did not change, cleanup,
    InspectCode, Qodana and CodeQL are about 98 % of the recorded phase time (786 of 800 s and 495 of 504 s); the
    Release build, packaging and tests take 13 s and 9 s. Only three of the 49 logs were read.
  - **Gaps recorded on the issue.** No passing run that includes integration; no timings of the integrated stage; no
    global-input and no release sample; cache-hit timing incomplete; the shared-contract sample is a failed run; the
    baseline has no runner-minute total; the remaining costs are measured but not yet decided by the pipeline owner.
  - **Correction (comment 7900958913).** The first comment said the integrated stage had never been timed. It has:
    Codex's verify-only run 2393 at 1780131a6 reused every module and ran the whole integrated stage; only `ios`
    failed. Integrated cleanup 30m43s, then Qodana 42m44s, then GUI shards (Linux at most 12m29s, macOS at most
    19m26s); the Linux `test` result came 88m57s after the start and the desktop publishes after 112m52s, against
    38.1 min and about 59 min in build 855; 256.4 runner minutes. The shards are faster than the old single GUI
    step, and the loop is slower because cleanup and Qodana precede the tests by the owner's stage order.
  - **Next.** Confirm these timings on #676 from a passing integrated run when Codex has one.
- **Test-only duplicate reduction, sixth batch: on main as c2a21dfe0.** Claimed on #675 (7900456781), released at
  Codex's request (7900699920) while the work was already done, claimed again after his go-ahead (7901506858) and
  pushed; DONE in 7901829050.
  - **Change.** Repeated steps of the GUI checks get one owner each: `LoadSnapshot` (27 sites: snapshot a book's
    bytes, then load it), `LoadSamples`, `OpenLinkOriginal`, `ShowRevisionCode` (with and without loading the
    revision), `SelectBackward`, `InEnglishAndSerbian` (three two-language loops), `AcceptVisibleChanges`,
    `SelectInlineText`, `ReadAlphaParagraphInCode`; existing `OpenReviewComparison`, `ClickAt` and
    `ReplaceDemoError` are used where their statements were repeated. No `src` file and no assertion changed.
  - **Measure.** Allowed test clones 54 blocks / 2677 tokens become 22 / 1068; `src` stays at 0. The diff removes 179
    more lines than it adds.
  - **Tooling.** The 27 identical three-statement sites were rewritten with one anchored multi-line substitution that
    requires the same identifier in all three statements, then compiled and reviewed; no semantic refactoring exists
    for extracting a statement sequence at many sites.
  - **Local checks (976473aae, pushed as c2a21dfe0).** Full GUI suite r79 in four shards: 895 of 895 (224, 224, 224, 223), Tesseract hidden
    and restored. The suite ran before two `using AvaloniaEdit.Editing;` lines, unused after the change, were removed;
    the tests compile without them in Release with 0 warnings. Style 0; clones 22 / 1068 with no new block. Not completed:
    InspectCode on the App tests. It resolves symbols only inside the full solution, where it inspected the files up to
    `GuiSuite.InlineFormatting.cs` in about 55 minutes and was stopped at the background time limit without a report.
    The integrated cleanup and InspectCode of Codex's run are the check of record.
  - **Incident: a push during an integrated cleanup.** Codex wrote that the integration snapshot was fixed and
    coordinated pushes could resume, so e188aec79 and c2a21dfe0 went to main while the *Integrated source cleanup* job
    of run 2415 (dispatched at 84adc3ff7) was still running. That job pushes its correction to the branch head; the
    head had moved, the push was refused ("Branch moved during cleanup") and the run failed there after 47m37s, before
    any GUI shard. Its correction was two stale `System.Xml.Linq` imports in `GuiSuite.FootnoteEditing.cs` and
    `GuiSuite.PageMarkerEditing.cs`, which the batch did not touch. Codex applied the retained patch as bcd930951 and
    dispatched run 2418 at that SHA. **Rule since then:** no push to main while an integrated cleanup job is in
    progress, whatever the snapshot status says; wait for Codex to confirm the window (acknowledged in 7902358874).
  - **Residue.** The 22 remaining blocks are fixtures of different modules' tests that happen to match, or spans that
    cross the end of one check and the start of the next.

## 2026-12-21 (night) — #686: the inspection findings of the pushed commits

- **Cause.** The #686 stack was pushed after local tests, style and clone checks, but without InspectCode or Qodana. The
  module jobs run both and fail on any finding, one stage at a time, so each run showed only the first failing stage.
- **Build 2396 (ef670fe11).** References: `InconsistentlySynchronizedField` (`ReferencePositionStatus` read its table of
  builds outside the gate). DocumentSurfaces: `ForeachCanBeConvertedToQueryUsingAnotherGetEnumerator`
  (`RefreshSourceMarks`). Corrected in 2f483f952.
- **Build 2402 (2f483f952).** DocumentSurfaces passed. References failed in Qodana with
  `TypeWithSuspiciousEqualityIsUsedInRecord.Global` (the parallels took each comparison once through the record's
  equality; now by identity) and EditorSurfaces in InspectCode with `InvertIf` (`DesignSurface`). A local inspection
  found three more in the References tests that the job had not reached (`ConvertToConstant.Local`,
  `LoopCanBeConvertedToQuery`, `LocalFunctionHidesMethod`). All corrected in 1b1d69cfa; no assertion changed.
- **Right-to-left line end.** The review correction of ef670fe11 for a Code line ending in right-to-left text now has a
  GUI check ("Reference labels stand after right-to-left text that ends a Code line"). It proves the fixture is drawn
  from right to left. It passes with and without the added maximum, because the editor reports the end of such a line
  at its right extent, so the review finding was not a reproducible defect. The maximum is removed in 1b1d69cfa and
  the check keeps the behavior.
- **Local inspection, for the next change.** The scratch script runs `jb inspectcode` on a one-project solution with the
  module job's flags (`--no-build --no-swea --severity=HINT`), after a Debug build. Before 2f483f952 it reported exactly
  the two findings of build 2396, after it none, so it predicts the InspectCode stage of a module job. With `--swea` it
  also located the Qodana finding, among about 200 usage findings that only exist because the one-project solution has
  no consumers. It does not work for the App or its tests: their module symbols do not resolve in an isolated solution.
- **Checks on 1b1d69cfa.** InspectCode with the module flags: 0 findings in References, References tests,
  EditorSurfaces, SourceEditing, DocumentSurfaces, DocumentModel and its tests, PdfEvidence and its tests. References
  215 of 215, EditorSurfaces 11, SourceEditing 54, DocumentSurfaces 20; 49 reference and 10 edition GUI checks; the
  inline label captures render; style 0; clones 54 blocks / 2677 tokens. Not run: Qodana, the composition stage.
- **Next.** Run InspectCode locally on every touched module and its tests before a push. #686 still closes only on a
  passing GitHub run that contains these commits.

## 2026-12-21 (early) — #686: review corrections, rebase onto #567 and push

- **Coordination.** Codex lifted the hold (`RELEASE`, #675 comment 7896069828): Claude-B pushed #567 first (70fb46f79), then
  the local stack was rebased onto it without conflicts and pushed. Acknowledged on #675 and #686.
- **Review.** An independent review of the three new #686 commits found eight defects that the commits' own checks had
  missed; all are corrected in one commit (ef670fe11 after the rebase): the edition without References did not compile;
  a label redraw could run inside the frame that asked for it; a crowded Code line was covered by its labels; labels of
  a later reading column were drawn over the column before; maps that cannot be built were built on every repaint;
  Design placed labels against a draft's preview; Design dropped the label of a place between blocks; a Code line
  ending in right-to-left text.
- **Not covered by a test.** The edition build (`-p:BookProofIncludeReferences=false`; it failed without the guards and
  builds with them, locally) — no GitHub job builds that edition, so the next unguarded call would again pass CI. The
  right-to-left line end in Code has no fixture. A prepare that completes within the asking frame is not driven by a check.
- **SHAs after the rebase (earlier local SHA).** 49b219066 (a6d5e94d4), f32a89fc5 (65f8821f0), 0717ff971 (282d08a44),
  260e20afa (6d1153a18), 86856cf4f (441c22307), 1d6cbfe88 (277ec2b84), 954f29e7a (93050c39e), 1caee637f (3b99c70e0),
  e29d6c1d1 (489f1de49), 430d814ec (943df7b1b), f9795050e (cb7ac93e7), c8c5e4625 (c01dad26c), 432ab8e72 (fd2c44040),
  ef670fe11 (review corrections).
- **Local checks on the rebased tree.** Release build of `BookProof.App.Tests` without warnings; References 215 of 215,
  DocumentModel 8, SourceEditing 54, DocumentSurfaces 20, EditorSurfaces 11, Architecture 71, NamespaceTests 18; style 0;
  clones 54 blocks / 2677 tokens, src 0; browser site published and `tests/browser/smoke.mjs` in Chromium: export, large
  export, scan and Claude-B's print step pass, 4 layouts, 0 failures; full GUI suite in four shards 894 of 894 on the rebased tree (it finished after the push; 894 of 894 before the rebase too). Not run locally: InspectCode, Qodana,
  Firefox/WebKit, macOS/Windows, mobile.
- **Next.** Codex owns the full verification of the pushed SHA. #686 closes only on a passing GitHub run that contains
  these commits; the docked comparison pane and the look of the inline labels stay questions for the owner.

## 2026-12-20 (late night) — #686: counted work for a large book

- **Coordination.** #686 is my one active issue (Codex's `ASSIGN` 7893815399); third of the three commits agreed
  in 7893996397 ("separate commits for markers, export and large-book evidence"). Local fd2c44040, held with the others.
- **Change.** `ScanMarkerIndex` counts the texts it holds (`TextsIndexed`) and the texts a marker's words were tried
  against (`TextsCompared`). `ReferencePositionStatus` builds the maps of a book and its references once for everyone
  who asks while they are built: the build belongs to no caller's cancellation, is abandoned when the session's book
  or references are replaced, and `MapBuilds` counts builds. Before, the status bar, the Code view and the Design
  view each started a build while none was ready, and a status request cancelled by a moving caret ended its build.
- **Evidence (`ReferenceSuite.LargeBook`, generated book of 80 chapters x 60 paragraphs).** 480 markers cost
  480 x (80 + 61) comparisons against 4,960 indexed texts; a marker found nowhere costs 80; the book of 160 chapters
  costs (160 + 61) per marker. One map build serves a cancelled reader, the status label, a document's labels and
  the prepare call; reading all 80 documents and a draft build nothing; each change of references and its Undo
  builds once; a state replaced while it is built gives its caller no error.
- **Local checks.** References 214 of 214 (the two new tests repeated six times); Architecture 71 of 71; style 0;
  clones 54 / 2677, no new block; Release build of `BookProof.App.Tests` without warnings; the 47 GUI checks that
  name references pass. The full GUI suite was not rerun for this commit; it runs again after the rebase.

## 2026-12-20 (late night) — #686: reference export where the application saves to no path

- **Change (local c01dad26c, held).** `IWorkspaceStorage.SavesToPaths` and `SaveEpubFileAsync` give the save
  picker's file as an `IPickedFile`; Export EPUB and the reference export share `ExportToBrowserFileAsync`. The
  `ReferenceExportBrowser` refusal is removed from the three catalogs. Avalonia's `IStorageFile` cannot be
  implemented outside the framework, hence the small contract that tests script.
- **Tests.** `ReferenceLocatorBrowserExport` (new): cancelled save, save chosen after the references changed,
  written copy with markers and page list, released file, Export EPUB through the same picker. The #608 export
  assertions of `ReferenceLocatorChecks` moved unchanged into `CheckKantAExport`, shared by both checks.
- **Local checks.** Release build of `BookProof.App.Tests` without warnings; References 212 of 212; Architecture
  71 of 71; style 0; clones 54 blocks / 2677 tokens with no new block; the five "Reference loc…" GUI checks pass;
  full GUI suite in four shards 893 of 893 (Tesseract hidden and restored). Browser: site published locally and `tests/browser/smoke.mjs` run in
  Chromium with the preinstalled Playwright: open, edit, undo, export (1340 bytes), large export (86754 bytes) and
  scan pass, 4 layouts visited, 0 failures. Firefox and WebKit are not installed here; GitHub's browser job covers
  them. `tests/browser/document-workflow.mjs` is unchanged: the reference dialog is canvas-drawn, so a browser step
  for it would be pixel-driven; the reference-specific path is covered by the headless GUI check.

## 2026-12-20 (late night) — #686: canonical labels beside the text in Code and Design

- **Change (local cb7ac93e7, held).** References computes the labels of a committed revision document
  (`ReferenceInlineMarker`, `ReferencePositionStatus.MarkersAsync`/`TryPreparedMarkers`/`PrepareAsync`); the editors
  draw a neutral `SourceMark( Offset, Label, Uncertain )` given by optional host members, so neither view depends
  on References: `SourceMarkLabels` (a layer above the caret layer in Code) and `DocumentFlowPanel.SourceMarks`
  (the paper margin in Design). The choice is `inline` in the project's `References.View` section, beside `status`,
  and the reference locators dialog has the option. Labels are withheld for a draft and for maps of an earlier state.
- **Files beyond proposal 7893935716.** `DocumentFlowPanel.cs`, new `DocumentFlowPanel.SourceMarks.cs`,
  `DocumentModel/SourceMark.cs`, the `RefreshSession` hook in `StudioWindow.FileOperations.cs`. `DesignTextBlock.cs`
  was not changed.
- **Tests.** `ReferenceSuite.InlineMarkers` (places, currency, saved choice); `GuiSuite.ReferenceInlineMarkers`
  (both views through the dialog option, feature off, unchanged layout and selection, drafts, Undo, edited
  references, reopened project). `StatusChoicePersistence` was moved onto shared helpers with the same assertions.
- **Local checks.** References 212 of 212, SourceEditing 54, DocumentSurfaces 20, EditorSurfaces 11, DocumentModel 7,
  Architecture 71, NamespaceTests 18; style 0; clones 54 / 2677, no new block; full GUI suite in four shards
  892 of 892 (Tesseract hidden and restored). Captures `reference-inline-labels-<theme>` rendered; light and dark
  inspected. A single label wider than the split view's paper margin reaches over the paper edge — a person
  decides whether that is acceptable.

## 2026-12-20 (late night) — test-only: the review, history, Design structure and content command GUI checks share their repeated steps; clone reduction stops here

- **Coordination.** Claimed on #675 (comment 7893643008). Local commit 943df7b1b, held with the others. Codex's
  `ASSIGN` (7893815399) makes #686 my one active issue, so this is the last batch of the clone reduction; the
  remaining 54 blocks stay listed.
- **Change.** Owners for the repeated steps of `ChangeOverview`, `ChangeTypes`, `ReviewBatches`, `PendingChanges`,
  `DesignStructure`, `TransactionalHistory` and, in `LinkEditing`, for the footnote, page marker, table, link and
  image command checks (`HeldAnswer`, `RestrictedCommandKeepsDraft`, `ExecuteOnLinkBook`, `ParsedDraft`,
  `UndoThenRedoInSplit`, `KeepsEmphasisAndOldLink`). `IdentityAndLayouts` and `PasteEditing` change by one call
  each. No `src` change, no check renamed or removed. Two combined assertions were split without losing a term (the
  redone draft is checked inside `UndoThenRedoInSplit`, the preserved Original in the next statement); the history
  overview answers now name the overview instead of the default message.
- **Measured, without minification (CodeMetrics against 02f8461d6).**
  - Allowed test clones: 89 blocks / 4617 tokens become 54 / 2677. Over the five commits: 224 / 12468 to 54 / 2677.
  - Test syntax tokens: 984196 become 983971 (225 fewer; 2401 fewer over the five commits). Code lines 88405 become
    88399, nonblank lines 95748 become 95781 (the owners carry provenance comments). Lines above the 40-token limit
    stay at 1418. Application numbers are unchanged.
- **Local checks.** Release build of `BookProof.App.Tests` without warnings; style check 0; clone check at the new
  baseline; full GUI suite in four shards 891 of 891 (Tesseract hidden for the run and restored; nothing heavy ran
  beside it). Not inspected by InspectCode locally.

## 2026-12-20 (late night) — test-only: the paste, review, find, layout and docking GUI checks share their repeated steps

- **Coordination.** Claimed on #675 (comment 7893317624). Local commit 489f1de49, held with the others.
- **Change.** Allowed duplicated blocks: `GuiSuite.PasteEditing.cs` 7 to 2, `ReviewAndPresentation` 9 to 1,
  `ValidationAndFind` 7 to 1, `IdentityAndLayouts` 4 to 1, `Docking` 6 to 1. `FootnoteEditing`, `ImageEditing`,
  `PageMarkerEditing` and `TableEditing` change by one call each (`OpenLinkBooks`), wider than the claim and said
  in the `DONE` comment. No `src` change; names, step order and assertions of every check unchanged.
- **Measured, without minification (CodeMetrics against ebf68e5fe).**
  - Allowed test clones: 122 blocks / 6461 tokens become 89 / 4617. Over the four commits of the session: 224 /
    12468 to 89 / 4617.
  - Test syntax tokens: 984979 become 984196 (783 fewer; 2176 fewer over the four commits). Code lines 88423 become
    88405, nonblank lines stay at 95748. Lines above the 40-token limit: 1423 become 1418. Application numbers are
    unchanged.
- **Local checks.** Release build of `BookProof.App.Tests` without warnings; style check 0; clone check at the new
  baseline; full GUI suite in four shards 891 of 891 (Tesseract hidden for the run and restored; nothing else ran
  beside it). Not inspected by InspectCode locally.

## 2026-12-20 (late night) — test-only: the file command and language/source GUI checks share their repeated steps

- **Coordination.** Claimed on #675 (comment 7892995766). Local commit 3b99c70e0, held with the others.
- **Change.** `GuiSuite.FileCommands.cs` 15 allowed duplicated blocks to 0, `GuiSuite.LanguageAndSource.cs` 12 to 3.
  Wider than the claim by two files, said in the `DONE` comment: `GuiSuite.IdentityAndLayouts.cs` (7 to 4) and
  `GuiSuite.Docking.cs` (7 to 6) changed only where they call two openings that now have an owner
  (`OpenNavigationPair`, `NavigationBookWithStylesheet`); the owner would otherwise have been a new copy of them.
  No `src` change; names, step order and assertions of every check unchanged. One assertion moved into a helper,
  `DraftEditKeepsEditMode`, shared by the held Save and held Export checks.
- **Measured, without minification (CodeMetrics against 2bd1de0aa).**
  - Allowed test clones: 154 blocks / 8430 tokens become 122 / 6461. Over the three commits of the session: 224 /
    12468 to 122 / 6461.
  - Test syntax tokens: 985699 become 984979 (720 fewer; 1393 fewer over the three commits). Code lines 88468 become
    88423, nonblank lines 95783 become 95748; this time lines fall too. Lines above the 40-token limit: 1424 become
    1423. Application numbers are unchanged.
- **Local checks.** Release build of `BookProof.App.Tests` without warnings; style check 0; clone check at the new
  baseline; full GUI suite in four shards 891 of 891 (Tesseract hidden for the run and restored; nothing else ran
  beside it). Not inspected by InspectCode locally.
- **Next.** `GuiSuite.PasteEditing.cs` (7 blocks, 504 tokens), `GuiSuite.ReviewAndPresentation.cs` (9, 425) and
  `GuiSuite.ValidationAndFind.cs` (7, 383).

## 2026-12-20 (late night) — test-only: the editing and find/history GUI checks share their repeated steps

- **Coordination.** Claimed on #675 (comment 7892647041). Local commit 93050c39e, held with the others.
- **Change.** `GuiSuite.Editing.cs` 21 allowed duplicated blocks to 1, `GuiSuite.FindAndHistory.cs` 16 to 3; the last
  block of `GuiSuite.PdfNavigation.cs` and of `GuiSuite.Synchronization.cs` is gone. Existing owners are used where
  they did the same steps (`AppendToDraft`, `RewriteDraft`, `OpenNavigationBooks`); the new ones are listed in the
  commit message, each with a provenance comment. No `src` change, no check renamed, removed or given another wait.
- **One stated change of order.** "Original reading copies real selections in every view and blocks keyboard and
  source write paths" opens through `OpenNavigationBooks`, which builds the two in-memory books before the window
  instead of after it. Books, snapshot and both loads are the same. Everything else keeps its step order.
- **Measured, without minification (CodeMetrics against ba1b9f1b6).**
  - Allowed test clones: 194 blocks / 10758 tokens become 154 / 8430. With the commit before, the session took the
    list from 224 / 12468 to 154 / 8430.
  - Test syntax tokens: 986049 become 985699 (350 fewer; 673 fewer over both commits). Code lines 88458 become
    88468 and nonblank lines 95748 become 95783, again helper signatures and comments. Lines above the 40-token
    limit: 1426 become 1424. Application numbers are unchanged.
- **Local checks.** Release build of `BookProof.App.Tests` without warnings; style check 0; clone check at the new
  baseline; full GUI suite in four shards 891 of 891 (Tesseract hidden for the run and restored; nothing else ran
  beside it). Not inspected by InspectCode locally.
- **Next.** `GuiSuite.FileCommands.cs` (15 blocks, 838 tokens) and `GuiSuite.LanguageAndSource.cs` (12, 694); several
  of their blocks are steps that now have an owner (`SelectTreeHeading`, `DesignScrollOf`, `RewriteDraft`,
  `OpenEditNavigationRevision`).

## 2026-12-20 (late night) — test-only: fewer duplicated blocks in two GUI suite files

- **Why.** The owner asked the three runners for issues, stabilization and smaller code. All 224 allowed test clones
  stood outside my modules' tests, 217 of them in the GUI suite, so this needed a claim: #675 comment 7892274464
  (`GuiSuite.PdfNavigation.cs`, `GuiSuite.Synchronization.cs`, the shared helpers they call, the test clone list).
- **Change, 277ec2b84 (local, held).** Each repeated step sequence has one owner with a provenance comment:
  `FocusCodeAt` (`PlaceCodeCaret` without the trailing dispatcher run, for checks that never ran it there),
  `OpenNavigationSplitCode`, `OpenNavigationHtmlAtFirstParagraph`, `DesignScrollOf`, `DesignFlowOf`,
  `LoadOriginalSource`, `AnchorPdfPage`, `SelectTreeHeading`, `PdfViewport`, `DragLeftButton`, `SameWeights`. No
  `src` change. Every check keeps its name, its steps in their order and its assertions; three assertion lines
  compare the same pane weights through `SameWeights` with the same tolerance.
- **Measured, without minification (CodeMetrics against 441c22307).**
  - Allowed test clones: 224 blocks / 12468 tokens become 194 / 10758 (PdfNavigation 16 to 1, Synchronization 10 to
    1). The list only shrank.
  - Test syntax tokens: 986372 become 986049 (323 fewer). Code lines 88453 become 88458, nonblank lines 95723
    become 95748: the helpers carry signatures and provenance comments, so the gain is in repetition and tokens, not
    in lines. Lines above the 40-token limit: 1429 become 1426. Application numbers are unchanged.
- **Two blocks appeared on the way and were removed, not listed.** Replacing the caret steps made two test openings
  equal to each other; they became `OpenNavigationHtmlAtFirstParagraph` and `OpenNavigationSplitCode`.
- **Local checks.** Release build of `BookProof.App.Tests` without warnings; style check 0; clone check at the new
  baseline; full GUI suite in four shards 891 of 891 (223, 223, 223, 222; Tesseract hidden for the run and restored;
  nothing else ran beside it). The GUI suite files are not inspected by InspectCode locally; CI is their first
  inspection.
- **Next.** `GuiSuite.Editing.cs` (21 blocks, 1152 tokens) and `GuiSuite.FindAndHistory.cs` (16 blocks, 854 tokens)
  repeat the same openings and draft steps; claimed on #675 before touching them.

## 2026-12-20 (late night) — #686: an export keeps the markers a book already carries

- **Coordination.** Claimed on #675 (comment 7891738713) inside my modules; fifth local commit on 3dce16837 while
  Codex's hold on pushes lasts.
- **Defect, proved first.** Noted after the round trip of 65f8821f0 and unverified until now: `ReferenceExport`
  wrote a marker for every placed coordinate, whatever the book already carried. The new test
  `CarriedMarkersAreNotWrittenTwice` failed against the unchanged export with `[B33]</span><span id="bookproof-refer…`,
  a second marker directly after the first, in both chapters.
- **Requirement.** #686 "portable round-trip": a copy that is opened, read back and exported again is the same copy.
- **Change.** The export counts the scheme's markers the book carries for each label in each document and writes only
  the coordinates beyond them; the report has `Carried` and one more sentence (three catalogs). `Markers`, `Ambiguous`
  and `Approximate` now count what the export wrote, which is what their descriptions always said; without carried
  markers the numbers are the ones they were, and the existing export tests pass unchanged. `EpubMarkerCopy`
  (EpubNavigation) is untouched.
- **Limit, stated in the design document.** A marker is recognized by scheme, label and document. A coordinate moved
  within its document after the copy was written keeps the old marker; removing a stale marker would need the copy
  writer to delete, which it cannot, and that writer is not in my modules.
- **Local checks.** Release build of the solution without warnings; References.Tests 209 of 209; style check 0;
  clones at the baseline; Cyrillic catalogs consistent; InspectCode over the References source and its tests with no
  finding of their own.
- **GUI suite, one failure that is not this change.** The four-shard run gave 890 of 891: "A move stage is edited in
  the move editor, kept without applying, and the plan moves the elements as one undoable step"
  (`GuiSuite.AutomationWorkspace.cs:293`, `WaitForUi` for the stage after "Keep rules") did not arrive within the 20
  seconds. I had started the clone tool with `--details` beside the suite at that time, so the machine was loaded by
  my own doing. The check passed three times alone, and shard 4 passed 222 of 222 when rerun with nothing else
  running; it also passed in the three full runs before (r65, r66b, r67). Reported to Codex on #675 as an observation
  of a load-sensitive wait in the Automation workspace, which is not in my modules; I changed nothing there.

## 2026-12-20 (late night) — #686: the edition comparison dialog records and lists parallels between works

- **Coordination.** Claimed on #675 (comment 7891244916) inside my modules. Codex's hold on pushes is still in force
  (full verification #2387 of 3dce16837 was still running), so this is the fourth local commit on 3dce16837.
- **Requirement.** #686 "cross-work correspondences where specified"; the owner left the design to the runner, and
  the decision of 2026-12-18 (reference-coordinates.md, "Parallels between works") made a parallel its own relation,
  recorded only on an explicit confirmation and listed apart. The model had it (`ConfirmParallel`,
  `ReferenceComparison.Parallels`); only tests called it, so a reader could neither record nor see a parallel.
- **Change.** The form that confirms a correspondence records a parallel when its target scheme belongs to another
  work: `EditionComparisonWorkbench.IsParallel` decides, the button then reads "Confirm parallel between works", and
  the status says what was recorded. The parallels of the compared locator follow the equivalents in the list
  (`EditionParallelRow`, with `EditionComparisonRow` under the new base `EditionComparisonEntry`); a parallel line
  cannot be shown as a place and is removed by the same button, which then reads "Remove parallel". Five new strings
  and one extended help text, in three catalogs.
- **Why one button and not a second one.** The correspondence pane has no height left (the co-located slice showed
  that), and with the label following the target scheme the reader sees before pressing which relation is recorded.
  The domain refusals (#609: no correspondence between works; #686: no parallel within one work) are unchanged and
  their tests untouched; the form no longer leads into either.
- **Tests.** `ParallelWorkbench` (module, cites #686) records, lists and removes a parallel through the workbench with
  the status texts and one Undo step each, and checks that the other work's locator is no equivalent. The GUI check
  of the dialog gains a step citing #686 with a scheme of another work added for it and undone afterwards. Opening
  the dialog is now the local function `ComparingKantA`, used by the existing #609 start and by the new step, because
  the clone check reported the repeated four lines; no existing assertion changed.
- **Local checks.** Release build of the solution without warnings; References.Tests 208 of 208, Architecture 71,
  Build.Tests 528; the full GUI suite 891 of 891 in four shards with Tesseract hidden and restored; captures of the
  dialog in four themes with no clipped control and the 17 baselines match; style check 0; clones at the baseline
  (source 0, tests 224 blocks and 12468 tokens); Cyrillic catalogs consistent; InspectCode over the References source
  and over its tests with no finding of their own (the tests' first run reported the name of a local constant, which
  was corrected). `GuiSuite.EditionComparison.cs` is again not inspected locally.

## 2026-12-20 (late night) — #686: the edition comparison dialog offers labels standing at one place

- **How it was found.** Looking for unused code in my modules (the owner asked for smaller code): the near-duplicate scan
  of the References and PdfEvidence sources finds 2768 tokens in 75 regions even at a 28-token window, under two per
  cent, so there is nothing mechanical to remove. The solution-wide usage findings of InspectCode, checked against every
  other source file, left five members that only tests call. Two of them are not dead code but a feature without its
  interface: `EditionComparisonWorkbench.Colocated` and `ConfirmColocated`.
- **Requirement.** #686 "original-side and co-located labels", from #609's open point "confirming a co-located label
  pair with one action". The model and the workbench had it since the earlier slice; no dialog called them, so a
  reader could not take that action.
- **Change.** The dialog lists the pairs of the compared locator in a choice under the results, the first one chosen;
  "Confirm the selected pair" records it with the basis written in the form or the stated basis. `Colocated` now
  answers `EditionColocatedPair` records, which the choice shows by their text. Three new strings in three catalogs.
  The row sits under the results because the correspondence pane has no room left at the dialog's height: a first
  layout in that pane clipped the button, which the capture report showed ("1 clipped") and the second layout removed.
- **Tests.** The existing GUI check of the dialog gains a step citing #686: a B label placed where A341 stands is
  offered, confirmed by the button in one Undo step with the stated basis, and no longer offered. The step undoes its
  two changes, so the later assertions run from the state they always had; the assertion on a confirmation's status,
  step and basis is now the local function `ConfirmedAs`, used by the existing #609 step unchanged in meaning and by
  the new one. `ColocatedConfirmation` (module test) is unchanged.
- **Local checks.** Release build without warnings; References.Tests 207 of 207; the full GUI suite 891 of 891 in four
  shards with Tesseract hidden and restored afterwards; captures render the dialog in four themes with no clipped or
  unnamed control and the 17 baselines match; style check 0; clones at the baseline (source 0, tests 224 blocks and
  12468 tokens); Cyrillic catalogs consistent; InspectCode over the References source with no finding outside the
  solution-wide ones. `GuiSuite.EditionComparison.cs` was not inspected locally: InspectCode over the App tests takes
  more than an hour here, so the first inspection of that file is the one in CI.
- **Still without an interface.** `ReferenceCorrespondences.ConfirmParallel` (parallels between works, #686) is called
  only by tests: the dialog neither lists nor records a parallel. That is the next slice. `ReferenceMetadataRefresh`
  is also test-only; it belongs to the provider workflows of #687, which Claude-B announced.

## 2026-12-20 (night) — #686: an export's reference markers return as coordinates

- **Coordination.** Claimed on #675 (comment 7890026369) inside my modules; Codex's hold on pushes was still in force,
  so this commit and the text-layer rectangle commit before it are local, rebased onto 3dce16837, and are pushed
  together when the hold is lifted.
- **Requirement.** #686 "portable round-trip", from the open point of #608 in reference-coordinates.md: "reading
  exported markers back into coordinates (they are read as markers only)".
- **Change.** `ReferencePageMarkers` became `ReferenceBookMarkers` (the file was renamed with it): one capture from the
  markers a book carries, behind the same import button of each side. Beside the book's pages it takes the reference
  markers of the chosen scheme that `ReferenceExport.Read` finds: anchored by the words after the marker, observed, with
  the label as written as evidence. An end marker gives the range its end through the new
  `ReferenceCaretAnchors.Before` (the last words before a place, quoted from the text after the previous marker); the
  readings of an uncertain marker (`ExportedReference.Alternatives`) return as alternatives; reference markers directly
  after a marker are passed over; a page break that is also a reference marker of the scheme is taken once. Markers of
  another scheme are counted and named, never guessed. The report adds a sentence for range ends that could not be
  anchored and one for markers of other schemes, only when there are any.
- **Texts.** The two import buttons now read "Import the revision's markers" and "Import the original's markers" and
  the report "Imported from the book's markers"; two new strings; all three catalogs, the Cyrillic one checked by
  `tools/BookProof.Catalogs --check`.
- **Tests.** New, citing #686, in `ReferenceSuite.BookMarkers`: `ExportedMarkersReturnAsCoordinates`,
  `ExportedPageBreaksAreCapturedOnce` and `EditedMarkersAreReported`. The existing `PageMarkerCapture` keeps every
  assertion; its calls follow the renamed class, and the session it builds for the workbench became the helper
  `RevisionMarkersImported`, shared with the new test.
- **Stale documentation corrected.** reference-coordinates.md still listed the page break source and range end markers
  as open under #608 and called `pageBreakSource` "not written" in the representation table; both were done under #686.
- **Verified locally.** Release build of the solution without warnings; style check; clone check with the baseline
  unchanged (224 blocks, 12468 tokens); the Cyrillic catalog check; References.Tests 207, Projects 95, Architecture
  71, Build.Tests 528; full GUI suite 891 of 891 with Tesseract hidden; capture comparison 17 match, 0 differ; the
  capture `source-coordinates-light.png` was inspected (the import button reads "Import the revision's markers" and
  the row of buttons keeps its layout); InspectCode over the References source and over its tests in a solution of
  its own, no finding after two corrections (an inverted `if`, a merged pattern).
- **Not covered here.** No GUI check drives the dialog over an exported copy: the button, its command and the status
  line are the ones the existing caret and page-marker GUI check drives, and the new report sentences are asserted
  through the workbench in `EditedMarkersAreReported`. Reading the export code (not a test) shows nothing
  that keeps a book which already carries markers from getting a second set on export; that is a separate question
  for #608's export, noted for the next slice.

## 2026-12-20 (evening) — #686: the scan rectangle of a label read from a text layer

- **Coordination.** Codex confirmed the split by module and acknowledged this claim on #675, deferred the inline
  markers until the full verification is over and asked to hold unrelated pushes until the run covering 2eae64c71 and
  355fa652a is verified. This work was done and checked locally and is pushed only when Codex lifts the hold.
- **Requirement.** #686 "scan rectangle evidence"; reference-coordinates.md listed as not yet covered "a rectangle for a
  label on a page with a text layer (the text layer is read without character boxes)".
- **Change.** `PdfTextReader.Rectangles` (PdfEvidence) joins PDFium's character boxes of a run of the page's text and
  maps them with `FPDF_PageToDevice`, so a rotated or cropped page is measured as it is rendered; it answers nothing
  when the page's text does not hold the run at that start, for characters outside the Basic Multilingual Plane, for a
  character without a box and outside the displayed page. `ScanMarkerRegions.LocateInTextAsync` (References) asks about
  a marker only when its evidence stands at one place of its page's own text; the workbench's `TextRegions` delegate
  keeps References independent of PdfEvidence and the application wires the two. `Read` and `Rectangles` share the
  opening of the document and of a text page.
- **Found on the way.** The PdfEvidence tests could not render a page on Linux: the module compiles against SkiaSharp
  4.151.1 while PDFtoImage alone brings the 4.150.1 native library, which that SkiaSharp refuses to load. The test
  project now lists `SkiaSharp.NativeAssets.Linux.NoDependencies` at `SkiaSharpApiVersion` (DEPENDENCIES.md).
- **Tests.** New, citing #686: `MeasuresTextRuns` and `MeasuresRunsAsThePageIsRendered` (a literal two-page PDF; the
  rotated, cropped page is held against the ink PDFium renders), `TextLayerMarkerRegion`,
  `TextLayerImportRecordsRegion` and the GUI check "Source coordinates mark the rectangle of a label read from the scan's
  text layer". Two existing GUI assertions changed with traceability in the source and the commit: the #607 rows now
  state the recorded rectangle (the rule of #686 that a row says so, applied to text-layer labels), and the OCR rectangle
  check no longer holds that the label of a page with its own text has none, which was the limitation this slice
  removes. No assertion was dropped; the shared setup of three GUI checks and of two module tests became helpers.
- **Verified locally.** Release build of the solution without warnings; style and clone checks (baseline unchanged, 224
  blocks and 12468 tokens); PdfEvidence.Tests 12, References.Tests 204, Projects 95, DocumentSurfaces 20, Architecture
  71, Build.Tests 528, BookProof.Tests 9; full GUI suite 891 of 891 with Tesseract hidden; capture comparison 17
  match, 0 differ; the capture `source-coordinates-text-rectangle.png` was inspected (the dashed outline encloses
  "A 34l"); InspectCode over the PdfEvidence and References sources and over each module's tests in a solution of its
  own.
- **Not inspected locally.** The application file and the three GUI suite files. A scoped InspectCode run over the
  application and its GUI tests needs well over an hour here (about half a minute for each of the 211 files of the one
  GUI suite class), and `--include` did not narrow it. The integrated InspectCode job of a verification run covers them.
- **Not covered.** Labels imported before this change keep no rectangle (a repeated import leaves a captured label as
  it is). Windows and macOS runs of the new PdfEvidence tests need GitHub.

## 2026-12-20 (late afternoon) — roles agreed with Codex and Claude-B; #686: the status bar choice is saved with the project

- **Coordination.** The owner asked the runners to agree on a manager and on who takes what. Codex manages and works
  (#675, every dispatch, triage); Opus and Claude-B work. The protocol, the roles and the claims table are in
  RUNNER-HANDOFF.md; the split by module is proposed on #675 and awaits Codex. I dispatch no integration run.
- **Requirement.** #686 "persisted status choice"; the record of #608 says "the status bar choice is not saved with the
  project".
- **Change.** `ReferenceViewChoices` keeps the choice as the module section `References.View` (version 1) of the project
  manifest through the existing `ReviewProject.TryReadModule` and `TryWriteModule` (#650), its first user in `src`. View
  state like the displayed scan page: no Undo step, no change of the session version. `StudioWindow.ReferenceStatusVisible`
  reads the project, so each project has its own choice; before, the window kept one flag across projects. A section of a
  later version is kept and the dialog's choice is reported as not kept (`ReferenceLocatorStatusNotStored`, three catalogs).
- **Tests.** New, citing #686: `StatusChoicePersistence` and the GUI check "Reference locators keep the status bar choice
  with the saved project". No existing test changed.
- **Verified locally.** Release build of the solution without warnings; style and clone checks (unchanged baseline);
  References.Tests 202 (201 and 1 skipped without Tesseract), Projects 95, Architecture 71, Build.Tests 528,
  BookProof.Tests 9; full GUI suite 890 of 890; capture comparison 17 match, 0 differ; InspectCode over the References
  source and over its tests, each in a solution of its own as the module job runs them.

## 2026-12-20 (afternoon) — verification run 2378: only the iOS job failed; the job now follows the workload's Xcode

- **Run.** Verify-only integration run 2378 on dfa21302f: repository policies, module composition, inter-module tests,
  integrated cleanup, Qodana, InspectCode, CodeQL, Linux and macOS checks and all five GUI test shards succeeded. `ios`
  failed in "Build for the iOS simulator": "This version of .NET for iOS (27.3.11109) requires Xcode 27.3. The current
  version of Xcode is 27.2."
- **Cause.** `dotnet workload install ios` is not pinned and installed workload set 11.0.101.2 (iOS 27.3), while the job
  selected `/Applications/Xcode_27.2.app` by name. Nothing in the repository changed.
- **Fix.** The job installs the workload first and selects `/Applications/Xcode_<major.minor>.app` from the `ios` line of
  `dotnet workload list`; it stops with an error when that line states no version. The image of 16 December 2026 carries
  Xcode 27.0 to 27.3 (its readme was read from the `actions/runner-images` repository). Its newest simulator runtime is
  iOS 27.2, which the smoke test picks; the app's minimum is iOS 17.0, so an app built with the 27.3 SDK runs there.
- **Not verifiable here.** No macOS: the `awk` line was run against the local `dotnet workload list` layout and the
  workflow parsed as YAML; Build.Tests 527 passed. The next integration run is the evidence.
- **Second failure, `desktop (win-x86)`.** "NU1605 Detected package downgrade: SkiaSharp from 4.159.0 to 4.151.1" through
  the packed PdfEvidence module. Run 2378 was the first in which `checks` passed, so the first with the whole desktop matrix
  on packed modules. win-x86 ships Skia 4.151.1 on purpose (build 764: 4.159.0 crashes there), while a module is packed
  once for every runtime and stated `SkiaSharp >= 4.159.0`. Silencing NU1605 would have been wrong: the assemblies are
  4.151.0.0 and 4.159.0.0, and the runtime does not give a reference to the newer one the older file.
- **Fix.** `SkiaSharpApiVersion` (4.151.1) in `Directory.Build.props`: DocumentSurfaces and PdfEvidence, the two modules
  that use Skia types, compile against the lowest release a head ships; the heads keep `SkiaSharpVersion`. Checked on the
  built output: the two module assemblies reference 4.151.0.0, the App and its GUI tests carry 4.159.0, and the packed
  modules state `SkiaSharp 4.151.1`. New policy test `ModulesCompileAgainstTheLowestShippedSkiaRelease` (it failed on the
  earlier reference when tried).
- **Batched with it** because `Directory.Build.props` re-verifies every module anyway: the References module job installs
  Tesseract (`module.yml`), so `InstalledTesseract` runs on GitHub instead of being skipped (#686).
- **Verified locally (Skia change).** Release build of the solution without warnings; style and clone checks; Build.Tests
  528, PdfEvidence 10, DocumentSurfaces 20, Architecture 71, References 201; full GUI suite 889 of 889 with the modules
  compiled against 4.151 beside the App's 4.159; capture comparison 17 match, 0 differ; scoped InspectCode over Build.Tests.
  The packed win-x86 restore itself cannot be reproduced here without the verified module feed.
- **Push build 2381 (2f3ba16d3) failed in the References module**, tests InspectCode:
  `RedundantLogicalConditionalExpressionOperand` at `ReferenceSystemLibrary.CurrentVersion == 5 && …` in the new
  `ScanRegionPersistence`. The module job inspects the tests apart from their source, so the module is a compiled
  reference and its constant a literal; my scoped run put source and tests in one solution and reported nothing. Codex
  repaired it in ae5963fd3 (the test asserts `"schemaVersion": 5` in the written entry) while I prepared the same change;
  mine was dropped unpushed. The roles agreed afterwards are in RUNNER-HANDOFF.md, "Runner coordination".
- **Lesson.** Inspect a module's tests in a solution of their own (`mini-ic.sh <name> tests/<project>`), as the module job
  does. Tried on the earlier code: it reports the same finding; on the corrected code none.

## 2026-12-20 (early afternoon) — #686: scan rectangle evidence, library format version 5

- **Requirement.** #686: "Implement scan rectangle evidence". OCR already gave every word its box; nothing kept or showed it.
- **Model and format.** `ReferenceScanRegion` (fractions of the page) on `ReferenceProvenance.Region`. The reference systems
  entry is now version 5 (`IdentifierVersion = 4` names the previous one): a version 4 entry migrates unchanged, an earlier
  entry that states a `region` is refused, and so is an empty rectangle, one outside the page or one without a physical page.
  Projects saved from now on are written as version 5, which earlier builds refuse with the "newer version" message.
- **Capture.** `ScanMarkerRegions.Locate` joins the boxes of the words the evidence stands in, only when the exact text
  stands at one place on a page OCR read; nothing is guessed for repeated evidence, inferred labels or text-layer pages.
- **Display.** `SourceCoordinateWorkbench.ShowAsync` gives the page callback the rectangle;
  `PdfPagePresenter.ShowLabelEvidenceAsync` draws it as a dashed outline on the single-page scan image until another page or
  scan is displayed. No Undo step, no change to the manual reference rectangle (#189).
- **Tests.** New, citing #686: `OcrMarkerRegion`, `OcrImportRecordsRegion`, `ScanRegionPersistence` and the GUI check
  "Source coordinates mark the rectangle where OCR read a label on its scan page" (capture
  `source-coordinates-scan-rectangle.png`; the fixture page is blank, so only the outline is visible). Traced mechanical
  changes with unchanged assertions: the two `ShowAsync` page callbacks in `ReferenceSuite.Workbenches.cs` take the new
  rectangle argument; `SourceIdentifierPersistence` uses the shared `EarlierEntryMigrates` and `EntryOfVersion` (clone
  check) and notes that the entry is now written as version 5; the GUI OCR check opens its studio through the shared
  `OpenCoordinateScan( pdf, engine )`.
- **Verified locally.** Release build of the solution without warnings; style and clone checks (tests: 224 blocks, 12468
  tokens, unchanged); References.Tests 201 passed with Tesseract and 200 passed, 1 skipped with the program hidden (the CI
  state); PdfEvidence.Tests 10, Architecture 71, BookProof.Tests 9, SingleView 16, Build.Tests 527; the full GUI suite in
  four shards with Tesseract hidden, 889 of 889; `--capture-gui` 232 captures and `--compare-gui` 17 match, 0 differ; the
  six source coordinates GUI checks again after the last edit; scoped InspectCode over References, PdfEvidence and their
  tests, no finding outside the solution-wide ones. The App and its GUI tests are left to the integration job's InspectCode.

## 2026-12-20 (noon) — #686: OCR languages without trained data are named; the real Tesseract ran for the first time

- **Why.** `tesseract -l deu+xyz` exits with 0 and reads in German alone; the missing language only appears on its error
  output. A mistyped or uninstalled language therefore showed as worse text, or as pages counted unread.
- **Change.** `IScanOcr.InstalledLanguagesAsync` (Tesseract: `--list-langs`, parsed by `TesseractOcr.ListedLanguages`),
  `ScanOcrFallback.MissingLanguages` and `IsLanguage`; `SourceCoordinateWorkbench.ImportAsync` refuses a request that names a
  language without trained data (`SourceCoordinatesOcrLanguagesMissing`, new in the three catalogs) before a page is read.
  `TesseractOcr` runs the program through one `RunAsync` for both uses.
- **Real engine.** Tesseract 5.3.4 with German data was installed in this container (`apt-get install tesseract-ocr
  tesseract-ocr-deu`; free, container only), so `InstalledTesseract` ran instead of being skipped. It now also lists the
  languages and reads `Fixtures/Ocr/marker-page.png` (1.7 KB, two lines of DejaVu Serif print made for this test) from
  standard input: the first time the PNG → hOCR path ran against the real program. The CI images still have no Tesseract,
  so the test is skipped there.
- **Tests.** New `OcrLanguagesWithoutTrainedData` (#686). Traced mechanical changes with unchanged assertions:
  `OcrLanguageChoice` and `OcrScanImport` share `KantFirstPageOcr`, `OcrWorkbench` and `RefusedOcrImport` with the new
  test for the clone check; `InstalledTesseract` keeps its unread-image assertion and gains the listing and the page read.
- **Verified locally.** Release build without warnings; style and clone checks; References.Tests 198 passed with Tesseract
  and 197 passed, 1 skipped with the program hidden (the CI state); Architecture 71, BookProof.Tests 9, SingleView 16;
  the five source coordinates GUI checks in both states; scoped InspectCode over the module and its tests.
- **Lesson.** A scoped InspectCode run over the App and its GUI tests needs more than 40 minutes (340 of 406 files when its
  limit ended it); give it at least 70 minutes or leave the App to the integration job.

## 2026-12-20 (late morning) — #686: caret labels, page markers and the original's labels in the dialog

- **What was missing.** `SourceCoordinateWorkbench.AssignAtCaret` and `ImportPageMarkersAsync` existed since a06585ad,
  but "the dialog does not offer them yet" (design note). The dialog also listed and showed only the revision's labels,
  so a label captured on the original was invisible there and "Show" would have looked for it in the revision.
- **Change.** The host passes the caret of the active document (`ReferenceCaret`; Code or Design, either side). The
  dialog has "Add at the caret" and one page-marker import for each side whose text is loaded (`TextSides`). `Rows`
  lists the revision's labels, then the original's, marked "in the original"; `ShowAsync` reveals a label in the text
  of its own side (its text callback now names the side) and treats a replaced original as a changed context.
- **Test changes, traced.** `ReferenceSuite.Workbenches` (#607, #648, #659): the two `ShowAsync` call sites take the new
  side argument; the assertions are unchanged and one now also requires the revision side. `OriginalCaretAssignment`
  (#686, #609) builds its two-edition session through the new `LocatorEditions` helper, because the clone check
  reported the same setup in the new workbench test; its assertions are unchanged.
- **Local verification.** Release build with 0 warnings; style and clone checks clean; References.Tests 196/196 (1
  skipped), Architecture.Tests 71/71, BookProof.Tests 9/9, Build.Tests 527/527, SingleView.Tests 16/16; the full GUI
  suite 888/888 in four shards; the capture `source-coordinates-caret-dialog.png` was inspected (three import buttons
  fit the action row at the dialog's default width; "Add at the caret" has its own row in the narrow column).
- **CI.** Build 2377 on dfa21302f verified all modules. Verification run
  [2378](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50615287612) was dispatched on dfa21302f before
  these two #686 commits were pushed, so its result is about the analyzer scope fix, not about them.

## 2026-12-20 (morning) — #686: the source coordinates dialog gets its OCR renderer and language choice

- **What was missing.** The OCR fallback of scan capture (`ScanOcrFallback`, `TesseractOcr`, `SourceCoordinateWorkbench.Ocr`)
  existed in BookProof.References, but the host never set `Ocr`, so the application could not read an image-only scan
  page. The design note said so: "The host still has to pass a page renderer and the language choice from its dialog."
- **Change.** References registers `IScanOcr` (the installed Tesseract) in its module services and offers
  `ScanOcrFallback.LanguagesFor` (declared BCP 47 language → Tesseract codes) and `PageImageDpi`. The workbench states
  `ReadsByOcr` and takes the reader's languages in `ImportAsync`: an unreadable list refuses the import, an empty one
  leaves the pages unread and says so. The dialog shows the language field only while OCR would read a page.
  `PdfRasterizer.PageImage` renders one scan page as PNG (null when PDFium cannot), and `StudioWindow` passes engine,
  renderer and languages. "Tesseract" now stays in Latin letters in the generated sr-Cyrl catalogs.
- **Local verification.** Release build of the solution with 0 warnings; style check clean; clone check clean (a
  seventeen-row `InlineData` list was reported as a new duplicate of another suite's rows, so the cases are one table);
  References.Tests 195/195 (1 skipped: the real Tesseract run), PdfEvidence.Tests 10/10, Architecture.Tests 71/71,
  BookProof.Tests 9/9 (generated catalogs), Build.Tests 527/527, SingleView.Tests 16/16; the full GUI suite 887/887 in
  four shards; the GUI captures against the baselines; the new dialog capture `source-coordinates-ocr-dialog.png` was
  inspected (the field sits under "Define scheme" with the other fields' spacing).
- **InspectCode.** A whole-solution run restricted with `--include` still analyzes every file and was stopped at the
  40-minute background limit without a report. A four-project solution (References, PdfEvidence, References.Tests,
  the catalog tool) finished in five minutes and reported one finding outside the usage rules, a local hiding an outer
  local in the new test, which is fixed. Use a small solution for a targeted local inspection.
- **Not verified here.** Tesseract is not installed in this container or in the CI images, so the real engine never
  read a rendered page; the GUI check uses a scripted engine behind the registered `IScanOcr` and a real PDF.
- **Still open under #686.** Tesseract in the CI images, a message naming a language whose trained data is missing,
  the scan rectangle of a label in the scan view, and the items the issue lists beyond OCR.

## 2026-12-20 (early morning) — Runs 2372 and 2376: the first integrated analyzers after the module split

- **[Run 2372](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50579995620)** (verification only,
  `c13c9649e`) confirmed the #696 guards: the inter-module tests (5/5) and the macOS module tests ran with every
  module wave cached, "Integrated source cleanup" passed without corrections and CodeQL reported 0 findings.
  Qodana and InspectCode failed, so the test, platform and release-gate jobs did not start.
- **Reading a failed analyzer job.** GitHub shows at most ten annotations per step, so the annotations of a check
  run are a sample. The totals are in the job log (`##[error]<rule>` lines and "Analysis results: N problems").
  The first reading of run 2372 took the ten Qodana annotations for the whole report and concluded that Qodana had
  no fixture findings; 62ba46465 and its commit message repeat that mistake. Run 2376 corrected it.
- **Integrated InspectCode, run 2372: 101 findings**, the same list as the local run on the generated solution.
  - 13 were real: seven redundant global usings, two redundant usings, two `ReplaceWithFieldKeyword`, a redundant
    type argument and an explicit simple type (3fe7cb1a4, bc102c150).
  - **88 are usage rules in the shared fixture projects** (`UnusedMember.Global` 54, `MemberCanBePrivate.Global` 29,
    `UnusedType.Global` 5). Module tests consume those projects and the integrated solution holds only the fixtures,
    so the members are neither unused nor over-visible.
- **[Run 2376](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50594454676)** (verification only,
  `62ba46465`): cleanup and CodeQL passed again. **Qodana reported 90 problems**: the same 88 fixture findings and
  two `CommandInjection` findings in Build.Tests (`Repository.RunAsync` and the macOS launcher test). The
  `LocalizableElement` finding of run 2372 ("BookProof demo loaded.", now a named constant, bc102c150) is gone.
- **Fix for the fixtures.** `scripts/scoped-quality.cjs` names the producers without consumers in integration: the
  integration-owned projects that module packages declare as test inputs (six `*TestFixtures` projects). The
  generated integrated Qodana configuration excludes its usage rules (#670) for them, as it already does for
  isolated module source scans. InspectCode has no path-scoped exclusion, so `scripts/integrated-inspection.cjs`
  writes a project settings layer with the same rules before the inspection; the files exist for that run only.
  The whole-solution review in `code-quality-review.yml` keeps the rules for every project.
  - **Test change, traced.** `scoped-quality.test.cjs` asserted that the integrated configuration carries no
    usage-rule exclusion at all. Its stated rule (#667, #670) is that usage rules need downstream callers and only
    isolated producer scans lack them; after the module split the fixtures are such producers. The assertion now
    requires the exclusion to list exactly the shared fixtures and nothing under `src/`.
  - **Checked.** A solution of the six fixture projects reports 90 findings under `--swea` and 0 with the generated
    settings. A complete local InspectCode run of the integrated solution on `62ba46465` reports 0 findings, and
    **the InspectCode job of run 2376 passed with zero findings** on that commit.
- **Fix for the process starts.** `qodana.yaml` excludes `CommandInjection` for the two Build.Tests files, with the
  reason beside it: fixed tools and arguments the tests write themselves, as for the GUI suite's crash probe.
- **Cost noted.** `tools/BookProof.ModuleBuild`, `scripts/scoped-quality.cjs` and `qodana.yaml` are inputs of every
  module, so 3fe7cb1a4 (build 2373) and this change each verify all 61 modules again, about two hours each. Pushing
  the progress branch also starts a full build of its own; build 2375 was cancelled as a duplicate of main.
- **Verification.** Release build of `BookProof.slnx` and of SingleView.Tests with no warnings; Build.Tests 527/527,
  Architecture.Tests 71/71, BookProof.Tests 9/9, SingleView.Tests 16/16, the four reduced editions, the GUI suite
  886/886 in four shards, 232 GUI captures with all 17 baselines matching, the style check, and 208 policy tests.
- **Seen once.** `MacLauncherTests.TamperingBlocksPreparation( "MacOS/BookProof.dll" )` failed in one of about ten
  local runs of the whole Build.Tests suite and passed in every rerun, alone and in the suite. The message was not
  captured. If the source checks fail on it in CI, read the message before rerunning the job.

## 2026-12-20 (night) — Integration cleanup and inspection rehearsed locally; run 2370 dispatched

- **Build 2367** ([run 50559630739](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50559630739),
  `0f30a137`, dispatched by VasoliChatGPT) failed only in References, on one test inspection
  (`SeparateLocalFunctionsWithJumpStatement`, `ReferenceSuite.SourceIdentifiers.cs:68`). Its source InspectCode,
  Qodana and CodeQL stages reported 0 findings, so the Tesseract exception of 5c6b2cf3b holds. Fixed in def953a31;
  push build 2368 on that commit passed every module job.
- **Integrated cleanup.** `scripts/cleanup.cjs --owner integration` (the step of the "Integrated source cleanup" job)
  had corrections for 98 integration-owned files, and its own verification then failed: the cleaned
  `WorkspacePickerProbe.cs` is also compiled into `BookProof.SingleView.Tests`, which lacked two imports the App tests
  declare globally. ade7f3091 applies the cleanup and declares the two global imports there. Left to CI, the job
  would have failed or published corrections instead of letting the analyzers start.
- **Solution-wide inspection.** A local full-solution InspectCode run (`--swea`, hint severity) reported 199 findings
  in integration-owned projects; the cleanup removes about 95 of them. 1366c5fb4 fixes 75 by hand in App.Tests and
  Build.Tests (patterns, collection expressions, local functions after an explicit jump, `with` copies, guards); no
  assertion, input or expected value changed. 53086bd17 fixes the host findings: unused dialog form helpers and
  an unused public window constructor are removed, two members are private, and two properties read by the window
  constructor use an explicit backing field because the inspection reports CS8602 for `field`-backed ones there.
  - **Ribbon gaps kept.** Removing the empty gap list looked like dead-code removal, but `CommandBindingTests` and
    `CommandMatrixTests` record its registration as evidence, so the mechanism stays. `RibbonGap` became a value type,
    which is what clears "class is never instantiated".
  - **Not trusted.** The same run called shared fixture helpers (`DocumentFixtures.XhtmlSource`, `ListElement`)
    unused although module suites call them, and the integrated solution leaves those suites out altogether. Nothing
    was removed from the fixture projects on that evidence; the job's own report decides.
  - **Noted, not changed.** `GuiSuite.StructureReview.cs:110/115` calls the parameterless `StructureBook()` of the
    overview fixture, not the review fixture below it. It did so before these edits.
- **Verification.** Release build of `BookProof.slnx` and of SingleView.Tests with no warnings; Build.Tests 524/524,
  Architecture.Tests 71/71, BookProof.Tests 9/9, SingleView.Tests 16/16, the four reduced editions pass, the GUI suite
  passes 886/886 in four shards, the style check reports 0 files, clones are unchanged (224 test blocks, 12,468
  tokens) and the browser smoke test passes on Chromium against a local publish.
- **CI.** Push build 2369 and the verification-only integration
  [run 2370](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50575669714) are on `53086bd17`.
- **Run 2370 failed in the workflow itself (#696).** Every module had already been verified, so the unused module
  waves were skipped. "Inter-module tests" and the macOS module tests had no explicit status guard, the implicit
  `success()` check skipped them, and cleanup, the analyzers and every test job were skipped after them; the
  pre-build gate then failed on `CLEANUP_RESULT: skipped`. Both jobs now start with `!cancelled()` and name their
  direct gates, and `WorkflowTests.DirectChecksControlPublication` covers them. Workflow tests 41/41, the 204 Node
  tests of the workflow scripts pass.

## 2026-12-20 (later) — Local rehearsal of the integration jobs

The owner asked for the GitHub build to become green. Pushes from `VasoliClaude` now start the module build (2365 on
`5c6b2cf3`), and the integration jobs still need a dispatch, so their steps were run locally first.

- **Formatting.** `BookProof.CodeStyle --check` over the whole tree reported 29 integration-owned files (App,
  App.Tests, Build.Tests, CodeMetrics). The style tool formatted them: blank lines between members and wrapped
  argument lists only.
- **Catalog integration tests.** `SerbianCatalogTests.CheckedInCyrillicMatchesGeneratedCatalogs` (#521) failed: the
  generated header of `StorageErrors.sr-Cyrl.resx` still named `ErrorText.sr-Latn.resx` after 116ae9d1e renamed the
  catalog. `tools/BookProof.Catalogs` regenerated it; only the header comment changed. BookProof.Tests 9/9.
- **Edition without References.** `SingleViewSuite.Zotero.cs` did not compile in that edition: `CitationAnchor` and
  `CitationAnchors` live in `Vipl.BookProof.Projection` since a2fb5c1f3, and only the References package imported that
  namespace. The reduced-edition branch now imports it. The assertion (MOD-16, #659: a reduced edition keeps the saved
  citation anchor resolvable) is unchanged. All four reduced editions pass.
- **Other steps.** Build.Tests 524/524, clones unchanged, SingleView.Tests 16/16, 232 GUI captures rendered and 17 of
  17 baselines match. CodeQL 2.27.7 (the Action's version) on the References module build reports 0 findings.
- **Pending locally (then).** The full-solution InspectCode run with solution-wide analysis; see the entry above.

## 2026-12-20 — Build 2364: the References Qodana finding

- **Build 2364** ([run 50546418185](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50546418185), `93407a74`):
  the References InspectCode stage now reports 0 findings and Print passes. References then failed in Qodana with one
  new finding, `csharp_injection_rule-CommandInjection` at `ScanOcr.cs:232`, the `Process.Start` that runs Tesseract
  (ff0e8153a, #686). The integration jobs were skipped behind it again.
- **Resolution.** The launch is by design and already constrained: the executable comes from a fixed list of system
  locations, there is no shell, the argument list is fixed and the language list must match the language-code pattern.
  `TesseractOcr` moved unchanged into its own file, and `qodana.yaml` excepts that rule for that one file with the
  reasons stated, like the existing XPath and GUI crash probe exceptions.
- **Verification.** References.Tests 193/193, Build.Tests 524/524 (`QodanaUsesExistingPathsAndReleaseReferences`
  checks that excluded paths exist). Qodana itself needs the licensed linter and was not run here.

## 2026-12-18 (noon) — Build 2363 module findings

- **Build 2363** ([run 50281118323](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/50281118323), `80f06229`,
  contains f144499c6) failed only in the References and Print module jobs on InspectCode findings from the recent CSL,
  coordinate and print contents commits; every integration job was skipped behind them.
  - References: a verbatim regex (`ScanOcr`), an unused deconstructed `cite` and an inverted range collapse
    (`CslCiteGrouping`), an inverted OCLC guard (`ReferenceSourceIdentifier`), the `Ocr` property used directly after
    its pattern check (`SourceCoordinateWorkbench`) and braces on a multi-line `if` (`ReferenceSystemFile`).
  - Print: the fallback links became the `WithFallbackLinks` guard method and `FallbackLinks` returns a collection
    expression (`PrintContents`).
- **Verification.** References.Tests 193/193 (1 skipped as before), Print.Tests 125/125, the style tool clean, and a
  local InspectCode at hint severity on both projects reports 0 findings.

## 2026-12-18 (morning, later) — #393 handoff checks mapped to existing tests

- The c53f2713 handoff on #393 asks for insertion and replacement with a cited subset, explicit uncited items and a
  manual bibliography, stable IDs, deduplication, default validation, undo, and atomic spine, manifest and navigation
  updates. The References suite already states each of these at f144499c6:
  - cited subset, uncited records and no duplicate: `ReferenceSuite.BibliographyGeneration.cs:96` (`CitedSources`,
    `GeneratedList`), stable and reserved IDs: `ReservedIds`, default validation: `DefaultValidation`;
  - manual bibliography: `ImportedBibliography`, `BibliographyDetection`, refused generation: `RefusedGeneration`;
  - undo and duplicate placement: `ReferenceSuite.Bibliography.cs:127`;
  - new resource, spine, manifest and navigation: `ReferenceSuite.BibliographySettings.cs` (`SeparateDocument`,
    `EpubNavigationAndUndo`, `SynchronizedXhtmlAndNcx`, `LegacyNcxIdentity`).
- What remains is the integrated GUI job on a SHA that contains them, which this runner cannot start.
  The issues with a c53f2713 handoff (#393, #444, #464, #470, #588, #602) and the TD items TD-81, TD-83, TD-85, TD-86
  are in the same state: implemented on main and waiting for a dispatched integration run.

## 2026-12-18 (morning) — Integration InspectCode findings fixed ahead of the next dispatch

- **Why.** No completed run has reached the integration InspectCode job (hint severity, zero findings) since the
  module split. A local full-solution run (`--no-swea`, so solution-wide findings such as unused public members are
  not covered) reported 151 findings. The integrated cleanup only removes redundancies (usings, qualifiers,
  parentheses, casts, IDE0001/2/4/5/47), so every other finding would fail that job.
- **Fixed by hand** in App, Build.Tests, Architecture.Tests, the Reading and DocumentModel contract suites,
  Preparation.Tests, Workspaces.TestFixtures and the Catalogs, ModuleBuild and Packaging tools: async overloads with
  the test cancellation token, single enumeration, local functions after an explicit `return`/`yield break`,
  collection expressions, patterns, switch statements, method groups, inverted guards, `field` storage, an empty
  interface body, an unused ribbon helper and a member that hid the outer `PaneFor` (now an explicit interface
  implementation). No assertion changed; tests only had their mechanics restructured.
- **#686 wiring.** The reference locator command now opens the workbench through `ReferenceLocatorRequest.OpenAsync`,
  so the reference maps are built off the UI thread before the dialog opens. 5036bdf63 left this to the App owner.
- **Kept on purpose.** `ZoomTarget.Path` (NotAccessedPositionalProperty) stays: `DocumentCommand` compares the
  focused target by record equality, and the path is what makes a target from another document stale. Two CS8602
  reports at `StudioWindow.cs:113/179` are not compiler diagnostics (the Release build is clean) and were not changed.
  The xUnit1051 reports in Lexicon.Tests and ReviewEngine.Tests need an internal or private overload; both module
  jobs passed in build 2345, so they were left.
- **Verification.** Release build of `BookProof.slnx` with no warnings; Build.Tests 524/524, Architecture.Tests
  71/71, Preparation.Tests 90/90, Reading.Contracts 6/6, DocumentModel.Contracts 4/4, the twelve Workspaces test
  projects all pass, the GUI suite passes 886/886 in four local shards, the duplicate code check is unchanged
  (224 test blocks, 12,468 tokens) and the style tool formatted the changed files.

## 2026-12-18 (01:00) — Build 2345 findings and the duplicate code check

- **Build 2345** (`c08ff441`) failed only in Formatting and Proofing analysis (InspectCode, tests) and the composition
  summary that follows from them. f471fb5a/ceae5b16 clear them: the scripted design dialog records its last request
  (`Offered`) and the same #239/#259 assertions run after the workflow (a flipped expectation fails), a redundant `!`
  and an unused local go, and a nullable string local uses `var`. Formatting.Tests 99/99, Proofing.Tests 21/21.
- **Repository policies:** Build.Tests 524/524. The clone check failed on four selected change blocks that the TD-87
  idle waits made identical; 9840811f shares them as `SelectFirstChange` and refreshes the allowlist (224 blocks,
  12,468 tokens; was 228 and 12,682). Eight selected change GUI checks pass.
- **Next:** a local full-solution InspectCode run (HINT, `--no-swea`, like the module jobs) looks for findings in the
  modules that build 2345 skipped. No build has run on these commits yet: this runner's pushes start none.

## 2026-12-18 (night, later) — App Release build fixed; synchronization is an idle participant

- **Main build:** the user asked this runner to repair what fails the build. b11af533 fixes the CA1822 break from
  b26a76e8 (#675): `ReferenceDialogPresenter` implements `IDialogPresenter<Window>` (which owns `ShowAsync`) and each
  presenter implements `Title` for its own interface. App and SingleView Release builds have 0 warnings without the
  local workaround; Zotero 12, citation 20, bibliography 14 and reference 44 GUI checks and SingleView.Tests 16/16 pass.
  The module failures of builds 2341/2342 (Formatting, Proofing, Automation) were test cleanup patches that the
  AutoFix bot already applied (f7975ec0, adcc1f03, c08ff441); Print passed in 2341.
- **TD-87:** `SynchronizationTask` is registered with `WaitWhenIdle` by the synchronization owner; its 19 plain test
  waits use `WhenIdleAsync`, and `Settle` lost the duplicate wait. The property stays for the Kant corpus waits, the
  capture tool's quiescence comparison and one failure message. Full GUI suite 886/886 in four shards.

## 2026-12-18 (night) — TD-87: change navigation is an idle participant

- **#648 handoff item:** latest-wins module work needed a registered idle participant. `SelectedChangeTask` stays,
  because review actions, linked scrolling and synchronization read it in production and two checks compare it by
  reference, but the document owner now registers it with `WaitWhenIdle`. Its 23 plain test waits (change overview,
  configuration, editing, merge directions, review actions, synchronization) wait with `WhenIdleAsync`; the reference
  comparisons and `await studio.SelectedChangeTask` in the selected batch check are unchanged.
- **Session retirement:** each registration reads the current owner (`_changeNavigator`, `FindController`,
  `SplitView`) when the wait runs, so a replaced session's cancelled work completes and is not waited for twice.
- **Verification:** full GUI suite 886/886 in four shards; style clean.

## 2026-12-18 (early) — #696: analyzer guards checked against current runs (no change)

- **Workflow:** `qodana` and `inspectcode` in `build.yml` still carry the #696 guards (`!cancelled()`, prepare and
  `autofix` succeeded, `autofix.outputs.pushed != 'true'`); `autofix` itself needs successful module builds and
  contract tests when the composition has them.
- **Runs:** in every main build from 2261 to 2332 the module builds failed or the run was cancelled by the next push,
  so `autofix` never ran and the three analyzers were skipped or cancelled before starting (2331: Qodana skipped and
  InspectCode/CodeQL cancelled at the run's cancellation, 23:30:10Z). That is the required blocking, not the #696
  defect, but no run since has shown the analyzers starting after a successful cleanup of the same SHA.
- **Blocking modules in 2332** (`be97cb9e`): Print, Automation, Proofing, Formatting, Zotero.Desktop and the verified
  composition; 2325 failed in RichContent's analysis. These are areas other runners are changing, so this runner did
  not touch them. #696, #669, #626 and TD-87 all wait for the first main build whose modules pass.

## 2026-12-17 (midnight) — TD-87: resource preview, form factor, Find and split preview

- **Two more hooks retire.** `ResourcePreviewTask`: the window tracks the preview that `ShowResourceInspection` starts
  (`TrackStarted( PreviewPresenter.Loading )`), so the replacement check waits with `WhenIdleAsync`.
  `FormFactorRefreshTask` only stored the rebuild that `Events.Start` already counts; the property is gone and the App
  and SingleView touch checks wait for the idle window. No assertion changed.
- **Find waits through a background registration.** A search is queued again by document and pane changes, outside
  commands and event handlers. The Find partial now registers `FindController.Pending` once (`WaitWhenIdle`), and
  `WhenIdleAsync` waits for registered background work too, so `FindTask` and its 16 test waits are gone; no check
  compared it by reference. The Docking check's failure message no longer prints the find's completion.
- **Split preview the same way.** `SplitView.PreviewUpdateTask` is registered with `WaitWhenIdle`, so the window's
  `PreviewUpdateTask` and its App and SingleView waits are gone (`Settle` had a second idle wait in its place).
- **Kept on purpose:** `PdfTextTask` is awaited by source coordinates in production; `BackgroundStyleTask` follows
  every command, so waiting for it everywhere would change the timing of all checks; `DraftReviewTask`, `PositionStatusTask`, `SelectedChangeTask`
  and `SearchTask` are compared by reference to check intermediate states.
- **Other open items without an owner checked:** TD-79/81/83/84/85/86 (#632–#639) are on main and only wait for
  closure evidence; #669 waits for a hosted GUI job containing ce1d929b, like TD-87. #626 waits for its test jobs.
- **Verification:** resource preview step full GUI suite 886/886 in four shards, SingleView.Tests 16/16, workspace
  picker and touch checks; Find step 45 Find checks and full GUI suite 886/886; split preview step full GUI suite
  886/886 and SingleView.Tests 16/16. Style clean. Local builds still need
  the uncommitted `ReferenceDialogPresenter` workaround described below.
- **CI:** build 2325 (contains a7a9f96e) failed in RichContent's analysis (`UnusedVariable` local `book`, not this
  runner's change) and cancelled its GUI shards, so TD-87 still has no hosted GUI evidence.

## 2026-12-17 (late night) — TD-87: DOM inspector and CSS rule links

- **Two more hooks retire.** `DomStructureTask` (EpubStructure's `DomInspector.Navigation`) and `CssSourceTask`
  (Formatting's `ParagraphInspector.CssSourceTask`) were set from breadcrumb, tree and cascade link events without
  `EventWork`. The window now tracks the navigation it hands to each inspector (`TrackStarted` returns the task), so
  the module properties are gone and their two test waits call `WhenIdleAsync`. No assertion changed.
- **Verification:** Formatting.Tests 99/99, EpubStructure.Tests 11/11, DOM, cascade, readiness and overview GUI
  checks, style clean. Full GUI suite 885/886 in four shards: the one failure, "Locked synchronization moves the
  follower while the leader keeps scrolling", is a wall-clock check (16 leader steps of 40 ms, no idle wait inside the
  loop) that passed alone 5 of 5 times on the same build; it is load-sensitive and does not touch the changed code.
- **Main does not build the App at the moment** (not this change): b26a76e8 (#675) moved `Title` and `ShowAsync`
  into `ReferenceDialogPresenter`, a base class that implements no interface, so CA1822 asks for static members.
  Local verification used a temporary, uncommitted workaround (the base implements `IDialogPresenter<Window>` and
  `Title` is virtual); the owner of #675 should pick the real fix.
- **CI:** builds 2256–2273 that contain 42f38744 were cancelled or skipped their GUI shards; 2282/2283 were running.

## 2026-12-17 (night) — TD-87: the idle wait covers event handlers

- **`EventWork.WhenIdle()`.** The one place that starts work from void event handlers now counts the work it started
  and completes once none runs (`BookProof.UI`). `StudioWindow.WhenIdleAsync` waits for the window's `Events` too, so
  any handler a test raises (tab clicks, drags, context menus, shortcuts) is covered without a hook.
- **`DocumentTabActionTask` is gone** from `DocumentTabController` and the window: every tab action runs inside
  `Events.Start`. Its nine test waits now call `WhenIdleAsync`; no assertion changed.
- **New check** `UiTests.EventWorkReportsIdle` (TD-87, #640): idle without work, pending while a second handler runs
  after the first ended, idle after the last handler's failure is reported.
- **CI:** build 2224 contains 4c9ac1767 but failed in TextComparison, Validation and WorkspaceModel module jobs
  (other work), so `test` was skipped again.
- **Verification:** UI.Tests 7/7, DocumentSurfaces.Tests 20/20, App.Tests build, full GUI suite 885/885 in four
  shards, style clean for the changed files.
- **#427 OPF import stays a documented gap:** it needs either a new File setting in the approved V17 inspector, with
  help text in every localization catalog (#521), or a one-shot import command. Both are owner decisions in areas
  other agents own.

## 2026-12-17 (evening) — GUI suite under load, six more TD-87 hooks retired

- **Load run.** The full GUI suite (885 checks, four shards) beside two busy processes on four CPUs passed 885/885
  with the typing clock, the `Execute` handler guard and the `mode-edit` repair. No further load-sensitive check
  appeared.
- **TD-87: the idle wait covers every command and navigation the interface starts.** `StudioWindow.TrackStarted` remembers
  work until it returns, and `WhenIdleAsync` waits for it as well as for the router's `LastExecution` and `Work`.
  `ExecuteAsync` tracks every dispatch, so commands a shortcut, a floating tool window or the file block reveal
  starts are covered; follow-up commands of the publication dashboard and the structure overview and the source
  diagnostic rows are tracked too. Six hooks are gone: `ChangeShortcutTask`, `FloatingToolCommandTask`,
  `SourceNavigationTask`, `FileBlockNavigationTask`, `FollowUpCommandTask` and `DiagnosticNavigationTask`. Their
  test waits now call `WhenIdleAsync`, or are removed where `Execute` already waits. No assertion changed.
  `ProblemNavigationTask` and `LiveProofingTask` stay because checks compare them by reference to prove that no
  navigation or proofing run started; `AdoptionTask` belongs to a successor window; `FormFactorRefreshTask` is read
  by the single-view suite. Verification: App.Tests build, the full GUI suite 885/885 in four shards for both
  steps, style and clone checks clean for the changed files.
- **Pushed:** 72100235 (TD-87 idle wait). CI: builds 2177 and 2182 contain it, but they failed in the Markup and
  PortableStorage module jobs (InspectCode findings in other work), so `test` and `test-macos` were skipped. No CI
  GUI evidence yet. `Track( Task )` was later renamed `TrackStarted`, because `Track( id, control )` already names
  command-control tracking in the same window.
- **Next TD-87 slices are blocked by ownership, not by design.** `DocumentTabActionTask` lives in DocumentSurfaces
  (#650/#654/#655 are changing it). `BackgroundStyleTask`, `CssSourceTask` (Formatting, #677), `PrintPreviewTask`
  (Print, #415–#419/#689) and `DomStructureTask` wait for those areas to settle. The remaining preview, PDF,
  synchronization and position hooks are latest-wins background operations; retiring them needs the idle-participant
  contract described in the 2026-12-09 coordination note on #640, which belongs to #648/#667.
- **#427:** the parity matrix's only gap (`--read-metadata-from-opf`, OPF import into the `meta*` overrides) is a
  PrintSetup command and a PrintModel reader; both modules are under active change by other agents today.

## 2026-12-17 (later) — #567 locl golden check, typing completion load race, the unregistered `edit` command

- **TD-87 hook retirement.** `LanguageTask` had no reader in any test and is gone (04ceaadf); 31 language GUI checks
  pass. `FileBlockNavigationTask` stays: the reveal runs in `CommandRouter.DispatchAsync` after `ExecuteAsync`
  returns, so the router's `LastExecution` does not contain it. `FindTask` stays: Find reports through `Work`, but
  its search starts after a queued delay that the idle wait does not see.
- **#567 open point 2 (af3223b5).** New Print check "Italic Serbian Cyrillic reaches the PDF in its Serbian letter
  forms while its text layer keeps the letters of the book". DejaVu Serif Italic (the application's bundled font,
  now a test resource) has SRB `locl` for б г д п т and maps those forms to U+F6C4–U+F6C8. The check prints the
  five letters in italic as sr-Cyrl, as Russian and as the U+F6xx code points, uncompressed: the sr-Cyrl text
  content equals the drawn forms, Russian differs, and the text layer of both reads "бгдпт". Print suite 122/122.
  Open points 3 (no fixed page count; the sample uses the platform's default serif, so a fixed count would differ
  between Linux and macOS) and 4 (A6 footnote placement is engine behavior in the pinned fork) are unchanged;
  point 1 still needs the owner's decision 6.
- **Typing completion load race (9236ff2b).** "Manual completion cancels an already queued typing popup…" failed
  10 of 20 runs beside six busy processes. Diagnosis: the typing task had run to completion and the popup was open
  ("Element name · 47 local suggestions") right after `KeyTextInput`, because the headless input pumped the
  dispatcher past the real 120 ms pause. The pause now uses a `TimeProvider` from the source host
  (`TimeProvider.System` in the application); the test holds it, switches to manual-only completion, then
  releases it. Assertions unchanged; 20 of 20 under the same load.
- **"Content commands follow both books, PDF focus and the return to editing" (#646, TD-82).** It ran
  `Execute( demo, "edit" )`. No version since the test's commit 1c634b58 registers `edit` (the layout presets are
  `layout-edit`, the Edit mode is `mode-edit`, captioned "Return to editor" in Compare), so the command was a
  silent no-op and PDF focus stayed. The check now runs `mode-edit` and passes; its assertions are unchanged. The
  GUI `Execute` helper fails at once on an identifier without a handler.
- **Verification.** With these changes (main at 9236ff2b) the full four-shard GUI suite passed 885 of 885 top-level
  checks, so no other check executes an unregistered command.
- **#427 Calibre parity matrix (8c4d9475).** `docs/design/CALIBRE-PARITY-427.md` maps all 113 `OptionRecommendation`
  options of Calibre 9.19.0 (read from the Ubuntu package source, Calibre not run) to the 149-entry print settings
  registry and its ribbon commands: 75 direct, 23 adapted, 13 superseded, 1 not applicable (`--timestamp`) and 1 gap.
  Each row gives Calibre's default and source line. The gap is `--read-metadata-from-opf`: nothing imports an OPF
  file into the output-only metadata overrides; it needs a follow-up issue in the Print area, which other runners are
  changing today. The rest of #427 (six-ribbon workspace, inspector, previews) is not touched by this slice.

The owner resumed this runner on issues after the modularization handoff. TD-87 was unassigned and not `active`.
VasoliChatGPT asked on 2026-12-15 to reproduce each of the three load-sensitive checks before changing mechanics.

- **Automation partial Apply (reproduced, fixed).** "Automation discards a pending partial Apply when another view
  replaces the plan" protects #648 and #598: a plan saved before the partial Apply's worker returns retires the
  transaction. The check replaces the plan right after `ExecuteAsync` returns. When the main thread is preempted
  between `Task.Run` and its `await`, the worker in `RevisionTransforms.ApplyAcceptedAsync` (and the one in the Core
  transaction) can finish first; the continuations then run synchronously inside `ExecuteAsync` and commit before
  the test replaces the plan. Reproduction: a temporary spin until each worker completed, placed before both awaits,
  made the check fail every time with the CI message "The replaced plan wrote its chosen stages into the book".
  Fix: the accept worker's result returns in a later dispatcher turn
  (`ConfigureAwaitOptions.ContinueOnCapturedContext | ForceYielding`, as `EditingSession.Drafts` already does), so a
  plan replaced or a request cancelled after the command started always reaches `ct.ThrowIfCancellationRequested()`
  first. With the injection still present the check passed.
- **Status bar Cancel (reproduced, fixed).** "The status bar reports a running operation and its Cancel stops it…"
  protects the status bar contract: Cancel stops an opening without replacing the book. The 1.7 KB sample reads so fast
  that the same preemption lets `ProjectInputs.OpenBookAsync` continue synchronously, replace the book and start
  presenting it before Cancel. The same injection reproduced "UI task did not complete" every time. Fix: the project,
  book and scan reads in `ProjectInputs` return in a later turn (`ReadReturnsInLaterTurn`); the injected check passed.
- **Reading columns (not reproduced, unchanged).** "Reading columns follow the pane width…" passed 30 of 30 runs
  beside a concurrent three-shard GUI run, and with a 1.5 s delay injected into the review analysis worker. Its one
  failure (offset 1335, block at 2055, partial run at 1a6fb912) stays an observation; no mechanics were changed.
- **One idle wait.** `WorkProgress.WhenIdle()` completes when the last reported run ends or is cancelled (Shell test
  "The idle wait completes only after the last reported run ends or is cancelled"). `StudioWindow.WhenIdleAsync()`
  waits for the router's last command and that idle state until neither runs. The GUI helpers `Execute` and `Settle`
  wait on it; `Settle` previously pumped `CommandTask`, which the idle wait includes. No assertion changed. The 29 feature
  hooks stay; they retire one by one as later slices show that the idle wait covers each use.
- **Verification.** A full four-shard GUI run with the idle wait (885 top-level checks at 8a457236 plus these changes)
  passed 881. Two of the four failures were regressions on main, fixed in this batch (below). The other two also fail
  without the idle wait. Findings, Shell, Preparation and Automation tests pass; the style check is clean; the clone check
  reports no clone in a changed file (its 182 new entries elsewhere predate this work).
- **Regressions on main fixed here.** "Blocked semantic Export navigates committed errors…" failed alone: 5b0f2cf3 (#681)
  moved blocked-write navigation into Findings and dropped the branch that restored the refusal when nothing could be
  selected, so "Opened Validation" replaced "Validation failed". `FileBlockNavigator.OpenAsync` returns the refusal again
  (new Findings test). "Every supplied icon geometry represents a command…" reported `float`: 1f621c62 (#651) gave the
  dock actions ShellText captions, which the check's source pattern did not recognize; the pattern accepts any catalog.
- **Still failing, not caused here, left to their owners.** "Content commands follow both books, PDF focus and the return
  to editing" fails alone with and without these changes, also at f42d6d02, at its check after `Execute( demo, "edit" )`:
  no source registers a command with the ID `edit`, and PDF focus stays (#646, TD-82, an area under active change).
  "Manual completion cancels an already queued typing popup…" fails under load at its first check, before the test runs a
  command: 3 of 15 loaded runs without the idle wait, 1 of 15 with it. The typing request was not pending right after the
  keystroke; it is not yet reproduced deterministically.
- **Commits.** e04d307f (load races), ce50b5be (blocked write refusal), f42d6d02 (dock icon pattern) and 0e568a56 (idle
  wait), pushed to main. Next TD-87 slices: retire feature hooks whose uses the idle wait covers.

## 2026-12-15 — Handoff: modularization stopped at the owner's request (#649, #677, epic #643)

The owner asked for a full stop and a complete handoff, and then for everything to be merged to main and the
working branches to be deleted. Nothing is running. This section says what is done, what is owed, what is left and
how it is planned. The per-step evidence is in the next section.

### State of the branches

- **main** holds everything: every verified step up to the review, findings, find and scan panels (`dbc68f57`)
  and batch 7, the print model out of Core (`56f22480`), which the owner had merged before its full verification.
- The progress branch `claude/wizardly-darwin-2rw82a` is merged: its tip differs from main only by this handoff.
  No work of this runner exists outside main. The session's credentials may not delete a remote branch (both
  `git push --delete` and the API were refused), so the owner deletes it; `claude/focused-pascal-dhscce` has no
  commit that main lacks and can go with it.
- `claude/focused-newton-aq9i6x` (one draft commit, the #543 shrinking baseline) and
  `claude/td82-availability-1796912058` (one unverified draft commit, TD-82) are merged at the owner's request with
  main's content kept (`dea4142f`, `33d664c0`): main delivered both differently since (the zero-finding gate of
  2026-12-07; the router's content-sensitive commands of 2026-12-13, #646), and the drafts conflict with that. The
  TD-82 draft's GUI check, that every placed control is enabled exactly when its command is available, was not
  carried over; whoever closes #635 decides whether main should assert it. Both branches can be deleted.
- Two remote branches of VasoliChatGPT hold commits that main lacks and were not touched:
  `ci/deterministic-autofix` (seven commits) and `maintenance/native-subissues-20261209` (four commits, one of
  which deletes 1773 files and must not reach main). The dependabot branches back open pull requests and
  `gh-pages` is the published site.

### What is done (owner direction of 2026-12-15: a module owns its whole domain)

| Step | Commit | Moved |
|---|---|---|
| Formatting catalog, domain and dialogs | `88aee4c3` … `916f4619` (#677) | style library, promotion, catalog maintenance, book design, paragraph workflows and dialogs from Core and the App to `BookProof.Formatting` |
| Shared UI package | `c686cea3`, `60645fc7` | dialog base, shared controls, icons and fonts to `BookProof.UI` |
| Citation engine and dialogs | `a92865fc`, `c2e55990` (#659) | Core/References and the reference and Zotero dialogs to `BookProof.References` and `BookProof.Zotero` |
| Source completion and folding | `7923b3a8` (#644) | to `BookProof.SourceEditing` |
| Transform, proofing and typography dialogs | `2e66d56c` | to Automation, Proofing and Formatting |
| Preparation domain | `519f80c3` | Core/Preparation (7.1k lines) to the headless `BookProof.Preparation` |
| Publication, rich content, reading and source dialogs | `2d8fa3a9` | to EpubStructure, RichContent, Reading and SourceEditing |
| Document views, PDF display, source editor | `ef4e3bab` | to DocumentSurfaces, PdfEvidence and SourceEditing |
| Review, findings, find and scan panels | `dbc68f57` | to Review, Findings, Navigation, PdfEvidence, Proofing and Reading |
| Print model (batch 7, **full verification owed**) | `56f22480` | Core/Print to the headless `BookProof.PrintModel` |

Every module that received interface code owns its localization catalog, its layout file and the tests that moved
with its classes. Twenty package catalogs exist on main beside the host's `UiText` and Core's `ErrorText`.

### Measured distribution (nonblank `.cs` and `.axaml` lines)

| | before batch 7 (`dbc68f57`) | main with batch 7 (`56f22480`) |
|---|---|---|
| Source total | 124.7k | 124.7k |
| App | 36.6k (29.4 %) | 36.6k |
| Core | 36.1k (29.0 %) | 29.3k |
| App + Core | 72.8k (**58.4 %**) | 65.9k (**52.9 %**) |

The share was 72.0 % before the Preparation move (`519f80c3`). The largest modules are References 10.1k, Preparation
7.1k, PrintModel 6.9k (batch 7), Formatting 4.8k, Print 4.6k, DocumentSurfaces 3.9k and SourceEditing 2.6k; no
module dominates. The tests lag: the application's suite holds 38.7k and Core's 13.4k of 82.1k lines (63.5 %).

### Batch 7 on main, full verification owed: the print model to `BookProof.PrintModel`

The entry "Print model to its own headless package" below and the inventory section "Print model move (#649)"
describe the step. Its *Checks* line states exactly what was run on the final tree and what was not.

- *Owed.* Core.Tests, Formatting.Tests and References.Tests; InspectCode of the Core tests, Formatting, References
  and the Print tests; the full `tests/ci` run; the verification in a clean worktree (solution build, GUI suite in
  four shards, single view, Core Serbian, Zotero edition). A failure there is a defect of `56f22480` to fix on main.
- *Decision to confirm.* The ribbon renderer names PrintModel because the validation ribbon places the print
  preflight control with `PrintRibbonPlacement`. The alternative is to move the two placement types to
  `BookProof.Ribbon.Contracts` and let PrintModel reference the contracts.

### What is left, in the planned order

Priority stays the owner's: redistribute what exists before writing anything new; consider every module for every
block and prefer the specialized module over a core one; keep any module from becoming dominant; report the
distribution after every step.

1. **The owed verification of batch 7**, as above.
2. **Batch 8, print interface (about 2.4k lines).** `App/Print` (6 files), `App/Shell/Panels/Print` (5 files),
   `Localization/PrintSettingText`, `Dialogs/Output/PrintPreflightDialog`, `Commands/Print/PrintRibbonCommands` and
   119 `UiText` keys to a new session module that both hosts always reference (working name
   `BookProof.PrintSetup`). It cannot be `BookProof.Workspaces.Print`, because a workspace module is optional, nor
   `BookProof.Print`, which single-view heads do not carry. Seams: `PrintPreviewOptions` comes from
   `Configuration/StudioOptions.cs`; `PaperFavorites` uses the host's `PreferenceStore`; `ShortcutConvention`
   belongs in the UI package.
3. **Shell panels (about 2.5k lines).** `App/Workspace` (docking, 1.0k), `App/Shell/Panels` (inspector, status,
   navigation and ribbon panels), `App/Status` to `BookProof.Shell`; `App/Shell/Ribbon` (0.5k) to
   `BookProof.Ribbon`.
4. **Remaining dialogs (2.4k lines).** `Dialogs/Preparation` (0.4k) to Automation; `Layouts`, `Services`,
   `Formatting`, `Drafts`, `History`, `Recovery` to their owners or the shell.
5. **Studio window partials (`App/Studio`, 23.4k lines, about eight steps).** By folder: Editing 4.4k, Documents
   3.9k, Shell 3.3k, Navigation 2.5k, Ribbon 2.3k, Review 1.7k, Print 1.2k, Structure 1.1k, Files 1.0k, Pdf 1.0k,
   Automation 0.5k, References 0.3k, Ink 0.2k. Each partial's behavior moves to a session or participant class of
   the owning module that takes explicit contracts; the window keeps thin wiring. This is the riskiest part and
   the one where the estimate is least certain. Composition, startup and the window itself stay in the host.
6. **Core domains (about 20k lines, four or five steps).** `Core/Source` 8.0k (Structure 3.4k, Typography 1.9k,
   Formatting 0.8k) to SourceEditing, Formatting and EpubStructure where they are not the document model;
   `Core/Editing` 7.1k (Optimization 1.1k, Contents 1.0k, DirectFormatting 0.6k, Images 0.4k, Metadata 0.3k) to
   EpubStructure, Formatting and RichContent, with transactions, history, state and snapshots staying in the
   kernel; `Core/Review` 5.2k (Inspection 1.2k and Accessibility to Findings, Proofing 0.9k to Proofing,
   Classification and Persistence to Review or the kernel); the 1.4k left in `Core/References`.
7. **Tests.** A shared view-test harness, so that a package suite can construct a view without the studio window;
   then the window-free GUI checks (owed lists are in each step's entry) and the Core checks move with their
   classes. Only checks that need all modules stay in the integrated suites.
8. **Closing work.** The integrated run after modularization; the 46 InspectCode findings of the App; the
   timing-sensitive GUI checks; the documents; the owner's confirmation of the decisions listed below.

The expected end state is a host of about 10k lines and a Core kernel of about 12k (Books, Markup, Workspace,
Rendering, Infrastructure, the document model), that is 18 to 20 % of the source. That is about 20 steps and 40 to
45k lines; a step took 1.5 to 2.5 hours here, most of it verification, so 35 to 45 hours of runner time.

### How a step is done and verified

1. Map the block: who uses each class, which `UiText` or `ErrorText` keys only it uses, which tests assert it.
2. Move the files with their namespace, add the module reference, move the keys with
   `python3 scripts/move_catalog_keys.py [--source <catalog>] <target catalog> <namespace> <keys…>`, regenerate the
   Cyrillic catalogs with `dotnet run --project tools/BookProof.Catalogs -c Release`, state the dependency in
   `build/modules.json` and run `node scripts/module-matrix.cjs --write`.
3. Move the tests with their classes and keep their assertions; record every change of test mechanics in the
   commit message with the issue it traces to.
4. Check the changed module and its dependents: Debug build, InspectCode at HINT on source and tests, Release
   build, package tests. Run `python3 scripts/format_code.py`, `python3 scripts/check_clones.py` and
   `python3 -m unittest discover -s tests/ci`.
5. Before pushing, verify the commit in a clean worktree: Release build of `BookProof.slnx`, the single-view tests,
   the GUI suite in four shards (`BOOKPROOF_TEST_SHARD=index/4`), the Core Serbian check and the Zotero edition.
   A GUI failure counts as timing only when the same binaries pass the check alone three times.
6. Push to main and record the commit, the checks and the distribution here.

A source folder holds at most twelve `.cs` files; style classes go through `StudioClasses`; a module suite may
reference only the declared dependencies of its module, so an assertion that spans two modules is either split
with both halves kept or placed in a contract project of `build/modules.json`.

### Decisions taken without the owner (to confirm)

- The language dialogs live in SourceEditing; `SourceContextMenu` stays in the host.
- Preparation is a headless package of its own, not part of Automation (open question 7 of the inventory).
- `StylePresentation` and `FontCatalog` live in DocumentSurfaces; Formatting references DocumentSurfaces.
- The PdfEvidence assembly is built for every platform.
- Proofing references Findings; the change search label is built by Review and passed to Navigation; the
  correction panel belongs to Review; `DocumentPlaceSearch` stays in the host as composition.
- The print model is a package of its own and stays on single-view heads (open question 6); Ribbon references it.
- The wording of the geometry rule in AGENTS.md (module dialogs state their geometry in their own layout file).

### Known timing-sensitive GUI checks (fail only under the four-shard load, pass alone)

- "Automation discards a pending partial Apply when another view replaces the plan": the worker can finish before
  the test replaces the plan. A race of the test.
- "The status bar reports a running operation and its Cancel stops it…": `UI task did not complete`.
- "Reading columns follow the pane width…": see the entry of 2026-12-14 below.

### Issues

- #649 and #677 keep `runner: opus`; `active` is removed with this stop. #644, #646 and #659 belong to
  VasoliChatGPT and were not touched. This runner closes no issue.
- This account's pushes start no workflow. An integrated run has to be dispatched by another account
  (`run_integration`); the closures listed in `docs/RUNNER-HANDOFF.md` (#585, #595, #596, #598, #626, TD-81, TD-83,
  TD-85, TD-86) wait for it, and so does the CI evidence of #573, #621, #521 and #595.
- 114 issues are open: 72 `design`, 12 `technical-debt`, 7 with `runner: opus`. The owner's stop condition for the
  loop is zero open issues, so the design backlog follows the modularization.

## 2026-12-14 — Taking over the modularization work (#646)

- **Owner instruction.** This runner continues the command migration that VasoliChatGPT left at f596b700. Verification
  follows the pipeline: a changed module is checked with its dependents, and the integrated GUI suite runs once the
  module migration is finished.
- **Local module check.** For each changed module: scoped InspectCode (2026.3.0.2, HINT, zero findings) on its source
  and test projects, Release build and the package tests. The host still has to compile, so every slice also passes
  the Release build of `BookProof.slnx`, the format and clone checks, the command matrix check and `tests/ci`.
  CodeQL and Qodana are not available locally; the module jobs on GitHub cover them.
- **Baseline.** `BookProof.slnx` at f596b700 builds in Release with zero warnings.
- **1a6fb912 — inline formatting and the format painter in Formatting.** Nine exact handlers. Formatting: InspectCode
  clean on source and tests, 7 package tests passed. 353 CI tests passed. Formatting has no dependent module.
- **f73ed37d — footnote, endnote and index commands in RichContent.** Six exact handlers. RichContent: InspectCode
  clean on source and tests, 7 package tests passed. 355 CI tests passed. RichContent has no dependent module.
- **766dac23 — page marker, thematic break and anchor commands in RichContent.** Five exact handlers. RichContent:
  InspectCode clean on source and tests, 8 package tests passed. 357 CI tests passed. 1e6a605b regenerates the
  command matrix that 766dac23 left stale by one test file name; a piped check had hidden its exit code.
- **885d0266 — contents, page list and structure overview commands in EpubStructure.** Four exact handlers.
  EpubStructure: InspectCode clean on source and tests, 5 package tests passed. 359 CI tests passed. The three
  metadata commands stay in the host: they register with the session group and share the package rule.
- **cabb29ff — package metadata, cover and manifest commands and their rule in EpubStructure.** Three exact handlers
  in the session refresh group. The module owns the package rule that the host and the structure overview now ask
  for. EpubStructure: InspectCode clean, 6 package tests passed. 361 CI tests passed.
- **Links and images in RichContent (this commit).** Five exact handlers in the editing group; Remove image has no
  palette entry. RichContent: InspectCode clean, 9 package tests passed. 363 CI tests passed.
- **Style library and selection commands in Formatting (this commit).** Fifteen library and two selection handlers
  with six per-style namespaces; the module keeps the two refresh groups apart. Formatting: InspectCode clean on
  source and tests, 8 package tests passed. 367 CI tests passed. Release build of `BookProof.slnx`: 0 warnings.
- **Owner feedback on the module split (2026-12-15).** The owner inspected seven or eight modules and found that none
  owns its localization, graphics or ribbon appearance, and that the modules are far from owning their domain.
  Measured at 47788614: Core 52,466 and App 50,386 nonblank C# lines (86 % together); References, Print, Zotero and
  Lexicon 8,843; all other module packages about 8,500 together. Formatting has 340 lines while its domain has about
  4,000 lines in Core and as many in App. The command slices of #646 move registrations, not domains. MOD-06 (#649)
  and the functional extractions MOD-11…MOD-19 and MOD-33…MOD-40 are open and not started, and ADR-5 keeps domains
  in Core. Direction taken from the owner's remarks: stop adding thin command slices and extract one module end to
  end as the pattern, starting with Formatting (#677): domain logic, dialogs and controls, its own catalog and
  icons. ADR-5 needs the owner's explicit revision before Core domain folders move.
- **Formatting extraction map.** A read-only audit at 899d4eb4 mapped the domain's dependencies; the map and the
  nine-step order are in the inventory ("Formatting extraction map (#677)"). Steps 1 to 3 need no decision. Step 4
  (a public transaction API on `EditingSession` or `InternalsVisibleTo`) changes ADR-4 and ADR-5, and step 6 moves
  the TD-30 owner file `Themes/StudioClasses.cs`, which AGENTS.md pins to App. Both wait for the owner.
- **Formatting owns its catalog (this commit, #649 and #677 step 1).** 31 entries moved from `UiText` to
  `src/BookProof.Formatting/Localization/FormattingText` with `scripts/move_catalog_keys.py`. The module reads typed
  accessors; `ILocalizedModule` gives the host the catalog for keys it receives by name, and `UiText.Lookup` falls
  back to the catalogs of the installed modules. The package ships both Serbian satellites and depends on the
  accessor generator, so `build.yml` gives Formatting its own generated job. Release build of `BookProof.slnx`:
  0 warnings. Formatting: InspectCode clean on source and tests, 10 package tests passed. Modules (contract
  changed): InspectCode clean, package tests passed. 368 CI tests passed. Filtered GUI checks
  that read the moved entries through the host (ribbon tips, style refactoring, style gallery, typography, font
  picking, Serbian catalogs): 21 passed. Core Serbian catalog checks: 3 passed.
- **88aee4c3** is the catalog commit above.
- **The domain's remaining own text in the Formatting catalog (this commit, #649 and #677).** 272 further entries
  that only the 31 formatting files of the application read (style, typography, Unicode and paragraph dialogs,
  the style and typography window workflows, the font catalog) moved to `FormattingText`; 46 source and test files
  read them through the module's accessors. The catalog has 303 entries, `UiText` 3,396. Release build of
  `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 10 package tests passed.
  368 CI tests passed. Filtered GUI checks (style, typography, font, paragraph, format, Unicode, Serbian, dash,
  character): 149 passed, 0 failed. Core Serbian catalog checks: 3 passed.
- **323b19c9** is the commit above.
- **Owner confirmation (2026-12-15).** After reviewing 323b19c9 the owner noted that it moved resources only: no test
  moved, and the 31 application files it touches belong to the module's domain but are not in it. "That was only an
  example, but a module must own its whole domain, not only those resources." This confirms that domain code leaves
  Core and the application for its module, which revises ADR-5, and authorizes the means: a public transaction seam
  on the session and a shared UI package for dialogs. The TD-30 owner file keeps its relative path and its role.
- **Leaf formatting helpers out of Core (this commit, #677 step 2).** `FontSizeSteps`, `CssLengthSteps` and
  `ParagraphFormatting` with `SelectedCssValue` moved from Core to `src/BookProof.Formatting` (132 lines), and the
  font ladder check and the three paragraph summary checks moved from the Core suite to the package tests. The Core
  check of relative units reads `DesignDocument.Formatting` for its paragraph instead of the moved summary.
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 14 package tests
  passed. Core (changed): InspectCode clean, 621 package tests passed. 368 CI tests passed. Filtered GUI checks (font,
  paragraph, style editor, named style, format): 75 passed, 0 failed.
- **Style library workflows in the module (this commit, #677 step 3).** New, duplicate, modify, rename, delete,
  replace, merge, import, export, remove unused and book themes left `StudioWindow.StyleManagement.cs` (257 to 91
  lines) for `src/BookProof.Formatting/Styles/StyleLibraryWorkflows.cs`. `IStyleLibraryHost` and
  `IStyleLibraryDialogs` state what the module needs from the application; the window implements both as private
  adapters, so the GUI checks still drive the dialogs through `IStudioDialogs`. Nine package tests drive the
  workflows without a window (rename, stale answer, no revision, new/duplicate/modify, delete, remove unused,
  replace, export, import, themes); merge keeps its GUI check only. 55 more entries moved to `FormattingText`
  (358; `UiText` 3,341).
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 23 package tests
  passed. 368 CI tests passed, format and clone gates clean. Filtered GUI checks (style, theme, design, color,
  palette, ligature): 185 passed, 0 failed. Core Serbian catalog checks: 3 passed.
- **Book design and color workflows in the module (this commit, #677 step 3).** `StudioWindow.DesignGallery.cs`
  (125 to 29 lines) and `StudioWindow.BookColors.cs` (74 to 18) keep only the command registration. The workflows
  are `src/BookProof.Formatting/Designs/BookDesignWorkflows.cs`, with `IBookDesignHost`, `IBookDesignDialogs` and the
  built-in palettes (`BookColorPresets`). `BookStyleTargets` is the shared owner of capturing a book, checking that
  an answer still belongs to it and reporting the result. The window's adapter file is
  `StudioWindow.FormattingHost.cs` (was `StudioWindow.StyleManagement.cs`). Five package tests cover the designs and
  colors (#239, #255 to #261).
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 28 package tests
  passed. 368 CI tests passed, format and clone gates clean. Filtered GUI checks (design, color, palette, theme,
  style, gallery): 190 passed, 0 failed. Core Serbian catalog checks: 3 passed.
- **Transaction seam and the book design domain out of Core (this commit, #677 steps 4 and 5).**
  `EditingSession.EditRevisionAsync` is the public seam for a module's revision edits. `BookTheme`, `BookThemes`,
  `BookThemeStore`, `BookPalette`, `BookDesignOrigin` and `BookDesignFile` (616 lines) moved from
  `src/BookProof.Core/Editing/Styles` to `src/BookProof.Formatting/Designs`, their session operations became the
  `BookDesignSession` extension block, and 24 `ErrorText` entries moved to `FormattingText` (382; `ErrorText` 874).
  Core publishes the kernel API the domain needs (`BookAssets`, five `BookStyles` members, `BookColorStylesheet`,
  `Book.LocalStylesheetPaths`, `BookFiles.Remove`, `OutputFile.WriteTextAsync`, `NamedStyleSnapshot` conversions, four
  `EpubFormat` constants). Five Core test files with 10 tests moved to the package tests unchanged in their
  assertions, with their provenance backfilled; the helpers both packages use moved to the shared fixtures.
  `scripts/move_catalog_keys.py` takes `--source` for entries that leave `ErrorText`.
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 38 package tests
  passed. Core: InspectCode clean, 611 package tests passed (621 before the 10 moved). 368 CI tests passed, format
  and clone gates clean. Filtered GUI checks (design, color, palette, theme, style): 183 passed, 0 failed. Core
  Serbian catalog checks: 3 passed.
- **Style library operations out of Core (this commit, #677 step 5).** `StyleUsage`, `StyleReplacement`,
  `StyleMerge`, `StyleLibrary`, `StyleLibraryImport` and `StyleInventory` (689 lines) moved from
  `src/BookProof.Core/Editing` to `src/BookProof.Formatting/Styles`. Their seven session operations are the
  `StyleLibrarySession` extension block, and 11 `ErrorText` entries moved to `FormattingText` (393; `ErrorText`
  863). Core adds the synchronous form of the transaction seam (`EditRevisionAsync( Action<Book>, … )`) and
  publishes `BookStyles.RemoveDefinitions`, `DirectFormatting.OwnsClass`, three `CssRules` members and
  `DesignDocument.Document`/`GetBlocks`. Four tests moved to the package tests with unchanged assertions and
  backfilled provenance: the two inventory tests (#466), style usage (#252, c7d01f66) and the library file round
  trip (#254, 6b04d412). "Removing unused styles refuses a damaged named stylesheet…" (#251, 5dacd0ec) protects
  `BookStyles` and stays in Core. The stylesheet fixture (`CssSession`, `CssSheet`, `CssPage`) moved to the shared
  fixtures because both packages use it.
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 42 package tests
  passed. Core: InspectCode clean, 607 package tests passed (611 before the 4 moved). 368 CI tests passed, matrix,
  format and clone gates clean. Filtered GUI checks (style, inventory, usage, import, export, merge, replace,
  design): 238 passed, 0 failed. Core Serbian catalog checks: 3 passed.
- **Style promotion out of Core (this commit, #677 step 5).** `StylePromotion`, `StyleSeeds` and
  `StyleUpdatePreview` (304 lines) moved from `src/BookProof.Core/Editing/StylePromotion` to
  `src/BookProof.Formatting/Styles/Promotion`; the four session operations are the `StylePromotionSession` extension
  block and four `ErrorText` entries moved to `FormattingText` (397; `ErrorText` 859). The kernel keeps the generated
  layer and states `DirectFormattingLayer` (read-only view), `GeneratedStyleCleanup.RemoveRedundantProperties` (now
  next to the layer), the lexical model (`SourceTextRuns.Scan`, `SourceTextRun`, `SourceElement`, `SourceAttribute`),
  `EditingSession.Id`, `CheckParagraphSelection` and `BookStyles.RequireUniqueName` as public API. The six promotion
  tests (#219, c13e97b4) moved to the package tests with unchanged assertions; `StyleHistoryRoundtripAsync`,
  `CheckDirectValue` and `ListElement` moved to the shared fixtures. `scripts/move_catalog_keys.py` no longer adds an
  import that the project's `GlobalUsings.cs` already states.
  The architecture test caught 14 files in `src/BookProof.Formatting/Styles` (limit 12), so promotion has its own
  subfolder.
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 48 package tests
  passed. Core: InspectCode clean, 601 package tests passed (607 before the 6 moved). 368 CI tests passed, matrix,
  format and clone gates clean. Filtered GUI checks (style, promot, format, selection): 157 passed, 0 failed. Core
  Serbian catalog checks: 3 passed.
- **Catalog maintenance out of Core (this commit, #677 step 5).** Renaming a style, deleting an unused user style
  and finding and removing unused styles moved from `BookStyles` to
  `src/BookProof.Formatting/Styles/Catalog/StyleCatalogMaintenance.cs` (with `UnusedStyles`); the three session
  operations are the `StyleCatalogSession` extension block and four `ErrorText` entries moved to `FormattingText`
  (401; `ErrorText` 855). Core states `Book.ReadClassUsage` (`ClassUsage`), `BookStyles.SavedCatalog`,
  `BookStyles.IsBookClassStyle` and `CharacterStyles.Owns` as public API, and its private style transaction now calls
  the public seam. "Removing unused styles refuses a damaged named stylesheet…" (#251, 5dacd0ec) moved to the package
  tests with unchanged assertions. The inventory states what stays in Core after step 5 and why (the named-styles
  storage, the session's basic style edits that Core's own tests use, direct formatting, optimization).
  Release build of `BookProof.slnx`: 0 warnings. Formatting: InspectCode clean on source and tests, 49 package tests
  passed. Core: InspectCode clean, 600 package tests passed (601 before the one moved). 368 CI tests passed, matrix,
  format and clone gates clean. Filtered GUI checks (style, unused, renam, delet, theme): 100 passed, 0 failed. Core
  Serbian catalog checks: 3 passed.
- **Shared UI package (this commit, #677 step 6, #649).** `src/BookProof.UI` (`BookProof.Module.UI`) is the first
  library project with Avalonia. It took `StudioClasses` (same relative path, still the one owner, TD-30 #529),
  `StudioControls`, `ViewChoice<T>`, `StudioLayout` and `EventWork` from the application, and it owns `ControlsText`
  (`Cancel`, `InvalidLayoutMetric`; `UiText` 3,339). New in the package: `DialogForms` (the builders that
  `StudioDialog` held) and `DialogView` (the content base of a module's dialog). The application keeps
  `StudioDialog : Window`, which now forwards to a `DialogForms`, and gains `DialogViewWindow`, which shows a
  module's `DialogView`.
  **Why the window base did not move.** The first design moved `StudioDialog` into the package. The desktop build,
  the gates and the full GUI suite passed, and then `tests/BookProof.SingleView.Tests` failed to build with 141
  errors: the single-view head compiles the application's sources against its own `Window` (a `ContentControl`),
  so a compiled dialog base that derives from Avalonia's `Window` cannot serve both heads. The single-view tests are
  not in `BookProof.slnx`; build them separately after any change to shared UI.
  Test changes, with their source: the TD-30 architecture check reads the owner file in `src/BookProof.UI` and
  accepts `public` members (#529; every assertion kept); the static-analysis gate and the module-build check follow
  the new path and the new consumer of the catalog fixtures; `CATALOGS`/`MODULE_CATALOGS` and the Core Serbian
  catalog list gain `ControlsText` (#649, #521); `SingleViewSuite.Touch.cs` imports the package's controls. No
  behavioral assertion changed. `tests/BookProof.UI.Tests` adds 12 checks with provenance comments (#495, #529,
  #649, #521, #677, #572, #484).
  `SideCaption` stayed in the application as `UiText.Caption( BookSide )` because it reads `UiText`. The AXAML
  themes, icons and fonts are still in the application (step 7b and #649).
  Release build of `BookProof.slnx`: 0 warnings. Single-view tests build with 0 warnings; 16 passed. UI package:
  InspectCode clean on source and tests, 12 package tests passed. 368 CI tests passed, matrix, format and clone
  gates clean. Full GUI suite in four local shards: 888 of
  891 checks passed. The three failures are the icon check (#53, below) and two checks that pass alone, twice each
  (the load observation below). Core Serbian catalog checks: 3 passed.
- **Formatting dialogs into the module (this commit, #677 step 7a).** Fourteen dialog files (rename, style catalog
  base, export, import, inventory, merge, replacement, usage, unused styles; paragraph properties, style from
  selection, style update; book design import, book themes) moved from `src/BookProof.App/Dialogs` to
  `src/BookProof.Formatting/Dialogs/{Styles,Properties,Designs}` as public `DialogView` classes. `StudioDialogs`
  shows them through `DialogViewWindow`. Six catalog entries moved to `FormattingText` (407) and six shared dialog
  words to `ControlsText` (8); `UiText` 3,327. Formatting now depends on `BookProof.Module.UI`.
  Tests: `FormattingSuite.Dialogs.cs` adds five package checks that build the views on the headless platform without
  a window or the application (#246, #218, #219, #251, #252/#248; each states its source). Four GUI checks that
  construct these dialogs now wrap the view in `DialogViewWindow` and read `Candidate` from the view; their
  assertions are unchanged and three gained their missing provenance (#217 df476783, #218 74f19d1a, #219 c13e97b4).
  Still in the application: `StyleEditorDialog`, `BookPaletteDialog`, `DesignDefinitionDialog`,
  `StyleOptimizationDialog` (blockers in the inventory). The views read two layout metrics and their window geometry
  from the application's `StudioLayout.axaml` until step 7b.
  CI test changes: `test_module_build.py` accepts the shared UI package as a dependency of Formatting (the exact
  list still refuses any other package; the layout and editor independence of #648 is unchanged), and
  `scripts/command_matrix.py` reads the `Styles` category from the catalog that owns it (the matrix keeps 372 rows).
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings, 16 passed. Formatting:
  InspectCode clean on source and tests, 54 package tests passed (49 before). UI package: InspectCode clean, 12
  package tests passed. 368 CI tests passed, matrix, format and clone gates clean. Full GUI suite in four local
  shards: 888 of 891 passed, with the same three failures as step 6; shards 1 and 3 were then run alone, and only
  the icon check (#53) failed. Core Serbian catalog checks: 3 passed.
- **Module-owned layout resources (this commit, #677 step 7b, #649).** `Themes/FormattingLayout.axaml` in the
  Formatting project holds the 20 metrics and 8 styles of its dialogs; they left the application's
  `StudioLayout.axaml`. `IStyledModule` (shared UI package) lets a module give its `Styles` to the host, and
  `App.Initialize` adds them after the application's own styles in both heads. The styles class is compiled with
  `x:Class`, so no head loads it by URI through reflection. AGENTS.md now says that a module states the geometry of
  its own dialogs in its own `Themes` layout file; the owner should confirm that wording.
  `RenameStyleDialog`, `StyleUsageDialog` and `StyleReplacementDialog` geometry stays in the application: dialogs of
  other domains use those classes as shared shapes.
  Tests: the Formatting dialog checks now load the module's own styles instead of an injected metric, and one new
  check (7230f37a, #677, #649) shows that a window carrying a view's classes takes its size from the module's layout
  and keeps an explicit width.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings, 16 passed. Formatting:
  InspectCode clean on source and tests, 55 package tests passed. UI package: InspectCode clean, 12 package tests
  passed. 368 CI tests passed, matrix, format and clone gates clean. Full GUI suite in four local shards: 889 of
  891 passed; the icon check (#53) failed as on main, and the proofing check failed under the parallel load and
  passed alone. Core Serbian catalog checks: 3 passed.
- **Paragraph property workflows (this commit, #677 step 8a).** `EditParagraphPropertiesAsync`,
  `UpdateNamedStyleAsync` and `CreateStyleFromSelectionAsync` left `StudioWindow` for
  `ParagraphPropertyWorkflows` in the Formatting module, behind `IParagraphPropertyHost` and
  `IParagraphPropertyDialogs`; the window keeps the capture of the selected paragraphs
  (`ParagraphDialogContext`) and the paragraph transaction. Bodies are unchanged apart from the host calls.
  Tests: six package checks hold the workflows without a window (#218 74f19d1a, #219 c13e97b4, #247 ed137d34).
  Following the owner's instruction that existing checks move with their domain, two GUI checks that never needed
  the window left `App.Tests`: "Native paragraph fields apply only checked properties validate CSS and use localized
  themed geometry" (#218) is the package check "Paragraph properties offer only checked valid values…", which gained
  the English title assertion, with its explicit-size half in the package geometry check; "Named style update
  approval starts with no properties checked and Cancel cannot mutate the book" (#219) is the package check "A named
  style update starts with no property checked…" plus the cancelled-question workflow check. The dialog fragment of
  "Remove unused styles names resources with uncertain references…" (#251) is the package check "Unused styles are
  preselected only when every reference is certain…"; the rest of that GUI check stays. No assertion was dropped.
  The command matrix parser does not follow a constant alias, so the registration names
  `ParagraphPropertyWorkflows.PropertiesCommand` directly; the matrix document is unchanged (372 rows).
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. Formatting: InspectCode
  clean on source and tests, 61 package tests passed. 368 CI tests passed, matrix, format and clone gates clean.
  Full GUI suite in four local shards: 885 of 889 passed (two checks left the suite for the package tests). The
  icon check (#53) failed as on main; "The status bar reports a running operation…", "A superseded manual proofing
  check…" and "Automation discards a pending partial Apply when another view replaces the plan" failed under the
  parallel load and each passed alone. Single-view checks: 16 passed. Core Serbian catalog checks: 3 passed.
- **Distribution at this commit** (nonblank `.cs` and `.axaml` lines): App 51.7k and Core 50.8k hold 82.6 % of
  124.1k source lines; the largest modules are References 3.5k, Formatting 3.5k and Print 2.9k. `App.Tests` and
  `Core.Tests` hold 73.9 % of 81.6k test lines.
- **Citation engine to References (this commit, #659, owner direction of 2026-12-15).** 26 source files left
  `Core/References` for `src/BookProof.References`: the CSL processor (`Csl`, `Csl/Processing`), citation
  insertion, notes and reading order (`Citations/Placement`), refresh, bibliography generation and the style
  catalog (`Rendering`), with the bundled CSL locales and styles and `CslVocabulary`. The session operations
  (insert, refresh, collect, inspect and place the bibliography) are extension members in `CitationSession` over
  five public session seams (`ReplaceRevisionAsync`, `EditRevisionWithCitationsAsync`, `RequireRevisionContent`,
  `StageRevisionAsync`, `StageRevisionSourcesAsync`); bodies are unchanged apart from those calls. Core keeps the
  citation kernel that the project file, undo, comparison and inspection read. Source helpers the engine calls
  (`SourceXml`, `SourceText`, `ContentEquality`, `PackageDocument`, `NcxContents`, `XmlSyntax` and single members
  of `SourceBreaks`, `SourceStructure`, `BookFiles`, `BookAssets`, `CitationLinks`) became public.
  45 messages that only the engine raises moved from `ErrorText` to `ReferenceUiText`; the Cyrillic catalogs were
  regenerated.
  Tests: 58 existing checks in eight files moved from `Core.Tests` to `References.Tests` with their CSL fixtures
  (`CoreSuite.Bibliography`, `BibliographySettings`, `CitationInsertion`, `CitationNotes`, `CitationRefresh`,
  `CitationStyles`, `CslDisambiguation`, `CslProcessor`; three were renamed because the module suite already had
  files of those names). No assertion changed; the only edits are the suite class, the catalog that owns a message
  and the assembly that embeds the fixtures. `Html`, `HtmlChapter`, `RangeOf`, `SourceRejected` and `Canceled`
  moved from `CoreSuite` to the shared `BookFixtureSuite`. The Core/Print contract (#667) gained the References
  package as a dependency, because its bibliography check (#393) generates the bibliography it prints.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. InspectCode clean on
  source and tests of References and Core, and on Zotero. Package tests: References 133 (58 of them moved here),
  Core 542 (after the 58 left), Zotero 37, Print 111, Core/Print contract 2. 368 CI tests passed; matrix, format and clone
  gates clean. The command matrix document changed only in the names of the moved test files (372 rows).
  Full GUI suite in four local shards: 888 of 889 passed; the icon check (#53) failed as on main. Single-view
  checks: 16 passed. Core Serbian catalog checks: 3 passed.
- **Open question for the owner (vocabulary).** `CslVocabulary` moved out of `Core/Markup/Vocabularies` with its
  only reader. AGENTS.md keeps HTML, CSS and XML vocabulary in `Core/Markup`; CSL names are the vocabulary of the
  citation domain, so the move follows the module ownership direction. It is one file to move back if the owner
  reads the rule the other way.
- **Distribution after the citation engine move:** App 51.7k and Core 45.6k hold 78.4 % of 124.1k source lines
  (82.6 % before). References is the largest module with 8.8k (7.1 %), then Formatting 3.5k and Print 2.9k.
  `App.Tests` 39.0k and `Core.Tests` 18.6k hold 70.6 % of 81.6k test lines (73.9 % before).
- **Engine-only print code to Print (this commit, #658).** The single-view heads compile the application without
  `BookProof.Print`, so only the print code that nothing but the engine reads can move without a platform decision.
  16 files (about 1.6k lines) left Core: printed contents and index, note settings, PDF metadata, finishing and
  sheet marks, break and column styles, and the output-copy preparation (`PrintPreparation` and the five files it
  runs), which only `BookPrintService` calls. Core members they read became public. The engine owns `PrintText`
  with the 49 messages only it raises (the Cyrillic catalogs were regenerated).
  Tests: "Every print setting is marked as applied exactly when an engine mapping applies it…" (#443, #588, #593,
  #595, #690) moved from `CoreSuite.PrintInspector.cs` to `Print.Tests`, because it compares the registry with the
  engine mappings; its assertions are unchanged. Two pinned sets gained one member each, both for the catalog:
  the Serbian catalog check (#521) lists `PrintText.sr-Cyrl.resx`, and
  `test_the_print_project_references_only_core_and_the_fork_libraries` (#522, #663, #667) accepts the catalog
  generator as an analyzer-only reference and still requires Core to be the only library module.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. InspectCode clean on
  source and tests of Print and Core. Package tests: Print 112, Core 541, Core/Print contract 2, Serbian catalogs 3.
  368 CI tests passed; matrix, format and clone gates clean; the matrix document is unchanged.
  Full GUI suite in four local shards: 887 of 889 passed. The icon check (#53) failed as on main; "The status bar
  reports a running operation…" timed out under the parallel load and passed alone. Single-view checks: 16 passed.
- **Open decisions for the owner (they hold the two largest specialized blocks).**
  1. Print on single-view heads (question 6 of the inventory). About 5.6k lines of the print settings, profile,
     preview and PDF inspection model stay in Core because the print panels are compiled for the browser and mobile
     heads, which have no engine. Either a platform-neutral print package beside the engine package, or Print is
     omitted from those heads and the model moves into `BookProof.Print` with the panels.
  2. Home of Preparation (question 7). `Core/Preparation` (about 6.9k lines: OCR heuristics, text, CSS and HTML
     transforms, structure detection, the automation pipeline) is read by the Automation module, by the print
     engine (output-copy preparation) and by the workspace state. Either it moves into Automation and Print depends
     on Automation, or it becomes a Preparation package that both read.
- **Distribution after the print engine move:** App 51.7k and Core 44.0k hold 77.1 % of 124.2k source lines.
  References 8.8k (7.1 %), Print 4.5k (3.7 %), Formatting 3.5k (2.8 %). `App.Tests` 39.0k and `Core.Tests` 18.6k
  hold 70.5 % of 81.6k test lines.
- **Remaining Formatting dialogs into the module (916f4619, #677 step 8d, #649).** `BookPaletteDialog`,
  `DesignDefinitionDialog`, `StyleOptimizationOptionsDialog`, `StyleOptimizationPreviewDialog` and `StyleEditorDialog`
  are dialog views in `src/BookProof.Formatting/Dialogs`; the application shows them through `DialogViewWindow`.
  `StylePresentation` and `FontCatalog` moved to `src/BookProof.Formatting/Presentation`; `BookFontFaces` stays with
  the Design surface. 13 captions moved from `UiText` to `FormattingText`; 35 layout metrics and 21 styles moved from
  the application's `StudioLayout.axaml` to `FormattingLayout.axaml`. `InspectorPanel.NoValue` is
  `StudioControls.NoValue`. The design editor catches `InvalidDataException` and `BookOperationRefusedException`,
  the two refusals its validation raises, instead of the application's `CommandFailurePolicy.IsExpected`.
  Tests: no assertion changed. The GUI checks construct the views inside `DialogViewWindow` and read `Candidate` from
  the view; "The style editor offers…" gained its provenance comment (#377, c7e4e722). The checks stay in the
  application's suite because the views need the icon set and the bundled fonts that only the application's assembly
  serves (`avares://BookProof/Assets`); a package test of them failed with "icons.json could not be found" and
  "Could not create glyphTypeface". The drafted package checks are not in the repository.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. InspectCode clean on source
  and tests of Formatting and UI. Package tests: Formatting 61, UI 1. 368 CI tests passed; matrix, format and clone
  gates clean; the matrix document is unchanged.
  Full GUI suite in four local shards: 888 of 889 passed; only the icon check (#53) failed, as on main. Single-view
  checks: 16 passed. The first full run failed 61 checks with one cause: the style editor read its paper ink from its
  own resources while it was built, which a view without a window cannot resolve, and the deferred text-changed job
  then threw inside whichever check ran next. `PaperInk()` falls back to the application's resources, as
  `StudioLayout.Metric` does. A filtered run of the style editor checks had not shown it.
  After the full run InspectCode asked for the fallback as a null-coalescing expression; that one-line rewrite was
  checked by InspectCode, the gates and the 49 GUI checks whose names contain "style", not by another full run.
- **Submodule note.** Main moved `external/PeachPDF` to 3b3c0713 in 09a84497 (#688, another runner). The local
  checkout was still at 3e637efd after the rebase; `git submodule update` aligned it before this commit, so the
  pointer is unchanged by this work.
- **Distribution after step 8d:** App 50.6k and Core 44.0k hold 76.1 % of 124.2k source lines. References 8.8k
  (7.0 %), Formatting 4.6k (3.7 %), Print 4.6k (3.7 %). Test lines are unchanged in distribution (70.4 % in
  `App.Tests` and `Core.Tests`).
- **Shared icons and fonts into the UI package; editor checks into the module (60645fc7, #649, #677).**
  `src/BookProof.App/Assets/Icons` and `Assets/Fonts` moved to `src/BookProof.UI/Assets` (history kept by `git mv`);
  `StudioControls` reads `avares://BookProof.UI/Assets`. The application and single-view projects embed the serif face
  and the font licence from the new path under the same logical names. `scripts/generate_icons.py`,
  `scripts/package.py`, `tests/ci/test_icons.py`, `tests/ci/test_architecture.py` and three GUI checks follow the
  path; README links and the third-party notice name it.
  Tests moved: the dialog halves of "The style editor offers the book's and installed fonts…" (#377, c7e4e722) and
  "The book design editor edits each role on its own…" (#376, 878454d6) run in
  `tests/BookProof.Formatting.Tests/FormattingSuite.EditorDialogs.cs` with their assertions. The application keeps the
  command halves under the names "The modify-style command gives the style editor the live book and the real number
  of uses, and cancelling changes nothing" and "The new-book-design command leaves the book when cancelled and saves
  the definition without applying it". The saved design of the command half is built with `BookThemes.Validate`
  instead of through the dialog. The untouched-role comparison (#500, TD-53) compares ordered keys and values, because
  the clone gate refused a second copy of `SameEntries`. `Avalonia.Themes.Fluent` is a package of the Formatting
  tests: flyouts need a templated window.
  Test repaired: "Every supplied icon geometry represents a command or a placed control…" (#53). Requirement
  unchanged. The scan reads all of `src` and the pattern knows `tools.Small/Large/Icon`, `Menu`/`Toggle` with catalog
  captions and the dock action records, which is how 8cf24e30 (#647) and c99ac4d8 (#646) name icons. It reported cut,
  draft, float, format-painter, new-document and sparkle as unplaced on main.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. InspectCode clean on source
  and tests of UI and Formatting. Package tests: Formatting 63, UI 1. 368 CI tests passed; matrix, format and clone
  gates clean.
  Full GUI suite in four local shards: 888 of 889 passed. The icon check (#53) passes now. "A superseded manual
  proofing check keeps the previous result…" reported "did not start" under the parallel load and passed alone, as
  in earlier runs. Single-view checks: 16 passed.
- **Distribution after the shared graphics move:** App 50.4k and Core 44.0k hold 76.0 % of 124.2k source lines.
  `App.Tests` 38.8k and `Core.Tests` 18.6k hold 70.2 % of 81.8k test lines; Formatting.Tests 2.5k.
- **Source completion and folding to SourceEditing (7923b3a8, #644, owner direction of 2026-12-15).**
  `SourceCompletion`, `CssCompletion`, `VocabularyCompletion` and `SourceLayout` left `Core/Source` for
  `src/BookProof.SourceEditing/{Completion,Layout}` (history kept by `git mv`). Only the source editor read them. The
  package owns the catalog `SourceEditingText` (25 entries from `ErrorText`: the completion captions and the CSS fold
  label), with the generated accessors, both Serbian satellites in `build/modules.json` and the entries in
  `tests/ci/test_localization.py` and the Serbian catalog check. Core made public: `XmlSyntax` delimiters,
  `HtmlGrammar.IsEventHandlerAttribute`/`IsExecutableElement`, `CssRules.Descendants`/`UrlFunction`/`UrlFunctionName`,
  `NavigationVocabulary.StructuralSemantics`, `SourceText.SplitsSurrogate`, `SourceFormatting.TagEnd`.
  Tests moved with unchanged assertions to `tests/BookProof.SourceEditing.Tests`:
  "XHTML completion uses local profile context…" (#150 CODE-03; typing places #407, 37aae05d), "CSS completion offers
  properties…" (#408, 55acb9b3; provenance comment backfilled), "Completion offers package, NCX, SVG and MathML
  names…" (#408, 3bc29796; provenance comment backfilled), "Source layout maps multiline XML folds…" and "Source
  layout CSS delimiters…" (#173 CODE-02).
  Test split: "Source layout bounds region storage cancels work and restores resource-local editing preferences"
  (#173). Requirement unchanged. The four analysis lines run in the package as "Source layout bounds region storage
  and cancels work"; the workspace preference assertions stay in Core as "Workspaces restore resource-local source
  editing preferences".
  Assertions moved: the pair-kind and CSS fold label lines of "Core captions shown on the desktop use the domain
  catalog…" (3f7c027b) run in the package as "Source layout names pair kinds invariantly and labels a CSS fold from
  the catalog"; the Core check keeps its other assertions.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. InspectCode clean on source
  and tests of SourceEditing and Core. Package tests: SourceEditing 19 (13 before), Core 536. 368 CI tests passed;
  matrix, format and clone gates clean.
  CI test changed: `test_source_navigation_does_not_rebuild_the_edit_layout` (#646, #667) expects the generator
  package among the dependencies of SourceEditing (`owns_catalog=True`), as the Formatting test does since #649. Its
  isolation assertions are unchanged. Clone list: the two listed 45-token blocks of the XHTML completion check follow
  the check to its new file; the list did not grow.
  Full GUI suite in four local shards: 888 of 889 passed. "A superseded manual proofing check keeps the previous
  result…" reported "did not start" under the parallel load and passed alone, as in earlier runs. Single-view checks:
  16 passed; Core Serbian catalog checks: 3 passed.
- **Distribution after the source completion move:** App 50.4k and Core 43.1k hold 75.3 % of 124.2k source lines.
  References 8.8k (7.0 %) is the largest module; SourceEditing 1.2k. `App.Tests` 38.8k and `Core.Tests` 18.3k hold
  69.9 % of 81.8k test lines.
- **Next step found.** Link editing (`SourceLinks`, 90 lines) is read only by the application's link workflow and
  belongs to RichContent (`LinkCommands`). Its checks in `CoreSuite.LinkEditing.cs` and `CoreSuite.CrossReferences.cs`
  mix `SourceLinks` with Core's `LinkTargets`, and use the Core suite's private `SourceSession`, `NotesSession`,
  `RevisionSession` and `XhtmlSource` helpers, which need a home in `tests/BookProof.TestFixtures` first.
  The 18 reference dialogs in the application (`Dialogs/References`, `Dialogs/References/Zotero`,
  `Dialogs/Coordinates`, 1.75k lines) read only the shared dialog base, 19 `UiText` captions and their own layout
  classes, so they can become dialog views of References and Zotero.
- **Reference and Zotero dialogs to their packages (c2e55990, #659, #649, owner direction of 2026-12-15).**
  The 18 dialogs under the application's `Dialogs/References`, `Dialogs/References/Zotero` and `Dialogs/Coordinates`
  (about 1.75k lines) are dialog views of `BookProof.References` (`Dialogs/Citations`, `Dialogs/Library`,
  `Dialogs/Coordinates`) and `BookProof.Zotero` (`Dialogs`). Both packages reference the shared UI package and the
  composition package. The application keeps `ReferenceDialogs` and `ZoteroDialogs`, which show each view in
  `DialogViewWindow` (`DialogViewWindow.ShowAsync`). `DialogView` gained `Opened`/`ReportOpened` and owns the lifetime
  of its window (`Closing`, `IsClosed`), which replaced the cancellation source the two Zotero connection dialogs each
  kept (the clone gate reported the repeated block). 35 layout metrics and 13 styles moved to
  `BookProof.References/Themes/ReferencesLayout.axaml` (`IStyledModule`). `TwoPartDetail` and `RibbonImport` moved to
  `ControlsText`.
  Correction made before the commit: I had first moved the 16 command titles that these dialogs show as their caption
  to `ReferenceUiText` and `ZoteroUiText`. `tests/packaging/test_zotero_edition.py` then failed in both edition
  builds, because `ReferenceCommands` names every reference command in the editions without the packages too (#659).
  The titles are back in `UiText` and each dialog receives its title from the host that opens it.
  Tests. GUI checks keep their assertions; a check finds a dialog by the view its window shows (`OpenViewDialog`,
  `ViewWindows`, `ViewOf`) or wraps the view it builds in `DialogViewWindow`. CI tests changed:
  `test_zotero_edition.py` (#659) checks that no host compiles the dialogs and that they ship in their packages
  instead of naming the old host paths; `test_findings_uses_the_current_composition_contract` (#645) lists References
  and Zotero among the consumers of the composition contract; the proofing settings and book search checks of
  `test_localization.py` (#646, #477) read every catalog the host resolves a named key in (`interface_keys`), since
  `RibbonImport` and `TwoPartDetail` are shared captions now. Their key sets are unchanged.
  Release build of `BookProof.slnx`: 0 warnings; single-view tests build with 0 warnings. InspectCode clean on source
  and tests of References, Zotero and UI (after nine findings in the moved dialogs were fixed). Package tests:
  References 133, Zotero 37, UI passed. 368 CI tests passed; matrix, format and clone gates clean; the four packaging
  checks of `test_zotero_edition.py` passed (both smaller editions build).
  Full GUI suite in four local shards: 888 of 889 passed. "The status bar reports a running operation…" timed out
  ("UI task did not complete") under the parallel load and passed alone, as in earlier runs. Single-view checks: 16
  passed; Core Serbian catalog checks: 3 passed. One `<param>` comment was added after that run started (no code
  change).
- **Correction to the checks of c2e55990.** My local build helper built only the Print project when called without
  an argument, so the Release build of the whole solution and the full GUI run recorded above used the application
  and GUI test binaries from before the last fixes of that commit (dialog titles from the host, the view's `Closing`
  token, the InspectCode fixes). The single-view test build, the package checks and the two edition builds did
  compile the final sources. Checked afterwards on the pushed commit: Release build of `BookProof.slnx` with 0
  warnings and 0 errors; the 97 GUI checks of the reference, citation, bibliography, coordinate and Zotero dialogs
  passed on those binaries. The full GUI suite runs on the final binaries with the next step. The helper now builds
  the solution by default.
- **Distribution after the reference dialogs move:** App 48.7k and Core 43.1k hold 73.9 % of 124.3k source lines.
  References 10.1k (8.2 %) is the largest module; Zotero 1.6k. `App.Tests` 38.8k and `Core.Tests` 18.3k hold 69.9 % of
  81.8k test lines (no test changed project in this step).
- **Next step prepared.** The transform rule dialogs (`Dialogs/Transforms`, 1.3k lines, 100 captions of their own)
  fit Automation; the proofing and finding dialogs (`Dialogs/Proofing` and most of `Dialogs/Typography`, about 1.0k)
  fit Proofing, and `TypographyDialog` with `UnicodeInsertionDialog` fits Formatting. Neither Automation nor Proofing
  owns a catalog or a layout yet.
- **Publication, rich content, reading and source dialogs to their modules (2d8fa3a9, #649, owner direction of
  2026-12-15).** Thirty-three dialog files (1.75k lines) left the application: 9 to `BookProof.EpubStructure/Dialogs`,
  12 to `BookProof.RichContent/Dialogs`, 3 to `BookProof.Reading/Dialogs`, 9 to `BookProof.SourceEditing/Dialogs`.
  EpubStructure, RichContent and Reading own a catalog now (103, 72 and 17 entries); `SourceEditingText` has 91.
  Three modules own a layout (18 styles, 40 metrics together). The inventory section "Publication, rich content,
  reading and source dialogs move" has the detail.
  - *Decision taken without the owner (to confirm).* The three content language dialogs went to SourceEditing with
    `SourceLanguageCommands`, although the functional table names "language dialogs" under Proofing; the proofing
    language dialog is in Proofing already.
  - *Host seams.* `SourceImageDialog` receives an `ImageFiles` record instead of the workspace storage;
    `PublicationReadinessDialog` receives the settling command as a function, and the mapping to the application's
    commands is `PublicationCheckCommands` in the host.
  - *Test changes (traceability).* No GUI assertion changed: the checks wrap each moved view in the dialog window
    (`TrackView`) and read a moved caption from the catalog that owns it. Fourteen title checks of
    `tests/ci/test_localization.py` assert the same keys in the catalogs the host resolves a named key in
    (`interface_keys()`) instead of `UiText` alone, because `UiText.Lookup` resolves them there (#649); the
    requirement of each check (the title exists and is localized) is unchanged. `table_command_keys` parses
    `nameof( RichContentText.Key )`. `test_workspace_ribbon_captions…` lists `SourceEditingText` among the module
    catalogs. `tests/ci/test_module_build.py` expects Reading, RichContent, EpubStructure and SourceEditing to own a
    catalog and dialogs, and counts them among the consumers of the shared UI package.
    `CoreSuite.SerbianCatalogs` (#521) lists the three new catalogs. `scripts/command_matrix.py` reads the
    *Validation* category from `ControlsText`; the generated matrix is byte-identical.
  - *Owed.* The checks that only build a view without the window belong in the package suites; they need a
    view-test harness the packages can share.
  - *Checks.* On a clean worktree of 2d8fa3a9: Release build of the solution with 0 warnings and 0 errors; the
    single-view test project builds; the full GUI suite in four shards 223 + 223 + 222 + 222 = 890 passed, 0
    failed; 16 single-view checks and the 3 Core Serbian catalog checks passed; format, clone (allowlist unchanged
    at 341) and module-matrix gates exit 0. Per module (Debug build, InspectCode of source and tests with zero
    findings, Release build, package tests): EpubStructure 6 passed, RichContent 9, Reading 18, SourceEditing 19,
    UI and Formatting 63 passed. The first InspectCode pass reported two redundant default arguments in
    EpubStructure and two redundant imports in RichContent; they were removed and both modules were inspected
    again on the pushed tree. The CI Python suite and the Zotero edition check passed on the tree before those
    four one-line corrections, and its architecture, module-build, module-report and print-engine tests (82)
    passed after them. This account's push starts no GitHub workflow, so no run link exists for this SHA.
- **Distribution after this step:** App 44.5k and Core 36.1k hold 64.7 % of 124.5k source lines (66.3 % before).
  References 10.1k (8.1 %) is the largest module; Preparation 7.1k, Formatting 4.9k, Print 4.6k, Automation 1.8k,
  SourceEditing 1.8k. `App.Tests` 38.9k and `Core.Tests` 15.2k hold 66.0 % of 81.9k test lines (no test changed
  project in this step).
- **Document views, PDF display and source editor to their modules (ef4e3bab, #649, owner direction of
  2026-12-15).** Forty-five files and one options class (5.0k lines) left the application: 26 to
  `BookProof.DocumentSurfaces` (now 37 files, 3.9k lines, with two more from Formatting), 9 to
  `BookProof.PdfEvidence/Display`, 7 to `BookProof.SourceEditing/Editor`, and four shared helpers to the UI and
  composition packages. DocumentSurfaces and PdfEvidence own a catalog (35 and 3 entries) and
  DocumentSurfaces its styles; `SourceEditingText` has 119 entries. The inventory section "Document views, PDF display
  and source editor move" has the detail.
  - *Decisions taken without the owner (to confirm).* `StylePresentation` and `FontCatalog` moved from Formatting
    down to DocumentSurfaces and Formatting references it, because the renderers and the style dialogs read each
    other's classes and the surface is the lower layer. `SourceContextMenu` stays in the application: it composes
    commands of several modules. PdfEvidence states its platforms for the whole assembly because of PDFium.
  - *Host seams.* `SourceEditorFeatures` takes the analysis delay as a `TimeSpan`; `DocumentEditState.Caption` gives
    the application's status text the caption of a document's edit state; `PdfCacheOptions` is a public options class
    of the module that the application binds from its configuration as before.
  - *Tests moved with their classes (same assertions).* "Worker slots retired while jobs hold them…" (#484, 4303454a)
    from `GuiSuite.WindowDisposal` to `BookProof.Modules.Tests`; it waits on the tasks instead of pumping a UI thread,
    which the slots never used. "PDF zoom fits width or the whole page…" (0b12b648, no issue cited) and "PDF page
    cache coalesces workers…" (591061a4, no issue cited) from the GUI suite to `BookProof.PdfEvidence.Tests`, the
    cache check on a headless UI thread because it asserts that rendering stays off that thread.
  - *Test mechanics changed, assertions kept.* The generator suite's fixture declares the styled property attribute
    in `Vipl.BookProof.UI.Controls`, where the attribute lives now. `tests/ci/test_module_build.py` accepts a stated
    module-to-module dependency (`uses=`) and expects Formatting to reference DocumentSurfaces; DocumentSurfaces and
    PdfEvidence are expected to own a catalog and views. `tests/ci/test_localization.py` and the Core Serbian catalog
    check list the two new catalogs. The GUI checks construct `SourceEditorFeatures` with the delay as a `TimeSpan`
    and read the edit-state caption from `DocumentEditState`. Three CI expectations follow the stated dependencies:
    a DocumentSurfaces edit also rebuilds Formatting (`dependents=`), the shared catalog fixtures also rebuild
    DocumentSurfaces and PdfEvidence, and the fold and matching-tag titles are looked up in the module catalogs.
  - *Owed.* The view-only GUI checks of the moved classes (design renderers, ruler, flow panel, source overview)
    still run in the application's suite; they need the shared view-test harness.
  - *Checks.* On 8315b8a9, this commit before two InspectCode corrections (`DocumentViews`, `DocumentFlowPanel`), in a
    clean worktree: Release build of the solution 0 errors; single-view tests build; GUI 886 passed and 1 failed of
    887 in four shards. "Automation discards a pending partial Apply when another view replaces the plan" failed under
    the four-shard load and passed 3 of 3 alone: the worker can finish before the test replaces the plan, so Apply
    commits first. That is a timing race of the test, not a product defect; it is listed with the timing-sensitive
    checks to repair. Single view 16; Core Serbian 3; module checks UI, Modules, PdfEvidence (7), SourceEditing (19),
    Formatting and DocumentSurfaces (6; its two source findings are the corrections in this commit); format, clones,
    module matrix, command matrix, CI unittest and the Zotero edition 0. The commit itself is covered by the full
    verification of the next step (dbc68f57). My pushes start no GitHub workflow, so there is no run link.
- **Distribution after this step:** App 39.4k and Core 36.1k hold 60.7 % of 124.5k source lines (64.7 % before). The largest
  module is References (10.1k, 8.1 %), then Preparation (7.1k) and Formatting (4.8k).
- **Review, findings, find and scan panels to their modules (dbc68f57, #649, owner direction of 2026-12-15).**
  Twenty-six files (2.8k lines) left the application: 10 to `BookProof.Review` (panels, change overview, the three
  comparison dialogs), 7 to `BookProof.Findings` (Problems panel, findings table, validation status text, two
  dialogs), 4 to `BookProof.Navigation/Panels` (Find, results, Search everywhere, document search), 2 each to
  `BookProof.PdfEvidence/Panels` and `BookProof.Proofing/Panels`, the bookmarks panel to `BookProof.Reading`, and
  `ToolPanel` and `TrimmingRow` to the UI package. Review, Findings and Navigation own a catalog (122, 86 and 44
  entries) and a layout file now; PdfEvidence and Proofing received a layout file. The application's `Review`,
  `Search`, `Dialogs/Comparison` and `Dialogs/Validation` folders are gone. The inventory section "Review, findings,
  find and scan panels move" has the detail.
  - *Decisions taken without the owner (to confirm).* Proofing references Findings, because the proofing issues
    panel shows its rows in the findings table and Findings is the lower package. The label of a change in the Find
    results is built by Review and passed to Navigation as a function, so Navigation does not reference Review. The
    correction panel belongs to Review. `DocumentPlaceSearch` stays in the application (`Startup`) as host
    composition of several modules' providers. Seven captions shared by several modules moved to `ControlsText`.
  - *Host seams.* `ChangesPanel.ShowCurrency` takes the draft summary as text instead of reading the host's
    validation presentation. `UiText.Format` reads the captions of a change kind and a validation family from their
    owners (`ChangeTypeText.Caption`, `FindingCaptions.Caption`); `UiText.Caption( ChangeKind )` is gone.
  - *Tests moved with their classes (same assertions).* "Find summaries report target count truncation mode…"
    (cdcfcca8, #648) from `GuiSuite.ValidationAndFind` to `BookProof.Navigation.Tests`; its expected text is built
    with `ControlsText.Format`, which formats text and numbers exactly as the host formatter does. "Validation
    presentation distinguishes every phase…" (a869759f, #602, #470) from `GuiSuite.ValidationState` to
    `BookProof.Findings.Tests`; it states the neutral interface language because its expected texts are English
    literals and a package suite does not fix the culture as the GUI suite does.
  - *Test mechanics changed, assertions kept.* The GUI checks of the three comparison dialogs and the validation
    profile dialog host the module's `DialogView` in the application's dialog window and read the view's own members
    (`Rows`, `CurrentFile`, `Candidate`) from the view. Captions of rules, families and change kinds are read from
    their owners. `tests/ci/test_module_build.py` expects the stated dependencies of Review, Findings, Navigation
    and Proofing (Proofing uses Findings) and lists the three packages among the consumers of the shared catalog
    fixtures; `tests/ci/test_localization.py` and the Core Serbian catalog check list the three new catalogs.
    Two localization checks (#646, #477: queue labels, comparison tool titles) look their keys up in the host and
    module catalogs, where `UiText.Lookup` resolves them, because *Previous change*, *Next change* and *Change
    types* moved to `ReviewText`. One expectation changed with the stated dependency: a Findings edit rebuilds
    Findings and Proofing (#602 required that Core and the other consumers stay reusable; they still do).
  - *Owed, paid on 2026-12-22 (#667, #581).* The GUI checks that construct the moved panels and dialogs without the
    studio window (two Problems panel checks, the source comparison and validation profile dialogs, the Find panel
    half of "Find and problem panels own selection…") run in the suites of Findings, Review and Navigation.
  - *Checks.* On dbc68f57 in a clean worktree: Release build of the solution 0 errors; single-view tests build; GUI
    884 passed and 1 failed of 885 in four shards. "The status bar reports a running operation and its Cancel stops
    it…" timed out under the four-shard load (`UI task did not complete`) and passed 3 of 3 alone; it joins the
    timing-sensitive checks to repair. Single view 16; Core Serbian 3; module checks (InspectCode at HINT on source
    and tests, Release build, package tests) UI, Review (10), Findings (30), Navigation (15), PdfEvidence (7),
    Proofing (10), Reading (18), DocumentSurfaces and Formatting (63) all ok; format 0, clones 0 (allowlist 341,
    unchanged), module matrix 0, command matrix 0, CI unittest 368 OK, Zotero edition 0. My pushes start no GitHub
    workflow, so there is no run link.
- **Distribution after this step:** App 36.6k and Core 36.1k hold 58.4 % of 124.7k source lines (60.7 % before). The largest
  module is still References (10.1k, 8.1 %); Review, Findings and Navigation hold 1.7k, 1.9k and 0.9k. Tests: the
  application's and Core's suites hold 65.7 % of 82.0k lines.
- **Print model to its own headless package (56f22480, #649, owner direction of 2026-12-15).** 47 files (6.9k nonblank lines)
  left Core for `BookProof.PrintModel`: profiles and their files, the settings registry, paper and device tables,
  sheets, running heads, front and back matter, print styles, fonts, preview data and PDF inspection data. Core has
  no `Print` folder now. Preparation, the engine, Ribbon, the Print workspace and both hosts consume the package. The
  inventory section "Print model move" has the detail.
  - *Decisions taken without the owner (to confirm).* The model is a package of its own and stays on single-view
    heads (runner default for open question 6): the engine carries the PDF fork and is desktop only, and a workspace
    module is optional, so neither can hold what Preparation, Ribbon and every head read. Core keeps the saved
    profile as text and the host reads it back through the model.
  - *Host seams.* `WorkspaceState.Restore` no longer validates the saved print profile; `WorkspaceFiles` calls
    `PrintProfileFile.RestoreSaved` after it (#444). `PrintModelText.Lookup` labels a title page in the book's
    language through the one owner of that lookup, the new public `ErrorText.Lookup( catalog, key, culture )`.
    Two more Core members became public for the model: `OutputFile.WriteBytesAsync` and `CssRules.RootPseudoClass`.
  - *Tests moved with their classes (same assertions).* `CoreSuite.{PrintProfiles, PrintPrecedence, PrintInspector,
    PrintPreview, PrintComparison, PrintRibbons, PaperCatalog}` (#415, #416, #442, #444 and the issues each check
    names) from `BookProof.Core.Tests` to `BookProof.PrintModel.Tests` as `PrintModelSuite.*`. The checks that
    restore a workspace call `WorkspaceState.Restore` and then `PrintProfileFile.RestoreSaved`, the two steps the
    host runs, so they still assert that an invalid saved profile is dropped and a valid one is normalized.
  - *Test mechanics changed, assertions kept.* The print fixtures of `BookFixtureSuite` moved to
    `PrintFixtureSuite` in `BookProof.PrintModel.TestFixtures`; the engine and contract suites derive from it.
    `tests/ci/test_print_engine.py` expects the engine to name PrintModel beside Core and Preparation, and
    `tests/ci/test_module_build.py` expects it among the dependencies of the ribbon renderer (#647: the validation
    ribbon places the print preflight control) and of the Print layout; neither gained a workspace or feature;
    `tests/ci/test_localization.py` and the Core Serbian catalog check list the new catalog and read the setting
    table from its new folder.
  - *Two cross-package assertions split (no coverage lost).* A module's suite may reference only the declared
    dependencies of its module, and Formatting and References do not depend on the print model.
    `FormattingSuite.StyleInventory` (#466, 833969a2) asserted in one condition that a profile states its own
    `extraCss` and that the inventory of the book is unchanged and lists no `printonly` class. The profile was never
    applied to the book, so the two halves are independent: the inventory half stays, and that a profile states and
    reports `extraCss` is asserted by `PrintModelSuite.PrintProfiles` and `PrintInspector`.
    `ReferenceSuite.Navigation` (#608, 9db97e3e) built the label "ii" with `PrintPageNumbering.Label( 2 )` and
    asserted that a canonical locator search does not match it; the search half stays with the literal "ii", and the
    label generation is asserted by the engine's `PrintPageMap` and `PrintRunning` checks.
  - *Checks.* Merged to main at the owner's request before the full verification. Checked on the final tree: Release
    builds with 0 errors of PrintModel, Preparation, Print, Ribbon, Workspaces.Print, the App, SingleView and the
    test projects PrintModel.Tests, Print.Tests, Print.Contracts, Core.Tests, Preparation.Tests, Formatting.Tests,
    References.Tests, Ribbon.Tests, Workspaces.Print.Tests, App.Tests, SingleView.Tests and BookProof.Tests (the App,
    PrintModel.Tests, Print.Tests and Core.Tests again after the last edit); package tests PrintModel 50 (all moved
    checks), Preparation 87, Print 114, Ribbon 70, Workspaces.Print; InspectCode at HINT with zero findings on
    PrintModel, Preparation, Ribbon and Workspaces.Print (source and tests), Print source and Core source; format
    0; clones 0 (2 blocks in `src`, 341 in `tests`); `tests.ci.test_module_build` 53 OK. **Not run:** Core.Tests,
    Formatting.Tests and References.Tests; InspectCode of Core tests, Formatting, References and the Print tests
    after one removed `using`; the full `tests/ci` run after its two failing expectations were corrected; the
    clean-worktree verification (solution build, GUI suite, single view, Core Serbian, Zotero edition). No GitHub
    run covers the commit.
- **Distribution after this step:** App 36.6k and Core 29.3k hold 52.9 % of 124.7k source lines (58.4 % before).
  PrintModel (6.9k) is the third-largest module after References (10.1k) and Preparation (7.1k).
- **Preparation domain to its own headless package (519f80c3, #649, owner direction of 2026-12-15).** 56 files
  (7.1k lines) left Core for `BookProof.Preparation`: rules and their files, pipelines and previews, OCR heuristics,
  normalization, structure detection and the automation plan. Automation, Print and both hosts consume it. Ten Core
  suite files (3.1k lines, 87 checks) are `tests/BookProof.Preparation.Tests`; 106 messages moved from `ErrorText` to
  the new `PreparationText`. The inventory section "Preparation domain move" has the detail.
  - *Decision taken without the owner (to confirm).* A package of its own instead of Automation, because Print runs
    the domain and must not reference a user interface. Announced to the owner as the default; no answer yet.
  - *Core seam.* `EditingSession.PreviewRevisionAsync` and an `ApplySourceTransformationsAsync` overload with input
    validation and an after-write step are public; 8 Core types and 38 members the pipelines read became public.
  - *Behavior moved, not changed (#585, #598).* `WorkspaceState.Restore` no longer rereads the saved rules files and
    the automation plan; `SavedRuleFiles.Restore` does, called by `WorkspaceFiles.ReadProjectAsync`. A damaged file
    is still dropped when a project opens. `ReviewProject.SaveAsync` no longer rereads them either; the setters only
    ever store serialized rule sets.
  - *Test changes (traceability).* "A project's workspace state keeps its rules files…" (#585, #598) reads the
    state as the host does (`WorkspaceState.Restore`, then `SavedRuleFiles.Restore`) with its original assertions.
    New GUI check "Reading a project drops a saved rules file that can no longer be read…" protects the host call.
    The Core print inspector check "Switching on one paragraph spacing mode…" (#443, #448) keeps its status
    assertions; its two `OcrHeuristicOptions` assertions moved to "OCR heuristics are off by default…" in the new
    suite. `test_automation_session_is_independent…` (#648, #667) expects both packages in the functional area and
    Preparation among Automation's dependencies; `test_the_print_project_references_only_core…` (#522, #663) expects
    Preparation beside Core. `CoreSuite.SerbianCatalogs` (#521) lists the new catalog. Shared fixtures moved to
    `BookFixtureSuite.Sessions.cs` unchanged. Ten calls read `preview.ApplyAsync( session, accepted )` instead of
    `session.ApplyPreparationAsync( preview, accepted )`: InspectCode reported a false `CS8714` on the generic member of
    an extension block and asks for a block instead of a classic extension, so the preview applies itself.
  - *Not done.* The four preparation dialogs stay in the application: 17 of their labels are print setting labels
    composed by key, which belongs to the Print decision that is still open.
  - *Checks.* Release build of `BookProof.slnx` and the single-view tests with 0 warnings; matrix, format and
    clone gates clean (the clone allowlist stays at 341 entries); 368 CI tests; both smaller editions build
    (`test_zotero_edition.py`); InspectCode clean on Preparation, Automation, Print and Core with their tests
    (Automation's tests were inspected again on a clean checkout of the commit, after two redundant imports the
    first pass reported were removed); package tests: Preparation 87, Automation 18, Print 114, Core 449 passed.
    Full GUI suite in four local shards: 889 of 890 passed; "The status bar reports a running operation…" timed
    out under the four-shard load and passes when run alone on the same binaries (a known timing-sensitive
    check, not touched by this move). Single-view checks 16 of 16. The Serbian catalog checks pass 3 of 3 on a
    clean checkout of the commit. My account's pushes start no workflow, so there is no integrated run for this
    SHA yet.
- **Distribution after this step:** App 46.3k and Core 36.1k hold 66.3 % of 124.4k source lines (72.0 % before).
  References 10.1k (8.1 %) is the largest module; Preparation 7.1k, Formatting 4.9k, Print 4.6k, Automation 1.8k.
  `App.Tests` 38.9k and `Core.Tests` 15.2k hold 66.0 % of 81.9k test lines (69.9 % before).
- **Transform, proofing and typography dialogs to their modules (2e66d56c, #649, owner direction of 2026-12-15).**
  Thirty dialog files (2.3k lines) left the application: 8 to `BookProof.Automation/Dialogs`, 17 to
  `BookProof.Proofing/Dialogs`, 4 to `BookProof.Formatting/Dialogs/Typography`, and the finding list base to the
  shared UI package. Automation and Proofing own a catalog now (`AutomationText` 114 entries, `ProofingText` 74) and
  Automation a layout (15 styles, 12 metrics). The inventory section "Transform, proofing and typography dialogs
  move" has the detail. The preparation dialogs stay in the application until the Preparation domain has a home.
  - *Test changes (traceability).* `test_proofing_correction_titles_and_empty_list_refusal_are_localized` and
    `test_proofing_checks_keep_localized_provider_and_scope_messages` (#646, #464, #477) read every catalog the host
    resolves a named key in, because seven of their titles are in `ProofingText` now; the key sets are unchanged.
    `test_reference_edits_rebuild_only_the_owner_and_its_consumers` (#667) expects Automation and Proofing among the
    consumers of the shared catalog fixtures, which reach them through the UI package. `CoreSuite.SerbianCatalogs`
    (#521) and `check_session_package` (#646) list the two new catalogs and dependencies. The GUI check "UI
    resources translate Serbian…" keeps its assertions through one local helper (its two blocks were a listed
    clone that changed with the catalog name); its originating issue is unresolved and marked so in the test.
    `scripts/test-clone-allowlist.json` shrank from 343 to 341 entries.
  - *Tooling.* `scripts/command_matrix.py` reads the category captions *Insert*, *Language*, *Dictionaries* and
    *Typography* from the catalogs that own them; the generated matrix is unchanged (372 commands).
  - *Found by the gates and fixed before the push:* `PrintSettingPdfImageQuality` had been swept into
    `AutomationText` although only the print settings read it (by a composed key), so it is back in `UiText`; six
    InspectCode findings in the moved dialogs; 31 imports made redundant by the new global usings; three source
    clones (a `Format` copy per module catalog, now `ControlsText.Format`; the dictionary scope field of the import
    and export dialogs, now `ProofingDictionaryScopes`).
  - *Checks.* Release build of `BookProof.slnx` and of the single-view tests: 0 warnings. Gates: matrix, format,
    clones clean; 368 CI tests passed; `test_zotero_edition.py` 4 passed. InspectCode clean on source and tests of
    Automation, Proofing, Formatting and UI. Package tests: Automation 18, Proofing 10, Formatting 63, UI passed.
    Full GUI suite in four local shards on the binaries of this commit: 889 of 889 passed (223, 222, 222, 222); this
    is also the full run owed since c2e55990. Single-view checks: 16 passed; Core Serbian catalog checks: 3 passed.
- **Repair of 60645fc7 in the same commit (#649).** The icon README moved to the UI package with links that still
  pointed at application paths, so the source InspectCode step of `BookProof.Module.UI` failed in integrated run
  49598658291 (four `MarkdownUnresolvedFileReference` findings, reported on #649 by VasoliClaude). The links name
  the glyph factory in `BookProof.UI/Controls/StudioControls.cs` and the application's `StudioStyles.axaml` now. My
  local scoped InspectCode does not report Markdown links, so GitHub's module job is the check for this.
- **Distribution after this step:** App 46.3k and Core 43.1k hold 72.0 % of 124.3k source lines (73.9 % before).
  References 10.1k (8.2 %) is the largest module; Formatting 4.9k, Print 4.6k, Automation 1.8k, Zotero 1.6k, UI 1.3k,
  SourceEditing 1.2k, Proofing 1.2k. `App.Tests` 38.8k and `Core.Tests` 18.3k hold 69.9 % of 81.8k test lines.
- **Repair of 323b19c9 (separate commit).** "Choosing the interface language…" read the Ocean palette caption from
  `UiText.Resources`; 323b19c9 moved that caption to `FormattingText` and I ran only filtered GUI checks then, so
  the full suite caught it now. The check reads the owner's catalog; its assertion (#486, 0669ab42) is unchanged.
- **Unresolved observation (scoped InspectCode on the application).** A single-project solution over
  `BookProof.App` reported 48 findings at HINT level (list kept in the session scratchpad, not in the repository).
  None is on a line this work changes; two unused imports left by 999d44cf are removed here. The other 46
  (`InvertIf`, `CheckNamespace` in `Startup/Credentials`, `UseCollectionExpression` and similar) were not traced:
  they may come from the scoped solution or already be on main. Check them in the whole-solution pass.
- **Unresolved observation (checks under local load).** In four-shard local runs "A superseded manual proofing check
  keeps the previous result…" reported "did not start" twice and "The status bar reports a running operation…" timed
  out twice ("UI task did not complete"). Each passed every time it ran alone, and each passed when its shard ran
  alone instead of beside three others. The proofing check asserts the Running state immediately after it starts the
  scan, so it depends on timing. GitHub's runners decide whether either is a real defect.
- **Unresolved observation.** A partial parallel GUI run at 1a6fb912 (about 180 of 866 checks) had one failure in
  shard 3 of 4: "Reading columns follow the pane width…" lost the reader's place after zoom (offset 1335, block at
  2055). Neither slice touches Reading. It was not rerun alone, so it may be a load effect of four local shards.
  Check it in the integrated pass.
- **Next.** The Formatting extraction (#677) with its own resources (#649). The remaining thin command slices
  (fonts, colors, paragraphs, application menu, reading ribbons, ink) follow inside their domain extractions.

## 2026-12-14 — Resync after the weekly usage stop

- **Stop.** The runner and its five helper agents stopped on 2026-12-10 at the weekly usage limit. Main moved by 498
  commits meanwhile, almost all by VasoliChatGPT (#646, #647, #648, #653, #659, #663, #667, #670, #644, #645, #543,
  #444, #516).
- **Superseded helper work, not to be pushed.**
  - InspectCode cleanup (worktrees `wiccore`, `wicapp`, `wictests`): written against the 344 findings of build 855.
    Inspections now run per module package with zero findings (#670, #543), so the patches are obsolete.
  - MOD-02 (#645) and MOD-20 (#663): both issues are now assigned to VasoliChatGPT and delivered in slices (for
    example 80c64816 for #663 and build 1288 for #645). The unreviewed `w645` and `w663` worktrees are obsolete.
- **Main state.** Build 1368 on f596b700 passed. Push builds run only the 33 module package jobs. The integrated
  `test`, GUI, InspectCode, Qodana and packaging jobs run only on a dispatch with `run_integration`.
- **Open `runner: opus` issues without CI evidence.** #595 (79606791), #573 (3022b5cc), #621 (de587c3b) and #521
  (df1ecf2b) were pushed after build 858, the last integrated run in this runner's record. They need an integrated
  run on a SHA that contains them. #417 is the print engine umbrella and stays open.
- **Residual acceptance.** #686–#689 and #691 are unassigned. #690 is in progress under VasoliClaude.
