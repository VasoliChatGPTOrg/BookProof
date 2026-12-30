using System.Globalization;
using Avalonia.Headless.XUnit;

namespace Vipl.BookProof.SingleView.Tests;

public sealed class SingleViewTests( SingleViewFixture fixture ) : IClassFixture<SingleViewFixture>
{
    private readonly SingleViewSuite _suite = new( fixture.Report );

#if BOOKPROOF_WITHOUT_REFERENCES
    // #659. Omission must preserve saved citations and their coordinates.
    [ AvaloniaFact ]
    public void WithoutReferences() => _suite.WithoutReferences();
#elif BOOKPROOF_WITHOUT_ZOTERO
    // #659. Local citations remain editable when the online provider is absent.
    [ AvaloniaFact ]
    public void WithoutZotero() => _suite.WithoutZotero();
#elif BOOKPROOF_WITHOUT_LEXICON
    // #653: an edition compiled with Dictionary Lookup omitted still opens the book in Reading and Edit. Its module
    // binary, resources, command handler, catalog entry and UI placements must all be absent.
    [ AvaloniaFact( DisplayName = "The edition without Lexicon opens the demo in Edit and Reading without Dictionary Lookup" ) ]
    public void WithoutLexicon() => _suite.WithoutLexicon();

#elif BOOKPROOF_WITHOUT_PUBLISHING
    // #662 and #683. Export belongs to the file host and works independently of the readiness dashboard.
    [ AvaloniaFact( DisplayName = "The edition without Publishing keeps the export command and round-trips the revision" ) ]
    public Task WithoutPublishingAsync() => _suite.WithoutPublishingAsync();

#else
    // #522, #667 and build 1163: single-view heads ship the PeachPDF notices in the app without loading the desktop Print module.
    [ AvaloniaFact( DisplayName = "Single-view reads both PeachPDF notices from its own resources" ) ]
    public void BundledNotices() => _suite.BundledNotices();

    // #399 and #573. Check every supported form factor with its own input mode.
    [ AvaloniaTheory ]
    [ InlineData( "tablet-landscape", 1280, 800, true ) ]
    [ InlineData( "tablet-portrait", 800, 1280, true ) ]
    [ InlineData( "phone-portrait", 390, 844, true ) ]
    [ InlineData( "phone-landscape", 844, 390, true ) ]
    [ InlineData( "browser-desktop", 1440, 900, false ) ]
    public void WorkspaceSize( string name, int width, int height, bool touch ) => _suite.WorkspaceSize( name, width, height, touch );

    // #521 requires the mirrored layout "across supported targets": the phone and tablet layouts of a right-to-left interface
    // fill the view, keep the book from left to right, and offer the language selector inside the view.
    [ AvaloniaTheory ]
    [ InlineData( "phone-portrait", 390, 844 ) ]
    [ InlineData( "phone-landscape", 844, 390 ) ]
    [ InlineData( "tablet-landscape", 1280, 800 ) ]
    public void RightToLeftWorkspace( string name, int width, int height ) => _suite.RightToLeftWorkspace( name, width, height );

    // #399. Cover this behavior in the shared single-view host.
    [ AvaloniaFact( DisplayName = "A dialog opens inside the view above a scrim, stays within its bounds and returns its result" ) ]
    public void InViewDialog() => _suite.InViewDialog();

    // Issue #651, safe area: run 2464 (ios-smoke iPhone 157232024313) showed the workspace under the iOS status bar, with the
    // clock over Undo and the battery over the quick-access buttons, because the view ignored the safe area of its top level.
    [ AvaloniaFact( DisplayName = "The workspace and its dialogs stay inside the safe area and follow it when the device turns" ) ]
    public void SafeArea() => _suite.SafeArea();

    // Issue #610 (single-view build regression from the explicit online dictionary lookup of #440): on the browser,
    // Android and iOS heads the shared StudioWindow is a view inside the host's top level, not a TopLevel itself, so the
    // explicit "open online" action must reach the host's launcher through the asking view, and a launcher that cannot
    // open the address is reported as false rather than failing the lookup.
    [ AvaloniaFact( DisplayName = "An explicitly opened external link reaches the launcher of the view's host top level" ) ]
    public void ExternalLinks() => _suite.ExternalLinks();

    // Issue #572, criteria 1 and 3: the demo opens with its scan on every single-view head, and the scan's text layer
    // is read there. The browser smoke test (tests/browser/scan-workflow.mjs) checks the same inside a browser tab.
    [ AvaloniaFact( DisplayName = "The demo opens with its scan, whose text layer the single view reads" ) ]
    public void DemoScan() => _suite.DemoScan();

    // Issue #573 (the ribbon follows the form factor): a browser tab reports its size only after the workspace is built, and a device turns or
    // a tab widens later. The ribbon then showed its commands as wide grey buttons without icons, because their groups had measured them
    // outside the window. The packaged browser edition showed this at every start without the demo.
    [ AvaloniaTheory( DisplayName = "A view that becomes wide shows the ribbon commands of a view that was wide from the start" ) ]
    [ InlineData( 1, 1, false ) ]
    [ InlineData( 390, 844, false ) ]
    [ InlineData( 390, 844, true ) ]
    [ InlineData( 844, 390, true ) ]
    public void WidenedRibbon( int width, int height, bool demo ) => _suite.WidenedRibbon( width, height, demo );

    // Issue #399, section 4 ("unintended empty icon cells"): Open EPUB, the filled button of a workspace without a book, drew its icon in the
    // colour of its own surface.
    [ AvaloniaFact( DisplayName = "The filled Open EPUB button shows its icon in the ink of its text" ) ]
    public void PrimaryIcon() => _suite.PrimaryIcon();

    // Issue #575, acceptance 1 and 2: the packaged mobile application opens the demo, edits, exports and opens an EPUB, and opens a scan. The
    // emulator and simulator jobs run this same workflow, so a defect of the shared code fails here first.
    [ AvaloniaFact( DisplayName = "The packaged workflow edits the demo, exports it, opens the export and a scan, and reports each step" ) ]
    public void PackagedWorkflow() => _suite.PackagedWorkflow();

    // #691, Android 2704. Launch with the head arguments instead of invoking the individual workflow steps.
    [ AvaloniaFact( DisplayName = "The packaged smoke start can wait for workspace events without waiting for itself" ) ]
    public Task PackagedLaunch() => SingleViewSuite.PackagedLaunchAsync();

    // Issue #575, acceptance 3: the check of the pickers and the one after a restart, with documents in memory in place of the system's.
    [ AvaloniaFact( DisplayName = "The packaged file check saves, exports and opens picked documents, and the check after a restart finds the edit, the appearance and the document" ) ]
    public void PackagedFilesAndRestart() => _suite.PackagedFilesAndRestart();

    // Issue #575 (coordination on #675, comment 8000429486): only the explicit argument starts the workflow, and a failed step gives its reason.
    [ AvaloniaFact( DisplayName = "An ordinary start runs no packaged workflow, and a step that fails is reported with its reason" ) ]
    public void PackagedWorkflowFailure() => _suite.PackagedWorkflowFailure();

    // Issue #575, acceptance 2, run 2718: the iPhone application stayed alive and its workflow did not end, and nothing said where it stopped.
    [ AvaloniaFact( DisplayName = "A packaged workflow that does not end reports its step and the work it waits for, once" ) ]
    public void PackagedWorkflowStall() => _suite.PackagedWorkflowStall();

    // Issue #518, Android 16 and 17: Android creates its activity again when the person changes the system's language, font size or display size.
    // The second activity started with an empty workspace. AGENTS.md: drafts, unrelated edits, selections and reading positions are preserved.
    [ AvaloniaFact( DisplayName = "A new Android activity shows the same workspace in Code with its draft, its caret and its undo history" ) ]
    public void NewActivityWithCode() => _suite.NewActivityWithCode();

    // The same requirement in Design: its paragraphs end with the view they are in, so the text typed in the new activity did not reach the draft.
    [ AvaloniaFact( DisplayName = "A new Android activity shows a long book in Design at the same place and takes typed text" ) ]
    public void NewActivityWithDesign() => _suite.NewActivityWithDesign();

    // Issue #518 and AGENTS.md (drafts and unrelated edits are preserved): Android and iOS end an application in the background without a word. Work of
    // the last 15 seconds was not in a recovery version then.
    [ AvaloniaFact( DisplayName = "An application that leaves the screen writes the typed draft to its recovery version at once" ) ]
    public void LeavesTheScreen() => _suite.LeavesTheScreen();

    // Issue #572, criterion 1: replacing a scan while the project has unsaved changes asks through a confirmation
    // dialog that names itself in its constructor. The single-view window joined the view, and was styled, before that
    // constructor ran, so Avalonia refused the name and the browser reported an unexpected error instead of asking.
    [ AvaloniaFact( DisplayName = "A dialog that names itself in its constructor opens in the view and returns its choice" ) ]
    public void Confirmation() => _suite.Confirmation();

    // Issue #708, criterion 3: a control in the window holds an instance of every style rule for its type, and the tabs that nobody has opened held
    // two thirds of them on a phone. Their groups join the window, all and in their order, when the tab is opened.
    [ AvaloniaFact( DisplayName = "The groups of a ribbon tab join the window when the tab is first opened" ) ]
    public void UnopenedTabs() => _suite.UnopenedTabs();

    // Issue #573, criterion 2: the phone's ribbon moves the groups that do not fit into More groups, each of which still
    // opens its own commands, instead of running past the edge of the view.
    [ AvaloniaFact( DisplayName = "A phone ribbon moves the groups that do not fit into More groups" ) ]
    public void RibbonOverflow() => _suite.RibbonOverflow();

    // #709, "Verify ... overflow", "Preserve comfortable touch sizes" and "No clipped controls or unreachable commands": the check above opens one group of one page.
    // A phone folds most groups, so what a finger can use there is what their popups show.
    // #709, "unclipped localized labels", and #573, criterion 2: the cards of the style and theme galleries cut their names in half of the languages, and the
    // expanded gallery was wider than a phone. The captions of folded groups were drawn larger than they were measured, which put the last letter of a long word
    // on a line of its own. Armenian has the longest names that are read from left to right in one script.
    [ AvaloniaTheory( DisplayName = "Every folded ribbon group shows all its commands to a finger" ) ]
    [ InlineData( 390, 844, "en" ) ]
    [ InlineData( 390, 844, "hy" ) ]
    [ InlineData( 800, 1280, "en" ) ]
    public void FoldedGroups( int width, int height, string language ) => InLanguage( language, () => _suite.FoldedGroups( width, height ) );

    // #647 and #573: the phone picker must fit its view and list only installed
    // workspaces, in catalog order, even when the edition omits layout modules.
    [ AvaloniaFact( DisplayName = "The phone workspace picker fits the view and follows the installed layouts" ) ]
    public void WorkspacePicker() => _suite.WorkspacePicker();

    // Issue #573, criterion 2: a phone shows one tool panel at a time; the panel chosen last keeps the place and the
    // bottom tools fold away without forgetting that they are open or how tall they are.
    [ AvaloniaFact( DisplayName = "A phone shows one tool panel at a time" ) ]
    public void PhonePanels() => _suite.PhonePanels();

    // #463, #467 and #599 dock what used to be dialogs. #573, criteria 1 and 4: a phone and a tablet show such a pane as wide as they are, with
    // targets for a finger and without cut or unnamed controls, from its beginning to its end.
    [ AvaloniaTheory( DisplayName = "The pane of a module fits the view and is made for a finger" ) ]
    [ InlineData( "module-structure", 390, 844 ) ]
    [ InlineData( "module-structure", 1280, 800 ) ]
    [ InlineData( "module-sources", 390, 844 ) ]
    [ InlineData( "module-sources", 1280, 800 ) ]
    [ InlineData( "module-index", 390, 844 ) ]
    [ InlineData( "module-index", 1280, 800 ) ]
    [ InlineData( "module-style-inventory", 390, 844 ) ]
    [ InlineData( "module-style-inventory", 1280, 800 ) ]
    public void ModulePane( string pane, int width, int height ) => _suite.ModulePane( pane, width, height );

    /// <summary>An upright phone, a phone on its side and a tablet.</summary>
    private static readonly ( int Width, int Height )[] ScreenSizes = [ ( 390, 844 ), ( 844, 390 ), ( 1280, 800 ) ];

    public static TheoryData<int, int> SmallScreens => [ .. ScreenSizes ];

    // Issue #573, criterion 2 (nothing is cut off), and #521 (every interface language): the checks above stop at what a scrolling pane shows. The list of changes
    // had no height on a phone and the anchors of a PDF stood below their pane, the Inspector had half of its character commands beyond its edge on a tablet and a
    // desktop too, and German captions pushed commands of the notes and of the publication out of theirs.
    // The Klingon name of a style was wider than the Styles pane.
    [ AvaloniaTheory( DisplayName = "Every command and field of every pane can be scrolled into view" ) ]
    [ InlineData( 390, 844, true, "de" ) ]
    [ InlineData( 844, 390, true, "de" ) ]
    [ InlineData( 1280, 800, true, "de" ) ]
    [ InlineData( 1280, 800, false, "de" ) ]
    [ InlineData( 1280, 800, true, "tlh" ) ]
    public void PaneReach( int width, int height, bool touch, string language ) => InLanguage( language, () => _suite.PaneReach( width, height, touch ) );

    // Issue #573, criteria 1 (targets of a finger) and 2 (nothing is cut off), and #521 (every interface language): a menu cut its long German captions at the
    // edge and gave a finger rows of 28 pixels, and so did the choices of every field. The longest marker of a PDF was cut in Armenian, Greek and Tamil. #709: the menu of the hidden tabs opened without an item, because it had none before it opened.
    [ AvaloniaTheory( DisplayName = "Every menu and field shows its items whole and large enough for a finger" ) ]
    [ InlineData( 390, 844, "de" ) ]
    [ InlineData( 844, 390, "de" ) ]
    [ InlineData( 1280, 800, "de" ) ]
    [ InlineData( 390, 844, "hy" ) ]
    public void MenuReach( int width, int height, string language ) => InLanguage( language, () => _suite.MenuReach( width, height ) );

    // #421 and #463: a workspace opens with its own pane on a small screen too. #573, criterion 2: the pane takes no more than half of the room from the text.
    [ AvaloniaTheory( DisplayName = "A workspace that opens with a pane leaves half of a small screen to the text" ) ]
    [ MemberData( nameof( SmallScreens ) ) ]
    public void WorkspacePane( int width, int height ) => _suite.WorkspacePane( width, height );

    /// <summary>The workspaces of #420 and #421 with their panes, on each small screen.</summary>
    public static TheoryData<string, string[], int, int> PurposeWorkspaces
    {
        get
        {
            TheoryData<string, string[], int, int> data = [];
            foreach ( var ( width, height ) in new[]
            {
                ( 390, 844 ), ( 844, 390 ), ( 1280, 800 )
            } )
            {
                data.Add( "review", [ "issues", "annotations" ], width, height );
                data.Add( "publishing", [ "publication" ], width, height );
                data.Add( "styles", [ "styles", "module-style-inventory", "inspector" ], width, height );
                data.Add( "references", [ "notes", "module-index", "module-sources" ], width, height );
                data.Add( "accessibility", [ "module-structure", "validation" ], width, height );
                data.Add( "automation", [ "automation" ], width, height );
                // #471: the workspaces without a pane of their own; Structure is in WorkspacePane, and Compare needs a second book.
                data.Add( "edit", [], width, height );
                data.Add( "reading", [], width, height );
                data.Add( "print", [], width, height );
                data.Add( "designer", [], width, height );
            }

            return data;
        }
    }

    // #421 ("Validate ... touch/desktop/browser layouts, screenshots") and #420 ("actual screenshots"): each workspace and each of its panes keeps the targets of a finger and cuts nothing off.
    // A long caption of the open tab used to push the command that collapses the ribbon off a phone in three of these workspaces.
    [ AvaloniaTheory( DisplayName = "A workspace with a purpose and its panes fit a phone, a phone on its side and a tablet" ) ]
    [ MemberData( nameof( PurposeWorkspaces ) ) ]
    public void PurposeWorkspace( string workspace, string[] panes, int width, int height ) => _suite.PurposeWorkspace( workspace, panes, width, height );

    // Issue #573, criterion 1 (touch targets) and criterion 4 (names): a sweep of every command found check boxes of 32 DIP, step buttons of 34 and a
    // text without a name in these dialogs. The workspace checks above do not open them. It also found parts of Source coordinates, Citation style,
    // Customize workspace and the audit out of reach on a phone (criterion 2, nothing is cut off), so every field has to come into view.
    //
    // Issue #573, criterion 2 (nothing is cut off), for the dialogs of an open book: a phone used to scale these dialogs down to about half their size,
    // and at full size the form of a style had no width, buttons stood outside Table of contents and Source comparison, and long rows of a list were cut.
    [ AvaloniaTheory( DisplayName = "A finger can press the check boxes, the fields and the buttons of a dialog on a small screen, at full size" ) ]
    [ MemberData( nameof( DialogScreens ) ) ]
    public void DialogTargets( string dialogs, int width, int height ) => _suite.DialogTargets( DialogGroups[ dialogs ], width, height );

    // Issue #521 (every interface language) and #573, criterion 2 (nothing is cut off): in nearly every language but English the button that starts a blank
    // workspace could not be reached on a phone, and the privacy note of the Zotero key ran under the buttons on a phone on its side. On the second page of
    // the designer the list of a workspace's own tabs had no height, and its buttons covered their labels in English too. In Armenian the second proposed
    // language of a document stood beyond the edge of the phone.
    [ AvaloniaTheory( DisplayName = "A dialog with long texts scrolls on a phone instead of covering its buttons" ) ]
    [ InlineData( 390, 844, "de" ) ]
    [ InlineData( 844, 390, "de" ) ]
    [ InlineData( 390, 844, "ta" ) ]
    [ InlineData( 844, 390, "ta" ) ]
    [ InlineData( 390, 844, "hy" ) ]
    public void LongDialogs( int width, int height, string language ) =>
        InLanguage( language, () => _suite.DialogTargets( [ "workspace-customize", "zotero-web-connect", "document-language" ], width, height ) );

    private static readonly Dictionary<string, string[]> DialogGroups = new()
    {
        [ "settings" ] = [ "validation-profile", "proof-options", "proof-rules", "manage-languages", "autocorrect-options", "ink-settings", "licenses", "source-coordinates", "citation-style",
            "workspace-customize", "accessibility-audit", "toc", "metadata", "zotero-web-connect", "autocorrect-list", "workspace-manage" ],
        [ "open book" ] = [ "mode-edit", "view-code", "change-types", "clean-html", "history", "drafts", "new-style", "optimize-styles", "book-themes", "source-diff", "typography",
            "document-language", "insert-image", "publication-readiness", "dictionary-lookup", "print-text-rules", "print-css-rules" ]
    };

    /// <summary>Each group of dialogs on each small screen.</summary>
    public static TheoryData<string, int, int> DialogScreens
    {
        get
        {
            TheoryData<string, int, int> data = [];
            foreach ( var dialogs in DialogGroups.Keys )
            {
                foreach ( var ( width, height ) in ScreenSizes )
                {
                    data.Add( dialogs, width, height );
                }
            }
            return data;
        }
    }

    // Issue #521 (every interface language) and #573, criterion 2 (nothing is cut off): German and Finnish captions were cut at the edge of these panes.
    [ AvaloniaTheory( DisplayName = "A long caption of a pane's command takes more lines instead of being cut" ) ]
    [ InlineData( "workspace-structure" ) ]
    [ InlineData( "workspace-review" ) ]
    [ InlineData( "workspace-references" ) ]
    public void LongCaptions( string workspace ) => _suite.LongCaptions( workspace );

    // Issue #573, criterion 2: the replacement tools stood below the edge of the pane, and nothing scrolled to them.
    [ AvaloniaTheory( DisplayName = "A small screen scrolls to the replacement tools" ) ]
    [ InlineData( 390, 844 ) ]
    [ InlineData( 800, 1280 ) ]
    public void ReplaceOnSmallScreen( int width, int height ) => _suite.ReplaceOnSmallScreen( width, height );

    // Issue #61 (the status bar keeps its choices) and #521: a long position in the source pushed the choice of the synchronization out of the bar.
    [ AvaloniaFact( DisplayName = "Long texts about the document leave the synchronization in the status bar" ) ]
    public void StatusBarKeepsSynchronization() => _suite.StatusBarKeepsSynchronization();

    // Issue #399 (the header fits a narrow window), found in the sweep for #521: half of the magnifier was outside the button at 1024.
    [ AvaloniaFact( DisplayName = "The search command of a narrow header shows its whole icon" ) ]
    public void NarrowHeaderSearch() => _suite.NarrowHeaderSearch();

    // #421, found while its workspaces were tried on a phone: the open tab cannot move into More tabs, so its caption gives way to the commands behind it.
    // The Serbian captions are the longest.
    [ AvaloniaTheory( DisplayName = "The caption of the open tab leaves room for the last command of a phone's header in both Serbian scripts" ) ]
    [ InlineData( 390, "sr-Latn" ) ]
    [ InlineData( 390, "sr-Cyrl" ) ]
    [ InlineData( 320, "sr-Latn" ) ]
    [ InlineData( 320, "sr-Cyrl" ) ]
    public void PhoneTabCaptions( int width, string language ) => InLanguage( language, () => _suite.PhoneTabCaptions( width ) );

    private static void InLanguage( string language, Action check )
    {
        // The application passes the language on to the threads that it starts.
        var ( previous, previousDefault ) = ( CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentUICulture );
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        try
        {
            check();
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentUICulture = previousDefault;
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // Issue #573, criterion 2: no text of the phone's status bar overlaps another, and every segment stays in the view.
    // The Serbian counts are longer than the English ones and ran past the edge at 390 DIP.
    [ AvaloniaTheory( DisplayName = "The phone status bar shows its segments without overlapping text" ) ]
    [ MemberData( nameof( PhoneLanguages ) ) ]
    public void PhoneStatus( int width, string language ) => InLanguage( language, () => _suite.PhoneStatus( width ) );

    /// <summary>The widths of an ordinary and a small phone with each interface language.</summary>
    public static MatrixTheoryData<int, string> PhoneLanguages => new( [ 390, 320 ], [ "en", "sr-Latn", "sr-Cyrl" ] );

    // Issue #573, criterion 1: a browser tablet starts with the desktop layout and changes to the touch layout at the
    // first touch, through the same metrics and without rebuilding the workspace.
    [ AvaloniaFact( DisplayName = "The first touch gives a desktop-sized view the tablet layout" ) ]
    public void FirstTouch() => _suite.FirstTouch();

    // Issue #573, criterion 3: pinching Design or Code zooms the active document through the status zoom, both
    // surfaces scroll by touch, and the on-screen keyboard of Code neither capitalizes nor suggests words.
    [ AvaloniaFact( DisplayName = "Pinching Design and Code zooms the document; both scroll by touch" ) ]
    public void TouchZoom() => _suite.TouchZoom();

    // Issue #573, criterion 3: the editor control of Code only moves its caret for a finger, so the application adds the word of a hold or a double tap and
    // the handles of the caret and the selection. A swipe must scroll and leave the caret alone.
    [ AvaloniaFact( DisplayName = "A finger selects, edits and scrolls Code" ) ]
    public Task CodeByTouch() => _suite.CodeByTouch();

    // Issue #573, criterion 3: a paragraph of Design becomes a text box when it is edited. Holding a word of a closed paragraph selects it there with the handles
    // of the platform, and a swipe over the text neither selects nor opens it.
    [ AvaloniaFact( DisplayName = "A finger selects a word of a closed Design paragraph and scrolls Design" ) ]
    public Task DesignByTouch() => _suite.DesignByTouch();

    // Issue #573, criterion 3: the read-only original has no text box, so its text gets handles of its own and offers to copy the selection.
    [ AvaloniaFact( DisplayName = "A finger selects text of the original with handles and can copy it" ) ]
    public Task OriginalByTouch() => _suite.OriginalByTouch();

    // Issue #573, criterion 3: a finger has no right button, so it holds a row for its menu. The menus of the book tree and of the lists act on the selected row,
    // and the platform selects a row only when the finger leaves it, after the menu has opened.
    [ AvaloniaFact( DisplayName = "The menu of a held row acts on that row" ) ]
    public Task RowMenuByTouch() => _suite.RowMenuByTouch();

    /// <summary>A phone in both orientations and a tablet, with the height that their on-screen keyboards take.</summary>
    public static TheoryData<string, int, int, int> Keyboards =>
        [ ( "phone-portrait", 390, 844, 336 ), ( "phone-landscape", 844, 390, 190 ), ( "tablet-landscape", 1280, 800, 400 ) ];

    // Issue #573, criterion 3: a keyboard takes up to half of a phone. The workspace gives the rest to the text that takes the typing: the ribbon keeps its tabs, the
    // bottom tools and the status bar fold, the caret stays in view, and closing the keyboard brings everything back as the person had it.
    [ AvaloniaTheory( DisplayName = "The on-screen keyboard leaves its height to the text of Design" ) ]
    [ MemberData( nameof( Keyboards ) ) ]
    public void TypingInDesign( string name, int width, int height, int keyboard ) => _suite.TypingInDesign( name, width, height, keyboard );

    // Issue #573, criterion 3, as above: Code scrolls the line of the caret above the keyboard.
    [ AvaloniaTheory( DisplayName = "The on-screen keyboard leaves its height to the text of Code" ) ]
    [ MemberData( nameof( Keyboards ) ) ]
    public void TypingInCode( string name, int width, int height, int keyboard ) => _suite.TypingInCode( name, width, height, keyboard );

    // Issue #440 ("click/tap word"; "anchored popup keyboard/touch") on tablets and phones, with the targets and the report of #573, criteria 1 and 4.
    [ AvaloniaTheory( DisplayName = "A tap looks a word up in a popup that stays above the keyboard" ) ]
    [ MemberData( nameof( Keyboards ) ) ]
    public void WordByTouch( string name, int width, int height, int keyboard ) => _suite.WordByTouch( name, width, height, keyboard );

    // Issue #439 ("Native mouse/touch/stylus strokes"; "Test draw vs scroll/lookup, eraser hit testing, zoom/rotation"; mock-up "clean toolbar") on a phone and a
    // tablet that are turned, with the targets and the report of #573, criteria 1 and 4.
    [ AvaloniaTheory( DisplayName = "One finger draws on the page while two scroll and zoom it, the ink stays at its word when the device turns, and the tools of the clean screen fit a finger" ) ]
    [ InlineData( "phone", 390, 844 ) ]
    [ InlineData( "tablet", 1280, 800 ) ]
    public void InkByTouch( string name, int width, int height ) => _suite.InkByTouch( name, width, height );

    // Issue #434 ("Clean mode hides chrome", "no clipping", "tablet/phone", "keyboard/touch") and #414 ("transient toolbar with pen/note/navigation and clear exit").
    [ AvaloniaTheory( DisplayName = "A finger turns the screens of the book, which show every line whole and lead back to its beginning" ) ]
    [ MemberData( nameof( SmallScreens ) ) ]
    public void ScreensByTouch( int width, int height ) => _suite.ScreensByTouch( width, height );

    // Issue #414 ("Adaptive drawer on tablets/phones, no permanent panel in clean mode") and #436 ("three+ levels, scroll/keyboard/touch").
    [ AvaloniaTheory( DisplayName = "A finger folds and scrolls the contents in front of the clean screen and beside the text, and a tap goes to the section" ) ]
    [ MemberData( nameof( SmallScreens ) ) ]
    public void ContentsByTouch( int width, int height ) => _suite.ContentsByTouch( width, height );

    // Issue #623 ("secondary view can choose Code/Split/Design independently", "Verify … SingleView behavior"), with the targets and the report of #573, criteria 1 and 4.
    [ AvaloniaTheory( DisplayName = "A finger chooses what the second view of a document shows and returns a floating document to the pane" ) ]
    [ MemberData( nameof( SmallScreens ) ) ]
    public void DocumentViewsByTouch( int width, int height ) => _suite.DocumentViewsByTouch( width, height );

    // Issue #573, criterion 3: a tool or the ribbon that has the focus stays, or a person could not see what they type into it.
    [ AvaloniaFact( DisplayName = "The tool that takes the typing keeps its height above the keyboard" ) ]
    public void TypingInTools() => _suite.TypingInTools();

    // Issue #573, criterion 3: the dialog fits above the keyboard, and the typing continues in the text after it.
    [ AvaloniaFact( DisplayName = "A dialog stays above the keyboard and returns the typing to its text" ) ]
    public void TypingInDialog() => _suite.TypingInDialog();

#endif
}
