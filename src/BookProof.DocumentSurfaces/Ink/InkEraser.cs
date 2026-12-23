namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A stroke where the page shows it now: its points are fractions of the frame, and the scale is the page's zoom.</summary>
public readonly record struct DrawnInk( InkStroke Stroke, Rect Frame, double Scale );

/// <summary>Finds the strokes under an eraser.</summary>
public static class InkEraser
{
    /// <summary>
    /// The strokes that an eraser removes on its way between two points of the page, the one drawn last first. An eraser that stays at one point removes only
    /// that one, so strokes that cross are erased one by one.
    /// </summary>
    public static ImmutableArray<InkStroke> Touched( IEnumerable<DrawnInk> drawn, Point from, Point to, double reach )
    {
        var touched = drawn.Where( ink => Hits( ink, from, to, reach ) ).Select( ink => ink.Stroke ).Reverse();
        return [ .. from == to ? touched.Take( 1 ) : touched ];
    }

    /// <summary>Whether the way between two points of the page comes within reach of the drawn line, which is half its width nearer than its points.</summary>
    public static bool Hits( DrawnInk ink, Point from, Point to, double reach )
    {
        var ( stroke, frame, scale ) = ink;
        var previous = stroke.Points[ 0 ].In( frame );
        foreach ( var point in stroke.Points )
        {
            var next = point.In( frame );
            if ( Distance( previous, next, from, to ) <= reach + stroke.Width * scale / 2 )
                return true;
            previous = next;
        }

        return false;
    }

    /// <summary>The place of a sample on the page that shows its frame.</summary>
    internal static Point In( this InkPoint point, Rect frame ) => new( frame.X + point.X * frame.Width, frame.Y + point.Y * frame.Height );

    /// <summary>The distance between two segments, which is zero where they cross.</summary>
    private static double Distance( Point first, Point last, Point from, Point to )
    {
        if ( AreApart( first, last, from, to ) && AreApart( from, to, first, last ) )
            return 0;
        return Math.Min( Math.Min( Distance( first, from, to ), Distance( last, from, to ) ),
            Math.Min( Distance( from, first, last ), Distance( to, first, last ) ) );
    }

    /// <summary>Whether two points stand on different sides of the line through the ends of a segment.</summary>
    private static bool AreApart( Point first, Point last, Point from, Point to ) =>
        Vector.Cross( last - first, from - first ) * Vector.Cross( last - first, to - first ) < 0;

    /// <summary>The distance from a point to the segment between two points, all in pixels.</summary>
    private static double Distance( Point point, Point from, Point to )
    {
        Vector along = to - from;
        var share = along.SquaredLength == 0 ? 0 : Math.Clamp( Vector.Dot( point - from, along ) / along.SquaredLength, 0, 1 );
        return Point.Distance( point, from + along * share );
    }
}
