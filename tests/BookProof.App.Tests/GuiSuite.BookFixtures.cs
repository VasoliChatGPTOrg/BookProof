using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Ribbon.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>A studio with only the navigation book loaded as the revision.</summary>
    private StudioWindow OpenNavigationRevision()
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        return studio;
    }

    // Shared by the workspace and Validation ribbon tests and SelectRibbonPage: one owner for finding a ribbon page by
    // its kind, required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static TabItem RibbonTab( StudioWindow studio, StudioRibbonTab kind ) => studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, kind ) );

    private static TabItem SelectRibbonPage( StudioWindow studio, StudioRibbonTab kind )
    {
        var tab = RibbonTab( studio, kind );
        studio.Ribbon.SelectedItem = tab;
        studio.UpdateLayout();
        return tab;
    }

    // Issue #239 (3e815872): a comparison option is found on the options menu or inside its native submenu. Issue #500
    // (TD-53): the menu's items are listed once, because both they and their submenus are searched.
    private static MenuItem ComparisonOption( StudioWindow studio, string command )
    {
        var items = Find<MenuItem>( studio, "StudioComparisonOptions" ).Items.OfType<MenuItem>().ToArray();
        return items.Concat( items.SelectMany( item => item.Items.OfType<MenuItem>() ) ).Single( item => Equals( item.Tag, command ) );
    }

    /// <summary>The active pane's own Code, Split or Design toggle; the status bar no longer repeats them.</summary>
    private static Button StatusViewButton( StudioWindow studio, string id )
    {
        var view = id switch
        {
            "view-code" => EditorView.Code,
            "view-split" => EditorView.Split,
            _ => EditorView.Design
        };
        return studio.GetVisualDescendants().OfType<ToggleButton>().Single( button => button.Name == $"Studio{studio.State.ActiveSide}Mode{view}" );
    }

    private static Control OpenRibbonGroup( TabItem tab, string caption )
    {
        var strip = ( RibbonStrip ) tab.Content!;
        var group = strip.Children.OfType<RibbonGroup>().Single( item => AutomationProperties.GetName( item ) == caption );
        if ( group.Child is not Button { Flyout: Flyout menu } trigger )
        {
            return group.Child!;
        }

        menu.ShowAt( trigger );
        Dispatcher.UIThread.RunJobs();
        return ( Control ) menu.Content!;
    }

    /// <summary>The card of one named style in the Styles tab gallery strip.</summary>
    private static Button StyleGalleryCard( StudioWindow studio, string styleId ) =>
        studio.Commands[ "select-style:" + styleId ]
            .OfType<Button>()
            .Single( ( ( Control ) Find<ContentControl>( studio, "StudioStyleGallery" ).Content! ).GetLogicalDescendants().Contains );

    /// <summary>The navigation book as the revision with both chapters open as document tabs and the second one active.</summary>
    private StudioWindow OpenTwoDocumentTabs()
    {
        var studio = OpenNavigationRevision();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "current-html" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Settle( studio );
        return studio;
    }

    /// <summary>Whether the revision still has the bytes of the snapshot and no document has a draft.</summary>
    private static bool BookUntouched( StudioWindow studio, Dictionary<string, byte[]> revision ) =>
        Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified );

    /// <summary>Whether navigation left the first document's draft and the revision's bytes as they were.</summary>
    private static bool DraftAndBookKept( StudioWindow studio, string draft, Dictionary<string, byte[]> revision ) =>
        studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && Preserved( studio.Session.Project.After!, revision );

    /// <summary>The active document and the element its reading position names.</summary>
    private static ( string? Path, string? Id ) ReadingElement( StudioWindow studio ) =>
        ( studio.State.ActivePath, studio.State.ActivePath is { } path ? studio.State.ViewFor( BookSide.Revision, path ).Position?.ElementId : null );

    /// <summary>
    /// Runs a navigation command and checks the element it is at and the status it reports: the start of the status
    /// after a move, the whole status when the command has nowhere to go.
    /// </summary>
    private static void NavigateTo( StudioWindow studio, string command, string path, string id, string status, bool stays = false )
    {
        Execute( studio, command );
        var reported = studio.GlobalStatus.Text ?? "";
        Check( ReadingElement( studio ) == ( path, id ) && ( stays ? reported == status : reported.StartsWith( status, StringComparison.Ordinal ) ),
            $"{command} is at {ReadingElement( studio )} with \"{reported}\" instead of {id} with \"{status}\"" );
    }

    /// <summary>Opens the book for editing with a draft typed before a marker of its first document, and the book's bytes at that moment.</summary>
    private ( StudioWindow Studio, string Draft, Dictionary<string, byte[]> Baseline ) OpenWithDraft( Book book, string marker, string typed )
    {
        var studio = OpenRevision( book );
        var draft = DraftBefore( studio, marker, typed );
        return ( studio, draft, Snapshot( studio.Session.Project.After! ) );
    }

    /// <summary>Types into the revision's first document in Code before a marker and returns the resulting draft.</summary>
    private static string DraftBefore( StudioWindow studio, string marker, string typed )
    {
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 0 );
        code.Document.Insert( code.CaretOffset, typed );
        Dispatcher.UIThread.RunJobs();
        return studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
    }

    /// <summary>Opens the expanded style gallery of Home's Active style group and returns the group, the gallery and its panel.</summary>
    private static ( Control Group, Flyout Gallery, Control Panel ) ExpandHomeStyleGallery( StudioWindow studio )
    {
        var group = OpenRibbonGroup( SelectRibbonPage( studio, StudioRibbonTab.Home ), UiText.RibbonActiveStyle );
        studio.UpdateLayout();
        var expand = group.GetVisualDescendants().OfType<Button>().Single( button => button.Tag is Flyout );
        var gallery = ( Flyout ) expand.Tag!;
        expand.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        return ( group, gallery, ( Control ) gallery.Content! );
    }

    private static void ClickStyleGalleryCard( StudioWindow studio, string styleId )
    {
        StyleGalleryCard( studio, styleId ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
    }

    private StudioWindow OpenBooks( Book original, Book revision, string? screen = null )
    {
        var studio = screen is null ? OpenStudio() : OpenStudio( screen );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return studio;
    }

    // The helpers from here to OpenRevision are shared by GUI checks of several files (editing, paste and insert workflows, find and
    // history, file commands, language and source, review, layouts, docking, PDF navigation, synchronization): one owner for each
    // repeated step, required by the duplicate-code gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead of
    // extending the test clone list.

    /// <summary>The scopes and flows the view checks cover in turn.</summary>
    private static readonly BookViewScope[] BothViewScopes = [ BookViewScope.CurrentHtml, BookViewScope.EntireEpub ];

    private static readonly DocumentFlow[] BothDocumentFlows = [ DocumentFlow.Pages, DocumentFlow.Continuous ];

    /// <summary>The Edit workspace with the navigation book as the revision; the book is returned for inspection.</summary>
    private ( StudioWindow Studio, Book Book ) OpenEditNavigationRevision()
    {
        var studio = OpenStudio( "edit" );
        var book = NavigationBook();
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        return ( studio, book );
    }

    /// <summary>As <see cref="OpenEditNavigationRevision"/>, with the book's bytes taken before it is loaded.</summary>
    private ( StudioWindow Studio, Book Book, Dictionary<string, byte[]> Bytes ) OpenEditNavigationRevisionSnapshot()
    {
        var studio = OpenStudio( "edit" );
        var ( book, bytes ) = LoadSnapshot( studio, BookSide.Revision, NavigationBook() );
        return ( studio, book, bytes );
    }

    /// <summary>The navigation book as the revision in the given view, with the Code editor of one of its documents.</summary>
    private ( StudioWindow Studio, TextEditor Code ) OpenNavigationRevisionView( string view, string path = "book.xhtml" )
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, view );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ path ] );
    }

    /// <summary>The navigation book compared with a second copy of itself; both books and the original's bytes are returned.</summary>
    private ( StudioWindow Studio, Book Original, Book Revision, Dictionary<string, byte[]> OriginalBytes ) OpenNavigationPair()
    {
        var studio = OpenStudio();
        var original = NavigationBook();
        var book = NavigationBook();
        var bytes = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        return ( studio, original, book, bytes );
    }

    /// <summary>Chooses Code for the original's first document without activating it.</summary>
    private static void ShowOriginalBookInCode( StudioWindow studio ) => studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;

    /// <summary>The navigation book after one style edit gave it a stylesheet, with that stylesheet's path.</summary>
    private ( Book Book, string StylesheetPath ) NavigationBookWithStylesheet()
    {
        var seed = new EditingSession( new ReviewProject
        {
            After = NavigationBook()
        } );
        Pump( seed.ModifyStyleAsync( BookStyles.Defaults[ 0 ] with
        {
            Properties = new()
            {
                [ "font-size" ] = "12pt"
            }
        } ) );
        var book = seed.Project.After!;
        return ( book, book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) ) );
    }

    /// <summary>The sample revision with a cover image that is not text.</summary>
    private Book SampleWithCover()
    {
        var book = Sample( "revision.epub" );
        book.Resources[ "cover.png" ] = [ 0xff, 0x89, 0 ];
        return book;
    }

    /// <summary>Saves a project, marks its workspace as written by a newer version and opens it; returns the file's bytes before opening.</summary>
    private ( StudioWindow Studio, byte[] Original ) OpenFromNewerWorkspace( ReviewProject project, string path )
    {
        Pump( project.SaveAsync( path ) );
        RewriteProjectJson( path, node => node[ "Workspace" ]![ "Version" ] = 999 );
        var original = File.ReadAllBytes( path );
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadProjectLiveAsync( path ) );
        return ( studio, original );
    }

    /// <summary>Whether every control bound to a command is disabled, enabled, or carries this accessible name.</summary>
    private static bool CommandControlsDisabled( StudioWindow studio, string id ) => studio.Commands[ id ].All( c => !c.IsEnabled );

    private static bool CommandControlsEnabled( StudioWindow studio, string id ) => studio.Commands[ id ].All( c => c.IsEnabled );

    private static bool CommandControlsNamed( StudioWindow studio, string id, string name ) => studio.Commands[ id ].All( c => AutomationProperties.GetName( c ) == name );

    /// <summary>The Design block of an element of one document.</summary>
    private static Grid DesignBlockAt( StudioWindow studio, string path, string elementId ) => studio.EditorHost.GetVisualDescendants()
        .OfType<Grid>()
        .Single( c => c.Tag is DocumentLocation { Path: var blockPath, ElementId: var id } && blockPath == path && id == elementId );

    /// <summary>
    /// The link book as the only book, the protected Original; the book and its bytes are returned. A step shared by the
    /// content command checks (#675 test duplication); each check states its own provenance.
    /// </summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> Baseline ) OpenLinkOriginal( string screen = "compare" )
    {
        var studio = OpenStudio( screen );
        var ( original, baseline ) = LoadSnapshot( studio, BookSide.Original, LinkBook() );
        return ( studio, original, baseline );
    }

    /// <summary>The link book compared with a second copy of itself in Edit; the original and its bytes are returned.</summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> Baseline ) OpenLinkBooks()
    {
        var ( studio, original, baseline ) = OpenLinkOriginal( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        return ( studio, original, baseline );
    }

    /// <summary>The sample original and revision compared, with the list of their changes.</summary>
    private ( StudioWindow Studio, ListBox List ) OpenSampleChangeList()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        return ( studio, Find<ListBox>( studio, "StudioChanges" ) );
    }

    /// <summary>Places an empty selection a number of characters into the first occurrence of a text and focuses the editor.</summary>
    private static void PlaceCaretInText( TextEditor code, string text, int into )
    {
        code.Select( code.Text.IndexOf( text, StringComparison.Ordinal ) + into, 0 );
        code.TextArea.Focus();
    }

    /// <summary>The editable Design paragraph the revision view keeps for an element.</summary>
    private static EditableDesignParagraph RevisionDesignParagraph( StudioWindow studio, string elementId ) =>
        ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: var id } && id == elementId ).Value;

    /// <summary>Whether the Code editor of the revision's first document holds this selection.</summary>
    private static bool RevisionBookSelectionIs( StudioWindow studio, int start, int length ) =>
        studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionStart == start && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionLength == length;

    /// <summary>Loads the sample scan under a name with the test page renderer.</summary>
    private void LoadSampleScan( StudioWindow studio, string name )
    {
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), name ) );
    }

    /// <summary>Loads the sample scan under a name, shows it in three-way comparison and activates it.</summary>
    private void ShowSampleScanThreeWay( StudioWindow studio, string name )
    {
        LoadSampleScan( studio, name );
        Execute( studio, "three-way" );
        studio.PdfPages.ActivatePdfSource();
    }

    /// <summary>The link book as the revision in Code, with the buffer of its document.</summary>
    private ( StudioWindow Studio, SourceBuffer Buffer ) OpenLinkBookCodeBuffer()
    {
        var studio = OpenRevision( LinkBook() );
        Execute( studio, "view-code" );
        return ( studio, studio.Session.Open( BookSide.Revision, "book.xhtml" ) );
    }

    /// <summary>The link book as the revision in Code, with the Code editor of its document.</summary>
    private ( StudioWindow Studio, TextEditor Code ) OpenLinkBookCode()
    {
        var studio = OpenRevision( LinkBook() );
        Execute( studio, "view-code" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>Both books of the open project with their bytes as they are now.</summary>
    private static ( Book Original, Book Revision, Dictionary<string, byte[]> OriginalBytes, Dictionary<string, byte[]> RevisionBytes ) SnapshotProjectBooks( StudioWindow studio )
    {
        var original = studio.Session.Project.Before!;
        var revision = studio.Session.Project.After!;
        return ( original, revision, Snapshot( original ), Snapshot( revision ) );
    }

    /// <summary>Types a text into the change search and lets the list follow.</summary>
    private static void SearchChanges( StudioWindow studio, string text )
    {
        Find<TextBox>( studio, "StudioChangeSearch" ).Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The two fixed appearances every themed check renders.</summary>
    private static readonly AppearancePreference[] LightAndDarkThemes = [ AppearancePreference.Light, AppearancePreference.Dark ];

    /// <summary>Shows a theme, lays a dialog out again and returns its rendered frame.</summary>
    private static WriteableBitmap? RenderInTheme( Window dialog, AppearancePreference theme )
    {
        StudioAppearance.Show( theme );
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        return dialog.CaptureRenderedFrame();
    }

    /// <summary>Whether the one command found by this name is refused with a reason.</summary>
    private static bool CommandIsDisabled( StudioWindow studio, string name ) => studio.SearchCommandsFor( name ).Single().DisabledReason is not null;

    /// <summary>The grid that holds the linked Code and Design panes of Split.</summary>
    private static Grid LinkedSplit( StudioWindow studio ) => studio.EditorHost.GetVisualDescendants()
        .OfType<Grid>()
        .Single( g => g.Classes.Contains( "studio-linked-split" ) );

    /// <summary>Every text run the Design blocks of the studio show.</summary>
    private static Run[] DesignTextRuns( StudioWindow studio ) => [ .. studio.EditorHost.GetVisualDescendants()
        .OfType<SelectableTextBlock>()
        .SelectMany( block => block.Inlines?.OfType<Run>() ?? [] )
        ];

    /// <summary>Chooses the review filter by its position and lets the list follow.</summary>
    private static void SelectReviewFilter( StudioWindow studio, int index )
    {
        Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = index;
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Clicks the item of a control's own context menu that has this header and runs the work it queues.</summary>
    private static void ChooseContextItem( Control owner, string header )
    {
        owner.ContextMenu!.Items.OfType<MenuItem>().Single( m => m.Header?.ToString() == header ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Presses and releases the left button twice at a point, then runs the queued work once.</summary>
    private static void DoubleClickAt( Window window, Point point )
    {
        for ( var click = 0; click < 2; click ++ )
        {
            window.MouseDown( point, MouseButton.Left );
            window.MouseUp( point, MouseButton.Left );
        }
        Dispatcher.UIThread.RunJobs();
    }

    private StudioWindow OpenRevision( Book revision )
    {
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return studio;
    }

    /// <summary>The sample revision open in Code, with the editor of its book.xhtml.</summary>
    private ( StudioWindow Studio, TextEditor Editor ) OpenSampleRevisionCode()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>Runs Undo, checks that the Revision's book.xhtml is <paramref name="before"/> again and closes the session.</summary>
    private static void UndoRestoresBook( StudioWindow studio, string before, string message )
    {
        Execute( studio, "undo" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == before, message );
        studio.CloseTestSession();
    }

    /// <summary>The sample revision with its book.xhtml replaced by <paramref name="source"/>, open in Edit.</summary>
    private StudioWindow OpenRevisionSource( string source )
    {
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return OpenRevision( book );
    }

    // Shared by the proofing rule, exclusion, ignore, navigation and dictionary tests: one owner for the closing check
    // that the Revision's book.xhtml is still the opened source with no history step, and for closing the session,
    // required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static void CloseUnchangedSource( StudioWindow studio, string source )
    {
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && studio.Session.HistoryCount == 0 );
        studio.CloseTestSession();
    }

    private StudioWindow OpenTwoChapterRevision( string first, string second )
    {
        var book = LinkBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", first ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", second ) );
        return OpenRevision( book );
    }

    private static void CheckTwoChapterSources( StudioWindow studio, string first, string second )
    {
        var book = studio.Session.Project.After!;
        Check( book.GetDocumentSource( "book.xhtml" ) == first );
        Check( book.GetDocumentSource( "second.xhtml" ) == second );
    }

    private static void UndoRestoresChapter( StudioWindow studio, string expected )
    {
        Execute( studio, "undo" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == expected );
    }

    /// <summary>Two navigation books with second.xhtml active in Code on both sides, synchronizing the books in <paramref name="mode"/>.</summary>
    private StudioWindow OpenSecondChapterCode( string mode )
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
        Execute( studio, "view-code" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "view-code", "sync-books", mode );
        return studio;
    }

    /// <summary>The text runs of the Revision's Design paragraphs, in reading order.</summary>
    private static IEnumerable<Run> RevisionDesignRuns( StudioWindow studio ) => studio.Views[ BookSide.Revision ].DesignBlocks
        .OrderBy( entry => entry.Key.Index )
        .Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) )
        .OfType<SelectableTextBlock>()
        .SelectMany( display => display.Inlines!.OfType<Run>() );

    /// <summary>Whether every menu item of a command shows it checked.</summary>
    private static bool MenuChecked( StudioWindow studio, string id ) => studio.Commands[ id ].OfType<MenuItem>().All( item => item.IsChecked );

    /// <summary>Resizes the workspace window and lays out the responsive panels for the new width.</summary>
    private static void ResizeStudio( StudioWindow studio, double width )
    {
        studio.Width = width;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
    }

    private static void ClickAt( Window window, Point point )
    {
        window.MouseDown( point, MouseButton.Left );
        window.MouseUp( point, MouseButton.Left );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Clicks the single button of a command, as a pointer would, and runs the work it queues.</summary>
    private static void ClickCommandButton( StudioWindow studio, string id, StudioRibbonTab? ribbon = null )
    {
        CommandControls<Button>( studio, id, ribbon ).Single().RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
    }

    // Issue #441 (Reading and Annotations ribbons, 199af93d) places panel toggles and display options on the Reading
    // ribbon as well, so a command can own one control per ribbon. Tests written for one ribbon's control name that
    // ribbon here; without a ribbon every control of the command is returned, as before.
    private static IEnumerable<T> CommandControls<T>( StudioWindow studio, string id, StudioRibbonTab? ribbon = null )
        where T : Control
    {
        var controls = studio.Commands[ id ].OfType<T>();
        if ( ribbon is not { } kind )
            return controls;
        var tab = RibbonTab( studio, kind );
        return controls.Where( control => control.GetLogicalAncestors().Contains( tab ) );
    }

    /// <summary>Second chapters in locked synchronization with the Revision Code editor that leads them.</summary>
    private ( StudioWindow Studio, TextEditor Leader ) OpenLockedSecondChapter()
    {
        var studio = OpenSecondChapterCode( "sync-locked" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] );
    }

    /// <summary>Shows a book source in a Code view, focuses its editor and puts the caret a few characters into a text.</summary>
    private static TextEditor PlaceCodeCaret( StudioWindow studio, BookSide side, string path, string text, int into, string view = "view-code" )
    {
        var code = FocusCodeAt( studio, side, path, text, into, view );
        Dispatcher.UIThread.RunJobs();
        return code;
    }

    // Shared by the position status, PDF anchor and split scrolling checks: as PlaceCodeCaret, but the queued UI work is left for the
    // check to run when it chooses, as those checks always did. One owner for the steps, required by the duplicate-code gate
    // (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static TextEditor FocusCodeAt( StudioWindow studio, BookSide side, string path, string text, int into, string view = "view-code" )
    {
        studio.ActivateBookSource( side, path );
        Execute( studio, view );
        var code = studio.Views[ side ].Editors[ path ];
        code.TextArea.Focus();
        code.CaretOffset = code.Text.IndexOf( text, StringComparison.Ordinal ) + into;
        return code;
    }

    /// <summary>The menu items of a command in every menu that offers it, such as the ribbon and divider synchronization menus.</summary>
    private static MenuItem[] CommandMenuItems( StudioWindow studio, string id ) =>
        studio.Commands[ id ].OfType<MenuItem>().ToArray() is { Length: > 0 } items ? items : throw new InvalidOperationException( "No menu offers " + id );

    /// <summary>Turns the wheel over the middle of a pane's viewport, as a reader does when starting to scroll it.</summary>
    private static void WheelOver( StudioWindow studio, ScrollViewer scroll ) =>
        studio.MouseWheel( scroll.TranslatePoint( new Point( scroll.Bounds.Width / 2, scroll.Bounds.Height / 2 ), studio )!.Value,
            new Vector( 0, - 1 ) );

    /// <summary>Lays out pending viewport changes, publishes their readings and waits for the synchronization they start.</summary>
    private static void SettleSynchronization( StudioWindow studio )
    {
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
    }

    /// <summary>Selects text of the Design paragraph with <paramref name="id"/> in its display.</summary>
    private static EditableDesignParagraph SelectDesignText( StudioWindow studio, string id, int start, int end )
    {
        var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation location && location.ElementId == id ).Value;
        paragraph.Display.Focus();
        paragraph.Display.SelectionStart = start;
        paragraph.Display.SelectionEnd = end;
        Dispatcher.UIThread.RunJobs();
        return paragraph;
    }

    /// <summary>Switches to Code and focuses the Revision editor of <paramref name="path"/>.</summary>
    private static TextEditor FocusRevisionCode( StudioWindow studio, string path = "book.xhtml" )
    {
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        editor.TextArea.Focus();
        return editor;
    }

    /// <summary>
    /// Switches to Code and returns the Revision editor of the book source with its buffer. A step shared by checks of many
    /// requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private static ( TextEditor Code, SourceBuffer Buffer ) ShowRevisionCode( StudioWindow studio )
    {
        Execute( studio, "view-code" );
        return ( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ], studio.Session.Open( BookSide.Revision, "book.xhtml" ) );
    }

    /// <summary>
    /// Selects the first occurrence of a text in Code from its end back to its start, where the caret stays, and returns that
    /// start. A step shared by checks of several requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private static int SelectBackward( TextEditor editor, string text )
    {
        var start = editor.Text.IndexOf( text, StringComparison.Ordinal );
        editor.TextArea.Selection = Selection.Create( editor.TextArea, start + text.Length, start );
        editor.CaretOffset = start;
        return start;
    }

    /// <summary>Loads a book as the Revision, then shows its book source in Code as <see cref="ShowRevisionCode( StudioWindow )"/> does.</summary>
    private static ( TextEditor Code, SourceBuffer Buffer ) ShowRevisionCode( StudioWindow studio, Book revision )
    {
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return ShowRevisionCode( studio );
    }

    // Shared by the comparison option and Compare/Edit tab tests: one owner for selecting a range in the Revision editor
    // of a resource and then focusing it, required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static void SelectRevisionCode( StudioWindow studio, string path, int start, int length )
    {
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        editor.Select( start, length );
        editor.TextArea.Focus();
    }

    // Shared by the view continuity and DOM structure tests: one owner for opening the navigation book as the
    // revision with one of its resources active in the given view. Same gate and owner request as above.
    private StudioWindow OpenNavigationRevisionAt( string path, string viewCommand )
    {
        var studio = OpenRevision( NavigationBook() );
        studio.ActivateBookSource( BookSide.Revision, path );
        Execute( studio, viewCommand );
        return studio;
    }

    // Shared by the linked selection checks: the navigation book's second document in split view, with its Code editor. One owner
    // for the opening, required by the duplicate-code gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead of
    // extending the test clone list.
    private ( StudioWindow Studio, TextEditor Code ) OpenNavigationSplitCode()
    {
        var studio = OpenNavigationRevisionAt( "second.xhtml", "view-split" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] );
    }

    // Shared by the position status and split scrolling checks: the navigation book with the current HTML document chosen and the
    // Code caret before its first numbered paragraph, queued UI work left for the check to run. Same gate and owner request as above.
    private ( StudioWindow Studio, TextEditor Code ) OpenNavigationHtmlAtFirstParagraph( string view = "view-code" )
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html" );
        return ( studio, FocusCodeAt( studio, BookSide.Revision, "second.xhtml", "Paragraph 1:", 0, view ) );
    }

    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> OriginalBytes ) OpenNavigationBooks( string? screen = null )
    {
        var original = NavigationBook();
        var bytes = Snapshot( original );
        return ( OpenBooks( original, NavigationBook(), screen ), original, bytes );
    }

    // Opens the revision source and extends its draft, the usual way a check leaves unsaved work behind.
    private static SourceBuffer AppendToDraft( StudioWindow studio, string path, string suffix )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        studio.Session.UpdateDraft( buffer, buffer.Draft + suffix );
        return buffer;
    }

    // Opens the revision source and replaces its whole draft, usually with text that does not parse. Shared by the find, history
    // and synchronization checks; same duplicate-code gate and owner request as the helpers before OpenRevision.
    private static SourceBuffer WriteDraft( StudioWindow studio, string path, string draft )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        studio.Session.UpdateDraft( buffer, draft );
        return buffer;
    }

    private static ( SourceBuffer Buffer, string Draft ) ArrangeCodeDraft( StudioWindow studio,
        string path, string suffix, int? selectionStart = null, int selectionLength = 0 )
    {
        var buffer = AppendToDraft( studio, path, suffix );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        if ( selectionStart is { } start )
        {
            editor.Select( start, selectionLength );
        }

        return ( buffer, buffer.Draft );
    }

    private static void PlaceLinkBookCaret( StudioWindow studio, string mode, int offset )
    {
        Execute( studio, mode );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            PlaceCaretInText( code, "Alpha", offset );
        }
        else
        {
            var paragraph = RevisionDesignParagraph( studio, "a" );
            paragraph.OpenEditor( offset, offset );
        }
    }

    private static void RewriteProjectJson( string path, Action<JsonNode> edit )
    {
        using var zip = ZipFile.Open( path, ZipArchiveMode.Update );
        var entry = zip.GetEntry( "project.json" )!;
        JsonNode node;
        using ( var input = entry.Open() )
        {
            node = JsonNode.Parse( input )!;
        }

        edit( node );
        entry.Delete();
        using var output = zip.CreateEntry( "project.json" ).Open();
        output.Write( Encoding.UTF8.GetBytes( node.ToJsonString() ) );
    }

    private static EditableDesignParagraph DesignParagraphWithId( StudioWindow studio, string id ) =>
        studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>().Single( item => item.Tag is DocumentLocation location && location.ElementId == id );

    /// <summary>
    /// Saves the workspace as it is rendered now, without a layout pass of its own, when a capture directory is
    /// configured; otherwise does nothing. The checks that follow see the window exactly as without the capture.
    /// </summary>
    private static void SaveCapture( StudioWindow studio, string file )
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
            return;
        Directory.CreateDirectory( captures );
        studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, file ), PngBitmapEncoderOptions.Default );
    }

    /// <summary>Saves the workspace after a layout pass when a capture directory is configured; otherwise does nothing.</summary>
    private static void SaveLaidOutCapture( StudioWindow studio, string file ) => SaveCapture( ( Window ) studio, file );

    /// <summary>Saves the window after a layout pass when a capture directory is configured; otherwise does nothing.</summary>
    private static void SaveCapture( Window window, string file )
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
            return;
        Directory.CreateDirectory( captures );
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        frame?.Save( Path.Combine( captures, file ), PngBitmapEncoderOptions.Default );
    }

    /// <summary>The shared dialog shell's action row and its buttons in reading order.</summary>
    private static ( StackPanel Row, Button[] Buttons ) ShellActions( Window dialog )
    {
        var actions = dialog.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-dialog-shell-actions" ) );
        return ( actions, [ .. actions.Children.OfType<Button>() ] );
    }
}
