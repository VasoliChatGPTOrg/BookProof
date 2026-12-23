using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // Issue #623 (more than one document can be split at once; preserve the #578 persistence of a split): each open document
    // keeps its own split, splitting it again replaces only its own, a project saved with the one split of #578 reads it
    // into the list and does not write the old field again, a split of a document that is not open is dropped, and a
    // renamed or closed document keeps or ends only its own split.
    [ Fact( DisplayName = "Several open documents keep their own splits, a project's earlier single split is read into them, and rename or close changes only that document's split" ) ]
    public async Task IndependentDocumentSplits()
    {
        var book = await ChapterBook( ( "a.xhtml", "<p>A</p>" ), ( "b.xhtml", "<p>B</p>" ), ( "c.xhtml", "<p>C</p>" ) );
        var saved = new WorkspaceState
        {
            DocumentSplit = new( BookSide.Revision, "c.xhtml", DocumentSplitOrientation.Right )
        };
        saved.Split( BookSide.Revision, "a.xhtml", DocumentSplitOrientation.Right );
        saved.Split( BookSide.Revision, "b.xhtml", DocumentSplitOrientation.Down );
        saved.Split( BookSide.Revision, "a.xhtml", DocumentSplitOrientation.Down );
        saved.Split( BookSide.Revision, "missing.xhtml", DocumentSplitOrientation.Down );
        Assert.True( saved.DocumentSplits.Count( split => split.Path == "a.xhtml" ) == 1, "Splitting a document again kept its earlier split" );
        var restored = WorkspaceState.Restore( saved, null, book, false );
        Assert.True( restored.SplitOf( BookSide.Revision, "a.xhtml" )?.Orientation == DocumentSplitOrientation.Down
            && restored.SplitOf( BookSide.Revision, "b.xhtml" )?.Orientation == DocumentSplitOrientation.Down
            && restored.SplitOf( BookSide.Revision, "c.xhtml" )?.Orientation == DocumentSplitOrientation.Right
            && restored.SplitOf( BookSide.Revision, "missing.xhtml" ) is null
            && restored.DocumentSplits.Count == 3
            && restored.DocumentSplit is null,
            "The splits, or the earlier single split, did not come back for exactly the open documents" );
        restored.RenameResource( BookSide.Revision, "b.xhtml", "renamed.xhtml" );
        Assert.True( restored.SplitOf( BookSide.Revision, "renamed.xhtml" )?.Orientation == DocumentSplitOrientation.Down
            && restored.SplitOf( BookSide.Revision, "b.xhtml" ) is null
            && restored.DocumentSplits.Count == 3, "Renaming a split document did not move only its split" );
        restored.CloseOpenDocument( book, new( BookSide.Revision, "a.xhtml" ) );
        Assert.True( restored.SplitOf( BookSide.Revision, "a.xhtml" ) is null
            && restored.DocumentSplits.Count == 2, "Closing a split document did not end only its split" );
    }

    // Issue #623 ("secondary view can choose Code/Split/Design independently", "Verify independent selection/scroll, … persistence"): the second view starts where the first one stands. From then on
    // it has its own caret, place, choice and share of the pane, which stay when it moves below the first view and come back with the project. A choice that this version does not know is Code.
    [ Fact( DisplayName = "The second view of a split starts where the first one stands and keeps its own caret, place, choice and size, also when it is moved and in the project" ) ]
    public async Task SecondViewState()
    {
        var book = await ChapterBook( ( SplitChapter, "<p>One</p><p>Two</p><p>Three</p>" ) );
        var ( workspace, pane ) = SplitWorkspace();
        Assert.True( SplitOf( workspace ) is { View: EditorView.Code, Ratio: DocumentViewState.BalancedSplitRatio } split && Shows( split.Second, 5, 0 ) );

        Show( SplitOf( workspace ).Second, 9, 2 );
        Assert.True( Shows( pane, 5, 0 ), "The second view moved the first one" );
        Assert.True( workspace.ShowSecondView( BookSide.Revision, SplitChapter, EditorView.Split ) && !workspace.ShowSecondView( BookSide.Revision, SplitChapter, EditorView.Split ) );
        workspace.DivideSplit( BookSide.Revision, SplitChapter, .3 );
        SplitOf( workspace ).Second.SplitRatio = .7;
        workspace.Split( BookSide.Revision, SplitChapter, DocumentSplitOrientation.Down );
        CheckSecondView( workspace );
        await WithReopenedProjectAsync( new()
        {
            After = book,
            Workspace = workspace
        },
            loaded => CheckSecondView( loaded.Workspace ),
            TestContext.Current.CancellationToken );

        workspace.DocumentSplits[ 0 ] = SplitOf( workspace ) with
        {
            View = ( EditorView ) 99,
            Ratio = double.NaN
        };
        Assert.True( SplitOf( WorkspaceState.Restore( workspace, null, book, false ) ) is { View: EditorView.Code, Ratio: DocumentViewState.BalancedSplitRatio } );
        return;

        static void CheckSecondView( WorkspaceState state ) =>
            Assert.True( SplitOf( state ) is { Orientation: DocumentSplitOrientation.Down, View: EditorView.Split, Ratio: .3, Second.SplitRatio: .7 } moved && Shows( moved.Second, 9, 2 )
                && Shows( state.ViewFor( BookSide.Revision, SplitChapter ), 5, 0 ),
                "The second view did not keep its own state" );
    }

    // Issue #623 ("drag floating window/tab back to strip redocks with focus, geometry and session preserved", "persistence"): a floating document starts where its pane stands, the pane goes on where
    // the window was left, and the next window opens where the last one stood. A document that floats while another one does sends that one back to the pane.
    [ Fact( DisplayName = "A floating document takes the caret and the place of the pane along and brings its own back, and the next window opens where the last one stood" ) ]
    public async Task FloatingDocumentState()
    {
        const string other = "b.xhtml";
        var book = await ChapterBook( ( SplitChapter, "<p>One</p><p>Two</p><p>Three</p>" ), ( other, "<p>B</p>" ) );
        var ( workspace, pane ) = SplitWorkspace();
        workspace.Float( BookSide.Revision, SplitChapter );
        Assert.True( workspace.DocumentSplits.Count == 0 && workspace.FloatingDocument is { Path: SplitChapter, Bounds: null } opened && Shows( opened.View, 5, 0 ) );

        Show( workspace.FloatingDocument!.View, 9, 2 );
        workspace.FloatingDocument = workspace.FloatingDocument with
        {
            Bounds = new()
            {
                HasPosition = true,
                X = 40,
                Y = 60,
                Width = 520,
                Height = 360
            }
        };
        Assert.True( Shows( pane, 5, 0 ), "The window moved the pane" );
        await WithReopenedProjectAsync( new()
        {
            After = book,
            Workspace = workspace
        },
            loaded =>
        {
            Assert.True( loaded.Workspace.FloatingDocument is { Path: SplitChapter } floating && Shows( floating.View, 9, 2 ) && Stood( floating.Bounds ) );
            loaded.Workspace.Redock();
            Assert.True( Stood( loaded.Workspace.FloatingDocumentBounds ) );
        },
            TestContext.Current.CancellationToken );

        workspace.Float( BookSide.Revision, other );
        Assert.True( Shows( pane, 9, 2 ) && workspace.FloatingDocument is { Path: other } next && Stood( next.Bounds ), "The document that floated until then did not return to the pane" );
        workspace.Redock();
        workspace.Redock();
        Assert.True( workspace.FloatingDocument is null && Shows( pane, 9, 2 ) );
        Assert.True( Stood( WorkspaceState.Restore( workspace, null, book, false ).FloatingDocumentBounds ) );
        return;

        static bool Stood( FloatingToolBounds? bounds ) => bounds is { HasPosition: true, X: 40, Y: 60, Width: 520, Height: 360 };
    }

    // Issue #623 ("independent selection/scroll", "session preserved") and #39 (EPUB-03: renaming a file updates what names it): the places in the views of a renamed document named the old file, so
    // the pane went back to the beginning.
    [ Theory( DisplayName = "The caret, the selection and the places of every view stay in a document that is renamed" ), InlineData( false ), InlineData( true ) ]
    public void RenamedDocumentKeepsPlaces( bool window )
    {
        const string renamed = "renamed.xhtml";
        var ( workspace, pane ) = SplitWorkspace();
        if ( window )
        {
            workspace.Float( BookSide.Revision, SplitChapter );
        }

        var beside = window ? workspace.FloatingDocument!.View : SplitOf( workspace ).Second;
        Show( beside, 9, 2 );
        workspace.RenameResource( BookSide.Revision, SplitChapter, renamed );
        Assert.True( ReferenceEquals( window ? workspace.FloatingDocument!.View : workspace.SplitOf( BookSide.Revision, renamed )!.Second, beside )
            && ReferenceEquals( workspace.ViewFor( BookSide.Revision, renamed ), pane ) );
        Assert.True( Shows( pane, 5, 0 ) && Shows( beside, 9, 2 ) );
        Assert.All( Places( pane ).Concat( Places( beside ) ), place => Assert.Equal( renamed, place?.Path ) );
        return;

        static DocumentLocation?[] Places( DocumentViewState view ) =>
            [ view.Position, view.Selection?.Anchor, view.Selection?.Active, view.Reading?.Location, view.CodeReading?.Location, view.DesignReading?.Location ];
    }

    // Issue #623 ("Verify independent selection/scroll, Undo across views, … compare/read-only boundaries"): the commands of a document act in the view that the reader works in. That is a matter of
    // the moment: the page of the second view is for reading, a comparison shows the pane alone, and a project that is opened again begins in its pane.
    [ Fact( DisplayName = "A view beside the pane is in use while the reader works in its Code, and the pane is in use otherwise and after opening the project again" ) ]
    public async Task ViewInUse()
    {
        const string other = "b.xhtml";
        var book = await ChapterBook( ( SplitChapter, "<p>One</p><p>Two</p>" ), ( other, "<p>B</p>" ) );
        WorkspaceState workspace = new()
        {
            Mode = WorkMode.Edit
        };
        var pane = workspace.ViewFor( BookSide.Revision, SplitChapter );
        workspace.Split( BookSide.Revision, SplitChapter, DocumentSplitOrientation.Right );
        var second = SplitOf( workspace ).Second;
        Assert.True( InUse( pane ), "The second view was in use before the reader went there" );
        workspace.WorkIn( second );
        Assert.True( InUse( second ) && ReferenceEquals( workspace.ViewInUse( BookSide.Revision, other ), workspace.ViewFor( BookSide.Revision, other ) ) );
        workspace.ShowSecondView( BookSide.Revision, SplitChapter, EditorView.Design );
        Assert.True( InUse( pane ), "The page of the second view takes no commands" );
        workspace.ShowSecondView( BookSide.Revision, SplitChapter, EditorView.Split );
        workspace.Mode = WorkMode.Compare;
        Assert.True( InUse( pane ), "A comparison shows no second view" );
        workspace.Mode = WorkMode.Edit;
        Assert.True( InUse( second ) );
        Assert.Null( WorkspaceState.Restore( workspace, null, book, false ).ViewBeside( BookSide.Revision, SplitChapter ) );
        workspace.WorkIn( null );
        Assert.True( InUse( pane ) );

        workspace.Float( BookSide.Revision, SplitChapter );
        var window = workspace.FloatingDocument!.View;
        workspace.WorkIn( window );
        Assert.True( InUse( window ) );
        workspace.Redock();
        Assert.True( InUse( pane ), "The window was still in use after it had closed" );
        return;

        bool InUse( DocumentViewState view ) => ReferenceEquals( view, workspace.ViewInUse( BookSide.Revision, SplitChapter ) );
    }

    private const string SplitChapter = "a.xhtml";

    /// <summary>A workspace whose pane shows the first paragraph with the caret at 5 as a second view opens beside it.</summary>
    private static ( WorkspaceState Workspace, DocumentViewState Pane ) SplitWorkspace()
    {
        WorkspaceState workspace = new();
        var pane = workspace.ViewFor( BookSide.Revision, SplitChapter );
        Show( pane, 5, 0 );
        workspace.Split( BookSide.Revision, SplitChapter, DocumentSplitOrientation.Right );
        return ( workspace, pane );
    }

    private static DocumentSplitView SplitOf( WorkspaceState state ) => Assert.Single( state.DocumentSplits );

    /// <summary>Puts the caret of a view at a source offset and a paragraph at its top.</summary>
    private static void Show( DocumentViewState view, int caret, int paragraph )
    {
        view.SelectionStart = view.SelectionEnd = caret;
        view.Position = new( BookSide.Revision, SplitChapter )
        {
            SourceOffset = caret
        };
        view.Selection = new( view.Position, view.Position );
        view.Reading = view.CodeReading = view.DesignReading = new( new( BookSide.Revision, SplitChapter )
        {
            BlockIndex = paragraph
        } );
    }

    private static bool Shows( DocumentViewState view, int caret, int paragraph ) =>
        view is { SelectionStart: var start, SelectionEnd: var end, Reading.Location.BlockIndex: { } read, CodeReading.Location.BlockIndex: { } code } && start == caret && end == caret &&
        read == paragraph && code == paragraph;
}
