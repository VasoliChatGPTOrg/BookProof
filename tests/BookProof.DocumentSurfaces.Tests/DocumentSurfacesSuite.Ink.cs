using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // #439 and #654. Keep CoreSuite.ReadingInk's eraser tolerance, margin, zoom and overlapping-stroke cases.
    [ Fact( DisplayName = "The eraser follows the current block size and prefers the last stroke at a crossing" ) ]
    public void InkHitTesting()
    {
        const string first = "<p>Kant writes about the beautiful.</p>";
        const string source = first + "<p>The sublime follows.</p>";
        var second = first.Length;
        var underline = Stroke( 0, InkTool.Pen, 2, new( 0.1, 0.9 ), new( 0.5, 0.9, 0.4 ), new( 0.9, 0.9 ) );
        var margin = Stroke( second, InkTool.Marker, 400, new( - 0.2, 0.5, 7 ), new( - 9, 0.5 ) );
        var dot = Stroke( second, InkTool.Pencil, 0.1, new InkPoint( 0.5, 0.5 ) );
        EditingSession session = new();
        session.ChangeInk( session.Workspace.Ink, [ underline, margin, dot ] );
        // The eraser removes the whole stroke it touches, the same at any block size, and the one drawn last where two cross.
        var inSecond = ReadingInk.In( session.Workspace.Ink, BookSide.Revision, "a.xhtml", null ).Where( stroke => stroke.Offset == second ).ToArray();
        foreach ( var ( width, height ) in new[]
        {
            ( 400.0, 40.0 ),
            ( 1200.0, 20.0 ),
            ( 40.0, 400.0 )
        }

        )
        {
            Assert.True( InkEraser.Hits( underline, new( 0.3, 0.9 ), width, height, 4 )
                && InkEraser.Hits( underline, new( 0.9, 0.9 ), width, height, 0 )
                && !InkEraser.Hits( underline, new( 0.3, 0.9 - 8 / height ), width, height, 4 )
                && !InkEraser.Hits( underline, new( 0.9 + 8 / width, 0.9 ), width, height, 4 ),
                $"The eraser does not hit the line within its tolerance in a {width} by {height} block" );
            Assert.True( InkEraser.Hit( inSecond, new( 0.5, 0.5 ), width, height, 4 ) == dot
                && InkEraser.Hit( inSecond, new( - 0.5, 0.5 ), width, height, 4 ) == margin
                && InkEraser.Hit( inSecond, new( 0.5, 0.5 + 60 / height ), width, height, 4 ) is null,
                $"The eraser does not choose the stroke it touches in a {width} by {height} block" );
        }

        var crossing = Stroke( second, InkTool.Pen, 2, new( 0.5, 0 ), new( 0.5, 1 ) );
        Assert.True( InkEraser.Hit( [ .. inSecond, crossing ], new( 0.5, 0.5 ), 400, 40, 4 ) == crossing, "Where strokes cross the eraser did not take the one drawn last" );
        return;

        InkStroke Stroke( int start, InkTool tool, double width, params InkPoint[] points ) => ReadingInk.Create( tool, "#000000", width, BookSide.Revision, "a.xhtml", source, start == 0 ? second : source.Length, start, points, null );
    }
}
