namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    // Issue #439 ("brush presets/custom color/width, undo/erase by stroke ...; Store ink relative to semantic block/range
    // and normalized local coordinates; handle reflow, changed anchors, orphaned strokes explicitly; margin ink and
    // over-text; no document edits"; "Test ... eraser hit testing, zoom/rotation, restart"): a stroke is anchored to a
    // block's source text with points as fractions of the block's box, each stroke is its own Undo step, the eraser
    // removes the whole stroke it touches at any block size, a stroke whose block is gone is an orphan, and ink is
    // restored with the project without touching the book.
    private Task ReadingInkChecks() => Test( "Ink strokes are anchored to a block with normalized points, change as one Undo step each, are erased whole by hit testing, follow edits and renames and never touch the book",
        async () =>
    {
        var book = await ChapterBook( ( "a.xhtml", "<p>Kant writes about the beautiful.</p><p>The sublime follows.</p>" ) ).ConfigureAwait( false );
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
        var margin = Draw( InkTool.Marker, "#FFD54F", 400, second, new( - 0.2, 0.5, 7 ), new( - 9, 0.5 ) );
        var dot = Draw( InkTool.Pencil, "#000000", 0.1, second, new InkPoint( 0.5, 0.5 ) );
        Check( underline is { Tool: InkTool.Pen, Color: "#1A73E8", Width: 2, Offset: var offset, Excerpt: "<p>Kant writes about the beautiful.</p>", Points: [ { X: 0.1, Pressure: InkPoint.FullPressure }, { Pressure: 0.4 }, _ ] } && offset == first.Start
            && margin is { Width: ReadingInk.MaximumWidth, Points: [ { X: - 0.2, Pressure: InkPoint.FullPressure }, { X: - ReadingInk.MarginReach } ] } && dot is { Width: ReadingInk.MinimumWidth, Points.Length: 1 },
            "A stroke did not record its brush, block and normalized points within limits" );
        var lengthy = Draw( InkTool.Pen,
            "#000000",
            1,
            first,
            [ .. Enumerable.Range( 0, 3 * ReadingInk.MaximumPoints ).Select( index => new InkPoint( index / ( 3.0 * ReadingInk.MaximumPoints ), 0.5 ) ) ] );
        Check( lengthy.Points.Length == ReadingInk.MaximumPoints && lengthy.Points[ 0 ].X == 0 && lengthy.Points[ ^ 1 ].X == ( 3 * ReadingInk.MaximumPoints - 1 ) / ( 3.0 * ReadingInk.MaximumPoints ),
            "A very long stroke was not thinned to the limit with both ends kept" );
        foreach ( var refused in new Func<InkStroke>[]
        {
            () => Draw( InkTool.Pen, "blue", 2, first, new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#12345G", 2, first, new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#000000", double.NaN, first, new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#000000", 2, first ),
            () => Draw( InkTool.Pen, "#000000", 2, ( 5, 5 ), new InkPoint( 0, 0 ) ),
            () => Draw( InkTool.Pen, "#000000", 2, first, new InkPoint( double.PositiveInfinity, 0 ) ),
            () => Draw( ( InkTool ) 9, "#000000", 2, first, new InkPoint( 0, 0 ) )
        } )
        {
            Check( await Refused<InvalidDataException>( () => refused() ).ConfigureAwait( false ), "A stroke without a usable color, width, block or point was accepted" );
        }

        // Each stroke drawn or erased is one Undo step; a change against an older list is refused.
        var history = session.HistoryCount;
        session.ChangeInk( session.Workspace.Ink, [ underline ] );
        session.ChangeInk( session.Workspace.Ink, [ underline, margin ] );
        session.ChangeInk( session.Workspace.Ink, [ underline, margin, dot ] );
        Check( session.HistoryCount == history + 3 && session.Dirty, "Each stroke was not its own Undo step" );
        await session.UndoAsync().ConfigureAwait( false );
        Check( session.Workspace.Ink.SequenceEqual( [ underline, margin ] ), "Undo did not remove only the last stroke" );
        await session.RedoAsync().ConfigureAwait( false );
        Check( session.Workspace.Ink.SequenceEqual( [ underline, margin, dot ] ), "Redo did not draw the stroke again" );
        Check( await Refused<BookOperationRefusedException>( () => session.ChangeInk( [ underline ], [] ) ).ConfigureAwait( false ) && session.Workspace.Ink.Length == 3, "A change against older ink was accepted" );

        // The eraser removes the whole stroke it touches, the same at any block size, and the one drawn last where two cross.
        var inSecond = ReadingInk.In( session.Workspace.Ink, BookSide.Revision, "a.xhtml", null ).Where( stroke => stroke.Offset == second.Start ).ToArray();
        foreach ( var ( width, height ) in new[]
        {
            ( 400.0, 40.0 ), ( 1200.0, 20.0 ), ( 40.0, 400.0 )
        } )
        {
            Check( ReadingInk.Hits( underline, new( 0.3, 0.9 ), width, height, 4 ) && ReadingInk.Hits( underline, new( 0.9, 0.9 ), width, height, 0 )
                && !ReadingInk.Hits( underline, new( 0.3, 0.9 - 8 / height ), width, height, 4 ) && !ReadingInk.Hits( underline, new( 0.9 + 8 / width, 0.9 ), width, height, 4 ),
                $"The eraser does not hit the line within its tolerance in a {width} by {height} block" );
            Check( ReadingInk.Hit( inSecond, new( 0.5, 0.5 ), width, height, 4 ) == dot && ReadingInk.Hit( inSecond, new( - 0.5, 0.5 ), width, height, 4 ) == margin
                && ReadingInk.Hit( inSecond, new( 0.5, 0.5 + 60 / height ), width, height, 4 ) is null,
                $"The eraser does not choose the stroke it touches in a {width} by {height} block" );
        }

        var crossing = Draw( InkTool.Pen, "#000000", 2, second, new( 0.5, 0 ), new( 0.5, 1 ) );
        Check( ReadingInk.Hit( [ .. inSecond, crossing ], new( 0.5, 0.5 ), 400, 40, 4 ) == crossing, "Where strokes cross the eraser did not take the one drawn last" );
        session.ChangeInk( session.Workspace.Ink, ReadingInk.Erase( session.Workspace.Ink, margin.Id ) );
        Check( session.Workspace.Ink.SequenceEqual( [ underline, dot ] ) && session.HistoryCount == history + 4, "Erasing did not remove exactly one whole stroke as one step" );
        await session.UndoAsync().ConfigureAwait( false );
        Check( session.Workspace.Ink.SequenceEqual( [ underline, margin, dot ] ), "Undo did not bring the erased stroke back" );

        // After edits a stroke follows its block; a stroke whose block text is gone is an orphan and is reported, not moved.
        var moved = source.Replace( "<p>Kant", "<h1>Critique</h1><p>Kant", StringComparison.Ordinal );
        Check( ReadingInk.Resolve( underline, moved ) is { State: BookmarkState.Moved } place && moved.Substring( place.Offset, place.Length ) == underline.Excerpt
            && ReadingInk.Orphans( session.Workspace.Ink, BookSide.Revision, "a.xhtml", null, moved ).IsEmpty,
            "A stroke did not follow its block after an edit before it" );
        var rewritten = source.Replace( "The sublime follows.", "The sublime comes later.", StringComparison.Ordinal );
        Check( ReadingInk.Orphans( session.Workspace.Ink, BookSide.Revision, "a.xhtml", null, rewritten ).SequenceEqual( [ margin, dot ] ) && ReadingInk.Resolve( underline, rewritten ).State == BookmarkState.Exact,
            "Strokes of a rewritten block are not reported as orphans" );

        // Ink follows a renamed resource and is restored from the saved project after a restart; invalid saved strokes are dropped.
        session.Workspace.RenameResource( BookSide.Revision, "a.xhtml", "b.xhtml" );
        var saved = System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>( System.Text.Json.JsonSerializer.Serialize( session.Workspace, ValidationProfile.JsonOptions ), ValidationProfile.JsonOptions );
        var restored = WorkspaceState.Restore( saved, null, book, false );
        Check( restored.Ink.Length == 3 && restored.Ink.All( stroke => stroke.Path == "b.xhtml" ) && restored.Ink[ 0 ].Points.SequenceEqual( underline.Points ) && restored.Ink[ 1 ] is { Tool: InkTool.Marker, Color: "#FFD54F" },
            "Ink did not follow the rename or survive restoring the workspace" );
        Check( WorkspaceState.Restore( new WorkspaceState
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
        Check( SameResources( book, bytes ), "Drawing or erasing changed the book" );
        return;

        ( int Start, int End ) Block( string text )
        {
            var start = source.IndexOf( text, StringComparison.Ordinal );
            return ( start, start + text.Length );
        }

        InkStroke Draw( InkTool tool, string color, double width, ( int Start, int End ) block, params InkPoint[] points ) =>
            ReadingInk.Create( tool, color, width, BookSide.Revision, "a.xhtml", source, block.End, block.Start, points, null );
    } );
}
