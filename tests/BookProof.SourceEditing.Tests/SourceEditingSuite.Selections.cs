using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #704. Settings review and cleanup use valid revision drafts, skip invalid ones and read each closed document as stored.
    [ Fact( DisplayName = "Revision source capture keeps valid drafts and spine order and skips invalid drafts" ) ]
    public async Task ReadsRevisionDraftsInBookOrder()
    {
        const string valid = "z.xhtml";
        const string invalid = "y.xhtml";
        const string closed = "a.xhtml";
        var book = await ChapterBook( ( valid, "<p>Saved</p>" ), ( invalid, "<p>Readable baseline</p>" ), ( closed, "<p>Closed revision</p>" ) );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        session.SetBook( BookSide.Original, await ChapterBook( ( closed, "<p>Original</p>" ) ) );
        session.Open( BookSide.Original, closed );
        var edited = session.Open( BookSide.Revision, valid );
        var damaged = session.Open( BookSide.Revision, invalid );
        session.UpdateDraft( edited, XhtmlSource( "<p>Pending</p>" ) );
        session.UpdateDraft( damaged, "<html><p>" );
        using var host = new DesignSelectionHost( session );
        Assert.True( edited.Error is null && damaged.Error is not null );
        Assert.True( host.Selections.ReadRevision( book ).SequenceEqual( [ ( valid, edited.Draft ), ( closed, book.GetDocumentSource( closed ) ) ] ) );
        Assert.Equal( ( valid, edited.Draft ), Assert.Single( host.Selections.ReadRevision( book, valid ) ) );
        Assert.Empty( host.Selections.ReadRevision( book, invalid ) );
        Assert.Null( session.FindBuffer( BookSide.Revision, closed ) );
    }

    // #654. Paste and removal capture a Design position against the same revision buffer.
    private static async Task<( EditingSession Session, SourceBuffer Buffer, DocumentViewState View )> DesignSelectionAsync()
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        session.Workspace.Editor = EditorView.Design;
        var view = session.Workspace.ViewFor( buffer.Side, Path );
        view.Position = new( buffer.Side, Path, TextOffset: 1 );
        return ( session, buffer, view );
    }

    // #654 and #643. A committed revision has a new book instance but keeps its open buffer and selection direction.
    [ Fact ]
    public async Task RestoresCommittedSelectionOnlyInOriginalBuffer()
    {
        var ( session, buffer, view ) = await DesignSelectionAsync();
        var start = buffer.Draft.IndexOf( "After", StringComparison.Ordinal );
        view.Position = new( buffer.Side, Path )
        {
            SourceOffset = start
        };
        using var host = new DesignSelectionHost( session );
        var edits = host.Edits;
        var input = host.Selections.Capture();
        var result = await session.EditSelectedXhtmlAsync( buffer,
            ( source, _, _ ) => new( source.Replace( "After", "Edited", StringComparison.Ordinal ), start + 6, start ), CancellationToken.None );
        await edits.ShowTransactionAsync( input, result, "saved" );
        Assert.Equal( start + 6, view.Selection?.Anchor.SourceOffset );
        Assert.Equal( start, view.Position?.SourceOffset );
        Assert.Equal( start, view.SelectionStart );
        Assert.Equal( start + 6, view.SelectionEnd );
        Assert.Equal( 1, host.Refreshes );
        session.SetBook( buffer.Side, await ChapterBook( ( Path, "<p>Replacement</p>" ) ) );
        session.Open( buffer.Side, Path );
        await edits.ShowTransactionAsync( input, result, "late" );
        Assert.Equal( "saved", host.Status );
        Assert.Equal( 1, host.Refreshes );
    }

    // #654. A confirmation belongs to the selection that opened it, even when the same document stays active. What a removal asks
    // is checked in RichContentSuite.ConfirmedRemoval (#646).
    [ Fact ]
    public async Task RejectsRemovalAfterSelectionMoves()
    {
        var ( session, buffer, view ) = await DesignSelectionAsync();
        using var host = new DesignSelectionHost( session );
        var edits = host.Edits;
        Assert.Null( edits.Unavailable( true, key => key ) );
        await edits.RunAsync( "delete",
            edit =>
        {
            Assert.True( edit.CanApply( "early" ) );
            view.Position = new( buffer.Side, Path, TextOffset: 2 );
            Assert.False( edit.CanApply( "stale" ) );
            return Task.CompletedTask;
        } );
        Assert.Equal( "stale", host.Status );
        Assert.Equal( 0, host.Refreshes );
        session.Workspace.Editor = EditorView.Code;
        Assert.Equal( "SelectWritableRevisionXHTMLInCodeOrSplitFirst", edits.Unavailable( true, key => key ) );
    }

    // #646 and #648. An edit is adopted only by the window, the command and the draft that it was started in. Moved from RichContentSuite
    // (RevisionOwnership and PreparedListEdit), where a prepared table or list change had an owner of its own (6eec3d85).
    [ Fact( DisplayName = "An edit belongs to the captured revision and cannot be adopted by a successor window" ) ]
    public async Task EditOwnership()
    {
        var ( session, buffer, _ ) = await DesignSelectionAsync();
        var source = buffer.Draft;
        using var second = new DesignSelectionHost( session );
        var first = new DesignSelectionHost( session );
        await first.Edits.RunAsync( "first",
            old => second.Edits.RunAsync( "second",
                async current =>
        {
            Assert.True( old.IsCurrent && current.IsCurrent && current.Text == source );
            first.Dispose();
            Assert.True( !old.IsCurrent && current.IsCurrent );
            Assert.False( await old.TransformAsync( Change, "changed" ) );
            Assert.True( buffer.Draft == source && !session.CanUndo );
            session.UpdateDraft( buffer, source.Replace( "After", "Later", StringComparison.Ordinal ) );
            Assert.False( current.IsCurrent );
            Assert.False( await current.TransformAsync( Change, "changed" ) );
            Assert.Null( second.Status );
        } ) );
        Assert.Contains( "Later", buffer.Draft, StringComparison.Ordinal );
        Assert.False( session.CanUndo );
        return;

        static SourceStructureResult Change( string text, int anchor, int active, CancellationToken cancellation ) => new( text + "<!-- changed -->", anchor, active );
    }

    // #654. A viewport update while a dialog has focus must not steal a backwards Design selection.
    [ Fact( DisplayName = "Design keeps the selected range after a position update and refuses a stale command" ) ]
    public async Task KeepsDesignRange()
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        var state = session.Workspace;
        state.ActiveSide = buffer.Side;
        state.ActivePath = Path;
        state.Editor = EditorView.Design;
        var view = state.ViewFor( buffer.Side, Path );
        var start = buffer.Draft.IndexOf( "After", StringComparison.Ordinal );
        Assert.True( start >= 0 );
        var first = new DocumentLocation( buffer.Side, Path, TextOffset: start );
        var last = first with
        {
            TextOffset = start + 5
        };
        view.Selection = new( last, first );
        using var host = new DesignSelectionHost( session );
        var selections = new SourceSelectionState( host );
        var target = selections.Capture();
        Assert.True( target.Range == new SourceSelection( start + 5, start ) );
        view.Position = last;
        Assert.True( selections.IsCurrent( target ) );
        host.PdfFocused = true;
        Assert.False( selections.IsCurrent( target ) );
        host.PdfFocused = false;
        host.CanApply = false;
        Assert.False( selections.IsCurrent( target ) );
        host.CanApply = true;
        view.Selection = new( first, last );
        Assert.False( selections.IsCurrent( target ) );
        view.Selection = target.Design;
        Assert.True( selections.IsCurrent( target ) );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "After", "Changed", StringComparison.Ordinal ) );
        Assert.False( selections.IsCurrent( target ) );
    }

    // #623 ("Verify independent selection/scroll, Undo across views"). The Code beside a pane in Design takes the commands while the reader works there, and the result of a command is its selection.
    [ Fact( DisplayName = "A Code view beside the pane takes the commands and their selection while the reader works in it" ) ]
    public Task CodeBesidePane() => WithEditor( ( view, session ) =>
    {
        var buffer = session.Open( BookSide.Revision, Path );
        var state = session.Workspace;
        ( state.Mode, state.ActiveSide, state.ActivePath, state.Editor ) = ( WorkMode.Edit, buffer.Side, Path, EditorView.Design );
        state.Split( buffer.Side, Path, DocumentSplitOrientation.Right );
        var second = state.SplitOf( buffer.Side, Path )!.Second;
        using var host = new DesignSelectionHost( session );
        CheckCommands( inCode: false );
        state.WorkIn( second );
        CheckCommands( inCode: true );
        host.SetContentSelection( buffer, new( buffer.Draft, 9, 4 ) );
        Assert.True( second is { SelectionStart: 4, SelectionEnd: 9, Selection.Direction: SelectionDirection.Backward } && state.ViewFor( buffer.Side, Path ).Selection is null );
        state.WorkIn( null );
        CheckCommands( inCode: false );
        return Task.CompletedTask;

        // #63: Go to line was refused in the Code beside a page in Design.
        void CheckCommands( bool inCode ) => Assert.Equal( ( inCode, inCode, inCode ),
            ( host.Selections.UsesCode, view.Router.Unavailable( SourceCompletionCommands.Complete ) is null, view.Router.Unavailable( "source-go-line" ) is null ) );
    } );

    // #623 (as above). An edit in one view of a draft leaves the caret and the selection of the other at their text, in either direction. Undo and Redo of a format that takes the place of another one,
    // or that spans paragraphs, change the markup on both sides of a text (#240: the format painter clears what it painted, also after Undo and Redo).
    [ Fact( DisplayName = "A selection stays at its text when the draft changes before it, inside it, at its ends or behind it" ) ]
    public void SelectionFollowsText()
    {
        const string text = "one two four";
        CheckText( "zero one two four", "two" );
        CheckText( "two four", "two" );
        CheckText( "one two and four", "two" );
        CheckText( "one or two four", "two" );
        CheckText( "one twofold four", "two" );
        CheckText( "one t-w-o four", "t-w-o" );
        CheckText( "one ten four", "ten" );
        CheckText( "one four", "" );
        // Bold around the selected word, a list around the whole text, and Undo of both.
        CheckText( "one <b>two</b> four", "two" );
        CheckText( "<ul><li>one two four</li></ul>", "two" );
        CheckMarkup( "one <u id='w'>two</u> four", "one <span id=\"w\"><b><i>two</i></b></span> four", "two", "two" );
        CheckMarkup( "<p>one</p><p>two</p><p>four</p>", "<p><b>one</b></p><p><b>two</b></p><p><b>four</b></p>", "one</p><p>two", "one</b></p><p><b>two" );
        Assert.True( new SourceSelection( 4, 4 ).Through( text, "one or two four" ) == new SourceSelection( 4, 4 ) );
        Assert.True( new SourceSelection( 9, 9 ).Through( "one <u>two</u> four", "one <b><i>two</i></b> four" ) == new SourceSelection( 12, 12 ) );
        return;

        void CheckText( string changed, string selected ) => CheckMarkup( text, changed, "two", selected );

        static void CheckMarkup( string before, string changed, string selected, string expected )
        {
            var ( start, end ) = ( before.IndexOf( selected, StringComparison.Ordinal ), before.IndexOf( selected, StringComparison.Ordinal ) + selected.Length );
            foreach ( var selection in new SourceSelection[] { new( start, end ), new( end, start ) } )
            {
                var ( anchor, active ) = selection.Through( before, changed );
                Assert.Equal( expected, changed[ Math.Min( anchor, active ) .. Math.Max( anchor, active ) ] );
                Assert.True( anchor == active || anchor < active == selection.Anchor < selection.Active, "The selection changed its direction" );
                Assert.True( anchor == active || new SourceSelection( anchor, active ).Through( changed, before ) == selection, "The way back leads elsewhere from: " + changed );
            }
        }
    }

    // #654. Code and command snapshots must reconstruct the same anchor on either side of the caret.
    [ Fact( DisplayName = "Code keeps the direction of a selection and the location of an empty caret" ) ]
    public void KeepsCodeDirection()
    {
        Assert.True( SourceSelection.FromOffsets( 8, 3, 5 ) == new SourceSelection( 3, 8 ) );
        Assert.True( SourceSelection.FromOffsets( 3, 3, 5 ) == new SourceSelection( 8, 3 ) );
        // #581, #578. Both ends of a secondary editor's selection follow a shorter shared draft.
        Assert.True( new SourceSelection( 8, 3 ).Clamp( 5 ) == new SourceSelection( 5, 3 ) );
        Assert.True( new SourceSelection( 3, 8 ).Clamp( 5 ) == new SourceSelection( 3, 5 ) );
        Assert.True( new SourceSelection( 8, 3 ).Clamp( 0 ) == default );
        Assert.True( SourceSelection.FromOffsets( 6, 0, 0 ) == new SourceSelection( 6, 6 ) );
    }
}
