using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // Issue #439 ("brush presets/custom color/width, undo/erase by stroke ...; Store ink relative to semantic block/range
    // and normalized local coordinates; handle reflow, changed anchors, orphaned strokes explicitly; margin ink and
    // over-text; no document edits"; "Test ... eraser hit testing, zoom/rotation, restart"): a stroke is anchored to a
    // block's source text with points as fractions of the block's box, each stroke is its own Undo step, the eraser
    // removes the whole stroke it touches at any block size, a stroke whose block is gone is an orphan, and ink is
    // restored with the project without touching the book. The reach outside a block grew with the ink "in the margin
    // between blocks or outside a block's box" that the issue still asked for, so the point that is pulled in lies farther out.
    [ Fact( DisplayName = "Ink strokes are anchored to a block with normalized points, change as one Undo step each, are erased whole by identity, follow edits and renames and never touch the book" ) ]
    public async Task ReadingInkChecks()
    {
        var book = await ChapterBook( ( "a.xhtml", "<p>Kant writes about the beautiful.</p><p>The sublime follows.</p>" ) );
        var bytes = ResourceBytes( book );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var source = book.GetDocumentSource( "a.xhtml" );
        var first = Block( "<p>Kant writes about the beautiful.</p>" );
        var second = Block( "<p>The sublime follows.</p>" );
        // A stroke keeps its tool, color and width within limits, its block's text and points inside the margin reach.
        var underline = Draw( InkTool.Pen, "#1a73e8", 2, first, new( 0.1, 0.9 ), new( 0.5, 0.9, 0.4 ), new( 0.9, 0.9 ) );
        var margin = Draw( InkTool.Marker, "#FFD54F", 400, second, new( - 0.2, 0.5, 7 ), new( - 900, 0.5 ) );
        var dot = Draw( InkTool.Pencil, "#000000", 0.1, second, new InkPoint( 0.5, 0.5 ) );
        Assert.True( underline is { Tool: InkTool.Pen, Color: "#1A73E8", Width: 2, Offset: var offset, Excerpt: "<p>Kant writes about the beautiful.</p>", Points: [ { X: 0.1, Pressure: InkPoint.FullPressure }, { Pressure: 0.4 }, _ ] }
            && offset == first.Start
            && margin is { Width: ReadingInk.MaximumWidth, Points: [ { X: - 0.2, Pressure: InkPoint.FullPressure }, { X: - ReadingInk.MarginReach } ] }
            && dot is { Width: ReadingInk.MinimumWidth, Points.Length: 1 },
            "A stroke did not record its brush, block and normalized points within limits" );
        var lengthy = Draw( InkTool.Pen,
            "#000000",
            1,
            first,
            [ .. Enumerable.Range( 0, 3 * ReadingInk.MaximumPoints ).Select( index => new InkPoint( index / ( 3.0 * ReadingInk.MaximumPoints ), 0.5 ) ) ] );
        Assert.True( lengthy.Points.Length == ReadingInk.MaximumPoints
            && lengthy.Points[ 0 ].X == 0
            && lengthy.Points[ ^ 1 ].X == ( 3 * ReadingInk.MaximumPoints - 1 ) / ( 3.0 * ReadingInk.MaximumPoints ),
            "A very long stroke was not thinned to the limit with both ends kept" );
        foreach ( var refused in new[]
        {
            () => Draw( InkTool.Pen, "blue", 2, first, new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#12345G", 2, first, new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#000000", double.NaN, first, new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#000000", 2, first ),
            () => Draw( InkTool.Pen, "#000000", 2, ( 5, 5 ), new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#000000", 2, first, new InkPoint( double.PositiveInfinity, 0 ) ),
            () => Draw( ( InkTool )9, "#000000", 2, first, new InkPoint( 0, 0 ) )
        }

        )
        {
            Assert.True( Throws<InvalidDataException>( () => refused() ), "A stroke without a usable color, width, block or point was accepted" );
        }

        // Each stroke drawn or erased is one Undo step; a change against an older list is refused.
        var history = session.HistoryCount;
        session.ChangeInk( session.Workspace.Ink, [ underline ] );
        session.ChangeInk( session.Workspace.Ink, [ underline, margin ] );
        session.ChangeInk( session.Workspace.Ink, [ underline, margin, dot ] );
        Assert.True( session.HistoryCount == history + 3 && session.Dirty, "Each stroke was not its own Undo step" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Workspace.Ink.SequenceEqual( [ underline, margin ] ), "Undo did not remove only the last stroke" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Workspace.Ink.SequenceEqual( [ underline, margin, dot ] ), "Redo did not draw the stroke again" );
        Assert.True( Throws<BookOperationRefusedException>( () => session.ChangeInk( [ underline ], [] ) )
            && session.Workspace.Ink.Length == 3, "A change against older ink was accepted" );
        // #439. DocumentSurfaces verifies hit testing. Core removes the selected stroke in one undoable change.
        session.ChangeInk( session.Workspace.Ink, ReadingInk.Erase( session.Workspace.Ink, margin.Id ) );
        Assert.True( session.Workspace.Ink.SequenceEqual( [ underline, dot ] )
            && session.HistoryCount == history + 4, "Erasing did not remove exactly one whole stroke as one step" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Workspace.Ink.SequenceEqual( [ underline, margin, dot ] ), "Undo did not bring the erased stroke back" );
        // After edits a stroke follows its block; a stroke whose block text is gone is an orphan and is reported, not moved. It is read
        // as the list of marks reads it (#439), since nothing else asked for orphans (#611).
        var moved = source.Replace( "<p>Kant", "<h1>Critique</h1><p>Kant", StringComparison.Ordinal );
        Assert.True( ReadingInk.Resolve( underline, moved ) is { State: BookmarkState.Moved } place
            && moved.Substring( place.Offset, place.Length ) == underline.Excerpt
            && !Orphans( moved ).Any(),
            "A stroke did not follow its block after an edit before it" );
        var rewritten = source.Replace( "The sublime follows.", "The sublime comes later.", StringComparison.Ordinal );
        Assert.True( Orphans( rewritten ).SequenceEqual( [ margin, dot ] )
            && ReadingInk.Resolve( underline, rewritten ).State == BookmarkState.Exact,
            "Strokes of a rewritten block are not reported as orphans" );
        // Ink follows a renamed resource and is restored from the saved project after a restart; invalid saved strokes are dropped.
        session.Workspace.RenameResource( BookSide.Revision, "a.xhtml", "b.xhtml" );
        var saved = JsonSerializer.Deserialize( JsonSerializer.Serialize( session.Workspace, WorkspaceJson ), WorkspaceJson );
        var restored = WorkspaceState.Restore( saved, null, book, false );
        Assert.True( restored.Ink.Length == 3
            && restored.Ink.All( stroke => stroke.Path == "b.xhtml" )
            && restored.Ink[ 0 ].Points.SequenceEqual( underline.Points )
            && restored.Ink[ 1 ] is { Tool: InkTool.Marker, Color: "#FFD54F" },
            "Ink did not follow the rename or survive restoring the workspace" );
        Assert.True( WorkspaceState.Restore( new WorkspaceState
        {
            Ink = [ underline with
        {
            Color = "red"
        }, underline with
        {
            Width = 0
        }, underline with
        {
            Points = []
        }, underline with
        {
            Length = 0
        } ]
        },
            null,
            book,
            false ).Ink.IsEmpty,
            "Invalid saved strokes were restored" );
        Assert.True( SameResources( book, bytes ), "Drawing or erasing changed the book" );
        return;

        IEnumerable<InkStroke> Orphans( string now ) => BlockInk.Read( session.Workspace.Ink, ( _, _ ) => now )
            .Where( block => block.Place.State == BookmarkState.Missing )
            .SelectMany( block => block.Strokes );

        ( int Start, int End ) Block( string text )
        {
            var start = source.IndexOf( text, StringComparison.Ordinal );
            return ( start, start + text.Length );
        }

        InkStroke Draw( InkTool tool, string color, double width, ( int Start, int End ) block, params InkPoint[] points ) => ReadingInk.Create( tool, color, width, BookSide.Revision, "a.xhtml", source, block.End, block.Start, points, null );
    }

    // Issue #439 ("undo/erase by stroke") and issue #438, whose highlights and notes are Undo steps as well. A draft keeps a history of its own, and Undo took the
    // typed text back first, however much later a stroke was drawn. docs/EDITING.md states the rule.
    [ Fact( DisplayName = "Undo and Redo take ink, highlights and typed text in the order in which they were made" ) ]
    public async Task MarksAndTypingInOrder()
    {
        const string text = "<p>Kant writes about the beautiful.</p>";
        const string path = "a.xhtml";
        var book = await ChapterBook( ( path, text ) );
        EditingSession session = new( new ReviewProject
        {
            After = book
        } );
        var buffer = session.Open( BookSide.Revision, path );
        List<( string Draft, int Strokes, int Highlights )> states = [ State() ];
        Type( "Critique. " );
        Made();
        var drawn = buffer.Draft;
        var stroke = ReadingInk.Create( InkTool.Pen,
            "#1A73E8",
            2,
            BookSide.Revision,
            path,
            drawn,
            OffsetOf( drawn, "<p>" ),
            OffsetOf( drawn, "</p>" ) + 4,
            [ new( 0, 1 ), new( 1, 1 ) ],
            null );
        session.ChangeInk( [], [ stroke ] );
        Made();
        var word = OffsetOf( buffer.Draft, "beautiful" );
        session.ChangeAnnotations( [], [ ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", BookSide.Revision, path, buffer.Draft, word, word + 9, null, null ) ] );
        Made();
        Type( "Judgment. " );
        Made();

        for ( var step = states.Count - 2; step >= 0; step -- )
        {
            await session.StepHistoryAsync( buffer, false, TestContext.Current.CancellationToken );
            Assert.Equal( states[ step ], State() );
        }
        foreach ( var state in states.Skip( 1 ) )
        {
            await session.StepHistoryAsync( buffer, true, TestContext.Current.CancellationToken );
            Assert.Equal( state, State() );
        }
        return;

        void Type( string typed ) => session.UpdateDraft( buffer, buffer.Draft.Replace( "Kant", typed + "Kant", StringComparison.Ordinal ) );

        void Made() => states.Add( State() );

        ( string Draft, int Strokes, int Highlights ) State() => ( buffer.Draft, session.Workspace.Ink.Length, session.Workspace.Annotations.Length );
    }
}
