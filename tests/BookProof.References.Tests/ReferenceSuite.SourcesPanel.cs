using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// Issue #467 ("catalog/search, item details, used sources and linked document locations, notes/index/bibliography, current caret and
// existing citation actions"; "Test local provider/import and offline states, multiple locators, citation editing/Undo/export"). The
// Sources pane took the place of the modal dialog of 8c60a4f4. Its checks run without the application and with the commands of the
// module; the GUI suite shows the pane in the workspace.
public sealed partial class ReferenceSuite
{
    /// <summary>The workspace of the pane. It runs the commands of the module for the IDs the pane starts, as the window's router does.</summary>
    private sealed class SourcesHost : ISourcesHost
    {
        private readonly CommandWorkspace _workspace;
        private readonly Dictionary<string, ( Func<string, Task> Run, Func<string?> Unavailable )> Commands = new( StringComparer.Ordinal );

        internal SourcesHost( CommandWorkspace workspace, ScriptedDialogs dialogs )
        {
            _workspace = workspace;
            CitationCommands<object> citations = new( workspace, dialogs, new( new LocalStore() ) );
            ReferenceNavigationCommands<object> places = new( workspace, dialogs, new( workspace ) );
            new ReferenceCommandBindings( () => workspace.Session, () => EditorError, () => null, () => false, false, key => key ).RegisterPlaces(
                ( prefix, action, unavailable ) => Commands.Add( prefix, ( action, unavailable ) ),
                new( places.OpenPlaceAsync, citations.AddAsync, citations.EditAsync, citations.UnlinkAsync ) );
        }

        internal string? EditorError { get; set; }

        internal Func<CancellationToken, Task> Pause { get; set; } = _ => Task.CompletedTask;

        public EditingSession Session => _workspace.Session;

        public EventWork Events => _workspace.Events;

        public CitationSourceRange? Selection( bool editable ) => _workspace.Selection( editable );

        public Task WaitForPauseAsync( CancellationToken cancellation ) => Pause( cancellation );

        public bool Available( string command ) => Command( command ).Unavailable() is null;

        public void StartCommand( string id ) => Events.Start( () => Command( id ).Run( id ) );

        private ( Func<string, Task> Run, Func<string?> Unavailable ) Command( string id ) => Commands[ id[ .. ( id.IndexOf( ':', StringComparison.Ordinal ) + 1 ) ] ];
    }

    /// <summary>The pane in a window over a project, refreshed as the window refreshes it after every change.</summary>
    private sealed class SourcesCase : IDisposable
    {
        private static readonly string[] Commands = [ "Cite", "GoTo", "Edit", "Unlink", "GoToBibliography" ];

        internal SourcesCase( EditingSession session )
        {
            Application.Current!.Styles.Add( new ReferencesModule().CreateStyles() );
            Workspace = new( session );
            Dialogs = new( shown => Answer( shown ) );
            Host = new( Workspace, Dialogs );
            NameScope names = new();
            Pane = new( Host, names );
            Window = new( Pane.Content, names, "StudioSources", SettleAsync );
            Workspace.ContentChanged = Pane.Refresh;
        }

        internal CommandWorkspace Workspace { get; }

        internal ScriptedDialogs Dialogs { get; }

        internal SourcesHost Host { get; }

        internal SourcesPanel Pane { get; }

        internal PaneWindow Window { get; }

        internal Func<object, object?> Answer { get; set; } = _ => null;

        internal string[] Records => Window.Rows( "Records" );

        internal string[] Places => Window.Rows( "Places" );

        internal string? Chosen => Window.Chosen( "Records" );

        internal string? ChosenPlace => Window.Chosen( "Places" );

        /// <summary>The commands that are offered for what is chosen.</summary>
        internal string Offered => string.Join( " ", Commands.Where( Window.Enabled ) );

        internal Task RefreshAsync()
        {
            Pane.Refresh();
            return SettleAsync();
        }

        /// <summary>Puts the caret after the first letter of a text of a chapter and lets the pane follow it.</summary>
        internal Task PlaceCaretAsync( string path, string text )
        {
            Workspace.Select( path, 0, 0 ).Select( text );
            return RefreshAsync();
        }

        private async Task SettleAsync() => await Workspace.Events.WhenIdle();

        public void Dispose()
        {
            Window.Dispose();
            Pane.Dispose();
        }
    }

    private static string SourceRow( BibliographicItem item, int uses ) => ControlsText.Format( ControlsText.TwoPartDetail,
        CitationRecordText.Describe( item ),
        uses == 0 ? ReferenceUiText.ReferenceUsageNotCited : ReferenceUiText.Format( ReferenceUiText.ReferenceUsageCitations, uses ) );

    private static string PlaceRow( int order, string path, string text, string? page = null )
    {
        var place = ReferenceUiText.Format( ReferenceUiText.ReferenceUsageLocationRow, order, path, text );
        return page is null ? place : ReferenceUiText.Format( ReferenceUiText.ReferenceUsageLocatorRow, place, ReferenceUiText.CitationLocatorPage, page );
    }

    // The records come from the project alone, so they are there offline, and an import, an edited or unlinked citation and Undo show at
    // once. The place that is chosen stays chosen, and the text of the book never changes.
    [ AvaloniaFact( DisplayName = "The Sources pane lists the project's library with its places and follows an import, an edited and an unlinked citation and Undo" ) ]
    public async Task SourcesPaneFollowsTheLibrary()
    {
        var ( session, library ) = await StyledCitationSession();
        var book = session.Project.After;
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        using SourcesCase shown = new( session );
        await shown.RefreshAsync();
        Assert.True( shown.Records is [] && shown.Offered == "" && !shown.Window.Visible( "Filter" ) && shown.Window.Text( "Note" ) == ReferenceUiText.ImportABibliographicLibraryFirst );

        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        await shown.RefreshAsync();
        string[] records = [ SourceRow( library.Items[ 0 ], 2 ), SourceRow( library.Items[ 1 ], 1 ) ];
        string[] places = [ PlaceRow( 1, "a.xhtml", "(Žić 2024)", "12" ), PlaceRow( 3, "b.xhtml", "(Жић 2024)" ) ];
        Assert.Equal( records, shown.Records );
        Assert.Equal( places, shown.Places );
        Assert.Equal( ( records[ 0 ], places[ 0 ] ), ( shown.Chosen, shown.ChosenPlace ) );
        Assert.Equal( ReferenceUiText.Format( ReferenceUiText.ReferenceUsageSummary, 2, 2, 0, 3, 0 ), shown.Window.Text( "Summary" ) );
        Assert.Equal( ReferenceUsageText.Details( library.Items[ 0 ] ), shown.Window.Text( "Details" ) );
        Assert.Equal( "Cite GoTo Edit Unlink", shown.Offered );

        // Opening a place selects its own text; the two places of one record have their own.
        await shown.Window.PressAsync( "GoTo" );
        Assert.Equal( [ "reveal Revision (Žić 2024)", Reported( ReferenceUiText.ReferenceUsageOpened, "a.xhtml" ) ], shown.Workspace.Shown() );
        await shown.Window.ChooseAsync( "Places", "3." );
        await shown.Window.PressAsync( "GoTo" );
        Assert.Equal( [ "reveal Revision (Жић 2024)", Reported( ReferenceUiText.ReferenceUsageOpened, "b.xhtml" ) ], shown.Workspace.Shown() );

        shown.Answer = cited => Assert.IsType<CitationOccurrence>( cited ).Id == library.Occurrences[ 0 ].Id ? new CitationItem[] { new( ZicRecord, "page", "44" ) } : null;
        await shown.Window.PressAsync( "Edit" );
        Assert.Equal( [ "commands", Reported( ReferenceUiText.CitationEdited, "(Жић 2024)", 1 ) ], shown.Workspace.Shown() );
        Assert.Equal( [ places[ 0 ], PlaceRow( 3, "b.xhtml", "(Жић 2024)", "44" ) ], shown.Places );
        Assert.Equal( shown.Places[ 1 ], shown.ChosenPlace );
        await UndoAsync();
        Assert.Equal( places, shown.Places );

        // The place that takes the place of the unlinked one is chosen, so the keyboard stays where it was.
        await shown.Window.ChooseAsync( "Places", "1." );
        await shown.Window.PressAsync( "Unlink" );
        Assert.Equal( [ "commands", Reported( ReferenceUiText.CitationsUnlinked, 1 ) ], shown.Workspace.Shown() );
        Assert.Equal( [ PlaceRow( 2, "b.xhtml", "(Жић 2024)" ) ], shown.Places );
        Assert.Equal( SourceRow( library.Items[ 0 ], 1 ), shown.Chosen );
        Assert.Equal( shown.Places[ 0 ], shown.ChosenPlace );
        await UndoAsync();
        Assert.Equal( ( records[ 0 ], places[ 1 ] ), ( shown.Chosen, shown.ChosenPlace ) );
        Assert.True( ReferenceEquals( session.Project.After, book ) && session.Buffers.All( buffer => !buffer.Modified ) );
        return;

        async Task UndoAsync()
        {
            await UndoAssociationsAsync( session, library );
            await shown.RefreshAsync();
        }
    }

    // "Exact anchor selection and navigation": what a place does not have is not offered. A lost place only gives up its link, a source
    // that is not cited can only be cited, and a refused editor offers no new citation.
    [ AvaloniaFact( DisplayName = "The Sources pane offers only what the chosen place allows, and opens the generated bibliography" ) ]
    public async Task SourcesPaneOffersCommands()
    {
        var ( session, library ) = await StyledCitationSession();
        session.ChangeCitations( library, library with
        {
            Items = library.Items.Add( InsertionRecord( "unused", "Petrović", "2020", "Slova" ) )
        } );
        await RemoveParagraphAsync( session, "a.xhtml", "Drugo (Nikolić 2020)" );
        using SourcesCase shown = new( session );
        await shown.RefreshAsync();
        Assert.Equal( ReferenceUiText.Format( ReferenceUiText.ReferenceUsageSummary, 3, 2, 1, 3, 1 ), shown.Window.Text( "Summary" ) );
        await shown.Window.ChooseAsync( "Records", "Nikolić" );
        Assert.Equal( [ ReferenceUiText.Format( ReferenceUiText.ReferenceUsageLostRow, "a.xhtml", "(Nikolić 2020)", ReferenceUiText.ReferenceUsageMissing ) ], shown.Places );
        Assert.Equal( "Cite Unlink", shown.Offered );

        await shown.Window.ChooseAsync( "Records", "Petrović" );
        Assert.True( shown.Offered == "Cite" && !shown.Window.Visible( "Places" ) && shown.Window.Visible( "NoPlaces" ) );
        shown.Workspace.Select( "a.xhtml", 0, 0 ).Select( "Prvo" );
        await shown.Window.PressAsync( "Cite" );
        Assert.Equal( CslItemData.IdOf( new( "bibtex", "works.bib", "unused" ) ), shown.Dialogs.Preset );
        // The caret is in the paragraph of a citation now, which the pane follows. Without an editor it still opens and changes links.
        shown.Host.EditorError = "no editor";
        await shown.RefreshAsync();
        Assert.Equal( "GoTo Edit Unlink", shown.Offered );

        Assert.Equal( ReferenceUiText.ReferenceUsageNoBibliography, shown.Window.Text( "Bibliography" ) );
        var path = await PlaceSourcesAsync( session );
        await shown.RefreshAsync();
        Assert.True( shown.Offered == "GoTo Edit Unlink GoToBibliography" && shown.Window.Text( "Bibliography" ) == ReferenceUiText.Format( ReferenceUiText.ReferenceUsageBibliographyIn, path ) );
        shown.Workspace.Shown();
        await shown.Window.PressAsync( "GoToBibliography" );
        Assert.Equal( Reported( ReferenceUiText.ReferenceUsageBibliographyOpened, path ), shown.Workspace.Shown()[ ^ 1 ] );
    }

    // "catalog/search": the search reads the records' own fields and leaves the chosen source while it is found.
    [ AvaloniaFact( DisplayName = "The search of the Sources pane narrows the records by their own fields and says when none matches" ) ]
    public async Task SourcesPaneSearch()
    {
        var ( session, library ) = await StyledCitationSession();
        using SourcesCase shown = new( session );

        // The command that shows the pane puts the typing into the search at once, while the library is still read.
        var filter = shown.Window.Find<TextBox>( "Filter" );
        shown.Pane.FocusSearch();
        Assert.True( filter.IsFocused && shown.Records is [], "The search does not take the typing while the library is read" );
        await shown.RefreshAsync();

        // The command also works for a library that was imported while the pane was hidden.
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await shown.RefreshAsync();
        shown.Window.Shown = false;
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.False( filter.IsVisible );
        shown.Window.Shown = true;
        shown.Pane.FocusSearch();
        Assert.True( filter.IsFocused && shown.Records is [], "The search does not take the typing in a library that came while the pane was hidden" );
        await shown.RefreshAsync();
        filter.Text = "TIPO";
        Assert.Equal( [ SourceRow( library.Items[ 1 ], 1 ) ], shown.Records );
        Assert.Equal( ( shown.Records[ 0 ], PlaceRow( 2, "a.xhtml", "(Nikolić 2020)" ) ), ( shown.Chosen, shown.ChosenPlace ) );
        filter.Text = "2020";
        filter.Text = "";
        Assert.True( shown.Records.Length == 2 && shown.Chosen == SourceRow( library.Items[ 1 ], 1 ), "Clearing the search lost the chosen source" );

        filter.Text = "no such source";
        Assert.True( shown.Records is [] && shown.Window.Visible( "NoMatch" ) && !shown.Window.Visible( "Records" ) && shown.Offered == "" );
        filter.Text = "";
        Assert.True( shown.Records.Length == 2 && shown.Offered == "Cite GoTo Edit Unlink" );
    }

    // "current caret": entering a citation in Code or Design chooses its source and its place. The reader's own choice stays while the
    // caret stays, and typing, a draft that is not well-formed yet and a record the search leaves out change nothing.
    [ AvaloniaFact( DisplayName = "The Sources pane chooses the citation the caret enters and keeps the reader's choice while the caret stays there" ) ]
    public async Task SourcesPaneFollowsTheCaret()
    {
        var ( session, library ) = await StyledCitationSession();
        using SourcesCase shown = new( session );
        await shown.RefreshAsync();
        ( string Path, string Text, string Source )[] citations = [
            ( "a.xhtml", "(Nikolić 2020)", SourceRow( library.Items[ 1 ], 1 ) ), ( "b.xhtml", "(Жић 2024)", SourceRow( library.Items[ 0 ], 2 ) )
        ];
        foreach ( var ( index, citation ) in citations.Index() )
        {
            await shown.PlaceCaretAsync( citation.Path, citation.Text );
            Assert.Equal( ( citation.Source, PlaceRow( index + 2, citation.Path, citation.Text ) ), ( shown.Chosen, shown.ChosenPlace ) );
        }

        // A paragraph with one citation stands for it, as it does for the command that edits the citation at the caret.
        await shown.Window.ChooseAsync( "Records", "Nikolić" );
        foreach ( var place in new[] { "Жић 2024)", "Треће" } )
        {
            await shown.PlaceCaretAsync( "b.xhtml", place );
            Assert.Equal( SourceRow( library.Items[ 1 ], 1 ), shown.Chosen );
        }

        // The paragraph that is only a draft yet has no citation, so coming back from it is entering the citation again.
        var ending = session.Open( BookSide.Revision, "b.xhtml" );
        session.UpdateDraft( ending, ending.Draft.Replace( "</body>", "<p>Крај</p></body>", StringComparison.Ordinal ) );
        await shown.PlaceCaretAsync( "b.xhtml", "Крај" );
        Assert.Equal( SourceRow( library.Items[ 1 ], 1 ), shown.Chosen );
        await shown.PlaceCaretAsync( "b.xhtml", "(Жић 2024)" );
        Assert.Equal( SourceRow( library.Items[ 0 ], 2 ), shown.Chosen );

        shown.Window.Find<TextBox>( "Filter" ).Text = "О читању";
        await shown.PlaceCaretAsync( "a.xhtml", "(Nikolić 2020)" );
        Assert.Equal( [ SourceRow( library.Items[ 0 ], 2 ) ], shown.Records );
        shown.Window.Find<TextBox>( "Filter" ).Text = "";

        // The pane states that unapplied edits are not included and follows the caret in the draft.
        Assert.True( shown.Window.Visible( "Drafts" ) );
        session.UpdateDraft( ending, session.Project.After!.GetDocumentSource( "b.xhtml" ) );
        await shown.RefreshAsync();
        Assert.False( shown.Window.Visible( "Drafts" ) );
        var chapter = session.Open( BookSide.Revision, "a.xhtml" );
        session.UpdateDraft( chapter, chapter.Draft.Replace( "Prvo", "Prvo i osnovno", StringComparison.Ordinal ) );
        await shown.Window.ChooseAsync( "Records", "Nikolić" );
        await shown.PlaceCaretAsync( "a.xhtml", "(Žić 2024)" );
        Assert.True( shown.Window.Visible( "Drafts" ) && shown.ChosenPlace == PlaceRow( 1, "a.xhtml", "(Žić 2024)", "12" ), shown.ChosenPlace );
        session.UpdateDraft( chapter, chapter.Draft.Replace( "</p>", "", StringComparison.Ordinal ) );
        await shown.PlaceCaretAsync( "a.xhtml", "(Nikolić 2020)" );
        Assert.True( shown.ChosenPlace == PlaceRow( 1, "a.xhtml", "(Žić 2024)", "12" ) && shown.Workspace.Shown() is [], "A draft that is not well-formed moved the pane or failed" );
    }

    // TD-81 (#634): work for a replaced project ends with it. None of its records may be offered while the next one is read.
    [ AvaloniaFact( DisplayName = "The Sources pane lets go of a replaced project at once and reads the next one" ) ]
    public async Task SourcesPaneLeavesAReplacedProject()
    {
        var ( session, library ) = await StyledCitationSession();
        using SourcesCase shown = new( session );
        await shown.RefreshAsync();
        var replaced = shown.Records;
        Assert.Equal( library.Items.Length, replaced.Length );
        shown.Host.Pause = cancellation => Task.Delay( Timeout.Infinite, cancellation );
        shown.Workspace.Select( "a.xhtml", 0, 0 ).Select( "(Nikolić 2020)" );
        shown.Pane.Refresh();

        var ( next, _, _ ) = await CitationInsertionSession( ( InsertionChapter, InsertionParagraph ) );
        ( shown.Workspace.Session, shown.Workspace.Selected ) = ( next, null );
        shown.Pane.Reset();
        Assert.True( !shown.Records.Intersect( replaced ).Any() && shown.Places is [], "The pane still offers a record or a place of the replaced project" );
        shown.Host.Pause = _ => Task.CompletedTask;
        await shown.RefreshAsync();
        Assert.Equal( InsertionRecords().Items.Select( item => SourceRow( item, 0 ) ), shown.Records );
        Assert.Equal( "Cite", shown.Offered );

        next.RemoveBook( BookSide.Revision );
        await shown.RefreshAsync();
        Assert.True( shown.Records is [] && shown.Window.Text( "Note" ) == ControlsText.OpenARevisionEPUBFirst );
    }
}
