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

public abstract partial class GuiSuite
{
    /// <summary>A studio with only the navigation book loaded as the revision.</summary>
    private protected StudioWindow OpenNavigationRevision()
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        return studio;
    }

    // Shared by the workspace and Validation ribbon tests and SelectRibbonPage: one owner for finding a ribbon page by
    // its kind, required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private protected static TabItem RibbonTab( StudioWindow studio, StudioRibbonTab kind ) => studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, kind ) );

    private protected static TabItem SelectRibbonPage( StudioWindow studio, StudioRibbonTab kind )
    {
        var tab = RibbonTab( studio, kind );
        studio.Ribbon.SelectedItem = tab;
        studio.UpdateLayout();
        return tab;
    }

    /// <summary>The active pane's own Code, Split or Design toggle; the status bar no longer repeats them.</summary>
    private protected static Button StatusViewButton( StudioWindow studio, string id )
    {
        var view = id switch
        {
            "view-code" => EditorView.Code,
            "view-split" => EditorView.Split,
            _ => EditorView.Design
        };
        return studio.GetVisualDescendants().OfType<ToggleButton>().Single( button => button.Name == $"Studio{studio.State.ActiveSide}Mode{view}" );
    }

    private protected static Control OpenRibbonGroup( TabItem tab, string caption )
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
    private protected static Button StyleGalleryCard( StudioWindow studio, string styleId ) =>
        studio.Commands[ "select-style:" + styleId ]
            .OfType<Button>()
            .Single( ( ( Control ) Find<ContentControl>( studio, "StudioStyleGallery" ).Content! ).GetLogicalDescendants().Contains );

    /// <summary>The navigation book as the revision with both chapters open as document tabs and the second one active.</summary>
    private protected StudioWindow OpenTwoDocumentTabs()
    {
        var studio = OpenNavigationRevision();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "current-html" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Settle( studio );
        return studio;
    }

    /// <summary>Whether the revision still has the bytes of the snapshot and no document has a draft.</summary>
    private protected static bool BookUntouched( StudioWindow studio, Dictionary<string, byte[]> revision ) =>
        Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified );

    /// <summary>Whether navigation left the first document's draft and the revision's bytes as they were.</summary>
    private protected static bool DraftAndBookKept( StudioWindow studio, string draft, Dictionary<string, byte[]> revision ) =>
        studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && Preserved( studio.Session.Project.After!, revision );

    /// <summary>The active document and the element its reading position names.</summary>
    private protected static ( string? Path, string? Id ) ReadingElement( StudioWindow studio ) =>
        ( studio.State.ActivePath, studio.State.ActivePath is { } path ? studio.State.ViewFor( BookSide.Revision, path ).Position?.ElementId : null );

    /// <summary>
    /// Runs a navigation command and checks the element it is at and the status it reports: the start of the status
    /// after a move, the whole status when the command has nowhere to go.
    /// </summary>
    private protected static void NavigateTo( StudioWindow studio, string command, string path, string id, string status, bool stays = false )
    {
        Execute( studio, command );
        var reported = studio.GlobalStatus.Text ?? "";
        Assert.True( ReadingElement( studio ) == ( path, id ) && ( stays ? reported == status : reported.StartsWith( status, StringComparison.Ordinal ) ),
            $"{command} is at {ReadingElement( studio )} with \"{reported}\" instead of {id} with \"{status}\"" );
    }

    /// <summary>Asks for a source page and cancels the choice; returns what the reader could choose from, or null when nothing was asked.</summary>
    private protected static SourcePageRequest? CancelSourcePageChoice( StudioWindow studio )
    {
        SourcePageRequest? asked = null;
        studio.DialogAnswers.SourcePage = request =>
        {
            asked = request;
            return Task.FromResult<int?>( null );
        };
        Execute( studio, "source-page-go" );
        return asked;
    }

    /// <summary>Opens the book for editing with a draft typed before a marker of its first document, and the book's bytes at that moment.</summary>
    private protected ( StudioWindow Studio, string Draft, Dictionary<string, byte[]> Baseline ) OpenWithDraft( Book book, string marker, string typed )
    {
        var studio = OpenRevision( book );
        var draft = DraftBefore( studio, marker, typed );
        return ( studio, draft, Snapshot( studio.Session.Project.After! ) );
    }

    /// <summary>Types into the revision's first document in Code before a marker and returns the resulting draft.</summary>
    private protected static string DraftBefore( StudioWindow studio, string marker, string typed )
    {
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 0 );
        code.Document.Insert( code.CaretOffset, typed );
        Dispatcher.UIThread.RunJobs();
        return studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
    }

    /// <summary>Opens the expanded style gallery of Home's Active style group and returns the group, the gallery and its panel.</summary>
    private protected static ( Control Group, Flyout Gallery, Control Panel ) ExpandHomeStyleGallery( StudioWindow studio )
    {
        var group = OpenRibbonGroup( SelectRibbonPage( studio, StudioRibbonTab.Format ), EditWorkspaceText.RibbonActiveStyle );
        studio.UpdateLayout();
        var expand = group.GetVisualDescendants().OfType<Button>().Single( button => button.Tag is Flyout );
        var gallery = ( Flyout ) expand.Tag!;
        expand.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        return ( group, gallery, ( Control ) gallery.Content! );
    }

    private protected static void ClickStyleGalleryCard( StudioWindow studio, string styleId )
    {
        StyleGalleryCard( studio, styleId ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
    }

    private protected StudioWindow OpenBooks( Book original, Book revision, string? screen = null )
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
    private protected static readonly BookViewScope[] BothViewScopes = [ BookViewScope.CurrentHtml, BookViewScope.EntireEpub ];

    private protected static readonly DocumentFlow[] BothDocumentFlows = [ DocumentFlow.Pages, DocumentFlow.Continuous ];

    /// <summary>The Edit workspace with the navigation book as the revision; the book is returned for inspection.</summary>
    private protected ( StudioWindow Studio, Book Book ) OpenEditNavigationRevision()
    {
        var studio = OpenStudio( "edit" );
        var book = NavigationBook();
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        return ( studio, book );
    }

    /// <summary>The navigation book as the revision in the given view, with the Code editor of one of its documents.</summary>
    private protected ( StudioWindow Studio, TextEditor Code ) OpenNavigationRevisionView( string view, string path = "book.xhtml" )
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, view );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ path ] );
    }

    /// <summary>Whether every control bound to a command is disabled, enabled, or carries this accessible name.</summary>
    private protected static bool CommandControlsDisabled( StudioWindow studio, string id ) => studio.Commands[ id ].All( c => !c.IsEnabled );

    private protected static bool CommandControlsEnabled( StudioWindow studio, string id ) => studio.Commands[ id ].All( c => c.IsEnabled );

    /// <summary>
    /// The link book as the only book, the protected Original; the book and its bytes are returned. A step shared by the
    /// content command checks (#675 test duplication); each check states its own provenance.
    /// </summary>
    private protected ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> Baseline ) OpenLinkOriginal( string screen = "compare" )
    {
        var studio = OpenStudio( screen );
        var ( original, baseline ) = LoadSnapshot( studio, BookSide.Original, LinkBook() );
        return ( studio, original, baseline );
    }

    /// <summary>Places an empty selection a number of characters into the first occurrence of a text and focuses the editor.</summary>
    private protected static void PlaceCaretInText( TextEditor code, string text, int into )
    {
        code.Select( code.Text.IndexOf( text, StringComparison.Ordinal ) + into, 0 );
        code.TextArea.Focus();
    }

    /// <summary>The editable Design paragraph the revision view keeps for an element.</summary>
    private protected static EditableDesignParagraph RevisionDesignParagraph( StudioWindow studio, string elementId ) =>
        ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: var id } && id == elementId ).Value;

    /// <summary>Loads the sample scan under a name with the test page renderer.</summary>
    private protected static void LoadSampleScan( StudioWindow studio, string name )
    {
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), name ) );
    }

    /// <summary>The link book as the revision in Code, with the buffer of its document.</summary>
    private protected ( StudioWindow Studio, SourceBuffer Buffer ) OpenLinkBookCodeBuffer()
    {
        var studio = OpenRevision( LinkBook() );
        Execute( studio, "view-code" );
        return ( studio, studio.Session.Open( BookSide.Revision, "book.xhtml" ) );
    }

    /// <summary>The link book as the revision in Code, with the Code editor of its document.</summary>
    private protected ( StudioWindow Studio, TextEditor Code ) OpenLinkBookCode()
    {
        var studio = OpenRevision( LinkBook() );
        Execute( studio, "view-code" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>The two fixed appearances every themed check renders.</summary>
    private protected static readonly AppearancePreference[] LightAndDarkThemes = [ AppearancePreference.Light, AppearancePreference.Dark ];

    /// <summary>Whether the one command found by this name is refused with a reason.</summary>
    private protected static bool CommandIsDisabled( StudioWindow studio, string name ) => studio.SearchCommandsFor( name ).Single().DisabledReason is not null;

    /// <summary>The grid that holds the linked Code and Design panes of Split.</summary>
    private protected static Grid LinkedSplit( StudioWindow studio ) => studio.EditorHost.GetVisualDescendants()
        .OfType<Grid>()
        .Single( g => g.Classes.Contains( "studio-linked-split" ) );

    /// <summary>Chooses the review filter by its position and lets the list follow.</summary>
    private protected static void SelectReviewFilter( StudioWindow studio, int index )
    {
        Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = index;
        Dispatcher.UIThread.RunJobs();
    }

    private protected StudioWindow OpenRevision( Book revision )
    {
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return studio;
    }

    /// <summary>The sample revision open in Code, with the editor of its book.xhtml.</summary>
    private protected ( StudioWindow Studio, TextEditor Editor ) OpenSampleRevisionCode()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>Runs Undo, checks that the Revision's book.xhtml is <paramref name="before"/> again and closes the session.</summary>
    private protected static void UndoRestoresBook( StudioWindow studio, string before, string message )
    {
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == before, message );
        studio.CloseTestSession();
    }

    /// <summary>The sample revision with its book.xhtml replaced by <paramref name="source"/>, open in Edit.</summary>
    private protected StudioWindow OpenRevisionSource( string source )
    {
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return OpenRevision( book );
    }

    private protected StudioWindow OpenTwoChapterRevision( string first, string second )
    {
        var book = LinkBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", first ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", second ) );
        return OpenRevision( book );
    }

    private protected static void CheckTwoChapterSources( StudioWindow studio, string first, string second )
    {
        var book = studio.Session.Project.After!;
        Assert.True( book.GetDocumentSource( "book.xhtml" ) == first );
        Assert.True( book.GetDocumentSource( "second.xhtml" ) == second );
    }

    private protected static void UndoRestoresChapter( StudioWindow studio, string expected )
    {
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == expected );
    }

    /// <summary>Two navigation books with second.xhtml active in Code on both sides, synchronizing the books in <paramref name="mode"/>.</summary>
    private protected StudioWindow OpenSecondChapterCode( string mode )
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
        Execute( studio, "view-code" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "view-code", "sync-books", mode );
        return studio;
    }

    /// <summary>The text runs of the Revision's Design paragraphs, in reading order.</summary>
    private protected static IEnumerable<Run> RevisionDesignRuns( StudioWindow studio ) => studio.Views[ BookSide.Revision ].DesignBlocks
        .OrderBy( entry => entry.Key.Index )
        .Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) )
        .OfType<SelectableTextBlock>()
        .SelectMany( display => display.Inlines!.OfType<Run>() );

    /// <summary>Whether every menu item of a command shows it checked.</summary>
    private protected static bool MenuChecked( StudioWindow studio, string id ) => studio.Commands[ id ].OfType<MenuItem>().All( item => item.IsChecked );

    /// <summary>Resizes the workspace window and lays out the responsive panels for the new width.</summary>
    private protected static void ResizeStudio( StudioWindow studio, double width )
    {
        studio.Width = width;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
    }

    /// <summary>Clicks a point of a window, or of the popup that stands in front of it.</summary>
    private protected static void ClickAt( TopLevel owner, Point point )
    {
        owner.MouseDown( point, MouseButton.Left );
        owner.MouseUp( point, MouseButton.Left );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Double-clicks a point, then runs the queued work once. The platform counts two presses as a double click only within a short time, so on a
    /// slow machine another press follows until it has counted one (#440, #675).
    /// </summary>
    private protected static void DoubleClickAt( Window window, Point point )
    {
        const int mostPresses = 12;
        var counted = 0;
        window.AddHandler( InputElement.PointerPressedEvent, Count, RoutingStrategies.Tunnel );
        for ( var press = 0; press < mostPresses && counted < 2; press ++ )
        {
            window.MouseDown( point, MouseButton.Left );
            window.MouseUp( point, MouseButton.Left );
        }

        window.RemoveHandler( InputElement.PointerPressedEvent, Count );
        Dispatcher.UIThread.RunJobs();
        Assert.True( counted == 2, "The machine was too slow for a double click" );
        return;

        void Count( object? sender, PointerPressedEventArgs args ) => counted = args.ClickCount;
    }

    /// <summary>Clicks the single button of a command, as a pointer would, and runs the work it queues.</summary>
    private protected static void ClickCommandButton( StudioWindow studio, string id, StudioRibbonTab? ribbon = null )
    {
        CommandControls<Button>( studio, id, ribbon ).Single().RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
    }

    // Issue #441 (Reading and Annotations ribbons, 199af93d) places panel toggles and display options on the Reading
    // ribbon as well, so a command can own one control per ribbon. Tests written for one ribbon's control name that
    // ribbon here; without a ribbon every control of the command is returned, as before. A tab that has not been opened keeps
    // its groups outside the window (#708), so they are asked for in place of the tab.
    private protected static IEnumerable<T> CommandControls<T>( StudioWindow studio, string id, StudioRibbonTab? ribbon = null )
        where T : Control
    {
        var controls = studio.Commands[ id ].OfType<T>();
        if ( ribbon is not { } kind )
            return controls;
        var groups = ( ( RibbonStrip ) RibbonTab( studio, kind ).Content! ).Groups;
        return controls.Where( control => control.GetLogicalAncestors().OfType<RibbonGroup>().Any( groups.Contains ) );
    }

    /// <summary>Shows a book source in a Code view, focuses its editor and puts the caret a few characters into a text.</summary>
    private protected static TextEditor PlaceCodeCaret( StudioWindow studio, BookSide side, string path, string text, int into, string view = "view-code" )
    {
        var code = FocusCodeAt( studio, side, path, text, into, view );
        Dispatcher.UIThread.RunJobs();
        return code;
    }

    // Shared by the position status, PDF anchor and split scrolling checks: as PlaceCodeCaret, but the queued UI work is left for the
    // check to run when it chooses, as those checks always did. One owner for the steps, required by the duplicate-code gate
    // (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private protected static TextEditor FocusCodeAt( StudioWindow studio, BookSide side, string path, string text, int into, string view = "view-code" )
    {
        studio.ActivateBookSource( side, path );
        Execute( studio, view );
        var code = studio.Views[ side ].Editors[ path ];
        code.TextArea.Focus();
        code.CaretOffset = code.Text.IndexOf( text, StringComparison.Ordinal ) + into;
        return code;
    }

    /// <summary>The menu items of a command in every menu that offers it, such as the ribbon and divider synchronization menus.</summary>
    private protected static MenuItem[] CommandMenuItems( StudioWindow studio, string id ) =>
        studio.Commands[ id ].OfType<MenuItem>().ToArray() is { Length: > 0 } items ? items : throw new InvalidOperationException( "No menu offers " + id );

    /// <summary>Lays out pending viewport changes, publishes their readings and waits for the synchronization they start.</summary>
    private protected static void SettleSynchronization( StudioWindow studio )
    {
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
    }

    /// <summary>Selects text of the Design paragraph with <paramref name="id"/> in its display.</summary>
    private protected static EditableDesignParagraph SelectDesignText( StudioWindow studio, string id, int start, int end )
    {
        var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation location && location.ElementId == id ).Value;
        paragraph.Display.Focus();
        paragraph.Display.SelectionStart = start;
        paragraph.Display.SelectionEnd = end;
        Dispatcher.UIThread.RunJobs();
        return paragraph;
    }

    private protected static void DragDesignText( StudioWindow studio, SelectableTextBlock first, string firstMarker, SelectableTextBlock last, string lastMarker )
    {
        var from = DesignTextPoint( studio, first, firstMarker );
        var to = DesignTextPoint( studio, last, lastMarker );
        studio.MouseDown( from, MouseButton.Left );
        studio.MouseMove( to, RawInputModifiers.LeftMouseButton );
        studio.MouseUp( to, MouseButton.Left );
    }

    private protected static void ClickDesignText( StudioWindow studio, SelectableTextBlock display, string marker )
    {
        var pointer = DesignTextPoint( studio, display, marker );
        studio.MouseDown( pointer, MouseButton.Left );
        studio.MouseUp( pointer, MouseButton.Left );
    }

    private protected static Point DesignTextPoint( StudioWindow studio, SelectableTextBlock display, string marker )
    {
        display.BringIntoView();
        studio.UpdateLayout();
        var offset = RenderedParagraphText( display ).IndexOf( marker, StringComparison.Ordinal );
        var caret = display.TextLayout.HitTestTextPosition( offset );
        return display.TranslatePoint( new Point( caret.X + display.Padding.Left + 0.1, caret.Y + display.Padding.Top + caret.Height / 2 ), studio )!.Value;
    }

    private protected static string RenderedParagraphText( SelectableTextBlock display ) =>
        display.Inlines?.Text ?? throw new InvalidOperationException( "The Design paragraph has no rendered text" );

    /// <summary>Switches to Code and focuses the Revision editor of <paramref name="path"/>.</summary>
    private protected static TextEditor FocusRevisionCode( StudioWindow studio, string path = "book.xhtml" )
    {
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        editor.TextArea.Focus();
        return editor;
    }

    /// <summary>Activates a source of one side in Code and returns its editor.</summary>
    private protected static TextEditor OpenInCode( StudioWindow studio, BookSide side, string path )
    {
        studio.ActivateBookSource( side, path );
        Execute( studio, "view-code" );
        return studio.Views[ side ].Editors[ path ];
    }

    /// <summary>
    /// Switches to Code and returns the Revision editor of the book source with its buffer. A step shared by checks of many
    /// requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private protected static ( TextEditor Code, SourceBuffer Buffer ) ShowRevisionCode( StudioWindow studio )
    {
        Execute( studio, "view-code" );
        return ( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ], studio.Session.Open( BookSide.Revision, "book.xhtml" ) );
    }

    /// <summary>
    /// Selects the first occurrence of a text in Code from its end back to its start, where the caret stays, and returns that
    /// start. A step shared by checks of several requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private protected static int SelectBackward( TextEditor editor, string text )
    {
        var start = editor.Text.IndexOf( text, StringComparison.Ordinal );
        editor.TextArea.Selection = Selection.Create( editor.TextArea, start + text.Length, start );
        editor.CaretOffset = start;
        return start;
    }

    /// <summary>Loads a book as the Revision, then shows its book source in Code as <see cref="ShowRevisionCode( StudioWindow )"/> does.</summary>
    private protected static ( TextEditor Code, SourceBuffer Buffer ) ShowRevisionCode( StudioWindow studio, Book revision )
    {
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return ShowRevisionCode( studio );
    }

    // Shared by the comparison option and Compare/Edit tab tests: one owner for selecting a range in the Revision editor
    // of a resource and then focusing it, required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private protected static void SelectRevisionCode( StudioWindow studio, string path, int start, int length )
    {
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        editor.Select( start, length );
        editor.TextArea.Focus();
    }

    // Shared by the view continuity and DOM structure tests: one owner for opening the navigation book as the
    // revision with one of its resources active in the given view. Same gate and owner request as above.
    private protected StudioWindow OpenNavigationRevisionAt( string path, string viewCommand )
    {
        var studio = OpenRevision( NavigationBook() );
        studio.ActivateBookSource( BookSide.Revision, path );
        Execute( studio, viewCommand );
        return studio;
    }

    private protected ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> OriginalBytes ) OpenNavigationBooks( string? screen = null )
    {
        var original = NavigationBook();
        var bytes = Snapshot( original );
        return ( OpenBooks( original, NavigationBook(), screen ), original, bytes );
    }

    // Opens the revision source and extends its draft, the usual way a check leaves unsaved work behind.
    private protected static SourceBuffer AppendToDraft( StudioWindow studio, string path, string suffix )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        studio.Session.UpdateDraft( buffer, buffer.Draft + suffix );
        return buffer;
    }

    /// <summary>A navigation book in which one document consists of many numbered lines after <paramref name="start"/>.</summary>
    private protected ( Book Book, string Source ) LongSourceBook( string path, string start, int lines, Func<int, string> line )
    {
        var book = NavigationBook();
        var source = "<html xmlns='http://www.w3.org/1999/xhtml'>" + start + "<body>\n" + string.Join( "\n", Enumerable.Range( 1, lines ).Select( line ) ) + "\n</body></html>";
        Pump( book.ReplaceDocumentSourceAsync( path, source ) );
        return ( book, source );
    }

    /// <summary>Breaks the draft of the Revision's book.xhtml and returns it with the valid source it had.</summary>
    private protected static ( SourceBuffer Buffer, string Valid ) BreakBookDraft( StudioWindow studio )
    {
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var valid = buffer.Draft;
        studio.Session.UpdateDraft( buffer, "<html><broken>" );
        return ( buffer, valid );
    }

    /// <summary>Selects a paragraph of the Revision's book.xhtml, lets the Inspector follow and returns the chapter's draft.</summary>
    private protected static SourceBuffer SelectBookParagraph( StudioWindow studio, int index )
    {
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, index );
        Dispatcher.UIThread.RunJobs();
        return buffer;
    }

    /// <summary>Whether the Code editor of a source shows its draft.</summary>
    private protected static bool CodeShowsDraft( StudioWindow studio, SourceBuffer buffer ) => studio.Views[ buffer.Side ].Editors[ buffer.Path ].Text == buffer.Draft;

    /// <summary>What the Paragraph Inspector shows for one property of the selection, for example its Alignment.</summary>
    private protected static string? ParagraphValue( StudioWindow studio, string name ) => Find<TextBlock>( studio, "StudioParagraph" + name ).Text;

    // Opens the revision source and replaces its whole draft, usually with text that does not parse. Shared by the find, history
    // and synchronization checks; same duplicate-code gate and owner request as the helpers before OpenRevision.
    private protected static SourceBuffer WriteDraft( StudioWindow studio, string path, string draft )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        studio.Session.UpdateDraft( buffer, draft );
        return buffer;
    }

    private protected static ( SourceBuffer Buffer, string Draft ) ArrangeCodeDraft( StudioWindow studio,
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

    private protected static void RewriteProjectJson( string path, Action<JsonNode> edit )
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

    private protected static EditableDesignParagraph DesignParagraphWithId( StudioWindow studio, string id ) =>
        studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>().Single( item => item.Tag is DocumentLocation location && location.ElementId == id );

    /// <summary>
    /// Saves the workspace as it is rendered now, without a layout pass of its own, when a capture directory is
    /// configured; otherwise does nothing. The checks that follow see the window exactly as without the capture.
    /// </summary>
    private protected static void SaveCapture( StudioWindow studio, string file )
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
            return;
        Directory.CreateDirectory( captures );
        studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, file ), PngBitmapEncoderOptions.Default );
    }

    /// <summary>Saves the workspace after a layout pass when a capture directory is configured; otherwise does nothing.</summary>
    private protected static void SaveLaidOutCapture( StudioWindow studio, string file ) => SaveCapture( ( Window ) studio, file );

    /// <summary>Saves the window after a layout pass when a capture directory is configured; otherwise does nothing.</summary>
    private protected static void SaveCapture( Window window, string file )
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
            return;
        Directory.CreateDirectory( captures );
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        frame?.Save( Path.Combine( captures, file ), PngBitmapEncoderOptions.Default );
    }

    /// <summary>The shared dialog shell's action row and its buttons in reading order.</summary>
    private protected static ( Panel Row, Button[] Buttons ) ShellActions( Window dialog )
    {
        var actions = dialog.GetVisualDescendants().OfType<WrapPanel>().Single( panel => panel.Classes.Contains( "studio-dialog-shell-actions" ) );
        return ( actions, [ .. actions.Children.OfType<Button>() ] );
    }
}
