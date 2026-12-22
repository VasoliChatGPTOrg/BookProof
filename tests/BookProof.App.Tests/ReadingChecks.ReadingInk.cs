

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // Issue #439 ("Native mouse/touch/stylus strokes ..., brush presets ..., undo/erase by stroke, selection-mode
    // separation. Store ink relative to semantic block/range and normalized local coordinates; handle reflow, changed
    // anchors, orphaned strokes explicitly; ... no document edits"; "Test draw vs scroll/lookup, eraser hit testing,
    // zoom/rotation, restart"): while a drawing tool is on, dragging over a Design block adds one stroke anchored to
    // that block and selects nothing; the eraser removes the whole stroke under it; each is one Undo step; the strokes
    // are drawn again after reopening the project and never on a block whose text was rewritten; the book is unchanged.
    // #581: the Design surface owns the ink modes and their pointer interactions.
    [ AvaloniaFact( DisplayName = "Ink is drawn on Design blocks with the pointer while a tool is on, erased whole, undone, restored with the project and never changes the book" ) ]
    public void ReadingInkChecks()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Ink</title></head><body><p>Kant writes about the beautiful.</p><p>The sublime follows.</p></body></html>";
        var studio = OpenRevisionSource( source );
        var bytes = Snapshot( studio.Session.Project.After! );

        ShowDesign();

        Assert.True( new[] { "ink-pen", "ink-pencil", "ink-marker", "ink-eraser" }.All( id => studio.SearchCommandsFor( id ).Any( match => match.Id == id && match.DisabledReason is null ) ),
            "The ink tools are not searchable, available commands" );
        var history = studio.Session.HistoryCount;

        // Without a tool the pointer selects text and adds no ink.
        Drag( Blocks()[ 0 ], ( 0.1, 0.5 ), ( 0.6, 0.5 ) );
        Assert.True( studio.ActiveInkMode is null && studio.State.Ink.IsEmpty && !studio.DrawInk( Blocks()[ 0 ], [ new( 0.1, 0.5 ) ] ), "Ink was added while no drawing tool was on" );

        // With the pen on, a drag adds one stroke anchored to the block under it and changes no selection.
        Execute( studio, "ink-pen" );
        var selection = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection;
        Drag( Blocks()[ 0 ], ( 0.1, 0.9 ), ( 0.5, 0.9 ), ( 0.9, 0.9 ) );
        Assert.True( studio is { ActiveInkMode: DesignInkController.InkMode.Pen, State.Ink: [ { Tool: InkTool.Pen, Excerpt: "<p>Kant writes about the beautiful.</p>", Path: "book.xhtml", Points: [ { Y: > 0.8 and < 1 }, .., { X: > 0.8 and < 1 } ] } ] }
               && studio.Session.HistoryCount == history + 1 && studio.GlobalStatus.Text == DocumentSurfacesText.InkStrokeDrawn && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection == selection,
            "Dragging with the pen did not add one anchored stroke without selecting: " + studio.GlobalStatus.Text );
        Execute( studio, "ink-marker" );
        Drag( Blocks()[ 1 ], ( 0.05, 0.5 ), ( 0.6, 0.5 ) );
        Assert.True( studio.State.Ink is [ _, { Tool: InkTool.Marker, Excerpt: "<p>The sublime follows.</p>" } ] && studio.Session.HistoryCount == history + 2, "The marker did not add a stroke to the second block" );
        RenderFrame( studio );
        Assert.True( Blocks() is [ { Strokes.Count: 1, StrokesDrawn: 1 }, { Strokes.Count: 1, StrokesDrawn: 1 } ], "Design did not draw each stroke on its own block" );
        SaveCapture( studio, "reading-ink.png" );

        // The Annotations panel offers the tools and shows the active one pressed.
        Execute( studio, "panel-annotations" );
        Assert.True( Tools( "ink-marker" ) is [ var marker, .. ] && marker.Classes.Contains( "studio-panel-shown" ) && Tools( "ink-pen" ).All( tool => !tool.Classes.Contains( "studio-panel-shown" ) )
               && Tools( "ink-eraser" ).Length > 0 && Tools( "ink-pencil" ).Length > 0,
            "The Annotations panel does not offer the ink tools with the active one pressed" );
        SaveCapture( studio, "reading-ink-tools.png" );

        // The eraser takes the whole stroke under it and nothing elsewhere.
        Execute( studio, "ink-eraser" );
        Drag( Blocks()[ 0 ], ( 0.5, 0.15 ) );
        Assert.True( studio.State.Ink.Length == 2 && studio.GlobalStatus.Text == DocumentSurfacesText.InkNothingToErase, "The eraser removed a stroke it did not touch" );
        Drag( Blocks()[ 0 ], ( 0.3, 0.9 ) );
        Assert.True( studio.State.Ink is [ { Tool: InkTool.Marker } ] && studio.Session.HistoryCount == history + 3 && studio.GlobalStatus.Text == DocumentSurfacesText.InkStrokeErased && Blocks()[ 0 ].Strokes.Count == 0,
            "The eraser did not remove exactly the stroke under it" );
        Execute( studio, "ink-eraser", "undo" );
        RenderFrame( studio );
        Assert.True( studio.ActiveInkMode is null && studio.State.Ink.Length == 2 && Blocks()[ 0 ].Strokes.Count == 1, "Undo did not bring the erased stroke back to its block" );

        // The strokes survive saving and reopening the project and are drawn on their blocks again.
        ReopenProject( studio, "ink.bookproof" );
        ShowDesign();
        Assert.True( Shows( 1, 1 ), "The ink did not survive reopening the project" );

        // A stroke whose block was rewritten is kept as an orphan and is not drawn over the new text.
        var buffer = RewriteDraft( studio, "book.xhtml", "The sublime follows.", "The sublime comes later." );
        Execute( studio, "view-code" );
        ShowDesign();
        Assert.True( Shows( 1, 0 ) && ReadingInk.Orphans( studio.State.Ink, BookSide.Revision, "book.xhtml", null, buffer.Draft ) is [ { Tool: InkTool.Marker } ],
            "The stroke of a rewritten block was drawn over the new text or lost" );
        Assert.True( Preserved( studio.Session.Project.After!, bytes ), "Drawing or erasing changed the book" );
        studio.CloseTestSession();
        return;

        void ShowDesign()
        {
            Execute( studio, "view-design" );
            RenderFrame( studio );
        }

        bool Shows( int first, int second ) => studio.State.Ink.Length == 2 && Blocks() is [ var one, var two ] && one.Strokes.Count == first && two.Strokes.Count == second;

        DesignTextBlock[] Blocks() => RevisionDesignBlocks( studio );

        Point At( DesignTextBlock block, double x, double y ) => block.TranslatePoint( new Point( x * block.Bounds.Width, y * block.Bounds.Height ), studio )!.Value;

        void Drag( DesignTextBlock block, params ( double X, double Y )[] path )
        {
            studio.MouseDown( At( block, path[ 0 ].X, path[ 0 ].Y ), MouseButton.Left );
            foreach ( var ( x, y ) in path.Skip( 1 ) )
            {
                studio.MouseMove( At( block, x, y ) );
            }

            studio.MouseUp( At( block, path[ ^ 1 ].X, path[ ^ 1 ].Y ), MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
        }

        Button[] Tools( string id ) => [ .. studio.Commands[ id ].OfType<Button>() ];
    }
}
